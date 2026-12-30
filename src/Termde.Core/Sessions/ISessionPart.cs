/**
* ISessionPart.cs
* Author: Eric Hooks, 2026
* Purpose: The contract of a feature that keeps part of the session: what it writes to its
* table of the session file as termde exits in a workspace, and puts back from it when termde
* opens that workspace again.
*/

namespace Termde.Core.Sessions;

/**
* <summary>
* Part of the session, kept by the feature whose state it is: the editors, the workbench's
* layout, the Explorer's expanded folders, the palette's recent commands. Each part has a
* table of its own in the session file. Its methods run on the editor's loop thread.
* </summary>
*/
public interface ISessionPart
{
    /** <summary>The name of the part's table in the session file, such as <c>editors</c>.</summary> */
    string Name { get; }

    /**
    * <summary>
    * Writes the part's state to its table, as termde exits. A part with nothing to keep
    * leaves the table empty, and it is left out of the file.
    * </summary>
    * <param name="table">The part's table, empty.</param>
    */
    void Save(SessionTable table);

    /**
    * <summary>
    * Puts the part's state back from its table, as termde starts. The parts are restored in
    * the order they were registered, so one can rely on what an earlier one put back. The
    * file may have been edited by hand or written by another version of termde: a value
    * missing or of the wrong type is skipped, never an error.
    * </summary>
    * <param name="table">The part's table; empty when the file has none.</param>
    */
    void Restore(SessionTable table);
}
