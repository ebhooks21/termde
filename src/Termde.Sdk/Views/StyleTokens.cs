/**
* StyleTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The names of the workbench's theme tokens (its text, areas, and parts), so the
* core, plugins, and frontends agree on them; the theme gives each its colors.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* The names of the workbench's theme tokens: those of styled text
* (<see cref="StyledSpan.Style"/>), drawn over the area it is in, and those of the areas
* and parts frontends draw. Names are lowercase words in parts joined by dots, from the
* general to the particular, and a token inherits from the one its name extends
* (<see cref="Termde.Sdk.Themes.ThemeToken"/>); the theme decides how each looks.
* </summary>
*/
public static class StyleTokens
{
    /** <summary>No token: the default style of the area the text is shown in.</summary> */
    public const string Default = "";

    /** <summary>The editor area: its text and background, under the text drawn in it.</summary> */
    public const string Editor = "editor";

    /** <summary>The title row of a view in the editor area, such as the key bindings.</summary> */
    public const string EditorViewTitle = "editor.view-title";

    /** <summary>Where a view in the editor area is scrolled to, on its title row.</summary> */
    public const string EditorViewPosition = "editor.view-position";

    /** <summary>Styled text, the base of the text tokens, drawn over the area it is in.</summary> */
    public const string Text = "text";

    /** <summary>A heading, such as the header row of a table.</summary> */
    public const string Heading = "text.heading";

    /** <summary>Text of less importance, such as the titles next to key hints.</summary> */
    public const string Muted = "text.muted";

    /** <summary>Keys to press, such as "ctrl+k ctrl+s".</summary> */
    public const string Keys = "text.keys";

    /** <summary>An error, such as a key binding that could not be read.</summary> */
    public const string Error = "text.error";

    /** <summary>A warning.</summary> */
    public const string Warning = "text.warning";

    /** <summary>A status bar segment in its usual style.</summary> */
    public const string StatusBar = "statusbar";

    /** <summary>The keys of a sequence in progress, in the status bar.</summary> */
    public const string StatusBarPendingKeys = "statusbar.pending-keys";

    /** <summary>A message in the status bar, such as a key sequence that is not bound.</summary> */
    public const string StatusBarMessage = "statusbar.message";

    /** <summary>A notification box: its text and background.</summary> */
    public const string Notification = "notification";

    /** <summary>The border and title of an information notification.</summary> */
    public const string NotificationInfo = "notification.info";

    /** <summary>The border and title of a warning notification.</summary> */
    public const string NotificationWarning = "notification.warning";

    /** <summary>The border and title of an error notification.</summary> */
    public const string NotificationError = "notification.error";
}
