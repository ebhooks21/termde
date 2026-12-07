/**
* SpikeStyles.cs
* Author: Eric Hooks, 2026
* Purpose: The colors and text styles shared by the spike's screens (a dark theme).
*/

using Spectre.Console;

namespace SpectreTuiSpike.Screens;

/**
* <summary>
* Named styles for the spike's dark theme, kept in one place the way the real editor
* will resolve colors from theme tokens.
* </summary>
*/
internal static class SpikeStyles
{
    /** <summary>Editor background.</summary> */
    public static readonly Color Background = Color.FromHex("#1b1e28");

    /** <summary>Panel background (menu, side panel, status bar).</summary> */
    public static readonly Color PanelBackground = Color.FromHex("#252a36");

    /** <summary>Default text color.</summary> */
    public static readonly Color Foreground = Color.FromHex("#c8ccd4");

    /** <summary>Accent color for selections and the active tab.</summary> */
    public static readonly Color Accent = Color.FromHex("#61afef");

    /** <summary>Plain editor text.</summary> */
    public static readonly Style Text = new(Foreground, Background);

    /** <summary>Panels such as the menu bar and side panel.</summary> */
    public static readonly Style Panel = new(Foreground, PanelBackground);

    /** <summary>De-emphasized text such as line numbers.</summary> */
    public static readonly Style Dim = new(Color.FromHex("#5c6370"), Background);

    /** <summary>Background of the line the cursor is on.</summary> */
    public static readonly Color CurrentLineBackground = Color.FromHex("#2c313c");

    /** <summary>The line the cursor is on.</summary> */
    public static readonly Style CurrentLine = new(Foreground, CurrentLineBackground);

    /** <summary>Selected items and the active tab.</summary> */
    public static readonly Style Selected = new(Background, Accent, Decoration.Bold);

    /** <summary>The mode segment of the status bar.</summary> */
    public static readonly Style Mode = new(Background, Color.FromHex("#98c379"), Decoration.Bold);

    /** <summary>Language keywords.</summary> */
    public static readonly Style Keyword = new(Color.FromHex("#c678dd"), Background);

    /** <summary>String literals.</summary> */
    public static readonly Style String = new(Color.FromHex("#98c379"), Background);

    /** <summary>Comments.</summary> */
    public static readonly Style Comment = new(Color.FromHex("#7f848e"), Background, Decoration.Italic);

    /** <summary>Numbers.</summary> */
    public static readonly Style Number = new(Color.FromHex("#d19a66"), Background);

    /** <summary>Type names.</summary> */
    public static readonly Style Type = new(Color.FromHex("#e5c07b"), Background);

    /** <summary>A check mark for a confirmed item.</summary> */
    public static readonly Style Good = new(Color.FromHex("#98c379"), PanelBackground, Decoration.Bold);

    /** <summary>An item not confirmed yet.</summary> */
    public static readonly Style Pending = new(Color.FromHex("#7f848e"), PanelBackground);

    /** <summary>A warning or a problem.</summary> */
    public static readonly Style Warning = new(Color.FromHex("#e06c75"), PanelBackground, Decoration.Bold);
}
