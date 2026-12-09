/**
* CommandRegistryTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the command registry: registration checks, duplicates, sorting,
* removal, and the built-in application commands.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Commands;
using Termde.Core.Events;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;

namespace Termde.Core.Tests.Commands;

/**
* <summary>
* Tests for <see cref="CommandRegistry"/> and <see cref="ApplicationCommands"/>.
* </summary>
*/
public sealed class CommandRegistryTests
{
    /** <summary>The registry under test.</summary> */
    private readonly CommandRegistry _registry = new();

    /**
    * <summary>
    * Valid ids are two or more dot-separated words starting with a lowercase letter.
    * </summary>
    * <param name="id">The id.</param>
    * <param name="valid">Whether it is valid.</param>
    */
    [Theory]
    [InlineData("file.save", true)]
    [InlineData("vcs.commit", true)]
    [InlineData("view.toggleVimMode", true)]
    [InlineData("myPlugin.group.doThing2", true)]
    [InlineData("save", false)]
    [InlineData("File.save", false)]
    [InlineData("file.Save", false)]
    [InlineData("file..save", false)]
    [InlineData("file.save.", false)]
    [InlineData("file.save-all", false)]
    [InlineData("file.2save", false)]
    [InlineData("", false)]
    public void ChecksTheIdForm(string id, bool valid)
    {
        CommandDefinition command = CommandTestKit.Command("test.command") with { Id = id };

        if (valid)
        {
            using IDisposable registration = _registry.Register(command);
            Assert.True(_registry.TryGetCommand(id, out _));
        }
        else
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(() => _registry.Register(command));
            Assert.Contains("is not a valid command id", exception.Message, StringComparison.Ordinal);
        }
    }

    /**
    * <summary>
    * A missing title, category, or handler, a bad parameter, or an invalid enablement
    * condition is reported at registration, naming the command.
    * </summary>
    */
    [Fact]
    public void RejectsInvalidCommands()
    {
        CommandDefinition valid = CommandTestKit.Command("test.command");

        Assert.Throws<ArgumentException>(() => _registry.Register(valid with { Title = " " }));
        Assert.Throws<ArgumentException>(() => _registry.Register(valid with { Category = string.Empty }));
        Assert.Throws<ArgumentException>(() => _registry.Register(valid with { Handler = null! }));
        Assert.Throws<ArgumentException>(() => _registry.Register(valid with { Parameters = [new("Bad Name", CommandParameterKind.Text, "x")] }));
        Assert.Throws<ArgumentException>(() => _registry.Register(valid with { Parameters = [new("line", CommandParameterKind.Text, "x"), new("line", CommandParameterKind.WholeNumber, "y")] }));
        Assert.Throws<ArgumentException>(() => _registry.Register(valid with { Parameters = [new("line", (CommandParameterKind)42, "x")] }));
        ArgumentException condition = Assert.Throws<ArgumentException>(() => _registry.Register(valid with { Enablement = "editorFocus &&" }));

        Assert.StartsWith("The enablement condition of the command 'test.command' is not valid", condition.Message, StringComparison.Ordinal);
        Assert.Empty(_registry.Commands);
    }

    /**
    * <summary>
    * A second command with the same id is refused, and the first one stays.
    * </summary>
    */
    [Fact]
    public void RefusesDuplicateIds()
    {
        using IDisposable first = _registry.Register(CommandTestKit.Command("file.save"));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => _registry.Register(CommandTestKit.Command("file.save") with { Title = "Other" }));

        Assert.Contains("'file.save' is already registered", exception.Message, StringComparison.Ordinal);
        Assert.True(_registry.TryGetCommand("file.save", out CommandDefinition? kept));
        Assert.Equal("Title of file.save", kept.Title);
    }

    /**
    * <summary>
    * Commands are listed by category, then title, ignoring case.
    * </summary>
    */
    [Fact]
    public void ListsCommandsByCategoryAndTitle()
    {
        _registry.Register(CommandTestKit.Command("view.zoom") with { Category = "View", Title = "Zoom" });
        _registry.Register(CommandTestKit.Command("file.save") with { Category = "File", Title = "Save" });
        _registry.Register(CommandTestKit.Command("file.open") with { Category = "file", Title = "open" });

        Assert.Equal(["file.open", "file.save", "view.zoom"], _registry.Commands.Select(command => command.Id));
        Assert.Equal("File: Save", _registry.Commands[1].DisplayName);
    }

    /**
    * <summary>
    * Disposing a registration removes the command, once; disposing an old registration
    * does not remove a newer command with the same id.
    * </summary>
    */
    [Fact]
    public void DisposingARegistrationRemovesTheCommand()
    {
        IDisposable first = _registry.Register(CommandTestKit.Command("plugin.run"));
        first.Dispose();
        using IDisposable second = _registry.Register(CommandTestKit.Command("plugin.run") with { Title = "Second" });

        first.Dispose();

        Assert.True(_registry.TryGetCommand("plugin.run", out CommandDefinition? command));
        Assert.Equal("Second", command.Title);
    }

    /**
    * <summary>
    * The quit command publishes <see cref="QuitRequested"/>.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task QuitCommandRequestsQuit()
    {
        using CommandTestKit kit = new();
        int requests = 0;
        using IDisposable subscription = kit.Events.Subscribe<QuitRequested>(_ => requests++);
        foreach (CommandDefinition command in new ApplicationCommands(kit.Events).GetCommands())
        {
            kit.Registry.Register(command);
        }

        CommandResult result = await kit.Dispatcher.ExecuteAsync(ApplicationCommands.QuitId, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(1, requests);
        Assert.True(kit.Registry.TryGetCommand(ApplicationCommands.QuitId, out CommandDefinition? quit));
        Assert.Equal("File: Quit", quit.DisplayName);
    }

    /**
    * <summary>
    * The application commands can be created without the dispatcher, so they never take
    * part in a dependency cycle.
    * </summary>
    */
    [Fact]
    public void ApplicationCommandsNeedOnlyTheEventBus()
    {
        ApplicationCommands commands = new(new EventBus(NullLogger<EventBus>.Instance));

        Assert.Single(commands.GetCommands());
    }
}
