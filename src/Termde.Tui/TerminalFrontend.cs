/**
* TerminalFrontend.cs
* Author: Eric Hooks, 2026
* Purpose: The terminal frontend's event loop. It takes over the terminal, draws only when
* something happened (input, a resize, a resume, or a stop request), runs the continuations
* of commands started on it, and always gives the terminal back when the loop ends. For now
* it draws the placeholder screen and runs the quit command on Ctrl+Q; the input pipeline,
* key maps, and the Spectre.Tui renderer arrive later in Phase 1.
*/

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Termde.Core.Commands;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;
using Termde.Tui.Terminal;

namespace Termde.Tui;

/**
* <summary>
* Runs the frontend on the calling thread until the user quits, the host asks it to stop,
* or the terminal goes away. Events from other threads are queued and handled in order.
* While the loop runs, its thread has a <see cref="FrontendSynchronizationContext"/>, so
* asynchronous commands started from the loop continue on it.
* </summary>
*/
public sealed partial class TerminalFrontend : ITerminalDeviceListener, IDisposable
{
    /** <summary>The byte the terminal sends for Ctrl+Q in raw mode.</summary> */
    private const byte CtrlQ = 0x11;

    /** <summary>The operating system terminal.</summary> */
    private readonly ITerminalDevice _device;

    /** <summary>The full-screen lifecycle built on the device.</summary> */
    private readonly TerminalSession _session;

    /** <summary>Runs commands.</summary> */
    private readonly ICommandDispatcher _commands;

    /** <summary>Delivers the core's events, such as a quit request.</summary> */
    private readonly IEventBus _coreEvents;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<TerminalFrontend> _logger;

    /** <summary>Events waiting for the loop; the loop blocks here while nothing happens.</summary> */
    private readonly BlockingCollection<FrontendEvent> _events = new(new ConcurrentQueue<FrontendEvent>());

    /** <summary>The size of the last frame drawn, so a size change is logged once.</summary> */
    private TerminalSize _drawnSize;

    /**
    * <summary>
    * Creates the frontend.
    * </summary>
    * <param name="device">The operating system terminal.</param>
    * <param name="session">The full-screen lifecycle built on the device.</param>
    * <param name="commands">Runs commands.</param>
    * <param name="coreEvents">Delivers the core's events.</param>
    * <param name="logger">The log.</param>
    */
    public TerminalFrontend(ITerminalDevice device, TerminalSession session, ICommandDispatcher commands, IEventBus coreEvents, ILogger<TerminalFrontend> logger)
    {
        _device = device;
        _session = session;
        _commands = commands;
        _coreEvents = coreEvents;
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

        // The device registers its signal handlers here, before raw mode (findings/0006)
        _device.StartListening(this);
        try
        {
            SynchronizationContext.SetSynchronizationContext(new FrontendSynchronizationContext(Post));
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
            _device.StopListening();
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
                // Until key maps exist (keymap-system), Ctrl+Q is the one key with a command
                case FrontendEvent.Input input when input.Bytes.Contains(CtrlQ):
                    _ = QuitAsync();
                    break;

                case FrontendEvent.Input:
                    // The input pipeline (later in Phase 1) parses keys and runs commands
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
    * Runs the quit command. If it cannot run (it is missing or failed), termde quits
    * anyway: Ctrl+Q is the user's only way out until key maps exist, so it must always work.
    * </summary>
    * <returns>A task that completes when the command has run; it never fails.</returns>
    */
    private async Task QuitAsync()
    {
        CommandResult result;
        try
        {
            result = await _commands.ExecuteAsync(ApplicationCommands.QuitId, source: CommandSource.KeyBinding);
        }
        catch (Exception exception)
        {
            result = new CommandResult(CommandOutcome.Failed, exception.Message, exception);
        }

        if (!result.Succeeded)
        {
            LogQuitCommandFailed(result.Outcome, result.Message);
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
    * <summary>Logs that the quit command did not run, so termde quits directly.</summary>
    * <param name="outcome">How the command ended.</param>
    * <param name="message">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "The quit command ended with {Outcome} ({Message}); quitting anyway")]
    private partial void LogQuitCommandFailed(CommandOutcome outcome, string? message);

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
