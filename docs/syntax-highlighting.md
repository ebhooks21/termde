# Syntax highlighting
termde colors code with TextMate grammars, the ones VS Code uses, run by [TextMateSharp](https://github.com/danipen/TextMateSharp). A file's type ([file-types.md](file-types.md)) names its language, and the language's package gives its grammar and a configuration: its brackets, the pairs typed together, and how its lines are indented, which typing help follows ([editor.md](editor.md#typing-help)). The colors are the theme's `syntax` tokens ([themes.md](themes.md#syntax-tokens)).

This guide covers what is highlighted, adding a grammar of your own, and the code behind it.

## What is highlighted
Every built-in file type but Git Commit Message, Git Rebase Message, Kotlin, and Plain Text has a grammar. Most come with TextMateSharp's grammars, which are VS Code's built-in languages; those for CMake and TOML are termde's own. The languages that bundle has and termde does not know by itself, such as Clojure, Dart, and Julia, become file types too, so they can be chosen with Change File Type.

- **The lines in view come first.** An edit shows at once, and the lines below it are worked out again only until one ends as it did before. The rest of the file follows in short turns between keys. Going far down a long file at once shows a guess, which is put right as soon as the lines between are done: a comment opened at the top still colors the last line.
- **A language's first file** opens as plain text and gets its colors a moment later, once its grammar is loaded. Later files of the language have them at once.
- **A line of more than 20,000 characters**, as in a minified file, is plain, as in VS Code.

## Matching brackets
The bracket next to the cursor and the one it goes with are bold and underlined (the token `editor.bracket-match`): the one before the cursor, or else the one after it. Brackets in strings, comments, and regular expressions are left out. `editor.match-brackets = false` turns the marks off, for every file or for a file type. To keep drawing quick, the match is marked only within about 200,000 characters.

Go to Bracket (`editor.goToBracket`, Ctrl+\ in the standard preset, and in the Edit menu) moves the cursor to the matching bracket, however far, and back again. From inside brackets it goes to the one that closes them.

## Adding a grammar
A grammar of your own goes in a folder of `~/.config/termde/grammars` (`$XDG_CONFIG_HOME/termde/grammars` when that is set), laid out as a VS Code extension is:

```
~/.config/termde/grammars/
  zig/
    package.json
    language-configuration.json
    syntaxes/zig.tmLanguage.json
```

So the folder of a VS Code language extension works as it is, when its grammars are JSON. Its `package.json` names what it adds:

```json
{
  "name": "zig",
  "contributes": {
    "languages": [
      {
        "id": "zig",
        "aliases": ["Zig"],
        "extensions": [".zig", ".zon"],
        "configuration": "./language-configuration.json"
      }
    ],
    "grammars": [
      { "language": "zig", "scopeName": "source.zig", "path": "./syntaxes/zig.tmLanguage.json" }
    ]
  }
}
```

- **`languages`** become file types: `id`, `aliases` (the first is the name shown), `extensions`, `filenames`, `filenamePatterns`, `firstLine`, and `configuration`. The id then works in `[files.associations]` and `[file-types.<id>]` as any other does. A language whose id termde already knows keeps termde's names and extensions; use `[files.associations]` to give it more.
- **`grammars`** have a `scopeName`, a `path`, and the `language` they color. One with `injectTo` adds its rules inside other grammars. A grammar for a language or a scope name that is bundled takes the bundled one's place.
- **`configuration`** is VS Code's `language-configuration.json`, comments allowed. termde reads `brackets`, `autoClosingPairs` (with `notIn`), `autoCloseBefore`, `surroundingPairs`, `indentationRules`, `onEnterRules`, `comments`, and `folding.offSide`, which says that indentation has a meaning, so lines are not indented again.

The packages are read when termde starts. One that is wrong is left out, or the part of it that is, with a warning in the log that says what is wrong. Grammars in the older `.plist` form are not read.

## In code
The contract is in `Termde.Sdk.Syntax`. An `ISyntaxHighlighter` highlights one buffer's text: `GetLine(line)` gives its `SyntaxSpan`s, each with a theme token and a `SyntaxKind` (`Other`, `Comment`, `StringLiteral`, `RegularExpression`), `GetKindAt(line, column)` what a character typed there would be in, `Apply(changes)` follows an edit, and `TokenizeMore(budget)` works through the rest. Another engine, such as tree-sitter, can take its place behind this interface.

| Class | Does |
|---|---|
| `LanguagePackageFiles`, `LanguagePackageReader`, `LanguageConfigurationReader` (`Termde.Core/Languages`) | Read a package, from a folder or an assembly's resources |
| `LanguageRegistry` | Holds every package, bundled first and the user's last, gives their languages as file types (`IFileTypeContributor`), and finds a language's grammar and configuration |
| `TextMateGrammars` (`Termde.Core/Syntax`) | Loads a grammar on another thread and has it tokenize the file's first lines there, since compiling the regular expressions takes most of the time |
| `TextMateHighlighter` | Keeps the state each line starts in, and tokenizes from an edit until a line starts in the state it did before |
| `SyntaxStyles`, `SyntaxThemeTokens` | Map scopes to theme tokens and kinds of text |
| `SyntaxService` | Gives each buffer its highlighter and configuration (`EditorBuffer.Highlighter`, `Language`), follows edits, file types, and the theme, and takes turns of 8 ms on the editor loop |

`Editor.View.cs` draws a line's spans under the selection, find matches, control characters, and matching brackets, and only while the highlighter describes the text drawn. A line may take half a second; one that takes longer is tried once more, as the first time also compiles expressions, and is then plain from where it stopped (`findings/0048`).

TextMateSharp 3 runs the grammars' regular expressions with GregsEx, a managed library, so there is no native one to ship for each platform. On the build machine, C# is tokenized at about 18,000 to 44,000 lines a second, and Markdown at about 16,000 once its expressions are compiled.

## Names, as a language server knows them
A language server's colors for names are drawn over these, by the same scopes ([language-servers.md](language-servers.md#the-colors-of-names)). They take the place of the grammar's color only: what is a string or a comment, for typing help and matching brackets, is still the grammar's to say.

## What comes later
Colorschemes set the syntax colors ([colorschemes.md](colorschemes.md#code-syntax)). Left for later: typing help for a language inside another, such as a script in HTML, which has the colors but follows the file's configuration; folding and word patterns; packages read again while termde runs; and grammars for git's messages and Kotlin.
