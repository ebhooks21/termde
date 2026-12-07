/**
* KeyInspectorScreen.cs
* Author: Eric Hooks, 2026
* Purpose: Shows exactly what the terminal sends for each key, mouse action, paste, and focus
* change, ticks off a checklist of the inputs termde depends on, and logs every event so the
* results from each terminal can be compared.
*/

using System.Text;
using Spectre.Console;
using Spectre.Tui;
using Spectre.Tui.App;
using SpectreTuiSpike.Input;

namespace SpectreTuiSpike.Screens;

/**
* <summary>
* The key and mouse inspector. Ctrl+Q quits; every other input is recorded.
* </summary>
*/
internal sealed class KeyInspectorScreen : Screen
{
    /** <summary>How many recent events the screen shows.</summary> */
    private const int VisibleEvents = 60;

    /** <summary>Shared services.</summary> */
    private readonly SpikeContext _spike;

    /** <summary>The inputs to try, each with a test that recognizes it.</summary> */
    private readonly List<ChecklistItem> _checklist =
    [
        Key("Ctrl+Left", KeyCode.Left, KeyModifiers.Ctrl),
        Key("Ctrl+Right", KeyCode.Right, KeyModifiers.Ctrl),
        Key("Shift+Right", KeyCode.Right, KeyModifiers.Shift),
        Key("Ctrl+Shift+Right", KeyCode.Right, KeyModifiers.Ctrl | KeyModifiers.Shift),
        Key("Alt+Left", KeyCode.Left, KeyModifiers.Alt),
        Chord("Ctrl+S", 's', KeyModifiers.Ctrl),
        Chord("Ctrl+C", 'c', KeyModifiers.Ctrl),
        Chord("Ctrl+V", 'v', KeyModifiers.Ctrl),
        Chord("Ctrl+Z", 'z', KeyModifiers.Ctrl),
        Chord("Ctrl+Y", 'y', KeyModifiers.Ctrl),
        Chord("Ctrl+P", 'p', KeyModifiers.Ctrl),
        Chord("Ctrl+Shift+P (distinct)", 'p', KeyModifiers.Ctrl | KeyModifiers.Shift),
        Chord("Ctrl+Space", ' ', KeyModifiers.Ctrl),
        Chord("Alt+x", 'x', KeyModifiers.Alt),
        Key("Escape (alone)", KeyCode.Escape, KeyModifiers.None),
        Key("Shift+Tab", KeyCode.Tab, KeyModifiers.Shift),
        Key("Backspace", KeyCode.Backspace, KeyModifiers.None),
        new("Ctrl+Backspace (distinct)", e => e is KeyEvent { Key: KeyCode.Backspace, Modifiers: KeyModifiers.Ctrl }),
        Key("Home", KeyCode.Home, KeyModifiers.None),
        Key("End", KeyCode.End, KeyModifiers.None),
        Key("Page Down", KeyCode.PageDown, KeyModifiers.None),
        Key("Delete", KeyCode.Delete, KeyModifiers.None),
        Key("F1", KeyCode.F1, KeyModifiers.None),
        Key("F5", KeyCode.F5, KeyModifiers.None),
        Key("F10", KeyCode.F10, KeyModifiers.None),
        Key("F12", KeyCode.F12, KeyModifiers.None),
        new("Mouse left click", e => e is MouseEvent { Action: MouseAction.Press, Button: MouseButton.Left }),
        new("Mouse right click", e => e is MouseEvent { Action: MouseAction.Press, Button: MouseButton.Right }),
        new("Mouse drag", e => e is MouseEvent { Action: MouseAction.Drag }),
        new("Mouse release", e => e is MouseEvent { Action: MouseAction.Release }),
        new("Wheel up", e => e is MouseEvent { Button: MouseButton.WheelUp }),
        new("Wheel down", e => e is MouseEvent { Button: MouseButton.WheelDown }),
        new("Paste (bracketed)", e => e is PasteEvent),
        new("Focus out (switch window)", e => e is FocusEvent { Gained: false }),
        new("Focus in (come back)", e => e is FocusEvent { Gained: true }),
    ];

    /** <summary>The most recent events, newest first.</summary> */
    private readonly LinkedList<string> _recent = new();

    /** <summary>The terminal's XTVERSION reply, if it sent one.</summary> */
    private string _terminalReply = "(no reply)";

    /** <summary>The kitty keyboard protocol status.</summary> */
    private string _kittyStatus = "no reply to query (not supported or disabled)";

    /**
    * <summary>
    * Creates the inspector.
    * </summary>
    * <param name="spike">Shared services.</param>
    */
    public KeyInspectorScreen(SpikeContext spike)
    {
        _spike = spike;
    }

    /**
    * <summary>
    * Records an input event: logs it, shows it, and ticks off any checklist item it satisfies.
    * </summary>
    * <param name="context">The application context.</param>
    * <param name="message">The message.</param>
    */
    public override void OnMessage(ApplicationContext context, ApplicationMessage message)
    {
        if (message is not InputMessage { Input: ParsedInput input })
        {
            return;
        }

        string raw = VtInputParser.Printable(input.Raw);
        string description = input.Event.Describe();
        _spike.Log.Write($"{raw,-28} {description}");

        _recent.AddFirst($"{DateTime.Now:HH:mm:ss.fff}  {raw,-24} {description}");
        while (_recent.Count > VisibleEvents)
        {
            _recent.RemoveLast();
        }

        switch (input.Event)
        {
            case DeviceControlEvent reply:
                _terminalReply = reply.Text;
                break;
            case KittyKeyboardReplyEvent kitty:
                _kittyStatus = $"supported, flags now {kitty.Flags}{(_spike.KittyKeyboard ? " (requested)" : " (not requested; use --kitty)")}";
                break;
            default:
                break;
        }

        foreach (ChecklistItem item in _checklist.Where(item => !item.Seen && item.Matches(input.Event)))
        {
            item.Seen = true;
            _spike.Log.Write($"CHECK {item.Label}");
        }

        if (input.Event is KeyEvent { Key: KeyCode.Character, Character: Rune { Value: 'q' or 'Q' } } quit && quit.Modifiers.HasFlag(KeyModifiers.Ctrl))
        {
            WriteSummary();
            context.Quit();
        }
    }

    /**
    * <summary>
    * Draws the header, the checklist, and the event log.
    * </summary>
    * <param name="context">The render context.</param>
    */
    public override void Render(RenderContext context)
    {
        Rectangle screen = context.Viewport;
        context.SetStyle(screen, SpikeStyles.Panel);

        // Header: what terminal this is and how it is configured
        string environment = $"TERM={Environment.GetEnvironmentVariable("TERM")}  TERM_PROGRAM={Environment.GetEnvironmentVariable("TERM_PROGRAM")}  COLORTERM={Environment.GetEnvironmentVariable("COLORTERM")}";
        context.SetString(1, 0, "termde · Spectre.Tui spike · key and mouse inspector · Ctrl+Q quits and saves the log", SpikeStyles.Selected);
        context.SetString(1, 1, environment, SpikeStyles.Panel, screen.Width - 2);
        context.SetString(1, 2, $"Terminal reply: {_terminalReply}   Kitty keyboard: {_kittyStatus}", SpikeStyles.Panel, screen.Width - 2);
        context.SetString(1, 3, $"Raw mode: {(_spike.RawMode.IsActive() ? "active" : "LOST")}   Escape timeout: {_spike.EscapeTimeoutMilliseconds} ms   Size: {screen.Width}x{screen.Height}   Log: {_spike.Log.FilePath}", SpikeStyles.Panel, screen.Width - 2);

        // Checklist on the left
        const int ChecklistWidth = 34;
        int seen = _checklist.Count(item => item.Seen);
        context.SetString(1, 5, $"Try each input ({seen}/{_checklist.Count})", SpikeStyles.Panel with { Decoration = Decoration.Bold });
        for (int i = 0; i < _checklist.Count && i + 6 < screen.Height; i++)
        {
            ChecklistItem item = _checklist[i];
            context.SetString(1, i + 6, item.Seen ? "✔ " : "· ", item.Seen ? SpikeStyles.Good : SpikeStyles.Pending);
            context.SetString(3, i + 6, item.Label, item.Seen ? SpikeStyles.Good : SpikeStyles.Pending, ChecklistWidth - 3);
        }

        // Event log on the right, newest first
        int logX = ChecklistWidth + 2;
        context.SetString(logX, 5, "Time          Raw bytes                Decoded", SpikeStyles.Panel with { Decoration = Decoration.Bold });
        int row = 6;
        foreach (string line in _recent)
        {
            if (row >= screen.Height)
            {
                break;
            }

            context.SetString(logX, row++, line, SpikeStyles.Panel, Math.Max(0, screen.Width - logX - 1));
        }
    }

    /**
    * <summary>
    * Writes which checklist items were seen and which were not to the log.
    * </summary>
    */
    private void WriteSummary()
    {
        StringBuilder summary = new("SUMMARY seen: ");
        summary.AppendJoin(", ", _checklist.Where(item => item.Seen).Select(item => item.Label));
        _spike.Log.Write(summary.ToString());
        _spike.Log.Write("SUMMARY not seen: " + string.Join(", ", _checklist.Where(item => !item.Seen).Select(item => item.Label)));
        _spike.Log.Write($"SUMMARY terminal reply: {_terminalReply}; kitty keyboard: {_kittyStatus}");
    }

    /**
    * <summary>
    * Creates a checklist item for a non-character key with exact modifiers.
    * </summary>
    * <param name="label">The label.</param>
    * <param name="key">The key.</param>
    * <param name="modifiers">The modifiers.</param>
    * <returns>The item.</returns>
    */
    private static ChecklistItem Key(string label, KeyCode key, KeyModifiers modifiers)
    {
        return new ChecklistItem(label, e => e is KeyEvent k && k.Key == key && k.Modifiers == modifiers);
    }

    /**
    * <summary>
    * Creates a checklist item for a character chord with exact modifiers. Upper case
    * letters count as Shift, since terminals send "P" rather than Shift+p.
    * </summary>
    * <param name="label">The label.</param>
    * <param name="character">The lower case character.</param>
    * <param name="modifiers">The modifiers.</param>
    * <returns>The item.</returns>
    */
    private static ChecklistItem Chord(string label, char character, KeyModifiers modifiers)
    {
        return new ChecklistItem(label, e =>
        {
            if (e is not KeyEvent { Key: KeyCode.Character, Character: Rune rune } k)
            {
                return false;
            }

            bool upper = Rune.IsUpper(rune);
            KeyModifiers actual = upper ? k.Modifiers | KeyModifiers.Shift : k.Modifiers;
            return Rune.ToLowerInvariant(rune).Value == character && actual == modifiers;
        });
    }

    /**
    * <summary>
    * One input to try.
    * </summary>
    * <param name="Label">What to press or do.</param>
    * <param name="Matches">Recognizes the event for this input.</param>
    */
    private sealed record ChecklistItem(string Label, Func<InputEvent, bool> Matches)
    {
        /** <summary>True once the input was received.</summary> */
        public bool Seen { get; set; }
    }
}
