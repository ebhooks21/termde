/**
* DiagnosticText.cs
* Author: Eric Hooks, 2026
* Purpose: How a problem is put into words: on one line, and as the title of its whole message.
*/

using Termde.Sdk.Diagnostics;

namespace Termde.Core.Diagnostics;

/**
* <summary>
* The words for problems.
* </summary>
*/
public static class DiagnosticText
{
    /**
    * <summary>
    * Puts a problem on one line: its message, and then what found it and its code.
    * </summary>
    * <param name="diagnostic">The problem.</param>
    * <returns>The line, such as "Use of undeclared identifier 'x' [clang undeclared_var_use]".</returns>
    */
    public static string Line(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        string message = string.Join(' ', diagnostic.Message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string origin = Origin(diagnostic);
        return origin.Length == 0 ? message : $"{message} [{origin}]";
    }

    /**
    * <summary>
    * The title of a problem's whole message.
    * </summary>
    * <param name="diagnostic">The problem.</param>
    * <returns>The title, such as "Error (CS0029)".</returns>
    */
    public static string Title(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        string origin = Origin(diagnostic);
        return origin.Length == 0 ? diagnostic.Severity.ToString() : $"{diagnostic.Severity} ({origin})";
    }

    /**
    * <summary>
    * What found a problem, and its code, as far as they are known.
    * </summary>
    * <param name="diagnostic">The problem.</param>
    * <returns>The words; empty when neither is known.</returns>
    */
    private static string Origin(Diagnostic diagnostic)
    {
        return string.Join(' ', new[] { diagnostic.Source, diagnostic.Code }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }
}
