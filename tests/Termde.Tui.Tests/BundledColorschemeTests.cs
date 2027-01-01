/**
* BundledColorschemeTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests that the bundled colorschemes can be read: what is drawn over what keeps
* enough contrast in exact colors and as they are brought down to 256 and 16, selections
* differ from what is around them, and no part of the window is left in the terminal's colors.
*/

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Spectre.Console;
using Spectre.Tui;
using Termde.Core.Configuration;
using Termde.Core.Events;
using Termde.Core.Explorer;
using Termde.Core.Syntax;
using Termde.Core.Themes;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Core.Workspaces;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;
using Termde.Tui.Rendering;
using Termde.Tui.Terminal;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for the bundled colorschemes, as the terminal frontend draws them.
* </summary>
*/
public sealed partial class BundledColorschemeTests
{
    /** <summary>Every token of termde's own.</summary> */
    private static readonly ThemeService Themes = new(
        [new WorkbenchThemeTokens(), new ExplorerThemeTokens(), new WorkspaceThemeTokens(), new SyntaxThemeTokens(), new VersionControlThemeTokens()],
        new EventBus(NullLogger<EventBus>.Instance));

    /** <summary>The colors converted so far, as drawing a frame for each is slow.</summary> */
    private static readonly ConcurrentDictionary<(Rgb Exact, ColorSystem Colors), Rgb> Converted = new();

    /** <summary>The styles of text, which any area may show.</summary> */
    private static readonly string[] Text = [StyleTokens.Default, StyleTokens.Heading, StyleTokens.Muted, StyleTokens.Keys, StyleTokens.Error, StyleTokens.Warning];

    /** <summary>What marks something selected, and what it is drawn over.</summary> */
    private static readonly (string Token, string Area)[] Selections =
    [
        (StyleTokens.EditorSelection, StyleTokens.Editor),
        (StyleTokens.EditorFindMatch, StyleTokens.Editor),
        (StyleTokens.TabsActive, StyleTokens.Tabs),
        (StyleTokens.MenuSelected, StyleTokens.Menu),
        (StyleTokens.DialogSelected, StyleTokens.Dialog),
        (StyleTokens.TreeSelected, StyleTokens.SidePanel),
        (StyleTokens.IconBarSelected, StyleTokens.IconBar),
        (StyleTokens.FindToggle, StyleTokens.Find),
        (StyleTokens.StatusBarMode, StyleTokens.StatusBar),
    ];

    /**
    * <summary>
    * The bundled schemes, by each color system, with the least contrast of their text in it
    * (WCAG's 4.5 for text, 7 for high contrast; less where colors are few), and of borders,
    * and of what is dimmed on purpose.
    * </summary>
    * <returns>The cases.</returns>
    */
    public static TheoryData<string, ColorSystem, double, double> Cases()
    {
        TheoryData<string, ColorSystem, double, double> cases = [];
        foreach (string name in ColorschemeCatalog.BundledNames)
        {
            bool isHigh = name == "high-contrast";
            cases.Add(name, ColorSystem.TrueColor, isHigh ? 7 : 4.5, isHigh ? 6 : 3);
            cases.Add(name, ColorSystem.EightBit, isHigh ? 5.5 : 3.8, isHigh ? 4.5 : 2.9);
            cases.Add(name, ColorSystem.Standard, 2, 2);
        }

        return cases;
    }

    /**
    * <summary>
    * The schemes, by name.
    * </summary>
    * <returns>The names.</returns>
    */
    public static TheoryData<string> Names()
    {
        return [.. ColorschemeCatalog.BundledNames];
    }

    /**
    * <summary>
    * Every token has colors of the scheme's own, and what is drawn over what can be read.
    * </summary>
    * <param name="name">The scheme.</param>
    * <param name="colors">The colors the terminal shows.</param>
    * <param name="text">The least contrast of text.</param>
    * <param name="faint">The least contrast of borders and of what is dimmed on purpose.</param>
    */
    [Theory]
    [MemberData(nameof(Cases))]
    public void TextCanBeRead(string name, ColorSystem colors, double text, double faint)
    {
        Theme theme = Load(name);
        List<string> unreadable = [];
        foreach ((string token, string layer, string area) in Combinations())
        {
            Rgb foreground = Shown(theme.Resolve(token, layer, area).Foreground, colors);
            Rgb background = Shown(theme.Resolve(token, layer, area).Background, colors);
            bool isFaint = token is StyleTokens.Border or StyleTokens.BorderFocused or StyleTokens.DialogBorder or StyleTokens.MenuDisabled or "explorer.ignored" or "explorer.folder";
            double contrast = Contrast(foreground, background);
            if (contrast < (isFaint ? faint : text))
            {
                unreadable.Add(string.Create(CultureInfo.InvariantCulture, $"{token} on {layer} on {area}: {contrast:0.0} ({foreground} on {background})"));
            }
        }

        Assert.Empty(unreadable);
        foreach ((string token, string area) in Selections)
        {
            Assert.NotEqual(Shown(theme.Resolve(area).Background, colors), Shown(theme.Resolve(token, area).Background, colors));
        }
    }

    /**
    * <summary>
    * No area is left in the terminal's own colors, which a light scheme on a dark terminal
    * would show as holes, and the schemes have no mistakes.
    * </summary>
    * <param name="name">The scheme.</param>
    */
    [Theory]
    [MemberData(nameof(Names))]
    public void EveryAreaHasColors(string name)
    {
        Theme theme = Load(name);
        string[] areas =
        [
            StyleTokens.Editor, StyleTokens.Tabs, StyleTokens.Find, StyleTokens.MenuBar, StyleTokens.Menu, StyleTokens.Dialog, StyleTokens.IconBar,
            StyleTokens.SidePanel, StyleTokens.BottomPanel, StyleTokens.CommandLine, StyleTokens.StatusBar, StyleTokens.Notification,
        ];

        Assert.All(areas, area => Assert.Equal(ThemeColorKind.Rgb, theme.Resolve(area).Background?.Kind));
        Assert.All(areas, area => Assert.Equal(ThemeColorKind.Rgb, theme.Resolve(area).Foreground?.Kind));
        Assert.All(theme.Styles, style => Assert.NotEqual(true, style.Value.Reverse));

        // A color of the default theme's would be the terminal's, not one chosen to go with the others
        Assert.DoesNotContain(theme.Styles, style => style.Value.Foreground is { Kind: not ThemeColorKind.Rgb } || style.Value.Background is { Kind: not ThemeColorKind.Rgb });
        Assert.Equal(Enumerable.Range(0, 16), theme.AnsiColors.Keys.Order());
    }

    /**
    * <summary>
    * What is drawn over what: a token, over a layer or none, over an area.
    * </summary>
    * <returns>The combinations the workbench draws.</returns>
    */
    private static IEnumerable<(string Token, string Layer, string Area)> Combinations()
    {
        const string None = StyleTokens.Default;
        string[] code = [.. Themes.Tokens.Select(token => token.Name).Where(name => name.StartsWith("syntax", StringComparison.Ordinal))];
        return
        [
            .. Over([.. Text, .. code, StyleTokens.EditorControlCharacter, StyleTokens.EditorBracketMatch, StyleTokens.EditorSelection, StyleTokens.EditorFindMatch], [None, StyleTokens.EditorCurrentLine], StyleTokens.Editor),
            .. Over([.. Themes.Tokens.Select(token => token.Name).Where(name => name.StartsWith("diff", StringComparison.Ordinal)), StyleTokens.EditorLineNumber], [None], StyleTokens.Editor),
            .. Over([StyleTokens.EditorLineNumber, StyleTokens.EditorLineNumberCurrent], [StyleTokens.EditorGutter], StyleTokens.Editor),
            .. Over([None, StyleTokens.TabsModified, StyleTokens.TabsDiskChanged], [StyleTokens.Tabs, StyleTokens.TabsActive], StyleTokens.Editor),
            .. Over([None, StyleTokens.Muted, StyleTokens.Error, StyleTokens.Border], [None], StyleTokens.Find),
            .. Over([None, StyleTokens.Muted, StyleTokens.EditorSelection], [None], StyleTokens.FindField),
            .. Over([None, StyleTokens.FindSelected], [None, StyleTokens.FindToggle], StyleTokens.Find),
            .. Over([None, StyleTokens.MenuBarMnemonic], [None], StyleTokens.MenuBar),
            .. Over([None, StyleTokens.MenuKeys, StyleTokens.MenuDisabled], [None, StyleTokens.MenuSelected], StyleTokens.Menu),
            .. Over([StyleTokens.Border], [None], StyleTokens.Menu),
            .. Over([None, StyleTokens.DialogMatch, StyleTokens.Muted, StyleTokens.Keys], [None, StyleTokens.DialogSelected], StyleTokens.Dialog),
            .. Over([.. Text, StyleTokens.DialogBorder, StyleTokens.EditorSelection], [None], StyleTokens.Dialog),
            .. Over([StyleTokens.IconBarItem, StyleTokens.IconBarItemActive, StyleTokens.Border, StyleTokens.BorderFocused], [None], StyleTokens.IconBar),
            .. Over([StyleTokens.IconBarSelected], [StyleTokens.IconBarItem, StyleTokens.IconBarItemActive], StyleTokens.IconBar),
            .. Over([.. Text, StyleTokens.SidePanelTitle, StyleTokens.Border, StyleTokens.BorderFocused], [None], StyleTokens.SidePanel),
            .. Over([.. Text, StyleTokens.BottomPanelTitle, StyleTokens.Border, StyleTokens.BorderFocused], [None], StyleTokens.BottomPanel),
            .. Over([StyleTokens.Tree, "explorer", "explorer.folder", "explorer.ignored"], [None, StyleTokens.TreeSelected, StyleTokens.TreeSelectedInactive], StyleTokens.SidePanel),
            .. Over([.. Themes.Tokens.Select(token => token.Name).Where(name => name.StartsWith("statusbar", StringComparison.Ordinal)), StyleTokens.Error, StyleTokens.Warning], [None], StyleTokens.StatusBar),
            .. Over([None, StyleTokens.NotificationInfo, StyleTokens.NotificationWarning, StyleTokens.NotificationError], [None], StyleTokens.Notification),
            .. Over(Text, [None], StyleTokens.CommandLine),
        ];
    }

    /**
    * <summary>
    * Every one of some tokens over every one of some layers over an area.
    * </summary>
    * <param name="tokens">The tokens.</param>
    * <param name="layers">The layers; an empty one for none.</param>
    * <param name="area">The area.</param>
    * <returns>The combinations.</returns>
    */
    private static IEnumerable<(string Token, string Layer, string Area)> Over(string[] tokens, string[] layers, string area)
    {
        return tokens.SelectMany(token => layers.Select(layer => (token, layer, area)));
    }

    /**
    * <summary>
    * Loads a bundled scheme, with no folder of the user's.
    * </summary>
    * <param name="name">The scheme.</param>
    * <returns>Its theme.</returns>
    */
    private static Theme Load(string name)
    {
        string nowhere = Path.Combine(Path.GetTempPath(), "termde-no-such-folder");
        Colorscheme scheme = new ColorschemeCatalog(nowhere, new ConfigurationFiles(Path.Combine(nowhere, "config.toml"), nowhere, nowhere), Themes).Load(name);
        Assert.Empty(scheme.Problems);
        Assert.True(scheme.IsUsable);
        Assert.True(scheme.IsBundled);
        return Themes.CreateTheme(name, scheme.Styles, scheme.AnsiColors);
    }

    /**
    * <summary>
    * The color a terminal shows for an exact one: a frame with one cell of that background is
    * drawn, so it is Spectre.Tui's own choice of the nearest color that is read back.
    * </summary>
    * <param name="color">The color.</param>
    * <param name="colors">The colors the terminal shows.</param>
    * <returns>What it shows, with the 16 colors as xterm's are.</returns>
    */
    private static Rgb Shown(ThemeColor? color, ColorSystem colors)
    {
        Assert.NotNull(color);
        Rgb exact = new(color.Value.R, color.Value.G, color.Value.B);
        if (colors == ColorSystem.TrueColor)
        {
            return exact;
        }

        return Converted.GetOrAdd((exact, colors), _ => Draw(color.Value, colors));
    }

    /**
    * <summary>
    * Draws a cell of a color on a terminal and reads what it was sent.
    * </summary>
    * <param name="color">The color.</param>
    * <param name="colors">The colors the terminal shows.</param>
    * <returns>What it shows.</returns>
    */
    private static Rgb Draw(ThemeColor color, ColorSystem colors)
    {
        FakeTerminalDevice device = new() { Size = new TerminalSize(4, 1) };
        TerminalSession session = new(device, NullLogger<TerminalSession>.Instance);
        session.Enter();
        Renderer renderer = new(new SessionTerminal(session, device, colors));
        renderer.NoTargetFps();
        renderer.Draw((context, _) => context.SetString(0, 0, "x", TuiTheme.ToStyle(new ThemeStyle { Background = color }), 4));
        Match sent = BackgroundPattern().Match(device.Output);
        Assert.True(sent.Success, device.Output);
        int number = sent.Groups["indexed"].Success ? int.Parse(sent.Groups["indexed"].Value, CultureInfo.InvariantCulture)
            : sent.Groups["bright"].Success ? int.Parse(sent.Groups["bright"].Value, CultureInfo.InvariantCulture) + 8
            : int.Parse(sent.Groups["dark"].Value, CultureInfo.InvariantCulture);
        Color shown = Color.FromInt32(number);
        return new Rgb(shown.R, shown.G, shown.B);
    }

    /**
    * <summary>
    * WCAG's contrast of two colors, from 1 for the same to 21 for black and white.
    * </summary>
    * <param name="first">One color.</param>
    * <param name="second">The other.</param>
    * <returns>The contrast.</returns>
    */
    private static double Contrast(Rgb first, Rgb second)
    {
        double one = Luminance(first);
        double other = Luminance(second);
        return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
    }

    /**
    * <summary>
    * WCAG's relative luminance of a color.
    * </summary>
    * <param name="color">The color.</param>
    * <returns>The luminance, from 0 to 1.</returns>
    */
    private static double Luminance(Rgb color)
    {
        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

        static double Linear(byte value)
        {
            double part = value / 255.0;
            return part <= 0.03928 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }
    }

    /**
    * <summary>
    * A background color as it is sent: one of 256, or one of 16.
    * </summary>
    * <returns>The pattern.</returns>
    */
    [GeneratedRegex(@"\x1b\[(?:[0-9;]*;)?(?:48;5;(?<indexed>\d+)|4(?<dark>[0-7])|10(?<bright>[0-7]))(?:;[0-9;]*)?m", RegexOptions.CultureInvariant)]
    private static partial Regex BackgroundPattern();

    /**
    * <summary>
    * A color's parts.
    * </summary>
    * <param name="R">Red.</param>
    * <param name="G">Green.</param>
    * <param name="B">Blue.</param>
    */
    private readonly record struct Rgb(byte R, byte G, byte B);
}
