/**
* VimRegistersAndMarksTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for what Vim mode's registers, macros, marks, and jumps do with the rest of
* termde: the clipboard, also a slow or a failing one, other files, undo, the status bar,
* and the key that ends an endless macro. What they do to one text is in VimCompatibilityTests.
*/

using Termde.Core.Editors;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Vim;
using Termde.Sdk.Context;
using Termde.Sdk.Keys;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for registers, macros, marks, and jumps in a workbench.
* </summary>
*/
public sealed class VimRegistersAndMarksTests : IDisposable
{
    /** <summary>A clipboard that answers when told to.</summary> */
    private readonly SlowClipboard _slow = new();

    /** <summary>The workbench, with Vim mode on.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>The registers + and * are the clipboard and the primary selection; others leave both alone.</summary> */
    [Fact]
    public async Task SharedRegistersAreTheClipboards()
    {
        _kit.Open("o|ne two\nsix");

        _kit.Press("yw\"+yyw\"*yw");

        Assert.Equal("one two\n", await _kit.Clipboards.Clipboard.GetTextAsync(TestContext.Current.CancellationToken));
        Assert.Equal("two", await _kit.Clipboards.PrimarySelection.GetTextAsync(TestContext.Current.CancellationToken));
        _kit.Press("j\"+p");
        Assert.Equal("one two\nsix\n|one two", _kit.Shown);
    }

    /**
    * <summary>
    * Text from another program is put as lines when it ends with a line break, whichever kind
    * of break it has.
    * </summary>
    * <param name="text">The clipboard's text.</param>
    * <param name="expected">The text and cursor after putting it.</param>
    */
    [Theory]
    [InlineData("ab", "xa|by")]
    [InlineData("ab\r\n", "xy\n|ab")]
    [InlineData("", "|xy")]
    public async Task TextFromOutsideIsPut(string text, string expected)
    {
        _kit.Open("|xy");
        await _kit.Clipboards.Clipboard.SetTextAsync(text, TestContext.Current.CancellationToken);

        _kit.Press("\"+p");

        Assert.Equal(expected, _kit.Shown);
    }

    /** <summary>A block put on the clipboard is still one when it comes back.</summary> */
    [Fact]
    public void ABlockStaysOneOnTheClipboard()
    {
        _kit.Open("|ab\ncd");

        _kit.Press("<C-v>j\"+y$\"+p");

        Assert.Equal("ab|a\ncdc", _kit.Shown);
    }

    /** <summary>Keys typed while the clipboard is read wait, and work on the text it gave.</summary> */
    [Fact]
    public void KeysWaitForTheClipboard()
    {
        using VimTestKit kit = new(clipboard: _slow);
        kit.Open("|xy");

        kit.Press("\"+pi!<Esc>");

        Assert.Equal("|xy", kit.Shown);
        _slow.Read.SetResult("ab");
        kit.Loop.Until(() => kit.ShownMode == "NORMAL" && kit.Editor.Text.Length == 5);
        Assert.Equal("xa|!by", kit.Shown);
    }

    /** <summary>A put whose text comes when another file is shown is dropped.</summary> */
    [Fact]
    public void APutIsDroppedWithItsEditor()
    {
        using VimTestKit kit = new(clipboard: _slow);
        kit.Open("|xy");
        kit.Press("\"+p");

        kit.Open("|z");
        _slow.Read.SetResult("ab");
        kit.Press("x");
        kit.Loop.Until(() => kit.Editor.Text.Length == 0);

        Assert.Equal("|", kit.Shown);
    }

    /** <summary>A clipboard that cannot be read or written says so, and the text copied is still in the register without a name.</summary> */
    [Fact]
    public void AFailingClipboardIsReported()
    {
        using VimTestKit kit = new(clipboard: _slow);
        kit.Open("|xy");
        _slow.Read.SetException(new IOException("No display."));
        _slow.Fails = true;

        kit.Press("\"+yl");
        kit.Press("\"+p");

        kit.Loop.Until(() => kit.Notifications.Recent.Count == 2);
        Assert.Equal(["Cannot read the clipboard: No display.", "Cannot write the clipboard: Full."], kit.Notifications.Recent.Select(notification => notification.Message).Order());
        kit.Press("p");
        Assert.Equal("x|xy", kit.Shown);
    }

    /** <summary>The registers that name files, and those there are none of yet.</summary> */
    [Fact]
    public void RegistersNameTheFiles()
    {
        _kit.Open("|");
        _kit.Press("\"#p");
        Assert.Equal("|", _kit.Shown);
        _kit.Open("|");

        _kit.Press("\"%p$\"#p\":p\"/p");

        Assert.Equal("2.txt1.txt", _kit.Editor.Text.GetText());
    }

    /**
    * <summary>
    * A register that only says something is not written, and neither the text nor the one
    * without a name changes; one with nothing to say puts nothing.
    * </summary>
    * <param name="keys">The keys, after copying a word.</param>
    */
    [Theory]
    [InlineData("\".dw")]
    [InlineData("\"%yy")]
    [InlineData("\"#x")]
    [InlineData("\":p")]
    [InlineData("\"/p")]
    public void ReadOnlyRegistersAreNotWritten(string keys)
    {
        _kit.Open("|one two");
        _kit.Press("yw");

        _kit.Press(keys);

        Assert.Equal("|one two", _kit.Shown);
        _kit.Press("P");
        Assert.Equal("one| one two", _kit.Shown);
    }

    /** <summary>The status bar shows the register being recorded in, until q ends it.</summary> */
    [Fact]
    public void TheStatusBarShowsTheRecording()
    {
        _kit.Open("|one");

        _kit.Press("qa");
        Assert.Equal(("NORMAL", "recording @a"), (_kit.ShownMode, _kit.Note));
        _kit.Press("ix");
        Assert.Equal(("INSERT", "recording @a"), (_kit.ShownMode, _kit.Note));
        _kit.Press("<Esc>q");
        Assert.Equal(("NORMAL", string.Empty), (_kit.ShownMode, _kit.Note));
    }

    /** <summary>Turning Vim mode off ends the recording; the keys are in the register when it is on again.</summary> */
    [Fact]
    public void TurningItOffEndsTheRecording()
    {
        _kit.Open("|one");
        _kit.Press("qax");

        _kit.SetOn(false);
        _kit.Press("y");
        _kit.SetOn(true);

        Assert.Equal(string.Empty, _kit.Note);
        _kit.Press("@a");
        Assert.Equal("y|e", _kit.Shown);
    }

    /** <summary>A macro that leaves Insert mode on is one step with what is typed after it.</summary> */
    [Fact]
    public void AMacroThatEndsInInsertModeIsOneStep()
    {
        _kit.Open("|xxa!\none");
        _kit.Press("\"ay$jx@a?<Esc>");
        Assert.Equal("xxa!\n!|?", _kit.Shown);

        _kit.Press("u");

        Assert.Equal("xxa!\n|ne", _kit.Shown);
    }

    /** <summary>A macro can go to another file and change it, and each file has its own undo.</summary> */
    [Fact]
    public void AMacroWorksInTwoFiles()
    {
        _kit.Open("|one");
        _kit.Press("mA");
        _kit.Open("|four");
        _kit.Press("qaxx`Axxquu");
        Assert.Equal("|one", _kit.Shown);

        _kit.Press("<C-o>@a");

        Assert.Equal("|e", _kit.Shown);
        _kit.Press("u");
        Assert.Equal("|one", _kit.Shown);
        _kit.Press("<C-o>");
        Assert.Equal("|", _kit.Shown);
        _kit.Press("u");
        Assert.Equal("|ur", _kit.Shown);
    }

    /** <summary>Ctrl+C ends a macro that never ends, and what it did is undone in one step.</summary> */
    [Fact]
    public void CtrlCEndsAMacro()
    {
        _kit.Open("|a");
        _kit.Press("qaqqa~@aq");
        string before = _kit.Shown;

        _kit.Loop.Post(() => _kit.Keys.Press(KeyChord.Parse("ctrl+c")));
        _kit.Press("@a");

        _kit.Press("ix<Esc>u");
        Assert.Equal(before.Length, _kit.Shown.Length);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>Ctrl+C between the @ of a macro and the register's name drops the @ too, so the next key starts a command.</summary> */
    [Fact]
    public void CtrlCDropsTheCommandItStopsIn()
    {
        _kit.Open("|a");
        _kit.Press("qaqqa~@aq");
        int waits = 0;
        using IDisposable subscription = _kit.Events.Subscribe<ContextKeyChanged>(changed =>
        {
            // The first @ is the one typed
            if (changed is { Key: VimContextKeys.State, Value: VimModes.WaitingForCharacter } && ++waits == 2)
            {
                _kit.Keys.Press(KeyChord.Parse("ctrl+c"));
            }
        });

        _kit.Press("@a");

        Assert.Equal((2, string.Empty), (waits, _kit.Pending));
        _kit.Press("i");
        Assert.Equal("INSERT", _kit.ShownMode);
    }

    /** <summary>A macro that plays itself before its end is stopped with a message.</summary> */
    [Fact]
    public void AMacroNestedTooDeepIsStopped()
    {
        _kit.Open("|@ax");

        _kit.Press("\"ay$@a");

        Assert.Equal("|@ax", _kit.Shown);
        Assert.Contains(_kit.Notifications.Recent, notification => notification.Message.Contains("too deeply", StringComparison.Ordinal));
    }

    /** <summary>Marks with capital letters go to other files, also one that was closed, and Ctrl-O comes back.</summary> */
    [Fact]
    public void CapitalMarksReachOtherFiles()
    {
        Editor first = _kit.Open("one\n  t|wo");
        _kit.Press("mA");
        Editor second = _kit.Open("s|ix");

        _kit.Press("`A");
        Assert.Equal((first, "one\n  t|wo"), (_kit.Editor, _kit.Shown));
        _kit.Press("<C-o>");
        Assert.Equal((second, "s|ix"), (_kit.Editor, _kit.Shown));
        _kit.Press("<Tab>");
        Assert.Equal((first, "one\n  t|wo"), (_kit.Editor, _kit.Shown));

        _kit.Loop.Run(() => _kit.Workbench.CloseEditor(first.Buffer));
        _kit.Press("'A");
        Assert.Equal("one\n  |two", _kit.Shown);
    }

    /** <summary>A mark in another file is out of reach of an operator and of a selection.</summary> */
    [Fact]
    public void OperatorsStayInTheirFile()
    {
        _kit.Open("o|ne");
        _kit.Press("mA");
        Editor second = _kit.Open("s|ix");

        _kit.Press("d`A");
        Assert.Equal((second, "s|ix"), (_kit.Editor, _kit.Shown));
        _kit.Press("v`A");
        Assert.Equal((second, "s[i]x"), (_kit.Editor, _kit.Shown));
    }

    /** <summary>Showing another file is a jump, and small marks belong to their file.</summary> */
    [Fact]
    public void ShowingAnotherFileIsAJump()
    {
        _kit.Open("o|ne");
        _kit.Press("ma");
        _kit.Open("si|x");

        _kit.Press("`a");
        Assert.Equal("si|x", _kit.Shown);
        _kit.Press("<C-o>");
        Assert.Equal("o|ne", _kit.Shown);
    }

    /** <summary>Marks follow their lines when something else changes the text, and undo brings back those of lines it brings back.</summary> */
    [Fact]
    public void MarksFollowTheirLines()
    {
        _kit.Open("one\ntw|o\nsix");
        _kit.Press("magg");

        _kit.Loop.Run(() => _kit.Editor.Buffer.Text.Edit([Termde.Sdk.Text.TextEdit.Insert(0, "new\n")]));
        _kit.Press("`a");
        Assert.Equal("new\none\ntw|o\nsix", _kit.Shown);

        _kit.Press("ddgg`a");
        Assert.Equal("|new\none\nsix", _kit.Shown);
        _kit.Press("ugg`a");
        Assert.Equal("new\none\ntw|o\nsix", _kit.Shown);
    }

    /** <summary>There are as many jumps as in Vim, the oldest leaving first.</summary> */
    [Fact]
    public void OldJumpsAreForgotten()
    {
        _kit.Open("|" + string.Join('\n', Enumerable.Repeat("x", 300)));
        for (int line = 2; line <= 250; line++)
        {
            _kit.Press($"{line}G");
        }

        _kit.Press($"{VimMarks.MostJumps - 1}<C-o>");
        int oldest = _kit.Editor.Text.GetPosition(_kit.Editor.Selections.Primary.Active).Line + 1;
        _kit.Press("<C-o>");

        Assert.InRange(oldest, 150, 153);
        Assert.Equal(oldest, _kit.Editor.Text.GetPosition(_kit.Editor.Selections.Primary.Active).Line + 1);
    }

    /** <summary>A clipboard whose text comes when the test says.</summary> */
    private sealed class SlowClipboard : IClipboard
    {
        /** <summary>What reading waits for.</summary> */
        public TaskCompletionSource<string> Read { get; } = new();

        /** <summary>Whether writing fails.</summary> */
        public bool Fails { get; set; }

        /** <inheritdoc/> */
        public string Name => "slow";

        /** <inheritdoc/> */
        public Task<string> GetTextAsync(CancellationToken cancellationToken)
        {
            return Read.Task;
        }

        /** <inheritdoc/> */
        public Task SetTextAsync(string text, CancellationToken cancellationToken)
        {
            return Fails ? Task.FromException(new IOException("Full.")) : Task.CompletedTask;
        }
    }
}
