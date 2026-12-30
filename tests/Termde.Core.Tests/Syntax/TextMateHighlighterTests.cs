/**
* TextMateHighlighterTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for highlighting with TextMate grammars: the languages the plan names in the
* theme's tokens, what an edit tokenizes again, edits checked against a fresh highlighter,
* lines far below guessed until the rest catches up, the kind of text at a place, themes, and
* lines too long to tokenize.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Events;
using Termde.Core.Languages;
using Termde.Core.Syntax;
using Termde.Core.Text;
using Termde.Core.Themes;
using Termde.Sdk.Syntax;
using Termde.Sdk.Themes;
using TextMateSharp.Grammars;

namespace Termde.Core.Tests.Syntax;

/**
* <summary>
* Tests for <see cref="TextMateHighlighter"/>, <see cref="TextMateGrammars"/>, and
* <see cref="SyntaxStyles"/>.
* </summary>
*/
public sealed class TextMateHighlighterTests
{
    /** <summary>The bundled grammars.</summary> */
    private readonly TextMateGrammars _grammars = new(
        new LanguageRegistry(LanguageRegistry.BundledPackages(), NullLogger<LanguageRegistry>.Instance),
        NullLogger<TextMateGrammars>.Instance);

    /** <summary>The theme service, with the syntax tokens.</summary> */
    private readonly ThemeService _themes = new([new SyntaxThemeTokens()], new EventBus(NullLogger<EventBus>.Instance));

    /**
    * <summary>
    * Each language the plan names draws a piece of its code in the token expected.
    * </summary>
    * <param name="language">The language's id.</param>
    * <param name="code">The code; its last line is checked.</param>
    * <param name="piece">The piece.</param>
    * <param name="token">The token, without "syntax."; empty for none.</param>
    */
    [Theory]
    [InlineData("csharp", "public class Thing { }", "public", "storage")]
    [InlineData("csharp", "public class Thing { }", "Thing", "entity.name.type")]
    [InlineData("csharp", "string s = \"a\\n\";", "\"a", "string")]
    [InlineData("csharp", "string s = \"a\\n\";", "\\n", "constant.character.escape")]
    [InlineData("csharp", "/* a\nb */ int x = 12;", "b */", "comment")]
    [InlineData("csharp", "/* a\nb */ int x = 12;", "12", "constant")]
    [InlineData("csharp", "a = b;", "=", "keyword.operator")]
    [InlineData("javascript", "if (a) { return; }", "return", "keyword.control")]
    [InlineData("typescript", "const a: string = 'b';", "'b'", "string")]
    [InlineData("json", "{ \"name\": true }", "\"name\"", "support.type")]
    [InlineData("json", "{ \"name\": true }", "true", "constant.language")]
    [InlineData("xml", "<Project Sdk=\"a\">", "Project", "entity.name.tag")]
    [InlineData("xml", "<Project Sdk=\"a\">", "Sdk", "entity.other.attribute-name")]
    [InlineData("c", "#include <stdio.h>", "#include", "keyword.control")]
    [InlineData("cpp", "// note", "// note", "comment")]
    [InlineData("cmake", "if(NOT WIN32) # why", "if", "keyword.control")]
    [InlineData("cmake", "if(NOT WIN32) # why", "NOT", "keyword.operator.wordlike")]
    [InlineData("cmake", "if(NOT WIN32) # why", "# why", "comment")]
    [InlineData("cmake", "set(A \"b ${C}\")", "set", "entity.name.function")]
    [InlineData("cmake", "set(A\n  \"b\")", "\"b\"", "string")]
    [InlineData("makefile", "# note", "# note", "comment")]
    [InlineData("markdown", "# Title", "Title", "markup.heading")]
    [InlineData("markdown", "a **b** c", "b", "markup.bold")]
    [InlineData("shellscript", "if true; then", "if", "keyword.control")]
    [InlineData("python", "def go(self):", "go", "entity.name.function")]
    [InlineData("toml", "[editor.view]", "editor.view", "entity.name.tag")]
    [InlineData("toml", "a.b = [1, true] # c", "a.b", "support.type")]
    [InlineData("toml", "a.b = [1, true] # c", "true", "constant.language")]
    [InlineData("toml", "a = \"\"\"\nb = 1", "b = 1", "string")]
    [InlineData("toml", "a = 2026-12-30T10:00:00Z", "2026-12-30T10:00:00Z", "constant")]
    public void LanguagesAreDrawnInTheThemesTokens(string language, string code, string piece, string token)
    {
        TextBuffer buffer = TextBuffer.FromText(code);
        TextMateHighlighter highlighter = Create(language, buffer);
        int line = buffer.Current.LineCount - 1;
        int column = buffer.Current.GetLineText(line).IndexOf(piece, StringComparison.Ordinal);

        SyntaxSpan span = highlighter.GetLine(line).Single(span => span.Start <= column && column < span.End);

        Assert.Equal(token.Length == 0 ? string.Empty : SyntaxStyles.Prefix + token, span.Style);
        Assert.True(span.End >= column + piece.Length, $"The span ends at {span.End}.");
    }

    /**
    * <summary>
    * An edit that leaves the line's end state alone tokenizes one line; one that opens a
    * comment goes on to the end.
    * </summary>
    */
    [Fact]
    public void AnEditTokenizesUntilTheStateMatches()
    {
        TextBuffer buffer = TextBuffer.FromText(string.Join('\n', Enumerable.Repeat("int a = 1;", 100)));
        TextMateHighlighter highlighter = Create("csharp", buffer);
        Finish(highlighter);
        Assert.Equal(100, highlighter.TokenizedLines);

        buffer.Insert(buffer.Current.GetLineStart(10), "x");
        Finish(highlighter);
        Assert.Equal(101, highlighter.TokenizedLines);

        buffer.Insert(buffer.Current.GetLineStart(90), "/*");
        Finish(highlighter);
        Assert.Equal(111, highlighter.TokenizedLines);
        Assert.Equal(SyntaxKind.Comment, Assert.Single(highlighter.GetLine(99)).Kind);
    }

    /**
    * <summary>
    * After any edits, with the pass stopped anywhere between them, the lines are as a fresh
    * highlighter's.
    * </summary>
    * <param name="seed">The random edits' seed.</param>
    */
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EditsEndAsAFreshHighlighterWould(int seed)
    {
        Random random = new(seed);
        string[] pieces = ["/*", "*/", "\"", "\n", "a\nb\n", "//", "@\"", "}", " "];
        TextBuffer buffer = TextBuffer.FromText(string.Join('\n', Enumerable.Repeat("int a = \"b\"; // c", 40)));
        TextMateHighlighter highlighter = Create("csharp", buffer);
        for (int edit = 0; edit < 150; edit++)
        {
            int offset = random.Next(buffer.Current.Length + 1);
            if (random.Next(3) == 0)
            {
                buffer.Delete(offset, Math.Min(random.Next(30), buffer.Current.Length - offset));
            }
            else
            {
                buffer.Insert(offset, pieces[random.Next(pieces.Length)]);
            }

            // A budget of nothing tokenizes one line, so the next edit often finds the pass halfway
            for (int step = random.Next(6); step > 0; step--)
            {
                highlighter.TokenizeMore(TimeSpan.Zero);
            }

            if (random.Next(20) == 0)
            {
                highlighter.SetTheme(_themes.Default);
            }

            if (edit % 10 == 0)
            {
                Finish(highlighter);
                AssertFresh(highlighter, buffer);
            }
        }

        Finish(highlighter);
        AssertFresh(highlighter, buffer);
    }

    /**
    * <summary>
    * A line far below is guessed at once, without the lines between, and is right once the
    * pass has reached it, which says so.
    * </summary>
    */
    [Fact]
    public void AFarLineIsGuessedUntilThePassReachesIt()
    {
        TextBuffer buffer = TextBuffer.FromText("/*\n" + string.Join('\n', Enumerable.Repeat("int a;", 2000)));
        TextMateHighlighter highlighter = Create("csharp", buffer);

        Assert.NotEqual(SyntaxKind.Comment, highlighter.GetLine(1500)[0].Kind);
        Assert.Equal(1, highlighter.TokenizedLines);
        Assert.Null(highlighter.PeekLine(1500));

        List<SyntaxLinesChanged> changes = [];
        highlighter.LinesChanged += (_, change) => changes.Add(change);
        Finish(highlighter);
        Assert.Equal((0, 2000), (changes[0].FirstLine, changes[^1].LastLine));
        Assert.Equal(SyntaxKind.Comment, highlighter.GetLine(1500)[0].Kind);
        Assert.NotNull(highlighter.PeekLine(1500));
    }

    /**
    * <summary>
    * The kind at a place is what a character typed there would be in: a string only while it
    * is open.
    * </summary>
    * <param name="before">The line's text before the place.</param>
    * <param name="after">Its text after the place.</param>
    * <param name="kind">The kind expected.</param>
    */
    [Theory]
    [InlineData("a = ", "", SyntaxKind.Other)]
    [InlineData("a = \"b", "", SyntaxKind.StringLiteral)]
    [InlineData("a = \"b", "\";", SyntaxKind.StringLiteral)]
    [InlineData("a = \"b\"", ";", SyntaxKind.Other)]
    [InlineData("// it", "", SyntaxKind.Comment)]
    public void TheKindAtAPlaceIsWhatIsOpenThere(string before, string after, SyntaxKind kind)
    {
        TextMateHighlighter highlighter = Create("csharp", TextBuffer.FromText("int x;\n" + before + after));

        Assert.Equal(kind, highlighter.GetKindAt(1, before.Length));
    }

    /**
    * <summary>
    * Only the scopes a theme styles decide a token: a theme that styles punctuation tells a
    * string's quotes from the string.
    * </summary>
    */
    [Fact]
    public void AThemeDecidesWhichScopesCount()
    {
        TextMateHighlighter highlighter = Create("csharp", TextBuffer.FromText("a = \"b\";"));
        Assert.Contains(new SyntaxSpan(4, 3, "syntax.string", SyntaxKind.StringLiteral), highlighter.GetLine(0));

        highlighter.SetTheme(_themes.CreateTheme("marks", new Dictionary<string, ThemeStyle> { ["syntax.punctuation"] = new() { Bold = true } }));

        Assert.Contains(new SyntaxSpan(4, 1, "syntax.punctuation", SyntaxKind.StringLiteral), highlighter.GetLine(0));
        Assert.Contains(new SyntaxSpan(5, 1, "syntax.string", SyntaxKind.StringLiteral), highlighter.GetLine(0));
    }

    /**
    * <summary>
    * A line too long to tokenize is plain and leaves the state as it was.
    * </summary>
    */
    [Fact]
    public void ATooLongLineIsPlain()
    {
        TextMateHighlighter highlighter = Create("csharp", TextBuffer.FromText("/*\n" + new string('x', TextMateHighlighter.MaxLineLength + 1) + "\nb"));

        Assert.Equal(string.Empty, Assert.Single(highlighter.GetLine(1)).Style);
        Assert.Equal(SyntaxKind.Comment, Assert.Single(highlighter.GetLine(2)).Kind);
    }

    /**
    * <summary>
    * A line that takes longer than the limit, even tried again, is plain where the time ran
    * out, and the next line starts in the state it did.
    * </summary>
    */
    [Fact]
    public void ALineThatTakesTooLongIsPlainWhereItStopped()
    {
        IGrammar grammar = Assert.IsAssignableFrom<IGrammar>(_grammars.Get("csharp"));
        TextMateHighlighter highlighter = new(grammar, TextBuffer.FromText("int a; /*\nb").Current, _themes.Default) { LineTimeLimit = TimeSpan.FromTicks(-1) };

        Assert.Equal(9, highlighter.GetLine(0)[^1].End);
        Assert.Equal(SyntaxKind.Other, Assert.Single(highlighter.GetLine(1)).Kind);
    }

    /**
    * <summary>
    * A language without a grammar, or whose grammar is not one, has none.
    * </summary>
    */
    [Fact]
    public void ALanguageWithoutAReadableGrammarHasNone()
    {
        string folder = Directory.CreateTempSubdirectory("termde-grammar-").FullName;
        File.WriteAllText(Path.Combine(folder, "package.json"), """{ "contributes": { "grammars": [{ "language": "bad", "scopeName": "source.bad", "path": "bad.json" }] } }""");
        File.WriteAllText(Path.Combine(folder, "bad.json"), "not json");
        TextMateGrammars grammars = new(new LanguageRegistry([new DirectoryPackageFiles(folder)], NullLogger<LanguageRegistry>.Instance), NullLogger<TextMateGrammars>.Instance);

        Assert.Null(grammars.Get("bad"));
        Assert.Null(grammars.Get("plaintext"));
        Directory.Delete(folder, recursive: true);
    }

    /**
    * <summary>
    * Creates a highlighter that follows a buffer.
    * </summary>
    * <param name="language">The language's id.</param>
    * <param name="buffer">The buffer.</param>
    * <returns>The highlighter.</returns>
    */
    private TextMateHighlighter Create(string language, TextBuffer buffer)
    {
        IGrammar grammar = Assert.IsAssignableFrom<IGrammar>(_grammars.Get(language));
        TextMateHighlighter highlighter = new(grammar, buffer.Current, _themes.Default);
        buffer.Changed += (_, changes) => highlighter.Apply(changes);
        return highlighter;
    }

    /**
    * <summary>
    * Tokenizes the rest of a text.
    * </summary>
    * <param name="highlighter">The highlighter.</param>
    */
    private static void Finish(TextMateHighlighter highlighter)
    {
        while (highlighter.TokenizeMore(TimeSpan.FromSeconds(1)))
        {
        }

        Assert.True(highlighter.IsComplete);
    }

    /**
    * <summary>
    * Asserts that a highlighter has each line as a fresh one does.
    * </summary>
    * <param name="highlighter">The highlighter.</param>
    * <param name="buffer">Its buffer.</param>
    */
    private void AssertFresh(TextMateHighlighter highlighter, TextBuffer buffer)
    {
        TextMateHighlighter fresh = Create("csharp", TextBuffer.FromText(buffer.Current.GetText()));
        for (int line = 0; line < buffer.Current.LineCount; line++)
        {
            Assert.Equal(fresh.GetLine(line), highlighter.GetLine(line));
        }
    }
}
