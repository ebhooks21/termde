/**
* SessionRoundTripTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests of the session with its real parts: termde's state saved as one instance
* exits in a workspace, and restored by the next one opened there, as termde starts; a plain
* folder keeps nothing.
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
using Termde.Core.FileTypes;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Sessions;
using Termde.Core.Tests.VersionControl;
using Termde.Core.Tests.Workspaces;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Sessions;

/**
* <summary>
* Tests of the editors', the workbench's, and the Explorer's parts of the session, each test
* running one instance after another in a folder with src/a.cs (100 lines), src/lib/b.cs,
* docs/c.md, and README.md.
* </summary>
*/
public sealed class SessionRoundTripTests : IDisposable
{
    /** <summary>The folder the instances open.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-session-trip-").FullName;

    /**
    * <summary>
    * Writes the folder's files.
    * </summary>
    */
    public SessionRoundTripTests()
    {
        Write("src/a.cs", string.Join('\n', Enumerable.Range(0, 100).Select(line => $"line {line}")));
        Write("src/lib/b.cs", "b");
        Write("docs/c.md", "c");
        Write("README.md", "readme");
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Closing and reopening the workspace restores the files in their tabs' order, each with
    * its selections, scroll position, and the file type chosen for it (a file type detected is
    * detected again), the one on top on top and the others in the order
    * they were last shown; the side panel's width and view, the bottom panel shown, the focus
    * in the side panel; and the folders the Explorer had expanded. A file deleted meanwhile
    * and an untitled buffer are left out.
    * </summary>
    */
    [Fact]
    public void ClosingAndReopeningRestoresTheSession()
    {
        using (Instance first = new(_folder))
        {
            first.Loop.Run(() =>
            {
                first.Workbench.SetWindowSize(100, 30);
                first.Workbench.OpenIconBarEntry(FileExplorer.ViewId);
                first.Explorer.ExpandFolders([At("src"), At("src/lib")]);
                first.Files.Open(At("README.md"));
                Editor a = first.Files.Open(At("src/a.cs"))!;
                Editor b = first.Files.Open(At("src/lib/b.cs"))!;
                Assert.True(first.Buffers.FileTypes.TryGet("plaintext", out FileTypeDefinition? plainText));
                first.Buffers.SetFileType(b.Buffer, plainText);
                first.Files.Open(At("docs/c.md"));
                first.Workbench.ShowBuffer(first.Buffers.CreateUntitled());
                a.SetSelections(new SelectionSet([new Selection(Offset(a, 50, 2), Offset(a, 50, 6)), new Selection(Offset(a, 60, 1), Offset(a, 60, 1))], primary: 1));
                a.ScrollTo(40, 0, 0);
                first.Workbench.ShowBuffer(a.Buffer);
                first.Workbench.SetPanelSize(WorkbenchRegion.SidePanel, 40);
                first.Workbench.SetRegionVisible(WorkbenchRegion.BottomPanel, true);
                first.Workbench.Focus(WorkbenchRegion.SidePanel);
                Assert.True(first.Sessions.Save());
            });
        }

        File.Delete(At("README.md"));
        using Instance second = new(_folder);

        // As termde starts: the icon bar's first view is shown, the window's size given, and the session restored
        second.Loop.Run(() =>
        {
            second.Workbench.OpenIconBarEntry(FileExplorer.ViewId);
            second.Workbench.SetWindowSize(100, 30);
            Assert.True(second.Sessions.Restore());
        });
        IReadOnlyList<Editor> editors = second.Workbench.Editors;
        Assert.Equal([At("src/lib/b.cs"), At("docs/c.md"), At("src/a.cs")], editors.Select(editor => editor.Buffer.Path));
        Assert.Equal([At("src/a.cs"), At("src/lib/b.cs"), At("docs/c.md")], second.Workbench.TabIds.Select(id => editors.Single(editor => editor.Id == id).Buffer.Path));

        Editor restored = second.Workbench.ActiveEditor!;
        Assert.Equal(At("src/a.cs"), restored.Buffer.Path);
        Assert.Equal([(50, 2, 50, 6), (60, 1, 60, 1)], restored.Selections.Selections.Select(selection => Positions(restored, selection)));
        Assert.Equal(1, restored.Selections.PrimaryIndex);
        Assert.Equal(40, restored.TopLine);
        Assert.Equal([("csharp", FileTypeSource.Extension), ("plaintext", FileTypeSource.Chosen), ("markdown", FileTypeSource.Extension)], second.Workbench.TabIds.Select(id => editors.Single(editor => editor.Id == id).Buffer).Select(buffer => (buffer.FileType.Id, buffer.FileTypeSource)));

        Assert.Equal(40, second.Workbench.GetPanelSize(WorkbenchRegion.SidePanel));
        Assert.Equal(FileExplorer.ViewId, second.Workbench.GetPanelViewId(WorkbenchRegion.SidePanel));
        Assert.True(second.Workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
        Assert.True(second.Workbench.IsRegionVisible(WorkbenchRegion.BottomPanel));
        Assert.Equal(WorkbenchRegion.SidePanel, second.Workbench.Current.Focus);

        // The state folder the first instance's save made is listed with the others
        second.Loop.Until(() => Rows(second).SequenceEqual(["▸ .termde", "▸ docs", "▾ src", "  ▾ lib", "      b.cs", "    a.cs"]));
        Assert.Equal([At("src"), At("src/lib")], second.Explorer.ExpandedFolders);
    }

    /**
    * <summary>
    * A hidden side panel stays hidden, with its view and width kept for when it shows; a
    * workspace saved with no file open restores none.
    * </summary>
    */
    [Fact]
    public void AHiddenSidePanelStaysHidden()
    {
        using (Instance first = new(_folder))
        {
            first.Loop.Run(() =>
            {
                first.Workbench.SetWindowSize(100, 30);
                first.Workbench.OpenIconBarEntry(FileExplorer.ViewId);
                first.Workbench.SetPanelSize(WorkbenchRegion.SidePanel, 33);
                first.Workbench.SetRegionVisible(WorkbenchRegion.SidePanel, false);
                Assert.True(first.Sessions.Save());
            });
        }

        using Instance second = new(_folder);
        second.Loop.Run(() =>
        {
            second.Workbench.OpenIconBarEntry(FileExplorer.ViewId);
            second.Workbench.SetWindowSize(100, 30);
            Assert.True(second.Sessions.Restore());
        });
        Assert.False(second.Workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
        Assert.Equal(33, second.Workbench.GetPanelSize(WorkbenchRegion.SidePanel));
        Assert.Equal(FileExplorer.ViewId, second.Workbench.GetPanelViewId(WorkbenchRegion.SidePanel));
        Assert.Empty(second.Workbench.Editors);
        Assert.Equal(WorkbenchRegion.Editor, second.Workbench.Current.Focus);
    }

    /**
    * <summary>
    * A plain folder keeps no session: nothing is written, and the next instance opens
    * fresh.
    * </summary>
    */
    [Fact]
    public void APlainFolderOpensFresh()
    {
        using (Instance first = new(_folder, workspace: false))
        {
            first.Loop.Run(() =>
            {
                first.Files.Open(At("README.md"));
                Assert.False(first.Sessions.Save());
            });
        }

        Assert.False(Directory.Exists(At(".termde")));
        using Instance second = new(_folder, workspace: false);
        second.Loop.Run(() => Assert.False(second.Sessions.Restore()));
        Assert.Empty(second.Workbench.Editors);
    }

    /**
    * <summary>
    * The full path of a file of the test's folder.
    * </summary>
    * <param name="path">Its path in the folder, with forward slashes.</param>
    * <returns>The full path.</returns>
    */
    private string At(string path)
    {
        return Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar));
    }

    /**
    * <summary>
    * Writes a file of the test's folder, making its folders.
    * </summary>
    * <param name="path">Its path in the folder.</param>
    * <param name="text">What it says.</param>
    */
    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), text);
    }

    /**
    * <summary>
    * The offset of a line and column in an editor's text.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="line">The line.</param>
    * <param name="column">The column.</param>
    * <returns>The offset.</returns>
    */
    private static int Offset(Editor editor, int line, int column)
    {
        return editor.Text.GetOffset(new TextPosition(line, column));
    }

    /**
    * <summary>
    * A selection as its anchor's line and column, then its cursor's.
    * </summary>
    * <param name="editor">The editor it is in.</param>
    * <param name="selection">The selection.</param>
    * <returns>The four numbers.</returns>
    */
    private static (int, int, int, int) Positions(Editor editor, Selection selection)
    {
        TextPosition anchor = editor.Text.GetPosition(selection.Anchor);
        TextPosition active = editor.Text.GetPosition(selection.Active);
        return (anchor.Line, anchor.Column, active.Line, active.Column);
    }

    /**
    * <summary>
    * The Explorer's rows in an instance's side panel.
    * </summary>
    * <param name="instance">The instance.</param>
    * <returns>The rows' text; none when the side panel does not show the tree.</returns>
    */
    private static string[] Rows(Instance instance)
    {
        return instance.Workbench.Current.SidePanel.ActiveView is TreeView tree ? [.. tree.Rows.Select(row => row.Text.Text)] : [];
    }

    /**
    * <summary>
    * An instance of termde's core in the test's folder: the workbench, the buffers and
    * their editors, the Explorer with its icon bar entry, the palette, and the session with
    * its parts in the order termde registers them.
    * </summary>
    */
    private sealed class Instance : IDisposable
    {
        /** <summary>Keeps the buffers and the editors in step.</summary> */
        private readonly EditorService _editors;

        /**
        * <summary>
        * Creates the instance.
        * </summary>
        * <param name="folder">The folder it opens.</param>
        * <param name="workspace">Whether the folder is a workspace; false for a plain folder.</param>
        */
        public Instance(string folder, bool workspace = true)
        {
            EventBus events = new(NullLogger<EventBus>.Instance);
            ContextKeys context = new(events);
            Settings settings = new();
            foreach (SettingDefinition setting in new ISettingContributor[] { new FileSettings(), new BufferSettings(), new EditorSettings(), new WorkbenchSettings(), new ExplorerSettings() }.SelectMany(contributor => contributor.GetSettings()))
            {
                settings.Register(setting);
            }

            FakeTimeProvider time = new();
            NotificationService notifications = new(events, time, NullLogger<NotificationService>.Instance);
            CommandRegistry registry = new();
            Keymap keymap = new(registry, events, NullLogger<Keymap>.Instance);
            CommandDispatcher dispatcher = new(registry, context, notifications, events, NullLogger<CommandDispatcher>.Instance);
            ConfigurationFiles files = new("/config.toml", folder, "/home/user");
            ThemeService themes = new([new WorkbenchThemeTokens(), new ExplorerThemeTokens()], events);
            Workbench = new Workbench(Loop, events, context, notifications, keymap, registry, dispatcher, themes, settings, files, time);
            Buffers = new BufferManager(settings, notifications, events, Loop, time, NullLogger<BufferManager>.Instance);
            Files = new FileActions(Buffers, Workbench, Workbench, notifications, files, Loop);
            _editors = new EditorService(Buffers, Workbench, notifications, Files);
            TestWorkspace opened = new(folder, events);
            if (workspace)
            {
                opened.ShowFolders(folder);
            }

            Explorer = new FileExplorer(Workbench, Files, opened, settings, events, Loop, new NothingIgnored(), FakeVersionControl.None(opened, Buffers, settings, events, Loop), TimeProvider.System, NullLogger<FileExplorer>.Instance);
            ExplorerCommands explorer = new(Workbench, Explorer);
            CommandPalette palette = new(registry, dispatcher, keymap, context, Workbench);
            Sessions = new SessionService(opened, [palette, Explorer, new EditorSession(Workbench, Buffers, NullLogger<EditorSession>.Instance), new WorkbenchSession(Workbench)], NullLogger<SessionService>.Instance);
            Loop.Run(() =>
            {
                foreach (IconBarEntry entry in explorer.GetIconBarEntries())
                {
                    Workbench.AddIconBarEntry(entry);
                }
            });
        }

        /** <summary>The instance's loop.</summary> */
        public TestEditorLoop Loop { get; } = new();

        /** <summary>The workbench.</summary> */
        public Workbench Workbench { get; }

        /** <summary>The buffers.</summary> */
        public BufferManager Buffers { get; }

        /** <summary>Opens files.</summary> */
        public FileActions Files { get; }

        /** <summary>The Explorer.</summary> */
        public FileExplorer Explorer { get; }

        /** <summary>Saves and restores the session.</summary> */
        public SessionService Sessions { get; }

        /** <inheritdoc/> */
        public void Dispose()
        {
            Explorer.Dispose();
            _editors.Dispose();
            Workbench.Dispose();
            Buffers.Dispose();
        }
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
}
