/**
* WorkbenchRenderer.cs
* Author: Eric Hooks, 2026
* Purpose: Draws a workbench snapshot with Spectre.Tui, in its theme, where its layout puts
* each region: the menu bar and its menus' titles, the icon bar and its entries, the side
* panel and the bottom panel (a text view's visible lines, or a tree's rows with the selected
* one highlighted), the editor area (the hints, or the tab strip and the view on top: a text
* view's visible lines, or an editor's gutter and text with its current line, selections, and
* search matches, and the find bar under it), the status bar (its segments where the core
* laid them out, with separators between them), and the command line, then the
* notifications as boxes at the bottom right of the editor area, the open menu over them,
* and the open dialog over everything, and puts the text cursor where the snapshot says.
*/

using System.Globalization;
using Spectre.Console;
using Spectre.Tui;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Tui.Rendering;

/**
* <summary>
* Draws <see cref="WorkbenchView"/> snapshots. It keeps no state, so every frame shows
* exactly the snapshot it is given, laid out as the snapshot says.
* </summary>
*/
internal static class WorkbenchRenderer
{
    /** <summary>The widest a notification box gets, in cells.</summary> */
    public const int MaxNotificationWidth = 60;

    /** <summary>The most lines of text a notification box shows; the rest is cut off.</summary> */
    public const int MaxNotificationLines = 6;

    /** <summary>The narrowest editor area that has room for notification boxes.</summary> */
    private const int MinNotificationWidth = 16;

    /**
    * <summary>
    * Draws a snapshot over the whole render area.
    * </summary>
    * <param name="context">The frame being drawn.</param>
    * <param name="view">The snapshot.</param>
    */
    public static void Render(RenderContext context, WorkbenchView view)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(view);
        TuiTheme theme = TuiTheme.For(view.Theme);
        WorkbenchLayout layout = view.Layout;
        foreach (RegionLayout region in layout.Regions.Where(region => region.IsShown))
        {
            Fill(context, region.Bounds, theme.Get(AreaToken(region.Region)));
            RenderBorder(context, theme, region, view.Focus == region.Region);
        }

        RenderMenuBar(context, theme, layout.MenuBar, view.MenuBar);
        RenderIconBar(context, theme, layout.IconBar, view.IconBar);
        RenderPanel(context, theme, layout.SidePanel, view.SidePanel, StyleTokens.SidePanelTitle, " {0}");
        RenderEditor(context, theme, layout.Editor, view.Editor);
        RenderPanel(context, theme, layout.BottomPanel, view.BottomPanel, StyleTokens.BottomPanelTitle, " {0} ");
        RenderStatus(context, theme, ToRectangle(layout.StatusBar.Bounds), view.StatusBar);
        if (view.CommandLine is { } commandLine && layout.CommandLine is { IsShown: true, Bounds: { } row })
        {
            context.SetLine(row.X, row.Y, theme.ToTextLine(commandLine, StyleTokens.CommandLine), row.Width);
        }

        List<Rectangle> boxes = RenderNotifications(context, theme, ToRectangle(layout.Editor.Bounds), view.Notifications);

        if (view.Completion is { } completion)
        {
            RenderCompletion(context, theme, completion);
        }

        if (view.Note is { } note)
        {
            RenderNote(context, theme, note);
        }

        // The open menu is over the regions, and the open dialog over everything
        if (view.MenuBar.Menu is { } menu)
        {
            RenderMenu(context, theme, menu);
        }

        if (view.Dialog is { } dialog)
        {
            RenderDialog(context, theme, dialog);
        }

        // The cursor stays hidden under a notification, which covers its cell, unless the dialog over it has it
        if (view.Cursor is { } cursor
            && (view.Dialog?.Bounds.Contains(cursor.Column, cursor.Row) == true || !boxes.Exists(box => box.Contains(cursor.Column, cursor.Row))))
        {
            context.SetCursorPosition(cursor.Column, cursor.Row);
        }
    }

    /**
    * <summary>
    * Draws the menus' titles in the menu bar: each over the bar with its mnemonic marked,
    * and the open menu's in the menu's style, as the top of the menu below it.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="region">The menu bar's layout.</param>
    * <param name="bar">The titles, laid out, and the open menu.</param>
    */
    private static void RenderMenuBar(RenderContext context, TuiTheme theme, RegionLayout region, MenuBarView bar)
    {
        if (!region.IsShown)
        {
            return;
        }

        int row = region.Bounds.Y;
        foreach (MenuTitleView title in bar.Titles.Where(title => title.Column >= region.Bounds.X && title.Right <= region.Bounds.Right))
        {
            if (bar.Menu?.Id == title.Id)
            {
                context.SetString(title.Column, row, $" {title.Title} ", theme.Get(StyleTokens.Menu), title.Width);
                continue;
            }

            // The titles are ASCII, so the mnemonic's index is its cell
            context.SetString(title.Column + 1, row, title.Title, theme.Get(string.Empty, StyleTokens.MenuBar), title.Width - 1);
            if (title.Mnemonic >= 0 && title.Mnemonic < title.Title.Length)
            {
                context.SetString(title.Column + 1 + title.Mnemonic, row, title.Title[title.Mnemonic].ToString(), theme.Get(StyleTokens.MenuBarMnemonic, StyleTokens.MenuBar), 1);
            }
        }
    }

    /**
    * <summary>
    * Draws an open menu: its box, covering what is behind it, with a border in the border's
    * style, a line across it between groups, and each item's title and keys, the whole row
    * of the selected item in its style, and disabled items in theirs.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="menu">The menu, laid out.</param>
    */
    private static void RenderMenu(RenderContext context, TuiTheme theme, MenuView menu)
    {
        CellRectangle box = menu.Bounds;
        if (box.Width < 2 || box.Height < 2)
        {
            return;
        }

        Fill(context, box, theme.Get(StyleTokens.Menu));
        Style border = theme.Get(StyleTokens.Border, StyleTokens.Menu);
        int inner = box.Width - 2;
        string line = new('─', inner);
        context.SetString(box.X, box.Y, $"┌{line}┐", border, box.Width);
        context.SetString(box.X, box.Bottom - 1, $"└{line}┘", border, box.Width);
        for (int index = 0; index < menu.Rows.Count && box.Y + 1 + index < box.Bottom - 1; index++)
        {
            int row = box.Y + 1 + index;
            MenuRowView item = menu.Rows[index];
            if (item.Kind == MenuRowKind.Separator)
            {
                context.SetString(box.X, row, $"├{line}┤", border, box.Width);
                continue;
            }

            context.SetString(box.X, row, "│", border, 1);
            context.SetString(box.Right - 1, row, "│", border, 1);
            string layer = item.IsSelected ? StyleTokens.MenuSelected : string.Empty;
            Fill(context, new CellRectangle(box.X + 1, row, inner, 1), theme.Get(string.Empty, layer, StyleTokens.Menu));

            // The title stops before the gap to the keys, and the keys before the border
            int titleEnd = item.Keys.Length > 0 ? Math.Min(menu.KeysColumn - 1, box.Right - 1) : box.Right - 1;
            string titleToken = item.IsEnabled ? string.Empty : StyleTokens.MenuDisabled;
            context.SetString(menu.TitleColumn, row, item.Title, theme.Get(titleToken, layer, StyleTokens.Menu), Math.Max(0, titleEnd - menu.TitleColumn));
            if (item.Keys.Length > 0 && menu.KeysColumn < box.Right - 1)
            {
                string keysToken = item.IsEnabled ? StyleTokens.MenuKeys : StyleTokens.MenuDisabled;
                context.SetString(menu.KeysColumn, row, item.Keys, theme.Get(keysToken, layer, StyleTokens.Menu), box.Right - 1 - menu.KeysColumn);
            }
        }
    }

    /**
    * <summary>
    * Draws the list of completions: its box, covering what is behind it, the whole row of the
    * selected one in its style, and in the bottom border which one it is when not all are in
    * view; and beside it the box with what there is to read about that one.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="completion">The list, laid out.</param>
    */
    private static void RenderCompletion(RenderContext context, TuiTheme theme, CompletionView completion)
    {
        CellRectangle box = completion.Bounds;
        Style border = theme.Get(StyleTokens.Border, StyleTokens.Completion);
        RenderCompletionBox(context, theme, box, border);
        for (int index = 0; index < completion.Rows.Count; index++)
        {
            CompletionRowView row = completion.Rows[index];
            string layer = row.IsSelected ? StyleTokens.CompletionSelected : StyleTokens.Default;
            context.SetLine(box.X + 1, box.Y + 1 + index, theme.ToTextLine(row.Text, layer, StyleTokens.Completion), box.Width - 2);
            if (row.IsSelected && completion.Count > completion.Rows.Count)
            {
                string place = $" {completion.First + index + 1}/{completion.Count} ";
                if (place.Length <= box.Width - 2)
                {
                    context.SetString(box.Right - 1 - place.Length, box.Bottom - 1, place, border, place.Length);
                }
            }
        }

        if (completion.Details is { } details)
        {
            RenderCompletionBox(context, theme, details.Bounds, border);
            for (int index = 0; index < details.Lines.Count; index++)
            {
                context.SetLine(details.Bounds.X + 2, details.Bounds.Y + 1 + index, theme.ToTextLine(details.Lines[index], StyleTokens.Completion), details.Bounds.Width - 4);
            }
        }
    }

    /**
    * <summary>
    * Draws the box of text by the cursor: its lines, and in the bottom border which of them
    * are in view when not all are.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="note">The box, laid out.</param>
    */
    private static void RenderNote(RenderContext context, TuiTheme theme, NoteView note)
    {
        CellRectangle box = note.Bounds;
        Style border = theme.Get(StyleTokens.Border, StyleTokens.Completion);
        RenderCompletionBox(context, theme, box, border);
        for (int index = 0; index < note.Lines.Count; index++)
        {
            context.SetLine(box.X + 2, box.Y + 1 + index, theme.ToTextLine(note.Lines[index], StyleTokens.Completion), box.Width - 4);
        }

        string place = $" {note.First + note.Lines.Count}/{note.Count} ";
        if (note.Count > note.Lines.Count && place.Length <= box.Width - 2)
        {
            context.SetString(box.Right - 1 - place.Length, box.Bottom - 1, place, border, place.Length);
        }
    }

    /**
    * <summary>
    * Draws an empty box of the completions.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="box">The box.</param>
    * <param name="border">The border's style.</param>
    */
    private static void RenderCompletionBox(RenderContext context, TuiTheme theme, CellRectangle box, Style border)
    {
        Fill(context, box, theme.Get(StyleTokens.Completion));
        string line = new('─', Math.Max(0, box.Width - 2));
        context.SetString(box.X, box.Y, $"┌{line}┐", border, box.Width);
        for (int row = box.Y + 1; row < box.Bottom - 1; row++)
        {
            context.SetString(box.X, row, "│", border, 1);
            context.SetString(box.Right - 1, row, "│", border, 1);
        }

        context.SetString(box.X, box.Bottom - 1, $"└{line}┘", border, box.Width);
    }

    /**
    * <summary>
    * Draws the open dialog: its box, covering what is behind it, with its border, its title
    * in the top border, and its lines across in the border's style; its lines of text, its
    * text field (or the placeholder, muted), a pick list's rows (the selected one from border
    * to border, or to the line before a preview, in the selection's style) and its preview
    * beside them, and a confirmation's buttons (the selected one in the selection's style),
    * each where the core laid it out.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="dialog">The dialog, laid out.</param>
    */
    private static void RenderDialog(RenderContext context, TuiTheme theme, DialogView dialog)
    {
        CellRectangle box = dialog.Bounds;
        if (box.Width < 2 || box.Height < 2)
        {
            return;
        }

        Fill(context, box, theme.Get(StyleTokens.Dialog));
        Style border = theme.Get(StyleTokens.DialogBorder, StyleTokens.Dialog);
        int inner = box.Width - 2;
        string line = new('─', inner);
        context.SetString(box.X, box.Y, $"┌{line}┐", border, box.Width);
        for (int row = box.Y + 1; row < box.Bottom - 1; row++)
        {
            context.SetString(box.X, row, "│", border, 1);
            context.SetString(box.Right - 1, row, "│", border, 1);
        }

        context.SetString(box.X, box.Bottom - 1, $"└{line}┘", border, box.Width);
        if (dialog.Title.Length > 0 && box.Width >= 6)
        {
            context.SetString(box.X + 2, box.Y, $" {dialog.Title} ", border, box.Width - 3);
        }

        foreach (int row in dialog.Separators.Where(row => row > box.Y && row < box.Bottom - 1))
        {
            context.SetString(box.X, row, $"├{line}┤", border, box.Width);
        }

        if (dialog.Preview is { } preview && preview.Divider > box.X && preview.Divider < box.Right - 1)
        {
            RenderPreview(context, theme, dialog, preview, border);
        }

        int column = dialog.ContentColumn;
        int width = dialog.ContentWidth;
        int listWidth = Math.Max(0, dialog.ListRight - 1 - column);
        foreach (DialogLineView text in dialog.Lines.Where(text => text.Row > box.Y && text.Row < box.Bottom - 1))
        {
            context.SetLine(column, text.Row, theme.ToTextLine(text.Text, StyleTokens.Dialog), width);
        }

        if (dialog.Field is { } field && field.Row > box.Y && field.Row < box.Bottom - 1)
        {
            string token = field.IsPlaceholder ? StyleTokens.Muted : StyleTokens.Default;
            context.SetString(field.Column, field.Row, field.Text, theme.Get(token, StyleTokens.Dialog), Math.Max(0, Math.Min(field.Width, box.Right - 1 - field.Column)));
        }

        foreach (DialogItemView item in dialog.Items.Where(item => item.Row > box.Y && item.Row < box.Bottom - 1))
        {
            string layer = item.IsSelected ? StyleTokens.DialogSelected : StyleTokens.Default;
            if (item.IsSelected)
            {
                Fill(context, new CellRectangle(box.X + 1, item.Row, Math.Max(0, dialog.ListRight - box.X - 1), 1), theme.Get(string.Empty, layer, StyleTokens.Dialog));
            }

            context.SetLine(column, item.Row, theme.ToTextLine(item.Text, layer, StyleTokens.Dialog), listWidth);
        }

        foreach (DialogButtonView button in dialog.Buttons.Where(button => button.Row > box.Y && button.Row < box.Bottom - 1 && button.Column < box.Right - 1))
        {
            string layer = button.IsSelected ? StyleTokens.DialogSelected : StyleTokens.Default;
            context.SetString(button.Column, button.Row, button.Text, theme.Get(string.Empty, layer, StyleTokens.Dialog), Math.Min(button.Width, box.Right - 1 - button.Column));
        }
    }

    /**
    * <summary>
    * Draws a pick list's preview: the line down the box in the border's style, joining the
    * line under the filter and the bottom border, and the preview's lines in the dialog's
    * style beside it; nothing in a box with no row below that line.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="dialog">The dialog, laid out.</param>
    * <param name="preview">Its preview.</param>
    * <param name="border">The border's style.</param>
    */
    private static void RenderPreview(RenderContext context, TuiTheme theme, DialogView dialog, DialogPreviewView preview, Style border)
    {
        CellRectangle box = dialog.Bounds;
        int top = dialog.Separators.Count > 0 ? dialog.Separators[0] : box.Y;
        if (top >= box.Bottom - 1)
        {
            // No row inside the box below the line across it, as the lines across are drawn only inside
            return;
        }

        context.SetString(preview.Divider, top, top == box.Y ? "─" : "┬", border, 1);
        for (int row = top + 1; row < box.Bottom - 1; row++)
        {
            context.SetString(preview.Divider, row, "│", border, 1);
        }

        context.SetString(preview.Divider, box.Bottom - 1, "┴", border, 1);
        CellRectangle text = preview.Bounds;
        for (int index = 0; index < preview.Lines.Count && text.Y + index < box.Bottom - 1; index++)
        {
            context.SetLine(text.X, text.Y + index, theme.ToTextLine(preview.Lines[index], StyleTokens.Dialog), text.Width);
        }
    }

    /**
    * <summary>
    * Draws the icon bar's entries from its top, one every
    * <see cref="IconBarView.RowsPerItem"/> rows while they fit: each icon centered, in a
    * two-cell slot (the icon, then a space), with its row in its token, and the selected
    * entry's in the selection's token over it.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="region">The icon bar's layout.</param>
    * <param name="iconBar">What it shows.</param>
    */
    private static void RenderIconBar(RenderContext context, TuiTheme theme, RegionLayout region, IconBarView iconBar)
    {
        CellRectangle content = region.Content;
        if (!region.IsShown || content.Width < 2)
        {
            return;
        }

        // The slot's first cell is the middle one, so a one-cell icon is centered
        int iconColumn = content.X + ((content.Width - 1) / 2);

        for (int index = 0; index < iconBar.Items.Count; index++)
        {
            int row = content.Y + (index * IconBarView.RowsPerItem);
            if (row >= content.Bottom)
            {
                break;
            }

            IconBarItem item = iconBar.Items[index];
            string token = item.IsActive ? StyleTokens.IconBarItemActive : StyleTokens.IconBarItem;
            Style style = index == iconBar.Selected ? theme.Get(StyleTokens.IconBarSelected, token) : theme.Get(token, StyleTokens.IconBar);
            Fill(context, new CellRectangle(content.X, row, content.Width, 1), style);
            context.SetString(iconColumn, row, item.Icon, style, 1);
        }
    }

    /**
    * <summary>
    * The token of a region: its text and background, under what is drawn in it.
    * </summary>
    * <param name="region">The region.</param>
    * <returns>The token.</returns>
    */
    private static string AreaToken(WorkbenchRegion region)
    {
        return region switch
        {
            WorkbenchRegion.MenuBar => StyleTokens.MenuBar,
            WorkbenchRegion.IconBar => StyleTokens.IconBar,
            WorkbenchRegion.SidePanel => StyleTokens.SidePanel,
            WorkbenchRegion.BottomPanel => StyleTokens.BottomPanel,
            WorkbenchRegion.StatusBar => StyleTokens.StatusBar,
            WorkbenchRegion.CommandLine => StyleTokens.CommandLine,
            _ => StyleTokens.Editor,
        };
    }

    /**
    * <summary>
    * Converts a rectangle of cells to Spectre.Tui's.
    * </summary>
    * <param name="area">The rectangle.</param>
    * <returns>Spectre.Tui's rectangle.</returns>
    */
    private static Rectangle ToRectangle(CellRectangle area)
    {
        return new Rectangle(area.X, area.Y, Math.Max(0, area.Width), Math.Max(0, area.Height));
    }

    /**
    * <summary>
    * Fills an area with spaces in a style.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="area">The area.</param>
    * <param name="style">The style.</param>
    */
    private static void Fill(RenderContext context, CellRectangle area, Style style)
    {
        if (!area.IsEmpty)
        {
            context.Render(new ClearWidget(' ', style), ToRectangle(area));
        }
    }

    /**
    * <summary>
    * Draws a region's border over the region's style: a vertical line along its right edge
    * or a horizontal one along its top, in the focused border's token when it has the focus.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="region">The region.</param>
    * <param name="focused">Whether it has the focus.</param>
    */
    private static void RenderBorder(RenderContext context, TuiTheme theme, RegionLayout region, bool focused)
    {
        CellRectangle border = region.Border;
        if (border.IsEmpty)
        {
            return;
        }

        Style style = theme.Get(focused ? StyleTokens.BorderFocused : StyleTokens.Border, AreaToken(region.Region));
        if (region.Edge == BorderEdge.Top)
        {
            context.SetString(border.X, border.Y, new string('─', border.Width), style, border.Width);
            return;
        }

        for (int row = border.Y; row < border.Bottom; row++)
        {
            context.SetString(border.X, row, "│", style, 1);
        }
    }

    /**
    * <summary>
    * Draws a panel: the title of its view, then the visible lines of its text view, or its
    * hints when no view is open.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="region">The panel's layout.</param>
    * <param name="area">What it shows.</param>
    * <param name="titleToken">The token of its title.</param>
    * <param name="titleFormat">How its title is written, with "{0}" for the title.</param>
    */
    private static void RenderPanel(RenderContext context, TuiTheme theme, RegionLayout region, AreaView area, string titleToken, string titleFormat)
    {
        if (!region.IsShown)
        {
            return;
        }

        string areaToken = AreaToken(region.Region);
        if (area.ActiveView is { } active)
        {
            if (!region.Title.IsEmpty)
            {
                string title = string.Format(CultureInfo.InvariantCulture, titleFormat, active.Title);
                context.SetString(region.Title.X, region.Title.Y, title, theme.Get(titleToken, areaToken), region.Title.Width);
            }

            if (active is TextView text)
            {
                RenderLines(context, theme, region.Content, text.Lines, areaToken);
            }
            else if (active is TreeView tree)
            {
                RenderTreeRows(context, theme, region.Content, tree, areaToken);
            }
        }
        else
        {
            RenderHints(context, theme, region.Content, area.Hints, areaToken);
        }
    }

    /**
    * <summary>
    * Draws the editor area: the tab strip on the first row and the view on top below it, with
    * the find bar across its last rows while it is open, or the hints in the middle when no
    * view is open.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="region">The editor area's layout.</param>
    * <param name="area">What it shows.</param>
    */
    private static void RenderEditor(RenderContext context, TuiTheme theme, RegionLayout region, AreaView area)
    {
        if (!region.IsShown)
        {
            return;
        }

        if (area.ActiveView is not { } view)
        {
            RenderHints(context, theme, region.Bounds, area.Hints, StyleTokens.Editor);
            return;
        }

        RenderTabs(context, theme, region.Title, area.Tabs ?? TabStripView.Empty);
        switch (view)
        {
            case EditorView editor:
                RenderEditorRows(context, theme, region.Content, editor);
                break;
            case TextView text:
                RenderLines(context, theme, region.Content, text.Lines, StyleTokens.Editor);
                break;
        }

        if (area.Find is { } find)
        {
            RenderFindBar(context, theme, find);
        }
    }

    /**
    * <summary>
    * Draws the find bar where the core laid it out: filled with its token, a line across its
    * first row with the status on it, each field's label and its cells in the field's token
    * (its text selected in the selection's token), and each toggle and button: a toggle on or
    * off in its token, the part the keyboard is on in the selected token over that.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="bar">The find bar.</param>
    */
    private static void RenderFindBar(RenderContext context, TuiTheme theme, FindBarView bar)
    {
        CellRectangle box = bar.Bounds;
        if (box.IsEmpty)
        {
            return;
        }

        // The bar's tokens are the editor's (editor.find), so they inherit its colors
        Fill(context, box, theme.Get(StyleTokens.Find));
        context.SetString(box.X, box.Y, new string('─', box.Width), theme.Get(StyleTokens.Border, StyleTokens.Find), box.Width);
        if (box.Width > 4)
        {
            context.SetLine(box.X + 2, box.Y, theme.ToTextLine(bar.Status, StyleTokens.Find), box.Width - 4);
        }

        int right = box.Right;
        foreach (FindFieldView field in bar.Fields.Where(field => field.Row > box.Y && field.Row < box.Bottom))
        {
            if (field.Label.Length > 0)
            {
                context.SetString(field.LabelColumn, field.Row, field.Label, theme.Get(StyleTokens.Find), Math.Max(0, Math.Min(field.Label.Length, right - field.LabelColumn)));
            }

            int width = Math.Max(0, Math.Min(field.Width, right - field.Column));
            Fill(context, new CellRectangle(field.Column, field.Row, width, 1), theme.Get(StyleTokens.FindField));
            string textToken = field.IsSelected ? StyleTokens.EditorSelection : StyleTokens.Default;
            context.SetString(field.Column, field.Row, field.Text, theme.Get(textToken, StyleTokens.FindField), width);
        }

        foreach (FindButtonView button in bar.Buttons.Where(button => button.Row > box.Y && button.Row < box.Bottom && button.Column < right))
        {
            string own = button.IsOn switch
            {
                true => StyleTokens.FindToggle,
                false => StyleTokens.Muted,
                null => StyleTokens.Default,
            };
            string token = button.IsSelected ? StyleTokens.FindSelected : StyleTokens.Default;
            context.SetString(button.Column, button.Row, button.Text, theme.Get(token, own, StyleTokens.Find), Math.Min(button.Width, right - button.Column));
        }
    }

    /**
    * <summary>
    * Draws the tab strip on a row, in its token: each tab where the core laid it out, in the
    * active tab's token for the view shown, as a space, the title, the disk mark in its token,
    * and the button (the modified marker in its token) between spaces; and, while some tabs
    * are hidden, the scroll buttons in the row's first and last cells. Tabs are cut where the
    * room for them ends.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="row">The strip's row.</param>
    * <param name="strip">The strip.</param>
    */
    private static void RenderTabs(RenderContext context, TuiTheme theme, CellRectangle row, TabStripView strip)
    {
        if (row.IsEmpty)
        {
            return;
        }

        Style stripStyle = theme.Get(StyleTokens.Tabs, StyleTokens.Editor);
        Fill(context, row, stripStyle);
        int left = row.X;
        int right = row.Right;
        if (strip.Overflows)
        {
            left++;
            right--;
            if (strip.HiddenBefore > 0)
            {
                context.SetString(row.X, row.Y, strip.BackGlyph, stripStyle, 1);
            }

            if (strip.HiddenAfter > 0)
            {
                context.SetString(row.Right - 1, row.Y, strip.ForwardGlyph, stripStyle, 1);
            }
        }

        foreach (TabView tab in strip.Tabs)
        {
            int start = Math.Max(tab.Column, left);
            int end = Math.Min(tab.Right, right);
            if (start >= end)
            {
                continue;
            }

            string token = tab.IsActive ? StyleTokens.TabsActive : StyleTokens.Tabs;
            Style style = theme.Get(token, StyleTokens.Editor);
            Fill(context, new CellRectangle(start, row.Y, end - start, 1), style);
            List<TextSpan> spans = [new($" {tab.Title} ", style)];
            if (tab.Mark.Length > 0)
            {
                spans.Add(new TextSpan(tab.Mark, theme.Get(StyleTokens.TabsDiskChanged, token, StyleTokens.Editor)));
                spans.Add(new TextSpan(" ", style));
            }

            spans.Add(new TextSpan(tab.Button, tab.IsModified ? theme.Get(StyleTokens.TabsModified, token, StyleTokens.Editor) : style));
            context.SetLine(start, row.Y, new TextLine(spans), end - start);
        }
    }

    /**
    * <summary>
    * Draws an editor's rows from the top of an area: the gutter down the whole left side, in
    * its token, and on each row the gutter's cells, then the text over the row's highlight,
    * which reaches the area's right edge.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The editor's area.</param>
    * <param name="editor">The editor.</param>
    */
    private static void RenderEditorRows(RenderContext context, TuiTheme theme, CellRectangle area, EditorView editor)
    {
        if (area.IsEmpty)
        {
            return;
        }

        int gutter = Math.Clamp(editor.GutterWidth, 0, area.Width);
        CellRectangle text = new(area.X + gutter, area.Y, area.Width - gutter, area.Height);
        Fill(context, new CellRectangle(area.X, area.Y, gutter, area.Height), theme.Get(StyleTokens.EditorGutter, StyleTokens.Editor));
        for (int index = 0; index < Math.Min(editor.Rows.Count, area.Height); index++)
        {
            EditorRow row = editor.Rows[index];
            int y = area.Y + index;
            if (gutter > 0)
            {
                context.SetLine(area.X, y, theme.ToTextLine(row.Gutter, StyleTokens.EditorGutter), gutter);
            }

            if (text.Width > 0)
            {
                if (row.Highlight.Length > 0)
                {
                    Fill(context, new CellRectangle(text.X, y, text.Width, 1), theme.Get(StyleTokens.Default, row.Highlight, StyleTokens.Editor));
                }

                context.SetLine(text.X, y, theme.ToTextLine(row.Text, row.Highlight, StyleTokens.Editor), text.Width);
            }
        }
    }

    /**
    * <summary>
    * Draws a tree's rows from the top of an area: each row's highlight across the area, such
    * as the selected item's, and its text over it, cut at the right edge.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The area.</param>
    * <param name="tree">The tree.</param>
    * <param name="areaToken">The token of the region the tree is in.</param>
    */
    private static void RenderTreeRows(RenderContext context, TuiTheme theme, CellRectangle area, TreeView tree, string areaToken)
    {
        if (area.IsEmpty)
        {
            return;
        }

        for (int index = 0; index < Math.Min(tree.Rows.Count, area.Height); index++)
        {
            TreeRow row = tree.Rows[index];
            int y = area.Y + index;
            if (row.Highlight.Length > 0)
            {
                Fill(context, new CellRectangle(area.X, y, area.Width, 1), theme.Get(StyleTokens.Default, row.Highlight, areaToken));
            }

            context.SetLine(area.X, y, theme.ToTextLine(row.Text, row.Highlight, areaToken), area.Width);
        }
    }

    /**
    * <summary>
    * Draws lines from the top of an area, each cut at its right edge.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The area.</param>
    * <param name="lines">The lines.</param>
    * <param name="areaToken">The token of the region the lines are in.</param>
    */
    private static void RenderLines(RenderContext context, TuiTheme theme, CellRectangle area, IReadOnlyList<StyledLine> lines, string areaToken)
    {
        if (area.IsEmpty)
        {
            return;
        }

        for (int index = 0; index < Math.Min(lines.Count, area.Height); index++)
        {
            context.SetLine(area.X, area.Y + index, theme.ToTextLine(lines[index], areaToken), area.Width);
        }
    }

    /**
    * <summary>
    * Draws hints in the middle of an area, each line centered. Lines that do not fit are
    * left out at the bottom.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The area.</param>
    * <param name="hints">The lines.</param>
    * <param name="areaToken">The token of the region the hints are in.</param>
    */
    private static void RenderHints(RenderContext context, TuiTheme theme, CellRectangle area, IReadOnlyList<StyledLine> hints, string areaToken)
    {
        if (area.IsEmpty)
        {
            return;
        }

        int count = Math.Min(hints.Count, area.Height);
        int top = area.Y + ((area.Height - count) / 2);
        for (int index = 0; index < count; index++)
        {
            TextLine line = theme.ToTextLine(hints[index], areaToken);
            int left = area.X + Math.Max(0, (area.Width - line.GetWidth()) / 2);
            context.SetLine(left, top + index, line, area.Right - left);
        }
    }

    /**
    * <summary>
    * Draws the status bar's segments where the core laid them out, each with a space on
    * either side and in its token over the bar's, and the separators between them in the
    * bar's.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The status bar.</param>
    * <param name="bar">The segments and separators.</param>
    */
    private static void RenderStatus(RenderContext context, TuiTheme theme, Rectangle area, StatusBarView bar)
    {
        if (area.Height == 0)
        {
            return;
        }

        foreach (StatusItemView item in bar.Items.Where(item => item.Column >= area.X && item.Column < area.Right))
        {
            context.SetString(item.Column, area.Y, $" {item.Text} ", theme.Get(item.Style, StyleTokens.StatusBar), Math.Min(item.Width, area.Right - item.Column));
        }

        foreach (int column in bar.SeparatorColumns.Where(column => column >= area.X && column < area.Right))
        {
            context.SetString(column, area.Y, bar.Separator, theme.Get(StyleTokens.StatusBar), 1);
        }
    }

    /**
    * <summary>
    * Draws the notifications as boxes at the bottom right of the editor area, the newest
    * lowest, stacked upward while they fit. Each box covers what is behind it with its own
    * background, and its border and title take the severity's token.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The editor area.</param>
    * <param name="notifications">The notifications, oldest first.</param>
    * <returns>The boxes drawn.</returns>
    */
    private static List<Rectangle> RenderNotifications(RenderContext context, TuiTheme theme, Rectangle area, IReadOnlyList<Notification> notifications)
    {
        List<Rectangle> boxes = [];
        int width = Math.Min(MaxNotificationWidth, area.Width - 2);
        if (width < MinNotificationWidth)
        {
            return boxes;
        }

        int bottom = area.Bottom;
        for (int index = notifications.Count - 1; index >= 0; index--)
        {
            Notification notification = notifications[index];
            Paragraph text = Paragraph.FromString(notification.Message, theme.Get(StyleTokens.Notification));
            int textWidth = width - 4;
            int textHeight = Math.Clamp(text.GetWrappedHeight(textWidth), 1, MaxNotificationLines);
            Rectangle box = new(area.Right - width - 1, bottom - textHeight - 2, width, textHeight + 2);
            if (box.Y < area.Y)
            {
                return boxes;
            }

            Style border = theme.Get(BorderToken(notification.Severity));
            string title = notification.Source is null ? $" {notification.Severity} " : $" {notification.Severity}: {notification.Source} ";
            context.Render(new ClearWidget(' ', theme.Get(StyleTokens.Notification)), box);
            context.Render(new BoxWidget(border).Border(Border.Rounded).TitlePadding(1).Title(new TextLine(new TextSpan(title, border))), box);
            context.Render(text, new Rectangle(box.X + 2, box.Y + 1, textWidth, textHeight));
            boxes.Add(box);
            bottom = box.Y;
        }

        return boxes;
    }

    /**
    * <summary>
    * The token of a notification's border and title.
    * </summary>
    * <param name="severity">The notification's severity.</param>
    * <returns>The token.</returns>
    */
    private static string BorderToken(NotificationSeverity severity)
    {
        return severity switch
        {
            NotificationSeverity.Error => StyleTokens.NotificationError,
            NotificationSeverity.Warning => StyleTokens.NotificationWarning,
            _ => StyleTokens.NotificationInfo,
        };
    }
}
