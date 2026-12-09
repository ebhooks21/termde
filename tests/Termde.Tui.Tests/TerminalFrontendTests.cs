/**
* TerminalFrontendTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for TerminalFrontend's event loop: how each event is handled, how the loop
* ends, that the terminal is always given back, that Ctrl+Q goes through the quit command,
* and that asynchronous commands continue on the loop thread.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Commands;
using Termde.Core.Context;
using Termde.Core.Events;
using Termde.Core.Notifications;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;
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

    /** <summary>The fake terminal under the frontend.</summary> */
    private readonly FakeTerminalDevice _device = new();

    /** <summary>The core's event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The command registry, empty until a test registers commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The frontend under test.</summary> */
    private readonly TerminalFrontend _frontend;

    /**
    * <summary>
    * Creates a frontend over a fake terminal, with the real command services.
    * </summary>
    */
    public TerminalFrontendTests()
    {
        TerminalSession session = new(_device, NullLogger<TerminalSession>.Instance);
        NotificationService notifications = new(_events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        CommandDispatcher dispatcher = new(_registry, new ContextKeys(_events), notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _frontend = new TerminalFrontend(_device, session, dispatcher, _events, NullLogger<TerminalFrontend>.Instance);
    }

    /**
    * <summary>
    * Disposes the frontend.
    * </summary>
    */
    public void Dispose()
    {
        _frontend.Dispose();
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
    * Ctrl+Q quits even when the quit command is missing or fails, because until key maps
    * exist it is the only way out.
    * </summary>
    * <param name="registerFailingQuit">True to register a quit command that throws; false to register none.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CtrlQQuitsWithoutAWorkingQuitCommand(bool registerFailingQuit)
    {
        if (registerFailingQuit)
        {
            _registry.Register(QuitCommand(CommandDefinition.Run(_ => throw new InvalidOperationException("broken quit"))));
        }

        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        _device.Listener!.OnInput([CtrlQ]);

        Assert.Equal(FrontendExitReason.UserQuit, await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken));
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
        Assert.True(_device.WaitForOutput(PlaceholderScreen.Lines[^1]), "The first frame was not drawn.");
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
    * A resize redraws the whole screen at the new size.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ResizeRedrawsAtTheNewSize()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        int mark = _device.Output.Length;

        _device.Size = new TerminalSize(40, 10);
        _device.Listener!.OnResized();

        Assert.True(_device.WaitForOutput(PlaceholderScreen.Render(new TerminalSize(40, 10)), mark));
        _device.Listener!.OnInput([CtrlQ]);
        await run.WaitAsync(RunTimeout, TestContext.Current.CancellationToken);
    }

    /**
    * <summary>
    * After a resume the screen is taken back (enter sequence) and redrawn.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ResumeTakesTheScreenBackAndRedraws()
    {
        Task<FrontendExitReason> run = StartAndWaitForFirstFrame(TestContext.Current.CancellationToken);
        int mark = _device.Output.Length;

        _device.Listener!.OnResumed();

        Assert.True(_device.WaitForOutput(TerminalSequences.Enter + PlaceholderScreen.Render(_device.Size), mark));
        _device.Listener!.OnInput([CtrlQ]);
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
    * Registers the real application commands.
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
        Assert.True(_device.WaitForOutput(PlaceholderScreen.Lines[^1]), "The first frame was not drawn.");
        return run;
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
