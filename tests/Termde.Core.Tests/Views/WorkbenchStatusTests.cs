/**
* WorkbenchStatusTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the status bar's segments for the view the editor area shows: an
* editor's file (named from the workspace folder, untitled, or outside the workspace, and
* marked when modified or read-only), the cursor's line out of the lines and as a
* percentage, its line and column, the indentation in effect and the file type, the encoding
* and line ending as the file was read, a text view's lines, selection mode, and how a narrow
* bar shortens the path and leaves segments out.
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
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Tests.Files;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Views;

/**
* <summary>
* Tests for the status part of <see cref="Workbench"/>, with buffers opened through the
* <see cref="EditorService"/>.
* </summary>
*/
public sealed class WorkbenchStatusTests : IDisposable
{
    /** <summary>The workspace folder, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-status-").FullName;

    /** <summary>A folder outside the workspace.</summary> */
    private readonly string _outside = Directory.CreateTempSubdirectory("termde-status-outside-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The settings, with the file, buffer, editor, and workbench settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The workbench under test, in an 80 by 24 window.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Opens files in editors.</summary> */
    private readonly EditorService _service;

    /**
    * <summary>
    * Creates the workbench with the editor commands and their default bindings, the
    * buffers, and the editor service, in an 80 by 24 window.
    * </summary>
    */
    public WorkbenchStatusTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        File.WriteAllText(Path.Combine(_outside, ".editorconfig"), "root = true\n");
        FakeTimeProvider time = new();
        ContextKeys context = new(_events);
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()).Concat(new WorkbenchSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        NotificationService notifications = new(_events, time, NullLogger<NotificationService>.Instance);
        CommandRegistry registry = new();
        Keymap keymap = new(registry, _events, NullLogger<Keymap>.Instance);
        CommandDispatcher dispatcher = new(registry, context, notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, dispatcher, context, _events, _settings, NullLogger<KeyInput>.Instance);
        ImmediateLoop loop = new();
        _workbench = new Workbench(loop, _events, context, notifications, keymap, registry, dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles(Path.Combine(_folder, "config.toml"), _folder, "/home"), time);
        _buffers = new BufferManager(_settings, notifications, _events, loop, time, NullLogger<BufferManager>.Instance);
        _service = new EditorService(_buffers, _workbench, notifications);

        EditorCommands commands = new(_workbench);
        foreach (CommandDefinition command in commands.GetCommands())
        {
            registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, commands.GetKeyBindings());
        _workbench.SetWindowSize(80, 24);
    }

    /** <summary>The status bar in the last snapshot.</summary> */
    private StatusBarView Bar => _workbench.Current.StatusBar;

    /**
    * <summary>
    * An editor's file shows at the left, named from the workspace folder; at the right, the
    * cursor's line out of the lines and as a percentage, its line and column, the indentation
    * in effect, the file type, and the encoding and line ending, with separators between them.
    * </summary>
    */
    [Fact]
    public void TheStatusBarShowsTheFileAndWhereTheCursorIs()
    {
        Assert.Empty(Bar.Items);
        string file = Path.Combine("src", "a.txt");
        Open(file, "one\ntwo\nthree");

        Assert.Equal(
        [
            new StatusItemView(Workbench.FileSegmentId, file, StyleTokens.StatusBarFile, 0, 11),
            new StatusItemView(Workbench.LinesSegmentId, "Ln 1/3 33%", StyleTokens.StatusBarPosition, 26, 12),
            new StatusItemView(Workbench.CursorSegmentId, "1:1", StyleTokens.StatusBarPosition, 39, 5),
            new StatusItemView(Workbench.IndentationSegmentId, "Spaces: 4", StyleTokens.StatusBarIndentation, 45, 11),
            new StatusItemView(Workbench.FileTypeSegmentId, "Plain Text", StyleTokens.StatusBarFileType, 57, 12),
            new StatusItemView(Workbench.EncodingSegmentId, "UTF-8 LF", StyleTokens.StatusBarEncoding, 70, 10),
        ],
            Bar.Items);
        Assert.Equal([38, 44, 56, 69], Bar.SeparatorColumns);
        Assert.Equal("│", Bar.Separator);

        Press("down", "right", "right");
        Assert.Equal(["Ln 2/3 66%", "2:3"], Texts()[1..3]);
        Press("down");
        Assert.Equal(["Ln 3/3 100%", "3:3"], Texts()[1..3]);
    }

    /**
    * <summary>
    * The file is marked while it has unsaved changes; the encoding and line ending are the
    * file's, as it was read; an untitled buffer shows its name, and a file outside the
    * workspace its whole path.
    * </summary>
    */
    [Fact]
    public void TheFileShowsItsMarkersEncodingAndLineEnding()
    {
        Editor editor = Open("crlf.txt", "one\r\ntwo\r\n");
        Assert.Equal(["crlf.txt", "Ln 1/3 33%", "1:1", "Spaces: 4", "Plain Text", "UTF-8 CRLF"], Texts());
        editor.Buffer.Text.Insert(0, "x");
        Assert.Equal("crlf.txt ●", Texts()[0]);

        Assert.Equal("UTF-16 LE LF", Texts(Open("utf16.txt", "hi", new UnicodeEncoding(bigEndian: false, byteOrderMark: true)))[^1]);
        Assert.Equal("UTF-8 with BOM LF", Texts(Open("bom.txt", "hi\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))[^1]);

        _workbench.ShowBuffer(_buffers.CreateUntitled());
        Assert.Equal(["Untitled-1", "Ln 1/1 100%", "1:1", "Spaces: 4", "Plain Text", "UTF-8 LF"], Texts());

        // Wide enough for the whole of a temporary folder's path
        string outside = Path.Combine(_outside, "b.txt");
        File.WriteAllText(outside, "b");
        _workbench.SetWindowSize(140, 24);
        _service.Open(outside);
        Assert.Equal(outside, Texts()[0]);
    }

    /**
    * <summary>
    * A read-only file is marked; once it can be written again, a check of the files clears
    * the mark.
    * </summary>
    */
    [Fact]
    public void AReadOnlyFileIsMarkedUntilItCanBeWritten()
    {
        string path = Path.Combine(_folder, "locked.txt");
        File.WriteAllText(path, "text");
        SafeFileWriterTests.MakeReadOnly(path);
        Assert.SkipUnless(SafeFileWriter.IsReadOnly(path), "The user can write any file, as root can.");

        _service.Open(path);
        Assert.Equal("locked.txt [RO]", Texts()[0]);

        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        _buffers.CheckAll();
        Assert.Equal("locked.txt", Texts()[0]);
    }

    /**
    * <summary>
    * In a narrow window the path is cut from its start, keeping the file's name, and the
    * least important segments are left out: the encoding first, then the indentation, the
    * file type, and the lines.
    * </summary>
    */
    [Fact]
    public void ANarrowBarShortensThePathAndLeavesSegmentsOut()
    {
        Open(Path.Combine("src", "deeply", "nested", "folder", "file.txt"), "x");

        _workbench.SetWindowSize(40, 24);
        Assert.Equal(["…ed/folder/file.txt", "Ln 1/1 100%", "1:1"], Texts());
        Assert.Equal([0, 21, 35], Bar.Items.Select(item => item.Column));

        _workbench.SetWindowSize(30, 24);
        Assert.Equal(["…nested/folder/file.txt", "1:1"], Texts());
    }

    /**
    * <summary>
    * The indentation shows the size of a level of spaces, or the width of a tab, as the
    * file's type, its own indentation, and the settings decide; the file type shows by name,
    * and changes when another is chosen.
    * </summary>
    */
    [Fact]
    public void TheIndentationAndFileTypeFollowTheFile()
    {
        Assert.Equal(["Tabs: 4", "Makefile"], Texts(Open("Makefile", "all:\n"))[3..5]);
        Editor python = Open("tool.py", "def f():\n  return 1\n");
        Assert.Equal(["Spaces: 2", "Python"], Texts(python)[3..5]);

        Assert.True(FileTypeRegistry.BuiltIn.TryGet("makefile", out FileTypeDefinition? makefile));
        _buffers.SetFileType(python.Buffer, makefile);
        Assert.Equal(["Spaces: 2", "Makefile"], Texts()[3..5]);

        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { [EditorSettings.DetectIndentation.Key] = false, [EditorSettings.TabSize.Key] = 8L });
        _events.Publish(new ConfigurationChanged([EditorSettings.DetectIndentation.Key, EditorSettings.TabSize.Key]));
        Assert.Equal(["Tabs: 8", "Makefile"], Texts()[3..5]);
    }

    /**
    * <summary>
    * A text view shows the lines it shows out of its lines, and no file; with no view open,
    * the status bar is empty.
    * </summary>
    */
    [Fact]
    public void TextViewsShowTheirLines()
    {
        _workbench.OpenTextView("view", "View", [.. Enumerable.Range(0, 50).Select(index => StyledLine.Plain($"line {index}"))]);
        Assert.Equal(new StatusItemView(Workbench.LinesSegmentId, "1-21 of 50", StyleTokens.StatusBarPosition, 68, 12), Assert.Single(Bar.Items));

        _workbench.OpenTextView("empty", "Empty", []);
        Assert.Equal(["empty"], Texts());

        _workbench.CloseActiveView();
        _workbench.CloseActiveView();
        Assert.Empty(Bar.Items);
    }

    /**
    * <summary>
    * While the editor is in selection mode, its mode shows first at the left, before the
    * file, in the mode's token, and goes when the mode ends.
    * </summary>
    */
    [Fact]
    public void SelectionModeShowsBeforeTheFile()
    {
        Editor editor = Open("a.txt", "one");
        editor.ToggleSelecting();
        Assert.Equal(new StatusItemView(Workbench.ModeSegmentId, Workbench.SelectingText, StyleTokens.StatusBarMode, 0, 11), Bar.Items[0]);
        Assert.Equal(new StatusItemView(Workbench.FileSegmentId, "a.txt", StyleTokens.StatusBarFile, 12, 7), Bar.Items[1]);

        editor.ToggleSelecting();
        Assert.Equal(Workbench.FileSegmentId, Bar.Items[0].Id);
    }

    /**
    * <summary>
    * Ends the service, the workbench, and the buffers, and deletes the test's folders.
    * </summary>
    */
    public void Dispose()
    {
        _service.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
        Directory.Delete(_outside, recursive: true);
    }

    /**
    * <summary>
    * Writes a file in the workspace folder, and opens it.
    * </summary>
    * <param name="name">The file's path from the workspace folder.</param>
    * <param name="text">Its text.</param>
    * <param name="encoding">How to write it; UTF-8 without a byte order mark when null.</param>
    * <returns>Its editor.</returns>
    */
    private Editor Open(string name, string text, Encoding? encoding = null)
    {
        string path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, encoding ?? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return Assert.IsType<Editor>(_service.Open(path));
    }

    /**
    * <summary>
    * The texts the status bar shows, left to right.
    * </summary>
    * <returns>The texts.</returns>
    */
    private string[] Texts()
    {
        return [.. Bar.Items.Select(item => item.Text)];
    }

    /**
    * <summary>
    * The texts the status bar shows, left to right, once an editor is open.
    * </summary>
    * <param name="editor">The editor just opened.</param>
    * <returns>The texts.</returns>
    */
    private string[] Texts(Editor editor)
    {
        Assert.Same(editor, _workbench.ActiveEditor);
        return Texts();
    }

    /**
    * <summary>
    * Presses keys, one after another.
    * </summary>
    * <param name="keys">The keys, such as "down".</param>
    */
    private void Press(params string[] keys)
    {
        foreach (string key in keys)
        {
            _keys.Press(KeyChord.Parse(key));
        }
    }

    /**
    * <summary>
    * A loop that runs posted work at once, on the caller's thread.
    * </summary>
    */
    private sealed class ImmediateLoop : IEditorLoop
    {
        /** <inheritdoc/> */
        public void Post(Action work)
        {
            work();
        }
    }
}
