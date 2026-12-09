/**
* TuiStyles.cs
* Author: Eric Hooks, 2026
* Purpose: How the terminal frontend draws each style token, and the styles of its own chrome
* (view titles, status bar, notification borders), until Phase 3's theme-tokens gives every
* token its colors from the theme. They use reverse video and the 16 standard colors, so they
* follow the terminal's own color scheme.
*/

using Spectre.Console;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Tui.Rendering;

/**
* <summary>
* The default styles. Spectre.Tui does not layer styles (findings/0008), so a token drawn in
* the status bar has its whole style here, background included.
* </summary>
*/
internal static class TuiStyles
{
    /** <summary>The status bar: reverse video across the whole row.</summary> */
    public static readonly Style StatusBar = new(decoration: Decoration.Invert);

    /** <summary>The title of the view on top of the editor area.</summary> */
    public static readonly Style ViewTitle = new(decoration: Decoration.Invert | Decoration.Bold);

    /** <summary>Where the view is scrolled to, next to its title.</summary> */
    public static readonly Style ViewPosition = new(foreground: Color.Grey);

    /** <summary>The text of a notification.</summary> */
    public static readonly Style NotificationText = Style.Plain;

    /**
    * <summary>
    * The style a token is drawn in; the default style for an unknown token.
    * </summary>
    * <param name="token">The token (<see cref="StyleTokens"/>).</param>
    * <returns>The style.</returns>
    */
    public static Style For(string token)
    {
        return token switch
        {
            StyleTokens.Heading => new Style(decoration: Decoration.Bold),
            StyleTokens.Muted => new Style(foreground: Color.Grey),
            StyleTokens.Keys => new Style(decoration: Decoration.Bold),
            StyleTokens.Error => new Style(foreground: Color.Maroon),
            StyleTokens.Warning => new Style(foreground: Color.Olive),
            StyleTokens.StatusBar => StatusBar,
            StyleTokens.StatusBarPendingKeys => new Style(decoration: Decoration.Invert | Decoration.Bold),
            StyleTokens.StatusBarMessage => new Style(decoration: Decoration.Invert | Decoration.Bold),
            _ => Style.Plain,
        };
    }

    /**
    * <summary>
    * The border and title style of a notification, by severity.
    * </summary>
    * <param name="severity">The severity.</param>
    * <returns>The style.</returns>
    */
    public static Style NotificationBorder(NotificationSeverity severity)
    {
        return severity switch
        {
            NotificationSeverity.Error => new Style(foreground: Color.Maroon),
            NotificationSeverity.Warning => new Style(foreground: Color.Olive),
            _ => new Style(foreground: Color.Teal),
        };
    }
}
