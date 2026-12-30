/**
* ColorschemeService.cs
* Author: Eric Hooks, 2026
* Purpose: Puts the colorscheme the settings name in use: when termde starts, when the setting
* changes, and each time one of its files does, reporting what is wrong in them; and shows
* others for a while, as the picker's selection moves over them.
*/

using System.Globalization;
using Microsoft.Extensions.Logging;
using Termde.Core.Configuration;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;
using Termde.Sdk.Threading;

namespace Termde.Core.Themes;

/**
* <summary>
* Whether the terminal can show colors at all, which the frontend knows.
* </summary>
* <param name="ShowsColors">
* False when it shows none, as when <c>NO_COLOR</c> is set: a colorscheme marks a selection
* with colors alone, so the default theme, which marks it with reverse video, stays in use.
* </param>
*/
public sealed record ColorSupport(bool ShowsColors);

/**
* <summary>
* The colorscheme in use. Everything but the reading of changed files runs on the editor's
* loop (or at startup before it).
* </summary>
*/
public sealed partial class ColorschemeService : IDisposable
{
    /** <summary>How long a scheme's files must be quiet before they are read again.</summary> */
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(150);

    /** <summary>The most problems of one read shown as notifications; --check-config lists them all.</summary> */
    private const int NotificationLimit = 10;

    /** <summary>What the notifications come from.</summary> */
    private const string NotificationSource = "Colorscheme";

    /** <summary>Loads schemes.</summary> */
    private readonly ColorschemeCatalog _catalog;

    /** <summary>Makes themes, and has the one in use.</summary> */
    private readonly ThemeService _themes;

    /** <summary>Names the scheme.</summary> */
    private readonly ISettings _settings;

    /** <summary>Whether the terminal shows colors.</summary> */
    private readonly ColorSupport _colors;

    /** <summary>Where problems are shown.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Where changed files are applied.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>Creates the quiet period's timer.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<ColorschemeService> _logger;

    /** <summary>The subscription to changed settings.</summary> */
    private readonly IDisposable _subscription;

    /** <summary>The scheme read last, whether or not it could be used; null before the first.</summary> */
    private volatile Colorscheme? _scheme;

    /** <summary>The theme of the scheme in use, which is shown unless another is previewed.</summary> */
    private Theme _theme;

    /** <summary>Watches the scheme's files; null until <see cref="StartWatching"/>, and for a scheme without any.</summary> */
    private FileChangeWatcher? _watcher;

    /** <summary>The files watched.</summary> */
    private IReadOnlyList<string> _watched = [];

    /** <summary>Whether files are watched.</summary> */
    private bool _isWatching;

    /** <summary>Whether another scheme is shown for a while.</summary> */
    private bool _isPreviewing;

    /** <summary>Set once disposed.</summary> */
    private volatile bool _isDisposed;

    /** <summary>The number of the last read started.</summary> */
    private long _readCount;

    /** <summary>The number of the last read applied.</summary> */
    private long _applied;

    /**
    * <summary>
    * Creates the service, with the default theme in use until <see cref="Load"/>.
    * </summary>
    * <param name="catalog">Loads schemes.</param>
    * <param name="themes">Makes themes, and has the one in use.</param>
    * <param name="settings">Names the scheme.</param>
    * <param name="colors">Whether the terminal shows colors.</param>
    * <param name="notifications">Where problems are shown.</param>
    * <param name="events">Tells when the setting changes.</param>
    * <param name="loop">Where changed files are applied.</param>
    * <param name="time">Creates the quiet period's timer.</param>
    * <param name="logger">The log.</param>
    */
    public ColorschemeService(
        ColorschemeCatalog catalog,
        ThemeService themes,
        ISettings settings,
        ColorSupport colors,
        INotificationService notifications,
        IEventBus events,
        IEditorLoop loop,
        TimeProvider time,
        ILogger<ColorschemeService> logger)
    {
        ArgumentNullException.ThrowIfNull(themes);
        ArgumentNullException.ThrowIfNull(events);
        _catalog = catalog;
        _themes = themes;
        _settings = settings;
        _colors = colors;
        _notifications = notifications;
        _loop = loop;
        _time = time;
        _logger = logger;
        _theme = themes.Default;
        _subscription = events.Subscribe<ConfigurationChanged>(OnConfigurationChanged);
    }

    /** <summary>Whether the terminal shows colors, so schemes apply.</summary> */
    public bool ShowsColors => _colors.ShowsColors;

    /** <summary>The scheme read last, for --check-config; null before <see cref="Load"/>.</summary> */
    public Colorscheme? Scheme => _scheme;

    /**
    * <summary>
    * Loads the scheme the settings name and puts it in use. Called at startup, once the
    * configuration files are read; afterwards the service follows the setting itself.
    * </summary>
    */
    public void Load()
    {
        Use(_catalog.Load(_settings.GetValue(WorkbenchSettings.ColorschemeSetting)), Interlocked.Increment(ref _readCount));
    }

    /**
    * <summary>
    * Starts watching the files of the scheme in use, and of each one used after it; a change
    * shows after <see cref="QuietPeriod"/>.
    * </summary>
    */
    public void StartWatching()
    {
        _isWatching = true;
        Watch();
    }

    /**
    * <summary>
    * Shows a scheme until <see cref="EndPreview"/>, without putting it in use. One that
    * cannot be used shows the scheme in use.
    * </summary>
    * <param name="scheme">The scheme, loaded.</param>
    */
    public void Preview(Colorscheme scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        _isPreviewing = true;
        _themes.Apply(scheme.IsUsable && ShowsColors ? CreateTheme(scheme) : _theme);
    }

    /**
    * <summary>
    * Shows the scheme in use again, as it is now.
    * </summary>
    */
    public void EndPreview()
    {
        _isPreviewing = false;
        _themes.Apply(_theme);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _isDisposed = true;
        _subscription.Dispose();
        _watcher?.Dispose();
        _watcher = null;
    }

    /**
    * <summary>
    * Loads the scheme the settings name when they name another. It is read at once, on the
    * loop, so the old scheme does not show again between a preview and the scheme chosen.
    * </summary>
    * <param name="change">The settings changed.</param>
    */
    private void OnConfigurationChanged(ConfigurationChanged change)
    {
        // Before Load nothing is in use yet
        if (_scheme is not null && change.Keys.Contains(WorkbenchSettings.ColorschemeSetting.Key, StringComparer.Ordinal))
        {
            Load();
        }
    }

    /**
    * <summary>
    * Reads the scheme in use again and applies it on the editor's loop. The watcher calls it
    * after changes, on a timer's thread.
    * </summary>
    */
    private void Reload()
    {
        if (_scheme is not { } current)
        {
            return;
        }

        long number = Interlocked.Increment(ref _readCount);
        Colorscheme scheme = _catalog.Load(current.Name);
        _loop.Post(() =>
        {
            if (!_isDisposed && _scheme?.Name == scheme.Name)
            {
                Use(scheme, number);
            }
        });
    }

    /**
    * <summary>
    * Puts a scheme in use, unless it is as it was: reports its problems, shows it, and
    * watches its files. A scheme that cannot be used keeps its last version that could, or
    * else the default theme.
    * </summary>
    * <param name="scheme">The scheme.</param>
    * <param name="number">The number of the read; one older than the last applied is dropped.</param>
    */
    private void Use(Colorscheme scheme, long number)
    {
        if (number < _applied)
        {
            return;
        }

        _applied = number;
        bool isSame = _scheme?.Name == scheme.Name;
        if (isSame && _scheme?.Source == scheme.Source)
        {
            return;
        }

        _scheme = scheme;
        bool keepsLast = isSame && !ReferenceEquals(_theme, _themes.Default);
        if (scheme.IsUsable)
        {
            _theme = ShowsColors ? CreateTheme(scheme) : _themes.Default;
        }
        else if (!isSame)
        {
            _theme = _themes.Default;
        }

        LogUsed(scheme.Name, scheme.IsUsable, scheme.Styles.Count, scheme.Problems.Count);
        Notify(scheme, keepsLast);
        if (!_isPreviewing)
        {
            _themes.Apply(_theme);
        }

        Watch();
    }

    /**
    * <summary>
    * Makes a scheme's theme; the default scheme's is the default theme.
    * </summary>
    * <param name="scheme">The scheme.</param>
    * <returns>The theme.</returns>
    */
    private Theme CreateTheme(Colorscheme scheme)
    {
        return scheme.Name == ThemeService.DefaultThemeName ? _themes.Default : _themes.CreateTheme(scheme.Name, scheme.Styles, scheme.AnsiColors);
    }

    /**
    * <summary>
    * Watches the files of the scheme in use, when they are others than those watched. They
    * are then read once more, for a change made between their reading and the watching.
    * </summary>
    */
    private void Watch()
    {
        IReadOnlyList<string> files = _scheme?.Files ?? [];
        if (!_isWatching || files.SequenceEqual(_watched, StringComparer.Ordinal))
        {
            return;
        }

        _watched = files;
        _watcher?.Dispose();
        _watcher = files.Count == 0 ? null : new FileChangeWatcher(files, QuietPeriod, _time, Reload, _logger);
        if (_watcher is not null)
        {
            _ = Task.Run(Reload);
        }
    }

    /**
    * <summary>
    * Posts a scheme's problems as notifications, at most <see cref="NotificationLimit"/>,
    * and what is shown when it cannot be used.
    * </summary>
    * <param name="scheme">The scheme.</param>
    * <param name="keepsLast">Whether its last version stays in use when this one cannot be.</param>
    */
    private void Notify(Colorscheme scheme, bool keepsLast)
    {
        foreach (ConfigurationProblem problem in scheme.Problems.Take(NotificationLimit))
        {
            _notifications.Post(problem.Severity, $"{problem.Location}: {problem.Message}", NotificationSource);
        }

        if (scheme.Problems.Count > NotificationLimit)
        {
            NotificationSeverity worst = scheme.Problems.Skip(NotificationLimit).Max(problem => problem.Severity);
            string more = (scheme.Problems.Count - NotificationLimit).ToString(CultureInfo.InvariantCulture);
            _notifications.Post(worst, $"The colorscheme {scheme.Name} has {more} more problems: run termde --check-config to see them all.", NotificationSource);
        }

        if (!scheme.IsUsable)
        {
            _notifications.Post(
                NotificationSeverity.Warning,
                keepsLast
                    ? $"The colorscheme {scheme.Name} stays as it was until that is fixed."
                    : $"The terminal's own colors are used in place of the colorscheme {scheme.Name} until that is fixed.",
                NotificationSource);
        }
    }

    /**
    * <summary>Logs a scheme read.</summary>
    * <param name="name">Its name.</param>
    * <param name="isUsable">Whether it can be used.</param>
    * <param name="styles">How many tokens it sets.</param>
    * <param name="problems">How many problems it has.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Colorscheme {Name} read (usable: {IsUsable}): {Styles} styles, {Problems} problems")]
    private partial void LogUsed(string name, bool isUsable, int styles, int problems);
}
