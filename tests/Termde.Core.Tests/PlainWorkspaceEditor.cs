/**
* PlainWorkspaceEditor.cs
* Author: Eric Hooks, 2026
* Purpose: Changes open files for tests of what asks for it, without a workbench.
*/

using Termde.Core.Buffers;
using Termde.Sdk.Commands;
using Termde.Sdk.Navigation;

namespace Termde.Core.Tests;

/**
* <summary>
* Changes the text of buffers, opening files that are not open.
* </summary>
* <param name="buffers">The buffers.</param>
*/
internal sealed class PlainWorkspaceEditor(BufferManager buffers) : IWorkspaceEditor
{
    /** <inheritdoc/> */
    public int Apply(IReadOnlyList<FileEdits> files)
    {
        foreach (FileEdits file in files)
        {
            EditorBuffer buffer = buffers.Open(file.Path);
            if (file.Text is not null && !ReferenceEquals(file.Text, buffer.Text.Current))
            {
                throw new CommandException("It was edited.");
            }

            buffer.Text.Edit([.. file.GetEdits(buffer.Text.Current).OrderBy(edit => edit.Offset)]);
        }

        return files.Count;
    }
}
