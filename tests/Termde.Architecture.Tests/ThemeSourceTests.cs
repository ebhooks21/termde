/**
* ThemeSourceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Keeps every color in the theme: reads the source and fails when a color or text
* attribute is named anywhere but the theme model, the files that define theme tokens, and
* the terminal frontend's one conversion; and checks the theme document lists every token.
*/

using System.Text.RegularExpressions;
using Termde.Core.Explorer;
using Termde.Core.Syntax;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Themes;

namespace Termde.Architecture.Tests;

/**
* <summary>
* Checks the source for colors outside the theme, and the theme document for every token.
* </summary>
*/
public sealed partial class ThemeSourceTests
{
    /** <summary>The repository's root folder, found from where the tests run.</summary> */
    private static readonly string Root = FindRoot();

    /**
    * <summary>
    * In the terminal frontend, only <c>TuiTheme</c> names a Spectre color, text decoration,
    * or style: everything else draws in the styles the theme gives it.
    * </summary>
    */
    [Fact]
    public void OnlyTheThemeConversionNamesTerminalColors()
    {
        string[] violations = Find(Path.Combine(Root, "src", "Termde.Tui"), SpectreStylePattern(), file => Path.GetFileName(file) == "TuiTheme.cs");

        Assert.Empty(violations);
    }

    /**
    * <summary>
    * Theme colors are named only in the theme model and in the files that define theme tokens
    * (their default styles), so every color the user sees comes from a token.
    * </summary>
    */
    [Fact]
    public void ColorsAreNamedOnlyInTokenDefinitions()
    {
        string[] violations = Find(Path.Combine(Root, "src"), ThemeColorPattern(), file =>
            file.EndsWith("ThemeTokens.cs", StringComparison.Ordinal)
            || Path.GetFileName(Path.GetDirectoryName(file)) == "Themes");

        Assert.Empty(violations);
    }

    /**
    * <summary>
    * The theme document lists every token of the workbench, the Explorer, and highlighted
    * code, so theme authors can find them all.
    * </summary>
    */
    [Fact]
    public void TheThemeDocumentListsEveryToken()
    {
        string document = File.ReadAllText(Path.Combine(Root, "docs", "themes.md"));

        IEnumerable<ThemeToken> tokens = new WorkbenchThemeTokens().GetTokens().Concat(new ExplorerThemeTokens().GetTokens()).Concat(new SyntaxThemeTokens().GetTokens()).Concat(new VersionControlThemeTokens().GetTokens());
        IEnumerable<ThemeToken> missing = tokens.Where(token => !document.Contains($"`{token.Name}`", StringComparison.Ordinal));

        Assert.Empty(missing.Select(token => token.Name));
    }

    /**
    * <summary>
    * Finds the source lines that match a pattern.
    * </summary>
    * <param name="folder">The folder to read, with its subfolders.</param>
    * <param name="pattern">The pattern.</param>
    * <param name="allowed">Whether a file may match.</param>
    * <returns>Each match, as "file:line: text".</returns>
    */
    private static string[] Find(string folder, Regex pattern, Func<string, bool> allowed)
    {
        string[] files = [.. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))];
        Assert.NotEmpty(files);
        return [.. files
            .Where(file => !allowed(file))
            .SelectMany(file => File.ReadLines(file).Select((text, index) => (File: file, Line: index + 1, Text: text)))
            .Where(line => pattern.IsMatch(line.Text))
            .Select(line => $"{Path.GetRelativePath(Root, line.File)}:{line.Line}: {line.Text.Trim()}")];
    }

    /**
    * <summary>
    * Finds the repository's root: the folder above the tests with the solution file.
    * </summary>
    * <returns>The folder.</returns>
    */
    private static string FindRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Termde.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"No Termde.slnx above {AppContext.BaseDirectory}.");
    }

    /**
    * <summary>
    * A Spectre color, decoration, or style named in code.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"\b(Color|Decoration)\.[A-Z]|\bStyle\.Plain\b|\bnew Style\(|\bnew Color\(", RegexOptions.CultureInvariant)]
    private static partial Regex SpectreStylePattern();

    /**
    * <summary>
    * A theme color named in code.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"\bThemeColor\.[A-Z]", RegexOptions.CultureInvariant)]
    private static partial Regex ThemeColorPattern();
}
