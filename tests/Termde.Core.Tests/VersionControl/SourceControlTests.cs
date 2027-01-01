/**
* SourceControlTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the Source Control view, the diff it opens, and the commands that stage,
* discard, and commit, with keys pressed as the user does, on a version control system the
* tests play.
*/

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
using Termde.Core.Navigation;
using Termde.Core.Notifications;
using Termde.Core.Platform.Trash;
using Termde.Core.Tests.Workspaces;
using Termde.Core.Themes;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.VersionControl;

/**
* <summary>
* Tests for <see cref="SourceControlView"/>, <see cref="DiffView"/>, <see cref="VersionControlActions"/>,
* and <see cref="VersionControlCommands"/>.
* </summary>
*/
public sealed class SourceControlTests : IDisposable
{
    /** <summary>The folder termde opened, which is a repository.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-scm-").FullName;

    /** <summary>The loop.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>What failed is told here.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>The workbench, in a 100 by 30 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>The version control system.</summary> */
    private readonly FakeVersionControl _system;

    /** <summary>Another, whose repository is nowhere until a test says where.</summary> */
    private readonly FakeVersionControl _other = new("/nowhere") { Root = null };

    /** <summary>The workspace.</summary> */
    private readonly TestWorkspace _workspace;

    /** <summary>The repositories.</summary> */
    private readonly VersionControlService _repositories;

    /** <summary>The diff.</summary> */
    private readonly DiffView _diff;

    /** <summary>The view.</summary> */
    private readonly SourceControlView _view;

    /** <summary>What the commands do.</summary> */
    private readonly VersionControlActions _actions;

    /** <summary>The trash.</summary> */
    private readonly ListTrash _trash = new();

    /** <summary>Creates the workbench with everything that shows and changes the repository.</summary> */
    public SourceControlTests()
    {
        foreach (SettingDefinition setting in new ISettingContributor[] { new FileSettings(), new BufferSettings(), new EditorSettings(), new WorkbenchSettings(), new VersionControlSettings() }.SelectMany(contributor => contributor.GetSettings()))
        {
            _settings.Register(setting);
        }

        ContextKeys context = new(_events);
        FakeTimeProvider time = new();
        _notifications = new NotificationService(_events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(registry, context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, _dispatcher, context, _events, _settings, NullLogger<KeyInput>.Instance);
        ThemeService themes = new([new WorkbenchThemeTokens(), new ExplorerThemeTokens(), new VersionControlThemeTokens()], _events);
        ConfigurationFiles names = new("/config.toml", _folder, "/home/user");
        _workbench = new Workbench(_loop, _events, context, _notifications, keymap, registry, _dispatcher, themes, _settings, names, time);
        _buffers = new BufferManager(_settings, _notifications, _events, _loop, time, NullLogger<BufferManager>.Instance);
        _system = new FakeVersionControl(_folder);
        _workspace = new TestWorkspace(_folder, _events);
        _repositories = new VersionControlService([_system, _other], _workspace, _buffers, _settings, _events, _loop, time, NullLogger<VersionControlService>.Instance);
        FileActions files = new(_buffers, _workbench, _workbench, _notifications, names, _loop);
        _diff = new DiffView(_workbench, _repositories, new PlaceHistory(files, _workbench), _settings, _events, NullLogger<DiffView>.Instance);
        _view = new SourceControlView(_workbench, _repositories, _diff, files, _workspace, _settings, _events);
        _actions = new VersionControlActions(_repositories, _buffers, _workbench, _workbench, _notifications, _trash, NullLogger<VersionControlActions>.Instance);
        VersionControlCommands commands = new(_view, _actions, _diff, files, _repositories, _workbench);
        TreeCommands trees = new(_workbench);
        DialogCommands dialogs = new(_workbench);
        foreach (CommandDefinition command in trees.GetCommands().Concat(dialogs.GetCommands()).Concat(_diff.GetCommands()).Concat(commands.GetCommands()))
        {
            registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, [.. trees.GetKeyBindings(), .. dialogs.GetKeyBindings(), .. _diff.GetKeyBindings(), .. commands.GetKeyBindings()]);
        foreach (IconBarEntry entry in _view.GetIconBarEntries())
        {
            _workbench.AddIconBarEntry(entry);
        }

        _loop.Run(() => _workbench.SetWindowSize(100, 30));
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _actions.Dispose();
        _view.Dispose();
        _diff.Dispose();
        _repositories.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /** <summary>Files are listed by what is staged of them and what is not, with their folders and letters, and follow the repository; folders list what is in them.</summary> */
    [Fact]
    public void ChangedFilesAreListed()
    {
        _system.Changes =
        [
            Change("a.txt", FileChangeKind.Modified, FileChangeKind.Modified),
            Change("src/b.txt", null, FileChangeKind.Deleted),
            new FileChange(At("new.txt"), FileChangeKind.Renamed, null, At("old.txt")),
            Change("both.txt", FileChangeKind.Conflicted, FileChangeKind.Conflicted),
            new FileChange(At("extra") + Path.DirectorySeparatorChar, null, FileChangeKind.Untracked),
        ];
        _system.Untracked.AddRange([At("extra/one.txt"), At("extra/in/two.txt")]);
        Open();
        Assert.Equal(
            [
                "▾ Conflicts (1)",
                "both.txt !",
                "▾ Staged (2)",
                "a.txt M",
                "new.txt (was old.txt) R",
                "▾ Changes (3)",
                "a.txt M",
                "b.txt  src D",
                "▸ extra/ U",
            ],
            Rows());

        Select("extra/");
        Press("right");
        WaitForRow("in/two.txt U");
        Press("down", "s");
        WaitForDone("stage extra/one.txt");

        _system.Changes = [Change("a.txt", null, FileChangeKind.Modified)];
        _loop.Run(_repositories.Refresh);
        _loop.Until(() => Rows() is ["▾ Changes (1)", "a.txt M"]);
        _system.Changes = [];
        _loop.Run(_repositories.Refresh);
        _loop.Until(() => Rows() is ["No changes"]);

        // A group that comes back is expanded, and one the user collapsed stays so
        Change(Change("a.txt", null, FileChangeKind.Modified));
        _loop.Until(() => Rows() is ["▾ Changes (1)", "a.txt M"]);
        Select("Changes (1)");
        Press("left");
        Change(Change("a.txt", null, FileChangeKind.Modified), Change("b.txt", null, FileChangeKind.Modified));
        _loop.Until(() => Rows() is ["▸ Changes (2)"]);
    }

    /** <summary>An empty view says why: no changes, no repository, a workspace that is not trusted, or version control off.</summary> */
    [Fact]
    public void AnEmptyViewSaysWhy()
    {
        _system.Root = null;
        _loop.Run(_view.Show);
        Assert.Equal(["No repository was found"], Rows());
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [VersionControlSettings.Enabled.Key] = false });
        _loop.Run(() => _events.Publish(new ConfigurationChanged([VersionControlSettings.Enabled.Key])));
        Assert.Equal(["Version control is off"], Rows());
    }

    /** <summary>With several repositories each has its item, while it has changes, and a command is for the one selected.</summary> */
    [Fact]
    public void RepositoriesAreApart()
    {
        string one = Directory.CreateDirectory(At("one")).FullName;
        string two = Directory.CreateDirectory(At("two")).FullName;
        _system.Root = one;
        _system.Changes = [Change("one/a.txt", FileChangeKind.Modified, null)];
        _other.Root = two;
        _other.Changes = [Change("two/b.txt", null, FileChangeKind.Modified)];
        _loop.Run(() => _workspace.ShowFolders(one, two));
        _loop.Run(_repositories.Start);
        _loop.Until(() => _repositories.Repositories.Count == 2);
        Execute(VersionControlCommands.ShowId);
        _loop.Until(() => Rows() is ["▾ one", "▾ Staged (1)", "a.txt M", "▾ two", "▾ Changes (1)", "b.txt M"]);
        Select("two");
        Press("s");
        Assert.Equal("There is no change selected", Status());
        Execute(VersionControlCommands.StageAllId);
        _loop.Until(() => _other.Done.Count == 1);
        Assert.Equal(["stage b.txt"], _other.Done);
        Assert.Empty(_system.Done);

        _system.Changes = [];
        _loop.Run(_repositories.Refresh);
        _loop.Until(() => Rows() is ["▾ two", "▾ Changes (1)", "b.txt M"]);
        _system.Changes = [Change("one/a.txt", FileChangeKind.Modified, null)];
        _loop.Run(_repositories.Refresh);
        _loop.Until(() => Rows() is ["▾ one", "▾ Staged (1)", "a.txt M", "▾ two", "▾ Changes (1)", "b.txt M"]);
    }

    /** <summary>Files and whole groups are staged and taken back; a renamed file by both its names, and one with a conflict only when it is meant.</summary> */
    [Fact]
    public void ChangesAreStaged()
    {
        _system.Changes =
        [
            Change("both.txt", FileChangeKind.Conflicted, FileChangeKind.Conflicted),
            new FileChange(At("new.txt"), FileChangeKind.Renamed, null, At("old.txt")),
            Change("a.txt", null, FileChangeKind.Modified),
            Change("b.txt", null, FileChangeKind.Untracked),
        ];
        File.WriteAllText(At("both.txt"), "<<<<<<< ours\na\n=======\nb\n>>>>>>> theirs\n");
        Open();
        Select("a.txt");
        Press("s");
        WaitForDone("stage a.txt");
        Press("u");
        Assert.Equal("There is nothing staged here", Status());
        Select("Changes (2)");
        Press("s");
        WaitForDone("stage a.txt b.txt");
        Execute(VersionControlCommands.StageAllId);
        WaitForDone("stage a.txt b.txt");
        Select("new.txt");
        Press("u");
        WaitForDone("unstage old.txt new.txt");

        // What is left of a conflict is asked about
        Select("both.txt");
        Press("s");
        WaitForDialog("Stage Conflicts");
        Press("enter");
        Assert.Empty(_system.Done);
        File.WriteAllText(At("both.txt"), "a\nb\n");
        Press("s");
        WaitForDone("stage both.txt");
    }

    /** <summary>Discarding asks first, puts known files back, and moves others to the trash; what is staged is not discarded.</summary> */
    [Fact]
    public void ChangesAreDiscarded()
    {
        _system.Changes =
        [
            Change("a.txt", FileChangeKind.Modified, FileChangeKind.Modified),
            Change("b.txt", null, FileChangeKind.Untracked),
        ];
        Open();
        Select("Changes (2)");
        Press("delete");
        WaitForDialog("Discard Changes");
        Press("enter");
        Assert.Empty(_system.Done);
        Press("delete");
        WaitForDialog("Discard Changes");
        Press("left", "enter");
        _loop.Until(() => _trash.Paths.Count == 1);
        Assert.Equal(["restore a.txt"], _system.Done);
        Assert.Equal([At("b.txt")], _trash.Paths);

        _system.Done.Clear();
        Select("a.txt");
        Press("delete");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal("Unstage it first, and then discard it", Status());
    }

    /** <summary>A commit has the title and the message, an empty line between them, and a text not committed is there the next time.</summary> */
    [Fact]
    public void AMessageIsCommitted()
    {
        _system.Changes = [Change("a.txt", FileChangeKind.Modified, null)];
        Open();
        Press("c");
        WaitForDialog("Commit on main");
        Press("ctrl+s");
        Assert.Contains(_workbench.Current.Dialog!.Lines, line => line.Text.Text == "A commit needs a title");
        Type("Fix it");
        Press("enter");
        Type("Because.");
        Press("escape");
        Assert.Empty(_system.Done);

        _system.Result = new OperationResult(false, "\u001b[31mbad style\u001b[0m\n50%\r100%\nin a.txt\n");
        Press("c");
        WaitForDialog("Commit on main");
        Press("ctrl+s");
        WaitForDone("commit Fix it\n\nBecause.");
        _loop.Until(() => _workbench.ActiveTextView == VersionControlActions.OutputViewId);
        Assert.Equal(["bad style", "100%", "in a.txt"], Lines().Take(3));
        Assert.Contains("Cannot commit: bad style", Assert.Single(_notifications.Recent).Message, StringComparison.Ordinal);

        _system.Result = new OperationResult(true, string.Empty);
        Execute(VersionControlCommands.CommitId);
        WaitForDialog("Commit on main");
        Press("ctrl+s");
        WaitForDone("commit Fix it\n\nBecause.");
        _loop.Until(() => Status() == "Committed Fix it");
        Execute(VersionControlCommands.CommitId);
        WaitForDialog("Commit on main");
        Assert.Contains(_workbench.Current.Dialog!.Lines, line => line.Text.Text.Contains("What the commit does", StringComparison.Ordinal));
    }

    /** <summary>With nothing staged all can be, once the message is there; a conflict stops a commit, and a merge needs nothing staged.</summary> */
    [Fact]
    public void ACommitWithNothingStagedAsks()
    {
        Open();
        Execute(VersionControlCommands.CommitId);
        Assert.Equal("There is nothing to commit", Status());

        Change(Change("a.txt", null, FileChangeKind.Modified));
        Execute(VersionControlCommands.CommitId);
        WaitForDialog("Commit");
        Press("enter");
        WaitForDialog("Commit on main");
        Assert.Empty(_system.Done);
        Type("All");
        Press("ctrl+s");
        _loop.Until(() => _system.Done.Count == 2);
        Assert.Equal(["stage a.txt", "commit All"], _system.Done);
        _system.Done.Clear();

        Change(Change("a.txt", FileChangeKind.Conflicted, FileChangeKind.Conflicted));
        Execute(VersionControlCommands.CommitId);
        Assert.Equal("1 file has a conflict: resolve and stage first", Status());

        Change();
        _system.Draft = new CommitDraft("Merge x\nand y\n\nMore", true);
        Execute(VersionControlCommands.CommitId);
        WaitForDialog("Commit on main");
        Press("ctrl+s");

        // Not touched, so as it was
        WaitForDone("commit Merge x\nand y\n\nMore");
    }

    /** <summary>The last commit is amended from its own message, with a word when others may have it; there may be none.</summary> */
    [Fact]
    public void TheLastCommitIsAmended()
    {
        Open();
        Execute(VersionControlCommands.AmendId);
        Assert.Equal("There is no commit to amend", Status());

        _system.Branch = new BranchStatus("main", "0123", "origin/main");
        Change();
        _system.LastCommit = new CommitDraft("Title\n\nBody", false);
        Execute(VersionControlCommands.AmendId);
        WaitForDialog("Amend Last Commit on main");
        Assert.Contains("origin/main", string.Concat(_workbench.Current.Dialog!.Lines.Select(line => line.Text.Text)), StringComparison.Ordinal);
        Press("end");
        Type("!");
        Press("ctrl+s");
        WaitForDone("amend Title!\n\nBody");
    }

    /** <summary>Where the folder is not trusted, the repository's own programs are asked about once, and nothing is done without leave.</summary> */
    [Fact]
    public void ProgramsAreAskedAbout()
    {
        _system.Changes = [Change("a.txt", null, FileChangeKind.Modified)];
        _system.Programs = ["the hook pre-commit"];
        Open();
        Select("a.txt");
        Press("s");
        WaitForDialog("Run the Repository's Programs?");
        Assert.Contains("the hook pre-commit", string.Join(' ', _workbench.Current.Dialog!.Lines.Select(line => line.Text.Text)), StringComparison.Ordinal);
        Press("enter");
        _loop.Until(() => Status() == "Nothing was done");
        Assert.Empty(_system.Done);
        Press("s");
        WaitForDialog("Run the Repository's Programs?");
        Press("left", "enter");
        WaitForDone("stage a.txt");
        Press("s");
        WaitForDone("stage a.txt");
    }

    /** <summary>The diff compares what is staged with the last commit, and the file with what is staged; goes through its changes; opens the file there; and is staged from.</summary> */
    [Fact]
    public void TheDiffShowsAFilesChanges()
    {
        string[] lines = [.. Enumerable.Range(1, 60).Select(number => $"line {number}")];
        _system.Committed[At("a.txt")] = Bytes(lines);
        lines[1] = "two";
        _system.Bases[At("a.txt")] = Bytes(lines);
        lines[29] = "thirty";
        lines[50] = "fifty one";
        File.WriteAllBytes(At("a.txt"), Bytes(lines));
        _system.Changes = [Change("a.txt", FileChangeKind.Modified, FileChangeKind.Modified)];
        Open();
        Select("Staged (1)");
        Press("down", "space");
        _loop.Until(() => Lines().Contains("Staged, compared with the last commit: +1 -1"));
        Assert.Equal(WorkbenchRegion.SidePanel, _workbench.Current.Focus);
        Assert.Equal("a.txt (staged)", _workbench.Current.Editor.ActiveView!.Title);
        Assert.Contains("      2 + two", Lines());

        Select("Changes (1)");
        Press("down", "enter");
        _loop.Until(() => Lines().Contains("On disk, compared with what is staged: +2 -2"));
        Assert.Equal(WorkbenchRegion.Editor, _workbench.Current.Focus);
        Press("n");
        Assert.Equal("Change 1 of 2", Status());
        Press("n");
        Assert.Equal("Change 2 of 2", Status());
        Press("n");
        Assert.Equal("This is the last change", Status());
        Press("t");
        Assert.Contains(Lines(), line => line.Contains('│', StringComparison.Ordinal));
        Press("p", "n", "n");
        Press("s");
        WaitForDone("stage a.txt");

        // What changes on disk shows once the repository is read again
        lines[50] = "changed again";
        File.WriteAllBytes(At("a.txt"), Bytes(lines));
        _loop.Run(_repositories.Refresh);
        _loop.Until(() => Lines().Any(line => line.Contains("changed again", StringComparison.Ordinal)));
        Press("enter");
        Assert.Equal(_workbench.ActiveEditor!.Buffer.Path, At("a.txt"));
        Execute(VersionControlCommands.OpenChangesId);
        Assert.Equal("a.txt (changes)", _workbench.Current.Editor.ActiveView!.Title);
    }

    /** <summary>What cannot be compared says so: a binary file, or line endings only; a new file is all new, and one that is gone all gone.</summary> */
    [Fact]
    public void WhatCannotBeComparedSaysSo()
    {
        _system.Changes = [Change("a", null, FileChangeKind.Modified), Change("b", null, FileChangeKind.Modified), Change("c", null, FileChangeKind.Untracked), Change("d", null, FileChangeKind.Deleted)];
        _system.Bases[At("a")] = [0, 1, 2, 0];
        File.WriteAllBytes(At("a"), [0, 1, 3, 0]);
        _system.Bases[At("b")] = Bytes(["x", "y"]);
        File.WriteAllText(At("b"), "x\r\ny\r\n");
        File.WriteAllText(At("c"), "new\n");
        _system.Bases[At("d")] = Bytes(["old"]);
        Open();
        Show("a", "The file is binary");
        Show("b", "Only line endings, or how the text is encoded, changed");
        Show("c", "On disk, compared with what is staged: +1 -0");
        Show("d", "On disk, compared with what is staged: +0 -1");

        void Show(string name, string expected)
        {
            Select(name);
            Press("space");
            _loop.Until(() => Lines().Contains(expected));
        }
    }

    /**
    * <summary>Gives a full path in the folder.</summary>
    * <param name="name">The path from the folder.</param>
    * <returns>It.</returns>
    */
    private string At(string name)
    {
        return Path.Combine(_folder, name.Replace('/', Path.DirectorySeparatorChar));
    }

    /**
    * <summary>Makes a changed file.</summary>
    * <param name="name">Its path from the folder.</param>
    * <param name="staged">What is staged of it.</param>
    * <param name="unstaged">What is not.</param>
    * <returns>It.</returns>
    */
    private FileChange Change(string name, FileChangeKind? staged, FileChangeKind? unstaged)
    {
        return new FileChange(At(name), staged, unstaged);
    }

    /** <summary>Changes the repository, and waits until that was read.</summary> <param name="changes">The changed files.</param> */
    private void Change(params FileChange[] changes)
    {
        _system.Changes = changes;
        _loop.Run(_repositories.Refresh);
        _loop.Until(() => ReferenceEquals(_repositories.Repositories[0].Status.Changes, changes));
    }

    /**
    * <summary>Writes lines as a file's bytes.</summary>
    * <param name="lines">The lines.</param>
    * <returns>The bytes.</returns>
    */
    private static byte[] Bytes(string[] lines)
    {
        return System.Text.Encoding.UTF8.GetBytes(string.Join('\n', lines) + "\n");
    }

    /** <summary>Reads the repository, and shows the view with the focus.</summary> */
    private void Open()
    {
        _loop.Run(_repositories.Start);
        _loop.Until(() => _repositories.Repositories.Count == 1);
        Execute(VersionControlCommands.ShowId);
        _loop.Until(() => Rows().Length > 0);
    }

    /** <summary>What the view's rows say.</summary> <returns>Each row's text, its parts a space apart.</returns> */
    private string[] Rows()
    {
        return _workbench.Current.SidePanel.ActiveView is TreeView tree
            ? [.. tree.Rows.Select(row => string.Join(' ', row.Text.Text.Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Replace(" src ", "  src ", StringComparison.Ordinal))]
            : [];
    }

    /** <summary>What the text view in the editor area says.</summary> <returns>Its rows, without the spaces at their ends.</returns> */
    private string[] Lines()
    {
        return _workbench.Current.Editor.ActiveView is TextView text ? [.. text.Lines.Select(line => line.Text.TrimEnd())] : [];
    }

    /** <summary>What the status bar says first.</summary> <returns>The message, or what is there.</returns> */
    private string Status()
    {
        return _workbench.Current.StatusBar.Items[0].Text;
    }

    /** <summary>Selects the first row that starts with a text, its mark aside.</summary> <param name="text">The text.</param> */
    private void Select(string text)
    {
        _loop.Run(() => _workbench.Focus(WorkbenchRegion.SidePanel));
        int row = Array.FindIndex(Rows(), row => row.TrimStart('▾', '▸', ' ').StartsWith(text, StringComparison.Ordinal));
        Assert.True(row >= 0, $"No row {text} in {string.Join(" | ", Rows())}");
        Press("home");
        for (int index = 0; index < row; index++)
        {
            Press("down");
        }
    }

    /** <summary>Presses keys, one after another.</summary> <param name="chords">The keys.</param> */
    private void Press(params string[] chords)
    {
        foreach (string chord in chords)
        {
            _loop.Run(() => _keys.Press(KeyChord.Parse(chord)));
        }
    }

    /** <summary>Types in the dialog.</summary> <param name="text">The text.</param> */
    private void Type(string text)
    {
        _loop.Run(() => _workbench.PasteIntoDialog(text));
    }

    /** <summary>Runs a command.</summary> <param name="id">Its id.</param> */
    private void Execute(string id)
    {
        _loop.Run(() => _ = _dispatcher.ExecuteAsync(id, CommandArguments.Empty, cancellationToken: TestContext.Current.CancellationToken));
    }

    /** <summary>Waits for a row of the view.</summary> <param name="row">The row.</param> */
    private void WaitForRow(string row)
    {
        _loop.Until(() => Rows().Contains(row));
    }

    /** <summary>Waits for a dialog.</summary> <param name="title">Its title.</param> */
    private void WaitForDialog(string title)
    {
        _loop.Until(() => _workbench.Current.Dialog?.Title == title);
    }

    /** <summary>Waits until one thing was done to the repository, and forgets it.</summary> <param name="what">It.</param> */
    private void WaitForDone(string what)
    {
        _loop.Until(() => _system.Done.Count > 0);
        Assert.Equal([what], _system.Done);
        _system.Done.Clear();
        _loop.Until(() => _workbench.Current.Dialog is null);
    }

    /** <summary>A trash that only notes what it is given.</summary> */
    private sealed class ListTrash : ITrash
    {
        /** <summary>What was moved to it.</summary> */
        public List<string> Paths { get; } = [];

        /** <inheritdoc/> */
        public Task MoveToTrashAsync(string path, CancellationToken cancellationToken)
        {
            Paths.Add(path);
            return Task.CompletedTask;
        }
    }
}
