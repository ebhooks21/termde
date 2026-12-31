/**
* DiagnosticStyles.cs
* Author: Eric Hooks, 2026
* Purpose: How problems look by their severity: the icon, the token it is drawn in, and the
* token of the mark over the text.
*/

using Termde.Sdk.Diagnostics;
using Termde.Sdk.Views;

namespace Termde.Core.Diagnostics;

/**
* <summary>
* The icons and tokens of problems. The icons differ in shape too, for whoever does not see
* the colors apart.
* </summary>
*/
public static class DiagnosticStyles
{
    /** <summary>An error's icon.</summary> */
    public static readonly Icon ErrorIcon = new("\uF057", "●", "E");

    /** <summary>A warning's icon.</summary> */
    public static readonly Icon WarningIcon = new("\uF071", "▲", "W");

    /** <summary>The icon of something to know.</summary> */
    public static readonly Icon InformationIcon = new("\uF05A", "■", "I");

    /** <summary>A hint's icon.</summary> */
    public static readonly Icon HintIcon = new("\uF0EB", "·", "H");

    /**
    * <summary>
    * The icon of a severity.
    * </summary>
    * <param name="severity">The severity.</param>
    * <returns>The icon.</returns>
    */
    public static Icon IconOf(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Error => ErrorIcon,
            DiagnosticSeverity.Warning => WarningIcon,
            DiagnosticSeverity.Information => InformationIcon,
            _ => HintIcon,
        };
    }

    /**
    * <summary>
    * The token a severity's icon is drawn in.
    * </summary>
    * <param name="severity">The severity.</param>
    * <returns>The token.</returns>
    */
    public static string TokenOf(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Error => StyleTokens.Error,
            DiagnosticSeverity.Warning => StyleTokens.Warning,
            DiagnosticSeverity.Information => StyleTokens.Information,
            _ => StyleTokens.Muted,
        };
    }

    /**
    * <summary>
    * The token of the mark over a problem's text: for a hint, what it says of the code when it says so.
    * </summary>
    * <param name="diagnostic">The problem.</param>
    * <returns>The token.</returns>
    */
    public static string MarkOf(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return diagnostic.Severity switch
        {
            DiagnosticSeverity.Error => StyleTokens.EditorDiagnosticError,
            DiagnosticSeverity.Warning => StyleTokens.EditorDiagnosticWarning,
            _ when diagnostic.IsUnnecessary => StyleTokens.EditorDiagnosticUnnecessary,
            _ when diagnostic.IsDeprecated => StyleTokens.EditorDiagnosticDeprecated,
            DiagnosticSeverity.Information => StyleTokens.EditorDiagnosticInformation,
            _ => StyleTokens.EditorDiagnosticHint,
        };
    }
}
