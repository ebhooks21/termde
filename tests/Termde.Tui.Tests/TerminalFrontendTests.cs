/**
* TerminalFrontendTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for TerminalFrontend's event loop: how each event is handled, how the loop
* ends, that the terminal is always given back, that keys run their bindings (Ctrl+Q the quit
* command, which quits even when it fails, as from the menu or the palette, but not without a
* binding or while a dialog is open), that key sequences time out, that asynchronous commands
* continue on the loop thread, and that frames show the workbench, drawn only when it or the
* size changed.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Events;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Threading;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;
using Termde.Tui.Input;
using Termde.Tui.Rendering;
using Termde.Tui.Terminal;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="TerminalFrontend"/>. Each test runs the loop on a background task,
* waits for the first frame, sends events the way the device's threads would, and checks
* how the loop ended.
* </summary>
*/
public sealed class TerminalFrontendTests : IDisposable
{
    /** <summary>How long a test waits for the loop to end.</summary> */
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(5);

    /** <summary>The byte the terminal sends for Ctrl+Q.</summary> */
    private const byte CtrlQ = 0x11;

    /** <summary>The first line of the hints in the empty editor area.</summary> */
    private static readonly string ProductLine = $"{Termde.Core.ProductInfo.Name} {Termde.Core.ProductInfo.Version}";

    /** <summary>The editor area's first column in the default layout of an 80-column screen, right of the icon bar and side panel.</summary> */
    private static readonly int EditorColumn = WorkbenchLayoutCalculator.IconBarWidth + WorkbenchLayoutCalculator.DefaultSidePanelWidth;

    /** <summary>The fake terminal under the frontend.</summary> */
    private readonly FakeTerminalDevice _device = new();

    /** <summary>The core's event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The command registry, empty until a test registers commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The key bindings, with termde's defaults in the default layer.</summary> */
    private readonly Keymap _keymap;

    /** <summary>The time the key sequence timer runs on.</summary> */
    private readonly FakeTimeProvider _time = new();

    /** <summary>Hands work from other threads to the frontend's loop.</summary> */
    private readonly EditorLoop _loop = new();

    /** <summary>The settings, at their defaults until a test sets them.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The notifications, on the fake clock.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>What the frontend draws.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The frontend under test.</summary> */
    private readonly TerminalFrontend _frontend;

    /**
    * <summary>
    * Creates a frontend over a fake terminal, with the real command, key binding, and
    * workbench services and termde's default bindings (whose commands each test registers as
    * it needs).
    * </summary>
    */
    public TerminalFrontendTests()
    {
        TerminalSession session = new(_device, NullLogger<TerminalSession>.Instance);
        _notifications = new NotificationService(_events, _time, NullLogger<NotificationService>.Instance);
        ContextKeys context = new(_events);
        CommandDispatcher dispatcher = new(_registry, context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keymap = new Keymap(_registry, _events, NullLogger<Keymap>.Instance);
        _keymap.SetLayer(KeymapLayer.Default, new ApplicationCommands(_events).GetKeyBindings());
        KeyInput keys = new(_keymap, dispatcher, context, _events, _settings, NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(_loop, _events, context, _notifications, _keymap, _registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles("/config.toml", "/workspace", "/home"), _time);
        _frontend = new TerminalFrontend(_device, session, keys, _events, _loop, _settings, _workbench, new TerminalColors(Spectre.Console.ColorSystem.Standard), _time, NullLogger<TerminalFrontend>.Instance);
    }

    /**
    * <summary>
    * Disposes the frontend and the workbench.
    * </summary>
    */
    public void Dispose()
    {
        _frontend.Dispose();
        _workbench.Dispose();
    }

    /**
    * <summary>
    * Ctrl+Q ends the loop; other input does not. The terminal is given back.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CtrlQQuits()
    {
        RegisterApplicationCommands();
        List<CommandExecuted> executed = [];
        using IDisposable recording = _events.Subscribe<CommandExecuted>(executed.Add);
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.Listener!.OnInput("x\u0003"u8);
        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.Equal([new CommandExecuted(ApplicationCommands.QuitId, CommandSource.KeyBinding, CommandOutcome.Succeeded)], executed);
        AssertTerminalGivenBack();
    }

    /**
    * <summary>
    * A quit command run from Ctrl+Q that fails still quits, since every way out runs that
    * command.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CtrlQQuitsWhenTheQuitCommandFails()
    {
        _registry.Register(QuitCommand(CommandDefinition.Run(_ => throw new InvalidOperationException("broken quit"))));
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * A quit command that fails run from the menu or the command palette quits too, as from a
    * key; run by code, it does not, since its failure is the code's to handle.
    * </summary>
    * <param name="source">Where the quit command was run from.</param>
    * <param name="quits">Whether termde quits.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData(CommandSource.Menu, true)]
    [InlineData(CommandSource.Palette, true)]
    [InlineData(CommandSource.Program, false)]
    public async Task AFailedQuitCommandQuitsWhenTheUserRanIt(CommandSource source, bool quits)
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        _loop.Post(() => _events.Publish(new CommandExecuted(ApplicationCommands.QuitId, source, CommandOutcome.Failed)));

        if (!quits)
        {
            // Had it quit, the loop would have ended before running the work posted behind it
            WaitUntilTheLoopHasHandledEverything();
            Assert.False(run.IsCompleted);
            _loop.Post(() => _events.Publish(new QuitRequested()));
        }

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Ctrl+Q without a binding that can run does nothing, as any such key does, now that the
    * menus and the command palette reach Quit: when the quit command is missing, disabled, or
    * its binding was removed, termde keeps running.
    * </summary>
    * <param name="problem">What is wrong: "missing", "unbound", or "disabled".</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData("missing")]
    [InlineData("unbound")]
    [InlineData("disabled")]
    public async Task CtrlQWithoutABindingDoesNothing(string problem)
    {
        int runs = 0;
        switch (problem)
        {
            case "unbound":
                _registry.Register(QuitCommand(CommandDefinition.Run(_ => runs++)));
                _keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "ctrl+q", Command = "-app.quit" }]);
                break;

            case "disabled":
                _registry.Register(QuitCommand(CommandDefinition.Run(_ => runs++)) with { Enablement = "false" });
                break;

            default:
                break;
        }

        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        // Had Ctrl+Q quit, the loop would have ended before running the work posted behind it
        _device.Listener!.OnInput([CtrlQ]);
        WaitUntilTheLoopHasHandledEverything();
        Assert.False(run.IsCompleted);
        Assert.Equal(0, runs);

        _loop.Post(() => _events.Publish(new QuitRequested()));
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * While a dialog is open, Ctrl+Q waits like every other command; once the dialog is
    * answered, it quits.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CtrlQWaitsForAnOpenDialog()
    {
        RegisterApplicationCommands();
        DialogCommands dialogs = new(_workbench);
        foreach (CommandDefinition command in dialogs.GetCommands())
        {
            _registry.Register(command);
        }

        _keymap.SetLayer(KeymapLayer.Default, [.. new ApplicationCommands(_events).GetKeyBindings(), .. dialogs.GetKeyBindings()]);
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        Task<string?> answer = _workbench.ConfirmAsync(new Confirmation { Title = "Question", Message = "Go on?", Buttons = [new DialogButton("yes", "Yes")] }, TestContext.Current.CancellationToken);
        WaitUntilTheLoopHasHandledEverything();
        Assert.NotNull(_workbench.Current.Dialog);

        // Had Ctrl+Q quit, the loop would have ended before running the work posted behind it
        _device.Listener!.OnInput([CtrlQ]);
        WaitUntilTheLoopHasHandledEverything();
        Assert.False(run.IsCompleted);

        _device.Listener!.OnInput("\r"u8);
        Assert.Equal("yes", await answer.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        _device.Listener!.OnInput([CtrlQ]);
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Keys run the commands bound to them, on the loop thread, and Ctrl+Q bound to another
    * command does not quit.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task KeysRunTheirBindings()
    {
        List<string> ran = [];
        int loopThread = 0;
        _registry.Register(TestCommand("test.first", () => ran.Add($"first on {Environment.CurrentManagedThreadId}")));
        _registry.Register(TestCommand("test.second", () =>
        {
            ran.Add($"second on {Environment.CurrentManagedThreadId}");
            _events.Publish(new QuitRequested());
        }));
        _keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+q", Command = "test.first" },
            new KeyBindingDefinition { Keys = "Z", Command = "test.second" },
        ]);

        Task<FrontendExitReason> run = Task.Run(
            () =>
            {
                loopThread = Environment.CurrentManagedThreadId;
                return _frontend.Run(TestContext.Current.CancellationToken);
            },
            TestContext.Current.CancellationToken);
        WaitForFirstFrame();
        _device.Listener!.OnInput([CtrlQ]);
        _device.Listener!.OnInput("aZ"u8);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.Equal([$"first on {loopThread}", $"second on {loopThread}"], ran);
    }

    /**
    * <summary>
    * Work posted to the editor loop runs on the loop thread: work posted before the loop
    * started runs when it starts, work posted from another thread while it runs runs next,
    * and work posted after it ended is dropped.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task TheEditorLoopRunsWorkOnTheLoopThread()
    {
        List<string> ran = [];
        int loopThread = 0;
        _loop.Post(() => ran.Add($"early on {Environment.CurrentManagedThreadId}"));

        Task<FrontendExitReason> run = Task.Run(
            () =>
            {
                loopThread = Environment.CurrentManagedThreadId;
                return _frontend.Run(TestContext.Current.CancellationToken);
            },
            TestContext.Current.CancellationToken);
        WaitForFirstFrame();
        await Task.Run(
            () => _loop.Post(() =>
            {
                ran.Add($"later on {Environment.CurrentManagedThreadId}");
                _events.Publish(new QuitRequested());
            }),
            TestContext.Current.CancellationToken);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        _loop.Post(() => ran.Add("too late"));
        Assert.Equal([$"early on {loopThread}", $"later on {loopThread}"], ran);
    }

    /**
    * <summary>
    * After the first frame the frontend turns on mouse reports and asks about the kitty
    * keyboard protocol; escape sequences reach the key bindings as keys.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task EscapeSequencesReachTheKeyBindings()
    {
        List<string> ran = [];
        _registry.Register(TestCommand("test.up", () => ran.Add("up")));
        _registry.Register(TestCommand("test.altx", () => ran.Add("alt+x")));
        _registry.Register(TestCommand("test.f5", () => ran.Add("ctrl+f5")));
        _keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "up", Command = "test.up" },
            new KeyBindingDefinition { Keys = "alt+x", Command = "test.altx" },
            new KeyBindingDefinition { Keys = "ctrl+f5", Command = "test.f5" },
        ]);
        RegisterApplicationCommands();

        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        Assert.True(_device.WaitForOutput(TerminalSequences.EnableMouse + TerminalSequences.QueryKeyboardProtocol));
        _device.Listener!.OnInput("\e[A\ex\e[15;5~"u8);
        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.Equal(["up", "alt+x", "ctrl+f5"], ran);
        AssertTerminalGivenBack();
    }

    /**
    * <summary>
    * A lone Escape waits for the escape timeout before it counts as the Escape key, and
    * input arriving meanwhile completes its sequence instead.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ALoneEscapeWaitsForTheEscapeTimeout()
    {
        List<string> ran = [];
        _registry.Register(TestCommand("test.escape", () => ran.Add("escape")));
        _registry.Register(TestCommand("test.up", () => ran.Add("up")));
        _keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "escape", Command = "test.escape" },
            new KeyBindingDefinition { Keys = "up", Command = "test.up" },
        ]);
        RegisterApplicationCommands();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        // A sequence split between reads, inside the timeout
        _device.Listener!.OnInput("\e"u8);
        WaitUntilTheLoopHasHandledEverything();
        _time.Advance(TimeSpan.FromMilliseconds(40));
        _device.Listener!.OnInput("[A"u8);
        WaitUntilTheLoopHasHandledEverything();
        Assert.Equal(["up"], ran);

        // A lone Escape, resolved by the timeout
        _device.Listener!.OnInput("\e"u8);
        WaitUntilTheLoopHasHandledEverything();
        _time.Advance(TimeSpan.FromMilliseconds(49));
        WaitUntilTheLoopHasHandledEverything();
        Assert.Equal(["up"], ran);
        _time.Advance(TimeSpan.FromMilliseconds(1));
        WaitUntilTheLoopHasHandledEverything();
        Assert.Equal(["up", "escape"], ran);

        // With the timeout at 0, a lone Escape counts at once
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [InputSettings.EscapeTimeout.Key] = 0L });
        _device.Listener!.OnInput("\e"u8);
        WaitUntilTheLoopHasHandledEverything();
        Assert.Equal(["up", "escape", "escape"], ran);

        _device.Listener!.OnInput([CtrlQ]);
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * When the terminal answers the protocol query, the kitty keyboard protocol is pushed, its
    * keys are understood, and it is popped before the terminal is given back; changing the
    * setting turns it off and on at once, as it does mouse reports.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task TheKittyKeyboardProtocolIsUsedWhenSupported()
    {
        List<string> ran = [];
        _registry.Register(TestCommand("test.save", () => ran.Add("ctrl+shift+s")));
        _keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "ctrl+shift+s", Command = "test.save" }]);
        RegisterApplicationCommands();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        int mark = _device.Output.Length;
        _device.Listener!.OnInput("\e[?0u\e[?62;22c"u8);
        Assert.True(_device.WaitForOutput(TerminalSequences.PushKeyboardProtocol, mark));
        _device.Listener!.OnInput("\e[115;6u"u8);
        WaitUntilTheLoopHasHandledEverything();
        Assert.Equal(["ctrl+shift+s"], ran);

        mark = _device.Output.Length;
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [InputSettings.KittyKeyboard.Key] = false, [InputSettings.Mouse.Key] = false });
        _loop.Post(() => _events.Publish(new ConfigurationChanged([InputSettings.KittyKeyboard.Key, InputSettings.Mouse.Key])));
        Assert.True(_device.WaitForOutput(TerminalSequences.DisableMouse + TerminalSequences.PopKeyboardProtocol, mark));

        mark = _device.Output.Length;
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>());
        _loop.Post(() => _events.Publish(new ConfigurationChanged([InputSettings.KittyKeyboard.Key, InputSettings.Mouse.Key])));
        Assert.True(_device.WaitForOutput(TerminalSequences.EnableMouse + TerminalSequences.PushKeyboardProtocol, mark));

        _device.Listener!.OnInput("\e[113;5u"u8);
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.EndsWith(TerminalSequences.PopKeyboardProtocol + TerminalSequences.Leave, _device.Output, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A terminal that answers only the device attributes query does not get the protocol,
    * and a reply arriving after it is ignored; with the setting off, a supporting terminal
    * does not get it either.
    * </summary>
    * <param name="setting">The value of input.kitty-keyboard.</param>
    * <param name="replies">What the terminal answers.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData(true, "\e[?62;22c\e[?1u")]
    [InlineData(false, "\e[?0u\e[?62;22c")]
    public async Task TheKittyKeyboardProtocolIsNotUsedOtherwise(bool setting, string replies)
    {
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [InputSettings.KittyKeyboard.Key] = setting });
        RegisterApplicationCommands();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.Listener!.OnInput(System.Text.Encoding.UTF8.GetBytes(replies));
        WaitUntilTheLoopHasHandledEverything();
        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(TerminalSequences.PushKeyboardProtocol, _device.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(TerminalSequences.PopKeyboardProtocol, _device.Output, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Pasted text and focus changes are published, not typed: a paste ends the key sequence
    * in progress first, and its keys run no bindings. With input.mouse off, mouse reports
    * stay off.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task PasteAndFocusArePublished()
    {
        List<string> happened = [];
        using IDisposable pasted = _events.Subscribe<TextPasted>(paste => happened.Add($"pasted: {paste.Text}"));
        using IDisposable focus = _events.Subscribe<TerminalFocusChanged>(changed => happened.Add($"focus: {changed.HasFocus}"));
        using IDisposable notBound = _events.Subscribe<KeysNotBound>(keys => happened.Add($"not bound: {keys.Keys}"));
        _registry.Register(TestCommand("test.gg", () => happened.Add("run: g g")));
        _keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "g g", Command = "test.gg" }]);
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [InputSettings.Mouse.Key] = false });
        RegisterApplicationCommands();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.Listener!.OnInput("g\e[200~g g\u0011\e[201~\e[O\e[I"u8);
        WaitUntilTheLoopHasHandledEverything();
        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.Equal(["not bound: g", "pasted: g g\u0011", "focus: False", "focus: True"], happened);
        Assert.DoesNotContain(TerminalSequences.EnableMouse, _device.Output, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A key sequence in progress ends after the sequence timeout, which each key restarts:
    * with "a" and "a b c" bound, "a b" followed by silence runs "a", then reports "b".
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ASequenceEndsAfterItsTimeout()
    {
        List<string> happened = [];
        using IDisposable notBound = _events.Subscribe<KeysNotBound>(keys =>
        {
            happened.Add($"not bound: {keys.Keys}");
            _events.Publish(new QuitRequested());
        });
        _registry.Register(TestCommand("test.a", () => happened.Add("run: test.a")));
        _registry.Register(TestCommand("test.abc", () => happened.Add("run: test.abc")));
        _keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "a", Command = "test.a" },
            new KeyBindingDefinition { Keys = "a b c", Command = "test.abc" },
        ]);
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.Listener!.OnInput("a"u8);
        WaitUntilTheLoopHasHandledEverything();
        _time.Advance(TimeSpan.FromMilliseconds(900));
        _device.Listener!.OnInput("b"u8);
        WaitUntilTheLoopHasHandledEverything();
        _time.Advance(TimeSpan.FromMilliseconds(900));
        WaitUntilTheLoopHasHandledEverything();
        Assert.Empty(happened);

        _time.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.Equal(["run: test.a", "not bound: b"], happened);
    }

    /**
    * <summary>
    * A quit request published by the core, from any thread, ends the loop.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task QuitRequestFromTheCoreEndsTheLoop()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        await Task.Run(() => _events.Publish(new QuitRequested()), TestContext.Current.CancellationToken);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Text the core copies without a clipboard tool goes to the terminal's clipboard with
    * OSC 52, as UTF-8 in base64, even when the copy is published from another thread.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CopiesGoToTheTerminalsClipboard()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        await Task.Run(() => _events.Publish(new TerminalCopyRequested("héllo\n")), TestContext.Current.CancellationToken);

        Assert.True(_device.WaitForOutput("\e]52;c;aMOpbGxvCg==\e\\"));
        Assert.Equal("\e]52;c;aMOpbGxvCg==\e\\", TerminalSequences.SetClipboard("héllo\n"));
        _events.Publish(new QuitRequested());
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * A command started from the loop runs on the loop thread, continues on it after an
    * await, and the loop's synchronization context is removed when the loop ends.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task AsynchronousCommandsContinueOnTheLoopThread()
    {
        int beforeAwait = 0;
        int afterAwait = 0;
        _registry.Register(QuitCommand(async (_, _) =>
        {
            beforeAwait = Environment.CurrentManagedThreadId;
            await Task.Delay(20, TestContext.Current.CancellationToken);
            afterAwait = Environment.CurrentManagedThreadId;
            _events.Publish(new QuitRequested());
        }));
        int loopThread = 0;
        SynchronizationContext? contextAfterRun = new();

        Task<FrontendExitReason> run = Task.Run(
            () =>
            {
                loopThread = Environment.CurrentManagedThreadId;
                FrontendExitReason reason = _frontend.Run(TestContext.Current.CancellationToken);
                contextAfterRun = SynchronizationContext.Current;
                return reason;
            },
            TestContext.Current.CancellationToken);
        WaitForFirstFrame();
        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        Assert.Equal(loopThread, beforeAwait);
        Assert.Equal(loopThread, afterAwait);
        Assert.Null(contextAfterRun);
    }

    /**
    * <summary>
    * Work posted to the loop that throws is logged, and the loop keeps running.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task FailingPostedWorkDoesNotEndTheLoop()
    {
        _registry.Register(QuitCommand(CommandDefinition.Run(_ =>
        {
            SynchronizationContext loop = SynchronizationContext.Current!;
            loop.Post(_ => throw new InvalidOperationException("posted work failed"), null);
            loop.Post(_ => _events.Publish(new QuitRequested()), null);
        })));
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * The loop's synchronization context queues posted work as loop events, is its own
    * copy, and refuses synchronous calls, which could wait forever once the loop has ended.
    * </summary>
    */
    [Fact]
    public void SynchronizationContextQueuesWork()
    {
        List<object> posted = [];
        FrontendSynchronizationContext context = new(posted.Add);

        context.Post(_ => { }, "state");

        Assert.Equal("state", Assert.IsType<FrontendEvent.Callback>(Assert.Single(posted)).State);
        Assert.Same(context, context.CreateCopy());
        Assert.Throws<NotSupportedException>(() => context.Send(_ => { }, null));
    }

    /**
    * <summary>
    * The device starts listening (registering its signal handlers) before raw mode is
    * entered, and the terminal is restored before the device stops listening.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ListensBeforeRawModeAndRestoresBeforeStopping()
    {
        RegisterApplicationCommands();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        _device.Listener!.OnInput([CtrlQ]);
        await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken);

        IReadOnlyList<string> calls = _device.Calls;
        Assert.Equal("listen", calls[0]);
        Assert.Equal("raw", calls[1]);
        Assert.Equal(["restore", "stop"], calls.Skip(calls.Count - 2));
    }

    /**
    * <summary>
    * Canceling the stop token (the host stopping after a termination signal) ends the loop.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StopRequestEndsTheLoop()
    {
        using CancellationTokenSource stop = new();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(stop.Token);

        await stop.CancelAsync();

        Assert.Equal(FrontendExitReason.StopRequested, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        AssertTerminalGivenBack();
    }

    /**
    * <summary>
    * The end of input (the terminal hung up) ends the loop.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task InputClosedEndsTheLoop()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.Listener!.OnInputClosed();

        Assert.Equal(FrontendExitReason.TerminalClosed, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        AssertTerminalGivenBack();
    }

    /**
    * <summary>
    * The first frame shows the empty editor area's hints in the middle; the key bindings
    * view opens on its tab and closes with its default keys, and the status bar shows the
    * sequence in progress meanwhile, then the lines the view shows.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task FramesShowTheWorkbench()
    {
        RegisterApplicationCommands();
        using KeyBindingsView bindingsView = new(_workbench, _keymap, _registry, _events, _loop);
        WorkbenchCommands viewCommands = new(_workbench);
        foreach (CommandDefinition command in bindingsView.GetCommands().Concat(viewCommands.GetCommands()))
        {
            _registry.Register(command);
        }

        _keymap.SetLayer(KeymapLayer.Default, [.. new ApplicationCommands(_events).GetKeyBindings(), .. bindingsView.GetKeyBindings(), .. viewCommands.GetKeyBindings()]);
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        // 80x24: the editor area takes columns 36 to 79 of rows 1 to 22, with 4 lines of hints from row 10
        TerminalScreen screen = _device.Screen;
        Assert.Equal(new string(' ', (80 - EditorColumn - ProductLine.Length) / 2) + ProductLine, From(screen.Row(10), EditorColumn));
        Assert.Equal("Show Key Bindings  ctrl+k ctrl+s", From(screen.Row(12), EditorColumn).Trim());
        Assert.Equal("Quit  ctrl+q", From(screen.Row(13), EditorColumn).Trim());

        _device.Listener!.OnInput([0x0b]);
        AssertScreen(screen => screen.Row(23).EndsWith(" ctrl+k", StringComparison.Ordinal));
        _device.Listener!.OnInput([0x13]);
        AssertScreen(screen => From(screen.Row(1), EditorColumn).StartsWith(" Key Bindings ×", StringComparison.Ordinal) && From(screen.Row(2), EditorColumn).StartsWith("Keys ", StringComparison.Ordinal) && !screen.Row(23).Contains("ctrl+k", StringComparison.Ordinal));
        Assert.EndsWith(" 1-14 of 14", _device.Screen.Row(23), StringComparison.Ordinal);

        _device.Listener!.OnInput("\e"u8);
        WaitUntilTheLoopHasHandledEverything();
        _time.Advance(TimeSpan.FromMilliseconds(50));
        AssertScreen(screen => screen.Row(10).Contains(ProductLine, StringComparison.Ordinal) && From(screen.Row(1), EditorColumn).Length == 0);

        _device.Listener!.OnInput([CtrlQ]);
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Notifications appear as boxes above the status bar, also when posted from another
    * thread, and go when they expire.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task NotificationsAppearAndGo()
    {
        RegisterApplicationCommands();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        await Task.Run(() => _notifications.Post(NotificationSeverity.Error, "Something broke.", "Test"), TestContext.Current.CancellationToken);
        AssertScreen(screen => screen.Row(20).Contains("Error: Test", StringComparison.Ordinal) && screen.Row(21).Contains("Something broke.", StringComparison.Ordinal));

        _time.Advance(Workbench.NotificationDuration(NotificationSeverity.Error));
        AssertScreen(screen => !screen.Contains("Something broke."));

        _device.Listener!.OnInput([CtrlQ]);
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Events that change nothing on screen draw nothing: an unbound key, posted work, and a
    * timer leave the output as it was.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task NothingIsDrawnWhenNothingChanged()
    {
        RegisterApplicationCommands();
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        Assert.True(_device.WaitForOutput(TerminalSequences.QueryKeyboardProtocol));
        int length = _device.Output.Length;

        _device.Listener!.OnInput("x"u8);
        _loop.Post(() => { });
        WaitUntilTheLoopHasHandledEverything();
        WaitUntilTheLoopHasHandledEverything();

        Assert.Equal(length, _device.Output.Length);
        _device.Listener!.OnInput([CtrlQ]);
        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * A resize repaints the whole screen at the new size, from a cleared screen.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ResizeRepaintsAtTheNewSize()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        int mark = _device.Output.Length;

        _device.Size = new TerminalSize(40, 10);
        _device.Listener!.OnResized();

        // The side panel narrows to 16 columns, leaving the editor area columns 20 to 39 of rows 1 to 8; with no
        // commands registered, the hints are the product line alone, in row 4
        Assert.True(_device.WaitForOutput(TerminalSequences.ClearScreen, mark));
        AssertScreenSince(mark, 40, 10, screen => From(screen.Row(4), 20) == new string(' ', (20 - ProductLine.Length) / 2) + ProductLine);

        // No commands are registered, so the test quits for the user
        _loop.Post(() => _events.Publish(new QuitRequested()));
        await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken);
    }

    /**
    * <summary>
    * After a resume the screen is taken back (enter sequence and mouse reports), cleared,
    * and repainted.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ResumeTakesTheScreenBackAndRepaints()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        int mark = _device.Output.Length;

        _device.Listener!.OnResumed();

        Assert.True(_device.WaitForOutput(TerminalSequences.Enter + TerminalSequences.EnableMouse + TerminalSequences.ClearScreen, mark));
        AssertScreenSince(mark, 80, 24, screen => screen.Contains(ProductLine));

        // No commands are registered, so the test quits for the user
        _loop.Post(() => _events.Publish(new QuitRequested()));
        await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken);
    }

    /**
    * <summary>
    * When a frame cannot be written, the terminal is gone: the loop ends as if input had
    * closed instead of crashing. (A hang-up sends SIGCONT with SIGHUP, so the redraw after a
    * resume is often the first write to fail.)
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task FailedFrameEndsTheLoopAsTerminalClosed()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.FailWrites = true;
        _device.Listener!.OnResumed();

        Assert.Equal(FrontendExitReason.TerminalClosed, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        AssertTerminalGivenBack();
    }

    /**
    * <summary>
    * Any other exception leaves the loop, and the terminal is still given back.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task UnexpectedExceptionStillGivesTheTerminalBack()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);

        _device.SizeFailure = new InvalidOperationException("boom");
        _device.Listener!.OnResized();

        await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
        AssertTerminalGivenBack();
    }

    /**
    * <summary>
    * When raw mode cannot be entered, the exception reaches the caller and the device stops
    * listening; nothing was written to the terminal.
    * </summary>
    */
    [Fact]
    public void FailedRawModeStopsListening()
    {
        _device.FailRawMode = true;

        Assert.Throws<InvalidOperationException>(() => _frontend.Run(TestContext.Current.CancellationToken));

        Assert.Equal(["listen", "stop"], _device.Calls);
        Assert.Empty(_device.Output);
    }

    /**
    * <summary>
    * Events posted after the frontend was disposed (a signal handler that was still
    * running) are dropped without an exception.
    * </summary>
    */
    [Fact]
    public void EventsAfterDisposeAreDropped()
    {
        ITerminalDeviceListener listener = _frontend;
        _frontend.Dispose();

        listener.OnResized();
        listener.OnInput([CtrlQ]);
    }

    /**
    * <summary>
    * Creates a replacement quit command with the given handler.
    * </summary>
    * <param name="handler">The handler.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition QuitCommand(CommandHandler handler)
    {
        return new CommandDefinition { Id = ApplicationCommands.QuitId, Title = "Quit", Category = "File", Handler = handler };
    }

    /**
    * <summary>
    * Creates a command that runs an action.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="action">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition TestCommand(string id, Action action)
    {
        return new CommandDefinition { Id = id, Title = id, Category = "Test", Handler = CommandDefinition.Run(_ => action()) };
    }

    /**
    * <summary>
    * Registers termde's application commands, which the default bindings run.
    * </summary>
    */
    private void RegisterApplicationCommands()
    {
        foreach (CommandDefinition command in new ApplicationCommands(_events).GetCommands())
        {
            _registry.Register(command);
        }
    }

    /**
    * <summary>
    * Runs the frontend on a background task and waits until it has drawn its first frame.
    * </summary>
    * <param name="stop">The stop token passed to the loop (the test's own token, unless the
    * test stops the loop itself).</param>
    * <returns>The running loop.</returns>
    */
    private Task<FrontendExitReason> StartAndWaitForFirstFrame(CancellationToken stop)
    {
        Task<FrontendExitReason> run = Task.Run(() => _frontend.Run(stop), TestContext.Current.CancellationToken);
        WaitForFirstFrame();
        return run;
    }

    /**
    * <summary>
    * Waits until the first frame shows the hints.
    * </summary>
    */
    private void WaitForFirstFrame()
    {
        AssertScreen(screen => screen.Contains(ProductLine));
    }

    /**
    * <summary>
    * Waits until the screen satisfies a condition, and shows it when it never does.
    * </summary>
    * <param name="condition">The condition.</param>
    */
    private void AssertScreen(Func<TerminalScreen, bool> condition)
    {
        (bool satisfied, TerminalScreen screen) = _device.WaitForScreen(condition);
        Assert.True(satisfied, $"The screen did not show what was expected:\n{screen}");
    }

    /**
    * <summary>
    * The text of a screen row from a column on.
    * </summary>
    * <param name="row">The row's text, without the spaces at its end.</param>
    * <param name="column">The first column.</param>
    * <returns>The text from that column; empty when the row ends before it.</returns>
    */
    private static string From(string row, int column)
    {
        return row.Length > column ? row[column..] : string.Empty;
    }

    /**
    * <summary>
    * Waits until the output written from a position on, applied to a blank screen,
    * satisfies a condition: what a repaint draws by itself.
    * </summary>
    * <param name="mark">Where in the output to start.</param>
    * <param name="width">The screen's columns.</param>
    * <param name="height">The screen's rows.</param>
    * <param name="condition">The condition.</param>
    */
    private void AssertScreenSince(int mark, int width, int height, Func<TerminalScreen, bool> condition)
    {
        DateTime deadline = DateTime.UtcNow + RunTimeout;
        TerminalScreen screen;
        while (!condition(screen = TerminalScreen.Of(_device.Output[mark..], width, height)))
        {
            Assert.True(DateTime.UtcNow < deadline, $"The repaint did not show what was expected:\n{screen}");
            Thread.Sleep(10);
        }
    }

    /**
    * <summary>
    * Waits until the loop has handled the events queued so far, by posting work behind them
    * and waiting for it to run.
    * </summary>
    */
    private void WaitUntilTheLoopHasHandledEverything()
    {
        using ManualResetEventSlim handled = new();
        _loop.Post(handled.Set);
        Assert.True(handled.Wait(RunTimeout), "The loop did not run the work posted.");
    }

    /**
    * <summary>
    * Checks that raw mode is off, the leave sequence was the last output (unless writes
    * failed), and the device stopped listening.
    * </summary>
    */
    private void AssertTerminalGivenBack()
    {
        Assert.False(_device.RawMode);
        Assert.Null(_device.Listener);
        if (!_device.FailWrites)
        {
            Assert.EndsWith(TerminalSequences.Leave, _device.Output, StringComparison.Ordinal);
        }
    }
}
