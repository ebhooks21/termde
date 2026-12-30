/**
* ThemeService.cs
* Author: Eric Hooks, 2026
* Purpose: Keeps the theme tokens the features define and the theme in use: the default
* theme, made of each token's default style, until a colorscheme's is applied, which is
* announced so the workbench redraws.
*/

using System.Collections.Frozen;
using Termde.Sdk.Events;
using Termde.Sdk.Themes;

namespace Termde.Core.Themes;

/**
* <summary>
* The theme tokens and the theme in use. Apply themes on the editor loop; any thread may
* read <see cref="Current"/>.
* </summary>
*/
public sealed class ThemeService : IThemeService
{
    /** <summary>The default theme's name.</summary> */
    public const string DefaultThemeName = "default";

    /** <summary>Announces a new theme.</summary> */
    private readonly IEventBus _events;

    /** <summary>The theme in use.</summary> */
    private volatile Theme _current;

    /**
    * <summary>
    * Collects the tokens and starts with the default theme.
    * </summary>
    * <param name="contributors">The features' tokens.</param>
    * <param name="events">Where a new theme is announced.</param>
    * <exception cref="InvalidOperationException">Two tokens have one name, or a token inherits from one that is not defined.</exception>
    */
    public ThemeService(IEnumerable<IThemeTokenContributor> contributors, IEventBus events)
    {
        ArgumentNullException.ThrowIfNull(contributors);
        _events = events;
        Dictionary<string, ThemeToken> tokens = new(StringComparer.Ordinal);
        foreach (ThemeToken token in contributors.SelectMany(contributor => contributor.GetTokens()))
        {
            if (!tokens.TryAdd(token.Name, token))
            {
                throw new InvalidOperationException($"The theme token {token.Name} is defined twice.");
            }
        }

        foreach (ThemeToken token in tokens.Values.Where(token => token.Parent.Length > 0 && !tokens.ContainsKey(token.Parent)))
        {
            throw new InvalidOperationException($"The theme token {token.Name} inherits from {token.Parent}, which is not defined.");
        }

        Tokens = [.. tokens.Values.OrderBy(token => token.Name, StringComparer.Ordinal)];
        Default = new Theme(DefaultThemeName, tokens.Values.ToDictionary(token => token.Name, token => token.DefaultStyle, StringComparer.Ordinal));
        _current = Default;
    }

    /** <summary>The default theme: every token's default style, in the terminal's own colors.</summary> */
    public Theme Default { get; }

    /** <inheritdoc/> */
    public Theme Current => _current;

    /** <inheritdoc/> */
    public IReadOnlyList<ThemeToken> Tokens { get; }

    /**
    * <summary>
    * Makes a theme that sets some tokens and draws the others as the default theme does. A
    * token it sets replaces the default style of that token; tokens it does not set still
    * inherit from their parents, as set by it.
    * </summary>
    * <param name="name">The theme's name.</param>
    * <param name="styles">The style of each token it sets.</param>
    * <param name="ansiColors">The integrated terminal's colors it sets, by number; null for none.</param>
    * <returns>The theme.</returns>
    */
    public Theme CreateTheme(string name, IReadOnlyDictionary<string, ThemeStyle> styles, IReadOnlyDictionary<int, ThemeColor>? ansiColors = null)
    {
        ArgumentNullException.ThrowIfNull(styles);
        Dictionary<string, ThemeStyle> merged = new(Default.Styles, StringComparer.Ordinal);
        foreach ((string token, ThemeStyle style) in styles)
        {
            merged[token] = style;
        }

        return ansiColors is null ? new Theme(name, merged) : new Theme(name, merged) { AnsiColors = ansiColors.ToFrozenDictionary() };
    }

    /**
    * <summary>
    * Puts a theme in use and announces it (<see cref="ThemeChanged"/>).
    * </summary>
    * <param name="theme">The theme.</param>
    */
    public void Apply(Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (!ReferenceEquals(theme, _current))
        {
            _current = theme;
            _events.Publish(new ThemeChanged(theme));
        }
    }
}
