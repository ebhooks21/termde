/**
* WorkbenchRendererTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for drawing workbench snapshots: the regions where the layout puts them,
* their borders and the focus, the panels, the hints, a text view, an editor (its gutter,
* current line, and selections) and the text cursor, the find bar, the status bar,
* notification boxes, the menu bar and the open menu, the open dialog, the theme's styles on
* every part, and screens too small for some parts.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Spectre.Console;
using Termde.Core.Events;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;
using Termde.Tui.Rendering;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="WorkbenchRenderer"/> and <see cref="TuiTheme"/>.
* </summary>
*/
public sealed class WorkbenchRendererTests
{
    /** <summary>When the test notifications were posted.</summary> */
    private static readonly DateTimeOffset Posted = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    /** <summary>A layout of only the editor area and the status bar, as the window was before Phase 3.</summary> */
    private static readonly LayoutPreferences EditorOnly = new() { MenuBar = false, IconBar = false, SidePanel = false };

    /** <summary>The theme service with the workbench's tokens, whose default theme the snapshots are drawn in.</summary> */
    private static readonly ThemeService Themes = new([new WorkbenchThemeTokens()], new EventBus(NullLogger<EventBus>.Instance));

    /**
    * <summary>
    * Every region is drawn where the layout puts it: the menu bar across the top, the icon
    * bar and the side panel with their borders, the editor area, the bottom panel with its
    * title in its top border, the status bar, and the command line. Borders are drawn over
    * their region's style, and the focused region's border in its own token.
    * </summary>
    */
    [Fact]
    public void TheFrameDrawsEveryRegion()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle> { [StyleTokens.SidePanel] = new() { Background = ThemeColor.Indexed(236) } });
        WorkbenchView view = View(
            hints: [StyledLine.Plain("editor")],
            status: new StatusBarView([new StatusItemView("s", "status", StyleTokens.StatusBar, 0, 8)], [], "│"),
            theme: theme,
            sidePanel: new AreaView(null, [StyledLine.Plain("side hint")]),
            bottomPanel: new AreaView(new TextView("output", "Output", 2, 0, [StyledLine.Plain("first"), StyledLine.Plain("second")]), []),
            focus: WorkbenchRegion.BottomPanel);

        CellTerminal screen = Draw(60, 20, view, LayoutPreferences.Default with { BottomPanel = true, CommandLine = true });

        // Menu bar row 0; icon bar columns 0-5 and side panel 6-35 on rows 1-17; editor area 36-59 on rows 1-7,
        // the bottom panel on rows 8-17; status bar row 18; command line row 19
        Assert.Equal(Decoration.Invert, screen.StyleAt(0, 0).Decoration);
        Assert.Equal(Decoration.Invert, screen.StyleAt(59, 0).Decoration);
        Assert.All(Enumerable.Range(1, 17), row => Assert.Equal("     │", screen.Row(row)[..6]));
        Assert.All(Enumerable.Range(1, 17), row => Assert.Equal('│', screen.Row(row)[35]));
        Assert.Equal(new Style(Color.Grey, Color.FromInt32(236), Decoration.None), screen.StyleAt(35, 5));
        Assert.Equal(Color.FromInt32(236), screen.StyleAt(10, 1).Background);
        Assert.Equal("side hint", screen.Row(9).Substring(16, 9));
        Assert.Equal("editor", screen.Row(4).Substring(45, 6));
        Assert.Equal("─ Output " + new string('─', 15), screen.Row(8)[36..]);
        Assert.Equal(Color.Teal, screen.StyleAt(36, 8).Foreground);
        Assert.Equal(Decoration.Bold, screen.StyleAt(38, 8).Decoration);
        Assert.Equal("first", screen.Row(9)[36..]);
        Assert.Equal("second", screen.Row(10)[36..]);
        Assert.Equal(" status", screen.Row(18));
        Assert.Equal(Decoration.Invert, screen.StyleAt(59, 18).Decoration);
        Assert.Equal(Style.Plain, screen.StyleAt(0, 19));
    }

    /** <summary>What the command line says is on its row, in its style, cut at the window's edge.</summary> */
    [Fact]
    public void TheCommandLineIsDrawn()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle> { [StyleTokens.CommandLine] = new() { Background = ThemeColor.Indexed(236) } });
        WorkbenchView view = View(theme: theme) with { CommandLine = StyledLine.Plain("Pattern not found: something long", StyleTokens.Error) };

        CellTerminal screen = Draw(24, 10, view, LayoutPreferences.Default with { CommandLine = true });

        Assert.Equal("Pattern not found: somet", screen.Row(9));
        Assert.Equal(Color.FromInt32(236), screen.StyleAt(0, 9).Background);
        Assert.NotEqual(screen.StyleAt(23, 8).Foreground, screen.StyleAt(0, 9).Foreground);
    }

    /**
    * <summary>
    * The side panel's view shows its title on the panel's first row and its lines below,
    * cut at the panel's border; the side panel's border lights up when it has the focus.
    * </summary>
    */
    [Fact]
    public void TheSidePanelShowsItsViewAndFocus()
    {
        WorkbenchView view = View(
            sidePanel: new AreaView(new TextView("files", "Files", 1, 0, [StyledLine.Plain("a name longer than the side panel is wide")]), []),
            focus: WorkbenchRegion.SidePanel);

        CellTerminal screen = Draw(60, 10, view, LayoutPreferences.Default);

        Assert.Equal(" Files", screen.Row(1)[6..35].TrimEnd());
        Assert.Equal(Decoration.Bold, screen.StyleAt(7, 1).Decoration);
        Assert.Equal("a name longer than the side p", screen.Row(2)[6..35]);
        Assert.Equal('│', screen.Row(2)[35]);
        Assert.Equal(Color.Teal, screen.StyleAt(35, 2).Foreground);
        Assert.Equal(Color.Grey, screen.StyleAt(5, 2).Foreground);
    }

    /**
    * <summary>
    * A tree in the side panel draws its rows under its title, each cut at the panel's
    * border, the selected one's highlight across the whole row under its text.
    * </summary>
    */
    [Fact]
    public void ATreeDrawsItsRowsWithTheSelectionAcrossTheRow()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle>
        {
            [StyleTokens.TreeSelected] = new() { Background = ThemeColor.Indexed(24) },
        });
        TreeView tree = new("files", "Files", 2, 0,
        [
            new TreeRow(new StyledLine([new StyledSpan("▾ ", StyleTokens.Tree), new StyledSpan("src")]), StyleTokens.Default),
            new TreeRow(new StyledLine([new StyledSpan("    ", StyleTokens.Tree), new StyledSpan("a file name longer than the side panel")]), StyleTokens.TreeSelected),
        ],
        1);
        WorkbenchView view = View(sidePanel: new AreaView(tree, []), focus: WorkbenchRegion.SidePanel, theme: theme);

        CellTerminal screen = Draw(60, 10, view, LayoutPreferences.Default);

        Assert.Equal(" Files", screen.Row(1)[6..35].TrimEnd());
        Assert.Equal("▾ src", screen.Row(2)[6..35].TrimEnd());
        Assert.Equal("    a file name longer than t", screen.Row(3)[6..35]);
        Assert.Equal(Style.Plain, screen.StyleAt(30, 2));
        Assert.Equal(Color.FromInt32(24), screen.StyleAt(6, 3).Background);
        Assert.Equal(Color.FromInt32(24), screen.StyleAt(34, 3).Background);
        Assert.Equal('│', screen.Row(3)[35]);
    }

    /**
    * <summary>
    * The icon bar draws its entries from its top, one every two rows while they fit, each
    * icon centered with its row in the entry's token: the active entry's in its token, and
    * the selected entry's in the selection's token over its own; the icon bar's border
    * lights up while it has the focus.
    * </summary>
    */
    [Fact]
    public void TheIconBarDrawsItsEntries()
    {
        IconBarView iconBar = new(
        [
            new IconBarItem("explorer", "Explorer", "≡", IsActive: true),
            new IconBarItem("sourceControl", "Source Control", "±", IsActive: false),
            new IconBarItem("third", "Third", "T", IsActive: false),
        ],
        Selected: 1);
        WorkbenchView view = View(iconBar: iconBar, focus: WorkbenchRegion.IconBar);

        CellTerminal screen = Draw(60, 6, view, LayoutPreferences.Default);

        // The icon bar's content is columns 0 to 4 of rows 1 to 4, each icon in column 2: room for two entries
        Assert.Equal(["  ≡  │", "     │", "  ±  │", "     │"], Enumerable.Range(1, 4).Select(row => screen.Row(row)[..6]));
        Assert.All(Enumerable.Range(0, 5), column => Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Bold), screen.StyleAt(column, 1)));
        Assert.All(Enumerable.Range(0, 5), column => Assert.Equal(new Style(Color.Grey, Color.Default, Decoration.Invert), screen.StyleAt(column, 3)));
        Assert.Equal(Style.Plain, screen.StyleAt(2, 2));
        Assert.Equal(Color.Teal, screen.StyleAt(5, 3).Foreground);

        CellTerminal unfocused = Draw(60, 6, View(iconBar: iconBar with { Selected = -1 }), LayoutPreferences.Default);
        Assert.Equal(new Style(Color.Grey, Color.Default, Decoration.None), unfocused.StyleAt(2, 3));
        Assert.Equal(Color.Grey, unfocused.StyleAt(5, 3).Foreground);
    }

    /** <summary>The list of completions covers the text, with the selected row in its style and its place in the border, and the box beside it.</summary> */
    [Fact]
    public void CompletionsAreDrawn()
    {
        CompletionView completion = new(
            new CellRectangle(3, 2, 14, 4),
            [
                new CompletionRowView(new StyledLine([new StyledSpan(" f "), new StyledSpan("ab", StyleTokens.CompletionMatch), new StyledSpan("s      ")]), IsSelected: false),
                new CompletionRowView(StyledLine.Plain(" f absolute "), IsSelected: true),
            ],
            First: 4,
            Count: 9,
            new CompletionDetailsView(new CellRectangle(17, 2, 10, 3), [StyledLine.Plain("Good")]));
        WorkbenchView view = View(hints: [.. Enumerable.Range(0, 8).Select(_ => StyledLine.Plain(new string('#', 40)))]) with { Completion = completion };

        CellTerminal screen = Draw(40, 10, view);

        Assert.Equal(
            [
                "┌────────────┐┌────────┐",
                "│ f abs      ││ Good   │",
                "│ f absolute │└────────┘",
            ],
            Enumerable.Range(2, 3).Select(row => screen.Row(row).PadRight(40).Substring(3, 24)));
        Assert.Equal("└────── 6/9 ─┘"[..7], screen.Row(5).PadRight(40).Substring(3, 7));
        Assert.Contains(" 6/9 ┘", screen.Row(5), StringComparison.Ordinal);
        Assert.Equal(new Style(Color.Teal, Color.Default, Decoration.Bold), screen.StyleAt(7, 3));
        Assert.All(Enumerable.Range(4, 12), column => Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Invert), screen.StyleAt(column, 4)));
    }

    /** <summary>The box of text by the cursor is drawn over the regions, its last line in view and how many there are in its border.</summary> */
    [Fact]
    public void ANoteIsDrawn()
    {
        NoteView note = new(new CellRectangle(3, 2, 14, 4), [new StyledLine([new StyledSpan("f("), new StyledSpan("int a", StyleTokens.CompletionMatch), new StyledSpan(")")]), StyledLine.Plain("Good")], First: 1, Count: 5);
        WorkbenchView view = View(hints: [.. Enumerable.Range(0, 8).Select(_ => StyledLine.Plain(new string('#', 40)))]) with { Note = note };

        CellTerminal screen = Draw(40, 10, view);

        Assert.Equal(["┌────────────┐", "│ f(int a)   │", "│ Good       │", "└─────── 3/5 ┘"], Enumerable.Range(2, 4).Select(row => screen.Row(row).PadRight(40).Substring(3, 14)));
        Assert.Equal(new Style(Color.Teal, Color.Default, Decoration.Bold), screen.StyleAt(7, 3));
    }

    /**
    * <summary>
    * The menu bar draws the menus' titles where the core put them, over the bar's style with
    * each mnemonic underlined, and the open menu's title in the menu's style; the open menu
    * is a box over what is below it, with a line between groups, each item's title and keys
    * in their columns, the selected row in its style from border to border, and disabled
    * items in theirs.
    * </summary>
    */
    [Fact]
    public void TheMenuBarDrawsItsTitlesAndTheOpenMenu()
    {
        MenuBarView bar = new(
            [new MenuTitleView("file", "File", 0, 0, 6), new MenuTitleView("edit", "Edit", 0, 6, 6), new MenuTitleView("vcs", "VCS", 2, 12, 5)],
            new MenuView(
                "edit",
                new CellRectangle(6, 1, 20, 6),
                8,
                17,
                [
                    new MenuRowView(MenuRowKind.Item, "Undo", "ctrl+z", IsEnabled: true, IsSelected: true),
                    MenuRowView.Separator,
                    new MenuRowView(MenuRowKind.Item, "Redo", "ctrl+y", IsEnabled: false, IsSelected: false),
                    new MenuRowView(MenuRowKind.Item, "Cut", string.Empty, IsEnabled: true, IsSelected: false),
                ]));
        WorkbenchView view = View(hints: [.. Enumerable.Range(0, 8).Select(_ => StyledLine.Plain(new string('#', 40)))], menuBar: bar);

        CellTerminal screen = Draw(40, 10, view, EditorOnly with { MenuBar = true });

        Assert.Equal(" File  Edit  VCS", screen.Row(0));
        Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Invert | Decoration.Underline), screen.StyleAt(1, 0));
        Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Invert), screen.StyleAt(2, 0));
        Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Invert | Decoration.Underline), screen.StyleAt(15, 0));
        Assert.All(Enumerable.Range(6, 6), column => Assert.Equal(Style.Plain, screen.StyleAt(column, 0)));

        Assert.Equal(
            [
                "┌──────────────────┐",
                "│ Undo     ctrl+z  │",
                "├──────────────────┤",
                "│ Redo     ctrl+y  │",
                "│ Cut              │",
                "└──────────────────┘",
            ],
            Enumerable.Range(1, 6).Select(row => screen.Row(row).Substring(6, 20)));
        Assert.Equal(new string('#', 6), screen.Row(2)[..6]);
        Assert.Equal(new string('#', 14), screen.Row(2)[26..]);

        // The border in the border's style; the selected row from border to border
        Assert.Equal(new Style(Color.Grey, Color.Default, Decoration.None), screen.StyleAt(6, 2));
        Assert.All(Enumerable.Range(7, 18), column => Assert.True(screen.StyleAt(column, 2).Decoration.HasFlag(Decoration.Invert)));
        Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Invert | Decoration.Bold), screen.StyleAt(17, 2));
        Assert.Equal(new Style(Color.Grey, Color.Default, Decoration.None), screen.StyleAt(8, 4));
        Assert.Equal(new Style(Color.Grey, Color.Default, Decoration.None), screen.StyleAt(17, 4));
        Assert.Equal(Style.Plain, screen.StyleAt(8, 5));
    }

    /**
    * <summary>
    * The open dialog is a box over everything, notifications included: its border, title,
    * and lines across in the border's style, its text field after its mark, and its items,
    * the selected one from border to border in the selection's style with the matched
    * characters and the description in theirs. The cursor shows in its field, though a
    * notification is under it.
    * </summary>
    */
    [Fact]
    public void TheDialogIsDrawnOverEverything()
    {
        Notification[] notifications = [new Notification(NotificationSeverity.Information, string.Concat(Enumerable.Repeat("covered ", 30)), null, Posted)];
        DialogView dialog = new(
            DialogKind.PickList,
            new CellRectangle(5, 3, 30, 7),
            "Open",
            [new DialogLineView(4, StyledLine.Plain("> ", StyleTokens.DialogBorder))],
            new DialogFieldView(9, 4, 24, "rea", IsPlaceholder: false),
            [
                new DialogItemView(6, new StyledLine([new StyledSpan("READ", StyleTokens.DialogMatch), new StyledSpan("ME.md"), new StyledSpan("  docs", StyleTokens.Muted)]), IsSelected: true),
                new DialogItemView(7, StyledLine.Plain("thread.md"), IsSelected: false),
            ],
            [],
            [5]);
        WorkbenchView view = View(
            hints: [.. Enumerable.Range(0, 12).Select(_ => StyledLine.Plain(new string('#', 40)))],
            notifications: notifications,
            cursor: new CursorView(12, 4, CursorShape.Bar, Blinking: true)) with { Dialog = dialog };

        CellTerminal screen = Draw(40, 12, view);

        Assert.Equal(
            [
                "┌─ Open ─────────────────────┐",
                "│ > rea                      │",
                "├────────────────────────────┤",
                "│ README.md  docs            │",
                "│ thread.md                  │",
                "│                            │",
                "└────────────────────────────┘",
            ],
            Enumerable.Range(3, 7).Select(row => screen.Row(row).Substring(5, 30)));
        Assert.Equal(new string('#', 40), screen.Row(2));
        Assert.StartsWith("#╭", screen.Row(3), StringComparison.Ordinal);

        // The border and the field's mark in the border's style, the field in the dialog's
        Assert.Equal(Color.Teal, screen.StyleAt(5, 3).Foreground);
        Assert.Equal(Color.Teal, screen.StyleAt(8, 3).Foreground);
        Assert.Equal(Color.Teal, screen.StyleAt(7, 4).Foreground);
        Assert.Equal(Style.Plain, screen.StyleAt(9, 4));

        // The selected row from border to border, its matches and description in their styles
        Assert.All(Enumerable.Range(6, 28), column => Assert.True(screen.StyleAt(column, 6).Decoration.HasFlag(Decoration.Invert)));
        Assert.Equal(new Style(Color.Teal, Color.Default, Decoration.Invert | Decoration.Bold), screen.StyleAt(7, 6));
        Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Invert), screen.StyleAt(11, 6));
        Assert.Equal(new Style(Color.Grey, Color.Default, Decoration.Invert), screen.StyleAt(18, 6));
        Assert.Equal(Style.Plain, screen.StyleAt(7, 7));
        Assert.Equal(new Spectre.Tui.Position(12, 4), screen.Cursor);
    }

    /**
    * <summary>
    * A pick list with a preview draws a line down the box, joining the line under the filter
    * and the bottom border, its selected row filled from the left border up to that line,
    * its rows cut before it, and the preview's lines at the right in their styles; a box with
    * no row for them draws no line down it.
    * </summary>
    */
    [Fact]
    public void APickListDrawsItsPreviewBesideItsRows()
    {
        DialogView dialog = new(
            DialogKind.PickList,
            new CellRectangle(0, 0, 30, 6),
            "Go",
            [new DialogLineView(1, StyledLine.Plain("> ", StyleTokens.DialogBorder))],
            new DialogFieldView(4, 1, 24, "a", IsPlaceholder: false),
            [
                new DialogItemView(3, StyledLine.Plain("alpha/beta/gamma.txt"), IsSelected: true),
                new DialogItemView(4, StyledLine.Plain("a.txt"), IsSelected: false),
            ],
            [],
            [2],
            new DialogPreviewView(14, new CellRectangle(16, 3, 12, 2), [new StyledLine([new StyledSpan("let", StyleTokens.Muted), new StyledSpan(" x = 1;")]), StyledLine.Plain("x")]));

        CellTerminal screen = Draw(30, 6, View() with { Dialog = dialog });

        Assert.Equal(
            [
                "┌─ Go ───────────────────────┐",
                "│ > a                        │",
                "├─────────────┬──────────────┤",
                "│ alpha/beta/ │ let x = 1;   │",
                "│ a.txt       │ x            │",
                "└─────────────┴──────────────┘",
            ],
            Enumerable.Range(0, 6).Select(row => screen.Row(row)));
        Assert.All(Enumerable.Range(1, 13), column => Assert.True(screen.StyleAt(column, 3).Decoration.HasFlag(Decoration.Invert)));
        Assert.Equal(Color.Teal, screen.StyleAt(14, 3).Foreground);
        Assert.Equal(Color.Teal, screen.StyleAt(14, 2).Foreground);
        Assert.Equal(Color.Grey, screen.StyleAt(16, 3).Foreground);
        Assert.Equal(Style.Plain, screen.StyleAt(20, 3));

        // A box with no row below the line under its filter draws no line down it, inside or out
        DialogView flat = dialog with { Bounds = new CellRectangle(0, 0, 30, 3), Items = [] };
        screen = Draw(30, 6, View() with { Dialog = flat });
        Assert.Equal(["┌─ Go ───────────────────────┐", "│ > a                        │", "└────────────────────────────┘"], Enumerable.Range(0, 3).Select(row => screen.Row(row)));
        Assert.False("┬│┴".Contains(screen.Row(3).PadRight(30)[14], StringComparison.Ordinal), screen.Row(3));
    }

    /**
    * <summary>
    * A confirmation's buttons are drawn where the core put them, the selected one in the
    * selection's style, and its message in the dialog's.
    * </summary>
    */
    [Fact]
    public void AConfirmationDrawsItsButtons()
    {
        DialogView dialog = new(
            DialogKind.Confirmation,
            new CellRectangle(2, 1, 26, 5),
            "Sure?",
            [new DialogLineView(2, StyledLine.Plain("Quit now?"))],
            null,
            [],
            [new DialogButtonView("yes", "[ Yes ]", 6, 4, 7, IsSelected: true), new DialogButtonView("no", "[ No ]", 15, 4, 6, IsSelected: false)],
            []);

        CellTerminal screen = Draw(30, 8, View() with { Dialog = dialog });

        Assert.Equal(
            [
                "┌─ Sure? ────────────────┐",
                "│ Quit now?              │",
                "│                        │",
                "│   [ Yes ]  [ No ]      │",
                "└────────────────────────┘",
            ],
            Enumerable.Range(1, 5).Select(row => screen.Row(row).Substring(2, 26)));
        Assert.All(Enumerable.Range(6, 7), column => Assert.Equal(Decoration.Invert, screen.StyleAt(column, 4).Decoration));
        Assert.Equal(Style.Plain, screen.StyleAt(15, 4));
        Assert.Equal(Style.Plain, screen.StyleAt(4, 2));
        Assert.Null(screen.Cursor);
    }

    /**
    * <summary>
    * The hints are centered line by line in the editor area, in their tokens' styles.
    * </summary>
    */
    [Fact]
    public void TheHintsAreCenteredInTheEditorArea()
    {
        WorkbenchView view = View(hints:
        [
            StyledLine.Plain("termde 1.0", StyleTokens.Heading),
            StyledLine.Empty,
            new StyledLine([new StyledSpan("Quit", StyleTokens.Muted), new StyledSpan("  "), new StyledSpan("ctrl+q", StyleTokens.Keys)]),
        ]);

        CellTerminal screen = Draw(40, 10, view);

        // 9 rows of editor area, 3 lines from row 3
        Assert.Equal(new string(' ', 15) + "termde 1.0", screen.Row(3));
        Assert.Equal(new string(' ', 14) + "Quit  ctrl+q", screen.Row(5));
        Assert.Equal(Decoration.Bold, screen.StyleAt(15, 3).Decoration);
        Assert.Equal(Color.Grey, screen.StyleAt(14, 5).Foreground);
        Assert.Equal(Decoration.Bold, screen.StyleAt(20, 5).Decoration);
    }

    /**
    * <summary>
    * A text view shows its visible lines below the tab strip's row, cut at the right edge,
    * in their tokens' styles.
    * </summary>
    */
    [Fact]
    public void ATextViewShowsItsLines()
    {
        TextView text = new("test", "Test", 10, 2, [StyledLine.Plain("line 2 is longer than the screen is wide", StyleTokens.Error), StyledLine.Plain("line 3")]);
        WorkbenchView view = View(active: text);

        CellTerminal screen = Draw(30, 6, view);

        Assert.Equal(string.Empty, screen.Row(0));
        Assert.Equal("line 2 is longer than the scre", screen.Row(1));
        Assert.Equal("line 3", screen.Row(2));
        Assert.Equal(string.Empty, screen.Row(3));
        Assert.Equal(Color.Maroon, screen.StyleAt(0, 1).Foreground);
    }

    /**
    * <summary>
    * The tab strip shows each tab where the core put it: a space, the title, the disk mark
    * in its token, and the button between spaces, the modified marker in its token; the
    * active tab in its token, over the strip's.
    * </summary>
    */
    [Fact]
    public void TheTabStripShowsEachTabWithItsMarkAndButton()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle>
        {
            [StyleTokens.Tabs] = new() { Background = ThemeColor.Indexed(235) },
            [StyleTokens.TabsModified] = new() { Foreground = ThemeColor.Red },
        });
        TabStripView tabs = new(
        [
            new TabView("editor.1", "a.cs", string.Empty, "●", IsModified: true, IsActive: true, 0, 8),
            new TabView("editor.2", "b.cs", "(deleted)", "×", IsModified: false, IsActive: false, 8, 18),
        ],
        0,
        0,
        "‹",
        "›");
        WorkbenchView view = View(active: new TextView("editor.1", "a.cs", 0, 0, []), theme: theme, tabs: tabs);

        CellTerminal screen = Draw(40, 6, view);

        Assert.Equal(" a.cs ●  b.cs (deleted) ×", screen.Row(0));
        Assert.Equal(Decoration.Invert | Decoration.Bold, screen.StyleAt(1, 0).Decoration);
        Assert.Equal(new Style(Color.Maroon, Color.FromInt32(235), Decoration.Invert | Decoration.Bold), screen.StyleAt(6, 0));
        Assert.Equal(new Style(Color.Default, Color.FromInt32(235), Decoration.None), screen.StyleAt(9, 0));
        Assert.Equal(new Style(Color.Olive, Color.FromInt32(235), Decoration.None), screen.StyleAt(14, 0));
        Assert.Equal(new Style(Color.Default, Color.FromInt32(235), Decoration.None), screen.StyleAt(24, 0));
        Assert.Equal(Color.FromInt32(235), screen.StyleAt(39, 0).Background);
    }

    /**
    * <summary>
    * While tabs are hidden, the strip's first and last cells are the scroll buttons, each
    * shown while tabs are hidden on its side, and a tab wider than the room left is cut
    * before the last cell.
    * </summary>
    */
    [Fact]
    public void AnOverflowingStripShowsItsScrollButtons()
    {
        TabStripView before = new([new TabView("b", "b.cs", string.Empty, "×", false, true, 1, 8), new TabView("c", "c.cs", string.Empty, "×", false, false, 9, 8)], 1, 0, "‹", "›");
        TabStripView cut = new([new TabView("a", "a-very-long-file-name.cs", string.Empty, "×", false, true, 1, 29)], 1, 1, "‹", "›");

        Assert.Equal("‹ b.cs ×  c.cs ×", Draw(20, 4, View(active: new TextView("b", "b.cs", 0, 0, []), tabs: before)).Row(0));
        Assert.Equal("‹ a-very-long-file-›", Draw(20, 4, View(active: new TextView("a", "a", 0, 0, []), tabs: cut)).Row(0));
    }

    /**
    * <summary>
    * An editor shows its rows below the tab strip's row, each with its gutter in the
    * gutter's token down the whole left side and its text over its highlight, which reaches
    * the right edge, with selected text over the highlight; and the text cursor where the
    * snapshot puts it.
    * </summary>
    */
    [Fact]
    public void AnEditorShowsGutterTextAndCursor()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle>
        {
            [StyleTokens.EditorGutter] = new() { Background = ThemeColor.Indexed(235) },
            [StyleTokens.EditorCurrentLine] = new() { Background = ThemeColor.Indexed(236) },
        });
        EditorView editor = new("editor.1", "a.txt", 2, 0, 6,
        [
            new EditorRow(new StyledLine([new StyledSpan("  "), new StyledSpan("  1", StyleTokens.EditorLineNumber), new StyledSpan(" ")]), StyledLine.Plain("first"), StyleTokens.Default),
            new EditorRow(
                new StyledLine([new StyledSpan("  "), new StyledSpan("  2", StyleTokens.EditorLineNumberCurrent), new StyledSpan(" ")]),
                new StyledLine([new StyledSpan("se"), new StyledSpan("cond", StyleTokens.EditorSelection)]),
                StyleTokens.EditorCurrentLine),
        ],
        new TextPosition(1, 5),
        6);
        WorkbenchView view = View(active: editor, theme: theme, cursor: new CursorView(12, 2, CursorShape.Bar, Blinking: true));

        CellTerminal screen = Draw(30, 6, view);

        Assert.Equal(string.Empty, screen.Row(0));
        Assert.Equal(["    1 first", "    2 second", string.Empty], Enumerable.Range(1, 3).Select(screen.Row));
        Assert.Equal(new Style(Color.Grey, Color.FromInt32(235), Decoration.None), screen.StyleAt(4, 1));
        Assert.Equal(new Style(Color.Default, Color.FromInt32(235), Decoration.None), screen.StyleAt(4, 2));
        Assert.Equal(Color.FromInt32(235), screen.StyleAt(0, 4).Background);
        Assert.Equal(Style.Plain, screen.StyleAt(8, 1));
        Assert.Equal(new Style(Color.Default, Color.FromInt32(236), Decoration.None), screen.StyleAt(6, 2));
        Assert.Equal(new Style(Color.Default, Color.FromInt32(236), Decoration.Invert), screen.StyleAt(8, 2));
        Assert.Equal(new Style(Color.Default, Color.FromInt32(236), Decoration.None), screen.StyleAt(29, 2));
        Assert.Equal(Style.Plain, screen.StyleAt(29, 1));
        Assert.Equal(new Spectre.Tui.Position(12, 2), screen.Cursor);
    }

    /** <summary>A mark is laid over the text's own style, and the selection's under it.</summary> */
    [Fact]
    public void MarksAreOverTheText()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle>());
        EditorView editor = new("editor.1", "a.txt", 1, 0, 6,
        [
            new EditorRow(
                StyledLine.Plain("    1 "),
                new StyledLine(
                [
                    new StyledSpan("used", StyleTokens.Error) { Mark = StyleTokens.EditorDiagnosticUnnecessary },
                    new StyledSpan("old", StyleTokens.EditorSelection) { Mark = StyleTokens.EditorDiagnosticDeprecated },
                    new StyledSpan("rest", StyleTokens.Error),
                ]),
                StyleTokens.Default),
        ],
        new TextPosition(0, 0),
        6);

        CellTerminal screen = Draw(30, 6, View(active: editor, theme: theme));

        Assert.Equal("    1 usedoldrest", screen.Row(1));
        Assert.Equal(new Style(Color.Maroon, Color.Default, Decoration.Dim), screen.StyleAt(6, 1));
        Assert.Equal(new Style(Color.Default, Color.Default, Decoration.Invert | Decoration.Strikethrough), screen.StyleAt(10, 1));
        Assert.Equal(new Style(Color.Maroon, Color.Default, Decoration.None), screen.StyleAt(13, 1));
    }

    /**
    * <summary>
    * The find bar is drawn where the core laid it out, over the editor's colors: a line with
    * the status on it, each field's label and its underlined cells with a selected text in
    * reverse video, a toggle that is on in reverse video and one that is off muted, the part
    * the keyboard is on in bold and underlined over its own style, and the buttons.
    * </summary>
    */
    [Fact]
    public void TheFindBarIsDrawnWhereTheCoreLaidItOut()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle>
        {
            [StyleTokens.Editor] = new() { Background = ThemeColor.Indexed(235) },
        });
        Color background = Color.FromInt32(235);
        FindBarView bar = new(
            new CellRectangle(0, 4, 40, 3),
            StyledLine.Plain(" 1 of 3 "),
            [new FindFieldView("query", "Find", 1, 9, 5, 14, "abc", true), new FindFieldView("replacement", "Replace", 1, 9, 6, 14, "x", false)],
            [
                new FindButtonView("matchCase", " Aa ", 24, 5, true, false),
                new FindButtonView("wholeWord", " ab ", 28, 5, false, false),
                new FindButtonView("regex", " .* ", 32, 5, false, true),
                new FindButtonView("close", " × ", 36, 5, null, false),
                new FindButtonView("replace", " Replace ", 24, 6, null, false),
                new FindButtonView("replaceAll", " All ", 33, 6, null, false),
            ]);
        WorkbenchView view = View(active: new TextView("view", "View", 1, 0, [StyledLine.Plain("text")]), theme: theme);
        view = view with { Editor = view.Editor with { Find = bar } };

        CellTerminal screen = Draw(40, 8, view);

        Assert.Equal("── 1 of 3 " + new string('─', 30), screen.Row(4));
        Assert.Equal(" Find    abc" + new string(' ', 13) + "Aa  ab  .*  ×", screen.Row(5));
        Assert.Equal(" Replace x" + new string(' ', 15) + "Replace  All", screen.Row(6));
        Assert.Equal(new Style(Color.Grey, background, Decoration.None), screen.StyleAt(0, 4));
        Assert.Equal(new Style(Color.Default, background, Decoration.None), screen.StyleAt(3, 4));
        Assert.Equal(new Style(Color.Default, background, Decoration.None), screen.StyleAt(1, 5));
        Assert.Equal(new Style(Color.Default, background, Decoration.Underline | Decoration.Invert), screen.StyleAt(9, 5));
        Assert.Equal(new Style(Color.Default, background, Decoration.Underline), screen.StyleAt(20, 5));
        Assert.Equal(new Style(Color.Default, background, Decoration.None), screen.StyleAt(23, 5));
        Assert.Equal(new Style(Color.Default, background, Decoration.Invert), screen.StyleAt(25, 5));
        Assert.Equal(new Style(Color.Grey, background, Decoration.None), screen.StyleAt(29, 5));
        Assert.Equal(new Style(Color.Grey, background, Decoration.Bold | Decoration.Underline), screen.StyleAt(33, 5));
        Assert.Equal(new Style(Color.Default, background, Decoration.None), screen.StyleAt(37, 5));
        Assert.Equal(new Style(Color.Default, background, Decoration.Underline), screen.StyleAt(9, 6));
        Assert.Equal("text", screen.Row(1));
    }

    /**
    * <summary>
    * The text cursor stays hidden where a notification covers it.
    * </summary>
    */
    [Fact]
    public void NotificationsHideTheCursorUnderThem()
    {
        Notification[] notifications = [new Notification(NotificationSeverity.Information, "covering the cursor", null, Posted)];

        CellTerminal covered = Draw(40, 8, View(notifications: notifications, cursor: new CursorView(30, 5, CursorShape.Block, Blinking: false)));
        CellTerminal clear = Draw(40, 8, View(notifications: notifications, cursor: new CursorView(2, 1, CursorShape.Block, Blinking: false)));

        Assert.Null(covered.Cursor);
        Assert.Equal(new Spectre.Tui.Position(2, 1), clear.Cursor);
    }

    /**
    * <summary>
    * The status bar fills the last row in reverse video, with each segment where the core
    * put it, padded by a space and in its token over the bar's, and the separators in the
    * bar's style.
    * </summary>
    */
    [Fact]
    public void TheStatusBarFillsTheLastRow()
    {
        WorkbenchView view = View(status: new StatusBarView(
        [
            new StatusItemView("left", "message", StyleTokens.StatusBarMessage, 0, 9),
            new StatusItemView("right.a", "ctrl+k", StyleTokens.StatusBarPendingKeys, 18, 8),
            new StatusItemView("right.b", "x", StyleTokens.StatusBar, 27, 3),
        ],
            [26],
            "│"));

        CellTerminal screen = Draw(30, 4, view);

        Assert.Equal(" message" + new string(' ', 10) + " ctrl+k │ x", screen.Row(3));
        Assert.All(Enumerable.Range(0, 30), x => Assert.True(screen.StyleAt(x, 3).Decoration.HasFlag(Decoration.Invert)));
        Assert.Equal(Decoration.Invert | Decoration.Bold, screen.StyleAt(1, 3).Decoration);
        Assert.Equal(Decoration.Invert, screen.StyleAt(26, 3).Decoration);
        Assert.Equal(Decoration.Invert, screen.StyleAt(28, 3).Decoration);
    }

    /**
    * <summary>
    * Notifications are boxes above the status bar's right end, the newest lowest, with the
    * severity (and source) in the border, the message wrapped at words, and nothing from
    * behind showing through.
    * </summary>
    */
    [Fact]
    public void NotificationsStackAboveTheStatusBar()
    {
        WorkbenchView view = View(
            hints: [.. Enumerable.Range(0, 11).Select(_ => StyledLine.Plain(new string('#', 40)))],
            notifications:
            [
                new Notification(NotificationSeverity.Warning, "Older.", null, Posted),
                new Notification(NotificationSeverity.Error, "The newest message is long enough to wrap onto a second line.", "Config", Posted),
            ]);

        CellTerminal screen = Draw(40, 12, view);

        // 11 rows of editor area; boxes 38 wide at column 1 with 34 columns of text; the newest 4 rows tall at rows 7 to 10
        Assert.Equal(new string('#', 40), screen.Row(3));
        Assert.Equal("#" + Top(" Warning ") + "#", screen.Row(4));
        Assert.Equal("#│ " + "Older.".PadRight(34) + " │#", screen.Row(5));
        Assert.Equal("#╰" + new string('─', 36) + "╯#", screen.Row(6));
        Assert.Equal("#" + Top(" Error: Config ") + "#", screen.Row(7));
        Assert.Equal("#│ " + "The newest message is long enough".PadRight(34) + " │#", screen.Row(8));
        Assert.Equal("#│ " + "to wrap onto a second line.".PadRight(34) + " │#", screen.Row(9));
        Assert.Equal("#╰" + new string('─', 36) + "╯#", screen.Row(10));
        Assert.Equal(Color.Maroon, screen.StyleAt(1, 7).Foreground);
        Assert.Equal(Color.Olive, screen.StyleAt(1, 4).Foreground);

        static string Top(string title)
        {
            return "╭─" + title + new string('─', 38 - 3 - title.Length) + "╮";
        }
    }

    /**
    * <summary>
    * Screens too small for some parts draw what fits without failing.
    * </summary>
    * <param name="width">The screen's columns.</param>
    * <param name="height">The screen's rows.</param>
    */
    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 1)]
    [InlineData(20, 2)]
    [InlineData(15, 5)]
    [InlineData(200, 3)]
    public void SmallScreensDrawWhatFits(int width, int height)
    {
        Notification notification = new(NotificationSeverity.Information, "A notification.", null, Posted);
        StatusBarView status = new([new StatusItemView("s", "status", StyleTokens.StatusBar, 12, 8)], [11], "│");
        IconBarView iconBar = new([new IconBarItem("explorer", "Explorer", "≡", IsActive: true)], Selected: 0);
        WorkbenchView hints = View(hints: [StyledLine.Plain("hint")], status: status, notifications: [notification], iconBar: iconBar);
        WorkbenchView text = View(active: new TextView("t", "Title", 3, 0, [StyledLine.Plain("a"), StyledLine.Plain("b")]), status: status, notifications: [notification]);

        LayoutPreferences everything = LayoutPreferences.Default with { BottomPanel = true, CommandLine = true };
        foreach (WorkbenchView view in (WorkbenchView[])[hints, text, hints with { Focus = WorkbenchRegion.SidePanel }])
        {
            Draw(width, height, view);
            Draw(width, height, view, everything);
        }
    }

    /**
    * <summary>
    * A theme colors every part: the editor area's empty cells and the text in it, the status
    * bar and its segments, and the notification boxes; text keeps the background of the
    * area it is in.
    * </summary>
    */
    [Fact]
    public void TheThemeColorsEveryPart()
    {
        Theme theme = Themes.CreateTheme("test", new Dictionary<string, ThemeStyle>
        {
            [StyleTokens.Editor] = new() { Foreground = ThemeColor.Rgb(0xdd, 0xdd, 0xdd), Background = ThemeColor.Rgb(0x1b, 0x1e, 0x28) },
            [StyleTokens.StatusBar] = new() { Foreground = ThemeColor.Black, Background = ThemeColor.Blue },
            [StyleTokens.Error] = new() { Foreground = ThemeColor.Rgb(0xff, 0x55, 0x55), Bold = true },
            [StyleTokens.Notification] = new() { Background = ThemeColor.Indexed(236) },
        });
        Color editor = new(0x1b, 0x1e, 0x28);
        Color error = new(0xff, 0x55, 0x55);
        WorkbenchView view = View(
            hints: [new StyledLine([new StyledSpan("plain "), new StyledSpan("error", StyleTokens.Error)])],
            status: new StatusBarView([new StatusItemView("left", "failed", StyleTokens.Error, 0, 8)], [], "│"),
            notifications: [new Notification(NotificationSeverity.Error, "Bad.", null, Posted)],
            theme: theme);

        CellTerminal screen = Draw(40, 12, view);

        // The hint is centered on row 5; the notification box takes rows 8 to 10 at columns 1 to 38
        Assert.Equal(new Style(new Color(0xdd, 0xdd, 0xdd), editor, Decoration.None), screen.StyleAt(0, 0));
        Assert.Equal(new Style(new Color(0xdd, 0xdd, 0xdd), editor, Decoration.None), screen.StyleAt(14, 5));
        Assert.Equal(new Style(error, editor, Decoration.Bold), screen.StyleAt(20, 5));
        Assert.Equal(new Style(new Color(0xdd, 0xdd, 0xdd), editor, Decoration.None), screen.StyleAt(39, 5));
        Assert.Equal(new Style(Color.Black, Color.Navy, Decoration.None), screen.StyleAt(30, 11));
        Assert.Equal(new Style(error, Color.Navy, Decoration.Bold), screen.StyleAt(1, 11));
        Assert.Equal(new Style(Color.Default, Color.FromInt32(236), Decoration.None), screen.StyleAt(5, 9));
        Assert.Equal(new Style(Color.Maroon, Color.FromInt32(236), Decoration.None), screen.StyleAt(1, 8));
        Assert.Equal(new Style(new Color(0xdd, 0xdd, 0xdd), editor, Decoration.None), screen.StyleAt(39, 9));
    }

    /**
    * <summary>
    * Theme styles become Spectre.Tui styles: palette colors stay palette colors, exact colors
    * stay exact, attributes become decorations, and what a style leaves unset is the
    * terminal's default.
    * </summary>
    */
    [Fact]
    public void ThemeStylesBecomeSpectreStyles()
    {
        ThemeStyle everything = new()
        {
            Foreground = ThemeColor.Indexed(208),
            Background = ThemeColor.Rgb(1, 2, 3),
            Bold = true,
            Dim = true,
            Italic = true,
            Underline = true,
            Strikethrough = true,
            Reverse = true,
        };

        Assert.Equal(
            new Style(Color.FromInt32(208), new Color(1, 2, 3), Decoration.Bold | Decoration.Dim | Decoration.Italic | Decoration.Underline | Decoration.Strikethrough | Decoration.Invert),
            TuiTheme.ToStyle(everything));
        Assert.Equal(Style.Plain, TuiTheme.ToStyle(new ThemeStyle { Foreground = ThemeColor.Default, Bold = false }));
        Assert.Equal(Color.Grey, TuiTheme.ToColor(ThemeColor.BrightBlack));
        Assert.Equal(Color.Default, TuiTheme.ToColor(null));
    }

    /**
    * <summary>
    * Tokens the theme does not know draw like the token they extend, or in the style of the
    * area they are in; each theme is converted once.
    * </summary>
    */
    [Fact]
    public void UnknownTokensDrawLikeTheirParents()
    {
        TuiTheme theme = TuiTheme.For(Themes.Default);

        Assert.Same(theme, TuiTheme.For(Themes.Default));
        Assert.Equal(Style.Plain, theme.Get("plugin.unknown"));
        Assert.Equal(Style.Plain, theme.Get(StyleTokens.Default));
        Assert.Equal(new Style(decoration: Decoration.Invert), theme.Get("statusbar.plugin.unknown"));
        Assert.Equal(new Style(decoration: Decoration.Invert), theme.Get(StyleTokens.Default, StyleTokens.StatusBar));
        Assert.Equal(new Style(decoration: Decoration.Invert), theme.Get("plugin.unknown", StyleTokens.StatusBar));
    }

    /**
    * <summary>
    * Makes a snapshot, laid out by <see cref="Draw"/> for the screen it is drawn on.
    * </summary>
    * <param name="active">The view on top of the editor area, or null.</param>
    * <param name="hints">The editor area's hints.</param>
    * <param name="status">The status bar, laid out.</param>
    * <param name="notifications">The notifications.</param>
    * <param name="theme">The theme; the default theme when null.</param>
    * <param name="sidePanel">What the side panel shows; nothing when null.</param>
    * <param name="bottomPanel">What the bottom panel shows; nothing when null.</param>
    * <param name="focus">The region with the focus.</param>
    * <param name="iconBar">What the icon bar shows; nothing when null.</param>
    * <param name="cursor">Where the text cursor shows; hidden when null.</param>
    * <param name="tabs">The editor area's tab strip; none when null.</param>
    * <param name="menuBar">The menu bar, laid out; nothing when null.</param>
    * <returns>The snapshot.</returns>
    */
    private static WorkbenchView View(
        ContentView? active = null,
        StyledLine[]? hints = null,
        StatusBarView? status = null,
        Notification[]? notifications = null,
        Theme? theme = null,
        AreaView? sidePanel = null,
        AreaView? bottomPanel = null,
        WorkbenchRegion focus = WorkbenchRegion.Editor,
        IconBarView? iconBar = null,
        CursorView? cursor = null,
        TabStripView? tabs = null,
        MenuBarView? menuBar = null)
    {
        return new WorkbenchView(
            1,
            focus,
            WorkbenchLayoutCalculator.Calculate(0, 0, EditorOnly),
            menuBar ?? MenuBarView.Empty,
            iconBar ?? IconBarView.Empty,
            new AreaView(active, hints ?? [], tabs),
            sidePanel ?? AreaView.Empty,
            bottomPanel ?? AreaView.Empty,
            status ?? StatusBarView.Empty,
            notifications ?? [],
            theme ?? Themes.Default,
            cursor);
    }

    /**
    * <summary>
    * Draws a snapshot on a screen, laid out for the screen's size.
    * </summary>
    * <param name="width">The screen's columns.</param>
    * <param name="height">The screen's rows.</param>
    * <param name="view">The snapshot.</param>
    * <param name="preferences">The regions to show; only the editor area and the status bar when null.</param>
    * <returns>The screen.</returns>
    */
    private static CellTerminal Draw(int width, int height, WorkbenchView view, LayoutPreferences? preferences = null)
    {
        WorkbenchView laidOut = view with { Layout = WorkbenchLayoutCalculator.Calculate(width, height, preferences ?? EditorOnly) };
        return CellTerminal.Draw(width, height, context => WorkbenchRenderer.Render(context, laidOut));
    }
}
