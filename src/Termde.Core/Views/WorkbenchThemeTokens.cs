/**
* WorkbenchThemeTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The theme tokens of the workbench (the editor area and its views, styled text,
* the status bar, and notifications) and how the default theme draws them: in the terminal's
* own colors, so termde matches the user's terminal theme until they choose a colorscheme.
*/

using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* Defines and contributes the workbench's theme tokens.
* </summary>
*/
public sealed class WorkbenchThemeTokens : IThemeTokenContributor
{
    /** <summary>The editor area.</summary> */
    public static readonly ThemeToken Editor = new(
        StyleTokens.Editor,
        "The editor area: its text and background, under the hints, views, and text drawn in it.",
        ThemeStyle.Empty);

    /** <summary>The title row of a view in the editor area.</summary> */
    public static readonly ThemeToken EditorViewTitle = new(
        StyleTokens.EditorViewTitle,
        "The title of a view in the editor area, such as the key bindings.",
        new ThemeStyle { Bold = true, Reverse = true });

    /** <summary>Where a view is scrolled to.</summary> */
    public static readonly ThemeToken EditorViewPosition = new(
        StyleTokens.EditorViewPosition,
        "Where a view in the editor area is scrolled to, at the right of its title row (\"1-20 of 85\").",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <summary>The base of the text tokens.</summary> */
    public static readonly ThemeToken Text = new(
        StyleTokens.Text,
        "Styled text, the base of the text tokens; drawn over the area it is in, so it keeps the area's background unless it sets one.",
        ThemeStyle.Empty);

    /** <summary>Headings.</summary> */
    public static readonly ThemeToken TextHeading = new(
        StyleTokens.Heading,
        "A heading, such as the product name in the hints or the header row of a table.",
        new ThemeStyle { Bold = true });

    /** <summary>Text of less importance.</summary> */
    public static readonly ThemeToken TextMuted = new(
        StyleTokens.Muted,
        "Text of less importance, such as the command titles next to key hints.",
        new ThemeStyle { Foreground = ThemeColor.BrightBlack });

    /** <summary>Keys to press.</summary> */
    public static readonly ThemeToken TextKeys = new(
        StyleTokens.Keys,
        "Keys to press, such as \"ctrl+k ctrl+s\".",
        new ThemeStyle { Bold = true });

    /** <summary>Errors.</summary> */
    public static readonly ThemeToken TextError = new(
        StyleTokens.Error,
        "An error, such as a key binding that could not be read.",
        new ThemeStyle { Foreground = ThemeColor.Red });

    /** <summary>Warnings.</summary> */
    public static readonly ThemeToken TextWarning = new(
        StyleTokens.Warning,
        "A warning, such as a key binding terminals cannot send.",
        new ThemeStyle { Foreground = ThemeColor.Yellow });

    /** <summary>The status bar.</summary> */
    public static readonly ThemeToken StatusBar = new(
        StyleTokens.StatusBar,
        "The status bar: its whole row and the segments in it.",
        new ThemeStyle { Reverse = true });

    /** <summary>A key sequence in progress.</summary> */
    public static readonly ThemeToken StatusBarPendingKeys = new(
        StyleTokens.StatusBarPendingKeys,
        "The keys of a sequence in progress, in the status bar.",
        new ThemeStyle { Bold = true });

    /** <summary>A status bar message.</summary> */
    public static readonly ThemeToken StatusBarMessage = new(
        StyleTokens.StatusBarMessage,
        "A message in the status bar, such as a key sequence that is not bound.",
        new ThemeStyle { Bold = true });

    /** <summary>Notification boxes.</summary> */
    public static readonly ThemeToken Notification = new(
        StyleTokens.Notification,
        "A notification box: its text and background.",
        ThemeStyle.Empty);

    /** <summary>Information notifications.</summary> */
    public static readonly ThemeToken NotificationInfo = new(
        StyleTokens.NotificationInfo,
        "The border and title of an information notification.",
        new ThemeStyle { Foreground = ThemeColor.Cyan });

    /** <summary>Warning notifications.</summary> */
    public static readonly ThemeToken NotificationWarning = new(
        StyleTokens.NotificationWarning,
        "The border and title of a warning notification.",
        new ThemeStyle { Foreground = ThemeColor.Yellow });

    /** <summary>Error notifications.</summary> */
    public static readonly ThemeToken NotificationError = new(
        StyleTokens.NotificationError,
        "The border and title of an error notification.",
        new ThemeStyle { Foreground = ThemeColor.Red });

    /** <inheritdoc/> */
    public IEnumerable<ThemeToken> GetTokens()
    {
        return
        [
            Editor, EditorViewTitle, EditorViewPosition,
            Text, TextHeading, TextMuted, TextKeys, TextError, TextWarning,
            StatusBar, StatusBarPendingKeys, StatusBarMessage,
            Notification, NotificationInfo, NotificationWarning, NotificationError,
        ];
    }
}
