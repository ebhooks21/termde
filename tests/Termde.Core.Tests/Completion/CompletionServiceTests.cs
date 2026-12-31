/**
* CompletionServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests completing what is typed: when the list opens and closes, what is in it, what
* accepting one changes, and its keys in both presets.
*/

using Termde.Core.Completion;
using Termde.Core.Editors;
using Termde.Core.Tests.Vim;
using Termde.Sdk.Completion;
using Termde.Sdk.Input;
using Termde.Sdk.Keys;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Completion;

/**
* <summary>
* Tests for <see cref="CompletionService"/> and <see cref="CompletionCommands"/>.
* </summary>
*/
public sealed class CompletionServiceTests : IDisposable
{
    /** <summary>What completes the files.</summary> */
    private readonly FakeProvider _provider = new();

    /** <summary>The workbench, with the standard keys unless a test turns Vim mode on.</summary> */
    private readonly VimTestKit _kit;

    /** <summary>Creates the workbench.</summary> */
    public CompletionServiceTests()
    {
        _kit = new VimTestKit(isOn: false, provider: _provider);
    }

    /** <summary>What the list shows, the selected one in brackets; empty when it is closed.</summary> */
    private string Listed => string.Join(' ', (_kit.Workbench.Current.Completion?.Rows ?? []).Select(row => row.IsSelected ? $"[{TextOf(row.Text)}]" : TextOf(row.Text)));

    /** <summary>What the box beside it says.</summary> */
    private string Details => string.Join('\n', (_kit.Workbench.Current.Completion?.Details?.Lines ?? []).Select(TextOf));

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>A word's first letter opens the list, more of it narrows it, the best match first, and Enter puts the one selected in the text.</summary> */
    [Fact]
    public void AWordIsCompleted()
    {
        _provider.Say("Append", "AppendLine", "Equals", "stringBuilder");
        _kit.Open("x = |;");
        _kit.Press("a");
        Assert.Equal("[Append] AppendLine", Listed);
        _kit.Press("l");
        Assert.Equal("[AppendLine]", Listed);
        _kit.Press("<CR>");
        Assert.Equal("x = AppendLine|;", _kit.Shown);
        Assert.Empty(Listed);
        Assert.Single(_provider.Requests);

        _kit.Press(" b");
        Assert.Equal("[stringBuilder]", Listed);
        _kit.Press("<Esc>u");
        Assert.Empty(Listed);
        Assert.Equal("x = AppendLine bu|;", _kit.Shown);
    }

    /** <summary>A number, and what is in the middle of a word, start nothing; nor does anything while the setting is off.</summary> */
    [Fact]
    public void SomeTypingStartsNothing()
    {
        _provider.Say("abc", "x1");
        _kit.Open("|");
        _kit.Press("1a");
        Assert.Empty(_provider.Requests);
        _kit.Open("|bc");
        _kit.Press("a");
        Assert.Empty(_provider.Requests);

        _kit.Set(EditorSettings.AutoComplete, false);
        _kit.Open("|");
        _kit.Press("a.");
        Assert.Empty(_provider.Requests);
        _kit.Press("<C-space>");
        Assert.Equal("[abc] x1", Listed);
    }

    /** <summary>A character of the provider's asks at once, and what follows the word closes the list.</summary> */
    [Fact]
    public void ATriggerAsks()
    {
        _provider.Say("Length", "Count");
        _kit.Open("|");
        _kit.Press("s.");
        Assert.Equal([null, '.'], _provider.Requests.Select(request => request.Trigger));
        Assert.Equal("[Count] Length", Listed);
        _kit.Press("l");
        Assert.Equal("[Length]", Listed);
        _kit.Press("<BS>");
        Assert.Equal("[Count] Length", Listed);
        _kit.Press("<BS>");
        Assert.Empty(Listed);

        _kit.Press(".c;");
        Assert.Empty(Listed);
        Assert.Equal("s.c;|", _kit.Shown);
    }

    /** <summary>A - goes on a name that has one, and otherwise ends the word.</summary> */
    [Fact]
    public void NamesMayHaveOtherCharacters()
    {
        _provider.Say("back", "back-color", "color");
        _kit.Open("|");
        _kit.Press("back-c");
        Assert.Equal("[back-color]", Listed);
        _kit.Press("<Tab> ba-c");
        Assert.Equal("back-color ba-c|", _kit.Shown);
        Assert.Equal("[back-color]", Listed);
        _kit.Press("<Esc> x-c");
        Assert.Equal("[color] back-color", Listed);
    }

    /** <summary>A list that may lack some is asked for again as more is typed, one request at a time, and what is known shows meanwhile.</summary> */
    [Fact]
    public void AnIncompleteListIsAskedForAgain()
    {
        _provider.IsHeld = true;
        _kit.Open("|");
        _kit.Press("abc");
        Assert.Single(_provider.Requests);
        Assert.Empty(Listed);

        _provider.Answer(_kit, isIncomplete: true, "abcd", "xyz");
        Assert.Equal("[abcd]", Listed);
        Assert.Equal([1, 3], _provider.Requests.Select(request => request.Offset));
        _kit.Press("e");
        Assert.Empty(Listed);
        _provider.Answer(_kit, isIncomplete: true, "abcd");
        _provider.Answer(_kit, isIncomplete: false, "abcde", "abcef");
        Assert.Equal("[abcef] abcde", Listed);

        // The whole list is known now
        _kit.Press("f<BS>");
        Assert.Equal(3, _provider.Requests.Count);
    }

    /** <summary>An answer that comes after the cursor left the word is dropped.</summary> */
    [Fact]
    public void ALateAnswerIsDropped()
    {
        _provider.IsHeld = true;
        _kit.Open("one |");
        _kit.Press("a<left>");
        _provider.Answer(_kit, isIncomplete: false, "abc");
        Assert.Empty(Listed);
        Assert.True(_provider.Tokens[0].IsCancellationRequested);
    }

    /** <summary>What failed keeps what is shown, and does not stop the next request.</summary> */
    [Fact]
    public void AFailureKeepsTheList()
    {
        _provider.IsHeld = true;
        _kit.Open("|");
        _kit.Press("a");
        _provider.Answer(_kit, isIncomplete: true, "abc");
        _kit.Press("b");
        _provider.Fail(_kit);
        Assert.Equal("[abc]", Listed);
        _kit.Press("c");
        _provider.Answer(_kit, isIncomplete: true, "abcd");
        Assert.Equal("[abcd]", Listed);

        // Once closed, the word asks for nothing more
        _kit.Press("<Esc>d");
        Assert.Equal(3, _provider.Requests.Count);
        Assert.Empty(Listed);
    }

    /** <summary>Arrows and pages go through the list, which wraps and scrolls; Escape closes it for the word, and Ctrl+Space opens it again.</summary> */
    [Fact]
    public void KeysGoThroughTheList()
    {
        _provider.Say([.. Enumerable.Range(10, 25).Select(number => $"a{number}")]);
        _kit.Open("|");
        _kit.Press("a<down>");
        Assert.StartsWith("a10 [a11] a12", Listed, StringComparison.Ordinal);
        _kit.Press("<up><up>");
        Assert.EndsWith("a33 [a34]", Listed, StringComparison.Ordinal);
        Assert.Equal((15, 25), (_kit.Workbench.Current.Completion!.First, _kit.Workbench.Current.Completion.Count));
        _kit.Press("<down><pagedown>");
        Assert.Contains("[a20]", Listed, StringComparison.Ordinal);
        _kit.Press("<pageup><pageup>");
        Assert.StartsWith("[a10]", Listed, StringComparison.Ordinal);

        _kit.Press("<Esc>");
        Assert.Empty(Listed);
        Assert.Equal("a|", _kit.Shown);
        _kit.Press("1");
        Assert.Empty(Listed);
        _kit.Press("<C-space>");
        Assert.StartsWith("[a10]", Listed, StringComparison.Ordinal);

        // Closed before a word, it opens with the word
        _kit.Open("|");
        _kit.Press("<C-space><Esc>");
        Assert.Empty(Listed);
        _kit.Press("a");
        Assert.StartsWith("[a10]", Listed, StringComparison.Ordinal);
    }

    /** <summary>Tab opens the list after a word or a dot, and accepts from it; elsewhere, and with the setting off, it indents.</summary> */
    [Fact]
    public void TabCompletesAfterAWord()
    {
        _provider.Say("Length");
        _kit.Open("s.Le|");
        _kit.Press("<Tab>");
        Assert.Equal("[Length]", Listed);
        _kit.Press("<Tab>");
        Assert.Equal("s.Length|", _kit.Shown);

        _kit.Open("s.|");
        _kit.Press("<Tab>");
        Assert.Equal("[Length]", Listed);

        _kit.Open("a |");
        _kit.Press("<Tab>");
        Assert.Equal("a   |", _kit.Shown);
        _kit.Set(EditorSettings.TabCompletes, false);
        _kit.Open("ab|");
        _kit.Press("<Tab>");
        Assert.Equal("ab  |", _kit.Shown);

        _provider.IsOn = false;
        _kit.Set(EditorSettings.TabCompletes, true);
        _kit.Open("ab|");
        _kit.Press("<Tab>");
        Assert.Equal("ab  |", _kit.Shown);
    }

    /** <summary>Enter breaks the line when the word is whole already, and always with the setting off.</summary> */
    [Fact]
    public void EnterMayBreakTheLine()
    {
        _provider.Say("end", "endless");
        _kit.Open("|");
        _kit.Press("end");
        Assert.Equal("[end] endless", Listed);
        _kit.Press("<CR>");
        Assert.Equal("end\n|", _kit.Shown);
        Assert.Empty(Listed);

        _kit.Set(EditorSettings.EnterCompletes, false);
        _kit.Press("en<CR>");
        Assert.Equal("end\nen\n|", _kit.Shown);
    }

    /** <summary>Asking says when nothing completes, or nothing can.</summary> */
    [Fact]
    public void AskingSaysWhenThereIsNothing()
    {
        _kit.Open("|");
        _kit.Press("<C-space>");
        Assert.Contains("No completions", Status(), StringComparison.Ordinal);
        _provider.IsOn = false;
        _kit.Press("<C-space>");
        Assert.Contains("No language server completes this file", Status(), StringComparison.Ordinal);
    }

    /** <summary>An item takes the place of the text it says, moved with what was typed since, and its import is added: one undo takes both back, and leaves what was typed.</summary> */
    [Fact]
    public void AnItemMayChangeMore()
    {
        _provider.Items = [new CompletionItem("List") { Replaced = new TextSpan(6, 1), NewText = "List<>", FilterText = ".list", OtherEdits = [TextEdit.Insert(0, "using A;\n"), TextEdit.Insert(7, "no")] }];
        _kit.Open("a\nb;\nc|");
        _kit.Press(".l");
        Assert.Equal("[List]", Listed);
        _kit.Press("<CR>");
        Assert.Equal("using A;\na\nb;\ncList<>|", _kit.Shown);
        _kit.Press("<C-z>");
        Assert.Equal("a\nb;\nc.l|", _kit.Shown);
        _kit.Press("<C-y>");
        Assert.Equal("using A;\na\nb;\ncList<>|", _kit.Shown);

        // At the start of the file the import goes before the item
        _provider.Items = [new CompletionItem("List") { OtherEdits = [TextEdit.Insert(0, "using A;\n")] }];
        _kit.Open("|");
        _kit.Press("l<CR>");
        Assert.Equal("using A;\nList|", _kit.Shown);
    }

    /** <summary>What an item accepted at once changes elsewhere follows when it is known, where the text is then, unless the item was taken back.</summary> */
    [Fact]
    public void AnImportMayComeLater()
    {
        _provider.Items = [new CompletionItem("List") { HasMore = true }];
        _provider.Rest = item => item with { OtherEdits = [new TextEdit(0, 2, "using A;\n"), TextEdit.Insert(3, "!")], HasMore = false };
        _provider.IsRestHeld = true;
        _kit.Open("--\n\nb |");
        _kit.Press("l<CR>");
        Assert.Equal("--\n\nb List|", _kit.Shown);
        _kit.Press("(x");
        _provider.TellRest(_kit);
        Assert.Equal("using A;\n\n!\nb List(x|)", _kit.Shown);

        _kit.Open("--\n\nb |");
        _kit.Press("l<CR>");
        _provider.TellRest(_kit);
        Assert.Equal("using A;\n\n!\nb List|", _kit.Shown);
        _kit.Press("<C-z>");
        Assert.Equal("--\n\nb l|", _kit.Shown);

        _kit.Open("--\n\nb |");
        _kit.Press("l<CR><C-z>");
        _provider.TellRest(_kit);
        Assert.Equal("--\n\nb l|", _kit.Shown);

        _kit.Open("--\n\nb |");
        _kit.Press("l<CR>");
        _kit.Time.Advance(CompletionService.ImportLimit);
        _provider.TellRest(_kit);
        Assert.Equal("--\n\nb List|", _kit.Shown);
    }

    /** <summary>What there is to read about the selected item is asked for once it stays selected a moment.</summary> */
    [Fact]
    public void TheSelectedItemIsReadAbout()
    {
        _provider.Items = [new CompletionItem("one") { HasMore = true }, new CompletionItem("onto") { HasMore = true }];
        _provider.Rest = item => item with { Detail = $"int {item.Label}()", Documentation = "Is **good**.\n\nSee `it`.", IsMarkdown = true, HasMore = false };
        _kit.Open("|");
        _kit.Press("o<down>");
        Assert.Empty(Details);
        _kit.Time.Advance(CompletionService.ResolveDelay);
        _kit.Loop.Run(() => { });
        Assert.Equal("int onto()\n\nIs good.\n\nSee it.", Details);
        Assert.Equal(1, _provider.Asked);
        _kit.Press("<up>");
        Assert.Empty(Details);
        _kit.Press("<down>");
        Assert.StartsWith("int onto()", Details, StringComparison.Ordinal);
        Assert.Equal(1, _provider.Asked);
    }

    /** <summary>Every cursor after the same text gets the item.</summary> */
    [Fact]
    public void EveryCursorCompletes()
    {
        _provider.Say("value");
        Editor editor = _kit.Open("v v x");
        editor.SetSelections(new SelectionSet([Selection.Caret(1), Selection.Caret(3), Selection.Caret(5)], 1));
        _kit.Press("<C-space><Tab>");
        Assert.Equal("value value x", editor.Text.GetText());
        Assert.Equal([5, 11, 13], editor.Selections.Selections.Select(selection => selection.Active));
    }

    /** <summary>The list is under the word, or over it at the bottom; the box beside it goes to the left without room at the right.</summary> */
    [Fact]
    public void TheListIsByTheWord()
    {
        _provider.Items = [new CompletionItem("first") { Kind = CompletionItemKind.Method, Signature = "(int x)", Description = "int", Documentation = "Read me" }, new CompletionItem("fine")];
        _kit.Workbench.SetWindowSize(120, 24);
        _kit.Open("ab |");
        _kit.Press("fi");
        CompletionView view = _kit.Workbench.Current.Completion!;
        CursorView cursor = _kit.Workbench.Current.Cursor!;
        Assert.Equal((cursor.Column - 2 - 4, cursor.Row + 1, 4), (view.Bounds.X, view.Bounds.Y, view.Bounds.Height));
        Assert.Equal(["fine", "first(int x)  int"], view.Rows.Select(row => TextOf(row.Text)));
        Assert.All(view.Rows, row => Assert.Equal(view.Bounds.Width - 2, row.Text.Spans.Sum(span => span.Text.Length)));
        Assert.Contains(new StyledSpan("fi", StyleTokens.CompletionMatch), view.Rows[1].Text.Spans);
        Assert.Null(view.Details);
        _kit.Press("<down>");
        Assert.Equal(_kit.Workbench.Current.Completion!.Bounds.Right, _kit.Workbench.Current.Completion.Details!.Bounds.X);

        _kit.Open(new string('\n', 30) + new string(' ', 60) + "|");
        _kit.Press("fir");
        view = _kit.Workbench.Current.Completion!;
        cursor = _kit.Workbench.Current.Cursor!;
        Assert.Equal(cursor.Row, view.Bounds.Bottom);
        Assert.Equal(view.Bounds.X, view.Details!.Bounds.Right);
        Assert.Equal(cursor.Row, view.Details.Bounds.Bottom);
        Assert.True(view.Bounds.Right <= 120);
    }

    /** <summary>The wheel goes through the list, and a click accepts.</summary> */
    [Fact]
    public void TheMouseChooses()
    {
        _provider.Say("aa", "ab", "ac", "ad", "ae");
        _kit.Open("|");
        _kit.Press("a");
        CellRectangle box = _kit.Workbench.Current.Completion!.Bounds;
        Mouse(MouseButton.WheelDown, box.X + 1, box.Y + 1);
        Assert.Equal("aa ab ac [ad] ae", Listed);
        Mouse(MouseButton.Left, box.X, box.Y);
        Assert.Equal("aa ab ac [ad] ae", Listed);
        Mouse(MouseButton.Left, box.X + 2, box.Y + 2);
        Assert.Equal("ab|", _kit.Shown);
    }

    /** <summary>The list closes when its editor loses the keyboard.</summary> */
    [Fact]
    public void ADialogClosesTheList()
    {
        _provider.Say("abc");
        _kit.Open("|");
        _kit.Press("a<C-g>");
        Assert.NotNull(_kit.Workbench.Current.Dialog);
        Assert.Null(_kit.Workbench.Current.Completion);
        _kit.Press("<Esc>");
        Assert.Empty(Listed);
        Assert.Equal(false, _kit.Context.GetValue(CompletionService.OpenKey));
    }

    /** <summary>In Vim mode only Insert mode completes: Vim's keys choose, Escape goes to Normal mode, and . and u take a completion as typed.</summary> */
    [Fact]
    public void VimCompletes()
    {
        _kit.SetOn(true);
        _provider.Say("Append", "AppendLine");
        _kit.Open("|x x x");
        _kit.Press("<Tab><C-space>x");
        Assert.Empty(_provider.Requests);
        _kit.Open("|x x x");
        _kit.Press("cwa<C-n>");
        Assert.Equal("Append [AppendLine]", Listed);
        _kit.Press("<C-p><C-n><C-y>");
        Assert.Equal("AppendLine| x x", _kit.Shown);
        _kit.Press("<Esc>");
        Assert.Equal("AppendLin|e x x", _kit.Shown);
        _kit.Press("w.");
        Assert.Equal("AppendLine AppendLin|e x", _kit.Shown);
        Assert.Empty(Listed);

        _kit.Press("wcwa<C-e>");
        Assert.Empty(Listed);
        _kit.Press("p");
        Assert.Equal("AppendLine AppendLine ap|", _kit.Shown);
        _kit.Press("<Esc>");
        Assert.Equal("NORMAL", _kit.ShownMode);
        _kit.Press("A a<Esc>");
        Assert.Empty(Listed);
        Assert.Equal("NORMAL", _kit.ShownMode);
    }

    /** <summary>In Vim mode an import added above does not change what . and Ctrl-U take as typed.</summary> */
    [Fact]
    public void VimFollowsAnImport()
    {
        _kit.SetOn(true);
        _provider.Items = [new CompletionItem("List") { OtherEdits = [TextEdit.Insert(0, "using A;\n")] }];
        _kit.Open("one\ntwo | x");
        _kit.Press("il<Tab>()<C-u>");
        Assert.Equal("using A;\none\ntwo | x", _kit.Shown);
        _kit.Press("<Esc>u");
        Assert.Equal("one\ntwo | x", _kit.Shown);
    }

    /** <summary>A macro types what was typed: nothing opens while it plays.</summary> */
    [Fact]
    public void AMacroOpensNothing()
    {
        _kit.SetOn(true);
        _provider.Say("abc");
        _kit.Open("|");
        _kit.Press("qqoab<Esc>q");
        int asked = _provider.Requests.Count;
        _kit.Press("@q");
        Assert.Equal(asked, _provider.Requests.Count);
        Assert.Equal("\nab\na|b", _kit.Shown);
    }

    /**
    * <summary>
    * Presses a button of the mouse.
    * </summary>
    * <param name="button">The button.</param>
    * <param name="column">The window's column.</param>
    * <param name="row">The window's row.</param>
    */
    private void Mouse(MouseButton button, int column, int row)
    {
        _kit.Loop.Run(() => _kit.Workbench.HandleMouse(new MouseEvent(MouseAction.Press, button, column, row, KeyModifiers.None)));
    }

    /**
    * <summary>
    * Reads the status bar.
    * </summary>
    * <returns>Its text.</returns>
    */
    private string Status()
    {
        return string.Join(' ', _kit.Workbench.Current.StatusBar.Items.Select(item => item.Text).Append(_kit.CommandLine));
    }

    /**
    * <summary>
    * Reads a line, without the icon at its start.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>Its text.</returns>
    */
    private static string TextOf(StyledLine line)
    {
        string text = string.Concat(line.Spans.Select(span => span.Text));
        return (text.Length > 3 && text[0] == ' ' && text[2] == ' ' ? text[3..] : text).Trim();
    }

    /**
    * <summary>
    * Completes with what the test says, at once or when the test says so.
    * </summary>
    */
    private sealed class FakeProvider : ICompletionProvider
    {
        /** <summary>The requests not answered yet.</summary> */
        private readonly Queue<TaskCompletionSource<CompletionAnswer>> _held = new();

        /** <summary>The items asked about and not told yet.</summary> */
        private readonly Queue<(CompletionItem Item, TaskCompletionSource<CompletionItem> Told)> _heldRest = new();

        /** <summary>Whether it completes the files.</summary> */
        public bool IsOn { get; set; } = true;

        /** <summary>Whether requests wait for the test.</summary> */
        public bool IsHeld { get; set; }

        /** <summary>Whether the rest about items waits for the test.</summary> */
        public bool IsRestHeld { get; set; }

        /** <summary>What it answers.</summary> */
        public IReadOnlyList<CompletionItem> Items { get; set; } = [];

        /** <summary>Finds the rest about an item.</summary> */
        public Func<CompletionItem, CompletionItem> Rest { get; set; } = item => item;

        /** <summary>What it was asked.</summary> */
        public List<CompletionRequest> Requests { get; } = [];

        /** <summary>What cancels each request.</summary> */
        public List<CancellationToken> Tokens { get; } = [];

        /** <summary>How often it was asked about an item.</summary> */
        public int Asked { get; private set; }

        /** <summary>Sets what it answers.</summary> <param name="labels">The items' labels.</param> */
        public void Say(params string[] labels)
        {
            Items = [.. labels.Select(label => new CompletionItem(label))];
        }

        /**
        * <summary>
        * Answers the first request waiting.
        * </summary>
        * <param name="kit">The workbench.</param>
        * <param name="isIncomplete">Whether there may be more.</param>
        * <param name="labels">The items' labels.</param>
        */
        public void Answer(VimTestKit kit, bool isIncomplete, params string[] labels)
        {
            Say(labels);
            kit.Loop.Run(() => _held.Dequeue().SetResult(new CompletionAnswer(Items, isIncomplete)));
        }

        /** <summary>Fails the first request waiting.</summary> <param name="kit">The workbench.</param> */
        public void Fail(VimTestKit kit)
        {
            kit.Loop.Run(() => _held.Dequeue().SetException(new InvalidOperationException("It broke.")));
        }

        /** <summary>Tells the rest about the first item waiting.</summary> <param name="kit">The workbench.</param> */
        public void TellRest(VimTestKit kit)
        {
            (CompletionItem item, TaskCompletionSource<CompletionItem> told) = _heldRest.Dequeue();
            kit.Loop.Run(() => told.TrySetResult(Rest(item)));
        }

        /** <inheritdoc/> */
        public IReadOnlySet<char>? GetTriggers(string path)
        {
            return IsOn ? new HashSet<char> { '.' } : null;
        }

        /** <inheritdoc/> */
        public Task<CompletionAnswer> CompleteAsync(CompletionRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Tokens.Add(cancellationToken);
            if (!IsHeld)
            {
                return Task.FromResult(new CompletionAnswer(Items, false));
            }

            TaskCompletionSource<CompletionAnswer> answer = new();
            _held.Enqueue(answer);
            return answer.Task;
        }

        /** <inheritdoc/> */
        public Task<CompletionItem> ResolveAsync(CompletionItem item, CancellationToken cancellationToken)
        {
            Asked++;
            if (!IsRestHeld)
            {
                return Task.FromResult(Rest(item));
            }

            TaskCompletionSource<CompletionItem> told = new();
            _heldRest.Enqueue((item, told));
            return told.Task;
        }
    }
}
