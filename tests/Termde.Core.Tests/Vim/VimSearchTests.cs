/**
* VimSearchTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the search part of the Vim engine beyond what is compared with Vim: the
* line a search is typed in, what shows meanwhile, the marks, the messages, and the settings.
*/
using Termde.Core.Editors;
using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Sdk.Input;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for the search part of <see cref="VimEngine"/>.
* </summary>
*/
public sealed class VimSearchTests : IDisposable
{
    /** <summary>The workbench.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>The command line shows under the status bar only while Vim mode is on.</summary> */
    [Fact]
    public void TheCommandLineShowsInVimMode()
    {
        Assert.Equal(new CellRectangle(0, 23, 80, 1), _kit.Workbench.Current.Layout.CommandLine.Bounds);
        Assert.Equal(22, _kit.Workbench.Current.Layout.StatusBar.Bounds.Y);

        _kit.SetOn(false);

        Assert.False(_kit.Workbench.Current.Layout.CommandLine.IsShown);
    }

    /** <summary>A search shows its first match, and marks all of them, while it is typed; the text cursor is in the line.</summary> */
    [Fact]
    public void TheMatchShowsWhileTyping()
    {
        _kit.Open("|a two ten two");

        _kit.Press("/t");
        Assert.Equal("a |two ten two", _kit.Shown);
        Assert.Equal("/t", _kit.CommandLine);
        Assert.Equal(new CursorView(2, 23, CursorShape.Bar, true), _kit.Workbench.Current.Cursor);
        Assert.Equal(["t"], _kit.Selected);
        Assert.Equal(["t", "t"], _kit.Marked);

        _kit.Press("e");
        Assert.Equal("a two |ten two", _kit.Shown);
        Assert.Equal(["te"], _kit.Selected);
        Assert.Empty(_kit.Marked);

        _kit.Press("x");
        Assert.Equal("|a two ten two", _kit.Shown);
        Assert.Empty(_kit.Selected);

        _kit.Press("<BS><CR>");
        Assert.Equal("a two |ten two", _kit.Shown);
        Assert.Equal("NORMAL", _kit.ShownMode);
        Assert.Equal("/te", _kit.CommandLine);
        Assert.Equal(["te"], _kit.Marked);
    }

    /**
    * <summary>
    * Leaving the line puts the cursor and the view back, and drops the command it was for.
    * </summary>
    * <param name="leave">The keys that leave it.</param>
    */
    [Theory]
    [InlineData("<Esc>")]
    [InlineData("<C-c>")]
    [InlineData("<BS><BS><BS><BS>")]
    public void LeavingTheLineGoesBack(string leave)
    {
        Editor editor = _kit.Open("|one\n" + string.Concat(Enumerable.Repeat("x\n", 100)) + "end");

        _kit.Press("d/end");
        Assert.True(editor.TopLine > 0);
        _kit.Press(leave);

        Assert.Equal((0, 0), (editor.TopLine, editor.Selections.Primary.Active));
        Assert.Equal((string.Empty, string.Empty), (_kit.CommandLine, _kit.Pending));
        _kit.Press("x");
        Assert.StartsWith("ne\n", _kit.Editor.Text.GetText(), StringComparison.Ordinal);
    }

    /** <summary>A Visual selection reaches to the match while it is typed, and goes back.</summary> */
    [Fact]
    public void AVisualSelectionFollows()
    {
        _kit.Open("|one two");

        _kit.Press("v/tw");
        Assert.Equal("[one t]wo", _kit.Shown);
        _kit.Press("<Esc>");
        Assert.Equal(("[o]ne two", "VISUAL"), (_kit.Shown, _kit.ShownMode));

        _kit.Press("/tw<CR>d");
        Assert.Equal("|wo", _kit.Shown);
    }

    /** <summary>The line is edited with the keys a field has, and Ctrl-W and Ctrl-U.</summary> */
    [Fact]
    public void TheLineIsEdited()
    {
        _kit.Open("|a");

        _kit.Press("/bc<left>x<Home>a<End>d");
        Assert.Equal("/abxcd", _kit.CommandLine);
        _kit.Press("<left><left><Del>");
        Assert.Equal("/abxd", _kit.CommandLine);
        _kit.Press("<C-b>one two.<C-w>");
        Assert.Equal("/one twoabxd", _kit.CommandLine);
        _kit.Press("<C-w>");
        Assert.Equal("/one abxd", _kit.CommandLine);
        _kit.Press("<C-u>");
        Assert.Equal("/abxd", _kit.CommandLine);
        _kit.Press("<C-e>.");
        Assert.Equal("/abxd.", _kit.CommandLine);
    }

    /** <summary>Pasted text goes into the line, without its last line break.</summary> */
    [Fact]
    public void PasteGoesIntoTheLine()
    {
        _kit.Open("|a two");
        _kit.Press("/");

        _kit.Loop.Run(() => _kit.Engine.Paste(_kit.Editor, "two\n"));

        Assert.Equal("/two", _kit.CommandLine);
        Assert.Equal("a |two", _kit.Shown);
    }

    /** <summary>Up and Down go through the searches made before that start as what is typed.</summary> */
    [Fact]
    public void EarlierSearchesComeBack()
    {
        _kit.Open("|one two ten");
        _kit.Press("/two<CR>/one<CR>/ten<CR>");

        _kit.Press("/t<up>");
        Assert.Equal("/ten", _kit.CommandLine);
        _kit.Press("<up>");
        Assert.Equal("/two", _kit.CommandLine);
        _kit.Press("<up>");
        Assert.Equal("/two", _kit.CommandLine);
        _kit.Press("<down><down>");
        Assert.Equal("/t", _kit.CommandLine);
        _kit.Press("<up><up><CR>");
        Assert.Equal("one |two ten", _kit.Shown);
    }

    /** <summary>Tab and Shift+Tab show the next and previous matches while typing, and Enter goes to the one shown.</summary> */
    [Fact]
    public void TabShowsFurtherMatches()
    {
        _kit.Open("|x a1 a2 a3");

        _kit.Press("/a<Tab>");
        Assert.Equal("x a1 |a2 a3", _kit.Shown);
        _kit.Press("<Tab><Tab>");
        Assert.Equal("x |a1 a2 a3", _kit.Shown);
        _kit.Press("<shift+tab>");
        Assert.Equal("x a1 a2 |a3", _kit.Shown);
        _kit.Press("<CR>");
        Assert.Equal("x a1 a2 |a3", _kit.Shown);

        _kit.Press("0?a<Tab>");
        Assert.Equal("x |a1 a2 a3", _kit.Shown.Replace("|x", "x", StringComparison.Ordinal));
    }

    /** <summary>The command line says that a search went around, what it did not find, and what is wrong with a pattern, until the next command.</summary> */
    [Fact]
    public void TheCommandLineSaysWhatCameOfIt()
    {
        _kit.Open("|one two");

        _kit.Press("/two<CR>n");
        Assert.Equal("search hit BOTTOM, continuing at TOP", _kit.CommandLine);
        Assert.Equal(StyleTokens.Warning, _kit.Workbench.Current.CommandLine!.Spans[0].Style);
        _kit.Press("N");
        Assert.Equal("search hit TOP, continuing at BOTTOM", _kit.CommandLine);
        _kit.Press("0");
        Assert.Equal(string.Empty, _kit.CommandLine);

        _kit.Press("/six<CR>");
        Assert.Equal("Pattern not found: six", _kit.CommandLine);
        Assert.Equal(StyleTokens.Error, _kit.Workbench.Current.CommandLine!.Spans[0].Style);
        _kit.Press("/\\(one<CR>");
        Assert.Equal("Unmatched \\(", _kit.CommandLine);
        _kit.Press("/one/;x<CR>");
        Assert.Equal("Expected / or ? after ;", _kit.CommandLine);
        _kit.Press("$l*");
        Assert.Equal("search hit BOTTOM, continuing at TOP", _kit.CommandLine);
        _kit.Press("<Esc>");
        Assert.Equal(string.Empty, _kit.CommandLine);
    }

    /** <summary>Without a search before, there is nothing to repeat, and * needs text under the cursor.</summary> */
    [Theory]
    [InlineData("n", "No previous search pattern")]
    [InlineData("N", "No previous search pattern")]
    [InlineData("/<CR>", "No previous search pattern")]
    [InlineData("*", "No text under the cursor")]
    public void NothingToSearchFor(string keys, string says)
    {
        _kit.Open("|  ");

        _kit.Press(keys);

        Assert.Equal(("|  ", says), (_kit.Shown, _kit.CommandLine));
    }

    /** <summary>The matches stay marked through edits, until Escape in Normal mode, and n marks them again.</summary> */
    [Fact]
    public void MarksStayUntilEscape()
    {
        _kit.Open("|a two two");
        _kit.Press("/two<CR>");
        Assert.Equal(["two", "two"], _kit.Marked);

        _kit.Press("Otwo<Esc>");
        Assert.Equal(["two", "two", "two"], _kit.Marked);
        _kit.Press("<Esc>");
        Assert.Empty(_kit.Marked);
        _kit.Press("/x<Esc>");
        Assert.Empty(_kit.Marked);
        _kit.Press("n");
        Assert.Equal(["two", "two", "two"], _kit.Marked);

        _kit.Press("/x<Esc>");
        Assert.Equal(["two", "two", "two"], _kit.Marked);
        _kit.Set(VimSettings.HighlightSearch, false);
        Assert.Empty(_kit.Marked);
        _kit.Press("n");
        Assert.Empty(_kit.Marked);
        _kit.Set(VimSettings.HighlightSearch, true);
        Assert.Equal(["two", "two", "two"], _kit.Marked);
        _kit.SetOn(false);
        Assert.Empty(_kit.Marked);
    }

    /**
    * <summary>
    * The settings say whether case matters, a capital letter in a typed pattern makes it with
    * smart case, and \c and \C say it for one search.
    * </summary>
    * <param name="ignoresCase">Whether case is ignored.</param>
    * <param name="isSmart">Whether a capital matters.</param>
    * <param name="keys">The keys.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData(false, false, "/one<CR>", "x ONE One |one")]
    [InlineData(true, false, "/One<CR>", "x |ONE One one")]
    [InlineData(true, true, "/One<CR>", "x ONE |One one")]
    [InlineData(true, true, "/one<CR>", "x |ONE One one")]
    [InlineData(false, true, "/one<CR>", "x ONE One |one")]
    [InlineData(true, true, "/\\Sne<CR>", "x |ONE One one")]
    [InlineData(true, false, "/one\\C<CR>", "x ONE One |one")]
    [InlineData(false, false, "/\\cone<CR>", "x |ONE One one")]
    [InlineData(true, true, "wwn*", "x ONE One |one")]
    [InlineData(true, false, "/\\u\\l<CR>", "x ONE |One one")]
    public void CaseFollowsTheSettings(bool ignoresCase, bool isSmart, string keys, string expected)
    {
        _kit.Set(VimSettings.IgnoreCase, ignoresCase);
        _kit.Set(VimSettings.SmartCase, isSmart);
        _kit.Open("|x ONE One one");

        _kit.Press(keys);

        Assert.Equal(expected, _kit.Shown);
    }

    /** <summary>A changed setting shows in the marks at once.</summary> */
    [Fact]
    public void ChangedCaseSettingsMarkAgain()
    {
        _kit.Open("|x ONE one");
        _kit.Press("/one<CR>");
        Assert.Equal(["one"], _kit.Marked);

        _kit.Set(VimSettings.IgnoreCase, true);

        Assert.Equal(["ONE", "one"], _kit.Marked);
    }

    /** <summary>The last search is every file's, and the register / says it.</summary> */
    [Fact]
    public void TheSearchIsSharedAndInItsRegister()
    {
        _kit.Open("|a two");
        _kit.Press("/two/e<CR>");
        _kit.Open("|b two");

        _kit.Press("n");
        Assert.Equal("b tw|o", _kit.Shown);
        _kit.Press("\"/p");

        Assert.Equal("b twotw|o", _kit.Shown);
    }

    /** <summary>A line left open while another file is shown closes, and its file is as it was.</summary> */
    [Fact]
    public void AnotherFileClosesTheLine()
    {
        Editor first = _kit.Open("|a two");
        _kit.Press("/two");

        _kit.Open("|b two");

        Assert.Equal((string.Empty, "|b two"), (_kit.CommandLine, _kit.Shown));
        Assert.Equal(0, first.Selections.Primary.Active);
        _kit.Press("x");
        Assert.Equal("| two", _kit.Shown);
    }

    /** <summary>A click while a search is typed closes the line, and its place stays.</summary> */
    [Fact]
    public void AClickClosesTheLine()
    {
        _kit.Open("|a two six");
        _kit.Press("/two");

        _kit.Mouse(MouseAction.Press, 6, 0);
        _kit.Mouse(MouseAction.Release, 6, 0);

        Assert.Equal((string.Empty, "a two |six"), (_kit.CommandLine, _kit.Shown));
        Assert.Empty(_kit.Marked);
    }

    /** <summary>A macro that ends in the middle of a search leaves its line open, showing what it finds.</summary> */
    [Fact]
    public void AMacroCanLeaveTheLineOpen()
    {
        _kit.Open("/tw|\na two");
        _kit.Press("0\"ay$j0@a");

        Assert.Equal("/tw", _kit.CommandLine);
        Assert.Equal("/tw\na |two", _kit.Shown);
        _kit.Press("o<CR>rX");

        Assert.Equal("/tw\na |Xwo", _kit.Shown);
    }

    /** <summary>The find bar's matches show while it is open, and those of a search typed meanwhile.</summary> */
    [Fact]
    public void TheFindBarKeepsItsOwnMatches()
    {
        _kit.Open("|a two ten");
        _kit.Press("/ten<CR>0");

        _kit.Run(FindCommands.OpenId);
        _kit.Loop.Run(() =>
        {
            _kit.Workbench.PasteIntoFind("two");
            _kit.Workbench.ActiveEditor!.SetSelections(SelectionSet.Caret(0));
        });
        Assert.Equal(["two"], _kit.Marked);
        _kit.Loop.Run(() => _kit.Workbench.Focus(WorkbenchRegion.Editor));
        _kit.Run(FindCommands.CloseId);

        Assert.Equal(["ten"], _kit.Marked);
    }

    /** <summary>A pattern that backtracks without end is stopped, while it is typed soon, and says so.</summary> */
    [Fact]
    public void ASlowPatternStops()
    {
        _kit.Open("|" + new string('a', 60) + "b");

        _kit.Press("/\\(a*\\)*\\1c<CR>");

        Assert.StartsWith("The search took too long", _kit.CommandLine, StringComparison.Ordinal);
        Assert.Empty(_kit.Marked);
        _kit.Press("x");
        Assert.Equal(60, _kit.Editor.Text.Length);
    }

    /** <summary>Searches back find what is far away, as searches from the start do.</summary> */
    [Fact]
    public void SearchingBackCoversLongTexts()
    {
        string text = "two\n" + string.Concat(Enumerable.Repeat("line of text\n", 20_000)) + "end";
        VimPattern pattern = new("two\\|end", ignoresCase: false);

        TextSpan? last = pattern.Previous(text, text.Length - 3, _ => true, quick: false);
        TextSpan? first = pattern.Previous(text, text.Length - 3, match => match.Offset < text.Length - 3, quick: false);

        Assert.Equal((new TextSpan(text.Length - 3, 3), new TextSpan(0, 3)), (last, first));
    }

    /**
    * <summary>
    * Patterns say what is wrong with them.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <param name="error">What is said.</param>
    */
    [Theory]
    [InlineData("a\\)", "Unmatched \\)")]
    [InlineData("\\(a", "Unmatched \\(")]
    [InlineData("a**", "A repetition cannot be repeated")]
    [InlineData("\\+a", "Nothing to repeat before +")]
    [InlineData("a\\{x}", "What follows \\{ is not n,m}")]
    [InlineData("a\\@x", "What follows \\@ is not > = ! <= or <!")]
    [InlineData("[b-a]", "A range in [] goes backward")]
    [InlineData("\\%Va", "\\%V is not supported")]
    [InlineData("\\%#", "\\%# is not supported")]
    [InlineData("\\z(a", "\\z( is not supported")]
    [InlineData("~", "~ is not supported")]
    [InlineData("\\1", "\\1 names no group before it")]
    [InlineData("\\%[ab", "Missing ] after \\%[")]
    [InlineData("\\%[]", "Empty \\%[]")]
    [InlineData("\\_[ab", "Missing ] after \\_[")]
    public void PatternsSayWhatIsWrong(string pattern, string error)
    {
        Assert.Equal(error, new VimPattern(pattern, ignoresCase: false).Error);
    }

    /**
    * <summary>
    * Patterns find characters outside the first 65,536 whole, and named and numbered ones.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <param name="found">The first match in the text.</param>
    */
    [Theory]
    [InlineData("a.b", "a😀b")]
    [InlineData("a[^x]b", "a😀b")]
    [InlineData("a[😀x]b", "a😀b")]
    [InlineData("a[^😀]b", "axb")]
    [InlineData("a😀\\+b", "a😀b")]
    [InlineData("\\%U0001F600", "😀")]
    [InlineData("\\%u20ac", "€")]
    [InlineData("\\%d8364", "€")]
    [InlineData("[[:punct:]]", "!")]
    [InlineData("[\\x21\\d63]", "!")]
    [InlineData("\\%^.", "a")]
    [InlineData(".\\%$", "z")]
    [InlineData("\\_.*", "a😀b axb €! z")]
    [InlineData("\\k\\+ \\@=", "b")]
    public void PatternsFindAnyCharacter(string pattern, string found)
    {
        const string Text = "a😀b axb €! z";
        VimPattern ready = new(pattern, ignoresCase: false);

        TextSpan match = ready.Matches(Text, 0, quick: false).First();

        Assert.Equal(found, Text.Substring(match.Offset, match.Length));
    }
}
