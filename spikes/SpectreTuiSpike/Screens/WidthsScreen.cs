/**
* WidthsScreen.cs
* Author: Eric Hooks, 2026
* Purpose: Checks that the terminal draws wide and unusual characters with the same width
* Spectre.Tui calculates. Each row ends with a '|' marker; if a terminal disagrees about a
* character's width, that row's marker is out of line with the others.
*/

using System.Globalization;
using Spectre.Tui;
using Spectre.Tui.App;
using SpectreTuiSpike.Input;

namespace SpectreTuiSpike.Screens;

/**
* <summary>
* A table of sample strings with their calculated widths. Escape returns to the layout.
* </summary>
*/
internal sealed class WidthsScreen : Screen
{
    /** <summary>The samples: a label and the text to measure.</summary> */
    private static readonly (string Label, string Text)[] _samples =
    [
        ("ASCII", "abcd"),
        ("CJK ideographs", "漢字"),
        ("Hiragana", "かな"),
        ("Hangul", "한글"),
        ("Emoji", "😀🚀"),
        ("Emoji + skin tone", "👍🏽"),
        ("Emoji ZWJ family", "👨‍👩‍👧"),
        ("Flag", "🇸🇪"),
        ("Heart + VS16", "❤️"),
        ("Combining accent", "éé"),
        ("Box drawing", "─│┌┐"),
        ("Arrows", "→←↑↓"),
        ("Nerd Font folder", ""),
        ("Nerd Font branch", ""),
        ("Nerd Font md icon", "\U000f0219"),
        ("Powerline", ""),
    ];

    /**
    * <summary>
    * Closes the screen on Escape.
    * </summary>
    * <param name="context">The application context.</param>
    * <param name="message">The message.</param>
    */
    public override void OnMessage(ApplicationContext context, ApplicationMessage message)
    {
        if (message is InputMessage { Input.Event: KeyEvent { Key: KeyCode.Escape } })
        {
            context.Pop();
        }
    }

    /**
    * <summary>
    * Draws the width table.
    * </summary>
    * <param name="context">The render context.</param>
    */
    public override void Render(RenderContext context)
    {
        const int SampleColumn = 22;
        const int MarkerColumn = SampleColumn + 12;

        context.SetStyle(context.Viewport, SpikeStyles.Text);
        context.SetString(1, 0, "Character widths: every '|' should line up. Escape returns.", SpikeStyles.Text);
        context.SetString(1, 1, "Label".PadRight(SampleColumn - 1) + "Sample".PadRight(MarkerColumn - SampleColumn) + "| calculated width", SpikeStyles.Dim);

        for (int i = 0; i < _samples.Length; i++)
        {
            int row = i + 2;
            (string label, string text) = _samples[i];
            context.SetString(1, row, label, SpikeStyles.Text);

            // The width Spectre.Tui calculates is where drawing the text ends
            Position end = context.SetString(SampleColumn, row, text, SpikeStyles.Text);
            int width = end.X - SampleColumn;

            context.SetString(MarkerColumn, row, "| " + width.ToString(CultureInfo.InvariantCulture), SpikeStyles.Dim);
        }
    }
}
