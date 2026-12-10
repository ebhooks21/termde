/**
* WorkbenchRenderer.cs
* Author: Eric Hooks, 2026
* Purpose: Draws a workbench snapshot with Spectre.Tui, in its theme, where its layout puts
* each region: the menu bar, the icon bar and its entries, the side panel, the editor area
* (the hints, or the tab strip and the view on top: a text view's visible lines, or an
* editor's gutter and text with its current line and selections), the bottom panel, the
* status bar,
* and the command line, then the notifications as boxes at the bottom right of the editor
* area, and puts the text cursor where the snapshot says.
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

        RenderIconBar(context, theme, layout.IconBar, view.IconBar);
        RenderPanel(context, theme, layout.SidePanel, view.SidePanel, StyleTokens.SidePanelTitle, " {0}");
        RenderEditor(context, theme, layout.Editor, view.Editor);
        RenderPanel(context, theme, layout.BottomPanel, view.BottomPanel, StyleTokens.BottomPanelTitle, " {0} ");
        RenderStatus(context, theme, ToRectangle(layout.StatusBar.Bounds), view.Status);
        List<Rectangle> boxes = RenderNotifications(context, theme, ToRectangle(layout.Editor.Bounds), view.Notifications);

        // The cursor stays hidden under a notification, which covers its cell
        if (view.Cursor is { } cursor && !boxes.Exists(box => box.Contains(cursor.Column, cursor.Row)))
        {
            context.SetCursorPosition(cursor.Column, cursor.Row);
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
        }
        else
        {
            RenderHints(context, theme, region.Content, area.Hints, areaToken);
        }
    }

    /**
    * <summary>
    * Draws the editor area: the tab strip on the first row and the view on top below it, or
    * the hints in the middle when no view is open.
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
    * Draws the status bar's segments: left segments from the left edge, right segments
    * toward the right edge, each with a space on either side and in its token over the
    * bar's.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The status bar.</param>
    * <param name="segments">The segments.</param>
    */
    private static void RenderStatus(RenderContext context, TuiTheme theme, Rectangle area, IReadOnlyList<StatusSegment> segments)
    {
        if (area.Height == 0)
        {
            return;
        }

        int left = area.X;
        foreach (StatusSegment segment in segments.Where(segment => segment.Alignment == StatusAlignment.Left))
        {
            left = context.SetString(left, area.Y, $" {segment.Text} ", theme.Get(segment.Style, StyleTokens.StatusBar), Math.Max(0, area.Right - left)).X;
        }

        int right = area.Right;
        foreach (StatusSegment segment in segments.Where(segment => segment.Alignment == StatusAlignment.Right).Reverse())
        {
            TextSpan text = new($" {segment.Text} ", theme.Get(segment.Style, StyleTokens.StatusBar));
            right -= text.GetWidth();
            if (right < left)
            {
                break;
            }

            context.SetSpan(right, area.Y, text, area.Right - right);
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
