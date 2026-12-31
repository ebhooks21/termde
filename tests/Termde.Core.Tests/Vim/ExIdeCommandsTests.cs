/**
* ExIdeCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for running termde's own commands from Vim's command line: their names and
* what completes them, arguments, lines, and commands that fail, ask, or take long.
*/
using Termde.Core.Vim;
using Termde.Sdk.Commands;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for <see cref="ExIdeCommands"/>.
* </summary>
*/
public sealed class ExIdeCommandsTests : IDisposable
{
    /** <summary>What the commands work in, with the keys it gets.</summary> */
    private readonly VimTestKit _kit = new();

    /** <summary>What the test's own commands were run with.</summary> */
    private readonly List<string> _runs = [];

    /** <summary>Opens a file and registers commands.</summary> */
    public ExIdeCommandsTests()
    {
        _kit.Open("|one\ntwo\nthree");
        Add("build.build", []);
        Add("build.clean", []);
        Add("git2.commit", [new("amend", CommandParameterKind.Boolean, "Whether to change the last one"), new("message", CommandParameterKind.Text, "The message", IsRequired: true)]);
        Add("git2.commitAll", []);
        Add("git2.push", [new("force", CommandParameterKind.Boolean, "Whether to replace"), new("times", CommandParameterKind.WholeNumber, "How often")]);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>A command is named by the parts of its id, shortened as far as it is the only one, with its arguments in order or by name.</summary> */
    [Theory]
    [InlineData("Build", "build.build")]
    [InlineData("Build clean", "build.clean")]
    [InlineData("Bu CL", "build.clean")]
    [InlineData("Git2 push", "git2.push")]
    [InlineData("Git2 p", "git2.push")]
    [InlineData("G push true 3", "git2.push force=True times=3")]
    [InlineData("Git2 push times=3", "git2.push times=3")]
    [InlineData("Git2 push times=3 true", "git2.push force=True times=3")]
    [InlineData("Git2 commit false Fix a=b, too", "git2.commit amend=False message=Fix a=b, too")]
    [InlineData("Git2 commit message=Fix amend=true", "git2.commit amend=True message=Fix")]
    [InlineData("Git2 commit amend=true message=Fix it", "git2.commit amend=True message=Fix it")]
    [InlineData("Build clean | Build", "build.clean;build.build")]
    public void ACommandIsRun(string line, string expected)
    {
        Assert.Equal(string.Empty, _kit.Enter(line));

        Assert.Equal(expected, string.Join(';', _runs));
    }

    /** <summary>What cannot be run is said, and runs nothing.</summary> */
    [Theory]
    [InlineData("Nothing", "Not an editor command: Nothing")]
    [InlineData("build", "Not an editor command: build")]
    [InlineData("F save", "More than one command starts like that: File, Find")]
    [InlineData("Build x", "Not a command of :Build: x")]
    [InlineData("Build!", "No ! allowed: Build")]
    [InlineData("Git2", "Argument required: commit, commitAll, push")]
    [InlineData("Git2 comm", "More than one command starts like that: commit, commitAll")]
    [InlineData("Git2 push true 3 4", "Trailing characters: 4")]
    [InlineData("Git2 push force=true force=false", "Trailing characters: force=false")]
    [InlineData("Build clean x", "Trailing characters: x")]
    [InlineData("Menu next", "Menu: Next Menu is not available here.")]
    [InlineData("9Build", "Invalid range")]
    public void WhatCannotBeRunIsSaid(string line, string expected)
    {
        Assert.Equal(expected, _kit.Enter(line));
        Assert.Empty(_runs);
    }

    /** <summary>An argument that is missing or of another kind is said by its name.</summary> */
    [Theory]
    [InlineData("Git2 commit", "message")]
    [InlineData("Git2 push maybe", "force")]
    [InlineData("Git2 push times=x", "times")]
    public void AWrongArgumentIsNamed(string line, string name)
    {
        Assert.Contains(name, _kit.Enter(line), StringComparison.Ordinal);
        Assert.Empty(_runs);
    }

    /** <summary>Names are completed after Vim's own commands, and only with commands that apply now.</summary> */
    [Fact]
    public void NamesAreCompleted()
    {
        _kit.Press(":Bu<Tab>");
        Assert.Equal(":Build", _kit.CommandLine);

        _kit.Press(" <Tab>");
        Assert.Equal(":Build build", _kit.CommandLine);
        Assert.Equal("[build] clean", _kit.Choices);

        _kit.Press("<C-u>Git2 C<Tab><Tab>");
        Assert.Equal(":Git2 commitAll", _kit.CommandLine);

        _kit.Press("<C-u>Dialog<Tab>");
        Assert.Equal(":Dialog", _kit.CommandLine);
        _kit.Press("<C-u>Menu n<Tab>");
        Assert.Equal(":Menu n", _kit.CommandLine);
    }

    /** <summary>Lines before a command are selected for it, and stay selected when it leaves them.</summary> */
    [Fact]
    public async Task LinesAreSelected()
    {
        _kit.Enter("2,3Editor copy");
        Assert.Equal("two\nthree", await _kit.Clipboards.Clipboard.GetTextAsync(TestContext.Current.CancellationToken));
        Assert.Equal("V-LINE", _kit.ShownMode);

        _kit.Press("<Esc>ggVj");
        _kit.Press(":Editor cut<CR>");
        _kit.Loop.Until(() => _kit.Editor.Text.GetText() == "three");
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>A command that fails ends the line, and a macro.</summary> */
    [Fact]
    public void AFailedCommandEndsTheLine()
    {
        _kit.Registry.Register(new CommandDefinition { Id = "test.fail", Title = "Fail", Category = "Test", Handler = (_, _) => throw new CommandException("It cannot be done") });

        Assert.Equal("It cannot be done", _kit.Enter("Test fail | Build"));

        Assert.Empty(_runs);
    }

    /** <summary>A command that opens a dialog does not hold the keys that answer it.</summary> */
    [Fact]
    public void ADialogGetsTheKeys()
    {
        _kit.Press(":File saveAs<CR>");
        _kit.Loop.Until(() => _kit.Workbench.Current.Dialog is not null);

        _kit.Press("<Esc>");
        _kit.Loop.Until(() => _kit.Workbench.Current.Dialog is null);
        _kit.Press("x");
        _kit.Loop.Until(() => _kit.Shown == "|ne\ntwo\nthree");
    }

    /** <summary>A command that takes long does not hold the keys until it is done.</summary> */
    [Fact]
    public void ALongCommandLetsTheKeysGoOn()
    {
        TaskCompletionSource done = new();
        _kit.Registry.Register(new CommandDefinition { Id = "test.long", Title = "Long", Category = "Test", Handler = (_, _) => new ValueTask(done.Task) });

        _kit.Press(":Test long<CR>x");
        Assert.Equal("|one\ntwo\nthree", _kit.Shown);

        _kit.Loop.Until(() => _kit.Shown == "|ne\ntwo\nthree");
        done.SetResult();
    }

    /** <summary>The menus' commands run too, also with no file open.</summary> */
    [Fact]
    public void WithoutAFileTheyRunToo()
    {
        bool shown = _kit.Workbench.IsRegionVisible(WorkbenchRegion.BottomPanel);
        _kit.Enter("bd!");

        _kit.Enter("Layout toggleBottomPanel");
        Assert.NotEqual(shown, _kit.Workbench.IsRegionVisible(WorkbenchRegion.BottomPanel));

        _kit.Workbench.Focus(WorkbenchRegion.Editor);
        _kit.Enter("File new");
        Assert.Single(_kit.Buffers.Buffers);
    }

    /**
    * <summary>
    * Registers a command that notes what it is run with.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="parameters">What it takes.</param>
    */
    private void Add(string id, IReadOnlyList<CommandParameter> parameters)
    {
        _kit.Registry.Register(new CommandDefinition
        {
            Id = id,
            Title = id,
            Category = "Test",
            Parameters = parameters,
            Handler = CommandDefinition.Run(invocation =>
            {
                Assert.Equal(CommandSource.CommandLine, invocation.Source);
                IEnumerable<string> given = invocation.Command.Parameters.Where(parameter => invocation.Arguments.Names.Contains(parameter.Name))
                    .Select(parameter => $" {parameter.Name}={(parameter.Kind == CommandParameterKind.Text ? invocation.Arguments.GetText(parameter.Name) : parameter.Kind == CommandParameterKind.Boolean ? invocation.Arguments.GetBoolean(parameter.Name) : invocation.Arguments.GetWholeNumber(parameter.Name))}");
                _runs.Add(id + string.Concat(given));
            }),
        });
    }
}
