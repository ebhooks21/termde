/**
* StyleTokens.cs
* Author: Eric Hooks, 2026
* Purpose: The names of the styles the workbench puts on its text, so the core, plugins, and
* frontends agree on them. Phase 3's theme-tokens gives every token its colors in the theme.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* Style tokens for <see cref="StyledSpan.Style"/>: lowercase words joined by dots, from the
* general to the particular. A frontend that does not know a token draws the default style.
* </summary>
*/
public static class StyleTokens
{
    /** <summary>The default style of the place the text is shown.</summary> */
    public const string Default = "";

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
}
