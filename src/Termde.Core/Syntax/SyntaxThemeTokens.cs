/**
* SyntaxThemeTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The theme tokens of highlighted code. After "syntax." a token's name is the start of
* the TextMate scopes it colors, as a VS Code theme's rules are, so "syntax.keyword.control"
* colors "keyword.control.flow.cs". The default styles use the terminal's palette. A token
* with no style of its own never decides a color; it is there for the tokens that inherit it.
*/

using Termde.Sdk.Themes;

namespace Termde.Core.Syntax;

/**
* <summary>
* The theme tokens of highlighted code.
* </summary>
*/
public sealed class SyntaxThemeTokens : IThemeTokenContributor
{
    /** <inheritdoc/> */
    public IEnumerable<ThemeToken> GetTokens()
    {
        return
        [
            new ThemeToken("syntax", "Highlighted code: the base of the syntax tokens, whose names after \"syntax.\" are the starts of TextMate scopes.", ThemeStyle.Empty),
            new ThemeToken("syntax.comment", "Comments.", new ThemeStyle { Foreground = ThemeColor.BrightBlack }),
            new ThemeToken("syntax.string", "Strings, with their quotes.", new ThemeStyle { Foreground = ThemeColor.Green }),
            new ThemeToken("syntax.string.regexp", "Regular expressions.", new ThemeStyle { Foreground = ThemeColor.Red }),
            new ThemeToken("syntax.constant", "Numbers, characters, and other constants.", new ThemeStyle { Foreground = ThemeColor.Magenta }),
            new ThemeToken("syntax.constant.language", "The language's own constants, such as true and null.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.constant.character", "Characters: the base of the escapes' token.", ThemeStyle.Empty),
            new ThemeToken("syntax.constant.character.escape", "Escapes in strings, such as \\n.", new ThemeStyle { Foreground = ThemeColor.Cyan }),
            new ThemeToken("syntax.keyword", "Keywords.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.keyword.control", "Keywords that direct the flow, such as if and return, and preprocessor directives.", new ThemeStyle { Foreground = ThemeColor.Magenta }),
            new ThemeToken("syntax.keyword.operator", "Operators, such as + and =.", new ThemeStyle { Foreground = ThemeColor.Default }),
            new ThemeToken("syntax.keyword.operator.new", "The new operator.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.keyword.operator.expression", "Operators that are words, such as typeof.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.keyword.operator.wordlike", "Other operators that are words, such as CMake's AND.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.storage", "Words that declare: types such as int, class, and modifiers such as public.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.variable", "Variables.", ThemeStyle.Empty),
            new ThemeToken("syntax.variable.language", "The language's own variables, such as this and self.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.entity", "Names: the base of the name tokens.", ThemeStyle.Empty),
            new ThemeToken("syntax.entity.name", "The names of things declared or used.", ThemeStyle.Empty),
            new ThemeToken("syntax.entity.name.function", "Function and method names.", new ThemeStyle { Foreground = ThemeColor.Yellow }),
            new ThemeToken("syntax.entity.name.type", "Type names.", new ThemeStyle { Foreground = ThemeColor.Cyan }),
            new ThemeToken("syntax.entity.name.tag", "Tags in markup, keys in YAML, and table names in TOML.", new ThemeStyle { Foreground = ThemeColor.Blue }),
            new ThemeToken("syntax.entity.other", "Other names.", ThemeStyle.Empty),
            new ThemeToken("syntax.entity.other.attribute-name", "Attribute names in markup.", new ThemeStyle { Foreground = ThemeColor.Cyan }),
            new ThemeToken("syntax.entity.other.inherited-class", "The types a type extends.", new ThemeStyle { Foreground = ThemeColor.Cyan }),
            new ThemeToken("syntax.support", "Names the language's libraries define.", ThemeStyle.Empty),
            new ThemeToken("syntax.support.function", "Library functions.", new ThemeStyle { Foreground = ThemeColor.Yellow }),
            new ThemeToken("syntax.support.class", "Library classes.", new ThemeStyle { Foreground = ThemeColor.Cyan }),
            new ThemeToken("syntax.support.type", "Library types, and property names in JSON and CSS.", new ThemeStyle { Foreground = ThemeColor.Cyan }),
            new ThemeToken("syntax.markup", "Text in markup such as Markdown.", ThemeStyle.Empty),
            new ThemeToken("syntax.markup.heading", "Headings.", new ThemeStyle { Foreground = ThemeColor.Blue, Bold = true }),
            new ThemeToken("syntax.markup.bold", "Bold text.", new ThemeStyle { Bold = true }),
            new ThemeToken("syntax.markup.italic", "Italic text.", new ThemeStyle { Italic = true }),
            new ThemeToken("syntax.markup.underline", "Underlined text and links.", new ThemeStyle { Underline = true }),
            new ThemeToken("syntax.markup.strikethrough", "Text struck through.", new ThemeStyle { Strikethrough = true }),
            new ThemeToken("syntax.markup.inline", "Text in a line: the base of the inline code token.", ThemeStyle.Empty),
            new ThemeToken("syntax.markup.inline.raw", "Inline code.", new ThemeStyle { Foreground = ThemeColor.Green }),
            new ThemeToken("syntax.markup.inserted", "Lines a diff adds.", new ThemeStyle { Foreground = ThemeColor.Green }),
            new ThemeToken("syntax.markup.deleted", "Lines a diff removes.", new ThemeStyle { Foreground = ThemeColor.Red }),
            new ThemeToken("syntax.markup.changed", "Lines a diff changes.", new ThemeStyle { Foreground = ThemeColor.Yellow }),
            new ThemeToken("syntax.invalid", "Text the grammar says is wrong.", new ThemeStyle { Foreground = ThemeColor.Red }),
        ];
    }
}
