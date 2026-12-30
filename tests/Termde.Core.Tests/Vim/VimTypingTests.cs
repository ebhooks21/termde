/**
* VimTypingTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for Vim's keys of Insert and Replace mode beyond what is compared with Vim:
* what the status bar and the command line say, the clipboard, words of other files, undo, and
* what is left when the mouse or another key comes between.
*/
using Termde.Core.Editors;
using Termde.Core.Vim;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for the typing part of <see cref="VimEngine"/>.
* </summary>
*/
public sealed class VimTypingTests : IDisposable
{
    /** <summary>The workbench.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>While one command runs, the status bar says which mode comes back.</summary> */
    [Fact]
    public void TheModeToComeBackToShows()
    {
        _kit.Open("|one two");

        _kit.Press("i<C-o>");
        Assert.Equal("(INSERT)", _kit.ShownMode);

        _kit.Press("2");
        Assert.Equal(("(INSERT)", "2"), (_kit.ShownMode, _kit.Pending));

        _kit.Press("l");
        Assert.Equal(("INSERT", string.Empty), (_kit.ShownMode, _kit.Pending));

        _kit.Press("<C-o>v");
        Assert.Equal("(INSERT) VISUAL", _kit.ShownMode);

        _kit.Press("<Esc>");
        Assert.Equal("INSERT", _kit.ShownMode);

        _kit.Press("<Esc>R<C-o>");
        Assert.Equal("(REPLACE)", _kit.ShownMode);

        _kit.Press("cw");
        Assert.Equal("INSERT", _kit.ShownMode);

        _kit.Press("<Esc>");
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>What is typed before one command, the command, and what is typed after it are steps of their own to undo.</summary> */
    [Fact]
    public void OneCommandIsAStepOfItsOwn()
    {
        _kit.Open("|one two");

        _kit.Press("ifoo<C-o>xbar<Esc>");
        Assert.Equal("fooba|rne two", _kit.Shown);

        _kit.Press("u");
        Assert.Equal("foo|ne two", _kit.Shown);
        _kit.Press("u");
        Assert.Equal("foo|one two", _kit.Shown);
        _kit.Press("u");
        Assert.Equal("|one two", _kit.Shown);
    }

    /** <summary>A search as the one command goes there, and typing goes on.</summary> */
    [Fact]
    public void OneSearchRuns()
    {
        _kit.Open("|one two");

        _kit.Press("i<C-o>/two<CR>X");

        Assert.Equal("one X|two", _kit.Shown);
        Assert.Equal("INSERT", _kit.ShownMode);
    }

    /** <summary>Turning Vim mode off while one command is awaited leaves nothing of it.</summary> */
    [Fact]
    public void TurningVimModeOffForgetsTheCommand()
    {
        _kit.Open("|one two");
        _kit.Press("i<C-o>");

        _kit.SetOn(false);
        _kit.SetOn(true);

        Assert.Equal("NORMAL", _kit.ShownMode);
        _kit.Press("x");
        Assert.Equal("|ne two", _kit.Shown);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>A register's name is waited for, which the status bar shows; a key that is none drops the command, not the mode.</summary> */
    [Fact]
    public void ARegisterIsWaitedFor()
    {
        _kit.Open("|one two");
        _kit.Press("ywi<C-r>");
        Assert.Equal(("INSERT", "^R"), (_kit.ShownMode, _kit.Pending));

        foreach (string key in new[] { "<Esc>", "<BS>", "<CR>", "<Tab>", "!", "<C-w>" })
        {
            _kit.Press(key);
            Assert.Equal(("INSERT", string.Empty, "|one two"), (_kit.ShownMode, _kit.Pending, _kit.Shown));
            _kit.Press("<C-r>");
        }

        _kit.Press("0");
        Assert.Equal("one |one two", _kit.Shown);
    }

    /** <summary>The clipboard's text is typed in every mode that types, and keys wait for it.</summary> */
    [Fact]
    public async Task TheClipboardIsInserted()
    {
        await _kit.Clipboards.Clipboard.SetTextAsync("a(b", TestContext.Current.CancellationToken);
        _kit.Open("|one two");

        _kit.Press("i<C-r>+x<Esc>");
        Assert.Equal("a(b|xone two", _kit.Shown);

        _kit.Press("lR<C-r>+<Esc>");
        Assert.Equal("a(bxa(|b two", _kit.Shown);

        _kit.Press("u");
        Assert.Equal("a(bx|one two", _kit.Shown);
    }

    /** <summary>Brackets in a register are not closed as typed ones are.</summary> */
    [Fact]
    public void BracketsOfARegisterAreNotClosed()
    {
        _kit.Set(EditorSettings.AutoCloseBrackets, true);
        _kit.Open("|f(\nx");

        _kit.Press("y$jA<C-r>0<Esc>");

        Assert.Equal("f(\nxf|(", _kit.Shown);
    }

    /** <summary>What was typed after erasing further back than typing started is erased whole, and where typing started holds for each.</summary> */
    [Fact]
    public void ErasingStopsWhereTypingWentBackTo()
    {
        _kit.Open("|one two six");

        _kit.Press("A<C-w>foobar<C-u>");
        Assert.Equal("one two |", _kit.Shown);

        _kit.Press("<C-u>");
        Assert.Equal("|", _kit.Shown);
    }

    /** <summary>The command line says which word is shown, or that none was found, until the next key.</summary> */
    [Fact]
    public void TheWordShownIsSaid()
    {
        _kit.Open("|foo four");

        _kit.Press("ofo<C-p>");
        Assert.Equal("Word 1 of 2", _kit.CommandLine);
        _kit.Press("<C-p>");
        Assert.Equal("Word 2 of 2", _kit.CommandLine);
        _kit.Press("<C-p>");
        Assert.Equal("Back at what was typed", _kit.CommandLine);
        _kit.Press("x");
        Assert.Equal(string.Empty, _kit.CommandLine);

        _kit.Press("<C-n>");
        Assert.Equal("No word starts with fox", _kit.CommandLine);
        _kit.Press("<Esc>");
        Assert.Equal(string.Empty, _kit.CommandLine);
    }

    /** <summary>Words of the other files open come after those of this one.</summary> */
    [Fact]
    public void WordsOfOtherFilesComplete()
    {
        _kit.Open("|format foo\nfoot");
        _kit.Open("|foo four");

        _kit.Press("ofo<C-n>");
        Assert.Equal("foo four\nfoo|", _kit.Shown);
        _kit.Press("<C-n><C-n>");
        Assert.Equal("foo four\nformat|", _kit.Shown);
        _kit.Press("<C-n>");
        Assert.Equal("foo four\nfoot|", _kit.Shown);
        Assert.Equal("Word 4 of 4", _kit.CommandLine);
    }

    /** <summary>With vim.ignore-case, words in another case are found, and put in as they are written; . types them again.</summary> */
    [Fact]
    public void CompletionIgnoresCaseWhenSearchesDo()
    {
        _kit.Set(VimSettings.IgnoreCase, true);
        _kit.Open("|Foobar");

        _kit.Press("ofo<C-p>");
        Assert.Equal("Foobar\nFoobar|", _kit.Shown);

        _kit.Press("<C-p>");
        Assert.Equal("Foobar\nfo|", _kit.Shown);

        _kit.Press("<C-p>x<Esc>.");
        Assert.Equal("Foobar\nFoobarx\nFoobar|x", _kit.Shown);
    }

    /** <summary>A completion is over once the cursor is moved: the next one starts there.</summary> */
    [Fact]
    public void MovingEndsACompletion()
    {
        _kit.Open("|foo four");
        _kit.Press("ofo<C-p>");

        _kit.Press("<Left><C-p>");

        Assert.Equal("foo four\nfour|r", _kit.Shown);
        Assert.Equal("Word 1 of 1", _kit.CommandLine);
    }

    /** <summary>Without Vim mode's typing the commands do nothing.</summary> */
    [Fact]
    public void TheCommandsAreOnlyForTyping()
    {
        _kit.Open("|one two");

        _kit.Engine.EraseBack(toLineStart: true);
        _kit.Engine.InsertRegister();
        _kit.Engine.RunOneCommand();
        _kit.Engine.Complete(backward: true);
        _kit.Engine.InsertFromLine(above: false);

        Assert.Equal(("|one two", "NORMAL", string.Empty), (_kit.Shown, _kit.ShownMode, _kit.Pending));
    }

    /** <summary>What a recorded macro types with these keys is typed again when it is played.</summary> */
    [Fact]
    public void MacrosPlayTheKeys()
    {
        _kit.Open("|foo four\nx\nx");

        _kit.Press("qayiwjA <C-r>0 fo<C-p><C-w>b<C-o>0y<Esc>q");
        Assert.Equal("foo four\n|yx foo b\nx", _kit.Shown);

        _kit.Press("gg@a");
        Assert.Equal("foo four\n|yyx foo b foo b\nx", _kit.Shown);
    }
}
