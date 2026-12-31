/**
* IWorkspaceEditor.cs
* Author: Eric Hooks, 2026
* Purpose: Lets a feature change the text of several files at once, as renaming a name does.
*/

using Termde.Sdk.Commands;

namespace Termde.Sdk.Navigation;

/**
* <summary>
* Changes the text of files. Used on the editor's loop, as commands are.
* </summary>
*/
public interface IWorkspaceEditor
{
    /**
    * <summary>
    * Changes files, each as one undo step. One that is not open is opened, in a tab behind the
    * one on top. None is saved, so the user can look at the changes and undo them.
    * </summary>
    * <param name="files">What to change.</param>
    * <returns>How many files changed.</returns>
    * <exception cref="CommandException">A file's text is no longer what the changes are for, or a file cannot be opened: nothing was changed.</exception>
    */
    int Apply(IReadOnlyList<FileEdits> files);
}
