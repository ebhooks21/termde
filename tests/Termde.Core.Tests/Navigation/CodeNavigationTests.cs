/**
* CodeNavigationTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests going to definitions and back, references, renaming, formatting, actions, the
* outline, and the notes on names and calls, in both presets.
*/

using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Navigation;
using Termde.Core.Tests.Vim;
using Termde.Core.Text;
using Termde.Sdk.Navigation;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Navigation;

/**
* <summary>
* Tests for <see cref="CodeNavigation"/>, <see cref="CodeNotes"/>, <see cref="CodeCommands"/>,
* <see cref="PlaceHistory"/>, and <see cref="WorkspaceEditor"/>.
* </summary>
*/
public sealed class CodeNavigationTests : IDisposable
{
    /** <summary>What knows the files' code.</summary> */
    private readonly FakeNavigator _navigator = new();

    /** <summary>The workbench, with the standard keys unless a test turns Vim mode on.</summary> */
    private readonly VimTestKit _kit;

    /** <summary>Creates the workbench.</summary> */
    public CodeNavigationTests()
    {
        _kit = new VimTestKit(isOn: false, navigator: _navigator);
    }

    /** <summary>What the box by the cursor says; empty when it is closed.</summary> */
    private string Note => string.Join('\n', (_kit.Workbench.Current.Note?.Lines ?? []).Select(TextOf));

    /** <summary>The items of the open list.</summary> */
    private string[] Listed => [.. (_kit.Workbench.Current.Dialog?.Items ?? []).Select(item => Column(item.Text))];

    /** <summary>What the status bar says.</summary> */
    private string Message => string.Concat(_kit.Workbench.Current.StatusBar.Items.Where(item => item.Id == Core.Views.Workbench.MessageSegmentId).Select(item => item.Text));

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>What a name means shows over it until the cursor moves, or Escape closes it.</summary> */
    [Fact]
    public void ANameIsExplained()
    {
        _kit.Open("a\nb\nc\nd\ne\nf\ng name|d");
        _navigator.Notes.AddRange([new CodeNote("```c\nint named\n```\nThe **one**.", IsMarkdown: true), new CodeNote("plain *x*", IsMarkdown: false)]);
        _kit.Press("<C-k>h");
        Assert.Equal("int named\nThe one.\n\nplain *x*", Note);
        CellRectangle content = _kit.Workbench.Current.Layout.Editor.Content;
        NoteView view = _kit.Workbench.Current.Note!;
        Assert.Equal(content.Y + 6, view.Bounds.Bottom);
        Assert.Equal(_kit.Workbench.Current.Cursor!.Column - 4, view.Bounds.X);
        _kit.Press("<left>");
        Assert.Empty(Note);

        _kit.Press("<C-k>h");
        Assert.NotEmpty(Note);
        _kit.Press("<Esc>");
        Assert.Empty(Note);

        // Under the row where there is no room over it
        _kit.Open("nam|ed");
        _kit.Press("<C-k>h");
        Assert.Equal(content.Y + 1, _kit.Workbench.Current.Note!.Bounds.Y);
        _kit.Press("<Esc>");

        _navigator.Notes.Clear();
        _kit.Press("<C-k>h");
        Assert.Empty(Note);
        Assert.Contains("Nothing is known", Message, StringComparison.Ordinal);
    }

    /** <summary>A long note scrolls by pages, also with Vim's keys, and an answer that comes after the cursor moved is dropped.</summary> */
    [Fact]
    public void ALongNoteScrolls()
    {
        _kit.SetOn(true);
        _kit.Open("|name");
        _navigator.Notes.Add(new CodeNote(string.Join('\n', Enumerable.Range(1, 30)), IsMarkdown: false));
        _kit.Press("K");
        Assert.StartsWith("1\n2", Note, StringComparison.Ordinal);
        _kit.Press("<C-f>");
        Assert.StartsWith("12\n13", Note, StringComparison.Ordinal);
        _kit.Press("<C-f><C-f>");
        Assert.EndsWith("29\n30", Note, StringComparison.Ordinal);
        _kit.Press("<C-b>");
        Assert.StartsWith("8\n", Note, StringComparison.Ordinal);
        _kit.Press("<Esc>");
        Assert.Empty(Note);

        _navigator.Held = new TaskCompletionSource();
        _kit.Press("Kl");
        _kit.Loop.Run(_navigator.Held.SetResult);
        Assert.Empty(Note);
    }

    /** <summary>The parameters of a call show while it is typed, the one at the cursor marked, and close when the call ends.</summary> */
    [Fact]
    public void ACallIsExplained()
    {
        _navigator.Signatures = place =>
        {
            string before = place.Text.GetText(0, place.Offset);
            int commas = before.Count(character => character == ',');
            return before.Contains(')', StringComparison.Ordinal) || !before.Contains('(', StringComparison.Ordinal) ? null
                : new CodeSignatures([Signature("f(int a)", 2, "int a"), Signature("f(int a, int b)", commas == 0 ? 2 : 9, commas == 0 ? "int a" : "int b")], commas == 0 ? 0 : 1);
        };
        _kit.Open("a\nb\n|");
        _kit.Press("f");
        Assert.Empty(Note);
        _kit.Press("(");
        Assert.Equal("1/2 f(int a)\nabout int a", Note);
        Assert.Equal("int a", Marked());
        _kit.Press("1,");
        Assert.Equal("2/2 f(int a, int b)\nabout int b", Note);
        Assert.Equal("int b", Marked());

        // Asked for again, the next way to write it
        _kit.Press("<C-k>s");
        Assert.StartsWith("1/2 ", Note, StringComparison.Ordinal);
        _kit.Press("2)");
        Assert.Empty(Note);
        Assert.Equal("a\nb\nf(1,2)|", _kit.Shown);

        _kit.Press("<C-k>s");
        Assert.Contains("There is no call here", Message, StringComparison.Ordinal);
        _kit.Set(EditorSettings.AutoSignatures, false);
        _kit.Open("|");
        _kit.Press("f(");
        Assert.Empty(Note);
        _kit.Press("<C-k>s");
        Assert.NotEmpty(Note);
        _kit.Press("<Esc>");
        Assert.Empty(Note);
    }

    /** <summary>In Vim mode the parameters show in Insert mode only.</summary> */
    [Fact]
    public void ACallEndsWithInsertMode()
    {
        _navigator.Signatures = _ => new CodeSignatures([new CodeSignature("f()")], 0);
        _kit.SetOn(true);
        _kit.Open("|");
        _kit.Press("if(");
        Assert.Equal("f()", Note);
        _kit.Press("<Esc>");
        Assert.Empty(Note);
        Assert.Equal("normal", _kit.Context.GetValue(Core.Vim.VimContextKeys.State));
    }

    /** <summary>The only definition is gone to, in another file too, and Go Back and Go Forward return.</summary> */
    [Fact]
    public void ADefinitionIsGoneTo()
    {
        string other = Write("other.txt", "one\ntwo named\n");
        _kit.Open("a\nb us|ed");
        string shown = _kit.Editor.Buffer.Path!;
        _navigator.Locations.Add(new CodeLocation(other, Range(1, 4, 9)));
        _kit.Press("<f12>");
        Assert.Equal("Definition 6", Assert.Single(_navigator.Asked));
        Assert.Equal((other, "one\ntwo |named\n"), (_kit.Editor.Buffer.Path, _kit.Shown));

        _kit.Press("<right><C-k>b");
        Assert.Equal((shown, "a\nb us|ed"), (_kit.Editor.Buffer.Path, _kit.Shown));
        _kit.Press("<C-k>b");
        Assert.Contains("nowhere to go back to", Message, StringComparison.Ordinal);
        _kit.Press("<C-k>n");
        Assert.Equal((other, "one\ntwo n|amed\n"), (_kit.Editor.Buffer.Path, _kit.Shown));

        _kit.Press("<f12>");
        Assert.Contains("This is the definition", Message, StringComparison.Ordinal);
        _navigator.Locations.Clear();
        _kit.Press("<f12>");
        Assert.Contains("No definition found", Message, StringComparison.Ordinal);
        _navigator.Lacks.Add(CodeFeature.Definition);
        _kit.Press("<f12>");
        Assert.Contains("No language server can find a definition here", Message, StringComparison.Ordinal);
    }

    /** <summary>In Vim mode gd is a jump, which Ctrl-O returns from, in the same file and to another.</summary> */
    [Fact]
    public void VimJumpsToDefinitions()
    {
        _kit.SetOn(true);
        string other = Write("other.txt", "one\ntwo\n");
        _kit.Open("named\nx\nus|ed");
        _navigator.Locations.Add(new CodeLocation(_kit.Editor.Buffer.Path!, Range(0, 0, 5)));
        _kit.Press("gd");
        Assert.Equal("|named\nx\nused", _kit.Shown);
        _kit.Press("<C-o>");
        Assert.Equal("named\nx\nus|ed", _kit.Shown);

        _navigator.Locations[0] = new CodeLocation(other, Range(1, 0, 3));
        _kit.Press("gd");
        Assert.Equal("one\n|two\n", _kit.Shown);
        _kit.Press("<C-o>");
        Assert.Equal("named\nx\nus|ed", _kit.Shown);
    }

    /** <summary>References are listed with their lines, and the one chosen is gone to.</summary> */
    [Fact]
    public void ReferencesAreListed()
    {
        string other = Write("other.txt", "one\n\ttwo named\n");
        _kit.Open("named|\nx\nnamed + 1");
        string shown = _kit.Editor.Buffer.Path!;
        _navigator.Locations.AddRange([new CodeLocation(shown, Range(0, 0, 5)), new CodeLocation(shown, Range(2, 0, 5)), new CodeLocation(other, Range(1, 5, 10))]);
        _kit.Workbench.SetWindowSize(140, 30);
        _kit.Press("<shift+f12>");
        _kit.Loop.Until(() => Listed.Length > 0);
        Assert.Equal(["1|named", "3|named + 1", "2|two named"], Listed.Select(item => item[(item.IndexOf(':', StringComparison.Ordinal) + 1)..]));
        _kit.Press("two");
        _kit.Loop.Until(() => (_kit.Workbench.Current.Dialog!.Preview?.Lines ?? []).Any(line => TextOf(line) == "2     two named"));
        _kit.Press("<CR>");
        Assert.Equal((other, "one\n\ttwo |named\n"), (_kit.Editor.Buffer.Path, _kit.Shown));
    }

    /** <summary>A new name goes in every file as one undo step each; one that is not open opens behind, and nothing is saved.</summary> */
    [Fact]
    public void ANameIsRenamed()
    {
        string other = Write("other.txt", "one named\n");
        _kit.Open("nam|ed\nnamed");
        string shown = _kit.Editor.Buffer.Path!;
        _navigator.Name = new CodeName(new TextSpan(0, 5), "named");
        _navigator.Renaming = (place, name) =>
        [
            new FileEdits(shown, place.Text, _ => [new TextEdit(6, 5, name), new TextEdit(0, 5, name)]),
            new FileEdits(other, null, _ => [new TextEdit(4, 5, name)]),
        ];
        _kit.Press("<f2><BS><BS>er<CR>");
        Assert.Equal((shown, "nam|er\nnamer"), (_kit.Editor.Buffer.Path, _kit.Shown));
        Assert.Contains("Renamed named to namer in 2 files, not saved yet", Message, StringComparison.Ordinal);
        EditorBuffer behind = _kit.Buffers.Find(other)!;
        Assert.Equal(("one namer\n", true), (behind.Text.Current.GetText(), behind.IsModified));
        Assert.Equal("one named\n", File.ReadAllText(other));
        Assert.Contains(_kit.Workbench.Current.Editor.Tabs!.Tabs, tab => tab.Title.Contains("other.txt", StringComparison.Ordinal));
        _kit.Press("<C-z>");
        Assert.Equal("nam|ed\nnamed", _kit.Shown);

        // The same name changes nothing, and what cannot be renamed says so
        _kit.Press("<f2><CR>");
        Assert.Equal(2, _navigator.Asked.Count(asked => asked.StartsWith("Name", StringComparison.Ordinal)));
        Assert.Single(_navigator.Asked, asked => asked.StartsWith("Rename", StringComparison.Ordinal));
        _navigator.Name = null;
        _kit.Press("<f2>");
        Assert.Contains("Nothing here can be renamed", Message, StringComparison.Ordinal);
    }

    /** <summary>When one file cannot be changed, none is, and one opened for it closes again.</summary> */
    [Fact]
    public void NothingIsChangedInPart()
    {
        string other = Write("other.txt", "one\n");
        _kit.Open("nam|ed");
        string shown = _kit.Editor.Buffer.Path!;
        _navigator.Name = new CodeName(new TextSpan(0, 5), "named");
        _navigator.Renaming = (_, _) => [new FileEdits(other, null, _ => [new TextEdit(0, 3, "x")]), new FileEdits(shown, TextBuffer.FromText("older").Current, _ => [])];
        _kit.Press("<f2>s<CR>");
        Assert.Equal("nam|ed", _kit.Shown);
        Assert.Null(_kit.Buffers.Find(other));
        Assert.Contains(_kit.Notifications.Recent, notification => notification.Message.Contains("was edited meanwhile", StringComparison.Ordinal));

        _navigator.Renaming = (_, _) => [new FileEdits(other + "x", null, _ => [])];
        _kit.Press("<f2>s<CR>");
        Assert.Contains(_kit.Notifications.Recent, notification => notification.Message.Contains("does not exist", StringComparison.Ordinal));
    }

    /** <summary>A file is laid out as it is indented, or only what is selected; the cursor stays in the text it is in.</summary> */
    [Fact]
    public void AFileIsFormatted()
    {
        _kit.Open("a  b\n c|d");
        _navigator.Formatting = _ => [new TextEdit(1, 2, " "), new TextEdit(5, 1, "    ")];
        _kit.Press("<C-k>f");
        Assert.Equal("a b\n    c|d", _kit.Shown);
        Assert.Equal("Format - 4 True", _navigator.Asked[^1]);
        _kit.Press("<C-z>");
        Assert.Equal("a  b\n c|d", _kit.Shown);

        // A server that writes the whole text again
        _navigator.Formatting = request => [new TextEdit(0, request.Text.Length, "a b\n  cd\n")];
        _kit.Press("<C-k>f");
        Assert.Equal("a b\n  |cd\n", _kit.Shown);

        _navigator.Formatting = _ => [];
        _kit.Press("<shift+right><C-k>f");
        Assert.Equal("Format 6-7 4 True", _navigator.Asked[^1]);
        Assert.Contains("Already formatted", Message, StringComparison.Ordinal);
    }

    /** <summary>With the setting, saving formats first; a file that cannot be in time is saved as it is.</summary> */
    [Fact]
    public void SavingFormats()
    {
        _navigator.Formatting = _ => [new TextEdit(0, 0, "x")];
        _kit.Open("a|");
        string path = _kit.Editor.Buffer.Path!;
        _kit.Press("b<C-s>");
        _kit.Loop.Until(() => !_kit.Editor.Buffer.IsModified);
        Assert.Equal("ab", File.ReadAllText(path));

        _kit.Set(EditorSettings.FormatOnSave, true);
        _kit.Press("c<C-s>");
        _kit.Loop.Until(() => !_kit.Editor.Buffer.IsModified);
        Assert.Equal("xabc", File.ReadAllText(path));

        _navigator.Formatting = _ => throw new InvalidOperationException("odd");
        _kit.Press("z<BS><C-s>");
        _kit.Loop.Until(() => !_kit.Editor.Buffer.IsModified);
        Assert.Contains("was saved as it is: odd", Message, StringComparison.Ordinal);

        _navigator.Held = new TaskCompletionSource();
        _kit.Press("d<C-s>");
        Assert.True(_kit.Editor.Buffer.IsModified);
        _kit.Time.Advance(CodeNavigation.FormatLimit);
        _kit.Loop.Until(() => !_kit.Editor.Buffer.IsModified);
        Assert.Equal("xabcd", File.ReadAllText(path));
        Assert.Contains("formatting took too long", Message, StringComparison.Ordinal);
    }

    /** <summary>Actions are listed, some with others in them, and the one chosen is done.</summary> */
    [Fact]
    public void ActionsAreListed()
    {
        _kit.Open("nam|ed");
        _kit.Press("<C-k>a");
        Assert.Contains("No code actions here", Message, StringComparison.Ordinal);

        _navigator.Actions.AddRange([new CodeAction("Fix") { Kind = "quick fix" }, new CodeAction("Wrap") { Choices = [new CodeAction("Wrap all"), new CodeAction("Wrap long")] }]);
        _kit.Press("<C-k>a");
        Assert.Equal(["Fix|quick fix", "Wrap...|"], Listed);
        _kit.Press("wrap<CR>");
        Assert.Equal(["Wrap all|", "Wrap long|"], Listed);
        _kit.Press("long<CR>");
        Assert.Equal("Run Wrap long", _navigator.Asked[^1]);
        _kit.Press("<C-k>a<Esc>");
        Assert.Equal("Actions 3-3 0", _navigator.Asked[^1]);
    }

    /** <summary>The outline opens at what the cursor is in, and goes to the name chosen.</summary> */
    [Fact]
    public void TheOutlineIsListed()
    {
        _kit.SetOn(true);
        _kit.Open("class a\nint b\nint |c");
        _navigator.Symbols.AddRange(
        [
            new CodeSymbol("a", "class", Range(0, 6, 7), new TextRange(TextPosition.Zero, new TextPosition(2, 5)), 0),
            new CodeSymbol("b", "field", Range(1, 4, 5), Range(1, 0, 5), 1),
            new CodeSymbol("c", "field", Range(2, 4, 5), Range(2, 0, 5), 1),
        ]);
        _kit.Press("gO");
        Assert.Equal(["a|class", "  b|field", "  c|field"], Listed);
        Assert.True(_kit.Workbench.Current.Dialog!.Items[2].IsSelected);
        _kit.Press("b<CR>");
        Assert.Equal("class a\nint |b\nint c", _kit.Shown);
        _kit.Press("<C-o>");
        Assert.Equal("class a\nint b\nint |c", _kit.Shown);
    }

    /**
    * <summary>
    * Writes a file beside those the kit opens.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="text">Its text.</param>
    * <returns>Its path.</returns>
    */
    private string Write(string name, string text)
    {
        string path = Path.Combine(_kit.Home, name);
        File.WriteAllText(path, text);
        return path;
    }

    /**
    * <summary>
    * Makes a way to write a call.
    * </summary>
    * <param name="label">The whole of it.</param>
    * <param name="offset">Where the argument at the cursor is.</param>
    * <param name="parameter">The argument.</param>
    * <returns>The way.</returns>
    */
    private static CodeSignature Signature(string label, int offset, string parameter)
    {
        return new CodeSignature(label) { Parameter = new TextSpan(offset, parameter.Length), ParameterNote = new CodeNote($"about {parameter}", IsMarkdown: false) };
    }

    /**
    * <summary>
    * Gives the part marked in the box by the cursor.
    * </summary>
    * <returns>Its text.</returns>
    */
    private string Marked()
    {
        return string.Concat(_kit.Workbench.Current.Note!.Lines.SelectMany(line => line.Spans).Where(span => span.Style == StyleTokens.CompletionMatch).Select(span => span.Text));
    }

    /**
    * <summary>
    * Makes a range in a line.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="start">Its start.</param>
    * <param name="end">Its end.</param>
    * <returns>The range.</returns>
    */
    private static TextRange Range(int line, int start, int end)
    {
        return new TextRange(new TextPosition(line, start), new TextPosition(line, end));
    }

    /**
    * <summary>
    * Gives an item's title and description.
    * </summary>
    * <param name="line">The item's row.</param>
    * <returns>Both, a bar between them.</returns>
    */
    private static string Column(StyledLine line)
    {
        string title = string.Concat(line.Spans.Where(span => span.Style != StyleTokens.Muted).Select(span => span.Text)).TrimEnd();
        return $"{title}|{string.Concat(line.Spans.Where(span => span.Style == StyleTokens.Muted).Select(span => span.Text)).Trim()}";
    }

    /**
    * <summary>
    * Gives a line's text.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>Its text, without blanks at the end.</returns>
    */
    private static string TextOf(StyledLine line)
    {
        return string.Concat(line.Spans.Select(span => span.Text)).TrimEnd();
    }
}
