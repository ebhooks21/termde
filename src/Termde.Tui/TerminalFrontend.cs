/**
* TerminalFrontend.cs
* Author: Eric Hooks, 2026
* Purpose: The terminal frontend's event loop. It takes over the terminal, draws only when
* something happened (input, a resize, a resume, or a stop request), runs the continuations
* of commands started on it, and always gives the terminal back when the loop ends. Key
* presses go to the key bindings, and a key sequence in progress ends after its timeout. For
* now it draws the placeholder screen and decodes only control keys and text; the input
* pipeline and the Spectre.Tui renderer arrive later in Phase 1.
*/

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Termde.Core.Commands;
using Termde.Core.Threading;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Tui.Terminal;

namespace Termde.Tui;

/**
* <summary>
* Runs the frontend on the calling thread until the user quits, the host asks it to stop,
* or the terminal goes away. Events from other threads are queued and handled in order.
* While the loop runs, its thread has a <see cref="FrontendSynchronizationContext"/>, so
* asynchronous commands started from the loop continue on it, and the editor loop
* (<see cref="EditorLoop"/>) sends the work posted from other threads to it.
* </summary>
*/
public sealed partial class TerminalFrontend : ITerminalDeviceListener, IDisposable
{
    /** <summary>The keys that quit even when no binding for them can run, while there is no other way to quit.</summary> */
    private static readonly KeySequence QuitKeys = KeySequence.Parse("ctrl+q");

    /** <summary>The operating system terminal.</summary> */
    private readonly ITerminalDevice _device;

    /** <summary>The full-screen lifecycle built on the device.</summary> */
    private readonly TerminalSession _session;

    /** <summary>Turns key presses into commands.</summary> */
    private readonly IKeyInput _keys;

    /** <summary>Delivers the core's events, such as a quit request.</summary> */
    private readonly IEventBus _coreEvents;

    /** <summary>Hands the work posted from other threads to this loop while it runs.</summary> */
    private readonly EditorLoop _loop;

    /** <summary>Creates the key sequence timer.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<TerminalFrontend> _logger;

    /** <summary>Turns input bytes into keys, until the input pipeline exists.</summary> */
    private readonly BasicKeyDecoder _decoder = new();

    /** <summary>Events waiting for the loop; the loop blocks here while nothing happens.</summary> */
    private readonly BlockingCollection<FrontendEvent> _events = new(new ConcurrentQueue<FrontendEvent>());

    /** <summary>The size of the last frame drawn, so a size change is logged once.</summary> */
    private TerminalSize _drawnSize;

    /** <summary>Ends the key sequence in progress after its timeout; null when none is waiting.</summary> */
    private ITimer? _sequenceTimer;

    /** <summary>Counts the sequence timers started, so a timer replaced just as it fired is ignored.</summary> */
    private int _sequenceGeneration;

    /**
    * <summary>
    * Creates the frontend.
    * </summary>
    * <param name="device">The operating system terminal.</param>
    * <param name="session">The full-screen lifecycle built on the device.</param>
    * <param name="keys">Turns key presses into commands.</param>
    * <param name="coreEvents">Delivers the core's events.</param>
    * <param name="loop">Hands the work posted from other threads to this loop while it runs.</param>
    * <param name="time">Creates the key sequence timer.</param>
    * <param name="logger">The log.</param>
    */
    public TerminalFrontend(ITerminalDevice device, TerminalSession session, IKeyInput keys, IEventBus coreEvents, EditorLoop loop, TimeProvider time, ILogger<TerminalFrontend> logger)
    {
        _device = device;
        _session = session;
        _keys = keys;
        _coreEvents = coreEvents;
        _loop = loop;
        _time = time;
        _logger = logger;
    }

    /**
    * <summary>
    * Takes over the terminal and handles events until the user quits, <paramref name="stop"/>
    * is canceled, or terminal input ends. The terminal is given back before this returns or
    * throws.
    * </summary>
    * <param name="stop">Canceled by the host to end the loop (for example on SIGTERM).</param>
    * <returns>Why the loop ended.</returns>
    */
    public FrontendExitReason Run(CancellationToken stop)
    {
        SynchronizationContext? previousContext = SynchronizationContext.Current;
        using IDisposable quitSubscription = _coreEvents.Subscribe<QuitRequested>(_ => Post(new FrontendEvent.QuitRequested()));
        using IDisposable notBoundSubscription = _coreEvents.Subscribe<KeysNotBound>(OnKeysNotBound);
        using IDisposable executedSubscription = _coreEvents.Subscribe<CommandExecuted>(OnCommandExecuted);

        // The device registers its signal handlers here, before raw mode (findings/0006)
        _device.StartListening(this);
        try
        {
            FrontendSynchronizationContext context = new(Post);
            SynchronizationContext.SetSynchronizationContext(context);
            _loop.Attach(context);
            _session.Enter();
            using CancellationTokenRegistration stopRegistration = stop.Register(() => Post(new FrontendEvent.StopRequested()));
            LogStarted();

            FrontendExitReason reason = Redraw(takeScreenBack: false) ? HandleEventsUntilExit() : FrontendExitReason.TerminalClosed;
            LogStopped(reason);
            return reason;
        }
        finally
        {
            // Give the terminal back first; stopping the input thread can take a moment
            _session.Restore();
            _loop.Detach();
            _device.StopListening();
            StopSequenceTimer();
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    /** <inheritdoc/> */
    void ITerminalDeviceListener.OnInput(ReadOnlySpan<byte> bytes)
    {
        Post(new FrontendEvent.Input(bytes.ToArray()));
    }

    /** <inheritdoc/> */
    void ITerminalDeviceListener.OnInputClosed()
    {
        Post(new FrontendEvent.InputClosed());
    }

    /** <inheritdoc/> */
    void ITerminalDeviceListener.OnResized()
    {
        Post(new FrontendEvent.Resized());
    }

    /** <inheritdoc/> */
    void ITerminalDeviceListener.OnResumed()
    {
        Post(new FrontendEvent.Resumed());
    }

    /**
    * <summary>
    * Releases the event queue.
    * </summary>
    */
    public void Dispose()
    {
        StopSequenceTimer();
        _events.Dispose();
    }

    /**
    * <summary>
    * Queues an event for the loop. Safe to call from any thread, also after the frontend
    * was disposed: a signal handler that was already running when the device stopped may
    * still post, and its event is simply dropped.
    * </summary>
    * <param name="frontendEvent">The event.</param>
    */
    private void Post(FrontendEvent frontendEvent)
    {
        try
        {
            _events.Add(frontendEvent);
        }
        catch (ObjectDisposedException)
        {
            // The loop is gone; nobody is waiting for the event
        }
    }

    /**
    * <summary>
    * Waits for events and handles them one at a time, drawing only after an event that
    * changes the screen. A frame that cannot be written means the terminal is gone, which
    * ends the loop like the end of input does.
    * </summary>
    * <returns>Why the loop ended.</returns>
    */
    private FrontendExitReason HandleEventsUntilExit()
    {
        while (true)
        {
            switch (_events.Take())
            {
                case FrontendEvent.Input input:
                    HandleInput(input.Bytes);
                    break;

                // A timer replaced by a later key may still fire; only the latest one counts
                case FrontendEvent.SequenceTimedOut timedOut when timedOut.Generation == _sequenceGeneration:
                    _keys.EndPending();
                    ScheduleSequenceTimeout();
                    break;

                case FrontendEvent.Callback callback:
                    RunCallback(callback);
                    break;

                case FrontendEvent.Resized:
                    if (!Redraw(takeScreenBack: false))
                    {
                        return FrontendExitReason.TerminalClosed;
                    }

                    break;

                // A hang-up sends SIGCONT along with SIGHUP, so this can arrive after the terminal is gone
                case FrontendEvent.Resumed:
                    if (!Redraw(takeScreenBack: true))
                    {
                        return FrontendExitReason.TerminalClosed;
                    }

                    break;

                case FrontendEvent.QuitRequested:
                    return FrontendExitReason.UserQuit;

                case FrontendEvent.InputClosed:
                    return FrontendExitReason.TerminalClosed;

                case FrontendEvent.StopRequested:
                    return FrontendExitReason.StopRequested;

                default:
                    break;
            }
        }
    }

    /**
    * <summary>
    * Decodes input and hands the keys to the key bindings, then starts or stops the timer
    * of the sequence in progress.
    * </summary>
    * <param name="bytes">The bytes read.</param>
    */
    private void HandleInput(byte[] bytes)
    {
        IReadOnlyList<KeyChord> keys = _decoder.Decode(bytes, out int skipped);
        if (skipped > 0)
        {
            LogInputSkipped(skipped);
        }

        foreach (KeyChord key in keys)
        {
            _keys.Press(key);
        }

        ScheduleSequenceTimeout();
    }

    /**
    * <summary>
    * Restarts the timer that ends the key sequence in progress, or stops it when no sequence
    * is waiting or sequences wait for ever.
    * </summary>
    */
    private void ScheduleSequenceTimeout()
    {
        StopSequenceTimer();
        if (_keys.Pending.Count > 0 && _keys.SequenceTimeout is { } timeout)
        {
            int generation = _sequenceGeneration;
            _sequenceTimer = _time.CreateTimer(_ => Post(new FrontendEvent.SequenceTimedOut(generation)), null, timeout, Timeout.InfiniteTimeSpan);
        }
    }

    /**
    * <summary>
    * Stops the sequence timer, so a timeout already queued is ignored.
    * </summary>
    */
    private void StopSequenceTimer()
    {
        _sequenceGeneration++;
        _sequenceTimer?.Dispose();
        _sequenceTimer = null;
    }

    /**
    * <summary>
    * Quits when Ctrl+Q has no binding that can run: until the command palette exists
    * (Phase 4), it is the only way out, so it must work even if the user removed its binding
    * or the quit command is missing.
    * </summary>
    * <param name="notBound">The keys without a binding.</param>
    */
    private void OnKeysNotBound(KeysNotBound notBound)
    {
        if (notBound.Keys == QuitKeys)
        {
            LogQuittingAnyway("ctrl+q has no binding that can run");
            Post(new FrontendEvent.QuitRequested());
        }
    }

    /**
    * <summary>
    * Quits when the quit command, run from a key, failed, for the same reason.
    * </summary>
    * <param name="executed">The command run.</param>
    */
    private void OnCommandExecuted(CommandExecuted executed)
    {
        if (executed.CommandId == ApplicationCommands.QuitId
            && executed.Source == CommandSource.KeyBinding
            && executed.Outcome is not (CommandOutcome.Succeeded or CommandOutcome.Canceled))
        {
            LogQuittingAnyway($"the quit command ended with {executed.Outcome}");
            Post(new FrontendEvent.QuitRequested());
        }
    }

    /**
    * <summary>
    * Runs work posted to the loop. A failure is logged, not allowed to end the loop.
    * </summary>
    * <param name="callback">The work.</param>
    */
    private void RunCallback(FrontendEvent.Callback callback)
    {
        try
        {
            callback.Work(callback.State);
        }
        catch (Exception exception)
        {
            LogCallbackFailed(exception);
        }
    }

    /**
    * <summary>
    * Draws the whole screen at the current terminal size.
    * </summary>
    * <param name="takeScreenBack">True after a resume: write the enter sequence again first.</param>
    * <returns>True when the frame was written; false when the terminal is gone.</returns>
    */
    private bool Redraw(bool takeScreenBack)
    {
        try
        {
            if (takeScreenBack)
            {
                _session.Resume();
            }

            TerminalSize size = _device.Size;
            if (size != _drawnSize)
            {
                LogDrawingSize(size.Width, size.Height);
                _drawnSize = size;
            }

            _session.Write(PlaceholderScreen.Render(size));
            return true;
        }
        catch (IOException exception)
        {
            LogTerminalGone(exception);
            return false;
        }
    }

    /** <summary>Logs that the frontend took over the terminal.</summary> */
    [LoggerMessage(Level = LogLevel.Information, Message = "Terminal frontend started")]
    private partial void LogStarted();

    /**
    * <summary>Logs the size frames are drawn at, when it changes.</summary>
    * <param name="width">Width in cells.</param>
    * <param name="height">Height in cells.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Drawing at {Width}x{Height}")]
    private partial void LogDrawingSize(int width, int height);

    /**
    * <summary>Logs that a frame could not be written.</summary>
    * <param name="exception">The write failure.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not draw: the terminal is gone")]
    private partial void LogTerminalGone(Exception exception);

    /**
    * <summary>Logs a quit without the quit command, so Ctrl+Q always works.</summary>
    * <param name="reason">Why the command did not quit.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Quitting anyway: {Reason}")]
    private partial void LogQuittingAnyway(string reason);

    /**
    * <summary>Logs input that cannot be decoded until the input pipeline exists.</summary>
    * <param name="count">The bytes skipped.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Skipped {Count} bytes of input that termde cannot decode yet")]
    private partial void LogInputSkipped(int count);

    /**
    * <summary>Logs work posted to the loop that threw.</summary>
    * <param name="exception">What it threw.</param>
    */
    [LoggerMessage(Level = LogLevel.Error, Message = "Work posted to the frontend loop failed")]
    private partial void LogCallbackFailed(Exception exception);

    /**
    * <summary>Logs why the loop ended.</summary>
    * <param name="reason">The reason.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Terminal frontend stopped: {Reason}")]
    private partial void LogStopped(FrontendExitReason reason);
}
