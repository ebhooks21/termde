/**
* ClipboardCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for copying, cutting, and pasting through the clipboard with the standard
* preset's keys: whole lines pasted back as lines, failures reported, pasting into a dialog,
* and a paste whose editor closed while the clipboard was read.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for <see cref="ClipboardCommands"/>, with the workbench, its editors, and the
* standard preset.
* </summary>
*/
public sealed class ClipboardCommandsTests : IDisposable
{
    /** <summary>A folder for the test's files, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-clipboard-").FullName;

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The settings, with the file, buffer, and editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The clipboard.</summary> */
    private readonly FakeClipboard _clipboard = new("clipboard");

    /** <summary>The primary selection.</summary> */
    private readonly FakeClipboard _primary = new("primary");

    /** <summary>The notifications, where failures are reported.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>The key input.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The workbench.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Opens files in editors.</summary> */
    private readonly EditorService _service;

    /** <summary>Fills the preset layer with the standard preset.</summary> */
    private readonly PresetLayer _preset;

    /**
    * <summary>
    * Creates the workbench with the editor, editing, clipboard, and dialog commands, and
    * their default bindings and the standard preset's, in an 80 by 24 window.
    * </summary>
    */
    public ClipboardCommandsTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n");
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        FakeTimeProvider time = new();
        ContextKeys context = new(_events);
        _notifications = new NotificationService(_events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, _dispatcher, context, _events, _settings, NullLogger<KeyInput>.Instance);
        ImmediateLoop loop = new();
        _workbench = new Workbench(loop, _events, context, _notifications, keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, new ConfigurationFiles(Path.Combine(_folder, "config.toml"), _folder, "/home"), time);
        _buffers = new BufferManager(_settings, _notifications, _events, loop, time, NullLogger<BufferManager>.Instance);
        _service = new EditorService(_buffers, _workbench, _notifications);
        Clipboards clipboards = new(_clipboard, _primary);

        object[] contributors = [new EditorCommands(_workbench), new EditingCommands(_workbench), new ClipboardCommands(_workbench, clipboards), new DialogCommands(_workbench)];
        foreach (ICommandContributor contributor in contributors.OfType<ICommandContributor>())
        {
            foreach (CommandDefinition command in contributor.GetCommands())
            {
                _registry.Register(command);
            }
        }

        keymap.SetLayer(KeymapLayer.Default, contributors.OfType<IKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings()));
        _preset = new PresetLayer(contributors.OfType<IPresetKeyBindingContributor>(), keymap, _settings, _events, NullLogger<PresetLayer>.Instance);
        _preset.Apply();
        _workbench.SetWindowSize(80, 24);
    }

    /**
    * <summary>
    * Ctrl+C copies the selected text, Ctrl+X cuts it, and Ctrl+V pastes the clipboard's
    * text, which may come from another program.
    * </summary>
    */
    [Fact]
    public void TheKeysCopyCutAndPaste()
    {
        Editor editor = Open("foo bar");

        Press("shift+end", "ctrl+c");
        Assert.Equal(("foo bar", "foo bar"), (_clipboard.Text, editor.Text.GetText()));
        Press("ctrl+home", "ctrl+shift+right", "ctrl+x");
        Assert.Equal(("foo", " bar"), (_clipboard.Text, editor.Text.GetText()));
        Press("end", "ctrl+v", "ctrl+v");
        Assert.Equal(" barfoofoo", editor.Text.GetText());

        _clipboard.Text = "\r\nfrom elsewhere";
        Press("ctrl+v");
        Assert.Equal((" barfoofoo\nfrom elsewhere", Selection.Caret(25)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * Without a selection, Ctrl+C copies the line and Ctrl+X cuts it, and Ctrl+V pastes them
    * back as lines above the cursor's; text another program copied pastes at the cursor,
    * even when it ends with a line break.
    * </summary>
    */
    [Fact]
    public void LinesCopiedWithoutASelectionPasteAsLines()
    {
        Editor editor = Open("one\ntwo\nthree");

        Press("down", "right", "ctrl+x");
        Assert.Equal(("two\n", "one\nthree"), (_clipboard.Text, editor.Text.GetText()));
        Press("end", "ctrl+v");
        Assert.Equal(("one\ntwo\nthree", Selection.Caret(13)), (editor.Text.GetText(), editor.Selections.Primary));
        Press("ctrl+home", "ctrl+c", "ctrl+v");
        Assert.Equal(("one\none\ntwo\nthree", Selection.Caret(4)), (editor.Text.GetText(), editor.Selections.Primary));

        _clipboard.Text = "copied\n";
        Press("right", "ctrl+v");
        Assert.Equal(("one\nocopied\nne\ntwo\nthree", Selection.Caret(12)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * A clipboard that cannot be written or read is reported, with what the tool said; text
    * cut is deleted anyway, and Undo brings it back.
    * </summary>
    */
    [Fact]
    public void ClipboardFailuresAreReported()
    {
        Editor editor = Open("abc");
        _clipboard.Failure = new IOException("xclip could not copy to the clipboard (exit code 1).");

        Press("shift+right", "ctrl+c");
        Assert.Equal("Cannot copy: xclip could not copy to the clipboard (exit code 1).", _notifications.Recent[^1].Message);
        Assert.Equal(NotificationSeverity.Warning, _notifications.Recent[^1].Severity);
        Press("ctrl+x");
        Assert.Equal("The text was cut, but not copied: xclip could not copy to the clipboard (exit code 1). Undo brings it back.", _notifications.Recent[^1].Message);
        Assert.Equal("bc", editor.Text.GetText());
        Assert.True(editor.Undo());

        _clipboard.Failure = new TimeoutException("xclip -selection clipboard -out did not finish within 00:00:05 and was stopped.");
        Press("ctrl+v");
        Assert.Equal("Cannot paste: xclip -selection clipboard -out did not finish within 00:00:05 and was stopped.", _notifications.Recent[^1].Message);
        Assert.Equal("abc", editor.Text.GetText());
    }

    /**
    * <summary>
    * Ctrl+V in a dialog's text field pastes the clipboard's text there, without its last
    * line break; without a dialog, nothing takes such a paste.
    * </summary>
    */
    [Fact]
    public void CtrlVPastesIntoADialog()
    {
        Open(string.Join('\n', Enumerable.Range(0, 20).Select(line => $"line {line}")));
        _clipboard.Text = "12\n";

        Press("ctrl+g", "ctrl+v");
        Assert.Equal("12", _workbench.Current.Dialog!.Field!.Text);
        Assert.True(_workbench.CancelDialog());

        Assert.False(_workbench.PasteIntoDialog("12"));
    }

    /**
    * <summary>
    * A paste goes to the editor that had the focus when it was asked for; if that editor
    * closed while the clipboard was read, the text goes nowhere.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task APasteWhoseEditorClosedGoesNowhere()
    {
        Editor editor = Open("abc");
        _clipboard.Text = "x";
        _clipboard.Gate = new TaskCompletionSource();

        Task<CommandResult> run = _dispatcher.ExecuteAsync(ClipboardCommands.PasteId, cancellationToken: TestContext.Current.CancellationToken);
        _buffers.Close(editor.Buffer);
        _clipboard.Gate.SetResult();

        Assert.True((await run).Succeeded);
        Assert.Empty(_workbench.Editors);
    }

    /**
    * <summary>
    * Ends the workbench and the buffers, and deletes the test's folder.
    * </summary>
    */
    public void Dispose()
    {
        _preset.Dispose();
        _service.Dispose();
        _workbench.Dispose();
        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Opens a file with some text in an editor, with the cursor at its start.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The editor.</returns>
    */
    private Editor Open(string text)
    {
        string path = Path.Combine(_folder, "a.txt");
        File.WriteAllText(path, text);
        return _service.Open(path)!;
    }

    /**
    * <summary>
    * Presses keys, one after another.
    * </summary>
    * <param name="keys">The keys, such as "ctrl+c".</param>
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
    * A clipboard in memory that can fail, and can hold a read back until the test lets it go.
    * </summary>
    * <param name="name">Its name.</param>
    */
    private sealed class FakeClipboard(string name) : IClipboard
    {
        /** <inheritdoc/> */
        public string Name => name;

        /** <summary>The clipboard's text.</summary> */
        public string Text { get; set; } = string.Empty;

        /** <summary>How many times text was put on it.</summary> */
        public int Writes { get; private set; }

        /** <summary>What reading or writing throws; null when they work.</summary> */
        public Exception? Failure { get; set; }

        /** <summary>Holds reads back until it completes; null to read at once.</summary> */
        public TaskCompletionSource? Gate { get; set; }

        /** <inheritdoc/> */
        public async Task<string> GetTextAsync(CancellationToken cancellationToken)
        {
            if (Gate is { } gate)
            {
                await gate.Task;
            }

            return Failure is { } failure ? throw failure : Text;
        }

        /** <inheritdoc/> */
        public Task SetTextAsync(string text, CancellationToken cancellationToken)
        {
            if (Failure is { } failure)
            {
                throw failure;
            }

            Text = text;
            Writes++;
            return Task.CompletedTask;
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
