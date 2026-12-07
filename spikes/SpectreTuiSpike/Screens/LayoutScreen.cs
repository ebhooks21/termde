/**
* LayoutScreen.cs
* Author: Eric Hooks, 2026
* Purpose: A mock of the termde window built with Spectre.Tui: menu bar, icon bar, file tree,
* tabbed editor with a 10,000-line file, status bar, and command line, driven by keyboard and
* mouse. Also runs child processes to check that raw mode survives them.
*/

using System.Diagnostics;
using System.Globalization;
using System.Text;
using Spectre.Console;
using Spectre.Tui;
using Spectre.Tui.App;
using SpectreTuiSpike.Input;

namespace SpectreTuiSpike.Screens;

/**
* <summary>
* The IDE layout mock. Keys: Ctrl+Left/Right switch tabs, arrows and Page Up/Down move,
* Ctrl+B toggles the side panel, Ctrl+P opens the command palette, F3 changes the icon
* style, F4 toggles Vim mode, F5 and F7 run child processes, F6 shows the width test,
* Ctrl+Q quits. The mouse selects tabs and tree items, places the cursor, scrolls, and
* resizes the side panel by dragging its border.
* </summary>
*/
internal sealed class LayoutScreen : Screen
{
    /** <summary>Menu titles, as in the plan's menu bar.</summary> */
    private static readonly string[] _menus = ["File", "Edit", "View", "Workspace", "Build", "Run", "VCS", "Tools", "Help"];

    /** <summary>Icon bar entries in each icon style: Nerd Font, Unicode, and ASCII.</summary> */
    private static readonly string[][] _icons =
    [
        ["", "", "", ""],
        ["▤", "⎇", "◫", "◆"],
        ["F", "G", "P", "N"],
    ];

    /** <summary>Names of the icon styles, in the same order as <see cref="_icons"/>.</summary> */
    private static readonly string[] _iconStyleNames = ["Nerd Font", "Unicode", "ASCII"];

    /** <summary>The mock file tree; indentation marks nesting.</summary> */
    private static readonly string[] _tree =
    [
        "▾ termde", "  ▾ src", "    ▸ Termde.App", "    ▸ Termde.Core", "    ▾ Termde.Samples",
        "        LargeFile.cs", "  ▸ tests", "    README.md", "    漢字-wide.txt",
    ];

    /** <summary>Shared services.</summary> */
    private readonly SpikeContext _spike;

    /** <summary>The open documents, one per tab.</summary> */
    private readonly List<SampleDocument> _documents;

    /** <summary>Draws the active document.</summary> */
    private readonly EditorPane _editor = new();

    /** <summary>Where each tab title was drawn, for mouse hit testing.</summary> */
    private readonly List<(int Start, int End)> _tabRegions = [];

    /** <summary>Where each menu title was drawn, for mouse hit testing.</summary> */
    private readonly List<(int Start, int End)> _menuRegions = [];

    /** <summary>The application context, captured on entry for background work.</summary> */
    private ApplicationContext? _application;

    /** <summary>The index of the active tab.</summary> */
    private int _activeTab;

    /** <summary>Side panel width in cells.</summary> */
    private int _sideWidth = 28;

    /** <summary>True while the side panel is shown.</summary> */
    private bool _sideVisible = true;

    /** <summary>True while the side panel border is being dragged.</summary> */
    private bool _resizing;

    /** <summary>The selected file tree row.</summary> */
    private int _treeSelection = 5;

    /** <summary>Index into <see cref="_icons"/>.</summary> */
    private int _iconStyle;

    /** <summary>True when Vim mode is on (shows the command line).</summary> */
    private bool _vimMode = true;

    /** <summary>The message shown in the command line or status area.</summary> */
    private string _message = "Ctrl+Q quits · Ctrl+P palette · F3 icons · F4 Vim mode · F5/F7 child process · F6 widths";

    /** <summary>The last screen area, kept for mouse hit testing.</summary> */
    private Rectangle _lastViewport;

    /** <summary>Cells changed in the previous frame, for the status bar.</summary> */
    private int _lastDiffCount;

    /**
    * <summary>
    * Creates the screen.
    * </summary>
    * <param name="spike">Shared services.</param>
    */
    public LayoutScreen(SpikeContext spike)
    {
        _spike = spike;
        _documents = [SampleDocument.CreateLargeCSharp(10_000), SampleDocument.CreateReadme(), SampleDocument.CreateWideCharacters()];
        _editor.Document = _documents[0];
    }

    /**
    * <summary>
    * Captures the application context when the screen becomes active.
    * </summary>
    * <param name="context">The application context.</param>
    */
    public override void OnEnter(ApplicationContext context)
    {
        _application = context;
    }

    /**
    * <summary>
    * Records frame statistics for the status bar.
    * </summary>
    * <param name="frame">Timing and diff information for the frame.</param>
    * <param name="bounds">The render bounds.</param>
    */
    public override void Update(FrameInfo frame, IRenderBounds bounds)
    {
        _lastDiffCount = frame.DiffCount;
    }

    /**
    * <summary>
    * Handles input and results of background work.
    * </summary>
    * <param name="context">The application context.</param>
    * <param name="message">The message.</param>
    */
    public override void OnMessage(ApplicationContext context, ApplicationMessage message)
    {
        switch (message)
        {
            case StatusMessage status:
                _message = status.Text;
                _spike.Log.Write(status.Text);
                break;
            case InputMessage { Input.Event: KeyEvent key }:
                OnKey(context, key);
                break;
            case InputMessage { Input.Event: MouseEvent mouse }:
                OnMouse(mouse);
                break;
            case InputMessage { Input.Event: PasteEvent paste }:
                _message = $"Pasted {paste.Text.Length} characters (bracketed paste)";
                break;
            default:
                break;
        }
    }

    /**
    * <summary>
    * Handles a key press.
    * </summary>
    * <param name="context">The application context.</param>
    * <param name="key">The key.</param>
    */
    private void OnKey(ApplicationContext context, KeyEvent key)
    {
        int viewHeight = EditorHeight();
        bool ctrl = key.Modifiers.HasFlag(KeyModifiers.Ctrl);
        char? character = key.Character is Rune rune && rune.IsBmp ? char.ToLowerInvariant((char)rune.Value) : null;

        switch (key.Key)
        {
            case KeyCode.Character when ctrl && character == 'q':
                context.Quit();
                break;
            case KeyCode.Character when ctrl && character == 'b':
                _sideVisible = !_sideVisible;
                break;
            case KeyCode.Character when ctrl && character == 'p':
            case KeyCode.F1:
                context.Push(new PaletteScreen(text => context.Send(new StatusMessage(text))));
                break;
            case KeyCode.Left when ctrl:
                SwitchTab(-1);
                break;
            case KeyCode.Right when ctrl:
                SwitchTab(1);
                break;
            case KeyCode.Home when ctrl:
                _editor.MoveCursor(-_editor.Document!.Lines.Count, 0, viewHeight);
                break;
            case KeyCode.End when ctrl:
                _editor.MoveCursor(_editor.Document!.Lines.Count, 0, viewHeight);
                break;
            case KeyCode.Up:
                _editor.MoveCursor(-1, 0, viewHeight);
                break;
            case KeyCode.Down:
                _editor.MoveCursor(1, 0, viewHeight);
                break;
            case KeyCode.Left:
                _editor.MoveCursor(0, -1, viewHeight);
                break;
            case KeyCode.Right:
                _editor.MoveCursor(0, 1, viewHeight);
                break;
            case KeyCode.PageUp:
                _editor.MoveCursor(-viewHeight, 0, viewHeight);
                break;
            case KeyCode.PageDown:
                _editor.MoveCursor(viewHeight, 0, viewHeight);
                break;
            case KeyCode.F3:
                _iconStyle = (_iconStyle + 1) % _icons.Length;
                _message = $"Icon style: {_iconStyleNames[_iconStyle]}";
                break;
            case KeyCode.F4:
                _vimMode = !_vimMode;
                _message = _vimMode ? "Vim mode on: the command line is shown" : "Vim mode off: the command line is hidden";
                break;
            case KeyCode.F5:
                RunChildProcess(redirected: true);
                break;
            case KeyCode.F6:
                context.Push(new WidthsScreen());
                break;
            case KeyCode.F7:
                RunChildProcess(redirected: false);
                break;
            default:
                _message = $"Key: {key.Describe()}";
                break;
        }
    }

    /**
    * <summary>
    * Handles a mouse event by finding which region it landed in.
    * </summary>
    * <param name="mouse">The mouse event.</param>
    */
    private void OnMouse(MouseEvent mouse)
    {
        Layout layout = BuildLayout();
        Rectangle side = _sideVisible ? layout.GetArea(_lastViewport, "splitter") : default;
        Rectangle tabs = layout.GetArea(_lastViewport, "tabs");
        Rectangle text = layout.GetArea(_lastViewport, "text");
        Rectangle tree = _sideVisible ? layout.GetArea(_lastViewport, "side") : default;
        Rectangle icons = layout.GetArea(_lastViewport, "icons");

        // Dragging the side panel border resizes the panel
        if (_resizing)
        {
            if (mouse.Action == MouseAction.Release)
            {
                _resizing = false;
                _message = $"Side panel width: {_sideWidth}";
            }
            else if (mouse.Action == MouseAction.Drag)
            {
                _sideWidth = Math.Clamp(mouse.X - icons.Right, 12, Math.Max(12, _lastViewport.Width / 2));
            }

            return;
        }

        if (mouse.Button is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            _editor.Scroll(mouse.Button == MouseButton.WheelUp ? -3 : 3, EditorHeight());
            return;
        }

        if (mouse.Action != MouseAction.Press || mouse.Button != MouseButton.Left)
        {
            return;
        }

        if (side.Contains(mouse.X, mouse.Y))
        {
            _resizing = true;
        }
        else if (mouse.Y == 0)
        {
            int menu = _menuRegions.FindIndex(region => mouse.X >= region.Start && mouse.X < region.End);
            _message = menu >= 0 ? $"Menu clicked: {_menus[menu]} (menus are mocked in the spike)" : _message;
        }
        else if (tabs.Contains(mouse.X, mouse.Y))
        {
            int tab = _tabRegions.FindIndex(region => mouse.X >= region.Start && mouse.X < region.End);
            if (tab >= 0)
            {
                SwitchTab(tab - _activeTab);
            }
        }
        else if (tree.Contains(mouse.X, mouse.Y))
        {
            _treeSelection = Math.Clamp(mouse.Y - tree.Y - 1, 0, _tree.Length - 1);
            OpenTreeSelection();
        }
        else if (text.Contains(mouse.X, mouse.Y) && _editor.Document != null)
        {
            SampleDocument document = _editor.Document;
            document.CursorLine = Math.Min(document.TopLine + mouse.Y - text.Y, document.Lines.Count - 1);
            document.CursorColumn = Math.Clamp(mouse.X - text.X - _editor.GutterWidth, 0, document.Lines[document.CursorLine].Length);
        }
        else if (icons.Contains(mouse.X, mouse.Y))
        {
            _message = $"Icon {mouse.Y - icons.Y + 1} clicked";
        }
    }

    /**
    * <summary>
    * Opens the document matching the selected tree item, when there is one.
    * </summary>
    */
    private void OpenTreeSelection()
    {
        string name = _tree[_treeSelection].Trim();
        int index = _documents.FindIndex(document => document.Name == name);
        if (index >= 0)
        {
            SwitchTab(index - _activeTab);
        }
    }

    /**
    * <summary>
    * Moves to another tab, wrapping around at either end.
    * </summary>
    * <param name="delta">How many tabs to move (negative moves left).</param>
    */
    private void SwitchTab(int delta)
    {
        _activeTab = (_activeTab + delta + _documents.Count) % _documents.Count;
        _editor.Document = _documents[_activeTab];
    }

    /**
    * <summary>
    * Runs a child process in the background and reports whether raw mode survived it. With
    * redirection the child's output is captured (how the IDE will run git and builds);
    * without it the child shares the terminal.
    * </summary>
    * <param name="redirected">True to redirect the child's input and output.</param>
    */
    private void RunChildProcess(bool redirected)
    {
        ProcessStartInfo start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", redirected ? "/c git --version" : "/c exit 0")
            : new ProcessStartInfo(redirected ? "git" : "sh", redirected ? "--version" : "-c true");
        start.UseShellExecute = false;
        start.RedirectStandardInput = redirected;
        start.RedirectStandardOutput = redirected;
        start.RedirectStandardError = redirected;

        _message = redirected ? "Running git --version (redirected)…" : "Running a child that shares the terminal…";
        _ = Task.Run(async () =>
        {
            string output;
            try
            {
                using Process process = Process.Start(start)!;
                output = redirected ? (await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false)).Trim() : "(no output captured)";
                await process.WaitForExitAsync().ConfigureAwait(false);
            }
            catch (System.ComponentModel.Win32Exception exception)
            {
                output = $"failed: {exception.Message}";
            }

            string raw = _spike.RawMode.IsActive() ? "raw mode still active" : "RAW MODE LOST";
            string kind = redirected ? "Redirected child" : "Terminal-sharing child";
            _application?.Send(new StatusMessage($"{kind}: {output} · {raw}"));
        });
    }

    /**
    * <summary>
    * Draws the whole window.
    * </summary>
    * <param name="context">The render context.</param>
    */
    public override void Render(RenderContext context)
    {
        _lastViewport = context.Viewport;
        Layout layout = BuildLayout();

        RenderMenu(context, layout.GetArea(context, "menu"));
        RenderIcons(context, layout.GetArea(context, "icons"));
        if (_sideVisible)
        {
            RenderTree(context, layout.GetArea(context, "side"));
            Rectangle splitter = layout.GetArea(context, "splitter");
            for (int row = splitter.Y; row < splitter.Bottom; row++)
            {
                context.SetString(splitter.X, row, "│", _resizing ? SpikeStyles.Selected : SpikeStyles.Dim);
            }
        }

        RenderTabs(context, layout.GetArea(context, "tabs"));
        context.Render(_editor, layout.GetArea(context, "text"));
        RenderStatus(context, layout.GetArea(context, "status"));
        if (_vimMode)
        {
            Rectangle command = layout.GetArea(context, "command");
            context.SetStyle(command, SpikeStyles.Text);
            context.SetString(command.X, command.Y, _message, SpikeStyles.Text, command.Width);
        }
    }

    /**
    * <summary>
    * Builds the window layout for the current panel sizes and visibility.
    * </summary>
    * <returns>The layout.</returns>
    */
    private Layout BuildLayout()
    {
        return new Layout("root").SplitRows(
            new Layout("menu").Size(1),
            new Layout("body").SplitColumns(
                new Layout("icons").Size(3),
                new Layout("side").Size(_sideWidth).Visible(_sideVisible),
                new Layout("splitter").Size(1).Visible(_sideVisible),
                new Layout("editor").SplitRows(
                    new Layout("tabs").Size(1),
                    new Layout("text"))),
            new Layout("status").Size(1),
            new Layout("command").Size(1).Visible(_vimMode));
    }

    /**
    * <summary>
    * The height of the editor text area, for paging and scrolling.
    * </summary>
    * <returns>The height in lines.</returns>
    */
    private int EditorHeight()
    {
        return _lastViewport.IsEmpty ? 20 : Math.Max(1, BuildLayout().GetArea(_lastViewport, "text").Height);
    }

    /**
    * <summary>
    * Draws the menu bar and records where each title is.
    * </summary>
    * <param name="context">The render context.</param>
    * <param name="area">The menu bar area.</param>
    */
    private void RenderMenu(RenderContext context, Rectangle area)
    {
        context.SetStyle(area, SpikeStyles.Panel);
        _menuRegions.Clear();
        int x = area.X + 1;
        foreach (string menu in _menus)
        {
            Position end = context.SetString(x, area.Y, $" {menu} ", SpikeStyles.Panel);
            _menuRegions.Add((x, end.X));
            x = end.X;
        }
    }

    /**
    * <summary>
    * Draws the icon bar in the current icon style.
    * </summary>
    * <param name="context">The render context.</param>
    * <param name="area">The icon bar area.</param>
    */
    private void RenderIcons(RenderContext context, Rectangle area)
    {
        context.SetStyle(area, SpikeStyles.Panel);
        string[] icons = _icons[_iconStyle];
        for (int i = 0; i < icons.Length && i < area.Height; i++)
        {
            context.SetString(area.X + 1, area.Y + i, icons[i], i == 0 ? SpikeStyles.Selected : SpikeStyles.Panel);
        }
    }

    /**
    * <summary>
    * Draws the file tree with its title and the selected row.
    * </summary>
    * <param name="context">The render context.</param>
    * <param name="area">The side panel area.</param>
    */
    private void RenderTree(RenderContext context, Rectangle area)
    {
        context.SetStyle(area, SpikeStyles.Panel);
        context.SetString(area.X + 1, area.Y, "EXPLORER", SpikeStyles.Panel with { Decoration = Decoration.Bold }, area.Width - 1);
        for (int i = 0; i < _tree.Length && i + 1 < area.Height; i++)
        {
            Style style = i == _treeSelection ? SpikeStyles.Selected : SpikeStyles.Panel;
            context.SetStyle(new Rectangle(area.X, area.Y + i + 1, area.Width, 1), style);
            context.SetString(area.X + 1, area.Y + i + 1, _tree[i], style, area.Width - 1);
        }
    }

    /**
    * <summary>
    * Draws the tab strip and records where each tab is.
    * </summary>
    * <param name="context">The render context.</param>
    * <param name="area">The tab strip area.</param>
    */
    private void RenderTabs(RenderContext context, Rectangle area)
    {
        context.SetStyle(area, SpikeStyles.Panel);
        _tabRegions.Clear();
        int x = area.X;
        for (int i = 0; i < _documents.Count; i++)
        {
            Style style = i == _activeTab ? SpikeStyles.Selected : SpikeStyles.Panel;
            Position end = context.SetString(x, area.Y, $" {_documents[i].Name} ", style, Math.Max(0, area.Right - x));
            _tabRegions.Add((x, end.X));
            x = end.X + 1;
        }

        // Without the command line (Vim mode off), messages go after the tabs instead
        if (!_vimMode && area.Right - x > 4)
        {
            context.SetString(x + 2, area.Y, _message, SpikeStyles.Dim with { Background = SpikeStyles.PanelBackground }, area.Right - x - 2);
        }
    }

    /**
    * <summary>
    * Draws the status bar: mode, branch, left-truncated path, line and percentage, cursor
    * position, file type, encoding, and the cells changed in the last frame.
    * </summary>
    * <param name="context">The render context.</param>
    * <param name="area">The status bar area.</param>
    */
    private void RenderStatus(RenderContext context, Rectangle area)
    {
        context.SetStyle(area, SpikeStyles.Panel);
        SampleDocument document = _editor.Document!;
        int line = document.CursorLine + 1;
        int percent = document.Lines.Count <= 1 ? 100 : document.CursorLine * 100 / (document.Lines.Count - 1);
        string position = string.Create(CultureInfo.InvariantCulture, $" Ln {line}/{document.Lines.Count} {percent}% │ {line}:{document.CursorColumn + 1} │ {document.FileType} │ UTF-8 LF │ Δ{_lastDiffCount} ");
        string left = _vimMode ? " NORMAL " : string.Empty;
        string branch = $" {_icons[_iconStyle][1]} main ";

        int x = area.X;
        if (left.Length > 0)
        {
            x = context.SetString(x, area.Y, left, SpikeStyles.Mode).X;
        }

        x = context.SetString(x, area.Y, branch, SpikeStyles.Panel).X;

        // The path gets whatever space is left and is truncated from the left
        int pathWidth = Math.Max(0, area.Right - x - position.Length - 1);
        string path = document.Path.Length > pathWidth && pathWidth > 1 ? "…" + document.Path[^(pathWidth - 1)..] : document.Path;
        context.SetString(x + 1, area.Y, path, SpikeStyles.Panel, pathWidth);
        context.SetString(Math.Max(x, area.Right - position.Length), area.Y, position, SpikeStyles.Panel);
    }
}

/**
* <summary>
* A message to show in the status area, sent from background work.
* </summary>
* <param name="Text">The message text.</param>
*/
internal sealed record StatusMessage(string Text) : ApplicationMessage;
