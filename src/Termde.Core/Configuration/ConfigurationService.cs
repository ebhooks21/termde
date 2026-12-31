/**
* ConfigurationService.cs
* Author: Eric Hooks, 2026
* Purpose: Loads the user's and the workspace's configuration files into the settings, the
* file associations, and the keymap, reports their problems as notifications, and reloads
* them when they change. The
* workspace's file applies only once the workspace service says so: in a workspace the user
* trusts. It also names each layer's file, and says whether it was valid TOML, for a settings
* editor.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.FileTypes;
using Termde.Core.LanguageServers;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;

namespace Termde.Core.Configuration;

/**
* <summary>
* Loads and reloads the configuration files. Each file sets its configuration layer's
* settings, for every file and for file types, its file associations, and its keymap layer's
* bindings. A file that is not valid TOML, or cannot be read,
* is not applied: what it applied last stays in effect. A file that does not exist sets
* nothing. Files are read on a background thread and applied on the editor's loop. The
* workspace's file is left out until <see cref="SetWorkspaceFileApplies"/> lets it in.
* </summary>
*/
public sealed partial class ConfigurationService : IDisposable
{
    /** <summary>How long the files must be quiet after a change before they are read, so a save that writes in steps is read once.</summary> */
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(150);

    /** <summary>The most notifications posted for one file at a time; the rest are counted.</summary> */
    private const int NotificationLimit = 10;

    /** <summary>Where notifications say they come from.</summary> */
    private const string NotificationSource = "Configuration";

    /** <summary>The index of the workspace's file in the states.</summary> */
    private const int WorkspaceIndex = 1;

    /** <summary>The files and how to name them.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>The settings the files set.</summary> */
    private readonly Settings _settings;

    /** <summary>The keymap the files' bindings go to.</summary> */
    private readonly IKeymap _keymap;

    /** <summary>Shows the problems to the user.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Announces changed settings.</summary> */
    private readonly IEventBus _events;

    /** <summary>Where reloaded files are applied.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Times the quiet period of the watcher.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<ConfigurationService> _logger;

    /** <summary>The user's file, then the workspace's.</summary> */
    private readonly FileState[] _states;

    /** <summary>Numbers the reads, so an older read applied late is ignored.</summary> */
    private long _readCount;

    /** <summary>Watches the files once <see cref="StartWatching"/> was called.</summary> */
    private FileChangeWatcher? _watcher;

    /** <summary>True once <see cref="Load"/> has run.</summary> */
    private bool _isLoaded;

    /** <summary>The file types, which take the files' associations and which they are checked against; null for none.</summary> */
    private readonly FileTypeRegistry? _fileTypes;

    /** <summary>The language servers, which the files change and add to; null for none.</summary> */
    private readonly LanguageServerRegistry? _languageServers;

    /**
    * <summary>
    * Creates the service; nothing is read until <see cref="Load"/>.
    * </summary>
    * <param name="files">The files.</param>
    * <param name="settings">The settings the files set.</param>
    * <param name="keymap">The keymap their bindings go to.</param>
    * <param name="notifications">Shows the problems.</param>
    * <param name="events">Announces changed settings.</param>
    * <param name="loop">Where reloaded files are applied.</param>
    * <param name="time">Times the watcher's quiet period.</param>
    * <param name="logger">The log.</param>
    * <param name="fileTypes">The file types, which take the files' associations; null to leave associations out.</param>
    * <param name="languageServers">The language servers, which the files change and add to; null to leave them out.</param>
    */
    public ConfigurationService(
        ConfigurationFiles files,
        Settings settings,
        IKeymap keymap,
        INotificationService notifications,
        IEventBus events,
        IEditorLoop loop,
        TimeProvider time,
        ILogger<ConfigurationService> logger,
        FileTypeRegistry? fileTypes = null,
        LanguageServerRegistry? languageServers = null)
    {
        _languageServers = languageServers;
        _fileTypes = fileTypes;
        _files = files;
        _settings = settings;
        _keymap = keymap;
        _notifications = notifications;
        _events = events;
        _loop = loop;
        _time = time;
        _logger = logger;
        _states =
        [
            new FileState(files.UserFile, files.Display(files.UserFile), ConfigurationLayer.User, KeymapLayer.User),
            new FileState(files.WorkspaceFile, files.Display(files.WorkspaceFile), ConfigurationLayer.Workspace, KeymapLayer.Workspace),
        ];
    }

    /** <summary>The files read, as messages name them: the user's, then the workspace's when it applies.</summary> */
    public IReadOnlyList<string> Locations => [.. _states.Where(Applies).Select(state => state.Location)];

    /** <summary>Whether the workspace's file applies: false until <see cref="SetWorkspaceFileApplies"/> says it does.</summary> */
    public bool WorkspaceFileApplies { get; private set; }

    /**
    * <summary>
    * The file that sets a configuration layer.
    * </summary>
    * <param name="layer">The user or workspace layer.</param>
    * <returns>The file, as a full path.</returns>
    * <exception cref="ArgumentException">The layer is the default layer, which no file sets.</exception>
    */
    public string GetFile(ConfigurationLayer layer)
    {
        return State(layer).Path;
    }

    /**
    * <summary>
    * The file that sets a configuration layer, as messages name it, such as
    * "~/.config/termde/config.toml".
    * </summary>
    * <param name="layer">The user or workspace layer.</param>
    * <returns>The name.</returns>
    * <exception cref="ArgumentException">The layer is the default layer, which no file sets.</exception>
    */
    public string GetLocation(ConfigurationLayer layer)
    {
        return State(layer).Location;
    }

    /**
    * <summary>
    * Whether a layer's file was valid TOML when it was last read, or did not exist; false
    * while it has a mistake that keeps it from applying, so a settings editor leaves it to be
    * fixed by hand. True before it was read, and for the workspace's file while it does not
    * apply. Read on the editor's loop.
    * </summary>
    * <param name="layer">The user or workspace layer.</param>
    * <returns>True unless it was read and is not valid TOML.</returns>
    * <exception cref="ArgumentException">The layer is the default layer, which no file sets.</exception>
    */
    public bool IsValidToml(ConfigurationLayer layer)
    {
        return State(layer).IsValidToml;
    }

    /**
    * <summary>
    * Reads and applies both files now. Called once at startup, before the editor's loop
    * runs, after the settings and commands are registered (so the files are checked against
    * them).
    * </summary>
    */
    public void Load()
    {
        _isLoaded = true;
        Apply(ReadAll());
    }

    /**
    * <summary>
    * Lets the workspace's file apply, or takes it away: the workspace service calls it when
    * a workspace opens that the user trusts, and when the user starts or stops trusting it.
    * Before <see cref="Load"/>, it only says whether Load reads the file. Afterwards, letting
    * it in reads and applies it now, and taking it away empties the workspace's layers, so
    * its settings and key bindings no longer apply; the settings that change are announced
    * as for a reload. Runs on the editor's loop (or at startup before it).
    * </summary>
    * <param name="applies">Whether the file applies.</param>
    */
    public void SetWorkspaceFileApplies(bool applies)
    {
        if (applies == WorkspaceFileApplies)
        {
            return;
        }

        WorkspaceFileApplies = applies;
        _states[WorkspaceIndex].Forget();
        if (!_isLoaded)
        {
            return;
        }

        if (applies)
        {
            Apply(ReadAll());
            return;
        }

        List<string> changed = [.. _settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object>())];
        if (_fileTypes?.SetAssociations(ConfigurationLayer.Workspace, []) == true)
        {
            changed.Add(ConfigurationReader.AssociationsKey);
        }

        if (_languageServers?.SetLayer(ConfigurationLayer.Workspace, []) == true)
        {
            changed.Add(ConfigurationReader.LanguageServersKey);
        }

        _keymap.SetLayer(KeymapLayer.Workspace, []);
        LogLeftOut(_states[WorkspaceIndex].Location);
        Announce(changed);
    }

    /**
    * <summary>
    * Starts watching the files; changes are read after <see cref="QuietPeriod"/> and applied
    * on the editor's loop.
    * </summary>
    */
    public void StartWatching()
    {
        _watcher ??= new FileChangeWatcher(_states.Select(state => state.Path), QuietPeriod, _time, Reload, _logger);
    }

    /**
    * <summary>
    * Reads both files on the calling thread and applies them on the editor's loop. The
    * watcher calls it after changes.
    * </summary>
    */
    public void Reload()
    {
        FileRead[] reads = ReadAll();
        _loop.Post(() => Apply(reads));
    }

    /**
    * <summary>
    * Lists the problems of both files: those found reading them, then those of their key
    * bindings (including notes, such as chords some terminals cannot send).
    * </summary>
    * <returns>The problems, the user's file first.</returns>
    */
    public IReadOnlyList<ConfigurationProblem> GetProblems()
    {
        IReadOnlyList<KeymapDiagnostic> diagnostics = _keymap.GetDiagnostics();
        List<ConfigurationProblem> problems = [];
        foreach (FileState state in _states.Where(Applies))
        {
            problems.AddRange(state.Problems);
            problems.AddRange(diagnostics
                .Where(diagnostic => diagnostic.Layer == state.KeymapLayer)
                .Select(diagnostic => new ConfigurationProblem(diagnostic.Severity, diagnostic.Origin ?? state.Location, diagnostic.Message)));
        }

        return problems;
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    /**
    * <summary>
    * Reads both files.
    * </summary>
    * <returns>What was read, in the order of the states.</returns>
    */
    private FileRead[] ReadAll()
    {
        long number = Interlocked.Increment(ref _readCount);
        return [.. _states.Select(state => ReadFile(state.Path, number))];
    }

    /**
    * <summary>
    * Reads one file.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="number">The number of this read.</param>
    * <returns>Its text, null text when it does not exist, or why it cannot be read.</returns>
    */
    private static FileRead ReadFile(string path, long number)
    {
        try
        {
            return new FileRead(number, File.Exists(path) ? File.ReadAllText(path) : null, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new FileRead(number, null, exception.Message);
        }
    }

    /**
    * <summary>
    * Applies what was read: each file that changed sets its layers and reports its problems,
    * and changed settings are announced. Runs on the editor's loop (or at startup before it).
    * </summary>
    * <param name="reads">What was read, in the order of the states.</param>
    */
    private void Apply(FileRead[] reads)
    {
        List<string> changed = [];
        for (int index = 0; index < _states.Length; index++)
        {
            FileState state = _states[index];
            FileRead read = reads[index];
            if (!Applies(state) || read.Number < state.ReadNumber || (state.ReadNumber > 0 && read.Text == state.Text && read.Error == state.Error))
            {
                continue;
            }

            bool isReload = state.ReadNumber > 0;
            state.ReadNumber = read.Number;
            state.Text = read.Text;
            state.Error = read.Error;
            changed.AddRange(ApplyFile(state, read, isReload));
        }

        Announce(changed);
    }

    /**
    * <summary>
    * Logs and publishes the settings whose values changed, if any.
    * </summary>
    * <param name="changed">Their keys, perhaps more than once each.</param>
    */
    private void Announce(List<string> changed)
    {
        if (changed.Count > 0)
        {
            string[] keys = [.. changed.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            if (_logger.IsEnabled(LogLevel.Information))
            {
                string list = string.Join(", ", keys);
                LogSettingsChanged(keys.Length, list);
            }

            _events.Publish(new ConfigurationChanged(keys));
        }
    }

    /**
    * <summary>
    * Applies one file that changed.
    * </summary>
    * <param name="state">The file's state, already updated with the read.</param>
    * <param name="read">What was read.</param>
    * <param name="isReload">True after the first time the file was read.</param>
    * <returns>The keys of the settings whose values changed.</returns>
    */
    private IReadOnlyList<string> ApplyFile(FileState state, FileRead read, bool isReload)
    {
        List<ConfigurationProblem> problems = [];
        IReadOnlyList<string> changed = [];
        if (read.Error is not null)
        {
            problems.Add(new ConfigurationProblem(NotificationSeverity.Error, state.Location, $"The file cannot be read: {read.Error} {Kept(state)}"));
        }
        else
        {
            ConfigurationFileContents contents = read.Text is null ? ConfigurationFileContents.Empty : ConfigurationReader.Read(read.Text, state.Location, _settings, _fileTypes);
            problems.AddRange(contents.Problems);
            state.IsValidToml = contents.IsValid;
            if (contents.IsValid)
            {
                changed = _settings.SetLayer(state.Layer, contents.Values, contents.FileTypeValues);
                if (_fileTypes?.SetAssociations(state.Layer, contents.Associations) == true)
                {
                    changed = [.. changed, ConfigurationReader.AssociationsKey];
                }

                if (_languageServers?.SetLayer(state.Layer, contents.LanguageServers) == true)
                {
                    changed = [.. changed, ConfigurationReader.LanguageServersKey];
                }

                problems.AddRange((_languageServers?.GetIncomplete(state.Layer) ?? []).Select(server => new ConfigurationProblem(
                    NotificationSeverity.Warning,
                    server.Origin,
                    $"termde knows no language server {server.Id}, or its extension is turned off. To add one, give it a command and languages.")));

                _keymap.SetLayer(state.KeymapLayer, contents.Bindings);
                state.HasApplied = true;
                LogApplied(isReload ? "Reloaded" : "Read", state.Location, read.Text is not null, contents.Values.Count, contents.Bindings.Count, contents.Problems.Count);
            }
            else
            {
                problems.Add(new ConfigurationProblem(NotificationSeverity.Warning, state.Location, $"The file is not valid TOML, so none of it was applied. {Kept(state)}"));
            }
        }

        state.Problems = problems;
        IEnumerable<ConfigurationProblem> bindingProblems = _keymap.GetDiagnostics()
            .Where(diagnostic => diagnostic.Layer == state.KeymapLayer && diagnostic.Severity != NotificationSeverity.Information)
            .Select(diagnostic => new ConfigurationProblem(diagnostic.Severity, diagnostic.Origin ?? state.Location, diagnostic.Message));
        Notify(state, [.. problems.Where(problem => problem.Severity != NotificationSeverity.Information), .. bindingProblems]);
        return changed;
    }

    /**
    * <summary>
    * The state of the file that sets a layer.
    * </summary>
    * <param name="layer">The user or workspace layer.</param>
    * <returns>Its state.</returns>
    * <exception cref="ArgumentException">The layer is the default layer, which no file sets.</exception>
    */
    private FileState State(ConfigurationLayer layer)
    {
        return _states.FirstOrDefault(state => state.Layer == layer) ?? throw new ArgumentException("Only the user and workspace layers have files.", nameof(layer));
    }

    /**
    * <summary>
    * Whether a file applies: the user's always, the workspace's when it was let in.
    * </summary>
    * <param name="state">The file.</param>
    * <returns>True when it does.</returns>
    */
    private bool Applies(FileState state)
    {
        return state.Layer != ConfigurationLayer.Workspace || WorkspaceFileApplies;
    }

    /**
    * <summary>
    * Describes what stays in effect when a file cannot be applied.
    * </summary>
    * <param name="state">The file's state.</param>
    * <returns>The sentence.</returns>
    */
    private static string Kept(FileState state)
    {
        return state.HasApplied
            ? "Its last version that could be applied stays in effect until it is fixed."
            : "It is ignored until it is fixed.";
    }

    /**
    * <summary>
    * Posts a file's problems as notifications, at most <see cref="NotificationLimit"/>.
    * </summary>
    * <param name="state">The file.</param>
    * <param name="problems">Its problems.</param>
    */
    private void Notify(FileState state, IReadOnlyList<ConfigurationProblem> problems)
    {
        foreach (ConfigurationProblem problem in problems.Take(NotificationLimit))
        {
            _notifications.Post(problem.Severity, $"{problem.Location}: {problem.Message}", NotificationSource);
        }

        if (problems.Count > NotificationLimit)
        {
            NotificationSeverity worst = problems.Skip(NotificationLimit).Max(problem => problem.Severity);
            _notifications.Post(worst, $"{state.Location} has {problems.Count - NotificationLimit} more problems: run termde --check-config to see them all.", NotificationSource);
        }
    }

    /**
    * <summary>Logs an applied file.</summary>
    * <param name="action">"Read" or "Reloaded".</param>
    * <param name="location">The file.</param>
    * <param name="exists">Whether it exists.</param>
    * <param name="settings">The settings it sets.</param>
    * <param name="bindings">The key bindings it adds.</param>
    * <param name="problems">The problems found.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{Action} {Location} (exists: {Exists}): {Settings} settings, {Bindings} key bindings, {Problems} problems")]
    private partial void LogApplied(string action, string location, bool exists, int settings, int bindings, int problems);

    /**
    * <summary>Logs the workspace's file taken away.</summary>
    * <param name="location">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{Location} no longer applies")]
    private partial void LogLeftOut(string location);

    /**
    * <summary>Logs changed settings.</summary>
    * <param name="count">How many.</param>
    * <param name="keys">Their keys.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} settings changed: {Keys}")]
    private partial void LogSettingsChanged(int count, string keys);

    /**
    * <summary>
    * What one read of a file found.
    * </summary>
    * <param name="Number">The number of the read.</param>
    * <param name="Text">The text, or null when the file does not exist or cannot be read.</param>
    * <param name="Error">Why it cannot be read, or null.</param>
    */
    private sealed record FileRead(long Number, string? Text, string? Error);

    /**
    * <summary>
    * What is known about one file. Changed only where files are applied.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="location">How messages name it.</param>
    * <param name="layer">The configuration layer it sets.</param>
    * <param name="keymapLayer">The keymap layer its bindings go to.</param>
    */
    private sealed class FileState(string path, string location, ConfigurationLayer layer, KeymapLayer keymapLayer)
    {
        /** <summary>The file.</summary> */
        public string Path { get; } = path;

        /** <summary>How messages name it.</summary> */
        public string Location { get; } = location;

        /** <summary>The configuration layer it sets.</summary> */
        public ConfigurationLayer Layer { get; } = layer;

        /** <summary>The keymap layer its bindings go to.</summary> */
        public KeymapLayer KeymapLayer { get; } = keymapLayer;

        /** <summary>The number of the read applied last; 0 before the first.</summary> */
        public long ReadNumber { get; set; }

        /** <summary>The text read last, or null.</summary> */
        public string? Text { get; set; }

        /** <summary>Why it could not be read last, or null.</summary> */
        public string? Error { get; set; }

        /** <summary>True once a version of it (or its absence) has been applied.</summary> */
        public bool HasApplied { get; set; }

        /** <summary>False when it was last read and is not valid TOML.</summary> */
        public bool IsValidToml { get; set; } = true;

        /** <summary>The problems found when it was read last.</summary> */
        public IReadOnlyList<ConfigurationProblem> Problems { get; set; } = [];

        /**
        * <summary>
        * Forgets what was read and applied, so the next read applies the file as the first
        * read does.
        * </summary>
        */
        public void Forget()
        {
            ReadNumber = 0;
            Text = null;
            Error = null;
            HasApplied = false;
            IsValidToml = true;
            Problems = [];
        }
    }
}
