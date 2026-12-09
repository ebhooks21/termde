/**
* WorkbenchRenderer.cs
* Author: Eric Hooks, 2026
* Purpose: Draws a workbench snapshot with Spectre.Tui, in its theme: the editor area (the hints, or the
* view on top with its title and visible lines), the status bar, and the notifications as
* boxes stacked above the status bar's right end.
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
* exactly the snapshot it is given.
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
        WorkbenchLayout layout = WorkbenchLayout.For(new Size(context.Viewport.Width, context.Viewport.Height));
        context.Render(new ClearWidget(' ', theme.Get(StyleTokens.Editor)), layout.Editor);
        if (view.Editor.ActiveView is { } active)
        {
            RenderTextView(context, theme, layout, active);
        }
        else
        {
            RenderHints(context, theme, layout.Editor, view.Editor.Hints);
        }

        RenderStatus(context, theme, layout.Status, view.Status);
        RenderNotifications(context, theme, layout.Editor, view.Notifications);
    }

    /**
    * <summary>
    * Draws the hints in the middle of the empty editor area, each line centered. Lines that
    * do not fit are left out at the bottom.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="area">The editor area.</param>
    * <param name="hints">The lines.</param>
    */
    private static void RenderHints(RenderContext context, TuiTheme theme, Rectangle area, IReadOnlyList<StyledLine> hints)
    {
        int count = Math.Min(hints.Count, area.Height);
        int top = area.Y + ((area.Height - count) / 2);
        for (int index = 0; index < count; index++)
        {
            TextLine line = theme.ToTextLine(hints[index], StyleTokens.Editor);
            int left = area.X + Math.Max(0, (area.Width - line.GetWidth()) / 2);
            context.SetLine(left, top + index, line, area.Right - left);
        }
    }

    /**
    * <summary>
    * Draws a text view: its title and where it is scrolled to on the first row, then its
    * visible lines, cut at the right edge.
    * </summary>
    * <param name="context">The frame.</param>
    * <param name="theme">The theme.</param>
    * <param name="layout">The areas.</param>
    * <param name="view">The view.</param>
    */
    private static void RenderTextView(RenderContext context, TuiTheme theme, WorkbenchLayout layout, TextView view)
    {
        Rectangle title = layout.ViewTitle;
        if (title.Height > 0)
        {
            Position end = context.SetString(title.X, title.Y, $" {view.Title} ", theme.Get(StyleTokens.EditorViewTitle), title.Width);
            string position = view.LineCount == 0
                ? "empty"
                : string.Create(CultureInfo.InvariantCulture, $"{view.TopLine + 1}-{view.TopLine + view.Lines.Count} of {view.LineCount}");
            int positionX = title.Right - position.Length - 1;
            if (positionX > end.X)
            {
                context.SetString(positionX, title.Y, position, theme.Get(StyleTokens.EditorViewPosition));
            }
        }

        Rectangle text = layout.ViewText;
        for (int index = 0; index < Math.Min(view.Lines.Count, text.Height); index++)
        {
            context.SetLine(text.X, text.Y + index, theme.ToTextLine(view.Lines[index], StyleTokens.Editor), text.Width);
        }
    }

    /**
    * <summary>
    * Draws the status bar: left segments from the left edge, right segments toward the
    * right edge, each with a space on either side and in its token over the bar's.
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

        context.SetStyle(area, theme.Get(StyleTokens.StatusBar));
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
    */
    private static void RenderNotifications(RenderContext context, TuiTheme theme, Rectangle area, IReadOnlyList<Notification> notifications)
    {
        int width = Math.Min(MaxNotificationWidth, area.Width - 2);
        if (width < MinNotificationWidth)
        {
            return;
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
                return;
            }

            Style border = theme.Get(BorderToken(notification.Severity));
            string title = notification.Source is null ? $" {notification.Severity} " : $" {notification.Severity}: {notification.Source} ";
            context.Render(new ClearWidget(' ', theme.Get(StyleTokens.Notification)), box);
            context.Render(new BoxWidget(border).Border(Border.Rounded).TitlePadding(1).Title(new TextLine(new TextSpan(title, border))), box);
            context.Render(text, new Rectangle(box.X + 2, box.Y + 1, textWidth, textHeight));
            bottom = box.Y;
        }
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
