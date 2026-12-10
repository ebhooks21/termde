/**
* TuiTheme.cs
* Author: Eric Hooks, 2026
* Purpose: Turns a theme's styles into Spectre.Tui's, each resolved in full for where it is
* drawn (text over its area), since a cell takes the whole style it is given. The only
* place in the terminal frontend that names a color or a text attribute.
*/

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Spectre.Console;
using Spectre.Tui;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Tui.Rendering;

/**
* <summary>
* A theme's styles as Spectre.Tui styles. There is one per theme, made when it is first
* drawn, and it keeps every style it has converted; any thread may use it.
* </summary>
*/
internal sealed class TuiTheme
{
    /** <summary>The converted themes, kept while their themes live.</summary> */
    private static readonly ConditionalWeakTable<Theme, TuiTheme> Converted = [];

    /** <summary>The converted styles, by text token, layer token (empty for none), and area token.</summary> */
    private readonly ConcurrentDictionary<(string Token, string Layer, string Area), Style> _styles = new();

    /** <summary>The theme.</summary> */
    private readonly Theme _theme;

    /**
    * <summary>
    * Converts a theme.
    * </summary>
    * <param name="theme">The theme.</param>
    */
    private TuiTheme(Theme theme)
    {
        _theme = theme;
    }

    /**
    * <summary>
    * The converted styles of a theme.
    * </summary>
    * <param name="theme">The theme.</param>
    * <returns>Its converted styles, the same each time for the same theme.</returns>
    */
    public static TuiTheme For(Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        return Converted.GetValue(theme, created => new TuiTheme(created));
    }

    /**
    * <summary>
    * The style of an area or part, such as "statusbar".
    * </summary>
    * <param name="token">Its token.</param>
    * <returns>The style.</returns>
    */
    public Style Get(string token)
    {
        return Get(token, StyleTokens.Default);
    }

    /**
    * <summary>
    * The style of text drawn over an area: the text's token over the area's.
    * </summary>
    * <param name="token">The text's token, such as "text.error"; empty for the area's own style.</param>
    * <param name="area">The area's token, such as "statusbar".</param>
    * <returns>The style.</returns>
    */
    public Style Get(string token, string area)
    {
        return Get(token, StyleTokens.Default, area);
    }

    /**
    * <summary>
    * The style of text drawn over a layer over an area, such as selected text on the current
    * line of an editor: the text's token over the layer's over the area's.
    * </summary>
    * <param name="token">The text's token; empty for the layer's own style.</param>
    * <param name="layer">The layer's token; empty for none.</param>
    * <param name="area">The area's token.</param>
    * <returns>The style.</returns>
    */
    public Style Get(string token, string layer, string area)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(area);
        return _styles.GetOrAdd((token, layer, area), key => ToStyle(_theme.Resolve(key.Token, key.Layer, key.Area)));
    }

    /**
    * <summary>
    * Converts styled text drawn over an area.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="area">The area's token.</param>
    * <returns>The Spectre.Tui line.</returns>
    */
    public TextLine ToTextLine(StyledLine line, string area)
    {
        return ToTextLine(line, StyleTokens.Default, area);
    }

    /**
    * <summary>
    * Converts styled text drawn over a layer over an area.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="layer">The layer's token; empty for none.</param>
    * <param name="area">The area's token.</param>
    * <returns>The Spectre.Tui line.</returns>
    */
    public TextLine ToTextLine(StyledLine line, string layer, string area)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new TextLine(line.Spans.Select(span => new TextSpan(span.Text, Get(span.Style, layer, area))));
    }

    /**
    * <summary>
    * Converts a resolved style: what it leaves unset is the terminal's default.
    * </summary>
    * <param name="style">The style.</param>
    * <returns>The Spectre.Tui style.</returns>
    */
    public static Style ToStyle(ThemeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        Decoration decoration = Decoration.None;
        decoration |= style.Bold == true ? Decoration.Bold : Decoration.None;
        decoration |= style.Dim == true ? Decoration.Dim : Decoration.None;
        decoration |= style.Italic == true ? Decoration.Italic : Decoration.None;
        decoration |= style.Underline == true ? Decoration.Underline : Decoration.None;
        decoration |= style.Strikethrough == true ? Decoration.Strikethrough : Decoration.None;
        decoration |= style.Reverse == true ? Decoration.Invert : Decoration.None;
        return new Style(ToColor(style.Foreground), ToColor(style.Background), decoration);
    }

    /**
    * <summary>
    * Converts a color. Palette colors stay palette colors, so the terminal's own colors show;
    * Spectre.Tui brings exact and 256-palette colors down to what the terminal can show.
    * </summary>
    * <param name="color">The color, or null for the terminal's default.</param>
    * <returns>The Spectre.Tui color.</returns>
    */
    public static Color ToColor(ThemeColor? color)
    {
        return color switch
        {
            { Kind: ThemeColorKind.Indexed } indexed => Color.FromInt32(indexed.Value),
            { Kind: ThemeColorKind.Rgb } exact => new Color(exact.R, exact.G, exact.B),
            _ => Color.Default,
        };
    }
}
