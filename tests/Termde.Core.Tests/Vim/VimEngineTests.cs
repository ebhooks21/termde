/**
* VimEngineTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for how Vim mode fits into termde: turning it on and off while editing, the
* mode and the pending command in the status bar, the cursor's shape, key bindings and
* sequences by mode, and the mouse, the menus, undo, the find bar, pastes, and other editors
* working along with it. What the keys do to the text is in VimCompatibilityTests.
*/

using Termde.Core.Editors;
using Termde.Core.Keymaps;
using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for <see cref="VimEngine"/> and <see cref="VimCommands"/> in a workbench.
* </summary>
*/
public sealed class VimEngineTests : IDisposable
{
    /** <summary>The workbench, with Vim mode on.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /**
    * <summary>
    * The status bar shows the mode, first at the left, and what is typed of a command.
    * </summary>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="mode">The mode shown.</param>
    * <param name="pending">What is shown of the command.</param>
    * <param name="state">The mode's name in key binding conditions.</param>
    */
    [Theory]
    [InlineData("", "NORMAL", "", "normal")]
    [InlineData("i", "INSERT", "", "insert")]
    [InlineData("R", "REPLACE", "", "replace")]
    [InlineData("v", "VISUAL", "", "visual")]
    [InlineData("V", "V-LINE", "", "visualLine")]
    [InlineData("<C-v>", "V-BLOCK", "", "visualBlock")]
    [InlineData("12", "NORMAL", "12", "normal")]
    [InlineData("10", "NORMAL", "10", "normal")]
    [InlineData("d", "NORMAL", "d", "operatorPending")]
    [InlineData("2d3", "NORMAL", "2d3", "operatorPending")]
    [InlineData("\"", "NORMAL", "\"", "character")]
    [InlineData("\"a2d", "NORMAL", "\"a2d", "operatorPending")]
    [InlineData("2d3f", "NORMAL", "2d3f", "character")]
    [InlineData("vT", "VISUAL", "T", "character")]
    [InlineData("df<Esc>", "NORMAL", "", "normal")]
    [InlineData("df<Del>", "NORMAL", "", "normal")]
    [InlineData("vf<CR>", "VISUAL", "", "visual")]
    [InlineData("2d<Esc>", "NORMAL", "", "normal")]
    [InlineData("dq", "NORMAL", "", "normal")]
    [InlineData("2di", "NORMAL", "2di", "character")]
    [InlineData("gU", "NORMAL", "gU", "operatorPending")]
    [InlineData("gUa", "NORMAL", "gUa", "character")]
    [InlineData("va", "VISUAL", "a", "character")]
    [InlineData("3r", "NORMAL", "3r", "character")]
    [InlineData("dix", "NORMAL", "", "normal")]
    [InlineData("vix", "VISUAL", "", "visual")]
    [InlineData("di<Esc>", "NORMAL", "", "normal")]
    [InlineData("guu", "NORMAL", "", "normal")]
    [InlineData("v<Esc>", "NORMAL", "", "normal")]
    [InlineData("i<C-c>", "NORMAL", "", "normal")]
    public void TheStatusBarShowsTheModeAndTheCommand(string keys, string mode, string pending, string state)
    {
        _kit.Open("o|ne two");

        _kit.Press(keys);

        Assert.Equal((mode, pending), (_kit.ShownMode, _kit.Pending));
        Assert.Equal(Workbench.ModeSegmentId, _kit.Workbench.Current.StatusBar.Items[0].Id);
        Assert.Equal(state, _kit.Context.GetValue(VimContextKeys.State));
    }

    /**
    * <summary>
    * A character that names no text object, or a key that is none, drops the command with it,
    * rather than doing what the key does on its own.
    * </summary>
    * <param name="keys">The keys, as Vim writes them.</param>
    */
    [Theory]
    [InlineData("dix")]
    [InlineData("caD")]
    [InlineData("di<Left>")]
    [InlineData("r<Esc>")]
    [InlineData("r<Del>")]
    [InlineData("d<Esc>")]
    public void AnUnknownObjectDropsTheCommand(string keys)
    {
        Editor editor = _kit.Open("on|e two");

        _kit.Press(keys);

        Assert.Equal("on|e two", _kit.Shown);
        Assert.False(editor.IsVisual);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /**
    * <summary>
    * Unlike Vim's, . after p or P over a selection puts the text again, not only deletes.
    * </summary>
    */
    [Fact]
    public void RepeatingAPutOverASelectionPutsAgain()
    {
        _kit.Open("o|ne two six");

        _kit.Press("yiwwviwPw.");

        Assert.Equal("one one on|e", _kit.Shown);
    }

    /**
    * <summary>
    * = indents lines as their language has them, as one step to undo, and leaves text of no
    * language as it is.
    * </summary>
    * <param name="name">The file's type, by its id.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("csharp", "{\n    |a();\n    b();\n}")]
    [InlineData("plaintext", "{\n|a();\n        b();\n}")]
    public void ReindentingUsesTheLanguage(string name, string expected)
    {
        _kit.Set(EditorSettings.DetectIndentation, false);
        Editor editor = _kit.Open("{\na|();\n        b();\n}");
        Assert.True(_kit.Buffers.FileTypes.TryGet(name, out FileTypeDefinition? type));
        _kit.Buffers.SetFileType(editor.Buffer, type);

        _kit.Press("=j");

        Assert.Equal(expected, _kit.Shown);
        _kit.Press("u");
        Assert.Equal("{\na();\n        b();\n}", editor.Text.GetText());
    }

    /**
    * <summary>
    * A key bound to a command, or that starts a sequence, is still the character that f
    * looks for.
    * </summary>
    * <param name="key">The character's key.</param>
    */
    [Theory]
    [InlineData("d")]
    [InlineData("g")]
    [InlineData("z")]
    [InlineData("0")]
    [InlineData("3")]
    [InlineData(";")]
    [InlineData("\"")]
    public void FindTakesKeysThatAreBound(string key)
    {
        _kit.Open($"|ab{key}c");

        _kit.Press("f" + key);

        Assert.Equal($"ab|{key}c", _kit.Shown);
    }

    /**
    * <summary>
    * Ctrl+B scrolls the editor in Normal mode, and is left to other bindings in Insert mode.
    * </summary>
    * <param name="keys">The keys before it.</param>
    * <param name="scrolls">Whether it scrolls.</param>
    */
    [Theory]
    [InlineData("G", true)]
    [InlineData("Gi", false)]
    public void CtrlBScrollsOutsideInsertMode(string keys, bool scrolls)
    {
        Editor editor = _kit.Open(string.Join('\n', Enumerable.Range(1, 100)));
        _kit.Press(keys);
        int top = editor.TopLine;

        _kit.Press("<C-b>");

        Assert.Equal(scrolls, editor.TopLine < top);
    }

    /**
    * <summary>
    * The mode segment is drawn in a style of its own for each kind of mode.
    * </summary>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="style">The style's token.</param>
    */
    [Theory]
    [InlineData("", StyleTokens.StatusBarModeNormal)]
    [InlineData("i", StyleTokens.StatusBarModeInsert)]
    [InlineData("V", StyleTokens.StatusBarModeVisual)]
    [InlineData("R", StyleTokens.StatusBarModeReplace)]
    public void EachKindOfModeHasItsStyle(string keys, string style)
    {
        _kit.Open("one");

        _kit.Press(keys);

        Assert.Equal(style, _kit.Workbench.Current.StatusBar.Items[0].Style);
    }

    /**
    * <summary>
    * Normal mode takes keys that mean nothing in it: they are not typed.
    * </summary>
    */
    [Fact]
    public void KeysWithoutAMeaningTypeNothing()
    {
        _kit.Open("o|ne");

        _kit.Press("qZ!é<Tab>");

        Assert.Equal("o|ne", _kit.Shown);
        Assert.False(_kit.Editor.Buffer.IsModified);
    }

    /**
    * <summary>
    * Turned off while typing, Vim mode leaves the text, the cursor, and one step to undo, and
    * keys type again; turned on again it starts in Normal mode.
    * </summary>
    */
    [Fact]
    public void TurningItOffWhileTypingKeepsTheText()
    {
        _kit.Open("o|ne");
        _kit.Press("iab");

        _kit.SetOn(false);

        Assert.Equal(("oab|ne", string.Empty), (_kit.Shown, _kit.ShownMode));
        _kit.Press("x");
        Assert.Equal("oabx|ne", _kit.Shown);
        _kit.Run(EditingCommands.UndoId);
        Assert.Equal("oab|ne", _kit.Shown);
        _kit.Run(EditingCommands.UndoId);
        Assert.Equal("o|ne", _kit.Shown);
        _kit.SetOn(true);
        Assert.Equal("NORMAL", _kit.ShownMode);
        _kit.Press("x");
        Assert.Equal("o|e", _kit.Shown);
    }

    /**
    * <summary>
    * Turned off with a Visual selection, the same text stays selected; turned on with text
    * selected, it is a Visual selection.
    * </summary>
    */
    [Fact]
    public void ASelectionOutlivesTurningItOffAndOn()
    {
        _kit.Open("o|ne two");
        _kit.Press("vl");
        Assert.Equal("o[ne] two", _kit.Shown);

        _kit.SetOn(false);

        Assert.False(_kit.Editor.IsVisual);
        Assert.Equal("ne", _kit.Editor.SelectedText);

        _kit.SetOn(true);

        Assert.Equal(("o[ne] two", "VISUAL"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("d");
        Assert.Equal("o| two", _kit.Shown);
    }

    /**
    * <summary>
    * The command in the View menu writes the preset in the settings and says so.
    * </summary>
    */
    [Fact]
    public void TheCommandWritesTheSetting()
    {
        _kit.SetOn(false);
        _kit.Open("one");

        _kit.Run(VimCommands.ToggleId);
        _kit.Loop.Until(() => _kit.Engine.IsOn);

        Assert.Equal(KeymapPresets.Vim, _kit.Settings.GetValue(KeymapSettings.Preset));
        Assert.Equal("NORMAL", _kit.ShownMode);
        Assert.Empty(_kit.Notifications.Recent);
    }

    /**
    * <summary>
    * Off, Vim mode takes no key and shows no mode.
    * </summary>
    */
    [Fact]
    public void OffItChangesNothing()
    {
        using VimTestKit kit = new(isOn: false);
        kit.Open("o|ne");

        kit.Press("dd<Space>i");

        Assert.Equal(("odd i|ne", string.Empty), (kit.Shown, kit.ShownMode));
        Assert.False(kit.Engine.IsOn);
        Assert.Null(kit.Context.GetValue(VimContextKeys.State));
    }

    /**
    * <summary>
    * A click ends what is typed of a command and goes on a character; in Insert mode it only
    * moves the cursor.
    * </summary>
    */
    [Fact]
    public void AClickMovesTheCursor()
    {
        _kit.Open("one two\nsix");
        _kit.Press("2d");

        Click(2, 0);

        Assert.Equal(("on|e two\nsix", "NORMAL", string.Empty), (_kit.Shown, _kit.ShownMode, _kit.Pending));
        Click(30, 1);
        Assert.Equal("one two\nsi|x", _kit.Shown);
        _kit.Press("i");
        Click(3, 0);
        Assert.Equal(("one| two\nsix", "INSERT"), (_kit.Shown, _kit.ShownMode));
    }

    /**
    * <summary>
    * A drag selects in Visual mode, and a click ends it.
    * </summary>
    */
    [Fact]
    public void ADragSelectsVisually()
    {
        _kit.Open("one two\nsix");

        _kit.Mouse(MouseAction.Press, 1, 0);
        _kit.Mouse(MouseAction.Drag, 4, 0);
        _kit.Mouse(MouseAction.Release, 4, 0);

        Assert.Equal(("o[ne t]wo\nsix", "VISUAL"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("d");
        Assert.Equal("o|wo\nsix", _kit.Shown);
        _kit.Press("v");
        Click(0, 1);
        Assert.Equal(("owo\n|six", "NORMAL"), (_kit.Shown, _kit.ShownMode));
    }

    /**
    * <summary>
    * Commands of the menus work in every mode: Select All selects visually, and Undo undoes.
    * </summary>
    */
    [Fact]
    public void MenuCommandsWorkInItsModes()
    {
        _kit.Open("o|ne\ntwo");

        _kit.Run(EditingCommands.SelectAllId);

        Assert.Equal(("[one\ntwo]", "VISUAL"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("d");
        Assert.Equal("|", _kit.Shown);
        _kit.Run(EditingCommands.UndoId);
        Assert.Equal("one\ntwo", _kit.Editor.Text.GetText());
        Assert.False(_kit.Editor.Buffer.IsModified);
    }

    /**
    * <summary>
    * Undo from the menu while typing takes away what was typed, and typing goes on.
    * </summary>
    */
    [Fact]
    public void UndoWhileTypingTakesAwayTheTyping()
    {
        _kit.Open("o|ne");
        _kit.Press("iab");

        _kit.Run(EditingCommands.UndoId);

        Assert.Equal(("o|ne", "INSERT"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("c<Esc>u");
        Assert.Equal("o|ne", _kit.Shown);
    }

    /**
    * <summary>
    * Another editor starts in Normal mode, and the one left keeps its text as one step.
    * </summary>
    */
    [Fact]
    public void AnotherEditorStartsInNormalMode()
    {
        Editor first = _kit.Open("o|ne");
        _kit.Press("iab");

        _kit.Open("t|wo");

        Assert.Equal("NORMAL", _kit.ShownMode);
        _kit.Press("x");
        Assert.Equal("t|o", _kit.Shown);
        _kit.Loop.Run(() => _kit.Workbench.ShowBuffer(first.Buffer));
        Assert.Equal(("oab|ne", "NORMAL"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("u");
        Assert.Equal("o|ne", _kit.Shown);
    }

    /**
    * <summary>
    * Closing the editor typed in goes to the one before it, in Normal mode.
    * </summary>
    */
    [Fact]
    public void TheEditorTypedInCanBeClosed()
    {
        _kit.Open("o|ne");
        Editor second = _kit.Open("t|wo");
        _kit.Press("iab");

        _kit.Loop.Run(() => _kit.Workbench.CloseEditor(second.Buffer));

        Assert.Equal(("o|ne", "NORMAL"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("x");
        Assert.Equal("o|e", _kit.Shown);
    }

    /**
    * <summary>
    * A sequence bound for Insert mode, such as j k for Escape, works by the keymap's rules:
    * its first key alone is typed when another follows.
    * </summary>
    */
    [Fact]
    public void ASequenceCanLeaveInsertMode()
    {
        _kit.Keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "j k", Command = VimCommands.EscapeId, When = $"{VimContextKeys.State} == insert" }]);
        _kit.Open("|one\ntwo");

        _kit.Press("ajajk");

        Assert.Equal(("oj|ane\ntwo", "NORMAL"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("j");
        Assert.Equal("ojane\ntw|o", _kit.Shown);
    }

    /**
    * <summary>
    * A key typed in the middle of a sequence of Normal mode is resolved after what came
    * before it: the i of a sequence that did not match starts Insert mode, and the next key is
    * typed.
    * </summary>
    */
    [Fact]
    public void KeysReplayedAfterASequenceSeeTheNewMode()
    {
        _kit.Keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "i x y", Command = VimCommands.EscapeId, When = $"{VimContextKeys.State} == normal" }]);
        _kit.Open("o|ne");

        _kit.Press("ixz");

        Assert.Equal(("oxz|ne", "INSERT"), (_kit.Shown, _kit.ShownMode));
    }

    /**
    * <summary>
    * Escape in Normal mode closes the find bar; in the others it goes back to Normal mode
    * first.
    * </summary>
    */
    [Fact]
    public void EscapeClosesTheFindBarFromNormalMode()
    {
        _kit.Open("one |two two");
        _kit.Run(FindCommands.NextId);
        Assert.Equal(("one [two] two", "VISUAL"), (_kit.Shown, _kit.ShownMode));
        _kit.Press("<Esc>i");

        _kit.Press("<Esc>");

        Assert.Equal("NORMAL", _kit.ShownMode);
        Assert.NotNull(_kit.Workbench.Current.Editor.Find);
        _kit.Press("<Esc>");
        Assert.Null(_kit.Workbench.Current.Editor.Find);
    }

    /**
    * <summary>
    * A paste of the terminal's is put after the cursor's character in Normal mode, typed in
    * Insert mode, and takes the place of a Visual selection.
    * </summary>
    */
    [Fact]
    public void PastesGoWhereTheModeSays()
    {
        _kit.Open("o|ne two");

        _kit.Loop.Run(() => _kit.Events.Publish(new TextPasted("XY")));
        Assert.Equal(("onX|Ye two", "NORMAL"), (_kit.Shown, _kit.ShownMode));

        _kit.Press("i");
        _kit.Loop.Run(() => _kit.Events.Publish(new TextPasted("Z")));
        Assert.Equal(("onXZ|Ye two", "INSERT"), (_kit.Shown, _kit.ShownMode));

        _kit.Press("<Esc>0v");
        _kit.Loop.Run(() => _kit.Events.Publish(new TextPasted("Q")));
        Assert.StartsWith("Q", _kit.Editor.Text.GetText(), StringComparison.Ordinal);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /**
    * <summary>
    * A count so large that the text would not fit in memory is held to a limit.
    * </summary>
    */
    [Fact]
    public void AHugeCountIsLimited()
    {
        _kit.Open("|");

        _kit.Press("99999999999999iX<Esc>");

        Assert.Equal(VimEngine.MostRepetitions, _kit.Editor.Text.Length);
        _kit.Press("u");
        Assert.Equal("|", _kit.Shown);
    }

    /**
    * <summary>
    * The cursor is a block on a character in Normal mode, the configured shape in Insert mode,
    * and an underline in Replace mode and while an operator waits.
    * </summary>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="shape">The shape.</param>
    */
    [Theory]
    [InlineData("", CursorShape.Block)]
    [InlineData("v", CursorShape.Block)]
    [InlineData("R", CursorShape.Underline)]
    [InlineData("d", CursorShape.Underline)]
    [InlineData("i", CursorShape.Bar)]
    public void TheCursorShowsTheMode(string keys, CursorShape shape)
    {
        _kit.Open("one");

        _kit.Press(keys);

        Assert.Equal(shape, _kit.Workbench.Current.Cursor?.Shape);
    }

    /**
    * <summary>
    * Every command the preset binds has a key every terminal can send, though it may have
    * others too, as Ctrl+I, which most send as Tab; and every key runs a command there is.
    * </summary>
    */
    [Fact]
    public void ThePresetsKeysWorkInEveryTerminal()
    {
        IReadOnlyList<KeyBinding> bindings = [.. _kit.Keymap.Bindings.Where(binding => binding.Layer == KeymapLayer.Preset)];

        Assert.NotEmpty(bindings);
        Assert.All(
            bindings.GroupBy(binding => binding.CommandId),
            command => Assert.Contains(command, binding => binding.Keys.Chords.All(chord => KeyChordLimits.DescribeTerminalLimit(chord, out bool _) is null)));
        Assert.Empty(_kit.Keymap.GetDiagnostics());
    }

    /**
    * <summary>
    * Clicks on the editor's text, far enough in time from other clicks to be a single one.
    * </summary>
    * <param name="column">The column, from 0.</param>
    * <param name="row">The row, from 0.</param>
    */
    private void Click(int column, int row)
    {
        _kit.Mouse(MouseAction.Press, column, row);
        _kit.Mouse(MouseAction.Release, column, row);
    }
}
