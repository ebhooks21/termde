/**
* SemanticTokensTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests drawing names as what a language server says they are: over the grammar's
* colors, moved with edits, and only while the user wants it.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Notifications;
using Termde.Core.Syntax;
using Termde.Core.Text;
using Termde.Core.Themes;
using Termde.Sdk.Configuration;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Syntax;

/**
* <summary>
* Tests for <see cref="SemanticHighlight"/>, <see cref="SemanticTokensService"/>, and what an
* <see cref="Editor"/> draws with them.
* </summary>
*/
public sealed class SemanticTokensTests : IDisposable
{
    /** <summary>The scopes of a type.</summary> */
    private static readonly string[] TypeScopes = ["entity.name.type"];

    /** <summary>The folder of the files.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-semantic-").FullName;

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The theme service.</summary> */
    private readonly ThemeService _themes;

    /** <summary>The service.</summary> */
    private readonly SemanticTokensService _service;

    /** <summary>Creates the buffers and the service.</summary> */
    public SemanticTokensTests()
    {
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        NotificationService notifications = new(_events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, notifications, _events, new TestEditorLoop(), TimeProvider.System, NullLogger<BufferManager>.Instance);
        _themes = new ThemeService([new SyntaxThemeTokens()], _events);
        _service = new SemanticTokensService(_buffers, _settings, _themes, _events);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _service.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Names follow an edit until they are told again: one typed on in or at an end of stays
    * whole, one cut in two is no longer known, and the others move.
    * </summary>
    * <param name="before">The text, each name in brackets, and the text edited in braces.</param>
    * <param name="typed">What takes the place of the text in braces.</param>
    * <param name="after">The text after, each name in brackets.</param>
    */
    [Theory]
    [InlineData("[foo] = [bar]{};", "s", "[foo] = [bars];")]
    [InlineData("[foo]{} = [bar];", "(", "[foo]( = [bar];")]
    [InlineData("[f{}oo] = [bar];", "xy", "[fxyoo] = [bar];")]
    [InlineData("[f{}oo] = [bar];", " ", "f oo = [bar];")]
    [InlineData("{}[foo] [bar]", "x", "[xfoo] [bar]")]
    [InlineData("{}[foo] [bar]", "a ", "a [foo] [bar]")]
    [InlineData("[f{o}o] [bar]", "", "[fo] [bar]")]
    [InlineData("[fo{o] }[bar]", "", "[fo][bar]")]
    [InlineData("[foo{] [b}ar]", "x", "[foox][ar]")]
    [InlineData("a {[foo]} [bar]", "zoo", "a zoo [bar]")]
    [InlineData("[one]{}\n[two] x", "\n", "[one]\n\n[two] x")]
    [InlineData("[one] {}[two]\n[six]", "a\nb", "[one] a\n[btwo]\n[six]")]
    [InlineData("[one]{\nx [two]\n}[six] [ten]\n[end]", " ", "[one] [six] [ten]\n[end]")]
    [InlineData("[one]\n{[two]\n}[six]", "", "[one]\n[six]")]
    [InlineData("[o{}ne]\n[two]", "\n", "o\nne\n[two]")]
    public void NamesFollowEdits(string before, string typed, string after)
    {
        (string text, List<SemanticToken> tokens) = Parse(before.Replace("{", string.Empty, StringComparison.Ordinal).Replace("}", string.Empty, StringComparison.Ordinal));
        string bare = before.Replace("[", string.Empty, StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);
        int start = bare.IndexOf('{', StringComparison.Ordinal);
        TextBuffer buffer = TextBuffer.FromText(text);
        SemanticHighlight highlight = new(buffer.Current);
        Assert.True(highlight.Replace("a", tokens));

        highlight.Apply(buffer.Edit([new TextEdit(start, bare.IndexOf('}', StringComparison.Ordinal) - start - 1, typed)]));

        Assert.Same(buffer.Current, highlight.Text);
        Assert.Equal(after, Marked(highlight));
    }

    /** <summary>Edits made at once, in one line and in several, each move what is after them.</summary> */
    [Fact]
    public void EditsMadeAtOnceAreFollowed()
    {
        (string text, List<SemanticToken> tokens) = Parse("[foo] [foo] x\n[bar] [foo]");
        TextBuffer buffer = TextBuffer.FromText(text);
        SemanticHighlight highlight = new(buffer.Current);
        highlight.Replace("a", tokens);
        highlight.Apply(buffer.Edit([new TextEdit(0, 3, "f"), new TextEdit(6, 1, "\n"), new TextEdit(14, 0, "u")]));
        Assert.Equal("f [fo]\n x\n[bar] [ufoo]", Marked(highlight));
    }

    /** <summary>Tokens are drawn over the grammar's spans, which keep their kinds and what is between; one the theme has no style for is not.</summary> */
    [Fact]
    public void TokensAreDrawnOverTheGrammar()
    {
        SyntaxStyles styles = new(_themes.Current);
        SemanticHighlight highlight = new(TextBuffer.FromText("new Foo bar \"{x}\"").Current);
        highlight.Replace("a", [new SemanticToken(0, 4, 3, TypeScopes), new SemanticToken(0, 8, 3, ["variable.other"]), new SemanticToken(0, 14, 1, ["entity.name.function"])]);
        SyntaxSpan[] grammar = [new(0, 3, "syntax.keyword", SyntaxKind.Other), new(3, 9, "", SyntaxKind.Other), new(12, 5, "syntax.string", SyntaxKind.StringLiteral)];

        Assert.Equal(
            [
                new(0, 3, "syntax.keyword", SyntaxKind.Other), new(3, 1, "", SyntaxKind.Other), new(4, 3, "syntax.entity.name.type", SyntaxKind.Other), new(7, 5, "", SyntaxKind.Other),
                new(12, 2, "syntax.string", SyntaxKind.StringLiteral), new(14, 1, "syntax.entity.name.function", SyntaxKind.StringLiteral), new(15, 2, "syntax.string", SyntaxKind.StringLiteral),
            ],
            highlight.Overlay(0, 17, grammar, styles));
        highlight.Replace("a", [new SemanticToken(0, 8, 3, ["variable.other"])]);
        Assert.Same(grammar, highlight.Overlay(0, 17, grammar, styles));
    }

    /** <summary>An editor draws the tokens at once, moves them as it is typed in, and draws them in a new theme's styles.</summary> */
    [Fact]
    public void AnEditorDrawsThem()
    {
        EditorBuffer buffer = Open("Foo x");
        using Editor editor = new(buffer, _settings);
        editor.SetSize(40, 5);
        int changes = 0;
        editor.Changed += (_, _) => changes++;
        _service.Replace("a", buffer.Path!, buffer.Text.Current, [new SemanticToken(0, 0, 3, TypeScopes), new SemanticToken(0, 4, 1, ["variable.other"])]);
        Assert.Equal(1, changes);
        Assert.Equal("Foo|syntax.entity.name.type, x|", Drawn(editor));
        editor.InsertText("a");
        Assert.Equal("aFoo|syntax.entity.name.type, x|", Drawn(editor));

        _themes.Apply(_themes.CreateTheme("other", new Dictionary<string, ThemeStyle> { ["syntax.variable.other"] = new() { Bold = true } }));
        Assert.Equal("aFoo|syntax.entity.name.type, |,x|syntax.variable.other", Drawn(editor));

        // Those of an older text are dropped, and none at all take them away
        _service.Replace("a", buffer.Path!, buffer.Text.Current, []);
        Assert.Equal("aFoo x|", Drawn(editor));
        ITextSnapshot older = buffer.Text.Current;
        editor.InsertText("b");
        _service.Replace("a", buffer.Path!, older, [new SemanticToken(0, 0, 3, TypeScopes)]);
        Assert.Equal("abFoo x|", Drawn(editor));
    }

    /** <summary>Each finder's are its own, and go when it stops; the setting turns them all off, and says when they are wanted again.</summary> */
    [Fact]
    public void TheyGoWhenNotWanted()
    {
        EditorBuffer buffer = Open("Foo Bar");
        string path = buffer.Path!;
        _service.Replace("a", path, buffer.Text.Current, [new SemanticToken(0, 0, 3, TypeScopes)]);
        _service.Replace("b", path, buffer.Text.Current, [new SemanticToken(0, 4, 3, TypeScopes)]);
        Assert.Equal("[Foo] [Bar]", Marked(buffer.Semantics!));
        _service.Remove("a", path);
        Assert.Equal("Foo [Bar]", Marked(buffer.Semantics!));
        _service.Remove("b");
        Assert.Null(buffer.Semantics);
        Assert.False(_service.IsWanted(Path.Combine(_folder, "closed.txt")));

        _service.Replace("a", path, buffer.Text.Current, [new SemanticToken(0, 0, 3, TypeScopes)]);
        int asked = 0;
        _service.WantedChanged += (_, _) => asked++;
        Assert.True(_service.IsWanted(path));
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [EditorSettings.SemanticColors.Key] = false });
        _events.Publish(new ConfigurationChanged([EditorSettings.SemanticColors.Key]));
        Assert.Null(buffer.Semantics);
        Assert.False(_service.IsWanted(path));
        Assert.Equal(1, asked);
        _service.Replace("a", path, buffer.Text.Current, [new SemanticToken(0, 0, 3, TypeScopes)]);
        Assert.Null(buffer.Semantics);
    }

    /**
    * <summary>
    * Opens a file.
    * </summary>
    * <param name="text">Its text.</param>
    * <returns>Its buffer.</returns>
    */
    private EditorBuffer Open(string text)
    {
        string path = Path.Combine(_folder, "a.txt");
        File.WriteAllText(path, text);
        return _buffers.Open(path);
    }

    /**
    * <summary>
    * Reads a text with its names marked.
    * </summary>
    * <param name="marked">The text, each name in brackets.</param>
    * <returns>The text without them, and the names.</returns>
    */
    private static (string Text, List<SemanticToken> Tokens) Parse(string marked)
    {
        List<SemanticToken> tokens = [];
        string[] lines = marked.Split('\n');
        for (int line = 0; line < lines.Length; line++)
        {
            for (int start; (start = lines[line].IndexOf('[', StringComparison.Ordinal)) >= 0;)
            {
                int end = lines[line].IndexOf(']', StringComparison.Ordinal);
                tokens.Add(new SemanticToken(line, start, end - start - 1, TypeScopes));
                lines[line] = lines[line].Remove(end, 1).Remove(start, 1);
            }
        }

        return (string.Join('\n', lines), tokens);
    }

    /**
    * <summary>
    * Writes a text with its names marked.
    * </summary>
    * <param name="highlight">What the names are.</param>
    * <returns>The text, each name in brackets.</returns>
    */
    private string Marked(SemanticHighlight highlight)
    {
        SyntaxStyles styles = new(_themes.Current);
        return string.Join('\n', highlight.Text.GetText().Split('\n').Select((line, index) => string.Concat(
            (highlight.Overlay(index, line.Length, [], styles) is { Count: > 0 } spans ? spans : [new SyntaxSpan(0, line.Length, string.Empty, SyntaxKind.Other)])
                .Select(span => span.Style.Length > 0 ? $"[{line.Substring(span.Start, span.Length)}]" : line.Substring(span.Start, span.Length)))));
    }

    /**
    * <summary>
    * Gives what an editor draws in its first row.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>Each run of text with its token, without the gutter.</returns>
    */
    private static string Drawn(Editor editor)
    {
        EditorRow row = editor.Build().Rows[0];
        return string.Join(',', row.Text.Spans.Select(span => $"{span.Text}|{span.Style}"));
    }
}
