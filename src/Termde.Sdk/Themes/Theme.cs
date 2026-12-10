/**
* Theme.cs
* Author: Eric Hooks, 2026
* Purpose: A theme: how each token looks. A token's style is laid over the style of the token
* it inherits from, down to the terminal's defaults, so the resolved style of every token is
* complete; themes never change, so any thread may read one.
*/

using System.Collections.Concurrent;
using System.Collections.Frozen;

namespace Termde.Sdk.Themes;

/**
* <summary>
* A theme: a name and the style it gives tokens, each over the token it inherits from. A
* token the theme does not set, or does not know, looks like the token it inherits from.
* </summary>
*/
public sealed class Theme
{
    /** <summary>The resolved styles found so far.</summary> */
    private readonly ConcurrentDictionary<string, ThemeStyle> _resolved = new(StringComparer.Ordinal);

    /**
    * <summary>
    * Creates a theme.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="styles">The style of each token it sets, over the token it inherits from.</param>
    */
    public Theme(string name, IReadOnlyDictionary<string, ThemeStyle> styles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(styles);
        Name = name;
        Styles = styles.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /** <summary>The theme's name.</summary> */
    public string Name { get; }

    /** <summary>The style of each token the theme sets, over the token it inherits from.</summary> */
    public IReadOnlyDictionary<string, ThemeStyle> Styles { get; }

    /**
    * <summary>
    * Resolves a token: its style over each token it inherits from, so what neither the token
    * nor those set is the terminal's default. The empty token is the terminal's defaults.
    * </summary>
    * <param name="token">The token, such as "statusbar.pending-keys".</param>
    * <returns>The style.</returns>
    */
    public ThemeStyle Resolve(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (token.Length == 0)
        {
            return ThemeStyle.Empty;
        }

        if (_resolved.TryGetValue(token, out ThemeStyle? resolved))
        {
            return resolved;
        }

        ThemeStyle own = Styles.GetValueOrDefault(token) ?? ThemeStyle.Empty;
        return _resolved.GetOrAdd(token, own.Over(Resolve(ThemeToken.ParentOf(token))));
    }

    /**
    * <summary>
    * Resolves text drawn over an area: the text's token over the area's, so text keeps the
    * area's background and whatever else its token leaves unset.
    * </summary>
    * <param name="token">The text's token, such as "text.error".</param>
    * <param name="area">The area's token, such as "statusbar".</param>
    * <returns>The style.</returns>
    */
    public ThemeStyle Resolve(string token, string area)
    {
        return Resolve(token).Over(Resolve(area));
    }

    /**
    * <summary>
    * Resolves text drawn over a layer that is itself over an area, such as selected text
    * (<c>editor.selection</c>) on the current line (<c>editor.current-line</c>) in an editor:
    * the text's token over the layer's over the area's.
    * </summary>
    * <param name="token">The text's token.</param>
    * <param name="layer">The layer's token; empty for none.</param>
    * <param name="area">The area's token.</param>
    * <returns>The style.</returns>
    */
    public ThemeStyle Resolve(string token, string layer, string area)
    {
        return Resolve(token).Over(Resolve(layer)).Over(Resolve(area));
    }

    /** <inheritdoc/> */
    public override string ToString()
    {
        return Name;
    }
}

/**
* <summary>
* The theme in use and the tokens it can set.
* </summary>
*/
public interface IThemeService
{
    /** <summary>The theme in use.</summary> */
    Theme Current { get; }

    /** <summary>Every token defined, by name.</summary> */
    IReadOnlyList<ThemeToken> Tokens { get; }
}

/**
* <summary>
* Published when the theme in use changes.
* </summary>
* <param name="Theme">The new theme.</param>
*/
public sealed record ThemeChanged(Theme Theme);
