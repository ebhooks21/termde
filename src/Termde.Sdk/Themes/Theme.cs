/**
* Theme.cs
* Author: Eric Hooks, 2026
* Purpose: A theme: how each token looks. A token's style is laid over the style of the token
* it inherits from, down to the terminal's defaults, so the resolved style of every token is
* complete; one drawn over another takes the parents they share from the one below; themes
* never change, so any thread may read one.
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
    * The 16 colors programs in the integrated terminal are shown in, by number (0 black to 15
    * bright white), where the theme sets them; the others are the terminal's own.
    * </summary>
    */
    public IReadOnlyDictionary<int, ThemeColor> AnsiColors { get; init; } = FrozenDictionary<int, ThemeColor>.Empty;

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
    * area's background and whatever else its token leaves unset. What the token would inherit
    * from the area's token, or from a parent both have, comes from the area.
    * </summary>
    * <param name="token">The text's token, such as "text.error".</param>
    * <param name="area">The area's token, such as "statusbar".</param>
    * <returns>The style.</returns>
    */
    public ThemeStyle Resolve(string token, string area)
    {
        return Resolve(token, string.Empty, area);
    }

    /**
    * <summary>
    * Resolves text drawn over a layer that is itself over an area, such as selected text
    * (<c>editor.selection</c>) on the current line (<c>editor.current-line</c>) in an editor:
    * the text's token over the layer's over the area's. Each brings only the parents it does
    * not share with what is below it: a mark over the active tab (<c>tabs.modified</c> over
    * <c>tabs.active</c>) takes what <c>tabs</c> sets from the active tab, where the tab's own
    * style wins.
    * </summary>
    * <param name="token">The text's token.</param>
    * <param name="layer">The layer's token; empty for none.</param>
    * <param name="area">The area's token.</param>
    * <returns>The style.</returns>
    */
    public ThemeStyle Resolve(string token, string layer, string area)
    {
        return Resolve(string.Empty, token, layer, area);
    }

    /**
    * <summary>
    * Resolves text with a mark laid over it, such as the underline of an error
    * (<c>editor.diagnostic.error</c>) under highlighted text: the mark's token over the text's
    * over the layer's over the area's.
    * </summary>
    * <param name="mark">The mark's token; empty for none.</param>
    * <param name="token">The text's token.</param>
    * <param name="layer">The layer's token; empty for none.</param>
    * <param name="area">The area's token.</param>
    * <returns>The style.</returns>
    */
    public ThemeStyle Resolve(string mark, string token, string layer, string area)
    {
        ArgumentNullException.ThrowIfNull(mark);
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(area);
        return ResolveAbove(mark, token, layer, area).Over(ResolveAbove(token, layer, area)).Over(ResolveAbove(layer, area)).Over(Resolve(area));
    }

    /**
    * <summary>
    * Resolves a token up to the first token it shares with what it is drawn over: its style
    * over each parent's, without those the tokens below bring.
    * </summary>
    * <param name="token">The token.</param>
    * <param name="below">The tokens below it; empty ones are none.</param>
    * <returns>What it adds to the tokens below.</returns>
    */
    private ThemeStyle ResolveAbove(string token, params ReadOnlySpan<string> below)
    {
        ThemeStyle style = ThemeStyle.Empty;
        for (string part = token; part.Length > 0; part = ThemeToken.ParentOf(part))
        {
            foreach (string other in below)
            {
                if (Inherits(other, part))
                {
                    return style;
                }
            }

            style = style.Over(Styles.GetValueOrDefault(part) ?? ThemeStyle.Empty);
        }

        return style;
    }

    /**
    * <summary>
    * Whether a token is another or inherits from it.
    * </summary>
    * <param name="token">The token.</param>
    * <param name="ancestor">The other token.</param>
    * <returns>True when it does.</returns>
    */
    private static bool Inherits(string token, string ancestor)
    {
        return token.StartsWith(ancestor, StringComparison.Ordinal) && (token.Length == ancestor.Length || token[ancestor.Length] == '.');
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
