/**
* ColorschemeServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the colorscheme in use: what the settings name is shown from the start,
* files changed on disk show at once, one with a mistake keeps the colors, and the picker shows
* each scheme and writes the one chosen.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Termde.Core.Commands;
using Termde.Core.Context;
using Termde.Core.Configuration;
using Termde.Core.Events;
using Termde.Core.Explorer;
using Termde.Core.Keymaps;
using Termde.Core.Notifications;
using Termde.Core.Syntax;
using Termde.Core.Themes;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Input;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Themes;

/**
* <summary>
* Tests for <see cref="ColorschemeService"/> and <see cref="ColorschemePicker"/>, on real
* files in a temporary folder, in a workbench 100 by 30 cells.
* </summary>
*/
public sealed class ColorschemeServiceTests : IDisposable
{
    /** <summary>A scheme whose editor is red.</summary> */
    private const string Red = "[ui]\n\"editor\" = { bg = \"red\" }\n";

    /** <summary>A scheme whose editor is blue.</summary> */
    private const string Blue = "[meta]\nname = \"Ocean\"\n[ui]\n\"editor\" = { bg = \"blue\" }\n";

    /** <summary>The temporary folder, standing in for the home folder.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-colorscheme-").FullName;

    /** <summary>The loop, and the context the commands' awaits come back to.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>The settings.</summary> */
    private readonly Settings _settings = new();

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

    /** <summary>Reads the configuration files.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Writes them.</summary> */
    private readonly ConfigurationWriter _writer;

    /** <summary>Finds the schemes.</summary> */
    private readonly ColorschemeCatalog _catalog;

    /** <summary>The themes.</summary> */
    private readonly ThemeService _themes;

    /** <summary>The commands.</summary> */
    private readonly CommandRegistry _registry = new();

    /** <summary>The service under test; made by <see cref="Start"/>.</summary> */
    private ColorschemeService? _service;

    /**
    * <summary>
    * Creates the services around the one tested; each test writes its files and starts.
    * </summary>
    */
    public ColorschemeServiceTests()
    {
        string config = Path.Combine(_home, ".config", "termde");
        _files = ConfigurationFiles.Locate(null, config, Directory.CreateDirectory(Path.Combine(_home, "project")).FullName, _home, _home);
        FakeTimeProvider time = new();
        ContextKeys context = new(_events);
        _notifications = new NotificationService(_events, time, NullLogger<NotificationService>.Instance);
        Keymap keymap = new(_registry, _events, NullLogger<Keymap>.Instance);
        _dispatcher = new CommandDispatcher(_registry, context, _notifications, _events, NullLogger<CommandDispatcher>.Instance);
        _keys = new KeyInput(keymap, _dispatcher, context, _events, _settings, NullLogger<KeyInput>.Instance);
        _themes = new ThemeService([new WorkbenchThemeTokens(), new ExplorerThemeTokens(), new SyntaxThemeTokens(), new VersionControlThemeTokens()], _events);
        _workbench = new Workbench(_loop, _events, context, _notifications, keymap, _registry, _dispatcher, _themes, _settings, _files, time);
        foreach (SettingDefinition setting in new WorkbenchSettings().GetSettings())
        {
            _settings.Register(setting);
        }

        _configuration = new ConfigurationService(_files, _settings, keymap, _notifications, _events, _loop, TimeProvider.System, NullLogger<ConfigurationService>.Instance);
        _writer = new ConfigurationWriter(_configuration, NullLogger<ConfigurationWriter>.Instance);
        _catalog = new ColorschemeCatalog(config, _files, _themes);
        DialogCommands dialogs = new(_workbench);
        foreach (CommandDefinition command in dialogs.GetCommands())
        {
            _registry.Register(command);
        }

        keymap.SetLayer(KeymapLayer.Default, [.. dialogs.GetKeyBindings()]);
        _workbench.SetWindowSize(100, 30);
    }

    /** <summary>The background the editor is drawn on.</summary> */
    private ThemeColor? Background => _themes.Current.Resolve(StyleTokens.Editor).Background;

    /** <inheritdoc/> */
    public void Dispose()
    {
        _service?.Dispose();
        _writer.Dispose();
        _configuration.Dispose();
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * The scheme the settings name is in use once loaded, and another one as soon as they
    * name it; the default is the default theme itself.
    * </summary>
    */
    [Fact]
    public void TheSettingNamesTheScheme()
    {
        WriteScheme("red", Red);
        WriteScheme("ocean", Blue);
        Configure("red");
        Start();
        Assert.Equal(ThemeColor.Red, Background);
        Assert.Equal("red", _themes.Current.Name);

        Configure("ocean");
        _configuration.Reload();
        _loop.Until(() => Background == ThemeColor.Blue);

        Configure("default");
        _configuration.Reload();
        _loop.Until(() => ReferenceEquals(_themes.Current, _themes.Default));
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * A change to the scheme's file, or to one it extends, shows without a restart, in the
    * workbench's snapshot; saving the same text again changes nothing.
    * </summary>
    */
    [Fact]
    public void ChangedFilesShowAtOnce()
    {
        WriteScheme("base", Red);
        WriteScheme("mine", "[meta]\nextends = \"base\"\n");
        Configure("mine");
        Start(watch: true);
        Assert.Equal(ThemeColor.Red, Background);

        WriteScheme("base", Red.Replace("red", "green", StringComparison.Ordinal));
        _loop.Until(() => Background == ThemeColor.Green);
        _loop.Until(() => ReferenceEquals(_workbench.Current.Theme, _themes.Current));

        WriteScheme("mine", "[ui]\n\"editor\" = { bg = \"yellow\" }\n");
        _loop.Until(() => Background == ThemeColor.Yellow);
        Assert.Empty(_notifications.Recent);
    }

    /**
    * <summary>
    * A scheme named before its file is there is reported, with the default theme in its
    * place, and is used as soon as it is written, its folder too.
    * </summary>
    */
    [Fact]
    public void ASchemeWrittenLaterIsUsedThen()
    {
        Configure("later");
        Start(watch: true);
        Assert.Same(_themes.Default, _themes.Current);
        Assert.Equal(
            [
                "The terminal's own colors are used in place of the colorscheme later until that is fixed.",
                "workbench.colorscheme: There is no colorscheme \"later\": it is not bundled, and ~/.config/termde/colorschemes has no later.toml.",
            ],
            _notifications.Recent.Select(notification => notification.Message).Order(StringComparer.Ordinal));

        WriteScheme("later", Red);
        _loop.Until(() => Background == ThemeColor.Red);
    }

    /**
    * <summary>
    * A file saved with a mistake that keeps it from being read leaves the colors as they
    * were, with the mistake's line; a smaller one leaves out only what is wrong.
    * </summary>
    */
    [Fact]
    public void ABrokenFileKeepsTheColors()
    {
        WriteScheme("red", Red);
        Configure("red");
        Start(watch: true);

        WriteScheme("red", Red + "[ui\n");
        _loop.Until(() => _notifications.Recent.Count >= 2);
        Assert.Equal(ThemeColor.Red, Background);
        Assert.Contains(_notifications.Recent, notification => notification.Message.StartsWith("~/.config/termde/colorschemes/red.toml line 3", StringComparison.Ordinal));
        Assert.Contains(_notifications.Recent, notification => notification.Message == "The colorscheme red stays as it was until that is fixed.");
        Assert.False(_service!.Scheme!.IsUsable);

        WriteScheme("red", "[ui]\n\"editor\" = { bg = \"blue\", fg = \"bleu\" }\n");
        _loop.Until(() => Background == ThemeColor.Blue);
        Assert.Contains(_notifications.Recent, notification => notification.Message == "~/.config/termde/colorschemes/red.toml line 2: \"bleu\" is not a color; did you mean \"blue\"? It was ignored.");
    }

    /**
    * <summary>
    * A terminal without colors keeps the default theme, which marks selections without them,
    * and the picker says so.
    * </summary>
    */
    [Fact]
    public void WithoutColorsTheDefaultThemeStays()
    {
        Configure("default-dark");
        Start(showsColors: false);
        Assert.Same(_themes.Default, _themes.Current);

        Run();
        _loop.Until(() => _notifications.Recent.Count == 1);
        Assert.Null(_workbench.Current.Dialog);
        Assert.Contains("shows no colors", _notifications.Recent[0].Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The picker opens on the scheme in use and shows each one selected; when nothing
    * matches, and after Escape, the one in use shows, and nothing is written.
    * </summary>
    */
    [Fact]
    public void ThePickerShowsEachSchemeSelected()
    {
        WriteScheme("ocean", Blue);
        WriteScheme("red", Red);
        Configure("red");
        Start();
        string before = File.ReadAllText(_files.UserFile);
        Open();

        Assert.Equal(
            [
                "default  the terminal's own colors", "Default Dark  bundled", "Default Light  bundled", "High Contrast  bundled",
                "Ocean  ~/.config/termde/colorschemes/ocean.toml", "red  ~/.config/termde/colorschemes/red.toml, current",
            ],
            Dialog().Items.Select(item => item.Text.Text.TrimEnd()));
        Assert.StartsWith("red ", Selected(), StringComparison.Ordinal);

        Press("up");
        Assert.Equal(ThemeColor.Blue, Background);
        Press("up");
        Assert.Equal("high-contrast", _themes.Current.Name);
        Type("zzz");
        Assert.Equal(ThemeColor.Red, Background);

        Press("escape");
        _loop.Until(() => _workbench.Current.Dialog is null);
        Assert.Equal(ThemeColor.Red, Background);
        Assert.Equal(before, File.ReadAllText(_files.UserFile));
    }

    /**
    * <summary>
    * Enter writes the scheme in the user's file and uses it, without the old one showing
    * between; the default takes the setting out of the file.
    * </summary>
    */
    [Fact]
    public void EnterWritesTheSchemeChosen()
    {
        WriteScheme("ocean", Blue);
        WriteScheme("red", Red);
        Configure("red");
        Start();
        Open();
        Type("ocean");
        Assert.Equal(ThemeColor.Blue, Background);
        List<ThemeColor?> shown = [];
        using IDisposable subscription = _events.Subscribe<ThemeChanged>(change => shown.Add(change.Theme.Resolve(StyleTokens.Editor).Background));

        Press("enter");
        _loop.Until(() => _settings.GetValue(WorkbenchSettings.ColorschemeSetting) == "ocean" && _workbench.Current.Dialog is null);
        _loop.Run(() => { });
        Assert.Equal("[workbench]\ncolorscheme = \"ocean\"\n", File.ReadAllText(_files.UserFile));
        Assert.Equal(ThemeColor.Blue, Background);
        Assert.DoesNotContain(ThemeColor.Red, shown.OfType<ThemeColor>());

        Open();
        Type("own colors");
        Press("enter");
        _loop.Until(() => ReferenceEquals(_themes.Current, _themes.Default) && _settings.GetValue(WorkbenchSettings.ColorschemeSetting) == "default");
        Assert.Equal("[workbench]\n", File.ReadAllText(_files.UserFile));
    }

    /**
    * <summary>
    * Where the workspace's settings name the scheme, the one chosen goes there, since the
    * user's would not show; and a file that is not valid TOML is left alone, with the reason,
    * and the scheme in use shown again.
    * </summary>
    */
    [Fact]
    public void TheSchemeGoesToTheFileThatSetsIt()
    {
        WriteScheme("red", Red);
        Configure("default-dark");
        Directory.CreateDirectory(Path.GetDirectoryName(_files.WorkspaceFile)!);
        File.WriteAllText(_files.WorkspaceFile, "workbench.colorscheme = \"default-light\"\n");
        _configuration.SetWorkspaceFileApplies(true);
        Start();
        Assert.Equal("default-light", _themes.Current.Name);

        Open();
        Type("red");
        Press("enter");
        _loop.Until(() => _settings.GetValue(WorkbenchSettings.ColorschemeSetting) == "red" && _workbench.Current.Dialog is null);
        Assert.Equal("workbench.colorscheme = \"red\"\n", File.ReadAllText(_files.WorkspaceFile));

        File.WriteAllText(_files.WorkspaceFile, "workbench.colorscheme = \"red\"\n[broken\n");
        Open();
        Type("dark");
        Press("enter");
        _loop.Until(() => _notifications.Recent.Any(notification => notification.Message.StartsWith("Cannot change workbench.colorscheme in ~/project/.termde/settings.toml: ", StringComparison.Ordinal)));
        _loop.Until(() => Background == ThemeColor.Red);
    }

    /**
    * <summary>
    * Writes a user's scheme, next to its file and renamed over it, as many editors save.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="text">Its text.</param>
    */
    private void WriteScheme(string name, string text)
    {
        string file = Path.Combine(_home, ".config", "termde", ColorschemeCatalog.FolderName, name + ColorschemeCatalog.Extension);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", text);
        File.Move(file + ".tmp", file, overwrite: true);
    }

    /**
    * <summary>
    * Names a scheme in the user's configuration file.
    * </summary>
    * <param name="name">The scheme.</param>
    */
    private void Configure(string name)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_files.UserFile)!);
        File.WriteAllText(_files.UserFile, $"[workbench]\ncolorscheme = \"{name}\"\n");
    }

    /**
    * <summary>
    * Loads the configuration files and the scheme, and registers the picker.
    * </summary>
    * <param name="watch">Whether to watch the scheme's files.</param>
    * <param name="showsColors">Whether the terminal shows colors.</param>
    */
    private void Start(bool watch = false, bool showsColors = true)
    {
        _service = new ColorschemeService(_catalog, _themes, _settings, new ColorSupport(showsColors), _notifications, _events, _loop, TimeProvider.System, NullLogger<ColorschemeService>.Instance);
        foreach (CommandDefinition command in new ColorschemePicker(_catalog, _service, _workbench, _settings, new SettingChanger(_settings, _writer, _configuration, _notifications), _notifications).GetCommands())
        {
            _registry.Register(command);
        }

        _configuration.Load();
        _service.Load();
        if (watch)
        {
            _service.StartWatching();
        }
    }

    /**
    * <summary>
    * Runs the picker's command.
    * </summary>
    */
    private void Run()
    {
        _loop.Run(() => _ = _dispatcher.ExecuteAsync(ColorschemePicker.ChooseId, cancellationToken: TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * Opens the picker.
    * </summary>
    */
    private void Open()
    {
        Run();
        _loop.Until(() => _workbench.Current.Dialog is not null);
    }

    /**
    * <summary>
    * Presses a key on the loop.
    * </summary>
    * <param name="key">The key, such as "enter".</param>
    */
    private void Press(string key)
    {
        _loop.Run(() => _keys.Press(KeyChord.Parse(key)));
    }

    /**
    * <summary>
    * Types text into the open list's filter.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void Type(string text)
    {
        _loop.Run(() => _events.Publish(new TextPasted(text)));
    }

    /**
    * <summary>
    * The open dialog.
    * </summary>
    * <returns>The dialog.</returns>
    */
    private DialogView Dialog()
    {
        return Assert.IsType<DialogView>(_workbench.Current.Dialog);
    }

    /**
    * <summary>
    * The row selected.
    * </summary>
    * <returns>Its text.</returns>
    */
    private string Selected()
    {
        return Dialog().Items.Single(item => item.IsSelected).Text.Text;
    }
}
