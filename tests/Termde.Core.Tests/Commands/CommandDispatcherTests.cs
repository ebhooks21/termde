/**
* CommandDispatcherTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for running commands: every outcome, the notification each failure posts,
* enablement and the hold an open dialog has on commands, argument checking and conversion,
* cancellation, and asynchronous handlers.
*/

using Termde.Core.Commands;
using Termde.Sdk.Commands;
using Termde.Sdk.Notifications;

namespace Termde.Core.Tests.Commands;

/**
* <summary>
* Tests for <see cref="Core.Commands.CommandDispatcher"/> and its argument binding.
* </summary>
*/
public sealed class CommandDispatcherTests : IDisposable
{
    /** <summary>The command services.</summary> */
    private readonly CommandTestKit _kit = new();

    /** <summary>The test's cancellation token.</summary> */
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /**
    * <summary>
    * Releases the services.
    * </summary>
    */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /**
    * <summary>
    * A command runs with its invocation, succeeds, posts no notification, and is announced.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task RunsTheHandler()
    {
        CommandInvocation? received = null;
        _kit.Registry.Register(CommandTestKit.Command("test.run", CommandDefinition.Run(invocation => received = invocation)));

        CommandResult result = await _kit.Dispatcher.ExecuteAsync("test.run", source: CommandSource.Palette, cancellationToken: Cancellation);

        Assert.Same(CommandResult.Success, result);
        Assert.NotNull(received);
        Assert.Equal("test.run", received.Command.Id);
        Assert.Equal(CommandSource.Palette, received.Source);
        Assert.Empty(_kit.Notifications.Recent);
        Assert.Equal([new CommandExecuted("test.run", CommandSource.Palette, CommandOutcome.Succeeded)], _kit.Executed);
    }

    /**
    * <summary>
    * An unknown id is reported, not thrown.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task UnknownCommandIsReported()
    {
        CommandResult result = await _kit.Dispatcher.ExecuteAsync("test.missing", cancellationToken: Cancellation);

        Assert.Equal(CommandOutcome.NotFound, result.Outcome);
        Assert.Equal(NotificationSeverity.Error, _kit.OnlyNotification.Severity);
        Assert.Equal("There is no command 'test.missing'.", _kit.OnlyNotification.Message);
        Assert.Equal(CommandOutcome.NotFound, Assert.Single(_kit.Executed).Outcome);
        Assert.False(_kit.Dispatcher.IsEnabled("test.missing"));
    }

    /**
    * <summary>
    * A command whose enablement condition is false is refused without running, and is
    * enabled again as soon as the context allows it.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task DisabledCommandDoesNotRun()
    {
        int runs = 0;
        _kit.Registry.Register(CommandTestKit.Command("test.edit", CommandDefinition.Run(_ => runs++), enablement: "editorFocus && !vimMode"));

        Assert.False(_kit.Dispatcher.IsEnabled("test.edit"));
        CommandResult refused = await _kit.Dispatcher.ExecuteAsync("test.edit", cancellationToken: Cancellation);
        _kit.Context.SetValue("editorFocus", true);
        CommandResult allowed = await _kit.Dispatcher.ExecuteAsync("test.edit", cancellationToken: Cancellation);

        Assert.Equal(CommandOutcome.Disabled, refused.Outcome);
        Assert.Equal("Test: Title of test.edit is not available here.", refused.Message);
        Assert.Equal(NotificationSeverity.Information, _kit.OnlyNotification.Severity);
        Assert.True(allowed.Succeeded);
        Assert.True(_kit.Dispatcher.IsEnabled("test.edit"));
        Assert.Equal(1, runs);
    }

    /**
    * <summary>
    * While a dialog is open, a command that is not one of its own is disabled and refused,
    * unless code runs it; the dialog's own commands run.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CommandsWaitForAnOpenDialog()
    {
        List<string> ran = [];
        _kit.Registry.Register(CommandTestKit.Command("test.other", CommandDefinition.Run(_ => ran.Add("other"))));
        _kit.Registry.Register(CommandTestKit.Command("test.dialog", CommandDefinition.Run(_ => ran.Add("dialog"))) with { AvailableInDialogs = true });
        _kit.Context.SetValue(CommandDispatcher.DialogOpenKey, true);

        Assert.False(_kit.Dispatcher.IsEnabled("test.other"));
        Assert.True(_kit.Dispatcher.IsEnabled("test.dialog"));
        CommandResult refused = await _kit.Dispatcher.ExecuteAsync("test.other", source: CommandSource.KeyBinding, cancellationToken: Cancellation);
        CommandResult fromCode = await _kit.Dispatcher.ExecuteAsync("test.other", source: CommandSource.Program, cancellationToken: Cancellation);
        CommandResult own = await _kit.Dispatcher.ExecuteAsync("test.dialog", source: CommandSource.KeyBinding, cancellationToken: Cancellation);

        Assert.Equal(CommandOutcome.Disabled, refused.Outcome);
        Assert.True(fromCode.Succeeded);
        Assert.True(own.Succeeded);
        Assert.Equal(["other", "dialog"], ran);

        _kit.Context.SetValue(CommandDispatcher.DialogOpenKey, false);
        Assert.True(_kit.Dispatcher.IsEnabled("test.other"));
    }

    /**
    * <summary>
    * Arguments are converted to their parameters' types: text from numbers and booleans,
    * whole numbers and booleans from text.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ArgumentsAreConverted()
    {
        CommandArguments? received = null;
        _kit.Registry.Register(CommandTestKit.Command(
            "test.goto",
            CommandDefinition.Run(invocation => received = invocation.Arguments),
            null,
            new CommandParameter("line", CommandParameterKind.WholeNumber, "The line", IsRequired: true),
            new CommandParameter("select", CommandParameterKind.Boolean, "Select the line"),
            new CommandParameter("label", CommandParameterKind.Text, "A label"),
            new CommandParameter("column", CommandParameterKind.WholeNumber, "The column")));
        CommandArguments arguments = new(new Dictionary<string, object> { ["line"] = " 42 ", ["select"] = "TRUE", ["label"] = 7 });

        CommandResult result = await _kit.Dispatcher.ExecuteAsync("test.goto", arguments, cancellationToken: Cancellation);

        Assert.True(result.Succeeded);
        Assert.NotNull(received);
        Assert.Equal(42L, received.GetWholeNumber("line"));
        Assert.True(received.GetBoolean("select"));
        Assert.Equal("7", received.GetText("label"));
        Assert.Null(received.GetWholeNumber("column"));
        Assert.Throws<InvalidOperationException>(() => received.GetText("line"));
    }

    /**
    * <summary>
    * Unknown, missing, and badly typed arguments are all explained in one message, and the
    * command does not run.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task InvalidArgumentsAreExplained()
    {
        int runs = 0;
        _kit.Registry.Register(CommandTestKit.Command(
            "test.goto",
            CommandDefinition.Run(_ => runs++),
            null,
            new CommandParameter("line", CommandParameterKind.WholeNumber, "the line to go to", IsRequired: true),
            new CommandParameter("select", CommandParameterKind.Boolean, "select the line")));
        CommandArguments arguments = CommandArguments.Empty.With("lin", 3).With("select", "maybe");

        CommandResult result = await _kit.Dispatcher.ExecuteAsync("test.goto", arguments, cancellationToken: Cancellation);

        Assert.Equal(CommandOutcome.InvalidArguments, result.Outcome);
        Assert.Equal(
            "Test: Title of test.goto could not run: It has no argument 'lin'; it takes line, select. The argument 'select' must be true or false, not 'maybe'. The argument 'line' is required (the line to go to).",
            result.Message);
        Assert.Equal(NotificationSeverity.Error, _kit.OnlyNotification.Severity);
        Assert.Equal(0, runs);
    }

    /**
    * <summary>
    * A command without parameters refuses arguments.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CommandWithoutParametersRefusesArguments()
    {
        _kit.Registry.Register(CommandTestKit.Command("test.plain"));

        CommandResult result = await _kit.Dispatcher.ExecuteAsync("test.plain", CommandArguments.Empty.With("extra", true), cancellationToken: Cancellation);

        Assert.Equal(CommandOutcome.InvalidArguments, result.Outcome);
        Assert.EndsWith("It takes no arguments, but was given 'extra'.", result.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * An unexpected exception, thrown before or after an await, becomes a failed result
    * and an error notification that names the command; it never reaches the caller.
    * </summary>
    * <param name="afterAwait">True to throw after an await.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnexpectedExceptionsBecomeNotifications(bool afterAwait)
    {
        _kit.Registry.Register(CommandTestKit.Command("test.crash", async (_, _) =>
        {
            if (afterAwait)
            {
                await Task.Yield();
            }

            throw new InvalidOperationException("The disk is full.");
        }));

        CommandResult result = await _kit.Dispatcher.ExecuteAsync("test.crash", cancellationToken: Cancellation);

        Assert.Equal(CommandOutcome.Failed, result.Outcome);
        Assert.IsType<InvalidOperationException>(result.Exception);
        Assert.Equal("Test: Title of test.crash failed: The disk is full. (details are in the log).", _kit.OnlyNotification.Message);
        Assert.Equal(NotificationSeverity.Error, _kit.OnlyNotification.Severity);
        Assert.Equal("Test: Title of test.crash", _kit.OnlyNotification.Source);
    }

    /**
    * <summary>
    * A <see cref="CommandException"/> is an expected failure: the user sees its message as
    * a warning, without the "failed" wording.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CommandExceptionsAreWarnings()
    {
        _kit.Registry.Register(CommandTestKit.Command("test.save", CommandDefinition.Run(_ => throw new CommandException("Nothing to save."))));

        CommandResult result = await _kit.Dispatcher.ExecuteAsync("test.save", cancellationToken: Cancellation);

        Assert.Equal(CommandOutcome.Failed, result.Outcome);
        Assert.Equal("Nothing to save.", result.Message);
        Assert.Equal(new { Severity = NotificationSeverity.Warning, Message = "Nothing to save." }, new { _kit.OnlyNotification.Severity, _kit.OnlyNotification.Message });
    }

    /**
    * <summary>
    * Canceling the token cancels the command quietly; an OperationCanceledException that
    * the caller did not ask for is a failure.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CancellationIsQuiet()
    {
        _kit.Registry.Register(CommandTestKit.Command("test.long", async (_, token) => await Task.Delay(Timeout.Infinite, token)));
        _kit.Registry.Register(CommandTestKit.Command("test.timeout", CommandDefinition.Run(_ => throw new TaskCanceledException("An internal timeout."))));
        using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        Task<CommandResult> running = _kit.Dispatcher.ExecuteAsync("test.long", cancellationToken: cancel.Token);
        await cancel.CancelAsync();
        CommandResult canceled = await running;
        Assert.Equal(CommandOutcome.Canceled, canceled.Outcome);
        Assert.Empty(_kit.Notifications.Recent);

        CommandResult timedOut = await _kit.Dispatcher.ExecuteAsync("test.timeout", cancellationToken: Cancellation);
        Assert.Equal(CommandOutcome.Failed, timedOut.Outcome);
    }

    /**
    * <summary>
    * A command can run another command.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CommandsCanRunCommands()
    {
        List<string> order = [];
        _kit.Registry.Register(CommandTestKit.Command("test.inner", CommandDefinition.Run(_ => order.Add("inner"))));
        _kit.Registry.Register(CommandTestKit.Command("test.outer", async (_, token) =>
        {
            order.Add("outer");
            await _kit.Dispatcher.ExecuteAsync("test.inner", cancellationToken: token);
        }));

        await _kit.Dispatcher.ExecuteAsync("test.outer", cancellationToken: Cancellation);

        Assert.Equal(["outer", "inner"], order);
        Assert.Equal(["test.inner", "test.outer"], _kit.Executed.Select(executed => executed.CommandId));
    }

    /**
    * <summary>
    * Arguments reject null values and repeated names, and <see cref="CommandArguments.With"/>
    * replaces a value without changing the original.
    * </summary>
    */
    [Fact]
    public void ArgumentsAreImmutableAndChecked()
    {
        CommandArguments first = CommandArguments.Empty.With("line", 1L);
        CommandArguments second = first.With("line", 2L);

        Assert.Equal(1L, first.GetWholeNumber("line"));
        Assert.Equal(2L, second.GetWholeNumber("line"));
        Assert.Equal(1, second.Count);
        Assert.Throws<ArgumentException>(() => new CommandArguments([new KeyValuePair<string, object>("line", null!)]));
        Assert.Throws<ArgumentException>(() => new CommandArguments([new("line", 1L), new("line", 2L)]));
    }
}
