/**
* FileCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The file commands (New File, Open File with a pick list that completes paths, Save,
* Save As, Save All, Revert File, Reopen with Encoding, Save with Encoding, Change Line
* Ending, and Change File Type), the standard preset's Ctrl+N, Ctrl+O, and Ctrl+S, and their items in the File
* menu, before Close Tab and Quit.
*/

using Termde.Core.Buffers;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Contributes the file commands, their keys in the standard preset, and their menu items.
* The commands that act on a file act on the editor the editor area shows, wherever the
* focus is (the context key <see cref="Workbench.ActiveEditorKey"/>).
* </summary>
* <param name="workbench">The workbench, whose editor on top the commands act on.</param>
* <param name="files">Opens, saves, and asks.</param>
* <param name="dialogs">Asks for the file to open.</param>
*/
public sealed class FileCommands(Workbench workbench, FileActions files, IDialogService dialogs) : ICommandContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The id of the command that creates an untitled buffer.</summary> */
    public const string NewId = "file.new";

    /** <summary>The id of the command that asks for a file and opens it.</summary> */
    public const string OpenId = "file.open";

    /** <summary>The id of the command that saves the file shown.</summary> */
    public const string SaveId = "file.save";

    /** <summary>The id of the command that saves the file shown under another path.</summary> */
    public const string SaveAsId = "file.saveAs";

    /** <summary>The id of the command that saves every file with unsaved changes.</summary> */
    public const string SaveAllId = "file.saveAll";

    /** <summary>The id of the command that reads the file shown again.</summary> */
    public const string RevertId = "file.revert";

    /** <summary>The id of the command that reads the file shown again in an encoding chosen.</summary> */
    public const string ReopenWithEncodingId = "file.reopenWithEncoding";

    /** <summary>The id of the command that saves the file shown in an encoding chosen.</summary> */
    public const string SaveWithEncodingId = "file.saveWithEncoding";

    /** <summary>The id of the command that chooses the line ending the file shown is saved with.</summary> */
    public const string ChangeLineEndingId = "file.changeLineEnding";

    /** <summary>The id of the command that chooses the file type of the file shown, or has it detected again.</summary> */
    public const string ChangeFileTypeId = "file.changeFileType";

    /** <summary>The commands' category.</summary> */
    private const string Category = "File";

    /** <summary>When the commands on the file shown apply: while the editor area shows an editor.</summary> */
    private const string HasFile = Workbench.ActiveEditorKey;

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = NewId,
            Title = "New File",
            Category = Category,
            Handler = CommandDefinition.Run(_ => files.New()),
        };
        yield return new CommandDefinition
        {
            Id = OpenId,
            Title = "Open File...",
            Category = Category,
            Handler = (_, cancellationToken) => new ValueTask(OpenAsync(cancellationToken)),
        };
        yield return OnFile(SaveId, "Save", (buffer, cancellationToken) => files.SaveAsync(buffer, cancellationToken));
        yield return OnFile(SaveAsId, "Save As...", (buffer, cancellationToken) => files.SaveAsAsync(buffer, cancellationToken));
        yield return new CommandDefinition
        {
            Id = SaveAllId,
            Title = "Save All",
            Category = Category,
            Handler = (_, cancellationToken) => new ValueTask(files.SaveAllAsync(cancellationToken)),
        };
        yield return OnFile(RevertId, "Revert File", (buffer, _) => Task.FromResult(files.Revert(buffer)));
        yield return OnFile(ReopenWithEncodingId, "Reopen with Encoding...", (buffer, cancellationToken) => files.ReopenWithEncodingAsync(buffer, cancellationToken));
        yield return OnFile(SaveWithEncodingId, "Save with Encoding...", (buffer, cancellationToken) => files.SaveWithEncodingAsync(buffer, cancellationToken));
        yield return OnFile(ChangeLineEndingId, "Change Line Ending...", (buffer, cancellationToken) => files.ChangeLineEndingAsync(buffer, cancellationToken));
        yield return OnFile(ChangeFileTypeId, "Change File Type...", (buffer, cancellationToken) => files.ChangeFileTypeAsync(buffer, cancellationToken));
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset == KeymapPresets.Standard)
        {
            yield return new KeyBindingDefinition { Keys = "ctrl+n", Command = NewId };
            yield return new KeyBindingDefinition { Keys = "ctrl+o", Command = OpenId };
        }

        // Vim gives Ctrl+S no meaning of its own, so it saves in Vim mode too
        yield return new KeyBindingDefinition { Keys = "ctrl+s", Command = SaveId };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.File, Command = NewId, Group = 10, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = OpenId, Group = 10, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = SaveId, Group = 20, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = SaveAsId, Group = 20, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = SaveAllId, Group = 20, Order = 300 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = RevertId, Group = 30, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = ReopenWithEncodingId, Group = 30, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = SaveWithEncodingId, Group = 30, Order = 300 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = ChangeLineEndingId, Group = 30, Order = 400 };
        yield return new MenuItemDefinition { Menu = Menus.File, Command = ChangeFileTypeId, Group = 30, Order = 500 };
    }

    /**
    * <summary>
    * Asks for a file with a pick list of the folder typed, starting at the folder of the file
    * shown (or the workspace folder), and opens the file chosen.
    * </summary>
    * <param name="cancellationToken">Takes the list back.</param>
    * <returns>A task that completes when the file opened, or the list closed.</returns>
    */
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        PathCompletion completion = new(files.Resolve);
        PickListItem<string>? chosen = await dialogs.PickAsync(
            new PickList<string>
            {
                Title = "Open File",
                Placeholder = "Type a path; Tab completes a folder",
                Items = [],
                Text = StartingFolder(),
                ItemsFor = completion.ItemsFor,
            },
            cancellationToken);
        if (chosen is not null)
        {
            files.Open(chosen.Value);
        }
    }

    /**
    * <summary>
    * The folder Open File starts in, as typed: the folder of the file shown, from the
    * workspace folder and with a slash after it, or nothing for the workspace folder itself.
    * </summary>
    * <returns>The text the list opens with.</returns>
    */
    private string StartingFolder()
    {
        string? folder = workbench.ActiveEditor?.Buffer.Path is { } path ? Path.GetDirectoryName(path) : null;
        if (folder is null || string.Equals(Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(files.WorkspaceFolder), StringComparison.Ordinal))
        {
            return string.Empty;
        }

        return files.Display(folder).TrimEnd('/') + "/";
    }

    /**
    * <summary>
    * A command that acts on the buffer the editor area shows.
    * </summary>
    * <param name="id">The command's id.</param>
    * <param name="title">Its title.</param>
    * <param name="run">What it does to the buffer.</param>
    * <returns>The command.</returns>
    */
    private CommandDefinition OnFile(string id, string title, Func<EditorBuffer, CancellationToken, Task<bool>> run)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = HasFile,
            Handler = (_, cancellationToken) => workbench.ActiveEditor is { } editor ? new ValueTask(run(editor.Buffer, cancellationToken)) : ValueTask.CompletedTask,
        };
    }
}
