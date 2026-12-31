/**
* SettingsEditorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the settings editor: the list of settings with their values, where they
* come from, and a mark when they differ from their defaults; switching a true or false
* setting in place, picking a value from a list, and typing one checked as it is typed;
* resetting a setting; the workspace's settings; the list filled again when a file changes;
* a file that is not valid TOML; and the description beside the list.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Tests.Configuration;

/**
* <summary>
* Tests for <see cref="SettingsEditor"/>, with the editor's and the files' settings, on real
* files in a temporary folder, in a workbench 100 by 30 cells.
* </summary>
*/
public sealed class SettingsEditorTests : IDisposable
{
    /** <summary>The temporary folder, standing in for the home folder.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-settings-editor-").FullName;

    /** <summary>The workspace's folder, inside the home folder.</summary> */
    private readonly string _project;

    /** <summary>The loop, and the context the commands' awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The settings, the editor's and the files'.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The workspace, trusted unless a test says otherwise.</summary> */
    private readonly FakeWorkspace _workspace = new();

    /** <summary>Records the files opened.</summary> */
    private readonly FakeOpener _opener = new();

    /** <summary>The context keys.</summary> */
    private readonly ContextKeys _context;

    /** <summary>The notifications posted.</summary> */
    private readonly NotificationService _notifications;

    /** <summary>Runs commands.</summary> */
    private readonly CommandDispatcher _dispatcher;

    /** <summary>Presses keys.</summary> */
    private readonly KeyInput _keys;

    /** <summary>The workbench.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The configuration files.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>Reads the files.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Writes the files.</summary> */
    private readonly ConfigurationWriter _writer;

    /** <summary>The editor under test.</summary> */
    private readonly SettingsEditor _editor;

    /**
    * <summary>
    * Creates the services, registers the settings, the dialogs' commands, and the editor's,
    * with their keys; each test writes its files and starts.
    * </summary>
    */
    public SettingsEditorTests()
    {
        _project = Directory.CreateDirectory(Path.Combine(_home, "project")).FullName;
        _files = ConfigurationFiles.Locate(null, Path.Combine(_home, ".config", "termde"), _project, _home, _home);
        FakeTimeProvider time = new();
        _context = new ContextKeys(_events);
        _notifications = new NotificationService(_events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, _context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, _dispatcher, _context, _events, _settings, NullLogger<KeyInput>.Instance);
        _workbench = new Workbench(_loop, _events, _context, _notifications, keymap, _registry, _dispatcher, new ThemeService([new WorkbenchThemeTokens()], _events), _settings, _files, time);
        foreach (SettingDefinition setting in new EditorSettings().GetSettings().Concat(new FileSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        _configuration = new ConfigurationService(_files, _settings, keymap, _notifications, _events, _loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance);
        _writer = new ConfigurationWriter(_configuration, NullLogger<ConfigurationWriter>.Instance);
        _workspace.Folder = _project;
        _editor = new SettingsEditor(_workbench, _workbench, _settings, _configuration, _writer, _workspace, _opener, _notifications, keymap, _context, _loop, _events);

        DialogCommands dialogs = new(_workbench);
        foreach (CommandDefinition command in dialogs.GetCommands().Concat(_editor.GetCommands()))
        {
            _registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, [.. dialogs.GetKeyBindings(), .. _editor.GetKeyBindings()]);
        _workbench.SetWindowSize(100, 30);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _editor.Dispose();
        _writer.Dispose();
        _configuration.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * The list shows every setting, by key, with the value the user's settings give it at the
    * right, marked and named as the user's when the file sets it to other than its default.
    * Text typed finds a setting by its description too; the item opens with Edit > Settings.
    * </summary>
    */
    [Fact]
    public void TheListShowsEachSettingsValueAndWhereItComesFrom()
    {
        Start(user: "[editor]\ntab-size = 8\nsoft-wrap = false\n");
        Open();

        Assert.Equal($"{SettingsEditor.UserTitle} (~/.config/termde/config.toml)", Dialog().Title);
        Assert.Equal("Type to find a setting", Dialog().Field!.Text);
        Assert.Equal(["editor.auto-close-brackets", "editor.auto-close-quotes", "editor.auto-complete"], Keys().Take(3));
        Assert.Equal(_settings.Definitions.Count, ItemCount());
        Assert.Equal(("editor.tab-size", "• 8 (user)"), Find("tab-size"));
        Assert.Equal(("editor.soft-wrap", "false (user)"), Find("soft-wrap"));
        Assert.Equal(("editor.line-numbers", "absolute"), Find("line-numbers"));
        Assert.Equal(("files.encoding", "auto"), Find("byte order mark"));
        Assert.Contains(_editor.GetMenuItems(), item => item.Menu == Menus.Edit && item.Command == SettingsEditor.OpenId && item.Title == "Settings...");
    }

    /**
    * <summary>
    * Enter switches a true or false setting in place, the list showing the change at once;
    * switching it back to its default takes the key out of the file. Space does the same
    * while nothing is typed, and is typed otherwise.
    * </summary>
    */
    [Fact]
    public void EnterAndSpaceSwitchATrueOrFalseSettingInPlace()
    {
        Start(user: "# Mine\n[editor]\ntab-size = 8\n");
        Open();
        Find("soft-wrap");
        Press("enter");
        Assert.Equal(SettingsEditor.UserTitle, Scope());
        Assert.Equal(("editor.soft-wrap", "• true (user)"), Selected());
        _loop.Until(() => _settings.GetValue(EditorSettings.SoftWrap));
        Assert.Equal("# Mine\n[editor]\ntab-size = 8\nsoft-wrap = true\n", UserFile());
        Assert.Equal(("editor.soft-wrap", "• true (user)"), Selected());

        Press("enter");
        Assert.Equal(("editor.soft-wrap", "false"), Selected());
        _loop.Until(() => !_settings.GetValue(EditorSettings.SoftWrap));
        Assert.Equal("# Mine\n[editor]\ntab-size = 8\n", UserFile());

        Press("space");
        Assert.Equal("soft-wrap ", Dialog().Field!.Text);
        Clear();
        Assert.Equal(("editor.auto-close-brackets", "true"), Selected());
        Press("space");
        Assert.Equal(("editor.auto-close-brackets", "• false (user)"), Selected());
        _loop.Until(() => !_settings.GetValue(EditorSettings.AutoCloseBrackets));
        Assert.Equal("# Mine\n[editor]\ntab-size = 8\nauto-close-brackets = false\n", UserFile());
    }

    /**
    * <summary>
    * A setting with a fixed set of values is picked from a list of them, the value it has
    * selected and the default marked; the settings list opens again where it was, with the
    * value chosen. Escape leaves the setting as it was.
    * </summary>
    */
    [Fact]
    public void AValueIsPickedFromTheValuesASettingAllows()
    {
        Start();
        Open();
        Find("line-numbers");
        Press("enter");
        Assert.Equal("editor.line-numbers", Dialog().Title);
        Assert.Equal(["absolute  default", "relative", "off"], Dialog().Items.Select(item => item.Text.Text.TrimEnd()));
        Assert.Equal("absolute  default", Dialog().Items.Single(item => item.IsSelected).Text.Text.TrimEnd());

        Press("down");
        Press("enter");
        Assert.Equal(SettingsEditor.UserTitle, Scope());
        Assert.Equal("line-numbers", Dialog().Field!.Text);
        Assert.Equal(("editor.line-numbers", "• relative (user)"), Selected());
        _loop.Until(() => _settings.GetValue(EditorSettings.LineNumbersSetting) == EditorSettings.RelativeNumbers);
        Assert.Equal("editor.line-numbers = \"relative\"\n", UserFile());

        Press("enter");
        Assert.Equal("relative", Dialog().Items.Single(item => item.IsSelected).Text.Text.TrimEnd());
        Press("escape");
        Assert.Equal(("editor.line-numbers", "• relative (user)"), Selected());
        Press("escape");
        Assert.Null(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * A number is typed in a field that starts with its value, checked by the setting as it
    * is typed, with what is wrong shown before anything is written; typing the default takes
    * the key out.
    * </summary>
    */
    [Fact]
    public void ANumberIsTypedAndCheckedAsItIsTyped()
    {
        Start(user: "[editor]\ntab-size = 8\n");
        Open();
        Find("tab-size");
        Press("enter");
        Assert.Equal("editor.tab-size", Dialog().Title);
        Assert.Equal("8", Dialog().Field!.Text);
        Assert.StartsWith("How many cells apart tab stops are", Lines()[0], StringComparison.Ordinal);

        Press("backspace");
        Type("40");
        Assert.Contains("It must be between 1 and 32 cells.", Lines());
        Press("enter");
        Assert.Equal("editor.tab-size", Dialog().Title);
        Press("backspace", "backspace");
        Type("x");
        Assert.Contains("It must be a whole number.", Lines());
        Assert.Equal("[editor]\ntab-size = 8\n", UserFile());

        Press("backspace");
        Type("4");
        Press("enter");
        Assert.Equal(("editor.tab-size", "4"), Selected());
        _loop.Until(() => _settings.GetValue(EditorSettings.TabSize) == 4);
        Assert.Equal("[editor]\n", UserFile());
    }

    /**
    * <summary>
    * Ctrl+R takes the selected setting out of the file, leaving the rest as it was; a setting
    * the file does not set is said to be so.
    * </summary>
    */
    [Fact]
    public void ResettingASettingTakesItOutOfTheFile()
    {
        Start(user: "[editor]\ntab-size = 8 # wide\nsoft-wrap = true\n");
        Open();
        Find("tab-size");
        Press("ctrl+r");
        Assert.Equal(("editor.tab-size", "4"), Selected());
        _loop.Until(() => _settings.GetValue(EditorSettings.TabSize) == 4);
        Assert.Equal("[editor]\nsoft-wrap = true\n", UserFile());

        Press("ctrl+r");
        _loop.Run(() => { });
        Assert.Equal("[editor]\nsoft-wrap = true\n", UserFile());
        Assert.Contains(_workbench.Current.StatusBar.Items, item => item.Text == "~/.config/termde/config.toml does not set editor.tab-size");
    }

    /**
    * <summary>
    * In a workspace the user trusts, Ctrl+W shows the workspace's settings, each with the
    * value in effect and where it comes from; a change goes to the workspace's file, made
    * with its folder, and a change back to the user's value takes it out again.
    * </summary>
    */
    [Fact]
    public void TheWorkspacesSettingsGoToItsFile()
    {
        _workspace.IsWorkspace = true;
        _workspace.IsTrusted = true;
        _context.SetValue(WorkspaceContextKeys.IsTrusted, true);
        Start(user: "[editor]\nsoft-wrap = true\n");
        Open();
        Press("ctrl+w");
        Assert.Equal($"{SettingsEditor.WorkspaceTitle} (~/project/.termde/settings.toml)", Dialog().Title);
        Assert.Equal(("editor.soft-wrap", "• true (user)"), Find("soft-wrap"));

        Press("enter");
        Assert.Equal(("editor.soft-wrap", "false (workspace)"), Selected());
        _loop.Until(() => !_settings.GetValue(EditorSettings.SoftWrap));
        Assert.Equal("editor.soft-wrap = false\n", File.ReadAllText(_files.WorkspaceFile));
        Assert.Equal("[editor]\nsoft-wrap = true\n", UserFile());

        Press("ctrl+w");
        Assert.Equal(SettingsEditor.UserTitle, Scope());
        Assert.Equal("soft-wrap", Dialog().Field!.Text);
        Assert.Equal(("editor.soft-wrap", "• true (user)"), Selected());
        Assert.Contains("In effect: false, from the workspace's settings", PreviewText());

        Press("ctrl+w");
        Press("enter");
        Assert.Equal(("editor.soft-wrap", "• true (user)"), Selected());
        _loop.Until(() => _settings.GetValue(EditorSettings.SoftWrap));
        Assert.Equal(string.Empty, File.ReadAllText(_files.WorkspaceFile));
    }

    /**
    * <summary>
    * Without a workspace the user trusts, Ctrl+W does nothing and the workspace's settings
    * cannot be opened; when the user stops trusting the workspace, its settings give way to
    * the user's.
    * </summary>
    */
    [Fact]
    public void TheWorkspacesSettingsNeedATrustedWorkspace()
    {
        Start();
        Open();
        Press("ctrl+w");
        Assert.Equal(SettingsEditor.UserTitle, Scope());
        Press("escape");
        Assert.False(_dispatcher.IsEnabled(SettingsEditor.OpenWorkspaceId));

        _workspace.IsWorkspace = true;
        _workspace.IsTrusted = true;
        _context.SetValue(WorkspaceContextKeys.IsTrusted, true);
        _loop.Run(() => _ = _dispatcher.ExecuteAsync(SettingsEditor.OpenWorkspaceId, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(SettingsEditor.WorkspaceTitle, Scope());

        _workspace.IsTrusted = false;
        _context.SetValue(WorkspaceContextKeys.IsTrusted, false);
        _loop.Run(() => _events.Publish(new WorkspaceTrustChanged(false)));
        Assert.Equal(SettingsEditor.UserTitle, Scope());
    }

    /**
    * <summary>
    * The list follows the files: a value changed by hand shows when the file is read again.
    * </summary>
    */
    [Fact]
    public void TheListFollowsAFileChangedByHand()
    {
        Start();
        Open();
        Find("scroll-off");
        Assert.Equal(("editor.scroll-off", "5"), Selected());
        WriteUserFile("editor.scroll-off = 9\n");
        _configuration.Reload();
        _loop.Until(() => Selected() == ("editor.scroll-off", "• 9 (user)"));
    }

    /**
    * <summary>
    * A file that is not valid TOML is never written over: changing a setting says where it
    * goes wrong, and offers to open it.
    * </summary>
    */
    [Fact]
    public void AFileThatIsNotValidTomlIsOfferedToBeOpened()
    {
        Start(user: "[editor\ntab-size = 8\n");
        Open();
        Find("soft-wrap");
        Press("enter");
        Assert.Equal("Settings File Not Valid", Dialog().Title);
        Assert.StartsWith("~/.config/termde/config.toml is not valid TOML, so termde will not change it", string.Join(" ", Lines()), StringComparison.Ordinal);
        Assert.Contains("At line 1, column 8: Unexpected token found", string.Join(" ", Lines()), StringComparison.Ordinal);
        Assert.Equal(["[ Open the File ]", "[ Cancel ]"], Dialog().Buttons.Select(button => button.Text));

        Press("enter");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal([_files.UserFile], _opener.Opened);
        Assert.Equal("[editor\ntab-size = 8\n", UserFile());
    }

    /**
    * <summary>
    * Ctrl+O closes the list and opens the file of the settings shown.
    * </summary>
    */
    [Fact]
    public void CtrlOOpensTheSettingsFile()
    {
        Start();
        Open();
        Press("ctrl+o");
        Assert.Null(_workbench.Current.Dialog);
        Assert.Equal([_files.UserFile], _opener.Opened);
    }

    /**
    * <summary>
    * Beside the list, the selected setting is described: its description, its default, the
    * user's value, the values it allows, and the keys that change it, from the first. The
    * list takes more of the width than the preview, for a whole key with its value.
    * </summary>
    */
    [Fact]
    public void TheSelectedSettingIsDescribedBesideTheList()
    {
        Start(user: "editor.cursor-style = \"block\"\n");
        Open();
        Assert.StartsWith("editor.auto-close-brackets Whether typing", PreviewText(), StringComparison.Ordinal);
        Assert.EndsWith("enter or space switches it; ctrl+r resets it; ctrl+o opens the file.", PreviewText(), StringComparison.Ordinal);
        Find("cursor-style");
        string preview = PreviewText();
        Assert.StartsWith("editor.cursor-style The text cursor's shape: bar, block, or underline.", preview, StringComparison.Ordinal);
        Assert.Contains("Default: bar User: block Values", preview, StringComparison.Ordinal);
        Assert.Contains("Values: bar, block, or underline", preview, StringComparison.Ordinal);
        Assert.EndsWith("enter or space changes it; ctrl+r resets it; ctrl+o opens the file.", preview, StringComparison.Ordinal);

        Find("cursor-blink");
        Assert.Contains("Values: true or false", PreviewText(), StringComparison.Ordinal);
        Assert.EndsWith("enter or space switches it; ctrl+r resets it; ctrl+o opens the file.", PreviewText(), StringComparison.Ordinal);
        Assert.Equal(("files.fallback-encoding", "windows-1252"), Find("fallback-encoding"));
        Assert.Equal(29, Assert.IsType<DialogPreviewView>(Dialog().Preview).Bounds.Width);
    }

    /**
    * <summary>
    * Writes the files given, and loads them.
    * </summary>
    * <param name="user">The user's file; none when null.</param>
    */
    private void Start(string? user = null)
    {
        if (user is not null)
        {
            WriteUserFile(user);
        }

        _configuration.SetWorkspaceFileApplies(_workspace.IsTrusted);
        _configuration.Load();
    }

    /**
    * <summary>
    * Writes the user's file, and its folder.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void WriteUserFile(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_files.UserFile)!);
        File.WriteAllText(_files.UserFile, text);
    }

    /**
    * <summary>
    * The user's file's text.
    * </summary>
    * <returns>The text.</returns>
    */
    private string UserFile()
    {
        return File.ReadAllText(_files.UserFile);
    }

    /**
    * <summary>
    * Opens the user's settings, as Edit > Settings does.
    * </summary>
    */
    private void Open()
    {
        _loop.Run(() => _ = _dispatcher.ExecuteAsync(SettingsEditor.OpenId, cancellationToken: TestContext.Current.CancellationToken));
        Assert.NotNull(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * Presses keys, one at a time, each on the loop.
    * </summary>
    * <param name="keys">The keys, such as "enter".</param>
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
    * Types text into the open dialog's field.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void Type(string text)
    {
        _loop.Run(() => _events.Publish(new TextPasted(text)));
    }

    /**
    * <summary>
    * Empties the open list's field.
    * </summary>
    */
    private void Clear()
    {
        while (Dialog().Field is { IsPlaceholder: false, Text.Length: > 0 })
        {
            Press("backspace");
        }
    }

    /**
    * <summary>
    * Finds a setting in the open list: empties its field, types the text, and returns the
    * setting selected.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The key and value of the setting selected.</returns>
    */
    private (string Key, string Value) Find(string text)
    {
        Clear();
        Type(text);
        return Selected();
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
    * The open dialog's title, before the file in parentheses: which settings it shows.
    * </summary>
    * <returns>The title.</returns>
    */
    private string Scope()
    {
        string title = Dialog().Title;
        int file = title.IndexOf(" (", StringComparison.Ordinal);
        return file < 0 ? title : title[..file];
    }

    /**
    * <summary>
    * The open dialog's lines of text.
    * </summary>
    * <returns>The lines.</returns>
    */
    private string[] Lines()
    {
        return [.. Dialog().Lines.Select(line => line.Text.Text.Trim())];
    }

    /**
    * <summary>
    * The keys of the settings the open list shows.
    * </summary>
    * <returns>The keys.</returns>
    */
    private string[] Keys()
    {
        return [.. Dialog().Items.Select(item => item.Text.Text.Split(' ')[0])];
    }

    /**
    * <summary>
    * How many settings the open list has, read by paging to its end, where it leaves the
    * selection.
    * </summary>
    * <returns>The count.</returns>
    */
    private int ItemCount()
    {
        HashSet<string> keys = [];
        string? last = null;
        while (Selected().Key != last)
        {
            last = Selected().Key;
            keys.UnionWith(Keys());
            Press("pagedown");
        }

        return keys.Count;
    }

    /**
    * <summary>
    * The selected setting's key, and the value at the right of its row.
    * </summary>
    * <returns>The key and value.</returns>
    */
    private (string Key, string Value) Selected()
    {
        DialogItemView item = Dialog().Items.Single(row => row.IsSelected);
        string value = string.Concat(item.Text.Spans.Where(span => span.Style == StyleTokens.Keys).Select(span => span.Text)).Trim();
        return (item.Text.Text.Split(' ')[0], value);
    }

    /**
    * <summary>
    * The selected setting's description beside the list, its lines joined by spaces.
    * </summary>
    * <returns>The text.</returns>
    */
    private string PreviewText()
    {
        _loop.Run(() => { });
        return string.Join(" ", Assert.IsType<DialogPreviewView>(Dialog().Preview).Lines.Select(line => line.Text).Where(line => line.Length > 0));
    }

    /**
    * <summary>
    * A workspace whose folder, and whether it is open and trusted, the test sets.
    * </summary>
    */
    private sealed class FakeWorkspace : IWorkspace
    {
        /** <inheritdoc/> */
        public string Folder { get; set; } = string.Empty;

        /** <inheritdoc/> */
        public bool IsWorkspace { get; set; }

        /** <inheritdoc/> */
        public string Name => "project";

        /** <inheritdoc/> */
        public IReadOnlyList<WorkspaceFolder> Folders => [new WorkspaceFolder(Folder, Name)];

        /** <inheritdoc/> */
        public bool IsTrusted { get; set; }
    }

    /**
    * <summary>
    * Records the files opened.
    * </summary>
    */
    private sealed class FakeOpener : IFileOpener
    {
        /** <summary>The files opened, in order.</summary> */
        public List<string> Opened { get; } = [];

        /** <inheritdoc/> */
        public bool OpenFile(string path, EditorPlacement placement = EditorPlacement.OwnTab)
        {
            Opened.Add(path);
            return true;
        }
    }
}
