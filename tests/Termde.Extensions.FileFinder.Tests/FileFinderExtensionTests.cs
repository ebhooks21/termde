/**
* FileFinderExtensionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the File Finder run through the core's real workbench, keymap, and
* commands: Ctrl+F lists the workspace's files with a preview of the one selected, typing
* filters them, Enter opens the file in the current tab and Ctrl+T in a new one, Escape
* closes the list, several folders name the paths, a long list says it was cut, a second
* Ctrl+F while the files are listed does nothing, and what the extension contributes.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Extensions;
using Termde.Core.Events;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;

namespace Termde.Extensions.FileFinder.Tests;

/**
* <summary>
* Tests for <see cref="FileFinderExtension"/>.
* </summary>
*/
public sealed class FileFinderExtensionTests : IDisposable
{
    /** <summary>The workspace's folder, deleted afterwards.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-finder-").FullName;

    /** <summary>The loop, and the context the commands' awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The settings, with the editor's tab size.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The workspace, with one folder unless a test gives it more.</summary> */
    private readonly FakeWorkspace _workspace = new();

    /** <summary>The workspace's files, as the test sets them.</summary> */
    private readonly FakeFiles _files = new();

    /** <summary>Records the files opened.</summary> */
    private readonly FakeOpener _opener = new();

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The workbench, in a 100 by 30 window, wide enough for the preview.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The extension under test.</summary> */
    private readonly FileFinderExtension _finder;

    /**
    * <summary>
    * Creates the workbench with the dialogs' commands and the extension's, and their
    * bindings in the standard preset, in a 100 by 30 window.
    * </summary>
    */
    public FileFinderExtensionTests()
    {
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(_registry, _events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(_registry, _context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, dispatcher, _context, _events, _settings, NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(_loop, _events, _context, notifications, keymap, _registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles("/config.toml", _folder, "/home"), time);
        _settings.Register(EditorSettings.TabSize);
        _workspace.Folders = [new WorkspaceFolder(_folder, "project")];
        _finder = new FileFinderExtension(_workbench, _workbench, _workspace, _files, _opener, _settings);

        DialogCommands dialogs = new(_workbench);
        foreach (CommandDefinition command in dialogs.GetCommands().Concat(_finder.GetCommands()))
        {
            _registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, [.. dialogs.GetKeyBindings(), .. _finder.GetKeyBindings()]);
        keymap.SetLayer(KeymapLayer.Preset, [.. _finder.GetKeyBindings(KeymapPresets.Standard)]);
        _workbench.SetWindowSize(100, 30);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Ctrl+F lists the workspace's files in the large list, in the order given, with the
    * selected one previewed beside it (its tabs at the editor's tab size); typing filters
    * them and the preview follows; Enter opens the file chosen in the current tab, in place
    * of the one it shows.
    * </summary>
    */
    [Fact]
    public void CtrlFListsTheFilesAndEnterOpensOneInTheCurrentTab()
    {
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [EditorSettings.TabSize.Key] = 2L });
        _files.Files = [File("README.md", "# Read me\n"), File("docs/guide.md", "guide"), File("src/main.cs", "class Main\n{\n\tint x;\n}\n")];

        Press("ctrl+f");
        DialogView dialog = Dialog();
        Assert.Equal(FileFinderExtension.Title, dialog.Title);
        Assert.Equal(["README.md", "docs/guide.md", "src/main.cs"], Items());
        Assert.Equal(FileFinderExtension.PickListId, _context.GetValue(PickListContextKeys.Id));
        Assert.Equal(["# Read me"], Preview(["# Read me"]));

        Press("m", "a", "i", "n");
        Assert.Equal(["src/main.cs"], Items());
        Assert.Equal(["class Main", "{", "  int x;", "}"], Preview(["class Main", "{", "  int x;", "}"]));

        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal([(Path.Combine(_folder, "src", "main.cs"), EditorPlacement.ActiveTab)], _opener.Opened);
    }

    /**
    * <summary>
    * Ctrl+T in the finder opens the selected file in a new tab; the next Enter opens in the
    * current tab again. With nothing matching, Ctrl+T leaves the list open; outside the
    * finder it does nothing.
    * </summary>
    */
    [Fact]
    public void CtrlTOpensTheFileInANewTab()
    {
        _files.Files = [File("a.txt", "a"), File("b.txt", "b")];

        Press("ctrl+f", "down", "ctrl+t");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal([(Path.Combine(_folder, "b.txt"), EditorPlacement.OwnTab)], _opener.Opened);

        Press("ctrl+f", "z", "ctrl+t");
        Assert.NotNull(_workbench.Current.Dialog);
        Press("backspace", "enter");
        Assert.Equal((Path.Combine(_folder, "a.txt"), EditorPlacement.ActiveTab), _opener.Opened[^1]);

        Press("ctrl+t");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(2, _opener.Opened.Count);
        Assert.Equal(string.Empty, _context.GetValue(PickListContextKeys.Id));
    }

    /**
    * <summary>
    * Escape closes the finder without opening anything.
    * </summary>
    */
    [Fact]
    public void EscapeClosesTheFinder()
    {
        _files.Files = [File("a.txt", "a")];

        Press("ctrl+f", "escape");

        Assert.Null(_workbench.Current.Dialog);
        Assert.Empty(_opener.Opened);
    }

    /**
    * <summary>
    * In a workspace of several folders, each path starts with its folder's name; a list cut
    * at the limit says so in its title.
    * </summary>
    */
    [Fact]
    public void SeveralFoldersNameThePaths()
    {
        WorkspaceFolder app = new(Path.Combine(_folder, "app"), "app");
        WorkspaceFolder lib = new(Path.Combine(_folder, "lib"), "lib");
        _workspace.Folders = [app, lib];
        _files.Files = [new WorkspaceFile(Path.Combine(app.Path, "a.txt"), "a.txt", app), new WorkspaceFile(Path.Combine(lib.Path, "b.txt"), "b.txt", lib)];
        _files.IsTruncated = true;

        Press("ctrl+f");

        Assert.Equal($"{FileFinderExtension.Title}: the first 2 files", Dialog().Title);
        Assert.Equal([Path.Join("app", "a.txt"), Path.Join("lib", "b.txt")], Items());
    }

    /**
    * <summary>
    * Ctrl+F again while the files are still being listed does nothing: one list opens.
    * </summary>
    */
    [Fact]
    public void ASecondCtrlFWhileListingDoesNothing()
    {
        _files.Files = [File("a.txt", "a")];
        _files.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Press("ctrl+f", "ctrl+f");
        Assert.Equal(1, _files.Calls);
        Assert.Null(_workbench.Current.Dialog);

        _files.Gate.SetResult();
        _loop.Until(() => _workbench.Current.Dialog is not null);
        Press("escape", "ctrl+f");
        Assert.Equal(2, _files.Calls);
        Assert.NotNull(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * The extension's id names its setting; its bindings are Ctrl+T in its list in every
    * preset, and in the standard preset Ctrl+F for the finder and Ctrl+Shift+F for the find
    * bar, on the find bar's own condition; its menu item is on the File menu between Open
    * File and Open Folder.
    * </summary>
    */
    [Fact]
    public void TheExtensionContributesItsCommandsKeysAndMenuItem()
    {
        Assert.Equal("extensions.file-finder.enabled", ExtensionHost.EnabledSetting(_finder).Key);
        Assert.Equal([FileFinderExtension.OpenId, FileFinderExtension.OpenInNewTabId], _finder.GetCommands().Select(command => command.Id));
        Assert.Equal(
            [("ctrl+t", FileFinderExtension.OpenInNewTabId, $"{PickListContextKeys.Id} == {FileFinderExtension.PickListId}")],
            _finder.GetKeyBindings().Select(binding => (binding.Keys, binding.Command, binding.When)));
        Assert.Equal(
            [("ctrl+f", FileFinderExtension.OpenId, null), ("ctrl+shift+f", "find.open", $"{Workbench.EditorTextFocusKey} || {Workbench.FindFocusKey}")],
            _finder.GetKeyBindings(KeymapPresets.Standard).Select(binding => (binding.Keys, binding.Command, binding.When)));
        Assert.Empty(_finder.GetKeyBindings("vim"));
        MenuItemDefinition item = Assert.Single(_finder.GetMenuItems());
        Assert.Equal((Menus.File, FileFinderExtension.OpenId, 10, 250), (item.Menu, item.Command, item.Group, item.Order));
    }

    /**
    * <summary>
    * Writes a file in the workspace's folder, and makes its entry in the file list.
    * </summary>
    * <param name="relative">Its path from the folder, with slashes.</param>
    * <param name="text">Its text.</param>
    * <returns>Its entry.</returns>
    */
    private WorkspaceFile File(string relative, string text)
    {
        string path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, text);
        return new WorkspaceFile(path, relative, _workspace.Folders[0]);
    }

    /**
    * <summary>
    * Presses keys, each running on the loop with what it posts.
    * </summary>
    * <param name="keys">The keys, such as "ctrl+f" or "a".</param>
    */
    private void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            _loop.Run(() => _keys.Press(KeyChord.Parse(key)));
        }
    }

    /**
    * <summary>
    * The open dialog, which must be open.
    * </summary>
    * <returns>The dialog.</returns>
    */
    private DialogView Dialog()
    {
        return Assert.IsType<DialogView>(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * The titles of the items the open list shows.
    * </summary>
    * <returns>The titles.</returns>
    */
    private string[] Items()
    {
        return [.. Dialog().Items.Select(item => item.Text.Text)];
    }

    /**
    * <summary>
    * Waits for the preview to show some lines, read off the loop, and returns them.
    * </summary>
    * <param name="expected">The lines it should come to show.</param>
    * <returns>The lines shown.</returns>
    */
    private string[] Preview(string[] expected)
    {
        _loop.Until(() => Dialog().Preview is { } preview && preview.Lines.Select(line => line.Text).SequenceEqual(expected));
        return [.. Dialog().Preview!.Lines.Select(line => line.Text)];
    }

    /**
    * <summary>
    * A workspace whose folders the test sets.
    * </summary>
    */
    private sealed class FakeWorkspace : IWorkspace
    {
        /** <inheritdoc/> */
        public string Folder => Folders[0].Path;

        /** <inheritdoc/> */
        public bool IsWorkspace => Folders.Count > 1;

        /** <inheritdoc/> */
        public string Name => "project";

        /** <inheritdoc/> */
        public IReadOnlyList<WorkspaceFolder> Folders { get; set; } = [];

        /** <inheritdoc/> */
        public bool IsTrusted => true;
    }

    /**
    * <summary>
    * A file list the test sets, which can wait to be let go.
    * </summary>
    */
    private sealed class FakeFiles : IWorkspaceFiles
    {
        /** <summary>The files.</summary> */
        public IReadOnlyList<WorkspaceFile> Files { get; set; } = [];

        /** <summary>Whether the list was cut at the limit.</summary> */
        public bool IsTruncated { get; set; }

        /** <summary>Completed to let the list go; null to give it at once.</summary> */
        public TaskCompletionSource? Gate { get; set; }

        /** <summary>How many times the list was asked for.</summary> */
        public int Calls { get; private set; }

        /** <inheritdoc/> */
        public async Task<WorkspaceFileList> ListAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Gate is { } gate)
            {
                await gate.Task;
            }

            return new WorkspaceFileList(Files, IsTruncated);
        }
    }

    /**
    * <summary>
    * Records the files opened, and where.
    * </summary>
    */
    private sealed class FakeOpener : IFileOpener
    {
        /** <summary>The files opened, in order, and where.</summary> */
        public List<(string Path, EditorPlacement Placement)> Opened { get; } = [];

        /** <inheritdoc/> */
        public bool OpenFile(string path, EditorPlacement placement = EditorPlacement.OwnTab)
        {
            Opened.Add((path, placement));
            return true;
        }
    }
}
