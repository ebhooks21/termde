/**
* TerminalFrontend.cs
* Author: Eric Hooks, 2026
* Purpose: The terminal frontend's event loop. It takes over the terminal, handles what
* happened (input, a resize, a resume, a stop request, or work posted by the core), runs the
* continuations of commands started on it, and always gives the terminal back when the loop
* ends. Input is parsed into keys, which go to the key bindings, mouse reports, which go to
* the workbench, and pasted text, focus reports, and the terminal's replies; a lone Escape
* waits for the escape timeout and a key sequence in progress for its own timeout. Ctrl+Q
* quits even when no binding for it can run, through the quit command where it can, so
* unsaved changes are still asked about. It turns
* on the kitty keyboard protocol when the terminal supports it, and puts copied text on the
* terminal's clipboard (OSC 52) when the core asks. When the events waiting are
* handled, it tells the workbench the window's size and draws it with Spectre.Tui, if the
* workbench or the terminal size changed.
*/

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Termde.Core.Commands;
using Termde.Core.Threading;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;
using Termde.Tui.Input;
using Termde.Tui.Rendering;
using Termde.Tui.Terminal;
using SpectreRenderer = Spectre.Tui.Renderer;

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

    /** <summary>Runs the quit command when Ctrl+Q has no binding that can run.</summary> */
    private readonly ICommandDispatcher _commands;

    /** <summary>Delivers the core's events, such as a quit request.</summary> */
    private readonly IEventBus _coreEvents;

    /** <summary>Hands the work posted from other threads to this loop while it runs.</summary> */
    private readonly EditorLoop _loop;

    /** <summary>Holds the input settings.</summary> */
    private readonly ISettings _settings;

    /** <summary>What to draw.</summary> */
    private readonly IWorkbench _workbench;

    /** <summary>The colors the terminal supports.</summary> */
    private readonly TerminalColors _colors;

    /** <summary>Creates the key sequence and escape timers.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<TerminalFrontend> _logger;

    /** <summary>Turns input bytes into keys and other input.</summary> */
    private readonly TerminalInputParser _parser = new();

    /** <summary>The events parsed from one read, reused.</summary> */
    private readonly List<TerminalInput> _parsed = [];

    /** <summary>Events waiting for the loop; the loop blocks here while nothing happens.</summary> */
    private readonly BlockingCollection<FrontendEvent> _events = new(new ConcurrentQueue<FrontendEvent>());

    /** <summary>The size of the last frame drawn: a different size means a new frame, and is logged once.</summary> */
    private TerminalSize _drawnSize;

    /** <summary>Ends the key sequence in progress after its timeout; null when none is waiting.</summary> */
    private ITimer? _sequenceTimer;

    /** <summary>Counts the sequence timers started, so a timer replaced just as it fired is ignored.</summary> */
    private int _sequenceGeneration;

    /** <summary>Resolves input waiting for the rest of an escape sequence; null when none waits.</summary> */
    private ITimer? _escapeTimer;

    /** <summary>Counts the escape timers started, so a timer replaced just as it fired is ignored.</summary> */
    private int _escapeGeneration;

    /** <summary>True once the terminal answered the kitty keyboard protocol query.</summary> */
    private bool _keyboardProtocolSupported;

    /** <summary>True once the terminal answered the device attributes query, which ends the protocol detection.</summary> */
    private bool _terminalAnswered;

    /** <summary>Spectre.Tui's terminal over the session; null until the loop runs.</summary> */
    private SessionTerminal? _terminal;

    /** <summary>Draws frames, writing only what changed since the last; null until the first frame and when the next must repaint everything.</summary> */
    private SpectreRenderer? _renderer;

    /** <summary>The version of the workbench snapshot the last frame showed.</summary> */
    private long _drawnVersion = -1;

    /** <summary>True after a resume: write the enter sequence again before the next frame.</summary> */
    private bool _takeScreenBack;

    /**
    * <summary>
    * Creates the frontend.
    * </summary>
    * <param name="device">The operating system terminal.</param>
    * <param name="session">The full-screen lifecycle built on the device.</param>
    * <param name="keys">Turns key presses into commands.</param>
    * <param name="commands">Runs the quit command when Ctrl+Q has no binding that can run.</param>
    * <param name="coreEvents">Delivers the core's events.</param>
    * <param name="loop">Hands the work posted from other threads to this loop while it runs.</param>
    * <param name="settings">Holds the input settings (<see cref="InputSettings"/>).</param>
    * <param name="workbench">What to draw.</param>
    * <param name="colors">The colors the terminal supports.</param>
    * <param name="time">Creates the key sequence and escape timers.</param>
    * <param name="logger">The log.</param>
    */
    public TerminalFrontend(ITerminalDevice device, TerminalSession session, IKeyInput keys, ICommandDispatcher commands, IEventBus coreEvents, EditorLoop loop, ISettings settings, IWorkbench workbench, TerminalColors colors, TimeProvider time, ILogger<TerminalFrontend> logger)
    {
        _device = device;
        _session = session;
        _keys = keys;
        _commands = commands;
        _coreEvents = coreEvents;
        _loop = loop;
        _settings = settings;
        _workbench = workbench;
        _colors = colors;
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
        using IDisposable configurationSubscription = _coreEvents.Subscribe<ConfigurationChanged>(OnConfigurationChanged);
        using IDisposable copySubscription = _coreEvents.Subscribe<TerminalCopyRequested>(copy => Post(new FrontendEvent.Callback(_ => CopyToTerminal(copy.Text), null)));

        // The device registers its signal handlers here, before raw mode (findings/0006)
        _device.StartListening(this);
        try
        {
            FrontendSynchronizationContext context = new(Post);
            SynchronizationContext.SetSynchronizationContext(context);
            _loop.Attach(context);
            _session.Enter();
            _terminal = new SessionTerminal(_session, _device, _colors.System);
            using CancellationTokenRegistration stopRegistration = stop.Register(() => Post(new FrontendEvent.StopRequested()));
            LogStarted();

            // The first frame comes first, so termde appears at once; the terminal answers the query meanwhile
            FrontendExitReason reason = Draw() && StartInputReports() ? HandleEventsUntilExit() : FrontendExitReason.TerminalClosed;
            LogStopped(reason);
            return reason;
        }
        finally
        {
            // Give the terminal back first; stopping the input thread can take a moment
            _session.Restore();
            _terminal?.Dispose();
            _terminal = null;
            _renderer = null;
            _loop.Detach();
            _device.StopListening();
            StopSequenceTimer();
            StopEscapeTimer();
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
        StopEscapeTimer();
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
    * Waits for events and handles them in order. When none is left waiting, it draws a frame
    * if the workbench or the size changed, so a burst of events costs one frame. A frame that
    * cannot be written means the terminal is gone, which ends the loop like the end of input
    * does.
    * </summary>
    * <returns>Why the loop ended.</returns>
    */
    private FrontendExitReason HandleEventsUntilExit()
    {
        while (true)
        {
            if (HandleEvent(_events.Take()) is { } reason)
            {
                return reason;
            }

            if (_events.Count == 0 && !Draw())
            {
                return FrontendExitReason.TerminalClosed;
            }
        }
    }

    /**
    * <summary>
    * Handles one event.
    * </summary>
    * <param name="frontendEvent">The event.</param>
    * <returns>Why the loop ends, or null when it goes on.</returns>
    */
    private FrontendExitReason? HandleEvent(FrontendEvent frontendEvent)
    {
        switch (frontendEvent)
        {
            case FrontendEvent.Input input:
                HandleInput(input.Bytes);
                break;

            // A timer replaced by a later key may still fire; only the latest one counts
            case FrontendEvent.SequenceTimedOut timedOut when timedOut.Generation == _sequenceGeneration:
                _keys.EndPending();
                ScheduleSequenceTimeout();
                break;

            case FrontendEvent.EscapeTimedOut timedOut when timedOut.Generation == _escapeGeneration:
                _escapeTimer?.Dispose();
                _escapeTimer = null;
                _parser.Flush(_parsed);
                HandleParsed();
                ScheduleSequenceTimeout();
                break;

            case FrontendEvent.Callback callback:
                RunCallback(callback);
                break;

            // The terminal may have cut or moved what was on screen: the next frame repaints everything
            case FrontendEvent.Resized:
                _renderer = null;
                break;

            // A hang-up sends SIGCONT along with SIGHUP, so this can arrive after the terminal is gone
            case FrontendEvent.Resumed:
                _takeScreenBack = true;
                _renderer = null;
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

        return null;
    }

    /**
    * <summary>
    * Turns on the mouse reports (unless turned off in the settings) and asks whether the
    * terminal supports the kitty keyboard protocol; the answer arrives as input.
    * </summary>
    * <returns>False when the terminal is gone.</returns>
    */
    private bool StartInputReports()
    {
        try
        {
            _session.SetMouseReporting(_settings.GetValue(InputSettings.Mouse));
            _session.Write(TerminalSequences.QueryKeyboardProtocol);
            return true;
        }
        catch (IOException exception)
        {
            LogTerminalGone(exception);
            return false;
        }
    }

    /**
    * <summary>
    * Parses input and handles what it contains, then starts or stops the escape timer and
    * the timer of the key sequence in progress.
    * </summary>
    * <param name="bytes">The bytes read.</param>
    */
    private void HandleInput(byte[] bytes)
    {
        StopEscapeTimer();
        _parser.Parse(bytes, _parsed);
        HandleParsed();
        if (_parser.HasPending)
        {
            long milliseconds = _settings.GetValue(InputSettings.EscapeTimeout);
            if (milliseconds > 0)
            {
                int generation = _escapeGeneration;
                _escapeTimer = _time.CreateTimer(_ => Post(new FrontendEvent.EscapeTimedOut(generation)), null, TimeSpan.FromMilliseconds(milliseconds), Timeout.InfiniteTimeSpan);
            }
            else
            {
                _parser.Flush(_parsed);
                HandleParsed();
            }
        }

        ScheduleSequenceTimeout();
    }

    /**
    * <summary>
    * Handles the parsed input, in order, and forgets it: keys go to the key bindings, pasted
    * text and focus changes are published, and replies complete the keyboard protocol
    * detection.
    * </summary>
    */
    private void HandleParsed()
    {
        foreach (TerminalInput input in _parsed)
        {
            switch (input)
            {
                case TerminalInput.Key key:
                    _keys.Press(key.Chord);
                    break;

                case TerminalInput.Paste paste:
                    // A paste is not keys: the sequence in progress ends before it
                    _keys.EndPending();
                    LogPasted(paste.Text.Length);
                    _coreEvents.Publish(new TextPasted(paste.Text));
                    break;

                case TerminalInput.Focus focus:
                    LogFocusChanged(focus.HasFocus);
                    _coreEvents.Publish(new TerminalFocusChanged(focus.HasFocus));
                    break;

                case TerminalInput.Mouse mouse:
                    LogMouse(mouse.Action, mouse.Button, mouse.Column, mouse.Row, mouse.Modifiers);
                    _workbench.HandleMouse(new MouseEvent(mouse.Action, mouse.Button, mouse.Column, mouse.Row, mouse.Modifiers));
                    break;

                case TerminalInput.KeyboardProtocolReply reply when !_terminalAnswered:
                    _keyboardProtocolSupported = true;
                    bool use = _settings.GetValue(InputSettings.KittyKeyboard);
                    LogKeyboardProtocol(reply.Flags, use ? "using it" : "not using it (input.kitty-keyboard is false)");
                    TrySetKeyboardProtocol(use);
                    break;

                case TerminalInput.DeviceAttributesReply attributes when !_terminalAnswered:
                    _terminalAnswered = true;
                    if (!_keyboardProtocolSupported)
                    {
                        LogNoKeyboardProtocol(attributes.Attributes);
                    }

                    break;

                case TerminalInput.Unrecognized unrecognized:
                    LogUnrecognized(unrecognized.Text);
                    break;

                default:
                    break;
            }
        }

        _parsed.Clear();
    }

    /**
    * <summary>
    * Applies changed input settings: mouse reports and the keyboard protocol turn on or off
    * at once. The escape timeout is read each time it is needed.
    * </summary>
    * <param name="changed">The settings that changed.</param>
    */
    private void OnConfigurationChanged(ConfigurationChanged changed)
    {
        try
        {
            if (changed.Keys.Contains(InputSettings.Mouse.Key))
            {
                _session.SetMouseReporting(_settings.GetValue(InputSettings.Mouse));
            }
        }
        catch (IOException exception)
        {
            // The next frame finds the terminal gone and ends the loop
            LogTerminalGone(exception);
        }

        if (changed.Keys.Contains(InputSettings.KittyKeyboard.Key) && _keyboardProtocolSupported)
        {
            TrySetKeyboardProtocol(_settings.GetValue(InputSettings.KittyKeyboard));
        }
    }

    /**
    * <summary>
    * Puts copied text on the terminal's clipboard with OSC 52, between frames, for a session
    * without a clipboard tool (<see cref="TerminalCopyRequested"/>).
    * </summary>
    * <param name="text">The text.</param>
    */
    private void CopyToTerminal(string text)
    {
        try
        {
            _session.Write(TerminalSequences.SetClipboard(text));
        }
        catch (IOException exception)
        {
            // The next frame finds the terminal gone and ends the loop
            LogTerminalGone(exception);
        }
    }

    /**
    * <summary>
    * Turns the keyboard protocol on or off, logging a terminal that is gone.
    * </summary>
    * <param name="on">True to turn it on.</param>
    */
    private void TrySetKeyboardProtocol(bool on)
    {
        try
        {
            _session.SetKeyboardProtocol(on);
        }
        catch (IOException exception)
        {
            LogTerminalGone(exception);
        }
    }

    /**
    * <summary>
    * Stops the escape timer, so a timeout already queued is ignored.
    * </summary>
    */
    private void StopEscapeTimer()
    {
        _escapeGeneration++;
        _escapeTimer?.Dispose();
        _escapeTimer = null;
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
    * or the quit command is missing. It runs the quit command first, as a program would, so
    * unsaved changes are still asked about; only when that command is missing or disabled
    * does it quit at once. Not while a dialog is open, though, which holds the quit command
    * back as it does every other: the dialog is the way out, with Escape, and pressing
    * Ctrl+Q again at a question about unsaved changes must not lose them.
    * </summary>
    * <param name="notBound">The keys without a binding.</param>
    */
    private void OnKeysNotBound(KeysNotBound notBound)
    {
        if (notBound.Keys == QuitKeys && _workbench.Current.Dialog is null)
        {
            _ = QuitWithoutABindingAsync();
        }
    }

    /**
    * <summary>
    * Runs the quit command for Ctrl+Q without a binding, and quits at once when it cannot
    * run. One that runs quits, or not, as the user answers its question; one that fails
    * quits too, as from a key.
    * </summary>
    * <returns>A task that completes when the command ended.</returns>
    */
    private async Task QuitWithoutABindingAsync()
    {
        CommandResult result = await _commands.ExecuteAsync(ApplicationCommands.QuitId, source: CommandSource.Program);
        if (result.Outcome is not (CommandOutcome.Succeeded or CommandOutcome.Canceled))
        {
            LogQuittingAnyway($"ctrl+q has no binding that can run, and the quit command ended with {result.Outcome}");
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
    * Draws a frame when the workbench or the terminal size changed since the last one, or
    * when the screen must be repainted (the first frame, and after a resize or a resume,
    * which first takes the screen back). The frontend tells the workbench the window's size,
    * which the workbench lays out, before taking its snapshot.
    * </summary>
    * <returns>True when the frame was written or nothing needed drawing; false when the terminal is gone.</returns>
    */
    private bool Draw()
    {
        try
        {
            if (_takeScreenBack)
            {
                _takeScreenBack = false;
                _session.Resume();
            }

            TerminalSize size = _device.Size;
            _workbench.SetWindowSize(size.Width, size.Height);
            WorkbenchView view = _workbench.Current;
            if (_renderer is not null && view.Version == _drawnVersion && size == _drawnSize)
            {
                return true;
            }

            if (size != _drawnSize)
            {
                LogDrawingSize(size.Width, size.Height);
            }

            if (_renderer is null)
            {
                // A new renderer compares the first frame with a blank screen, so the screen must be blank
                _session.Write(TerminalSequences.ClearScreen);
                _renderer = new SpectreRenderer(_terminal!);
                _renderer.NoTargetFps();
                _terminal!.ForgetCursorStyle();
            }

            if (view.Cursor is { } cursor)
            {
                _terminal!.SetCursorStyle(cursor.Shape, cursor.Blinking);
            }

            _renderer.Draw((context, _) => WorkbenchRenderer.Render(context, view));
            _drawnVersion = view.Version;
            _drawnSize = size;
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
    * <summary>Logs input that was not recognized or that termde does not use.</summary>
    * <param name="text">The bytes, readable.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Skipped input termde does not use: {Text}")]
    private partial void LogUnrecognized(string text);

    /**
    * <summary>Logs a paste.</summary>
    * <param name="length">Its length in UTF-16 code units.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Pasted {Length} characters")]
    private partial void LogPasted(int length);

    /**
    * <summary>Logs a focus change.</summary>
    * <param name="hasFocus">True when the terminal gained the focus.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Terminal focus: {HasFocus}")]
    private partial void LogFocusChanged(bool hasFocus);

    /**
    * <summary>Logs a mouse report.</summary>
    * <param name="action">What happened.</param>
    * <param name="button">The button or wheel direction.</param>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    * <param name="modifiers">The modifiers held.</param>
    */
    [LoggerMessage(Level = LogLevel.Trace, Message = "Mouse {Action} {Button} at column {Column}, row {Row} ({Modifiers})")]
    private partial void LogMouse(MouseAction action, MouseButton button, int column, int row, KeyModifiers modifiers);

    /**
    * <summary>Logs that the terminal supports the kitty keyboard protocol.</summary>
    * <param name="flags">The flags it reported.</param>
    * <param name="decision">Whether termde uses it.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "The terminal supports the kitty keyboard protocol (flags {Flags}): {Decision}")]
    private partial void LogKeyboardProtocol(int flags, string decision);

    /**
    * <summary>Logs that the terminal does not support the kitty keyboard protocol.</summary>
    * <param name="attributes">The device attributes it reported.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "The terminal does not support the kitty keyboard protocol (device attributes {Attributes}); some chords cannot be told apart")]
    private partial void LogNoKeyboardProtocol(string attributes);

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
