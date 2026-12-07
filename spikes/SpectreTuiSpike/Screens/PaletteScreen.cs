/**
* PaletteScreen.cs
* Author: Eric Hooks, 2026
* Purpose: A mock command palette shown as a popup over the layout screen, to try
* Spectre.Tui's popup widget, its screen stack, and typing into a filter.
*/

using Spectre.Console;
using Spectre.Tui;
using Spectre.Tui.App;
using SpectreTuiSpike.Input;

namespace SpectreTuiSpike.Screens;

/**
* <summary>
* A popup listing mock commands. Typing filters the list, arrows move the selection,
* Enter runs the selected command, and Escape closes the popup.
* </summary>
*/
internal sealed class PaletteScreen : Screen
{
    /** <summary>The mock commands.</summary> */
    private static readonly string[] _commands =
    [
        "File: Save", "File: Save All", "View: Toggle Side Panel", "View: Toggle Vim Mode",
        "Build: Build Solution", "Run: Run Configuration…", "VCS: Commit…", "VCS: Create Branch…",
        "Tools: NuGet Packages", "Help: Key Bindings",
    ];

    /** <summary>Reports the chosen command to the layout screen.</summary> */
    private readonly Action<string> _onChosen;

    /** <summary>The filter text typed so far.</summary> */
    private string _filter = string.Empty;

    /** <summary>The selected row in the filtered list.</summary> */
    private int _selection;

    /**
    * <summary>
    * Creates the palette.
    * </summary>
    * <param name="onChosen">Called with the result text when a command is chosen.</param>
    */
    public PaletteScreen(Action<string> onChosen)
    {
        _onChosen = onChosen;
    }

    /**
    * <summary>
    * True: the layout screen stays visible behind the popup.
    * </summary>
    */
    public override bool IsTransparent => true;

    /**
    * <summary>
    * Handles keys for filtering, moving, choosing, and closing.
    * </summary>
    * <param name="context">The application context.</param>
    * <param name="message">The message.</param>
    */
    public override void OnMessage(ApplicationContext context, ApplicationMessage message)
    {
        if (message is not InputMessage { Input.Event: KeyEvent key })
        {
            return;
        }

        List<string> matches = Matches();
        switch (key.Key)
        {
            case KeyCode.Escape:
                context.Pop();
                break;
            case KeyCode.Enter:
                context.Pop();
                _onChosen(matches.Count > 0 ? $"Palette: {matches[_selection]} (mock)" : "Palette: nothing matched");
                break;
            case KeyCode.Up:
                _selection = Math.Max(0, _selection - 1);
                break;
            case KeyCode.Down:
                _selection = Math.Min(Math.Max(0, matches.Count - 1), _selection + 1);
                break;
            case KeyCode.Backspace when _filter.Length > 0:
                _filter = _filter[..^1];
                _selection = 0;
                break;
            case KeyCode.Character when key.Modifiers == KeyModifiers.None || key.Modifiers == KeyModifiers.Shift:
                _filter += key.Character.ToString();
                _selection = 0;
                break;
            default:
                break;
        }
    }

    /**
    * <summary>
    * Draws the popup: a box with the filter line and the matching commands.
    * </summary>
    * <param name="context">The render context.</param>
    */
    public override void Render(RenderContext context)
    {
        List<string> matches = Matches();
        List<TextLine> lines = [new TextLine(new TextSpan($"> {_filter}▏", SpikeStyles.Panel)), new TextLine()];
        for (int i = 0; i < matches.Count; i++)
        {
            Style style = i == _selection ? SpikeStyles.Selected : SpikeStyles.Panel;
            lines.Add(new TextLine(new TextSpan($" {matches[i]} ", style)));
        }

        BoxWidget box = new BoxWidget(SpikeStyles.Panel)
            .Border(Border.Rounded)
            .Title(new TextLine(new TextSpan(" Command Palette ", SpikeStyles.Panel)))
            .Inner(new Paragraph(lines).Style(SpikeStyles.Panel));

        context.Render(new PopupWidget(new Size(48, 16)).Content(box));
    }

    /**
    * <summary>
    * The commands whose text contains the filter, ignoring case.
    * </summary>
    * <returns>The matching commands.</returns>
    */
    private List<string> Matches()
    {
        return [.. _commands.Where(command => command.Contains(_filter, StringComparison.OrdinalIgnoreCase))];
    }
}
