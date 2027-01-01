/**
* ColorschemeCatalogTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading colorschemes: what a file sets, how schemes extend one another,
* where the user's take the place of the bundled ones, and what is said of each mistake.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Configuration;
using Termde.Core.Events;
using Termde.Core.Explorer;
using Termde.Core.Syntax;
using Termde.Core.Themes;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;

namespace Termde.Core.Tests.Themes;

/**
* <summary>
* Tests for <see cref="ColorschemeCatalog"/> and the reader of its files, on real files in a
* temporary folder.
* </summary>
*/
public sealed class ColorschemeCatalogTests : IDisposable
{
    /** <summary>The temporary folder, standing in for the home folder.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-colorschemes-").FullName;

    /** <summary>The catalog under test.</summary> */
    private readonly ColorschemeCatalog _catalog;

    /**
    * <summary>
    * Creates the catalog over an empty configuration folder.
    * </summary>
    */
    public ColorschemeCatalogTests()
    {
        ThemeService themes = new([new WorkbenchThemeTokens(), new ExplorerThemeTokens(), new SyntaxThemeTokens(), new VersionControlThemeTokens()], new EventBus(NullLogger<EventBus>.Instance));
        _catalog = new ColorschemeCatalog(Path.Combine(_home, "config"), new ConfigurationFiles(Path.Combine(_home, "config", "config.toml"), _home, _home), themes);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * A file's palette, styles, and terminal colors are read; the palette's names come before
    * the terminal's, and what a style leaves out stays unset.
    * </summary>
    */
    [Fact]
    public void AFileSetsStylesInItsPalettesColors()
    {
        Write("night", """
            [meta]
            name = "Night"

            [palette]
            blue = "#61afef"
            paper = "color234"

            [ui]
            "editor" = { fg = "white", bg = "paper" }
            "statusbar.mode" = { fg = "paper", bg = "blue", bold = true, reverse = false }
            "editor.diagnostic.error" = { underline = true, underline-color = "blue" }

            [syntax]
            "keyword" = { fg = "blue", italic = true }
            "source.c++" = { fg = "default", dim = true, underline = true, strikethrough = true }

            [ansi]
            blue = "blue"
            bright-white = "#ffffff"
            """);

        Colorscheme scheme = _catalog.Load("night");

        ThemeColor blue = ThemeColor.Rgb(0x61, 0xaf, 0xef);
        Assert.Empty(scheme.Problems);
        Assert.True(scheme.IsUsable);
        Assert.False(scheme.IsBundled);
        Assert.Equal(("night", "Night", "~/config/colorschemes/night.toml"), (scheme.Name, scheme.Title, scheme.Location));
        Assert.Equal(5, scheme.Styles.Count);
        Assert.Equal(new ThemeStyle { Underline = true, UnderlineColor = blue }, scheme.Styles["editor.diagnostic.error"]);
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.White, Background = ThemeColor.Indexed(234) }, scheme.Styles["editor"]);
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Indexed(234), Background = blue, Bold = true, Reverse = false }, scheme.Styles["statusbar.mode"]);
        Assert.Equal(new ThemeStyle { Foreground = blue, Italic = true }, scheme.Styles["syntax.keyword"]);
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Default, Dim = true, Underline = true, Strikethrough = true }, scheme.Styles["syntax.source.c++"]);
        Assert.Equal([(4, blue), (15, ThemeColor.Rgb(255, 255, 255))], scheme.AnsiColors.OrderBy(color => color.Key).Select(color => (color.Key, color.Value)));
    }

    /**
    * <summary>
    * A token's name may be one key in quotes, dotted without them, or a table's header; a
    * style's key and a token that ends in the same word are told apart.
    * </summary>
    */
    [Fact]
    public void NamesMayBeWrittenAsTomlAllows()
    {
        Write("dotted", """
            [ui]
            text.error = { fg = "red" }

            [ui.statusbar]
            fg = "blue"
            mode = { bold = true }

            [syntax]
            markup.bold = { bold = true }
            markup.italic.bold = true
            """);

        Colorscheme scheme = _catalog.Load("dotted");

        Assert.Empty(scheme.Problems);
        Assert.Equal(["statusbar", "statusbar.mode", "syntax.markup.bold", "syntax.markup.italic", "text.error"], scheme.Styles.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Blue }, scheme.Styles["statusbar"]);
        Assert.Equal(new ThemeStyle { Bold = true }, scheme.Styles["syntax.markup.italic"]);
    }

    /**
    * <summary>
    * A scheme lays its palette and styles over those it extends: a palette color it changes
    * changes wherever the scheme extended uses it, and a token it styles is styled anew.
    * </summary>
    */
    [Fact]
    public void ExtendingASchemeLaysOneOverTheOther()
    {
        Write("base", """
            [palette]
            paper = "black"
            ink = "white"

            [ui]
            "editor" = { fg = "ink", bg = "paper" }
            "tabs" = { fg = "ink", bold = true }

            [ansi]
            red = "ink"
            """);
        Write("child", """
            [meta]
            extends = "base"

            [palette]
            paper = "color17"

            [ui]
            "tabs" = { bg = "paper" }
            """);

        Colorscheme scheme = _catalog.Load("child");

        Assert.Empty(scheme.Problems);
        Assert.Equal("child", scheme.Title);
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.White, Background = ThemeColor.Indexed(17) }, scheme.Styles["editor"]);
        Assert.Equal(new ThemeStyle { Background = ThemeColor.Indexed(17) }, scheme.Styles["tabs"]);
        Assert.Equal(ThemeColor.White, scheme.AnsiColors[1]);
        Assert.Equal([FileOf("child"), FileOf("base")], scheme.Files);
    }

    /**
    * <summary>
    * A user's scheme takes the place of the bundled one of its name, and can extend it; the
    * files that would replace a bundled scheme extended are among those to watch.
    * </summary>
    */
    [Fact]
    public void AUsersSchemeReplacesTheBundledOneOfItsName()
    {
        Colorscheme bundled = _catalog.Load("default-dark");
        Assert.True(bundled.IsBundled);
        Assert.Equal([FileOf("default-dark")], bundled.Files);

        Write("default-dark", "[meta]\nextends = \"default-dark\"\n[palette]\nbg = \"#000000\"\n");
        Write("mine", "[meta]\nextends = \"high-contrast\"\n");

        Colorscheme replaced = _catalog.Load("default-dark");
        Assert.Empty(replaced.Problems);
        Assert.False(replaced.IsBundled);
        Assert.Equal(ThemeColor.Rgb(0, 0, 0), replaced.Styles["editor"].Background);
        Assert.Equal(bundled.Styles["editor"].Foreground, replaced.Styles["editor"].Foreground);

        Assert.Equal([FileOf("mine"), FileOf("high-contrast"), FileOf("default-dark")], _catalog.Load("mine").Files);
        Assert.Equal(["default", "default-dark", "default-light", "high-contrast", "mine"], _catalog.GetNames());
    }

    /**
    * <summary>
    * The default is no scheme, whatever file has its name, and extending it is extending none.
    * </summary>
    */
    [Fact]
    public void TheDefaultIsNoScheme()
    {
        Write("default", "[ui]\n\"editor\" = { bg = \"red\" }\n");
        Write("plain", "[meta]\nextends = \"default\"\n[ui]\n\"editor\" = { bg = \"blue\" }\n");

        Colorscheme scheme = _catalog.Load("default");

        Assert.True(scheme.IsUsable);
        Assert.Empty(scheme.Styles);
        Assert.Empty(scheme.Files);
        Assert.Equal(["editor"], _catalog.Load("plain").Styles.Keys);
        Assert.Equal(["default", "default-dark", "default-light", "high-contrast", "plain"], _catalog.GetNames());
    }

    /**
    * <summary>
    * Each mistake is described with its line and what may have been meant, and the rest of
    * the file applies.
    * </summary>
    */
    [Fact]
    public void MistakesAreDescribedAndTheRestApplies()
    {
        Write("wrong", """
            [meta]
            nmae = "Wrong"
            [palette]
            paper = 17
            grass = "#00ff00"
            [ui]
            "statusbra" = { fg = "red" }
            "editor" = { fg = "grass", bg = "pape", blod = true, bold = "yes" }
            "Tabs!" = { fg = "red" }
            "menu" = "red"
            [syntax]
            "keywrod" = { fg = "grass" }
            [ansi]
            orange = "red"
            [colours]
            x = 1
            """);

        Colorscheme scheme = _catalog.Load("wrong");

        Assert.True(scheme.IsUsable);
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Rgb(0, 255, 0) }, scheme.Styles["editor"]);
        Assert.Equal(
            [
                "warning: ~/config/colorschemes/wrong.toml line 2: [meta] has no key nmae; did you mean name?",
                "error: ~/config/colorschemes/wrong.toml line 4: The palette's paper must be a color in quotes, such as \"#61afef\", \"color75\", or \"bright-blue\", not 17; it was ignored.",
                "warning: ~/config/colorschemes/wrong.toml line 7: There is no theme token statusbra; did you mean statusbar?",
                "warning: ~/config/colorschemes/wrong.toml line 8: A style has no key blod; did you mean bold?",
                "error: ~/config/colorschemes/wrong.toml line 8: editor's bold must be true or false, not \"yes\"; it was ignored.",
                "error: ~/config/colorschemes/wrong.toml line 9: 'Tabs!' is not a theme token's name, such as statusbar.mode; it was ignored.",
                "error: ~/config/colorschemes/wrong.toml line 10: The style of menu must be a table, such as { fg = \"blue\", bold = true }, not \"red\"; it was ignored.",
                "warning: ~/config/colorschemes/wrong.toml line 12: No scope starts with keywrod; did you mean keyword?",
                "warning: ~/config/colorschemes/wrong.toml line 14: [ansi] has no color orange; its colors are black, red, green, yellow, blue, magenta, cyan, and white, and the same with bright- before them.",
                "warning: ~/config/colorschemes/wrong.toml line 15: A colorscheme has no table colours; its tables are [meta], [palette], [ui], [syntax], and [ansi].",
                "error: ~/config/colorschemes/wrong.toml line 8: \"pape\" is not a color: use a name from [palette], a terminal color such as \"red\" or \"color208\", or an exact one such as \"#61afef\". It was ignored.",
            ],
            scheme.Problems.Select(problem => problem.ToString()));
    }

    /**
    * <summary>
    * A scheme that is not there, that is not valid TOML, or that extends one that is not
    * there or itself cannot be used, and says why.
    * </summary>
    * <param name="name">The scheme loaded.</param>
    * <param name="problem">What is said, or its start.</param>
    */
    [Theory]
    [InlineData("nothing-like-it", "error: workbench.colorscheme: There is no colorscheme \"nothing-like-it\": it is not bundled, and ~/config/colorschemes has no nothing-like-it.toml.")]
    [InlineData("defualt-dark", "error: workbench.colorscheme: There is no colorscheme \"defualt-dark\"; did you mean \"default-dark\"?")]
    [InlineData("../outside", "error: workbench.colorscheme: There is no colorscheme \"../outside\"")]
    [InlineData("broken", "error: ~/config/colorschemes/broken.toml line 1, column ")]
    [InlineData("orphan", "error: ~/config/colorschemes/orphan.toml line 2: There is no colorscheme \"default-drak\"; did you mean \"default-dark\"?")]
    [InlineData("self", "error: ~/config/colorschemes/self.toml line 2: Extending self leads back to it")]
    [InlineData("one", "error: ~/config/colorschemes/two.toml line 2: Extending one leads back to it")]
    [InlineData("folder", "error: ~/config/colorschemes/folder.toml: The file cannot be read: ")]
    public void ASchemeThatCannotBeUsedSaysWhy(string name, string problem)
    {
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(_home, "config")).FullName, "outside.toml"), "[ui]\n");
        Write("broken", "[ui\n");
        Write("orphan", "[meta]\nextends = \"default-drak\"\n");
        Write("self", "[meta]\nextends = \"self\"\n");
        Write("one", "[meta]\nextends = \"two\"\n");
        Write("two", "[meta]\nextends = \"one\"\n");
        Directory.CreateDirectory(FileOf("folder"));

        Colorscheme scheme = _catalog.Load(name);

        Assert.False(scheme.IsUsable);
        Assert.Empty(scheme.Styles);
        Assert.StartsWith(problem, scheme.Problems[0].ToString(), StringComparison.Ordinal);
        Assert.Equal(NotificationSeverity.Error, scheme.Problems[0].Severity);
    }

    /**
    * <summary>
    * Writes a user's scheme.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileOf(name))!);
        File.WriteAllText(FileOf(name), text);
    }

    /**
    * <summary>
    * A user's scheme's file.
    * </summary>
    * <param name="name">The scheme.</param>
    * <returns>The file.</returns>
    */
    private string FileOf(string name)
    {
        return Path.Combine(_home, "config", ColorschemeCatalog.FolderName, name + ColorschemeCatalog.Extension);
    }
}
