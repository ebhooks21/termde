/**
* VimTextCommandTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for what the commands of Vim's command line that change text say, ask, and
* leave behind; that they change it as Vim does is in the compatibility suite.
*/
using System.Diagnostics;
using Termde.Core.Editors;
using Termde.Core.Vim;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for the commands for lines, :s, and :g of <see cref="VimEngine"/>.
* </summary>
*/
public sealed class VimTextCommandTests : IDisposable
{
    /** <summary>What is tested, with the keys it gets.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>What a command says, and that it leaves the text when it cannot be done.</summary> */
    [Theory]
    [InlineData("9d", "Invalid range")]
    [InlineData("3,2d", "Backwards range given")]
    [InlineData("d 0", "Positive count required")]
    [InlineData("d ab", "Trailing characters: b")]
    [InlineData("d %", "Trailing characters: %")]
    [InlineData("d!", "No ! allowed: delete")]
    [InlineData("m", "Invalid range")]
    [InlineData("m9", "Invalid range")]
    [InlineData("m,2", "Invalid range")]
    [InlineData("m2,3", "Trailing characters: 2,3")]
    [InlineData("m0 x", "Trailing characters: 0 x")]
    [InlineData("m'q", "Mark not set: q")]
    [InlineData("m/zz/", "Pattern not found: zz")]
    [InlineData("1,3m2", "Cannot move a range of lines into itself")]
    [InlineData("s", "No previous substitute regular expression")]
    [InlineData("&&", "No previous substitute regular expression")]
    [InlineData("\\&", "No previous substitute pattern")]
    [InlineData("s//x/", "No previous search pattern")]
    [InlineData("s/zz/x/", "Pattern not found: zz")]
    [InlineData("s/zz/x/e", "")]
    [InlineData("s/one/x/q", "Trailing characters: q")]
    [InlineData("s/one/x/ 0", "Positive count required")]
    [InlineData("sxonexyx", "Not an editor command: sxonexyx")]
    [InlineData("s xonexyx", "Regular expressions can't be delimited by letters")]
    [InlineData("s/one/\\=1/", "An expression (\\=) is not supported")]
    [InlineData("s/\\(one/x/", "Unmatched \\(")]
    [InlineData("%s/e/x/n", "2 matches on 2 lines")]
    [InlineData("%s/e/x/gn", "3 matches on 2 lines")]
    [InlineData("s/n/x/n", "1 match on 1 line")]
    [InlineData("s/one/one/ \" the same", "")]
    [InlineData("g", "Regular expression missing from :global")]
    [InlineData("g/zz/d", "Pattern not found: zz")]
    [InlineData("v/./d", "Pattern found in every line: .")]
    [InlineData("g/zz", "Pattern not found: zz")]
    [InlineData("undo 3", "Trailing characters: 3")]
    public void WhatACommandSays(string line, string expected)
    {
        _kit.Open("|one\ntwo\nthree");

        _kit.Press($":{line}<CR>");

        Assert.Equal(expected, _kit.CommandLine.StartsWith("search hit", StringComparison.Ordinal) ? string.Empty : _kit.CommandLine);
        Assert.Equal("|one\ntwo\nthree", _kit.Shown);
    }

    /** <summary>More than two replacements are said, together for :g; and :g without a command says how many lines there are.</summary> */
    [Theory]
    [InlineData("%s/o/0/g", "4 substitutions on 2 lines")]
    [InlineData("%s/two/2/", "")]
    [InlineData("g/o/s/o/0/g", "4 substitutions on 2 lines")]
    [InlineData("g/o/", "2 matching lines")]
    [InlineData("g/three", "1 matching line")]
    [InlineData("g/o/g/o/d", "Cannot do :global recursive")]
    [InlineData("g/w/9d", "Invalid range")]
    public void WhatWasDoneIsSaid(string line, string expected)
    {
        _kit.Open("|one oo\ntwo\nthree");

        _kit.Press($":{line}<CR>");

        Assert.Equal(expected, _kit.CommandLine);
    }

    /** <summary>With the flag c each match is asked about: it is marked, the cursor is on it, and other keys leave the question.</summary> */
    [Fact]
    public void EachMatchIsAskedAbout()
    {
        _kit.Open("|one one\none");

        _kit.Press(":%s/one/1\\r/gc<CR>");
        Assert.Equal("replace with 1\\r (y/n/a/q/l)?", _kit.CommandLine);
        Assert.Equal("|one one\none", _kit.Shown);

        _kit.Press("xj ");
        Assert.Equal("replace with 1\\r (y/n/a/q/l)?", _kit.CommandLine);
        Assert.Equal("|one one\none", _kit.Shown);

        _kit.Press("n");
        Assert.Equal("one |one\none", _kit.Shown);

        _kit.Press("y");
        Assert.Equal("one 1\n\n|one", _kit.Shown);

        _kit.Press("<Esc>");
        Assert.Equal(string.Empty, _kit.CommandLine);
        Assert.Equal("one 1\n\n|one", _kit.Shown);

        _kit.Press("u");
        Assert.Equal("one one\none", _kit.Shown.Replace("|", string.Empty, StringComparison.Ordinal));
    }

    /** <summary>What follows a | waits for the answers, and so do the keys of a macro.</summary> */
    [Fact]
    public void TheRestWaitsForTheAnswers()
    {
        _kit.Open("|one one\ntwo");

        _kit.Press(":s/one/1/gc|2d<CR>");
        Assert.Equal("|one one\ntwo", _kit.Shown);

        _kit.Press("yy");
        Assert.Equal("|1 1", _kit.Shown);

        _kit.Open("|a a\na a");
        _kit.Press("qq:s/a/b/gc<CR>ynjq@q");
        Assert.Equal("b a\nb |a", _kit.Shown);
    }

    /** <summary>A question ends when another file is shown or the cursor is moved by something else, with what was to come after it.</summary> */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AQuestionThatCannotBeAnsweredIsDropped(bool showsOther)
    {
        _kit.Open("|one one\none");
        Editor editor = _kit.Editor;
        _kit.Press(":g/one/s/one/1/gc<CR>y");

        if (showsOther)
        {
            _kit.Open("|other");
            _kit.Press("x");
            Assert.Equal("|ther", _kit.Shown);
            _kit.Workbench.ShowBuffer(editor.Buffer);
        }
        else
        {
            editor.SetSelections(SelectionSet.Caret(editor.Text.Length));
        }

        _kit.Press("ggx");
        Assert.Equal("| one\none", _kit.Shown);
        _kit.Press("uu");
        Assert.Equal("one one\none", _kit.Shown.Replace("|", string.Empty, StringComparison.Ordinal));
    }

    /** <summary>An answer after the text changed, as when the file is read again from disk, replaces nothing.</summary> */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAnswerForAnotherTextIsNone(bool hasFocus)
    {
        _kit.Open("|one one");
        _kit.Press(":s/one/1/gc<CR>");

        if (!hasFocus)
        {
            _kit.Workbench.Focus(WorkbenchRegion.SidePanel);
        }

        _kit.Editor.Buffer.Text.Insert(0, "new ");
        _kit.Workbench.Focus(WorkbenchRegion.Editor);
        _kit.Press("y");

        Assert.Equal("new one one", _kit.Editor.Text.GetText());
    }

    /** <summary>Escape at a question of :g ends it for all lines, but q only for one.</summary> */
    [Theory]
    [InlineData("<Esc>", "|a\na\na")]
    [InlineData("<C-c>", "|a\na\na")]
    [InlineData("qyy", "a\nb\n|b")]
    public void EscapeEndsGlobal(string keys, string expected)
    {
        _kit.Open("|a\na\na");

        _kit.Press($":g/a/s/a/b/c<CR>{keys}");

        Assert.Equal(expected, _kit.Shown);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>:d and :y write the clipboard, after which the keys go on.</summary> */
    [Fact]
    public async Task LinesGoToTheClipboard()
    {
        _kit.Open("|one\ntwo\nthree");

        _kit.Press(":2,3y +<CR>");
        Assert.Equal("two\nthree\n", await _kit.Clipboards.Clipboard.GetTextAsync(TestContext.Current.CancellationToken));

        _kit.Press(":d *<CR>");
        Assert.Equal("one\n", await _kit.Clipboards.PrimarySelection.GetTextAsync(TestContext.Current.CancellationToken));
        Assert.Equal("|two\nthree", _kit.Shown);
    }

    /** <summary>All a line does is one step for undo, also in two files.</summary> */
    [Fact]
    public void ALineIsOneStepForUndo()
    {
        _kit.Open("|one\ntwo\nthree");

        _kit.Press(":d|s/t/T/|$d<CR>");
        Assert.Equal("|Two", _kit.Shown);

        _kit.Press(":undo<CR>");
        Assert.Equal("one\ntwo\nthree", _kit.Shown.Replace("|", string.Empty, StringComparison.Ordinal));

        _kit.Press(":redo<CR>");
        Assert.Equal("|Two", _kit.Shown);

        _kit.Press("ix<Esc>:1<CR>u");
        Assert.Equal("|Two", _kit.Shown);
    }

    /** <summary>:s marks its matches as a search does, and :noh stops that until the next one.</summary> */
    [Fact]
    public void MatchesAreMarkedUntilNoh()
    {
        _kit.Open("|a b a\na");

        _kit.Press(":s/a/c/<CR>");
        Assert.Equal(["a", "a"], _kit.Marked);

        _kit.Press(":noh<CR>");
        Assert.Empty(_kit.Marked);

        _kit.Press("n");
        Assert.Equal("c b |a\na", _kit.Shown);
        Assert.Equal(["a", "a"], _kit.Marked);
    }

    /** <summary>After a file is closed there are no lines for a command, which says so.</summary> */
    [Fact]
    public void WithoutAFileThereAreNoLines()
    {
        foreach (string line in new[] { "d", "%s/a/b/", "g/a/d", "undo" })
        {
            _kit.Press($":{line}<CR>");
            Assert.Equal("No file open", _kit.CommandLine);
        }
    }

    /** <summary>:g shows what it did once it is done, not after each line, but shows each question it asks.</summary> */
    [Fact]
    public void GlobalIsShownAtItsEnd()
    {
        _kit.Open("|" + string.Join('\n', Enumerable.Repeat("a", 500)));
        long version = _kit.Workbench.Current.Version;

        _kit.Press(":g/a/s/a/b/<CR>");
        Assert.InRange(_kit.Workbench.Current.Version - version, 1, 100);
        Assert.Equal("500 substitutions on 500 lines", _kit.CommandLine);
        Assert.False(_kit.Workbench.HoldsEditorView);

        _kit.Press(":g/b/s/b/c/c<CR>");
        Assert.Equal("replace with c (y/n/a/q/l)?", _kit.CommandLine);
        _kit.Press("y<Esc>x");
        Assert.False(_kit.Workbench.HoldsEditorView);
        Assert.StartsWith("c\n|\nb\n", _kit.Shown, StringComparison.Ordinal);
    }

    /** <summary>:g is fast enough on many lines, whether its command takes them away, changes them, or moves them.</summary> */
    [Theory]
    [InlineData("g/a/d", 1)]
    [InlineData("g/a/s/a/bc/", 20_000)]
    [InlineData("g/a/m0", 20_000)]
    [InlineData("%s/a/b\\r/", 40_000)]
    [InlineData("%s/\\n/,/", 1)]
    public void ManyLinesAreFast(string line, int expected)
    {
        _kit.Open("|" + string.Join('\n', Enumerable.Repeat("a line", 20_000)));
        long start = Stopwatch.GetTimestamp();

        _kit.Press($":{line}<CR>");

        Assert.Equal(expected, _kit.Editor.Text.LineCount);
        Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(20), $"It took {Stopwatch.GetElapsedTime(start)}.");
    }
}
