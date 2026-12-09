/**
* ThemeModelTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the theme model: colors as themes write them, styles laid over one
* another, token names and the tokens they inherit from, and themes resolving tokens through
* their parents and text over areas.
*/

using Termde.Sdk.Themes;

namespace Termde.Core.Tests.Themes;

/**
* <summary>
* Tests for <see cref="ThemeColor"/>, <see cref="ThemeStyle"/>, <see cref="ThemeToken"/>, and <see cref="Theme"/>.
* </summary>
*/
public sealed class ThemeModelTests
{
    /**
    * <summary>
    * Colors are read as themes write them, in any case, and written back the same way.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="written">How the color is written back.</param>
    */
    [Theory]
    [InlineData("default", "default")]
    [InlineData("red", "red")]
    [InlineData("Bright-Black", "bright-black")]
    [InlineData("bright-white", "bright-white")]
    [InlineData("color3", "yellow")]
    [InlineData("color208", "color208")]
    [InlineData("#1B1E28", "#1b1e28")]
    [InlineData(" #000000 ", "#000000")]
    public void ColorsAreReadAndWritten(string text, string written)
    {
        Assert.True(ThemeColor.TryParse(text, out ThemeColor color));
        Assert.Equal(written, color.ToString());
        Assert.True(ThemeColor.TryParse(written, out ThemeColor again));
        Assert.Equal(color, again);
    }

    /**
    * <summary>
    * Text that is not a color is refused.
    * </summary>
    * <param name="text">The text.</param>
    */
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("grey")]
    [InlineData("color256")]
    [InlineData("color")]
    [InlineData("color-1")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    public void NonColorsAreRefused(string? text)
    {
        Assert.False(ThemeColor.TryParse(text, out _));
    }

    /**
    * <summary>
    * Colors keep their kind and parts.
    * </summary>
    */
    [Fact]
    public void ColorsHaveKindsAndParts()
    {
        ThemeColor exact = ThemeColor.Rgb(0x1b, 0x1e, 0x28);

        Assert.Equal((ThemeColorKind.Rgb, (byte)0x1b, (byte)0x1e, (byte)0x28), (exact.Kind, exact.R, exact.G, exact.B));
        Assert.Equal((ThemeColorKind.Indexed, 8), (ThemeColor.BrightBlack.Kind, ThemeColor.BrightBlack.Value));
        Assert.Equal(ThemeColorKind.Default, default(ThemeColor).Kind);
        Assert.Equal(ThemeColor.Default, default);
        Assert.Throws<ArgumentOutOfRangeException>(() => ThemeColor.Indexed(256));
    }

    /**
    * <summary>
    * A style laid over another keeps what it sets and takes the rest from below, including
    * attributes it turns off.
    * </summary>
    */
    [Fact]
    public void StylesLayOverOneAnother()
    {
        ThemeStyle below = new() { Foreground = ThemeColor.White, Background = ThemeColor.Blue, Bold = true, Reverse = true };
        ThemeStyle above = new() { Foreground = ThemeColor.Red, Bold = false, Italic = true };

        ThemeStyle combined = above.Over(below);

        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Red, Background = ThemeColor.Blue, Bold = false, Italic = true, Reverse = true }, combined);
        Assert.Equal("fg=red bg=blue no-bold italic reverse", combined.ToString());
        Assert.Equal("none", ThemeStyle.Empty.ToString());
        Assert.True(new ThemeStyle().IsEmpty);
        Assert.Equal(below, ThemeStyle.Empty.Over(below));
    }

    /**
    * <summary>
    * Token names are lowercase words in parts, and each inherits from the name it extends.
    * </summary>
    */
    [Fact]
    public void TokensInheritFromTheNameTheyExtend()
    {
        ThemeToken token = new("statusbar.pending-keys", "Keys.", new ThemeStyle { Bold = true });

        Assert.Equal("statusbar", token.Parent);
        Assert.Equal(string.Empty, ThemeToken.ParentOf("statusbar"));
        Assert.Equal("a.b", ThemeToken.ParentOf("a.b.c"));
        Assert.True(ThemeToken.IsValidName("editor"));
        Assert.True(ThemeToken.IsValidName("tabs.active-modified2"));
        Assert.False(ThemeToken.IsValidName("Editor"));
        Assert.False(ThemeToken.IsValidName("editor."));
        Assert.False(ThemeToken.IsValidName("editor..title"));
        Assert.False(ThemeToken.IsValidName(""));
        Assert.Throws<ArgumentException>(() => new ThemeToken("status_bar", "Bad.", ThemeStyle.Empty));
        Assert.Equal("statusbar.pending-keys", token.ToString());
    }

    /**
    * <summary>
    * A theme resolves a token over every token it inherits from, and tokens it does not set
    * or know look like their parents.
    * </summary>
    */
    [Fact]
    public void ThemesResolveThroughParents()
    {
        Theme theme = new("test", new Dictionary<string, ThemeStyle>
        {
            ["statusbar"] = new() { Foreground = ThemeColor.Black, Background = ThemeColor.Cyan },
            ["statusbar.mode"] = new() { Bold = true },
            ["statusbar.mode.insert"] = new() { Background = ThemeColor.Green },
        });

        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Black, Background = ThemeColor.Green, Bold = true }, theme.Resolve("statusbar.mode.insert"));
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Black, Background = ThemeColor.Cyan, Bold = true }, theme.Resolve("statusbar.mode.normal"));
        Assert.Equal(theme.Resolve("statusbar"), theme.Resolve("statusbar.plugin.unknown"));
        Assert.Equal(ThemeStyle.Empty, theme.Resolve("editor"));
        Assert.Equal(ThemeStyle.Empty, theme.Resolve(string.Empty));
        Assert.Same(theme.Resolve("statusbar.mode.insert"), theme.Resolve("statusbar.mode.insert"));
        Assert.Equal("test", theme.ToString());
    }

    /**
    * <summary>
    * Text drawn over an area keeps the area's background and what else its token leaves unset.
    * </summary>
    */
    [Fact]
    public void TextKeepsTheAreasBackground()
    {
        Theme theme = new("test", new Dictionary<string, ThemeStyle>
        {
            ["notification"] = new() { Foreground = ThemeColor.White, Background = ThemeColor.Blue },
            ["text.error"] = new() { Foreground = ThemeColor.Red, Bold = true },
        });

        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Red, Background = ThemeColor.Blue, Bold = true }, theme.Resolve("text.error", "notification"));
        Assert.Equal(theme.Resolve("notification"), theme.Resolve(string.Empty, "notification"));
    }
}
