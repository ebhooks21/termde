/**
* BufferDiagnostic.cs
* Author: Eric Hooks, 2026
* Purpose: A problem in an open file, with where it is in the text now.
*/

using Termde.Sdk.Diagnostics;
using Termde.Sdk.Text;

namespace Termde.Core.Diagnostics;

/**
* <summary>
* A problem in an open file.
* </summary>
* <param name="Diagnostic">The problem.</param>
* <param name="Span">Where it is in the buffer's text; empty for a place between two characters.</param>
*/
public sealed record BufferDiagnostic(Diagnostic Diagnostic, TextSpan Span);
