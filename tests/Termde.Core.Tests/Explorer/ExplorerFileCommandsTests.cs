/**
* ExplorerFileCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the Explorer's file commands on real folders, through their keys and the
* context menu: creating files and folders, renaming, moving, and duplicating with the open
* tabs following; the names and paths refused; deleting to the trash, for good, and for good
* after the trash refused; unsaved changes kept; copying paths; failures reported; and a key
* pressed twice asking once.
*/

using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Explorer;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Platform.Trash;
using Termde.Core.Tests.VersionControl;
using Termde.Core.Tests.Workspaces;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Explorer;

/**
* <summary>
* Tests for <see cref="ExplorerFileCommands"/> and <see cref="ExplorerFileActions"/>.
* </summary>
*/
public sealed class ExplorerFileCommandsTests : IDisposable
{
    /** <summary>The workspace folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-explorer-files-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The loop and the synchronization context the awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>Where failures are reported.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The workbench, in a 100 by 40 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Shows the buffers in editors.</summary> */
    private readonly EditorService _editors;

    /** <summary>The trash, a folder beside the workspace.</summary> */
    private readonly FakeTrash _trash = new();

    /** <summary>The clipboard.</summary> */
    private readonly FakeClipboard _clipboard = new();

    /** <summary>The workspace, the folder alone until a test shows others.</summary> */
    private readonly TestWorkspace _workspace;

    /** <summary>The Explorer.</summary> */
    private readonly FileExplorer _explorer;

    /**
    * <summary>
    * Creates the workbench with the commands the Explorer's tests press keys of, in a 100 by
    * 40 window, and the Explorer of a folder with src/a.txt, src/b.txt, and c.txt, open and
    * with the focus.
    * </summary>
    */
    public ExplorerFileCommandsTests()
    {
        Write("src/a.txt", "a");
        Write("src/b.txt", "b");
        Write("c.txt", "c");
        ContextKeys context = new(_events);
        Settings settings = new();
        foreach (SettingDefinition setting in new ISettingContributor[] { new FileSettings(), new BufferSettings(), new EditorSettings(), new WorkbenchSettings(), new ExplorerSettings() }.SelectMany(contributor => contributor.GetSettings()))
        {
            settings.Register(setting);
        }

        FakeTimeProvider time = new();
        _notifications = new NotificationService(_events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(registry, context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, _dispatcher, context, _events, settings, NullLogger<KeyInput>.Instance);
        ConfigurationFiles files = new("/config.toml", _folder, "/home/user");
        ThemeService themes = new([new WorkbenchThemeTokens(), new ExplorerThemeTokens()], _events);
        _workbench = new Workbench(_loop, _events, context, _notifications, keymap, registry, _dispatcher, themes, settings, files, time);
        _buffers = new BufferManager(settings, _notifications, _events, _loop, time, NullLogger<BufferManager>.Instance);
        FileActions actions = new(_buffers, _workbench, _workbench, _notifications, files, _loop);
        _editors = new EditorService(_buffers, _workbench, _notifications, actions);
        _workspace = new TestWorkspace(_folder, _events);
        _explorer = new FileExplorer(_workbench, actions, _workspace, settings, _events, _loop, new NothingIgnored(), FakeVersionControl.None(_workspace, _buffers, settings, _events, _loop), TimeProvider.System, NullLogger<FileExplorer>.Instance);
        ExplorerFileActions fileActions = new(_explorer, actions, _buffers, _workbench, _workbench, _notifications, _trash, NullLogger<ExplorerFileActions>.Instance);

        object[] contributors =
        [
            new TreeCommands(_workbench), new EditorCommands(_workbench), new EditingCommands(_workbench), new DialogCommands(_workbench), new MenuCommands(_workbench),
            new ExplorerCommands(_workbench, _explorer), new ExplorerFileCommands(_workbench, _explorer, fileActions, _clipboard, context),
        ];
        foreach (CommandDefinition command in contributors.OfType<ICommandContributor>().SelectMany(contributor => contributor.GetCommands()))
        {
            registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, contributors.OfType<IKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings()));
        keymap.SetLayer(KeymapLayer.Preset, contributors.OfType<IPresetKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings(KeymapPresets.Standard)));
        _loop.Run(() =>
        {
            _workbench.SetWindowSize(100, 40);
            foreach (MenuItemDefinition item in contributors.OfType<IMenuContributor>().SelectMany(contributor => contributor.GetMenuItems()))
            {
                _workbench.AddMenuItem(item);
            }

            _explorer.Show();
            _workbench.Focus(WorkbenchRegion.SidePanel);
        });
        WaitFor("src", "c.txt");
    }

    /** <summary>The open dialog.</summary> */
    private DialogView Dialog => _workbench.Current.Dialog ?? throw new InvalidOperationException("No dialog is open.");

    /** <inheritdoc/> */
    public void Dispose()
    {
        _explorer.Dispose();
        _editors.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
        Directory.Delete(_trash.Folder, recursive: true);
    }

    /**
    * <summary>
    * Insert creates a file in the folder selected, or beside the file selected, with the
    * folders in its name, selects it, and opens it; a name that ends with a slash makes a
    * folder, and so does New Folder.
    * </summary>
    */
    [Fact]
    public void InsertCreatesAFileWhereTheSelectionIs()
    {
        Select("src");
        Press("insert");
        Assert.Equal(("New File", "The file's name in src; a name such as a/b.txt makes the folder too, and one such as a/ only a folder:"), (Dialog.Title, Message()));
        Type("deep/new.txt");
        Press("enter");
        WaitFor("src", "  deep", "    new.txt", "  a.txt", "  b.txt", "c.txt");
        Until(() => _workbench.ActiveEditor is not null);
        Assert.Equal(At("src/deep/new.txt"), _explorer.SelectedPath);
        Assert.Equal(At("src/deep/new.txt"), _workbench.ActiveEditor!.Buffer.Path);
        Assert.Equal(string.Empty, File.ReadAllText(At("src/deep/new.txt")));

        Select("src", "src/a.txt");
        Press("insert");
        Type("docs/");
        Press("enter");
        WaitFor("src", "  deep", "    new.txt", "  docs", "  a.txt", "  b.txt", "c.txt");

        // The watching of the disk can show the folder before the command selects it
        Until(() => _explorer.SelectedPath == At("src/docs"));
        Assert.True(Directory.Exists(At("src/docs")));

        Select("c.txt");
        Run(ExplorerFileCommands.NewFolderId);
        Assert.Equal(("New Folder", "The folder's name in the workspace folder; a name such as a/b makes both:"), (Dialog.Title, Message()));
        Type("lib/inner");
        Press("enter");
        Until(() => _explorer.SelectedPath == At("lib/inner"));
        Assert.True(Directory.Exists(At("lib/inner")));
        Assert.Single(_workbench.Editors);
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * Names that cannot be used are refused while the prompt is open: empty ones, ones that
    * exist, "." and "..", one that starts or ends with a space, one below a file, and one a
    * tab has open though it is not on disk.
    * </summary>
    */
    [Fact]
    public void NamesThatCannotBeUsedAreRefused()
    {
        _loop.Run(() => _editors.Open(At("src/unsaved.txt")));
        Select("src");
        Press("insert");
        Press("enter");
        Assert.Equal("Enter a name.", Error());
        foreach ((string typed, string? problem) in new (string, string?)[]
        {
            ("a.txt", "src/a.txt already exists."),
            ("../c.txt", ".. is not a name."),
            ("/c.txt", "Leave out the / before the name."),
            ("new.txt ", "The name starts or ends with a space."),
            ("a.txt/b.txt", "src/a.txt is a file, not a folder."),
            ("unsaved.txt", "unsaved.txt is open in another tab; close it first."),
            ("/", "Enter a name."),
            ("ok.txt", null),
        })
        {
            Replace(typed);
            Assert.Equal((typed, problem), (typed, Error()));
        }

        Press("escape");
        Assert.Equal(["a.txt", "b.txt"], Names("src"));

        Select("src", "src/a.txt");
        Press("f2");
        foreach ((string typed, string? problem) in new (string, string?)[]
        {
            ("b.txt", "src/b.txt already exists."),
            ("deep/a.txt", "A name cannot have a / in it."),
            ("..", ".. is not a name."),
            ("unsaved.txt", "unsaved.txt is open in another tab; close it first."),
            ("a.txt", null),
        })
        {
            Replace(typed);
            Assert.Equal((typed, problem), (typed, Error()));
        }

        // Unchanged: nothing to do
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(["a.txt", "b.txt"], Names("src"));
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * F2 renames a file with its tab and unsaved changes following, and a folder with the
    * tabs of its files, expanded as it was with the folders below it.
    * </summary>
    */
    [Fact]
    public void F2RenamesWithTheTabsFollowing()
    {
        Editor editor = Open("src/a.txt");
        _loop.Run(() => editor.Buffer.Text.Insert(0, "changed "));
        Select("src", "src/a.txt");
        Press("f2");
        Assert.Equal(("Rename", "The new name of src/a.txt:", "a.txt"), (Dialog.Title, Message(), Dialog.Field!.Text));
        Replace("z.txt");
        Press("enter");
        Until(() => _explorer.SelectedPath == At("src/z.txt"));
        WaitFor("src", "  b.txt", "  z.txt", "c.txt");
        Assert.Equal((At("src/z.txt"), "changed a", true), (editor.Buffer.Path, editor.Text.GetText(), editor.Buffer.IsModified));
        Assert.Equal(("a", "Moved src/a.txt to src/z.txt"), (File.ReadAllText(At("src/z.txt")), Status()));

        Write("src/deep/d.txt", "d");
        Select("src", "src/deep", "src/deep/d.txt");
        Select("src");
        Press("f2");
        Replace("lib");
        Press("enter");
        Until(() => _explorer.SelectedPath == At("lib"));
        WaitFor("lib", "  deep", "    d.txt", "  b.txt", "  z.txt", "c.txt");
        Assert.Equal([At("lib"), At("lib/deep")], _explorer.ExpandedFolders);
        Assert.Equal(At("lib/z.txt"), editor.Buffer.Path);
        Assert.False(Directory.Exists(At("src")));
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * Move asks for a path from the workspace folder: into a folder when that is what it
    * names, or to a new name. Paths that cannot work are refused.
    * </summary>
    */
    [Fact]
    public void MoveTakesAFolderOrANewPath()
    {
        Editor editor = Open("c.txt");
        Directory.CreateDirectory(At("docs"));
        Select("c.txt");
        Run(ExplorerFileCommands.MoveId);
        Assert.Equal(("Move", "c.txt"), (Dialog.Title, Dialog.Field!.Text));
        foreach ((string typed, string? problem) in new (string, string?)[]
        {
            ("missing/c.txt", "The folder missing does not exist."),
            ("missing/", "The folder missing does not exist."),
            ("src/a.txt", "src/a.txt already exists."),
            ("c.txt/d.txt", "c.txt is a file, not a folder."),
            ("docs", null),
        })
        {
            Replace(typed);
            Assert.Equal((typed, problem), (typed, Error()));
        }

        Press("enter");
        Until(() => _explorer.SelectedPath == At("docs/c.txt"));
        Assert.Equal((At("docs/c.txt"), "c"), (editor.Buffer.Path, File.ReadAllText(At("docs/c.txt"))));

        Select("docs");
        Run(ExplorerFileCommands.MoveId);
        Replace("docs/deeper");
        Assert.Equal("A folder cannot be moved into itself.", Error());
        Replace("./src/guides");
        Press("enter");
        Until(() => _explorer.SelectedPath == At("src/guides"));
        Assert.Equal(At("src/guides/c.txt"), editor.Buffer.Path);

        // To the folder it is in already: nothing to do
        Select("src", "src/guides");
        Run(ExplorerFileCommands.MoveId);
        Replace("src");
        Assert.Null(Error());
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(["a.txt", "b.txt", "guides"], Names("src"));
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * Duplicate suggests a free name and copies what is on disk, selecting the copy; the
    * original's tab stays with the original.
    * </summary>
    */
    [Fact]
    public void DuplicateSuggestsAFreeName()
    {
        Editor editor = Open("src/a.txt");
        Select("src", "src/a.txt");
        Run(ExplorerFileCommands.DuplicateId);
        Assert.Equal(("Duplicate", "The name of the copy of src/a.txt:", "a copy.txt"), (Dialog.Title, Message(), Dialog.Field!.Text));
        Press("enter");
        Until(() => _explorer.SelectedPath == At("src/a copy.txt"));
        Assert.Equal(("a", At("src/a.txt"), "Copied src/a.txt as a copy.txt"), (File.ReadAllText(At("src/a copy.txt")), editor.Buffer.Path, Status()));

        Select("src");
        Run(ExplorerFileCommands.DuplicateId);
        Assert.Equal("src copy", Dialog.Field!.Text);
        Press("enter");
        Until(() => _explorer.SelectedPath == At("src copy"));
        Assert.Equal(["a copy.txt", "a.txt", "b.txt"], Names("src copy"));
        Assert.Single(_workbench.Editors);
    }

    /**
    * <summary>
    * Delete asks and moves the item to the trash; the tabs of its files close, except one
    * with unsaved changes, which the question names.
    * </summary>
    */
    [Fact]
    public void DeleteMovesToTheTrash()
    {
        Open("src/a.txt");
        Editor kept = Open("src/b.txt");
        _loop.Run(() => kept.Buffer.Text.Insert(0, "un"));
        Select("src");
        Press("delete");
        Assert.Equal(
            ("Delete", "Move the folder src and everything in it to the trash? b.txt has unsaved changes: its tab stays open with them."),
            (Dialog.Title, Message()));
        PressButton(ExplorerFileActions.CancelButton);
        Assert.Equal((2, true), (_workbench.Editors.Count, Directory.Exists(At("src"))));

        Press("delete");
        Press("enter");
        Until(() => _workbench.Editors.Count == 1 && Status() == "Moved src to the trash");
        WaitFor("c.txt");
        Assert.Equal(At("c.txt"), _explorer.SelectedPath);
        Assert.Equal([At("src")], _trash.Trashed);
        Assert.Equal("a", File.ReadAllText(Path.Combine(_trash.Folder, "src", "a.txt")));
        Assert.Equal((kept, DiskState.Deleted, "unb"), (_workbench.Editors[0], kept.Buffer.DiskState, kept.Text.GetText()));

        Press("delete");
        Assert.Equal("Move c.txt to the trash?", Message());
        Press("enter");
        WaitFor();
        Assert.Equal(2, _trash.Trashed.Count);
    }

    /**
    * <summary>
    * What the trash refuses is offered to be deleted for good, with the item, the reason,
    * and Cancel selected, as for a file on a tmpfs (findings/0017). An item gone already is
    * reported, not asked about.
    * </summary>
    */
    [Fact]
    public void WhatTheTrashRefusesIsOfferedToBeDeleted()
    {
        Open("c.txt");
        _trash.Refusal = new IOException($"{At("c.txt")} could not be moved to the trash by gio: gio: Trashing on system\n internal mounts is not supported");
        Select("c.txt");
        Press("delete");
        Press("enter");
        Until(() => _workbench.Current.Dialog?.Title == "Delete Permanently");
        Assert.Equal(
            "c.txt could not be moved to the trash by gio: gio: Trashing on system internal mounts is not supported. Delete c.txt permanently? This cannot be undone.",
            Message());
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal((true, 1), (File.Exists(At("c.txt")), _workbench.Editors.Count));

        _trash.Refusal = new UnauthorizedAccessException("Access to the trash is denied.");
        Press("delete");
        Press("enter");
        Until(() => _workbench.Current.Dialog?.Title == "Delete Permanently");
        Assert.StartsWith("c.txt cannot go to the trash: Access to the trash is denied. Delete c.txt permanently?", Message(), StringComparison.Ordinal);
        PressButton(ExplorerFileActions.DeleteButton);
        WaitFor("src");
        Until(() => _workbench.Editors.Count == 0);
        Assert.Equal((false, "Deleted c.txt"), (File.Exists(At("c.txt")), Status()));
        Assert.Empty(_notifications.Recent);

        _trash.Refusal = null;
        Select("src", "src/b.txt");
        Press("delete");
        File.Delete(At("src/b.txt"));
        Press("enter");
        Until(() => _notifications.Recent.Count == 1);
        Assert.Null(_workbench.Current.Dialog);
        Assert.StartsWith("Cannot delete src/b.txt: ", _notifications.Recent[0].Message, StringComparison.Ordinal);
        WaitFor("src", "  a.txt");
    }

    /**
    * <summary>
    * Shift+Delete deletes for good after its own question, with Cancel selected, without
    * the trash; a link goes alone.
    * </summary>
    */
    [Fact]
    public void ShiftDeleteDeletesForGood()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs developer mode.");
        Directory.CreateSymbolicLink(At("link"), "src");
        _loop.Run(() => _explorer.Refresh());
        WaitFor("link", "src", "c.txt");
        Select("link");
        Press("shift+delete");
        Assert.Equal(("Delete Permanently", "Delete the link link, not what it leads to, permanently? This cannot be undone."), (Dialog.Title, Message()));
        Press("enter");
        Assert.True(Directory.Exists(At("link")));

        Press("shift+delete");
        PressButton(ExplorerFileActions.DeleteButton);
        WaitFor("src", "c.txt");
        Assert.Equal(["a.txt", "b.txt"], Names("src"));
        Assert.Empty(_trash.Trashed);
    }

    /**
    * <summary>
    * Copy Path and Copy Relative Path take the item selected while the Explorer has the
    * focus, and the editor's file otherwise; a clipboard that fails is reported.
    * </summary>
    */
    [Fact]
    public void PathsAreCopiedFromTheExplorerOrTheEditor()
    {
        Select("src", "src/b.txt");
        Press("ctrl+k", "p");
        Until(() => _clipboard.Text == At("src/b.txt"));
        Assert.Equal($"Copied {At("src/b.txt")}", Status());
        Run(ExplorerFileCommands.CopyRelativePathId);
        Until(() => _clipboard.Text == Path.Combine("src", "b.txt"));

        Open("c.txt");
        Press("ctrl+k", "p");
        Until(() => _clipboard.Text == At("c.txt"));
        Run(ExplorerFileCommands.CopyRelativePathId);
        Until(() => _clipboard.Text == "c.txt");

        _clipboard.Refusal = new IOException("xclip failed.");
        Press("ctrl+k", "p");
        Until(() => _notifications.Recent.Count == 1);
        Assert.Equal("Cannot copy the path: xclip failed.", _notifications.Recent[0].Message);
    }

    /**
    * <summary>
    * In a workspace of several folders, the folders at the tree's top are left alone, since
    * only the workspace file adds and takes them away: renaming, moving, duplicating, or
    * deleting one says so and asks nothing. Copy Relative Path goes from the folder the item
    * is in.
    * </summary>
    */
    [Fact]
    public void TheWorkspacesFoldersAreLeftAlone()
    {
        Write("other/o.txt", "o");
        _workspace.ShowFolders(At("src"), At("other"));
        WaitFor("src", "other");

        Select("src");
        string[] keys = ["f2", "delete", "shift+delete"];
        string[] doings = ["rename", "delete", "delete"];
        for (int index = 0; index < keys.Length; index++)
        {
            Press(keys[index]);
            Assert.Null(_workbench.Current.Dialog);
            Assert.Equal($"Cannot {doings[index]} src here: it is a folder of the workspace, which .termde/workspace.toml lists.", _notifications.Recent[^1].Message);
        }

        Run(ExplorerFileCommands.MoveId);
        Run(ExplorerFileCommands.DuplicateId);
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal(5, _notifications.Recent.Count);
        Assert.True(Directory.Exists(At("src")));

        Select("other", "other/o.txt");
        Run(ExplorerFileCommands.CopyRelativePathId);
        Until(() => _clipboard.Text == "o.txt");
    }

    /**
    * <summary>
    * What fails on disk is reported, and the tabs stay as they are; a key pressed twice asks
    * once.
    * </summary>
    */
    [Fact]
    public void FailuresAreReported()
    {
        Editor editor = Open("c.txt");
        Select("c.txt");
        _loop.Run(() =>
        {
            _keys.Press(KeyChord.Parse("f2"));
            _keys.Press(KeyChord.Parse("f2"));
        });
        Replace("d.txt");

        // Taken after it was typed: the rename itself replaces nothing
        Write("d.txt", "taken");
        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Until(() => _notifications.Recent.Count == 1);
        Assert.Equal((NotificationSeverity.Error, "Cannot rename c.txt: d.txt already exists."), (_notifications.Recent[0].Severity, _notifications.Recent[0].Message));
        Assert.Equal((At("c.txt"), "taken"), (editor.Buffer.Path, File.ReadAllText(At("d.txt"))));

        // Gone before the copy, and before the rename
        Run(ExplorerFileCommands.DuplicateId);
        File.Delete(At("c.txt"));
        Press("enter");
        Until(() => _notifications.Recent.Any(notice => notice.Message == "Cannot copy c.txt: c.txt no longer exists."));

        // Seen gone, then back: a listing taken while it was gone would otherwise land after it is selected, moving the selection off it
        WaitFor("src", "d.txt");
        Write("c.txt", "c");
        WaitFor("src", "c.txt", "d.txt");
        Select("c.txt");
        Press("f2");
        Replace("e.txt");
        File.Delete(At("c.txt"));
        Press("enter");
        Until(() => _notifications.Recent.Any(notice => notice.Message == "Cannot rename c.txt: No such file or directory."));
        Assert.Equal((At("c.txt"), "Could not rename c.txt"), (editor.Buffer.Path, Status()));
    }

    /**
    * <summary>
    * The context menu has the commands in groups, with their keys; those that need an item
    * are disabled when none is selected, and one chosen runs.
    * </summary>
    */
    [Fact]
    public void TheContextMenuHasTheCommands()
    {
        Select("c.txt");
        Press("shift+f10");
        Assert.Equal(
            [
                "New File... [insert]", "New Folder... []", "-",
                "Rename... [f2]", "Move... []", "Duplicate... []", "-",
                "Copy Path [ctrl+k p]", "Copy Relative Path []", "-",
                "Delete... [delete]", "Delete Permanently... [shift+delete]", "-",
                "Refresh []",
            ],
            MenuRows().Select(row => row.Kind == MenuRowKind.Separator ? "-" : $"{row.Title} [{row.Keys}]"));
        Assert.All(MenuRows().Where(row => row.Kind == MenuRowKind.Item), row => Assert.True(row.IsEnabled));
        while (!MenuRows().Single(row => row.IsSelected).Title.StartsWith("Rename", StringComparison.Ordinal))
        {
            Press("down");
        }

        Press("enter");
        Assert.Equal("Rename", Dialog.Title);
        Press("escape");

        // Below the last item, for the workspace folder
        CellRectangle panel = _workbench.Current.Layout.SidePanel.Content;
        _loop.Run(() => _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Right, panel.X + 5, panel.Bottom - 1, KeyModifiers.None)));
        Assert.Equal(
            ["Rename...", "Move...", "Duplicate...", "Delete...", "Delete Permanently..."],
            MenuRows().Where(row => row.Kind == MenuRowKind.Item && !row.IsEnabled).Select(row => row.Title));
        Press("escape");
        Press("delete", "f2");
        Assert.Null(_workbench.Current.Dialog);
        Press("insert");
        Assert.StartsWith("The file's name in the workspace folder;", Message(), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The open menu's rows.
    * </summary>
    * <returns>The rows.</returns>
    */
    private IReadOnlyList<MenuRowView> MenuRows()
    {
        return _workbench.Current.MenuBar.Menu?.Rows ?? throw new InvalidOperationException("No menu is open.");
    }

    /**
    * <summary>
    * The full path of something in the workspace.
    * </summary>
    * <param name="path">Its path from the workspace folder, with / between folders.</param>
    * <returns>The full path.</returns>
    */
    private string At(string path)
    {
        return Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar));
    }

    /**
    * <summary>
    * Writes a file, making its folders.
    * </summary>
    * <param name="path">Its path from the workspace folder.</param>
    * <param name="text">Its text.</param>
    */
    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), text);
    }

    /**
    * <summary>
    * The names in a folder, in order.
    * </summary>
    * <param name="path">Its path from the workspace folder.</param>
    * <returns>The names.</returns>
    */
    private string[] Names(string path)
    {
        return [.. Directory.EnumerateFileSystemEntries(At(path)).Select(entry => Path.GetFileName(entry)).Order(StringComparer.Ordinal)];
    }

    /**
    * <summary>
    * Opens a file in an editor, which gets the focus.
    * </summary>
    * <param name="path">Its path from the workspace folder.</param>
    * <returns>The editor.</returns>
    */
    private Editor Open(string path)
    {
        Editor? editor = null;
        _loop.Run(() => editor = _editors.Open(At(path)));
        return editor!;
    }

    /**
    * <summary>
    * Gives the Explorer the focus and selects an item in it.
    * </summary>
    * <param name="paths">The item, after the folders to expand on the way.</param>
    */
    private void Select(params string[] paths)
    {
        Task<bool>? reveal = null;
        _loop.Run(() =>
        {
            _workbench.Focus(WorkbenchRegion.SidePanel);
            reveal = _explorer.RevealAsync(At(paths[^1]));
        });
        Until(() => reveal!.IsCompleted);
        Assert.True(reveal!.Result);
        Assert.Equal(At(paths[^1]), _explorer.SelectedPath);
    }

    /**
    * <summary>
    * Runs what is posted until a condition holds, with the tree's changes on disk.
    * </summary>
    * <param name="condition">The condition.</param>
    */
    private void Until(Func<bool> condition)
    {
        _loop.Until(condition);
    }

    /**
    * <summary>
    * Waits until the Explorer shows rows, and checks them.
    * </summary>
    * <param name="rows">The rows' text, without their arrows and icons.</param>
    */
    private void WaitFor(params string[] rows)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        _loop.Run(() => { });
        while (!Rows().SequenceEqual(rows) && DateTime.UtcNow < end)
        {
            Thread.Sleep(10);
            _loop.Run(() => { });
        }

        Assert.Equal(rows, Rows());
    }

    /**
    * <summary>
    * The Explorer's rows without the arrows of folders: names, indented by their depth.
    * </summary>
    * <returns>The rows.</returns>
    */
    private string[] Rows()
    {
        return _workbench.Current.SidePanel.ActiveView is TreeView tree && tree.Rows.All(row => row.Text.Text != FileExplorer.EmptyText)
            ? [.. tree.Rows.Select(row => row.Text.Text.Replace('▸', ' ').Replace('▾', ' ')[2..])]
            : [];
    }

    /**
    * <summary>
    * Presses keys, and runs what they post.
    * </summary>
    * <param name="keys">The keys, such as "f2".</param>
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
    * Types text into the dialog, a character at a time.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void Type(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            _loop.Run(() => _keys.Press(new KeyChord(rune.ToString())));
        }
    }

    /**
    * <summary>
    * Types text in place of the open prompt's.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void Replace(string text)
    {
        Press("end");
        while (Dialog.Field is { IsPlaceholder: false, Text.Length: > 0 })
        {
            Press("backspace");
        }

        Type(text);
    }

    /**
    * <summary>
    * Runs a command, as the menus and the command palette do, then the work it posted.
    * </summary>
    * <param name="id">The command's id.</param>
    */
    private void Run(string id)
    {
        _loop.Run(() =>
        {
            Task<CommandResult> running = _dispatcher.ExecuteAsync(id, source: CommandSource.Menu);
            Assert.True(!running.IsCompleted || running.Result.Outcome == CommandOutcome.Succeeded, $"{id} did not run.");
        });
    }

    /**
    * <summary>
    * Clicks a button of the open confirmation.
    * </summary>
    * <param name="id">The button's id.</param>
    */
    private void PressButton(string id)
    {
        DialogButtonView button = Dialog.Buttons.Single(button => button.Id == id);
        _loop.Run(() =>
        {
            _workbench.HandleMouse(new MouseEvent(MouseAction.Press, MouseButton.Left, button.Column, button.Row, KeyModifiers.None));
            _workbench.HandleMouse(new MouseEvent(MouseAction.Release, MouseButton.Left, button.Column, button.Row, KeyModifiers.None));
        });
    }

    /**
    * <summary>
    * The open dialog's message.
    * </summary>
    * <returns>Its lines, joined by spaces, without what is wrong with the text.</returns>
    */
    private string Message()
    {
        return string.Join(' ', Dialog.Lines.Where(line => line.Text.Spans.All(span => span.Style is not (StyleTokens.DialogBorder or StyleTokens.Error))).Select(line => line.Text.Text));
    }

    /**
    * <summary>
    * What is wrong with the open prompt's text.
    * </summary>
    * <returns>The error; null for none.</returns>
    */
    private string? Error()
    {
        string error = string.Join(' ', Dialog.Lines.Select(line => line.Text).Where(text => text.Spans.Any(span => span.Style == StyleTokens.Error)).Select(text => text.Text));
        return error.Length > 0 ? error : null;
    }

    /**
    * <summary>
    * The status bar's message.
    * </summary>
    * <returns>The message; empty for none.</returns>
    */
    private string Status()
    {
        return _workbench.Current.StatusBar.Items.FirstOrDefault(item => item.Id == Workbench.MessageSegmentId)?.Text ?? string.Empty;
    }

    /** <summary>A git that ignores nothing.</summary> */
    private sealed class NothingIgnored : IGitIgnoreChecker
    {
        /** <inheritdoc/> */
        public Task<IReadOnlySet<string>> GetIgnoredAsync(string folder, IReadOnlyList<string> names, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
        }
    }

    /** <summary>A trash that moves items to a folder of the test's, or refuses them.</summary> */
    private sealed class FakeTrash : ITrash
    {
        /** <summary>Where the items go.</summary> */
        public string Folder { get; } = Directory.CreateTempSubdirectory("termde-trash-").FullName;

        /** <summary>The items moved, by their full paths.</summary> */
        public List<string> Trashed { get; } = [];

        /** <summary>What every item is refused with; null to take them.</summary> */
        public Exception? Refusal { get; set; }

        /** <inheritdoc/> */
        public Task MoveToTrashAsync(string path, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
            {
                return Task.FromException(Refusal);
            }

            if (!Path.Exists(path))
            {
                return Task.FromException(new FileNotFoundException($"{path} does not exist.", path));
            }

            Directory.Move(path, Path.Combine(Folder, Path.GetFileName(path)));
            Trashed.Add(path);
            return Task.CompletedTask;
        }
    }

    /** <summary>A clipboard inside the test.</summary> */
    private sealed class FakeClipboard : IClipboard
    {
        /** <summary>The text on it.</summary> */
        public string Text { get; private set; } = string.Empty;

        /** <summary>What writing to it fails with; null to take the text.</summary> */
        public Exception? Refusal { get; set; }

        /** <inheritdoc/> */
        public string Name => "fake";

        /** <inheritdoc/> */
        public Task<string> GetTextAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(Text);
        }

        /** <inheritdoc/> */
        public Task SetTextAsync(string text, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
            {
                return Task.FromException(Refusal);
            }

            Text = text;
            return Task.CompletedTask;
        }
    }
}
