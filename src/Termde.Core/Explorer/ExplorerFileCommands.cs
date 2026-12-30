/**
* ExplorerFileCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands on the Explorer's files and folders: New File, New Folder, Rename,
* Move, Duplicate, Delete, and Delete Permanently, with their keys while the Explorer has the
* focus, and Copy Path and Copy Relative Path, which are also for the file in the editor.
* They are the items of the Explorer's context menu.
*/

using Termde.Core.Platform.Clipboard;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Context;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;

namespace Termde.Core.Explorer;

/**
* <summary>
* Contributes the Explorer's file commands, their keys, and its context menu.
* </summary>
* <param name="workbench">The workbench, whose active editor's path is copied when the Explorer does not have the focus.</param>
* <param name="explorer">The Explorer, whose selected item the commands are for.</param>
* <param name="actions">What the commands do.</param>
* <param name="clipboard">Where paths are copied to.</param>
* <param name="context">Tells whether the Explorer has the focus.</param>
*/
public sealed class ExplorerFileCommands(Workbench workbench, FileExplorer explorer, ExplorerFileActions actions, IClipboard clipboard, IContextKeys context)
    : ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The id of the command that creates a file.</summary> */
    public const string NewFileId = "explorer.newFile";

    /** <summary>The id of the command that creates a folder.</summary> */
    public const string NewFolderId = "explorer.newFolder";

    /** <summary>The id of the command that gives the selected item another name.</summary> */
    public const string RenameId = "explorer.rename";

    /** <summary>The id of the command that moves the selected item to another folder.</summary> */
    public const string MoveId = "explorer.move";

    /** <summary>The id of the command that copies the selected item beside itself.</summary> */
    public const string DuplicateId = "explorer.duplicate";

    /** <summary>The id of the command that moves the selected item to the trash.</summary> */
    public const string DeleteId = "explorer.delete";

    /** <summary>The id of the command that deletes the selected item for good.</summary> */
    public const string DeletePermanentlyId = "explorer.deletePermanently";

    /** <summary>The id of the command that copies an item's full path.</summary> */
    public const string CopyPathId = "file.copyPath";

    /** <summary>The id of the command that copies an item's path from the workspace folder it is in.</summary> */
    public const string CopyRelativePathId = "file.copyRelativePath";

    /** <summary>The category of the commands on the Explorer's items.</summary> */
    private const string Category = "Explorer";

    /** <summary>When the commands that need no item apply: while the Explorer has the focus.</summary> */
    private const string ExplorerFocus = $"{Workbench.FocusedTreeKey} == '{FileExplorer.ViewId}'";

    /** <summary>When the commands on an item apply: while one is selected in the Explorer with the focus.</summary> */
    private const string ItemFocus = $"{ExplorerFocus} && {Workbench.TreeHasSelectionKey}";

    /** <summary>How long the status bar says what was copied.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(5);

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return Command(NewFileId, "New File...", ExplorerFocus, actions.CreateFileAsync);
        yield return Command(NewFolderId, "New Folder...", ExplorerFocus, actions.CreateFolderAsync);
        yield return Command(RenameId, "Rename...", ItemFocus, actions.RenameAsync);
        yield return Command(MoveId, "Move...", ItemFocus, actions.MoveAsync);
        yield return Command(DuplicateId, "Duplicate...", ItemFocus, actions.DuplicateAsync);
        yield return Command(DeleteId, "Delete...", ItemFocus, cancellationToken => actions.DeleteAsync(permanently: false, cancellationToken));
        yield return Command(DeletePermanentlyId, "Delete Permanently...", ItemFocus, cancellationToken => actions.DeleteAsync(permanently: true, cancellationToken));
        yield return CopyCommand(CopyPathId, "Copy Path", path => path);
        yield return CopyCommand(CopyRelativePathId, "Copy Relative Path", RelativePath);
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        yield return new KeyBindingDefinition { Keys = "insert", Command = NewFileId, When = ExplorerFocus };
        yield return new KeyBindingDefinition { Keys = "f2", Command = RenameId, When = ItemFocus };
        yield return new KeyBindingDefinition { Keys = "delete", Command = DeleteId, When = ItemFocus };
        yield return new KeyBindingDefinition { Keys = "shift+delete", Command = DeletePermanentlyId, When = ItemFocus };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        // Vim's Ctrl+K belongs to Insert mode; termde's other sequences start with it in every preset
        yield return new KeyBindingDefinition { Keys = "ctrl+k p", Command = CopyPathId };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = NewFileId, Group = 10, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = NewFolderId, Group = 10, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = RenameId, Group = 20, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = MoveId, Group = 20, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = DuplicateId, Group = 20, Order = 300 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = CopyPathId, Group = 30, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = CopyRelativePathId, Group = 30, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = DeleteId, Group = 40, Order = 100 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = DeletePermanentlyId, Group = 40, Order = 200 };
        yield return new MenuItemDefinition { Menu = Menus.Explorer, Command = ExplorerCommands.RefreshId, Group = 50, Order = 100 };
    }

    /**
    * <summary>
    * Makes a command on the Explorer's items.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="condition">When it applies.</param>
    * <param name="run">What it does.</param>
    * <returns>The command.</returns>
    */
    private static CommandDefinition Command(string id, string title, string condition, Func<CancellationToken, Task> run)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = Category,
            Enablement = condition,
            Handler = (_, cancellationToken) => new ValueTask(run(cancellationToken)),
        };
    }

    /**
    * <summary>
    * Makes a command that copies a path.
    * </summary>
    * <param name="id">Its id.</param>
    * <param name="title">Its title.</param>
    * <param name="form">Turns the full path into the text copied.</param>
    * <returns>The command.</returns>
    */
    private CommandDefinition CopyCommand(string id, string title, Func<string, string> form)
    {
        return new CommandDefinition
        {
            Id = id,
            Title = title,
            Category = "File",
            Enablement = $"{Workbench.ActiveEditorKey} || {ExplorerFocus}",
            Handler = (_, cancellationToken) => new ValueTask(CopyAsync(form, cancellationToken)),
        };
    }

    /**
    * <summary>
    * Copies the path of the item selected in the Explorer when it has the focus (the
    * workspace folder's when none is selected), and otherwise of the file in the editor.
    * </summary>
    * <param name="form">Turns the full path into the text copied.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the path is on the clipboard.</returns>
    * <exception cref="CommandException">The editor's text has no path yet, or the clipboard could not be written.</exception>
    */
    private async Task CopyAsync(Func<string, string> form, CancellationToken cancellationToken)
    {
        string path;
        if (context.GetValue(Workbench.FocusedTreeKey) is FileExplorer.ViewId)
        {
            path = explorer.SelectedPath ?? explorer.Root;
        }
        else if (workbench.ActiveEditor is { } editor)
        {
            path = editor.Buffer.Path ?? throw new CommandException($"{editor.Buffer.Name} has no path until it is saved.");
        }
        else
        {
            return;
        }

        string text = form(path);
        try
        {
            await clipboard.SetTextAsync(text, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException)
        {
            throw new CommandException($"Cannot copy the path: {exception.Message}", exception);
        }

        workbench.ShowStatusMessage($"Copied {text}", MessageDuration);
    }

    /**
    * <summary>
    * A path from the workspace's folder it is in, as VS Code gives it in a workspace of
    * several folders.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The path from there, such as "src/a.txt"; the full path when it is in none of them.</returns>
    */
    private string RelativePath(string path)
    {
        return explorer.FolderOf(path) is { } folder ? Path.GetRelativePath(folder, path) : path;
    }
}
