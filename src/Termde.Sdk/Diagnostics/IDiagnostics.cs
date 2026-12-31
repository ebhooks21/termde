/**
* IDiagnostics.cs
* Author: Eric Hooks, 2026
* Purpose: The contract that takes the problems found in files, which termde marks in the text,
* lists, and counts.
*/

namespace Termde.Sdk.Diagnostics;

/**
* <summary>
* Takes the problems found in files. Each finder has a name of its own, and only ever replaces
* what it found itself. Call it on the editor's loop thread.
* </summary>
*/
public interface IDiagnostics
{
    /**
    * <summary>
    * Replaces what a finder found in a file. In an open file, the problems then move with
    * the text as it is edited, until they are replaced again.
    * </summary>
    * <param name="owner">The finder's name, such as "build".</param>
    * <param name="path">The file's full path.</param>
    * <param name="diagnostics">The problems, in any order; empty for none.</param>
    */
    void Replace(string owner, string path, IReadOnlyList<Diagnostic> diagnostics);

    /**
    * <summary>
    * Removes everything a finder found.
    * </summary>
    * <param name="owner">The finder's name.</param>
    */
    void Clear(string owner);
}
