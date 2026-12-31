/**
* VimTestKit.cs
* Author: Eric Hooks, 2026
* Purpose: An editor in Vim mode for tests: a workbench with the engine, the preset's key
* bindings, and an editor, worked by keys written as Vim writes them, and read as text with
* its cursor marked, so a test is a line: text, keys, text.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Completion;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.Navigation;
using Termde.Core.Notifications;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Sdk.Commands;
using Termde.Sdk.Completion;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Input;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Text;
using Termde.Sdk.Navigation;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* A workbench 80 by 24 cells with Vim mode on, and an editor in it.
* </summary>
*/
internal sealed class VimTestKit : IDisposable
{
    /** <summary>The names of keys in Vim's notation that termde calls otherwise.</summary> */
    private static readonly Dictionary<string, string> KeyNames = new(StringComparer.Ordinal)
    {
        ["Esc"] = "escape",
        ["CR"] = "enter",
        ["BS"] = "backspace",
        ["Del"] = "delete",
        ["Tab"] = "tab",
        ["S-Tab"] = "shift+tab",
        ["Space"] = "space",
        ["lt"] = "<",
        ["bar"] = "|",
    };

    /** <summary>The folder the settings files are in.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-vim-").FullName;

    /** <summary>How many files were made.</summary> */
    private int _files;

    /** <summary>The settings set for the user.</summary> */
    private readonly Dictionary<string, object> _user = [];

    /** <summary>Reads the settings files.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Writes them.</summary> */
    private readonly ConfigurationWriter _writer;

    /** <summary>Closes the editors of closed files, and knows which file was used last.</summary> */
    private readonly EditorService _editorService;

    /** <summary>Completes what is typed.</summary> */
    private readonly CompletionService _completion;

    /** <summary>Fills the preset's bindings.</summary> */
    private readonly PresetLayer _preset;

    /** <summary>Finds a way around code, and changes it.</summary> */
    private readonly CodeNavigation _navigation;

    /** <summary>Shows notes on code.</summary> */
    private readonly CodeNotes _notes;

    /**
    * <summary>
    * Creates the workbench, with Vim mode on.
    * </summary>
    * <param name="isOn">Whether Vim mode is on.</param>
    * <param name="clipboard">The clipboard; null for one that keeps the text in memory.</param>
    * <param name="provider">What completes the files; null for nothing.</param>
    * <param name="navigator">What knows the files' code; null for nothing.</param>
    */
    public VimTestKit(bool isOn = true, IClipboard? clipboard = null, ICompletionProvider? provider = null, ICodeNavigator? navigator = null)
    {
        Clipboards = new Clipboards(clipboard ?? new InMemoryClipboard(), new InMemoryClipboard());
        Context = new ContextKeys(Events);
        foreach (SettingDefinition setting in new FileSettings().GetSettings()
            .Concat(new BufferSettings().GetSettings())
            .Concat(new EditorSettings().GetSettings())
            .Concat(new KeymapSettings().GetSettings())
            .Concat(new WorkbenchSettings().GetSettings())
            .Concat(new VimSettings().GetSettings()))
        {
            Settings.Register(setting);
        }

        FakeTimeProvider time = Time;
        CommandRegistry registry = Registry;
        KeyPlayer player = new(Loop);
        Notifications = new NotificationService(Events, time, NullLogger<NotificationService>.Instance);
        Keymap = new Keymap(registry, Events, NullLogger<Keymap>.Instance);
        Dispatcher = new CommandDispatcher(registry, Context, Notifications, Events, NullLogger<CommandDispatcher>.Instance);
        Keys = new KeyInput(Keymap, Dispatcher, Context, Events, Settings, NullLogger<KeyInput>.Instance, player);
        ConfigurationFiles files = ConfigurationFiles.Locate(null, Path.Combine(_home, "config"), _home, _home, _home);
        ThemeService themes = new([new WorkbenchThemeTokens()], Events);
        Workbench = new Workbench(Loop, Events, Context, Notifications, Keymap, registry, Dispatcher, themes, Settings, files, time);
        Buffers = new BufferManager(Settings, Notifications, Events, Loop, time, NullLogger<BufferManager>.Instance);
        _configuration = new ConfigurationService(files, Settings, Keymap, Notifications, Events, Loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance);
        _writer = new ConfigurationWriter(_configuration, NullLogger<ConfigurationWriter>.Instance);
        FileActions actions = new(Buffers, Workbench, Workbench, Notifications, files, Loop);
        _editorService = new EditorService(Buffers, Workbench, Notifications, actions);
        SettingChanger changer = new(Settings, _writer, _configuration, Notifications);
        ExSettingCommands commands = new(Workbench, Settings, changer, new ColorschemeCatalog(Path.Combine(_home, "config"), files, themes));
        ExFileCommands fileCommands = new(actions, Buffers, Workbench);
        Commands = new ExCommandTable([fileCommands, new ExQuitCommands(fileCommands, Buffers, Workbench, Events), commands], new ExIdeCommands(registry, Dispatcher, Context, Events, Workbench));
        _completion = new CompletionService(provider is null ? [] : [provider], Workbench, Context, player, Loop, time, NullLogger<CompletionService>.Instance);
        ICodeNavigator[] navigators = navigator is null ? [] : [navigator];
        PlaceHistory places = new(actions, Workbench);
        _navigation = new CodeNavigation(navigators, new WorkspaceEditor(Buffers, Workbench), places, Buffers, Workbench, Workbench, files, time, NullLogger<CodeNavigation>.Instance);
        _notes = new CodeNotes(navigators, Workbench, Context, player, NullLogger<CodeNotes>.Instance);
        Events.Subscribe<QuitRequested>(_ => Quits++);
        Engine = new VimEngine(Workbench, Settings, Context, Events, player, Clipboards, Notifications, actions, files, Commands);

        object[] contributors =
        [
            new EditorCommands(Workbench),
            new EditingCommands(Workbench),
            new TabCommands(Workbench),
            new VimCommands(Engine, Workbench, changer),
            new FindCommands(Workbench),
            new CodeCommands(_navigation, _notes, Workbench),
            new CompletionCommands(_completion, Workbench),
            new FileCommands(Workbench, actions, Workbench),
            new ClipboardCommands(Workbench, Clipboards),
            new LayoutCommands(Workbench),
            new MenuCommands(Workbench),
            new DialogCommands(Workbench),
        ];
        foreach (CommandDefinition command in contributors.OfType<ICommandContributor>().SelectMany(contributor => contributor.GetCommands()))
        {
            registry.Register(command);
        }

        Keymap.SetLayer(KeymapLayer.Default, [.. contributors.OfType<IKeyBindingContributor>().SelectMany(contributor => contributor.GetKeyBindings())]);
        _preset = new PresetLayer(contributors.OfType<IPresetKeyBindingContributor>(), Keymap, Settings, Events, NullLogger<PresetLayer>.Instance);
        _preset.Apply();
        Workbench.SetWindowSize(80, 24);
        SetOn(isOn);
    }

    /** <summary>The time, which only the test moves.</summary> */
    public FakeTimeProvider Time { get; } = new();

    /** <summary>The loop.</summary> */
    public TestEditorLoop Loop { get; } = new();

    /** <summary>The event bus.</summary> */
    public EventBus Events { get; } = new(NullLogger<EventBus>.Instance);

    /** <summary>The context keys.</summary> */
    public ContextKeys Context { get; }

    /** <summary>The settings.</summary> */
    public Settings Settings { get; } = new();

    /** <summary>The notifications.</summary> */
    public NotificationService Notifications { get; }

    /** <summary>The clipboard and the primary selection.</summary> */
    public Clipboards Clipboards { get; }

    /** <summary>The key bindings.</summary> */
    public Keymap Keymap { get; }

    /** <summary>Runs commands.</summary> */
    public CommandDispatcher Dispatcher { get; }

    /** <summary>The registered commands.</summary> */
    public CommandRegistry Registry { get; } = new();

    /** <summary>Presses keys.</summary> */
    public KeyInput Keys { get; }

    /** <summary>The workbench.</summary> */
    public Workbench Workbench { get; }

    /** <summary>The buffers.</summary> */
    public BufferManager Buffers { get; }

    /** <summary>The engine under test.</summary> */
    public VimEngine Engine { get; }

    /** <summary>How often termde was asked to quit.</summary> */
    public int Quits { get; private set; }

    /** <summary>The commands of the command line.</summary> */
    public ExCommandTable Commands { get; }

    /** <summary>The folder paths start from, which is the workspace's and the user's home.</summary> */
    public string Home => _home;

    /** <summary>The user's settings file.</summary> */
    public string SettingsFile => _configuration.GetFile(ConfigurationLayer.User);

    /** <summary>What the status bar's row shows, such as what can complete the command line; the one chosen in brackets.</summary> */
    public string Choices => string.Join(' ', Workbench.Current.StatusBar.Items.Where(item => item.Id == ChoiceBarLayout.ItemId).Select(item => item.Style == StyleTokens.StatusBarChoice ? $"[{item.Text}]" : item.Text));

    /** <summary>The editor shown.</summary> */
    public Editor Editor => Workbench.ActiveEditor!;

    /** <summary>The mode the status bar shows; empty for none.</summary> */
    public string ShownMode => Segment(Workbench.ModeSegmentId);

    /** <summary>What the status bar shows beside the mode, such as the register recorded in; empty for nothing.</summary> */
    public string Note => Segment(Workbench.InputNoteSegmentId);

    /** <summary>What the status bar shows of a command not complete; empty for none.</summary> */
    public string Pending => Segment(Workbench.PendingInputSegmentId);

    /** <summary>What the command line shows; empty for nothing.</summary> */
    public string CommandLine => string.Concat(Workbench.Current.CommandLine?.Spans.Select(span => span.Text) ?? []);

    /** <summary>The text marked as a search's matches in the rows shown, each run of it, from the top.</summary> */
    public IEnumerable<string> Marked => Styled(StyleTokens.EditorFindMatch);

    /** <summary>The text drawn as selected in the rows shown.</summary> */
    public IEnumerable<string> Selected => Styled(StyleTokens.EditorSelection);

    /**
    * <summary>
    * The editor's text with its cursor before the character marked by a bar; the selections
    * of a Visual mode as [ and ] around what they cover.
    * </summary>
    */
    public string Shown
    {
        get
        {
            string text = Editor.Text.GetText();
            return Editor.HasSelection
                ? Editor.CoveredSelections.Selections.Reverse().Aggregate(text, (marked, selection) => marked.Insert(selection.End, "]").Insert(selection.Start, "["))
                : text.Insert(Editor.Selections.Primary.Active, "|");
        }
    }

    /**
    * <summary>
    * Opens an editor of a new buffer.
    * </summary>
    * <param name="marked">Its text, a bar before the character the cursor is on, or none for the start.</param>
    * <returns>The editor.</returns>
    */
    public Editor Open(string marked)
    {
        int cursor = Math.Max(0, marked.IndexOf('|', StringComparison.Ordinal));

        // From a file, so the text it starts with is not a change to undo
        string path = Path.Combine(_home, $"{++_files}.txt");
        File.WriteAllText(path, marked.Replace("|", string.Empty, StringComparison.Ordinal));
        Editor editor = Workbench.ShowBuffer(Buffers.Open(path));
        editor.SetSelections(SelectionSet.Caret(cursor));
        return editor;
    }

    /**
    * <summary>
    * Presses keys.
    * </summary>
    * <param name="keys">The keys as Vim writes them: characters, and names such as &lt;Esc&gt; and &lt;C-v&gt;.</param>
    */
    public void Press(string keys)
    {
        for (int index = 0; index < keys.Length; index++)
        {
            string name = keys[index].ToString();
            if (keys[index] == '<')
            {
                int end = keys.IndexOf('>', index);
                string inner = keys[(index + 1)..end];
                name = inner.StartsWith("C-", StringComparison.Ordinal) ? "ctrl+" + inner[2..] : KeyNames.GetValueOrDefault(inner, inner);
                index = end;
            }
            else if (name == " ")
            {
                name = "space";
            }

            KeyChord chord = KeyChord.Parse(name);
            Loop.Run(() => Keys.Press(chord));

            // A command that throws is only reported, and would pass for one that does nothing
            Assert.DoesNotContain(Notifications.Recent, notification => notification.Message.Contains("(details are in the log)", StringComparison.Ordinal));
        }
    }

    /**
    * <summary>
    * Runs a command, as a menu does.
    * </summary>
    * <param name="id">The command.</param>
    */
    public void Run(string id)
    {
        Loop.Run(() => _ = Dispatcher.ExecuteAsync(id));
    }

    /**
    * <summary>
    * Uses the mouse on the editor's text.
    * </summary>
    * <param name="action">What is done.</param>
    * <param name="column">The text's column, from 0.</param>
    * <param name="row">The text's row, from 0.</param>
    */
    public void Mouse(MouseAction action, int column, int row)
    {
        CellRectangle content = Workbench.Current.Layout.Editor.Content;
        int gutter = ((EditorView)Workbench.Current.Editor.ActiveView!).GutterWidth;
        Loop.Run(() => Workbench.HandleMouse(new MouseEvent(action, MouseButton.Left, content.X + gutter + column, content.Y + row, KeyModifiers.None)));
    }

    /**
    * <summary>
    * Sets a setting for the user, as a changed settings file does.
    * </summary>
    * <typeparam name="T">The setting's type.</typeparam>
    * <param name="setting">The setting.</param>
    * <param name="value">Its value.</param>
    */
    public void Set<T>(Setting<T> setting, T value)
        where T : notnull
    {
        _user[setting.Key] = value;
        Loop.Run(() =>
        {
            Settings.SetLayer(ConfigurationLayer.User, _user);
            Events.Publish(new ConfigurationChanged([setting.Key]));
        });
    }

    /**
    * <summary>
    * Reads the settings from the user's file, as termde does when it starts, so what commands
    * write there applies. The file turns Vim mode on.
    * </summary>
    */
    public void ReadSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
        File.WriteAllText(SettingsFile, "keys.preset = \"vim\"\n");
        Loop.Run(_configuration.Load);
    }

    /**
    * <summary>
    * Turns Vim mode on or off by its setting.
    * </summary>
    * <param name="isOn">True for on.</param>
    */
    public void SetOn(bool isOn)
    {
        Set(KeymapSettings.Preset, isOn ? KeymapPresets.Vim : KeymapPresets.Standard);
    }

    /** <summary>
    * Runs a command, and waits until it is done.
    * </summary>
    * <param name="line">The command.</param>
    * <returns>What the command line says then.</returns>
    */
    public string Enter(string line)
    {
        Press(":" + line);

        // Typed keys wait until the command before is done
        Loop.Until(() => CommandLine == ":" + line);
        Task done = Task.CompletedTask;
        Loop.Run(() => done = Engine.AcceptLineAsync());
        Loop.Until(() => done.IsCompleted);
        return CommandLine;
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _preset.Dispose();
        Engine.Dispose();
        _completion.Dispose();
        _navigation.Dispose();
        _notes.Dispose();
        _editorService.Dispose();
        _writer.Dispose();
        _configuration.Dispose();
        Buffers.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * The text in the rows shown that has a style.
    * </summary>
    * <param name="style">The style's token.</param>
    * <returns>Each run of it, from the top.</returns>
    */
    private IEnumerable<string> Styled(string style)
    {
        return ((EditorView)Workbench.Current.Editor.ActiveView!).Rows.SelectMany(row => row.Text.Spans).Where(span => span.Style == style).Select(span => span.Text);
    }

    /**
    * <summary>
    * A status bar segment's text.
    * </summary>
    * <param name="id">The segment.</param>
    * <returns>The text; empty when it is not shown.</returns>
    */
    private string Segment(string id)
    {
        return Workbench.Current.StatusBar.Items.FirstOrDefault(item => item.Id == id)?.Text ?? string.Empty;
    }
}
