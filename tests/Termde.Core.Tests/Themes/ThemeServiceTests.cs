/**
* ThemeServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the theme service: the default theme made of the tokens' default
* styles, the checks on the tokens features define, themes made over the default, and the
* announcement of a new theme.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Events;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Themes;

/**
* <summary>
* Tests for <see cref="ThemeService"/> and <see cref="WorkbenchThemeTokens"/>.
* </summary>
*/
public sealed class ThemeServiceTests
{
    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /**
    * <summary>
    * The default theme gives each token its default style, and the tokens are listed by name.
    * </summary>
    */
    [Fact]
    public void TheDefaultThemeIsTheTokensDefaults()
    {
        ThemeService themes = new([new Tokens(Token("b", new() { Bold = true }), Token("a", new() { Foreground = ThemeColor.Red }), Token("a.c", new() { Italic = true }))], _events);

        Assert.Equal(["a", "a.c", "b"], themes.Tokens.Select(token => token.Name));
        Assert.Same(themes.Default, themes.Current);
        Assert.Equal(ThemeService.DefaultThemeName, themes.Current.Name);
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Red, Italic = true }, themes.Current.Resolve("a.c"));
    }

    /**
    * <summary>
    * A token defined twice, or one that inherits from a token that is not defined, is a
    * mistake in the feature that defines it, found when termde starts.
    * </summary>
    */
    [Fact]
    public void TokensAreChecked()
    {
        InvalidOperationException twice = Assert.Throws<InvalidOperationException>(() => new ThemeService([new Tokens(Token("a")), new Tokens(Token("a"))], _events));
        InvalidOperationException orphan = Assert.Throws<InvalidOperationException>(() => new ThemeService([new Tokens(Token("a"), Token("b.c"))], _events));

        Assert.Equal("The theme token a is defined twice.", twice.Message);
        Assert.Equal("The theme token b.c inherits from b, which is not defined.", orphan.Message);
    }

    /**
    * <summary>
    * A theme made over the default replaces the styles of the tokens it sets, and the tokens
    * it does not set inherit from its styles.
    * </summary>
    */
    [Fact]
    public void ThemesAreMadeOverTheDefault()
    {
        ThemeService themes = new([new Tokens(Token("a", new() { Foreground = ThemeColor.Red, Bold = true }), Token("a.b"), Token("c", new() { Italic = true }))], _events);

        Theme theme = themes.CreateTheme("blue", new Dictionary<string, ThemeStyle> { ["a"] = new() { Foreground = ThemeColor.Blue } });

        Assert.Equal("blue", theme.Name);
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Blue }, theme.Resolve("a.b"));
        Assert.Equal(new ThemeStyle { Italic = true }, theme.Resolve("c"));
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Red, Bold = true }, themes.Default.Resolve("a.b"));
    }

    /**
    * <summary>
    * Applying a theme puts it in use and announces it once.
    * </summary>
    */
    [Fact]
    public void ApplyingAThemeAnnouncesIt()
    {
        ThemeService themes = new([new Tokens(Token("a"))], _events);
        List<Theme> announced = [];
        using IDisposable subscription = _events.Subscribe<ThemeChanged>(changed => announced.Add(changed.Theme));
        Theme theme = themes.CreateTheme("other", new Dictionary<string, ThemeStyle>());

        themes.Apply(theme);
        themes.Apply(theme);
        themes.Apply(themes.Default);

        Assert.Same(themes.Default, themes.Current);
        Assert.Equal([theme, themes.Default], announced);
    }

    /**
    * <summary>
    * The workbench's tokens are those <see cref="StyleTokens"/> names, each with its parent,
    * and the default theme draws them in the terminal's own colors: palette colors 0 to 15
    * or its defaults, never exact colors, so it matches the user's terminal theme.
    * </summary>
    */
    [Fact]
    public void TheWorkbenchTokensUseTheTerminalsColors()
    {
        ThemeService themes = new([new WorkbenchThemeTokens()], _events);
        string[] named = [.. typeof(StyleTokens).GetFields().Select(field => (string)field.GetValue(null)!).Where(token => token.Length > 0).Order(StringComparer.Ordinal)];

        Assert.Equal(named, themes.Tokens.Select(token => token.Name));
        Assert.All(themes.Tokens, token =>
        {
            ThemeStyle style = themes.Default.Resolve(token.Name);
            Assert.All(new[] { style.Foreground, style.Background }, color => Assert.True(color is null || color.Value.Kind == ThemeColorKind.Default || (color.Value.Kind == ThemeColorKind.Indexed && color.Value.Value < 16), $"{token.Name}: {style}"));
        });
        Assert.Equal(new ThemeStyle { Reverse = true, Bold = true }, themes.Default.Resolve(StyleTokens.StatusBarPendingKeys));
        Assert.Equal(new ThemeStyle { Foreground = ThemeColor.Red, Reverse = true }, themes.Default.Resolve(StyleTokens.Error, StyleTokens.StatusBar));
    }

    /**
    * <summary>
    * Defines a token for a test.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="style">Its default style; none when null.</param>
    * <returns>The token.</returns>
    */
    private static ThemeToken Token(string name, ThemeStyle? style = null)
    {
        return new ThemeToken(name, "A test token.", style ?? ThemeStyle.Empty);
    }

    /**
    * <summary>
    * Contributes the tokens it is given.
    * </summary>
    * <param name="tokens">The tokens.</param>
    */
    private sealed class Tokens(params ThemeToken[] tokens) : IThemeTokenContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<ThemeToken> GetTokens()
        {
            return tokens;
        }
    }
}
