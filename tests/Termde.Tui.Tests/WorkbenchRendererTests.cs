/**
* WorkbenchRendererTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for drawing workbench snapshots: the layout, the hints, a text view, the
* status bar, notification boxes, the theme's styles on every part, and screens too small
* for some parts.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Spectre.Console;
using Spectre.Tui;
using Termde.Core.Events;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;
using Termde.Tui.Rendering;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="WorkbenchRenderer"/>, <see cref="Rendering.WorkbenchLayout"/>, and
* <see cref="TuiTheme"/>.
* </summary>
*/
public sealed class WorkbenchRendererTests
{
    /** <summary>When the test notifications were posted.</summary> */
    private static readonly DateTimeOffset Posted = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    /** <summary>The theme service with the workbench's tokens, whose default theme the snapshots are drawn in.</summary> */
    private static readonly ThemeService Themes = new([new WorkbenchThemeTokens()], new EventBus(NullLogger<EventBus>.Instance));

    /**
    * <summary>
    * The status bar takes the last row, the editor area the rest, and a view's title the
    * editor area's first row; parts that do not fit are empty.
    * </summary>
    * <param name="width">The screen's columns.</param>
    * <param name="height">The screen's rows.</param>
    * <param name="editorRows">The editor area's rows expected.</param>
    * <param name="statusRows">The status bar's rows expected.</param>
    * <param name="textRows">The view text's rows expected.</param>
    */
    [Theory]
    [InlineData(80, 24, 23, 1, 22)]
    [InlineData(80, 2, 1, 1, 0)]
    [InlineData(80, 1, 0, 1, 0)]
    [InlineData(0, 0, 0, 0, 0)]
    public void TheLayoutStacksTheEditorAreaOverTheStatusBar(int width, int height, int editorRows, int statusRows, int textRows)
    {
        Rendering.WorkbenchLayout layout = Rendering.WorkbenchLayout.For(new Size(width, height));

        Assert.Equal(new Rectangle(0, 0, width, editorRows), layout.Editor);
        Assert.Equal(new Rectangle(0, editorRows, width, statusRows), layout.Status);
        Assert.Equal(new Rectangle(0, 0, width, Math.Min(1, editorRows)), layout.ViewTitle);
        Assert.Equal(new Rectangle(0, Math.Min(1, editorRows), width, textRows), layout.ViewText);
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

        CellTerminal screen = CellTerminal.Draw(40, 10, context => WorkbenchRenderer.Render(context, view));

        // 9 rows of editor area, 3 lines from row 3
        Assert.Equal(new string(' ', 15) + "termde 1.0", screen.Row(3));
        Assert.Equal(new string(' ', 14) + "Quit  ctrl+q", screen.Row(5));
        Assert.Equal(Decoration.Bold, screen.StyleAt(15, 3).Decoration);
        Assert.Equal(Color.Grey, screen.StyleAt(14, 5).Foreground);
        Assert.Equal(Decoration.Bold, screen.StyleAt(20, 5).Decoration);
    }

    /**
    * <summary>
    * A text view shows its title and where it is scrolled to on the first row, then its
    * visible lines, cut at the right edge, in their tokens' styles.
    * </summary>
    */
    [Fact]
    public void ATextViewShowsItsTitlePositionAndLines()
    {
        TextView text = new("test", "Test", 10, 2, [StyledLine.Plain("line 2 is longer than the screen is wide", StyleTokens.Error), StyledLine.Plain("line 3")]);
        WorkbenchView view = View(active: text);

        CellTerminal screen = CellTerminal.Draw(30, 6, context => WorkbenchRenderer.Render(context, view));

        Assert.Equal(" Test" + new string(' ', 15) + "3-4 of 10", screen.Row(0));
        Assert.Equal("line 2 is longer than the scre", screen.Row(1));
        Assert.Equal("line 3", screen.Row(2));
        Assert.Equal(string.Empty, screen.Row(3));
        Assert.Equal(Decoration.Invert | Decoration.Bold, screen.StyleAt(1, 0).Decoration);
        Assert.Equal(Color.Maroon, screen.StyleAt(0, 1).Foreground);
    }

    /**
    * <summary>
    * The status bar fills the last row in reverse video, with left segments from the left
    * edge and right segments ending at the right edge, each padded by a space.
    * </summary>
    */
    [Fact]
    public void TheStatusBarFillsTheLastRow()
    {
        WorkbenchView view = View(status:
        [
            new StatusSegment("right.a", "ctrl+k", StyleTokens.StatusBarPendingKeys, StatusAlignment.Right),
            new StatusSegment("left", "message", StyleTokens.StatusBarMessage, StatusAlignment.Left),
            new StatusSegment("right.b", "x", StyleTokens.StatusBar, StatusAlignment.Right),
        ]);

        CellTerminal screen = CellTerminal.Draw(30, 4, context => WorkbenchRenderer.Render(context, view));

        Assert.Equal(" message" + new string(' ', 11) + " ctrl+k  x", screen.Row(3));
        Assert.All(Enumerable.Range(0, 30), x => Assert.True(screen.StyleAt(x, 3).Decoration.HasFlag(Decoration.Invert)));
        Assert.Equal(Decoration.Invert | Decoration.Bold, screen.StyleAt(1, 3).Decoration);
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

        CellTerminal screen = CellTerminal.Draw(40, 12, context => WorkbenchRenderer.Render(context, view));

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
        StatusSegment segment = new("s", "status", StyleTokens.StatusBar, StatusAlignment.Right);
        WorkbenchView hints = View(hints: [StyledLine.Plain("hint")], status: [segment], notifications: [notification]);
        WorkbenchView text = View(active: new TextView("t", "Title", 3, 0, [StyledLine.Plain("a"), StyledLine.Plain("b")]), status: [segment], notifications: [notification]);

        CellTerminal.Draw(width, height, context => WorkbenchRenderer.Render(context, hints));
        CellTerminal.Draw(width, height, context => WorkbenchRenderer.Render(context, text));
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
            status: [new StatusSegment("left", "failed", StyleTokens.Error, StatusAlignment.Left)],
            notifications: [new Notification(NotificationSeverity.Error, "Bad.", null, Posted)],
            theme: theme);

        CellTerminal screen = CellTerminal.Draw(40, 12, context => WorkbenchRenderer.Render(context, view));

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
    * Makes a snapshot.
    * </summary>
    * <param name="active">The view on top, or null.</param>
    * <param name="hints">The hints.</param>
    * <param name="status">The status segments.</param>
    * <param name="notifications">The notifications.</param>
    * <param name="theme">The theme; the default theme when null.</param>
    * <returns>The snapshot.</returns>
    */
    private static WorkbenchView View(TextView? active = null, StyledLine[]? hints = null, StatusSegment[]? status = null, Notification[]? notifications = null, Theme? theme = null)
    {
        return new WorkbenchView(1, WorkbenchRegion.Editor, new EditorAreaView(active, hints ?? []), status ?? [], notifications ?? [], theme ?? Themes.Default);
    }
}
