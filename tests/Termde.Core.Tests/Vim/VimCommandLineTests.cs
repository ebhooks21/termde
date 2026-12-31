/**
* VimCommandLineTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the command line of Vim mode: typing a command, its history and registers,
* completing it, the first commands, and what is said when one cannot be done.
*/
using Termde.Core.Vim;
using Termde.Sdk.Input;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for the command line part of <see cref="VimEngine"/>, and for <see cref="ExFileCommands"/> and <see cref="ExSettingCommands"/>.
* </summary>
*/
public sealed class VimCommandLineTests : IDisposable
{
    /** <summary>The workbench.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>A command is typed under the status bar, with the text cursor there, and Enter runs it.</summary> */
    [Fact]
    public void ACommandIsTypedAndRun()
    {
        _kit.Open("|one");
        Write("other.txt", "two");

        _kit.Press(":e other.txt");
        Assert.Equal(":e other.txt", _kit.CommandLine);
        Assert.Equal(new CursorView(12, 23, CursorShape.Bar, true), _kit.Workbench.Current.Cursor);

        _kit.Press("<CR>");
        Assert.Equal("|two", _kit.Shown);
        Assert.Equal(string.Empty, _kit.CommandLine);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>The line is edited with the keys a search has.</summary> */
    [Theory]
    [InlineData("abc<BS>", ":ab")]
    [InlineData("abc<Left><Left>x", ":axbc")]
    [InlineData("abc<Left><Del>", ":ab")]
    [InlineData("abc<C-b>x<C-e>y", ":xabcy")]
    [InlineData("one two<C-w>", ":one ")]
    [InlineData("one two<Left><C-u>", ":o")]
    [InlineData("a:/?b", ":a:/?b")]
    public void TheLineIsEdited(string keys, string expected)
    {
        _kit.Open("|one");

        _kit.Press(":" + keys);

        Assert.Equal(expected, _kit.CommandLine);
        Assert.Equal("|one", _kit.Shown);
    }

    /** <summary>Escape, Ctrl+C, and Backspace in an empty line close it, and the keys are Normal mode's again.</summary> */
    [Theory]
    [InlineData(":ab<Esc>")]
    [InlineData(":ab<C-c>")]
    [InlineData(":a<BS><BS>")]
    [InlineData(":<CR>")]
    [InlineData(": :<CR>")]
    public void TheLineIsClosed(string keys)
    {
        _kit.Open("|one");

        _kit.Press(keys);
        Assert.Equal(string.Empty, _kit.CommandLine);

        _kit.Press("x");
        Assert.Equal("|ne", _kit.Shown);
    }

    /** <summary>A Visual selection stays while a command is typed, and is over when the line is closed, with the cursor at its start.</summary> */
    [Theory]
    [InlineData("<Esc>")]
    [InlineData("nothing<CR>")]
    public void AVisualSelectionEnds(string end)
    {
        _kit.Open("|one two");

        _kit.Press("vl:");
        Assert.Equal("[on]e two", _kit.Shown);

        _kit.Press(end);
        Assert.Equal("|one two", _kit.Shown);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>A count and a register typed before the colon are dropped.</summary> */
    [Fact]
    public void WhatWasTypedBeforeIsDropped()
    {
        _kit.Open("|abcdef");

        _kit.Press("3:<Esc>x");

        Assert.Equal("|bcdef", _kit.Shown);
    }

    /** <summary>After an operator the colon is no motion: the operator is dropped.</summary> */
    [Fact]
    public void TheColonIsNoMotion()
    {
        _kit.Open("|abc");

        _kit.Press("d:");

        Assert.Equal(string.Empty, _kit.CommandLine);
        Assert.Equal(string.Empty, _kit.Pending);
    }

    /** <summary>In Insert mode a colon is text; after Ctrl+O it opens the line, and typing goes on when it is closed.</summary> */
    [Fact]
    public void TypingGoesOnAfterOneCommand()
    {
        _kit.Open("|x");

        _kit.Press("i:<C-o>:zz<CR>");
        Assert.Equal("Not an editor command: zz", _kit.CommandLine);
        Assert.Equal("INSERT", _kit.ShownMode);

        _kit.Press("a");
        Assert.Equal(":a|x", _kit.Shown);
    }

    /** <summary>What is no command is said as Vim says it, until the next command.</summary> */
    [Theory]
    [InlineData("nothing at all", "Not an editor command: nothing at all")]
    [InlineData("  :nothing ", "Not an editor command: nothing")]
    [InlineData("sx", "Not an editor command: sx")]
    [InlineData("colo", "default")]
    [InlineData("col", "Not an editor command: col")]
    [InlineData("edits a", "Not an editor command: edits a")]
    [InlineData("Quit a", "Not an editor command: Quit a")]
    [InlineData("!ls", "Not an editor command: !ls")]
    [InlineData("e", "")]
    [InlineData("undo! x", "No ! allowed: undo")]
    [InlineData("se", "Argument required")]
    public void WhatACommandSays(string line, string expected)
    {
        _kit.Open("|one");

        _kit.Press($":{line}<CR>");
        Assert.Equal(expected, _kit.CommandLine);

        _kit.Press("l");
        Assert.Equal(string.Empty, _kit.CommandLine);
    }

    /** <summary>An error is in the error style; other messages are not.</summary> */
    [Fact]
    public void AnErrorHasItsStyle()
    {
        _kit.Open("|one");

        _kit.Press(":zz<CR>");
        Assert.Equal(StyleTokens.Error, Assert.Single(_kit.Workbench.Current.CommandLine!.Spans).Style);

        _kit.Press(":colorscheme<CR>");
        Assert.Equal(StyleTokens.Default, Assert.Single(_kit.Workbench.Current.CommandLine!.Spans).Style);
    }

    /** <summary>Up and Down go through the commands typed before that start as the typed one; searches have their own.</summary> */
    [Fact]
    public void TheHistoryIsFilteredByWhatIsTyped()
    {
        _kit.Open("|one");
        _kit.Press(":aa<CR>:b x<CR>:ab<CR>/one<CR>");

        _kit.Press(":<Up>");
        Assert.Equal(":ab", _kit.CommandLine);
        _kit.Press("<C-u>a<Up><Up>");
        Assert.Equal(":aa", _kit.CommandLine);
        _kit.Press("<Up>");
        Assert.Equal(":aa", _kit.CommandLine);
        _kit.Press("<C-n><Down>");
        Assert.Equal(":a", _kit.CommandLine);
        _kit.Press("<Esc>/<C-p>");
        Assert.Equal("/one", _kit.CommandLine);
    }

    /** <summary>Ctrl+R and a register's name insert its text, lines apart by a blank; another key drops it.</summary> */
    [Fact]
    public void ARegisterIsInserted()
    {
        _kit.Open("|one\ntwo");

        _kit.Press("yj:a<C-r>\"");
        Assert.Equal(":aone two", _kit.CommandLine);
        _kit.Press("<C-u><C-r><Esc>b");
        Assert.Equal(":b", _kit.CommandLine);
        _kit.Press("<C-r><Left>c<C-r><CR>d");
        Assert.Equal(":bcd", _kit.CommandLine);
        _kit.Press("<Esc>\"+yw/<C-r>+");
        Assert.Equal("/one", _kit.CommandLine);
    }

    /** <summary>The register : has the last command, and @: runs it again, as often as the count; @@ does too.</summary> */
    [Fact]
    public void TheLastCommandIsRunAgain()
    {
        _kit.ReadSettings();
        _kit.Open("|one");
        _kit.Press("@:");
        Assert.Equal(string.Empty, _kit.CommandLine);

        _kit.Enter("set vim.smart-case!");
        Assert.True(_kit.Settings.GetValue(VimSettings.SmartCase));
        _kit.Press("@:");
        _kit.Loop.Until(() => !_kit.Settings.GetValue(VimSettings.SmartCase));
        _kit.Press("@@");
        _kit.Loop.Until(() => _kit.Settings.GetValue(VimSettings.SmartCase));

        _kit.Press("\":P");
        _kit.Loop.Until(() => _kit.Shown == "set vim.smart-case|!one");
    }

    /** <summary>A command that cannot be done ends a macro, and what a macro runs is not kept in the history.</summary> */
    [Fact]
    public void AFailedCommandEndsAMacro()
    {
        _kit.Open("|:zz\nx\nabc");

        // The register has two lines, whose ends are Enter
        _kit.Press("\"a2yyG:typed<CR>@a");
        Assert.Equal(":zz\nx\n|abc", _kit.Shown);
        Assert.Equal("Not an editor command: zz", _kit.CommandLine);

        _kit.Press(":<Up>");
        Assert.Equal(":typed", _kit.CommandLine);
    }

    /** <summary>A line that is closed without doing what is typed ends a macro, as in Vim.</summary> */
    [Theory]
    [InlineData(":e<Esc>")]
    [InlineData(":<BS>")]
    [InlineData("/x<Esc>")]
    [InlineData("?<BS>")]
    public void ALineThatIsClosedEndsAMacro(string keys)
    {
        _kit.Open("|abc");
        _kit.Press($"qa{keys}xq");
        Assert.Equal("|bc", _kit.Shown);

        _kit.Press("@a");

        Assert.Equal("|bc", _kit.Shown);
        Assert.Equal(string.Empty, _kit.CommandLine);
    }

    /** <summary>A command that works lets a macro go on, and its keys wait until it is done.</summary> */
    [Fact]
    public void AMacroGoesOnAfterACommand()
    {
        _kit.ReadSettings();
        _kit.Open("|abcdef");

        _kit.Press("qa:set vim.smart-case!<CR>xq");
        _kit.Loop.Until(() => _kit.Settings.GetValue(VimSettings.SmartCase) && _kit.Note.Length == 0);
        Assert.Equal("|bcdef", _kit.Shown);

        _kit.Press("2@a");
        _kit.Loop.Until(() => _kit.Shown == "|def");
        Assert.True(_kit.Settings.GetValue(VimSettings.SmartCase));
    }

    /** <summary>The line starts with the lines selected, or with as many as the count, which can be edited.</summary> */
    [Theory]
    [InlineData("Vj:", "'<,'>")]
    [InlineData("<C-v>j:", "'<,'>")]
    [InlineData("3:", ".,.+2")]
    [InlineData("1:", ".")]
    [InlineData(":", "")]
    [InlineData("Vj:<C-u>2", "2")]
    public void TheLineStartsWithTheLinesMeant(string keys, string expected)
    {
        _kit.Open("|one\ntwo\nthree");

        _kit.Press(keys);

        Assert.Equal(":" + expected, _kit.CommandLine);
    }

    /** <summary>Lines that cannot be gone to say why, and nothing after them is done.</summary> */
    [Theory]
    [InlineData("'x", "Mark not set: x")]
    [InlineData("'", "Expected the name of a mark after '")]
    [InlineData("-9", "Invalid range")]
    [InlineData("?two? -9", "Invalid range")]
    [InlineData("/zz/", "Pattern not found: zz")]
    [InlineData("?zz", "Pattern not found: zz")]
    [InlineData("//", "No previous search pattern")]
    [InlineData("3zz", "Not an editor command: zz")]
    [InlineData("2,3set x", "No range allowed: set")]
    [InlineData("2,3b", "Invalid range")]
    [InlineData("2b x", "Trailing characters: x")]
    public void LinesThatCannotBeAreSaid(string typed, string expected)
    {
        _kit.Open("one\n|two\nthree");

        _kit.Press($":{typed.Replace("<", "<lt>", StringComparison.Ordinal)}<CR>");

        Assert.Equal(expected, _kit.CommandLine);
        Assert.Equal("one\n|two\nthree", _kit.Shown);

        _kit.Press($":{typed}|3<CR>");
        Assert.Equal(typed switch { "?zz" => "Pattern not found: zz|3", "'" => "Mark not set: |", _ => expected }, _kit.CommandLine);
        Assert.Equal("one\n|two\nthree", _kit.Shown);
    }

    /** <summary>A pattern before a command searches: it says when it goes around, and is marked, kept in the history, and repeated by n.</summary> */
    [Fact]
    public void APatternForALineIsASearch()
    {
        _kit.Open("one\ntwo\n|three");

        _kit.Press(":/one/<CR>");
        Assert.Equal("search hit BOTTOM, continuing at TOP", _kit.CommandLine);
        Assert.Equal("|one\ntwo\nthree", _kit.Shown);

        _kit.Press(":?t?<CR>");
        Assert.Equal("search hit TOP, continuing at BOTTOM", _kit.CommandLine);
        _kit.Press("n");
        Assert.Equal("one\n|two\nthree", _kit.Shown);
        _kit.Press("/<Up>");
        Assert.Equal("/t", _kit.CommandLine);
        _kit.Press("<Up>");
        Assert.Equal("/one", _kit.CommandLine);
    }

    /** <summary>Lines before the first and after the last are searched from too.</summary> */
    [Theory]
    [InlineData("0;/o/", "|one\ntwo\none")]
    [InlineData("0;?o?", "one\ntwo\n|one")]
    [InlineData("99;?o?", "one\n|two\none")]
    [InlineData("99/o/", "|one\ntwo\none")]
    [InlineData("0?e?", "|one\ntwo\none")]
    public void ASearchStartsOutsideTheText(string typed, string expected)
    {
        _kit.Open("one\n|two\none");

        _kit.Press($":{typed}<CR>");

        Assert.Equal(expected, _kit.Shown);
    }

    /** <summary>A macro ends at lines that cannot be found, and goes on after those that can.</summary> */
    [Fact]
    public void AMacroGoesToLines()
    {
        _kit.Open("|abc\ndef\nghi");

        _kit.Press("qa:+1<CR>xq2@a");

        Assert.Equal("abc\nef\n|i", _kit.Shown.Replace("|hi", "|i", StringComparison.Ordinal));
        _kit.Press("u:1<CR>qb:'x<CR>q@bx");
        Assert.StartsWith("|bc", _kit.Shown, StringComparison.Ordinal);
    }

    /** <summary>Commands separated by | run one after another, each in the file shown by then.</summary> */
    [Fact]
    public void CommandsRunOneAfterAnother()
    {
        Write("a.txt", "one\ntwo\nthree");
        _kit.Open("|x\ny\nz");
        int first = _kit.Editor.Buffer.Id;

        _kit.Press(":2|e a.txt|3<CR>");
        Assert.Equal("one\ntwo\n|three", _kit.Shown);

        _kit.Press($":{first}b<CR>");
        Assert.Equal("|x\ny\nz", _kit.Shown);

        _kit.Press(":zz|b a.txt<CR>");
        Assert.Equal("Not an editor command: zz", _kit.CommandLine);
        Assert.Equal("|x\ny\nz", _kit.Shown);
    }

    /** <summary>A capital mark in another file is no line of this one.</summary> */
    [Fact]
    public void AMarkInAnotherFileIsNoLine()
    {
        Write("a.txt", "one\ntwo");
        _kit.Open("|x\ny");

        _kit.Press("mA:e a.txt<CR>:'A<CR>");

        Assert.Equal("Mark in another file: A", _kit.CommandLine);
    }

    /** <summary>Without an editor there are no lines, but an open file's number can be typed.</summary> */
    [Fact]
    public void LinesNeedAnEditor()
    {
        _kit.Press(":3<CR>");
        Assert.Equal("No file open", _kit.CommandLine);

        _kit.Press(":3b<CR>");
        Assert.Equal("Buffer 3 does not exist", _kit.CommandLine);
    }

    /** <summary>With no editor open, files are opened from the command line too.</summary> */
    [Fact]
    public void ACommandIsTypedWithoutAnEditor()
    {
        Write("a.txt", "one");
        Assert.Null(_kit.Workbench.ActiveEditor);

        _kit.Press("x:zz<CR>");
        Assert.Equal("Not an editor command: zz", _kit.CommandLine);

        _kit.Press(":e a.t");
        Assert.Equal(new CursorView(6, 23, CursorShape.Bar, true), _kit.Workbench.Current.Cursor);
        _kit.Press("<Tab><C-r><Esc><CR>");
        Assert.Equal("|one", _kit.Shown);

        _kit.Press("x");
        Assert.Equal("|ne", _kit.Shown);
    }

    /** <summary>Escape closes the line without an editor, and is not Vim's when none is typed.</summary> */
    [Fact]
    public void EscapeClosesTheLineWithoutAnEditor()
    {
        _kit.Press(":e<Esc>");
        Assert.Equal(string.Empty, _kit.CommandLine);
        Assert.Null(_kit.Workbench.Current.Cursor);

        _kit.Press("e");
        Assert.Equal(string.Empty, _kit.CommandLine);
        Assert.False(_kit.Dispatcher.IsEnabled(VimCommands.EscapeId));
    }

    /** <summary>A paste goes in the line, with an editor or without one.</summary> */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APasteGoesInTheLine(bool hasEditor)
    {
        if (hasEditor)
        {
            _kit.Open("|one");
        }

        _kit.Press(":e ");
        _kit.Loop.Run(() => _kit.Events.Publish(new TextPasted("a b\n")));

        Assert.Equal(":e a b", _kit.CommandLine);
    }

    /** <summary>Turning Vim mode off, showing another editor, and a click close the line.</summary> */
    [Fact]
    public void TheLineClosesWithWhatItWasFor()
    {
        _kit.Open("|one");
        _kit.Press(":ab");
        _kit.Open("|two");
        Assert.Equal(string.Empty, _kit.CommandLine);

        _kit.Press(":ab");
        _kit.Mouse(MouseAction.Press, 2, 0);
        Assert.Equal(string.Empty, _kit.CommandLine);

        _kit.Press(":ab");
        _kit.SetOn(false);
        _kit.SetOn(true);
        Assert.Equal(string.Empty, _kit.CommandLine);
    }

    /** <summary>Tab puts in the first command, shows all in the status bar's row, and goes through them and back to what was typed.</summary> */
    [Fact]
    public void CommandsAreCompleted()
    {
        _kit.Open("|one");

        _kit.Press(":s<Tab>");
        Assert.Equal(":saveas", _kit.CommandLine);
        Assert.Equal("[saveas] set substitute", _kit.Choices);

        _kit.Press("<Tab>");
        Assert.Equal(":set", _kit.CommandLine);
        Assert.Equal("saveas [set] substitute", _kit.Choices);

        _kit.Press("<S-Tab><S-Tab>");
        Assert.Equal(":s", _kit.CommandLine);
        Assert.Equal("saveas set substitute", _kit.Choices);

        _kit.Press("<S-Tab>");
        Assert.Equal(":substitute", _kit.CommandLine);

        _kit.Press("<Tab><Tab>x");
        Assert.Equal(":saveasx", _kit.CommandLine);
        Assert.Equal(string.Empty, _kit.Choices);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>One completion alone is put in without showing it, and Tab where nothing fits does nothing.</summary> */
    [Fact]
    public void OneCompletionIsPutIn()
    {
        _kit.Open("|one");

        _kit.Press(":col<Tab>");
        Assert.Equal(":colorscheme", _kit.CommandLine);
        Assert.Equal(string.Empty, _kit.Choices);

        _kit.Press("<C-u>zz<Tab> a<Tab>");
        Assert.Equal(":zz a", _kit.CommandLine);
    }

    /** <summary>What is before the cursor is completed, and what is after it stays.</summary> */
    [Fact]
    public void CompletionStopsAtTheCursor()
    {
        _kit.Open("|one");

        _kit.Press(":e name<C-b><Right><Tab>");

        Assert.Equal(":edit name", _kit.CommandLine);
        Assert.Equal(5, _kit.Workbench.Current.Cursor!.Column);
    }

    /** <summary>Paths are completed folder by folder, shown by their last name; hidden ones once a dot is typed.</summary> */
    [Fact]
    public void PathsAreCompleted()
    {
        Write("src/one/a b.txt", "found");
        Write("src/one/b.txt", string.Empty);
        Write("src/two.txt", string.Empty);
        Write("src/.hidden", string.Empty);
        _kit.Open("|x");

        _kit.Press(":e sr<Tab>");
        Assert.Equal(":e src/", _kit.CommandLine);
        _kit.Press("<Tab>");
        Assert.Equal(":e src/one/", _kit.CommandLine);
        Assert.Equal("[one/] two.txt", _kit.Choices);
        _kit.Press("<Tab>");
        Assert.Equal(":e src/two.txt", _kit.CommandLine);
        _kit.Press("<C-w><C-w>");
        _kit.Press("<C-u>e ~/src/.<Tab>");
        Assert.Equal(":e ~/src/.hidden", _kit.CommandLine);
        _kit.Press("<C-u>e src/one/a<Tab><CR>");
        Assert.Equal("|found", _kit.Shown);
        _kit.Press(":e src/one/a\\ b.txt<CR>");
        Assert.Equal(string.Empty, _kit.CommandLine);
        Assert.Equal("|found", _kit.Shown);
    }

    /** <summary>:edit opens in the tab on top, a new file too; a folder and a file that cannot be read are said.</summary> */
    [Fact]
    public void FilesAreOpened()
    {
        _kit.Open("|one");
        Directory.CreateDirectory(Path.Combine(_kit.Home, "folder"));

        _kit.Press(":edit new.txt<CR>");
        Assert.Equal("new.txt", _kit.Editor.Buffer.Name);
        Assert.Single(_kit.Workbench.Editors);
        Assert.Equal(2, _kit.Buffers.Buffers.Count);

        _kit.Press(":e folder<CR>");
        Assert.Equal("folder is a folder", _kit.CommandLine);
        Assert.Equal("new.txt", _kit.Editor.Buffer.Name);
    }

    /** <summary>:buffer shows an open file by its number or a part of its name that no other has.</summary> */
    [Fact]
    public void BuffersAreShown()
    {
        Write("alpha.txt", "a");
        Write("src/alpha.txt", "b");
        Write("beta.txt", "c");
        _kit.Press(":e alpha.txt<CR>:e src/alpha.txt<CR>:e beta.txt<CR>");
        int first = _kit.Buffers.Buffers[0].Id;

        _kit.Press($":b{first}<CR>");
        Assert.Equal("|a", _kit.Shown);
        _kit.Press(":b src<CR>");
        Assert.Equal("|b", _kit.Shown);
        _kit.Press(":buffer alpha.txt<CR>");
        Assert.Equal("|a", _kit.Shown);
        _kit.Press(":b<CR>");
        Assert.Equal("|a", _kit.Shown);

        _kit.Press(":b alpha<CR>");
        Assert.Equal("More than one match for alpha", _kit.CommandLine);
        _kit.Press(":b zz<CR>");
        Assert.Equal("No matching buffer for zz", _kit.CommandLine);
        _kit.Press(":b 99999999999<CR>");
        Assert.Equal("Buffer 99999999999 does not exist", _kit.CommandLine);

        _kit.Press(":b lph<Tab><Tab>");
        Assert.Equal(":b src/alpha.txt", _kit.CommandLine);
        Assert.Equal("alpha.txt [src/alpha.txt]", _kit.Choices);
    }

    /** <summary>:set shows and changes settings, in the user's file.</summary> */
    [Fact]
    public void SettingsAreSet()
    {
        _kit.ReadSettings();
        _kit.Open("|one");

        Assert.Equal("editor.tab-size=4", _kit.Enter("set editor.tab-size"));
        Assert.Equal(string.Empty, _kit.Enter("set editor.tab-size=8 vim.ignore-case"));
        Assert.Contains("editor.tab-size = 8", File.ReadAllText(_kit.SettingsFile), StringComparison.Ordinal);
        Assert.Equal("editor.tab-size=8  vim.ignore-case", _kit.Enter("set editor.tab-size? vim.ignore-case?"));
        Assert.Equal(string.Empty, _kit.Enter("set novim.ignore-case editor.tab-size&"));
        Assert.Equal("editor.tab-size=4  novim.ignore-case", _kit.Enter("se editor.tab-size vim.ignore-case?"));
        Assert.DoesNotContain("tab-size", File.ReadAllText(_kit.SettingsFile), StringComparison.Ordinal);
        Assert.Equal(string.Empty, _kit.Enter("set vim.smart-case=true editor.line-numbers:relative"));
        Assert.Equal("vim.smart-case  editor.line-numbers=relative", _kit.Enter("set vim.smart-case? editor.line-numbers"));
    }

    /** <summary>Vim's names for options work too, long and short, and change the setting each is.</summary> */
    [Theory]
    [InlineData("ts=2 sw?", "shiftwidth=2", "editor.tab-size=2")]
    [InlineData("tabstop=8 tabstop& ts", "tabstop=4", "editor.tab-size=4")]
    [InlineData("noet et?", "noexpandtab", "noeditor.insert-spaces")]
    [InlineData("invet et?", "noexpandtab", "noeditor.insert-spaces")]
    [InlineData("nonu nu? rnu?", "nonumber  norelativenumber", "editor.line-numbers=off")]
    [InlineData("rnu nu? rnu?", "number  relativenumber", "editor.line-numbers=relative")]
    [InlineData("rnu nornu nu? rnu?", "number  norelativenumber", "editor.line-numbers=absolute")]
    [InlineData("nonu rnu! rnu!", "", "editor.line-numbers=absolute")]
    [InlineData("nu! nu?", "nonumber", "editor.line-numbers=off")]
    [InlineData("noai ai?", "noautoindent", "editor.auto-indent=none")]
    [InlineData("noai ai", "", "editor.auto-indent=full")]
    [InlineData("so=5 so", "scrolloff=5", "editor.scroll-off=5")]
    [InlineData("wrap wrap?", "wrap", "editor.soft-wrap")]
    [InlineData("invwrap ic scs! nohls", "", "editor.soft-wrap")]
    [InlineData("nowrap ts=x", "tabstop must be a whole number", "noeditor.soft-wrap")]
    [InlineData("nots", "Unknown setting: nots", "editor.tab-size=4")]
    [InlineData("nu=x", "number must be absolute, relative, or off", "editor.line-numbers=absolute")]
    [InlineData("list", "Unknown setting: list", "editor.tab-size=4")]
    public void OptionsOfVimAreSettings(string argument, string said, string setting)
    {
        _kit.ReadSettings();
        _kit.Open("|one");

        Assert.Equal(said, _kit.Enter($"set {argument}"));

        string key = setting.Split('=')[0];
        Assert.Equal(setting, _kit.Enter($"set {(key.StartsWith("noeditor", StringComparison.Ordinal) ? key[2..] : key)}?"));
    }

    /** <summary>A file that is indented otherwise keeps its own tab size, and :set says so.</summary> */
    [Fact]
    public void AFilesOwnIndentationWins()
    {
        _kit.ReadSettings();
        _kit.Open("|a\n\tb\n\tc\n\td");

        Assert.Equal(string.Empty, _kit.Enter("set noet"));
        Assert.Equal("This file keeps tabs, by its own indentation or .editorconfig", _kit.Enter("set et"));
    }

    /** <summary>Vim's names are completed before the settings' keys.</summary> */
    [Fact]
    public void OptionsOfVimAreCompleted()
    {
        _kit.Open("|one");

        _kit.Press(":set nu<Tab>");
        Assert.Equal(":set number", _kit.CommandLine);

        _kit.Press("<C-u>set nonu<Tab>");
        Assert.Equal(":set nonumber", _kit.CommandLine);

        _kit.Press("<C-u>set wrap=<Tab>");
        Assert.Equal(":set wrap=true", _kit.CommandLine);
    }

    /** <summary>What :set cannot do is said, and nothing after it is done.</summary> */
    [Theory]
    [InlineData("nothing", "Unknown setting: nothing")]
    [InlineData("noeditor.tab-size", "Unknown setting: noeditor.tab-size")]
    [InlineData("editor.tab-size!", "Invalid argument: editor.tab-size!")]
    [InlineData("novim.smart-case?", "Invalid argument: novim.smart-case?")]
    [InlineData("vim.smart-case?x", "Invalid argument: vim.smart-case?x")]
    [InlineData("vim.smart-case=on", "vim.smart-case must be true or false")]
    [InlineData("editor.tab-size=x", "editor.tab-size must be a whole number")]
    public void WhatCannotBeSetIsSaid(string argument, string expected)
    {
        _kit.ReadSettings();
        _kit.Open("|one");

        Assert.Equal(expected, _kit.Enter($"set {argument} vim.ignore-case"));
        Assert.False(_kit.Settings.GetValue(VimSettings.IgnoreCase));
    }

    /** <summary>Settings are completed by their keys, after "no" for those that are on or off, and by the values they allow.</summary> */
    [Theory]
    [InlineData("vim.s<Tab>", ":set vim.smart-case", "")]
    [InlineData("vim.<Tab>", ":set vim.highlight-search", "[vim.highlight-search] vim.ignore-case vim.smart-case")]
    [InlineData("novim.s<Tab>", ":set novim.smart-case", "")]
    [InlineData("vim.smart-case vim.i<Tab>", ":set vim.smart-case vim.ignore-case", "")]
    [InlineData("vim.smart-case=<Tab>", ":set vim.smart-case=true", "[true] false")]
    [InlineData("editor.line-numbers=r<Tab>", ":set editor.line-numbers=relative", "")]
    [InlineData("editor.tab-size=<Tab>", ":set editor.tab-size=4", "")]
    [InlineData("zz=<Tab>", ":set zz=", "")]
    public void SettingsAreCompleted(string keys, string line, string choices)
    {
        _kit.Open("|one");

        _kit.Press($":set {keys}");

        Assert.Equal(line, _kit.CommandLine);
        Assert.Equal(choices, _kit.Choices);
    }

    /** <summary>:colorscheme completes the schemes' names, writes the one named, and says which is in use.</summary> */
    [Fact]
    public void ColorschemesAreSet()
    {
        _kit.ReadSettings();
        _kit.Open("|one");
        Write("config/colorschemes/dusk.toml", string.Empty);

        _kit.Press(":colo d<Tab><Tab>");
        Assert.Equal("default [default-dark] default-light dusk", _kit.Choices);
        _kit.Press("<Esc>");
        Assert.Equal(string.Empty, _kit.Enter("colo default-dark"));
        Assert.Equal("default-dark", _kit.Enter("colorscheme"));
        Assert.Equal("Cannot find colorscheme zz", _kit.Enter("colorscheme zz"));
    }

    /** <summary>
    * Writes a file in the folder paths start from.
    * </summary>
    * <param name="path">The file, from that folder.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string path, string text)
    {
        string full = Path.Combine(_kit.Home, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
}
