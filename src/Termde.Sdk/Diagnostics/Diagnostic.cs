/**
* Diagnostic.cs
* Author: Eric Hooks, 2026
* Purpose: A problem found in a file, such as an error, whoever found it: a language server, or
* later a build.
*/

using Termde.Sdk.Text;

namespace Termde.Sdk.Diagnostics;

/** <summary>How bad a problem is, the worst first.</summary> */
public enum DiagnosticSeverity
{
    /** <summary>The code does not work.</summary> */
    Error,

    /** <summary>The code is most likely wrong.</summary> */
    Warning,

    /** <summary>Something to know.</summary> */
    Information,

    /** <summary>A suggestion, marked in the text but not listed as a problem.</summary> */
    Hint,
}

/**
* <summary>
* A problem in a file.
* </summary>
* <param name="Range">Where it is, in UTF-16 code units; empty for a place between two characters.</param>
* <param name="Severity">How bad it is.</param>
* <param name="Message">What is wrong, in one or more lines.</param>
*/
public sealed record Diagnostic(TextRange Range, DiagnosticSeverity Severity, string Message)
{
    /** <summary>The problem's code, such as "CS0029"; null for none.</summary> */
    public string? Code { get; init; }

    /** <summary>What found it, as the user knows it, such as "clang"; null when that is not said.</summary> */
    public string? Source { get; init; }

    /** <summary>Whether the code there has no use, such as an import nothing uses.</summary> */
    public bool IsUnnecessary { get; init; }

    /** <summary>Whether what is used there is deprecated.</summary> */
    public bool IsDeprecated { get; init; }

    /** <summary>What the source keeps with it, to find fixes for it; null for nothing.</summary> */
    public object? Data { get; init; }
}
