/**
* WorkspaceEditor.cs
* Author: Eric Hooks, 2026
* Purpose: Changes the text of several files at once: all of them or, when one is not as
* expected, none.
*/

using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Navigation;
using Termde.Sdk.Text;

namespace Termde.Core.Navigation;

/**
* <summary>
* Changes files in their editors, opening those that are not open.
* </summary>
* <param name="buffers">The open files.</param>
* <param name="workbench">Shows them.</param>
*/
public sealed class WorkspaceEditor(BufferManager buffers, Workbench workbench) : IWorkspaceEditor
{
    /** <inheritdoc/> */
    public int Apply(IReadOnlyList<FileEdits> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        List<EditorBuffer> opened = [];
        List<(EditorBuffer Buffer, List<TextEdit> Edits)> changes = [];
        EditorBuffer? shown = workbench.ActiveEditor?.Buffer;
        try
        {
            foreach (FileEdits file in files)
            {
                EditorBuffer? buffer = buffers.Find(file.Path);
                if (buffer is null)
                {
                    buffer = Open(file.Path);
                    opened.Add(buffer);
                }
                else if (file.Text is not null && !ReferenceEquals(file.Text, buffer.Text.Current))
                {
                    throw new CommandException($"{buffer.Name} was edited meanwhile, so nothing was changed; try again.");
                }

                // Every edit of a file is for its text before any of them
                IReadOnlyList<TextEdit> edits = file.GetEdits(buffer.Text.Current);
                if (changes.Find(change => change.Buffer == buffer).Edits is { } same)
                {
                    same.AddRange(edits);
                }
                else
                {
                    changes.Add((buffer, [.. edits]));
                }
            }
        }
        catch
        {
            foreach (EditorBuffer buffer in opened)
            {
                buffers.Close(buffer);
            }

            throw;
        }
        finally
        {
            // Opening a file makes it the last used
            if (shown is { IsClosed: false } && opened.Count > 0)
            {
                buffers.Activate(shown);
            }
        }

        int count = 0;
        foreach ((EditorBuffer buffer, List<TextEdit> edits) in changes)
        {
            Editor editor = workbench.AddEditor(buffer);
            count += editor.EditThroughout(edits) ? 1 : 0;
        }

        return count;
    }

    /**
    * <summary>
    * Opens a file to change.
    * </summary>
    * <param name="path">The file.</param>
    * <returns>Its buffer.</returns>
    * <exception cref="CommandException">It cannot be opened.</exception>
    */
    private EditorBuffer Open(string path)
    {
        if (!File.Exists(path))
        {
            throw new CommandException($"{path} does not exist, so nothing was changed.");
        }

        try
        {
            return buffers.Open(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TextTooLongException or NotTextFileException)
        {
            throw new CommandException($"{Path.GetFileName(path)} could not be opened, so nothing was changed: {exception.Message}", exception);
        }
    }
}
