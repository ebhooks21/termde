/**
* LanguageConfigurationReaderTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading a language-configuration.json: comments, brackets, auto-closing
* pairs written either way with their notIn, what a file leaves out (the auto-closing pairs
* from the brackets, the surrounding pairs from those), indentation patterns with flags, rules
* for Enter, and the entries left out with a message.
*/

using Termde.Core.Languages;

namespace Termde.Core.Tests.Languages;

/**
* <summary>
* Tests for <see cref="LanguageConfigurationReader"/>.
* </summary>
*/
public sealed class LanguageConfigurationReaderTests
{
    /**
    * <summary>
    * Every part termde uses is read, with comments and trailing commas allowed.
    * </summary>
    */
    [Fact]
    public void ReadsEveryPart()
    {
        LanguageConfiguration configuration = Read("""
            {
                // As JavaScript's
                "comments": { "lineComment": "//", "blockComment": ["/*", "*/"] },
                "brackets": [["{", "}"], ["(", ")"]],
                "autoClosingPairs": [
                    ["{", "}"],
                    { "open": "'", "close": "'", "notIn": ["string", "comment"] },
                    { "open": "`", "close": "`", "notIn": ["string", "regex", "nonsense"] },
                ],
                "autoCloseBefore": ";:.,=}])> \n\t",
                "surroundingPairs": [["{", "}"], { "open": "<", "close": ">" }],
                "indentationRules": {
                    "increaseIndentPattern": "^.*\\{[^}\"']*$",
                    "decreaseIndentPattern": { "pattern": "^\\s*END\\b", "flags": "i" },
                },
                "onEnterRules": [
                    { "beforeText": "^\\s*/\\*\\*(?!/)([^*]|\\*(?!/))*$", "afterText": "^\\s*\\*/$", "action": { "indent": "indentOutdent", "appendText": " * " } },
                    { "beforeText": "^(\\t|[ ])*[ ]\\*[^/]*\\*/\\s*$", "action": { "indent": "none", "removeText": 1 } },
                ],
            }
            """, out List<string> problems);

        Assert.Empty(problems);
        Assert.Equal(("//", new CharacterPair("/*", "*/")), (configuration.LineComment, configuration.BlockComment));
        Assert.Equal([new CharacterPair("{", "}"), new CharacterPair("(", ")")], configuration.Brackets);
        Assert.Equal(
            ["{ } ", "' ' Comment,StringLiteral", "` ` StringLiteral,RegularExpression"],
            configuration.AutoClosingPairs.Select(pair => $"{pair.Open} {pair.Close} {string.Join(',', pair.NotIn.Order())}"));
        Assert.Equal([false, true, true], configuration.AutoClosingPairs.Select(pair => pair.IsQuote));
        Assert.Equal(";:.,=}])> \n\t", configuration.AutoCloseBefore);
        Assert.Equal([new CharacterPair("{", "}"), new CharacterPair("<", ">")], configuration.SurroundingPairs);
        IndentationRules rules = Assert.IsType<IndentationRules>(configuration.IndentationRules);
        Assert.True(LanguageConfiguration.Matches(rules.Increase!, "if (a) {"));
        Assert.True(LanguageConfiguration.Matches(rules.Decrease!, "  end"));
        Assert.Null(rules.IndentNextLine);
        Assert.Collection(
            configuration.OnEnterRules,
            rule =>
            {
                Assert.Equal(new EnterAction(IndentAction.IndentOutdent, " * ", 0), rule.Action);
                Assert.True(LanguageConfiguration.Matches(rule.BeforeText, "  /** a"));
                Assert.True(LanguageConfiguration.Matches(rule.AfterText!, " */"));
            },
            rule => Assert.Equal((new EnterAction(IndentAction.None, string.Empty, 1), null), (rule.Action, rule.AfterText)));
    }

    /**
    * <summary>
    * What a file leaves out comes as VS Code gives it: the auto-closing pairs are the
    * brackets, and the surrounding pairs the auto-closing ones; a newer line comment is an
    * object.
    * </summary>
    */
    [Fact]
    public void WhatAFileLeavesOutComesFromWhatItGives()
    {
        LanguageConfiguration configuration = Read("""
            { "comments": { "lineComment": { "comment": "#", "noIndent": true } }, "brackets": [["[", "]"]] }
            """, out List<string> problems);

        Assert.Empty(problems);
        Assert.Equal(("#", null), (configuration.LineComment, configuration.BlockComment));
        Assert.Equal(new AutoClosingPair("[", "]", []).Open, Assert.Single(configuration.AutoClosingPairs).Open);
        Assert.Equal(new CharacterPair("[", "]"), Assert.Single(configuration.SurroundingPairs));
        Assert.Null(configuration.IndentationRules);
        Assert.Null(configuration.AutoCloseBefore);
    }

    /**
    * <summary>
    * A language says that its indentation matters with its folding.
    * </summary>
    * <param name="json">The configuration.</param>
    * <param name="matters">Whether it does.</param>
    */
    [Theory]
    [InlineData("""{ "folding": { "offSide": true } }""", true)]
    [InlineData("""{ "folding": { "offSide": false } }""", false)]
    [InlineData("""{ "folding": { "markers": {} } }""", false)]
    [InlineData("""{ "folding": [] }""", false)]
    [InlineData("{}", false)]
    public void FoldingSaysWhetherIndentationMatters(string json, bool matters)
    {
        Assert.Equal(matters, Read(json, out List<string> problems).IndentationMatters);
        Assert.Empty(problems);
    }

    /**
    * <summary>
    * An entry that cannot be used is left out with a message naming it: a pair that is not
    * two strings, a pattern .NET cannot read, a rule without its parts, and an unknown
    * indent action.
    * </summary>
    */
    [Fact]
    public void EntriesThatCannotBeUsedAreLeftOut()
    {
        LanguageConfiguration configuration = Read("""
            {
                "brackets": [["{"], ["(", ")"]],
                "indentationRules": { "increaseIndentPattern": "[^]", "decreaseIndentPattern": "^\\s*\\}" },
                "onEnterRules": [
                    { "action": { "indent": "indent" } },
                    { "beforeText": "x", "action": { "indent": "sideways" } },
                    { "beforeText": "(", "action": { "indent": "indent" } },
                    { "beforeText": ":$", "action": { "indent": "indent" } }
                ]
            }
            """, out List<string> problems);

        Assert.Equal([new CharacterPair("(", ")")], configuration.Brackets);
        Assert.Null(configuration.IndentationRules!.Increase);
        Assert.NotNull(configuration.IndentationRules.Decrease);
        Assert.Equal(IndentAction.Indent, Assert.Single(configuration.OnEnterRules).Action.Indent);
        Assert.Collection(
            problems,
            problem => Assert.Equal("test.json: brackets[0] is not two strings, so it is left out.", problem),
            problem => Assert.StartsWith("test.json: indentationRules.increaseIndentPattern is not a regular expression .NET can read (", problem, StringComparison.Ordinal),
            problem => Assert.Equal("test.json: onEnterRules[0] needs a beforeText and an action, so it is left out.", problem),
            problem => Assert.Equal("test.json: onEnterRules[1].action.indent is \"sideways\", not none, indent, indentOutdent, or outdent, so the rule is left out.", problem),
            problem => Assert.StartsWith("test.json: onEnterRules[2].beforeText is not a regular expression .NET can read (", problem, StringComparison.Ordinal));
    }

    /**
    * <summary>
    * A file that is not a JSON object gives an empty configuration and a message.
    * </summary>
    * <param name="text">The file's text.</param>
    */
    [Theory]
    [InlineData("{ \"brackets\": ")]
    [InlineData("\"brackets\"")]
    public void AFileThatIsNotAnObjectGivesNothing(string text)
    {
        Assert.Same(LanguageConfiguration.Empty, Read(text, out List<string> problems));
        Assert.EndsWith("so it is left out.", Assert.Single(problems), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Reads a configuration from "test.json".
    * </summary>
    * <param name="text">Its text.</param>
    * <param name="problems">Gets the problems found.</param>
    * <returns>The configuration.</returns>
    */
    private static LanguageConfiguration Read(string text, out List<string> problems)
    {
        problems = [];
        return LanguageConfigurationReader.Read(text, "test.json", problems);
    }
}
