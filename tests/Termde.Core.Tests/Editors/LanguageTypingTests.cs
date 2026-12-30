/**
* LanguageTypingTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for typing help by the file type's language: its pairs, those of several
* characters among them, and the strings and comments each is left out of; what goes around
* a selection; Enter by the language's rules and indentation patterns; and lines that go
* back a level as they are typed.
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

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for the typing help of <see cref="Editor"/> with the bundled languages.
* </summary>
*/
public sealed class LanguageTypingTests : IDisposable
{
    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The grammars.</summary> */
    private readonly TextMateGrammars _grammars;

    /** <summary>The service that gives buffers their language.</summary> */
    private readonly SyntaxService _syntax;

    /**
    * <summary>
    * Creates the buffers and the service.
    * </summary>
    */
    public LanguageTypingTests()
    {
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        TestEditorLoop loop = new();
        EventBus events = new(NullLogger<EventBus>.Instance);
        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, notifications, events, loop, TimeProvider.System, NullLogger<BufferManager>.Instance);
        LanguageRegistry languages = new(LanguageRegistry.BundledPackages(), NullLogger<LanguageRegistry>.Instance);
        _grammars = new TextMateGrammars(languages, NullLogger<TextMateGrammars>.Instance);
        _syntax = new SyntaxService(_buffers, _grammars, languages, new ThemeService([new SyntaxThemeTokens()], events), events, loop);
    }

    /** <summary>Disposes the service and the buffers.</summary> */
    public void Dispose()
    {
        _syntax.Dispose();
        _buffers.Dispose();
    }

    /**
    * <summary>
    * Typing gives the text expected; "|" is the cursor, and "\n" typed is Enter.
    * </summary>
    * <param name="language">The language's id.</param>
    * <param name="text">The text before, with its cursor.</param>
    * <param name="typed">What is typed.</param>
    * <param name="expected">The text after, with its cursor.</param>
    */
    [Theory]

    // Pairs: a quote ends a string and opens one in code; none in comments; prefixes and block comments
    [InlineData("csharp", "x = |;", "\"", "x = \"|\";")]
    [InlineData("csharp", "x = \"a |;", "\"", "x = \"a \"|;")]
    [InlineData("csharp", "// it |", "'", "// it '|")]
    [InlineData("csharp", "x = |", "\"\\\"\"", "x = \"\\\"\"|")]
    [InlineData("csharp", "x = |", "`", "x = `|")]
    [InlineData("python", "x = |", "f\"a", "x = f\"a|\"")]
    [InlineData("python", "x = \"a |", "'", "x = \"a '|")]
    [InlineData("javascript", "|", "/**", "/**| */")]
    [InlineData("javascript", "|", "`{", "`{|}`")]
    [InlineData("cmake", "set(A |)", "\"", "set(A \"|\")")]

    // Enter by rules, brackets, and patterns
    [InlineData("python", "    if x:|", "\n", "    if x:\n        |")]
    [InlineData("python", "x = 1|", "\n", "x = 1\n|")]
    [InlineData("python", "f(|)", "\n", "f(\n    |\n)")]
    [InlineData("csharp", "if (a) {|}", "\n", "if (a) {\n    |\n}")]
    [InlineData("csharp", "// see {|", "\n", "// see {\n|")]
    [InlineData("javascript", "/**| */", "\n", "/**\n * |\n */")]
    [InlineData("javascript", "/**\n * a|\n */", "\n", "/**\n * a\n * |\n */")]
    [InlineData("cmake", "if(WIN32)|", "\n", "if(WIN32)\n    |")]
    [InlineData("cmake", "  foreach(a b) # c|", "\n", "  foreach(a b) # c\n      |")]

    // Lines that go back a level as they are typed, once
    [InlineData("cmake", "if(A)\n    set(B)\n    |", "endif", "if(A)\n    set(B)\nendif|")]
    [InlineData("cmake", "if(A)\n    if(B)\n        set(B)\n        |", "elseif", "if(A)\n    if(B)\n        set(B)\n    elseif|")]
    [InlineData("cmake", "if(A)\n    # |", "endif", "if(A)\n    # endif|")]
    [InlineData("csharp", "{\n    a();\n    |", "}", "{\n    a();\n}|")]
    public void TypingFollowsTheLanguage(string language, string text, string typed, string expected)
    {
        using Editor editor = Create(language, text);

        foreach (char character in typed)
        {
            if (character == '\n')
            {
                editor.NewLine();
            }
            else
            {
                editor.Type(character.ToString());
            }
        }

        Assert.Equal(expected, editor.Text.GetText().Insert(editor.Selections.Primary.Active, "|"));
    }

    /**
    * <summary>
    * What goes around a selection is the language's: C#'s angle brackets do, and Python's
    * replace it.
    * </summary>
    */
    [Fact]
    public void TheLanguageDecidesWhatGoesAroundASelection()
    {
        using Editor csharp = Create("csharp", "List int|");
        csharp.SetSelections(SelectionSet.Of(new Selection(5, 8)));
        csharp.Type("<");
        Assert.Equal("List <int>", csharp.Text.GetText());

        using Editor python = Create("python", "a b|");
        python.SetSelections(SelectionSet.Of(new Selection(2, 3)));
        python.Type("<");
        Assert.Equal("a <", python.Text.GetText());
    }

    /**
    * <summary>
    * With editor.auto-indent set to brackets, the language's rules and patterns are left out.
    * </summary>
    */
    [Fact]
    public void BracketsIndentLeavesTheLanguagesRulesOut()
    {
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [EditorSettings.AutoIndentSetting.Key] = EditorSettings.BracketsIndent });
        using Editor editor = Create("python", "if x:|");

        editor.NewLine();

        Assert.Equal("if x:\n", editor.Text.GetText());
    }

    /**
    * <summary>
    * Creates an editor of a language.
    * </summary>
    * <param name="language">The language's id.</param>
    * <param name="text">The text, "|" where the cursor is.</param>
    * <returns>The editor.</returns>
    */
    private Editor Create(string language, string text)
    {
        _grammars.Get(language);
        EditorBuffer buffer = _buffers.CreateUntitled();
        Assert.True(_buffers.FileTypes.TryGet(language, out FileTypeDefinition? type));
        _buffers.SetFileType(buffer, type);
        int caret = text.IndexOf('|', StringComparison.Ordinal);
        buffer.Text.Insert(0, text.Remove(caret, 1));
        Editor editor = new(buffer, _settings);
        editor.SetSize(40, 10);
        editor.SetSelections(SelectionSet.Caret(caret));
        return editor;
    }
}
