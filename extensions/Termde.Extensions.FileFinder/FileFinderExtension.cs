/**
* FileFinderExtension.cs
* Author: Eric Hooks, 2026
* Purpose: The File Finder, in the style of fzf and telescope.nvim: a large pick list over
* the workbench of the workspace's files, those git ignores left out, ranked by fuzzy match as
* the user types, with a preview of the selected file beside it. Enter opens the file in the
* current tab, in place of the one shown, and Ctrl+T in a new tab. In the standard preset
* Ctrl+F opens it, and the find bar moves to Ctrl+Shift+F. A built-in extension written only
* against Termde.Sdk, which the setting extensions.file-finder.enabled turns off.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Extensions;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;

namespace Termde.Extensions.FileFinder;

/**
* <summary>
* The File Finder extension: its command, which lists the workspace's files and opens the one
* chosen, the command Ctrl+T runs in its list, their key bindings, and its menu item.
* </summary>
* <param name="workbench">Answers the list when Ctrl+T chooses an item.</param>
* <param name="dialogs">Shows the list.</param>
* <param name="workspace">Tells whether the workspace has several folders, whose names go before the paths.</param>
* <param name="files">Lists the workspace's files.</param>
* <param name="opener">Opens the file chosen.</param>
* <param name="settings">Gives the editor's tab size, which the preview expands tabs to.</param>
*/
public sealed class FileFinderExtension(IWorkbench workbench, IDialogService dialogs, IWorkspace workspace, IWorkspaceFiles files, IFileOpener opener, ISettings settings)
    : IExtension, ICommandContributor, IKeyBindingContributor, IPresetKeyBindingContributor, IMenuContributor
{
    /** <summary>The extension's id, which names its setting, extensions.file-finder.enabled.</summary> */
    public const string ExtensionId = "file-finder";

    /** <summary>The id of the command that opens the finder.</summary> */
    public const string OpenId = "fileFinder.open";

    /** <summary>The id of the command that opens the selected file in a new tab, in the finder.</summary> */
    public const string OpenInNewTabId = "fileFinder.openInNewTab";

    /** <summary>The finder's pick list's id, in the context key pickList while it is open.</summary> */
    public const string PickListId = "fileFinder";

    /** <summary>The title of the finder's list.</summary> */
    public const string Title = "Go to File";

    /** <summary>The commands' category.</summary> */
    private const string Category = "File";

    /** <summary>While the finder's list is open.</summary> */
    private const string InFinder = $"{PickListContextKeys.Id} == {PickListId}";

    /** <summary>The id of the command that opens the find bar, which Ctrl+Shift+F runs while the finder has Ctrl+F.</summary> */
    private const string FindOpenId = "find.open";

    /**
    * <summary>
    * When the find bar can open, as find.open's own binding has it: the editor's text or the
    * find bar has the keyboard (the context keys are listed in docs/workbench.md).
    * </summary>
    */
    private const string Finding = "editorTextFocus || findFocus";

    /** <summary>The key of the editor's tab size setting, read by key: its definition belongs to the core.</summary> */
    private const string TabSizeKey = "editor.tab-size";

    /** <summary>The tab size when the setting is not there.</summary> */
    private const int DefaultTabSize = 4;

    /** <summary>Whether the list is open, or being made; a second Ctrl+F meanwhile does nothing.</summary> */
    private bool _running;

    /** <summary>Whether Ctrl+T chose the item, so it opens in a new tab.</summary> */
    private bool _inNewTab;

    /** <inheritdoc/> */
    public string Id => ExtensionId;

    /** <inheritdoc/> */
    public string Name => "File Finder";

    /** <inheritdoc/> */
    public string Description => "Go to File finds a workspace's file by fuzzy match as you type, with a preview beside the list, and opens it in the current tab, or a new one; in the standard preset Ctrl+F opens it, and Ctrl+Shift+F the find bar.";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = OpenId,
            Title = "Go to File...",
            Category = Category,
            Handler = (_, cancellationToken) => new ValueTask(OpenAsync(cancellationToken)),
        };
        yield return new CommandDefinition
        {
            Id = OpenInNewTabId,
            Title = "Open in New Tab",
            Category = Category,
            Enablement = InFinder,
            AvailableInDialogs = true,
            Handler = CommandDefinition.Run(_ => OpenInNewTab()),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        // In every preset, as telescope.nvim has it; only while the finder is open
        yield return new KeyBindingDefinition { Keys = "ctrl+t", Command = OpenInNewTabId, When = InFinder };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings(string preset)
    {
        if (preset != KeymapPresets.Standard)
        {
            yield break;
        }

        // After find's Ctrl+F in the preset's layer, so these win over it while the extension is on, and go with it
        yield return new KeyBindingDefinition { Keys = "ctrl+f", Command = OpenId };
        yield return new KeyBindingDefinition { Keys = "ctrl+shift+f", Command = FindOpenId, When = Finding };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // Between Open File and Open Folder
        yield return new MenuItemDefinition { Menu = Menus.File, Command = OpenId, Group = 10, Order = 250 };
    }

    /**
    * <summary>
    * Lists the workspace's files in the finder, and opens the one chosen: in the current tab,
    * in place of the file it shows, or in a new tab when Ctrl+T chose it. Does nothing while
    * the finder is open already.
    * </summary>
    * <param name="cancellationToken">Takes the list back.</param>
    * <returns>A task that completes when the file is open, or the list closed.</returns>
    */
    private async Task OpenAsync(CancellationToken cancellationToken)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        try
        {
            WorkspaceFileList list = await files.ListAsync(cancellationToken);
            bool several = workspace.Folders.Count > 1;
            PickListItem<WorkspaceFile>[] items = [.. list.Files.Select(file => new PickListItem<WorkspaceFile>(file, several ? Path.Join(file.Folder.Name, file.RelativePath) : file.RelativePath))];
            int tabSize = TabSize();
            _inNewTab = false;
            PickListItem<WorkspaceFile>? chosen = await dialogs.PickAsync(
                new PickList<WorkspaceFile>
                {
                    Title = list.IsTruncated ? $"{Title}: the first {list.Files.Count:N0} files" : Title,
                    Placeholder = "Type to find a file",
                    Items = items,
                    Id = PickListId,
                    Preview = (item, token) => FilePreview.ReadAsync(item.Value.Path, tabSize, token),
                },
                cancellationToken);
            if (chosen is not null)
            {
                opener.OpenFile(chosen.Value.Path, _inNewTab ? EditorPlacement.OwnTab : EditorPlacement.ActiveTab);
            }
        }
        finally
        {
            _running = false;
            _inNewTab = false;
        }
    }

    /**
    * <summary>
    * Chooses the finder's selected file to open in a new tab.
    * </summary>
    */
    private void OpenInNewTab()
    {
        _inNewTab = true;
        if (!workbench.AcceptDialog())
        {
            // Nothing matches, so the list stays open, and Enter later opens in the current tab
            _inNewTab = false;
        }
    }

    /**
    * <summary>
    * The editor's tab size, from its setting when the core has registered it.
    * </summary>
    * <returns>The cells between tab stops.</returns>
    */
    private int TabSize()
    {
        return settings.TryGetDefinition(TabSizeKey, out SettingDefinition? definition) && definition is Setting<long> tabSize
            ? (int)Math.Clamp(settings.GetValue(tabSize), 1, 32)
            : DefaultTabSize;
    }
}
