/**
* ThemeColor.cs
* Author: Eric Hooks, 2026
* Purpose: A color in a theme: the terminal's own default, one of its 256 palette colors (the
* first 16 by name, so they follow the user's terminal colors), or an exact RGB color, which
* the frontend brings down to what the terminal can show.
*/

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Termde.Sdk.Themes;

/**
* <summary>
* What kind of color a <see cref="ThemeColor"/> is.
* </summary>
*/
public enum ThemeColorKind
{
    /** <summary>The terminal's default foreground or background.</summary> */
    Default,

    /** <summary>A color of the terminal's 256-color palette.</summary> */
    Indexed,

    /** <summary>An exact color.</summary> */
    Rgb,
}

/**
* <summary>
* A color in a theme. Written as <c>default</c>; a palette color's name (<c>red</c>,
* <c>bright-black</c>) or number (<c>color0</c> to <c>color255</c>); or <c>#rrggbb</c>.
* </summary>
*/
public readonly record struct ThemeColor
{
    /** <summary>The names of the first 16 palette colors, by number.</summary> */
    private static readonly string[] Names =
    [
        "black", "red", "green", "yellow", "blue", "magenta", "cyan", "white",
        "bright-black", "bright-red", "bright-green", "bright-yellow", "bright-blue", "bright-magenta", "bright-cyan", "bright-white",
    ];

    /**
    * <summary>
    * Creates a color.
    * </summary>
    * <param name="kind">Its kind.</param>
    * <param name="value">Its palette number, or its RGB value as 0xRRGGBB.</param>
    */
    private ThemeColor(ThemeColorKind kind, int value)
    {
        Kind = kind;
        Value = value;
    }

    /** <summary>The terminal's default foreground or background.</summary> */
    public static ThemeColor Default => default;

    /** <summary>Palette color 0.</summary> */
    public static ThemeColor Black => Indexed(0);

    /** <summary>Palette color 1.</summary> */
    public static ThemeColor Red => Indexed(1);

    /** <summary>Palette color 2.</summary> */
    public static ThemeColor Green => Indexed(2);

    /** <summary>Palette color 3.</summary> */
    public static ThemeColor Yellow => Indexed(3);

    /** <summary>Palette color 4.</summary> */
    public static ThemeColor Blue => Indexed(4);

    /** <summary>Palette color 5.</summary> */
    public static ThemeColor Magenta => Indexed(5);

    /** <summary>Palette color 6.</summary> */
    public static ThemeColor Cyan => Indexed(6);

    /** <summary>Palette color 7.</summary> */
    public static ThemeColor White => Indexed(7);

    /** <summary>Palette color 8, which most terminals show as grey.</summary> */
    public static ThemeColor BrightBlack => Indexed(8);

    /** <summary>What kind of color it is.</summary> */
    public ThemeColorKind Kind { get; }

    /** <summary>The palette number of an indexed color, or the RGB value (0xRRGGBB) of an exact one; 0 for the default.</summary> */
    public int Value { get; }

    /** <summary>The red part of an exact color.</summary> */
    public byte R => (byte)(Value >> 16);

    /** <summary>The green part of an exact color.</summary> */
    public byte G => (byte)(Value >> 8);

    /** <summary>The blue part of an exact color.</summary> */
    public byte B => (byte)Value;

    /**
    * <summary>
    * A color of the terminal's palette. Colors 0 to 15 are the terminal's own colors, which
    * the user's terminal theme sets; 16 to 231 are a 6×6×6 color cube and 232 to 255 greys.
    * </summary>
    * <param name="number">The palette number, 0 to 255.</param>
    * <returns>The color.</returns>
    */
    public static ThemeColor Indexed(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 255);
        return new ThemeColor(ThemeColorKind.Indexed, number);
    }

    /**
    * <summary>
    * An exact color.
    * </summary>
    * <param name="red">The red part.</param>
    * <param name="green">The green part.</param>
    * <param name="blue">The blue part.</param>
    * <returns>The color.</returns>
    */
    public static ThemeColor Rgb(byte red, byte green, byte blue)
    {
        return new ThemeColor(ThemeColorKind.Rgb, (red << 16) | (green << 8) | blue);
    }

    /**
    * <summary>
    * Reads a color as themes write it: <c>default</c>, a palette color's name or
    * <c>colorN</c>, or <c>#rrggbb</c>, in any case.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="color">The color.</param>
    * <returns>True when the text is a color.</returns>
    */
    public static bool TryParse([NotNullWhen(true)] string? text, out ThemeColor color)
    {
        color = Default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string name = text.Trim().ToLowerInvariant();
        if (name == "default")
        {
            return true;
        }

        int index = Array.IndexOf(Names, name);
        if (index >= 0)
        {
            color = Indexed(index);
            return true;
        }

        if (name.StartsWith("color", StringComparison.Ordinal) && name.Length > 5
            && int.TryParse(name.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number <= 255)
        {
            color = Indexed(number);
            return true;
        }

        if (name.Length == 7 && name[0] == '#' && int.TryParse(name.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
        {
            color = new ThemeColor(ThemeColorKind.Rgb, rgb);
            return true;
        }

        return false;
    }

    /**
    * <summary>
    * Writes the color as themes do: <c>default</c>, a name for palette colors 0 to 15,
    * <c>colorN</c> for the others, or <c>#rrggbb</c>.
    * </summary>
    * <returns>The text.</returns>
    */
    public override string ToString()
    {
        return Kind switch
        {
            ThemeColorKind.Indexed when Value < Names.Length => Names[Value],
            ThemeColorKind.Indexed => "color" + Value.ToString(CultureInfo.InvariantCulture),
            ThemeColorKind.Rgb => "#" + Value.ToString("x6", CultureInfo.InvariantCulture),
            _ => "default",
        };
    }
}
