/**
* VersionControlServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests following repositories: when they are read, what of them is known, and the changed
* lines marked in an editor.
*/

using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Notifications;
using Termde.Core.Tests.Workspaces;
using Termde.Core.VersionControl;
using Termde.Sdk.Configuration;
using Termde.Sdk.Input;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.VersionControl;

/**
* <summary>
* Tests for <see cref="VersionControlService"/>, <see cref="LineChangeService"/>, and <see cref="LineChanges"/>.
* </summary>
*/
public sealed class VersionControlServiceTests : IDisposable
{
    /** <summary>The folder termde opened.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-vcs-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The loop.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The time.</summary> */
    private readonly FakeTimeProvider _time = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workspace.</summary> */
    private readonly TestWorkspace _workspace;

    /** <summary>The version control system.</summary> */
    private readonly FakeVersionControl _system;

    /** <summary>The service.</summary> */
    private readonly VersionControlService _service;

    /** <summary>Marks the changed lines.</summary> */
    private readonly LineChangeService _lines;

    /** <summary>Creates the services, which follow nothing yet.</summary> */
    public VersionControlServiceTests()
    {
        foreach (SettingDefinition setting in new ISettingContributor[] { new FileSettings(), new BufferSettings(), new EditorSettings(), new VersionControlSettings(), new Termde.Core.Views.WorkbenchSettings() }.SelectMany(contributor => contributor.GetSettings()))
        {
            _settings.Register(setting);
        }

        NotificationService notifications = new(_events, _time, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, notifications, _events, _loop, _time, NullLogger<BufferManager>.Instance);
        _workspace = new TestWorkspace(_folder, _events);
        _system = new FakeVersionControl(_folder);
        _service = new VersionControlService([_system], _workspace, _buffers, _settings, _events, _loop, _time, NullLogger<VersionControlService>.Instance);
        _lines = new LineChangeService(_buffers, _service, _settings, _events, _loop, _time, NullLogger<LineChangeService>.Instance);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _lines.Dispose();
        _service.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /** <summary>The repository is read at the start, and once for changes made together; what happened to a file is known by its path.</summary> */
    [Fact]
    public void ChangesAreKnownByPath()
    {
        string folder = Path.Combine(_folder, "src", "deep");
        _system.Changes =
        [
            new(Path.Combine(folder, "a.cs"), null, FileChangeKind.Modified), new(Path.Combine(folder, "b.cs"), FileChangeKind.Added, FileChangeKind.Modified),
            new(Path.Combine(_folder, "new") + "/", null, FileChangeKind.Untracked), new(Path.Combine(_folder, "c.cs"), FileChangeKind.Modified, FileChangeKind.Deleted),
        ];
        Start();

        FollowedRepository repository = Assert.Single(_service.Repositories);
        Assert.Equal((_folder, false), Assert.Single(_system.Found));
        Assert.Equal(FileChangeKind.Modified, repository.GetChange(Path.Combine(folder, "a.cs")));
        Assert.Equal(FileChangeKind.Added, repository.GetChange(Path.Combine(folder, "b.cs")));
        Assert.Equal(FileChangeKind.Deleted, repository.GetChange(Path.Combine(_folder, "c.cs")));
        Assert.Equal(FileChangeKind.Untracked, repository.GetChange(Path.Combine(_folder, "new", "x", "y.cs")));
        Assert.Null(repository.GetChange(folder));
        Assert.True(repository.HasChangesBelow(folder));
        Assert.True(repository.HasChangesBelow(Path.Combine(_folder, "src")));
        Assert.False(repository.HasChangesBelow(Path.Combine(_folder, "other")));
        Assert.Null(_service.Find("/elsewhere/a.cs"));

        for (int times = 0; times < 5; times++)
        {
            _loop.Run(() => _events.Publish(new TerminalFocusChanged(true)));
        }

        Assert.Equal(1, _system.Reads);
        _system.Changes = [];
        Pass(VersionControlService.RefreshDelay);
        Until(() => _service.Repositories[0].Status.Changes.Count == 0);
        Assert.Equal(2, _system.Reads);
    }

    /** <summary>A change while the repository is read has it read once more after.</summary> */
    [Fact]
    public void AChangeWhileReadingIsNotLost()
    {
        Start();
        TaskCompletionSource wait = new();
        _system.Waits = wait.Task;
        _loop.Run(_service.Refresh);
        _loop.Run(_service.Refresh);
        _loop.Run(_service.Refresh);
        Assert.Equal(2, _system.Reads);
        _system.Waits = null;
        wait.SetResult();
        Until(() => _system.Reads == 3);
        _loop.Run(() => { });
        Assert.Equal(3, _system.Reads);
    }

    /** <summary>A workspace's repository is not touched until the user trusts it, and left when they no longer do, or turn it off.</summary> */
    [Fact]
    public void AWorkspaceIsReadOnceTrusted()
    {
        _workspace.ShowFolders(_folder);
        _workspace.Trust(false);
        _loop.Run(_service.Start);
        _loop.Run(_service.Refresh);
        Assert.Empty(_system.Found);

        _loop.Run(() => _workspace.Trust(true));
        Until(() => _service.Repositories.Count == 1);
        Assert.Equal((_folder, true), Assert.Single(_system.Found));
        Assert.True(_service.Repositories[0].Repository.IsTrusted);

        int changes = 0;
        _service.Changed += (_, _) => changes++;
        _loop.Run(() => _workspace.Trust(false));
        Assert.Empty(_service.Repositories);
        Assert.Equal(1, changes);

        _loop.Run(() => _workspace.Trust(true));
        Until(() => _service.Repositories.Count == 1);
        Set(VersionControlSettings.Enabled.Key, false);
        Assert.Empty(_service.Repositories);
        Set(VersionControlSettings.Enabled.Key, true);
        Until(() => _service.Repositories.Count == 1);
    }

    /** <summary>A repository made or deleted while termde runs is found or forgotten.</summary> */
    [Fact]
    public void ARepositoryMayComeAndGo()
    {
        _system.Root = null;
        _loop.Run(_service.Start);
        Assert.Empty(_service.Repositories);
        _system.Root = _folder;
        _loop.Run(_service.Refresh);
        Until(() => _service.Repositories.Count == 1);
        _system.Root = null;
        _loop.Run(_service.Refresh);
        Until(() => _service.Repositories.Count == 0);
    }

    /** <summary>The lines changed are marked, at once as they are typed, and as they compare once typing pauses; the setting takes the marks away.</summary> */
    [Fact]
    public void ChangedLinesAreMarked()
    {
        EditorBuffer buffer = Open("a.txt", "one\r\ntwo\r\nthree\r\nfour\r\n", "one\n2\nthree\nfour\nfive\n");
        using Editor editor = new(buffer, _settings);
        editor.SetSize(40, 8);
        Start();
        Until(() => buffer.Changes is not null);
        Assert.Equal(" ~  + ", Marks(buffer));
        Assert.Equal([" ", "▎|editor.change.modified", " ", " ", "▎|editor.change.added", " "], editor.Build().Rows.Select(MarkOf));

        // Typed over, a line counts as changed until it is compared
        _loop.Run(() => buffer.Text.Replace(4, 1, "two"));
        Assert.Equal(" ~  + ", Marks(buffer));
        Pass(LineChangeService.CompareDelay);
        Until(() => Marks(buffer) == "    + ");

        _loop.Run(() => buffer.Text.Delete(0, 4));
        Pass(LineChangeService.CompareDelay);
        Until(() => Marks(buffer) == "^  + ");
        Assert.Equal("▔|editor.change.deleted", MarkOf(editor.Build().Rows[0]));
        _loop.Run(() => buffer.Text.Delete(4, 6));
        Pass(LineChangeService.CompareDelay);
        Until(() => Marks(buffer) == "_ + ");

        Set(EditorSettings.ChangeMarks.Key, false);
        Assert.Null(buffer.Changes);
        Set(EditorSettings.ChangeMarks.Key, true);
        Until(() => buffer.Changes is not null);
    }

    /** <summary>Without line numbers the marks are in the sign column, and as letters where the terminal has no other signs; a deletion is marked at the edge of a wrapped line's rows.</summary> */
    [Fact]
    public void MarksAreShownInEveryStyle()
    {
        EditorBuffer buffer = Open("a.txt", "zero\none\ntwo\nthree\n", "one one one one\n2\nthree\n4\n");
        using Editor editor = new(buffer, _settings);
        editor.SetSize(14, 8);
        Start();
        Until(() => buffer.Changes is not null);
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [EditorSettings.LineNumbersSetting.Key] = "off", ["editor.soft-wrap"] = true, [Termde.Core.Views.WorkbenchSettings.IconStyleSetting.Key] = "ascii" });
        Assert.Equal(["~ ", "~ ", "~ ", "  ", "+ ", "  "], editor.Build().Rows.Select(row => row.Gutter.Text));

        buffer = Open("b.txt", "one one one one\ntwo\n", "one one one one\n");
        using Editor other = new(buffer, _settings);
        other.SetSize(10, 8);
        Until(() => buffer.Changes is not null);
        Assert.Equal(["  ", "_ ", "  "], other.Build().Rows.Select(row => row.Gutter.Text));
    }

    /** <summary>A file's marks follow what version control has: staged, the change is none; no longer known, it has no marks.</summary> */
    [Fact]
    public void MarksFollowTheRepository()
    {
        EditorBuffer buffer = Open("a.txt", "one\n", "two\n");
        Start();
        Until(() => buffer.Changes is not null && Marks(buffer) == "~ ");
        _system.Bases[buffer.Path!] = Encoding.UTF8.GetBytes("two\n");
        _loop.Run(_service.Refresh);
        Until(() => Marks(buffer) == "  ");
        _system.Changes = [new FileChange(buffer.Path!, null, FileChangeKind.Untracked)];
        _loop.Run(_service.Refresh);
        Until(() => buffer.Changes is null);
    }

    /**
    * <summary>
    * Edits move the marks of the lines around them.
    * </summary>
    * <param name="start">Where text is replaced, in "a\nb\nc\n", whose line b is marked as new.</param>
    * <param name="length">How much of it.</param>
    * <param name="text">What takes its place.</param>
    * <param name="expected">The marks after.</param>
    */
    [Theory]
    [InlineData(0, 0, "x", "~+  ")]
    [InlineData(0, 0, "x\n", "+ +  ")]
    [InlineData(1, 0, "\nx", "~++  ")]
    [InlineData(2, 0, "x\ny\n", " +++  ")]
    [InlineData(2, 2, "", "   ")]
    [InlineData(0, 4, "", "  ")]
    [InlineData(6, 0, "x", " + ~")]
    public void EditsMoveMarks(int start, int length, string text, string expected)
    {
        Termde.Core.Text.TextBuffer buffer = Termde.Core.Text.TextBuffer.FromText("a\nb\nc\n");
        LineChanges changes = new(buffer.Current, [new(1, 0, 1, 1)]);
        changes.Apply(buffer.Replace(start, length, text));
        Assert.Same(buffer.Current, changes.Text);
        Assert.Equal(expected, string.Concat(Enumerable.Range(0, buffer.Current.LineCount).Select(line => Letter(changes.Get(line)))));
    }

    /** <summary>Starts following, and waits for the repository.</summary> */
    private void Start()
    {
        _loop.Run(_service.Start);
        Until(() => _service.Repositories.Count == 1);
    }

    /**
    * <summary>Lets time pass, and what waited for it run.</summary>
    * <param name="time">How much.</param>
    */
    private void Pass(TimeSpan time)
    {
        _time.Advance(time);
        _loop.Run(() => { });
    }

    /**
    * <summary>Waits for something.</summary>
    * <param name="condition">Whether it has come.</param>
    */
    private void Until(Func<bool> condition)
    {
        _loop.Until(condition);
    }

    /**
    * <summary>Changes a setting.</summary>
    * <param name="key">Its key.</param>
    * <param name="value">Its value.</param>
    */
    private void Set(string key, object value)
    {
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [key] = value });
        _loop.Run(() => _events.Publish(new ConfigurationChanged([key])));
    }

    /**
    * <summary>
    * Opens a file of the repository.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="before">Its text in version control.</param>
    * <param name="now">Its text on disk.</param>
    * <returns>Its buffer.</returns>
    */
    private EditorBuffer Open(string name, string before, string now)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, now);
        _system.Bases[path] = Encoding.UTF8.GetBytes(before);
        EditorBuffer? buffer = null;
        _loop.Run(() => buffer = _buffers.Open(path));
        return buffer!;
    }

    /**
    * <summary>Writes a buffer's marks.</summary>
    * <param name="buffer">The buffer.</param>
    * <returns>A character for each line.</returns>
    */
    private static string Marks(EditorBuffer buffer)
    {
        return string.Concat(Enumerable.Range(0, buffer.Text.Current.LineCount).Select(line => Letter(buffer.Changes!.Get(line))));
    }

    /**
    * <summary>Writes a mark.</summary>
    * <param name="change">The line's change.</param>
    * <returns>A character.</returns>
    */
    private static string Letter(LineChange change)
    {
        return (change & LineChange.Modified) != 0 ? "~" : (change & LineChange.Added) != 0 ? "+" : (change & LineChange.DeletedAfter) != 0 ? "_" : (change & LineChange.DeletedBefore) != 0 ? "^" : " ";
    }

    /**
    * <summary>Gives the mark an editor draws in a row.</summary>
    * <param name="row">The row.</param>
    * <returns>The mark with its token, or a space.</returns>
    */
    private static string MarkOf(EditorRow row)
    {
        StyledSpan mark = row.Gutter.Spans[^1];
        return mark.Style.Length > 0 ? $"{mark.Text}|{mark.Style}" : mark.Text;
    }
}
