/**
* ThemeStyle.cs
* Author: Eric Hooks, 2026
* Purpose: How a theme token looks: a foreground and background color and text attributes,
* each of which may be left unset, so a token sets only what differs from the token it
* inherits from and text drawn over an area keeps the area's background.
*/

namespace Termde.Sdk.Themes;

/**
* <summary>
* A style: colors and attributes, each set or left to what lies below
* (<see cref="Over"/>). A fully resolved style leaves unset only what is the terminal's
* default: its colors, and attributes off.
* </summary>
*/
public sealed record ThemeStyle
{
    /** <summary>A style that sets nothing.</summary> */
    public static ThemeStyle Empty { get; } = new();

    /** <summary>The text color, or null to keep what lies below.</summary> */
    public ThemeColor? Foreground { get; init; }

    /** <summary>The background color, or null to keep what lies below.</summary> */
    public ThemeColor? Background { get; init; }

    /** <summary>Bold, or null to keep what lies below.</summary> */
    public bool? Bold { get; init; }

    /** <summary>Dim (faint), or null to keep what lies below.</summary> */
    public bool? Dim { get; init; }

    /** <summary>Italic, or null to keep what lies below.</summary> */
    public bool? Italic { get; init; }

    /** <summary>Underlined, or null to keep what lies below.</summary> */
    public bool? Underline { get; init; }

    /** <summary>The color of the underline, for terminals that color it apart from the text, or null to keep what lies below; it does nothing without <see cref="Underline"/>.</summary> */
    public ThemeColor? UnderlineColor { get; init; }

    /** <summary>Struck through, or null to keep what lies below.</summary> */
    public bool? Strikethrough { get; init; }

    /** <summary>Reverse video (foreground and background swapped), or null to keep what lies below.</summary> */
    public bool? Reverse { get; init; }

    /** <summary>Whether the style sets nothing.</summary> */
    public bool IsEmpty => Equals(Empty);

    /**
    * <summary>
    * Lays this style over another: what this one sets wins, and what it leaves unset comes
    * from the other.
    * </summary>
    * <param name="below">The style below, such as the token inherited from or the area the text is drawn in.</param>
    * <returns>The combined style.</returns>
    */
    public ThemeStyle Over(ThemeStyle below)
    {
        ArgumentNullException.ThrowIfNull(below);
        return new ThemeStyle
        {
            Foreground = Foreground ?? below.Foreground,
            Background = Background ?? below.Background,
            Bold = Bold ?? below.Bold,
            Dim = Dim ?? below.Dim,
            Italic = Italic ?? below.Italic,
            Underline = Underline ?? below.Underline,
            UnderlineColor = UnderlineColor ?? below.UnderlineColor,
            Strikethrough = Strikethrough ?? below.Strikethrough,
            Reverse = Reverse ?? below.Reverse,
        };
    }

    /**
    * <summary>
    * Describes the style: <c>fg=red bg=default bold no-italic</c>, or <c>none</c> when it
    * sets nothing.
    * </summary>
    * <returns>The description.</returns>
    */
    public override string ToString()
    {
        List<string> parts = [];
        if (Foreground is { } foreground)
        {
            parts.Add("fg=" + foreground);
        }

        if (Background is { } background)
        {
            parts.Add("bg=" + background);
        }

        Add(parts, "bold", Bold);
        Add(parts, "dim", Dim);
        Add(parts, "italic", Italic);
        Add(parts, "underline", Underline);
        if (UnderlineColor is { } underline)
        {
            parts.Add("underline-color=" + underline);
        }

        Add(parts, "strikethrough", Strikethrough);
        Add(parts, "reverse", Reverse);
        return parts.Count == 0 ? "none" : string.Join(' ', parts);
    }

    /**
    * <summary>
    * Describes an attribute that is set.
    * </summary>
    * <param name="parts">The description so far.</param>
    * <param name="name">The attribute's name.</param>
    * <param name="value">Its value, or null when unset.</param>
    */
    private static void Add(List<string> parts, string name, bool? value)
    {
        if (value is { } on)
        {
            parts.Add(on ? name : "no-" + name);
        }
    }
}
