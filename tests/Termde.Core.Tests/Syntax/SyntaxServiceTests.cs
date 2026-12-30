/**
* SyntaxServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for highlighting open buffers: an editor's rows in the syntax tokens, under
* the selection; edits, file types, and themes followed; and the lines not shown worked
* through in turns on the loop, with a redraw only when lines in view change.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Languages;
using Termde.Core.Notifications;
using Termde.Core.Syntax;
using Termde.Core.Themes;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Text;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Syntax;

/**
* <summary>
* Tests for <see cref="SyntaxService"/> and what an <see cref="Editor"/> draws with it.
* </summary>
*/
public sealed class SyntaxServiceTests : IDisposable
{
    /** <summary>The loop; its work waits until a test runs it.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The theme service.</summary> */
    private readonly ThemeService _themes;

    /** <summary>The grammars.</summary> */
    private readonly TextMateGrammars _grammars;

    /** <summary>The service.</summary> */
    private readonly SyntaxService _syntax;

    /**
    * <summary>
    * Creates the buffers and the service.
    * </summary>
    */
    public SyntaxServiceTests()
    {
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        EventBus events = new(NullLogger<EventBus>.Instance);
        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, notifications, events, _loop, TimeProvider.System, NullLogger<BufferManager>.Instance);
        _themes = new ThemeService([new SyntaxThemeTokens()], events);
        LanguageRegistry languages = new(LanguageRegistry.BundledPackages(), NullLogger<LanguageRegistry>.Instance);
        _grammars = new TextMateGrammars(languages, NullLogger<TextMateGrammars>.Instance);
        _syntax = new SyntaxService(_buffers, _grammars, languages, _themes, events, _loop);
    }

    /** <summary>Disposes the service and the buffers.</summary> */
    public void Dispose()
    {
        _syntax.Dispose();
        _buffers.Dispose();
    }

    /**
    * <summary>
    * Rows are in the syntax tokens, across tabs; an edit shows at once, and selected text is
    * in the selection's token.
    * </summary>
    */
    [Fact]
    public void RowsAreHighlightedAndFollowEdits()
    {
        using Editor editor = Create("csharp", "\tint a; // b\nx");
        Assert.Equal(["    |", "int|syntax.keyword", " a; |", "// b|syntax.comment"], Spans(editor, 0));

        editor.MoveCursor(CursorMove.Right);
        editor.InsertText("/*");
        Assert.Equal(["    |", "/*int a; // b|syntax.comment"], Spans(editor, 0));
        Assert.Equal(["x|syntax.comment"], Spans(editor, 1));

        editor.MoveCursor(CursorMove.Right, select: true);
        Assert.Equal(["    |", "/*|syntax.comment", "i|editor.selection", "nt a; // b|syntax.comment"], Spans(editor, 0));
    }

    /**
    * <summary>
    * Another file type brings its highlighter and configuration, and one without a grammar
    * takes the colors away, each redrawing the editor.
    * </summary>
    */
    [Fact]
    public void TheHighlighterFollowsTheFileType()
    {
        using Editor editor = Create("csharp", "# x");
        int changes = 0;
        editor.Changed += (_, _) => changes++;

        _grammars.Get("python");
        SetType(editor.Buffer, "python");
        Assert.Equal(["# x|syntax.comment"], Spans(editor, 0));
        Assert.Equal("#", editor.Buffer.Language?.LineComment);
        Assert.Equal(1, changes);

        SetType(editor.Buffer, FileTypeDefinition.PlainTextId);
        Assert.Equal(["# x|"], Spans(editor, 0));
        Assert.Null(editor.Buffer.Language);
        Assert.Equal(2, changes);
    }

    /**
    * <summary>
    * The lines not shown are tokenized on the loop, without a redraw; a view far below the
    * lines done is redrawn once they reach it.
    * </summary>
    */
    [Fact]
    public void TheLoopWorksThroughTheRest()
    {
        using Editor editor = Create("csharp", "/*\n" + string.Join('\n', Enumerable.Repeat("int a;", 3000)));
        editor.Build();
        int changes = 0;
        editor.Changed += (_, _) => changes++;
        Assert.False(editor.Buffer.Highlighter!.IsComplete);

        editor.MoveCursor(CursorMove.DocumentEnd);
        changes = 0;
        Assert.Equal(["int|syntax.keyword", " a;|"], Spans(editor, 9));
        _loop.Run(() => { });

        Assert.True(editor.Buffer.Highlighter.IsComplete);
        Assert.InRange(changes, 1, 3);
        Assert.Equal(["int a;|syntax.comment"], Spans(editor, 9));
    }

    /**
    * <summary>
    * A language's first file is plain until its grammar is loaded on another thread, then in
    * color with a redraw, edits made meanwhile included; a buffer given another type
    * meanwhile is left alone.
    * </summary>
    */
    [Fact]
    public void ColorsArriveOnceTheGrammarIsLoaded()
    {
        using Editor editor = Create(FileTypeDefinition.PlainTextId, "# x");
        using Editor other = Create(FileTypeDefinition.PlainTextId, "# x");
        SetType(editor.Buffer, "python");
        SetType(other.Buffer, "python");
        Assert.Null(editor.Buffer.Highlighter);
        Assert.Equal("#", editor.Buffer.Language?.LineComment);
        Assert.Equal(["# x|"], Spans(editor, 0));
        editor.InsertText("1 ");
        SetType(other.Buffer, FileTypeDefinition.PlainTextId);
        int changes = 0;
        editor.Changed += (_, _) => changes++;

        _loop.Until(() => editor.Buffer.Highlighter is not null);
        _loop.Run(() => { });

        Assert.InRange(changes, 1, 2);
        Assert.Contains("# x|syntax.comment", Spans(editor, 0));
        Assert.Null(other.Buffer.Highlighter);
    }

    /**
    * <summary>
    * A new theme's own scopes tell code apart at once.
    * </summary>
    */
    [Fact]
    public void AThemeChangeStylesTheLinesAgain()
    {
        using Editor editor = Create("csharp", "a = \"b\";");
        editor.Build();

        _themes.Apply(_themes.CreateTheme("marks", new Dictionary<string, ThemeStyle> { ["syntax.punctuation"] = new() { Bold = true } }));

        Assert.Contains("\"|syntax.punctuation", Spans(editor, 0));
    }

    /**
    * <summary>
    * The bracket before the cursor, or else after it, is marked with its match, across lines
    * and past brackets in strings and comments; the setting turns it off, and a selection
    * marks none.
    * </summary>
    */
    [Fact]
    public void MatchingBracketsAreMarked()
    {
        using Editor editor = Create("csharp", "a(\")\", // )\n  b[0])");
        editor.SetSelections(SelectionSet.Caret(2));
        Assert.Equal(["(|editor.bracket-match"], Marked(editor, 0));
        Assert.Equal([")|editor.bracket-match"], Marked(editor, 1));

        editor.SetSelections(SelectionSet.Caret(1));
        Assert.Equal([")|editor.bracket-match"], Marked(editor, 1));

        editor.SetSelections(SelectionSet.Caret(4));
        Assert.Empty(Marked(editor, 0));

        editor.SetSelections(SelectionSet.Of(new Selection(0, 2)));
        Assert.Empty(Marked(editor, 1));

        editor.SetSelections(SelectionSet.Caret(2));
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [EditorSettings.MatchBrackets.Key] = false });
        Assert.Empty(Marked(editor, 1));
    }

    /**
    * <summary>
    * Go to Bracket moves between a bracket and its match, staying on the same side; from
    * inside brackets it goes to the one that closes them, and outside any it stays.
    * </summary>
    */
    [Fact]
    public void GoToBracketMovesToTheMatch()
    {
        using Editor editor = Create(FileTypeDefinition.PlainTextId, "x f(a, [b], {\n}) y");
        Assert.Equal(0, Go(0));
        Assert.Equal(16, Go(4));
        Assert.Equal(4, Go(16));
        Assert.Equal(15, Go(3));
        Assert.Equal(15, Go(5));
        Assert.Equal(7, Go(9));

        int Go(int from)
        {
            editor.SetSelections(SelectionSet.Caret(from));
            editor.GoToBracket();
            return editor.Selections.Primary.Active;
        }
    }

    /**
    * <summary>
    * A closed buffer is let go of, and work left for it does nothing.
    * </summary>
    */
    [Fact]
    public void AClosedBufferIsLetGo()
    {
        EditorBuffer buffer;
        using (Editor editor = Create("csharp", "int a;"))
        {
            buffer = editor.Buffer;
        }

        _buffers.Close(buffer, discardChanges: true);
        _loop.Run(() => { });

        Assert.Null(buffer.Highlighter);
    }

    /**
    * <summary>
    * Creates a buffer of a file type and an editor of ten rows.
    * </summary>
    * <param name="fileType">The file type's id.</param>
    * <param name="text">The text.</param>
    * <returns>The editor.</returns>
    */
    private Editor Create(string fileType, string text)
    {
        _grammars.Get(fileType);
        EditorBuffer buffer = _buffers.CreateUntitled();
        SetType(buffer, fileType);
        Editor editor = new(buffer, _settings);
        editor.SetSize(60, 10);
        buffer.Text.Insert(0, text);
        editor.MoveCursor(CursorMove.DocumentStart);
        return editor;
    }

    /**
    * <summary>
    * Gives a buffer a file type.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="id">The type's id.</param>
    */
    private void SetType(EditorBuffer buffer, string id)
    {
        Assert.True(_buffers.FileTypes.TryGet(id, out FileTypeDefinition? type));
        _buffers.SetFileType(buffer, type);
    }

    /**
    * <summary>
    * The spans of a row that mark matching brackets.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="row">The row.</param>
    * <returns>Each span, as "text|token".</returns>
    */
    private static IEnumerable<string> Marked(Editor editor, int row)
    {
        return Spans(editor, row).Where(span => span.EndsWith(StyleTokens.EditorBracketMatch, StringComparison.Ordinal));
    }

    /**
    * <summary>
    * A row's text as an editor draws it.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="row">The row.</param>
    * <returns>Each span, as "text|token".</returns>
    */
    private static IEnumerable<string> Spans(Editor editor, int row)
    {
        return editor.Build().Rows[row].Text.Spans.Select(span => $"{span.Text}|{span.Style}");
    }
}
