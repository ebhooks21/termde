/**
* ConfigurationLoading.cs
* Author: Eric Hooks, 2026
* Purpose: Registers the built-in features' settings and loads the configuration files when
* the host starts, after the commands and default key bindings exist, then watches the files
* for changes while termde runs.
*/

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;
using Termde.Core.Configuration;
using Termde.Sdk.Configuration;

namespace Termde.App.Hosting;

/**
* <summary>
* Loads the configuration when the host starts. Registered after
* <see cref="KeyBindingRegistration"/>, so the files' key bindings are checked against the
* registered commands and sit above the default bindings. The files are not watched when
* termde only prints something and exits (--list-keys, --check-config).
* </summary>
*/
internal sealed partial class ConfigurationLoading : IHostedService
{
    /** <summary>The features' settings.</summary> */
    private readonly IEnumerable<ISettingContributor> _contributors;

    /** <summary>Where the settings are registered.</summary> */
    private readonly Settings _settings;

    /** <summary>Loads and watches the files.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Tells whether termde only prints something and exits.</summary> */
    private readonly CommandLineOptions _options;

    /** <summary>Records the files read.</summary> */
    private readonly ILogger<ConfigurationLoading> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="contributors">The features' settings.</param>
    * <param name="settings">Where the settings are registered.</param>
    * <param name="configuration">Loads and watches the files.</param>
    * <param name="options">The command line.</param>
    * <param name="logger">The log.</param>
    */
    public ConfigurationLoading(IEnumerable<ISettingContributor> contributors, Settings settings, ConfigurationService configuration, CommandLineOptions options, ILogger<ConfigurationLoading> logger)
    {
        _contributors = contributors;
        _settings = settings;
        _configuration = configuration;
        _options = options;
        _logger = logger;
    }

    /**
    * <summary>
    * Registers the settings, loads the files, and starts watching them. A problem in a file
    * never stops termde: it is posted as a notification and the rest of the file applies.
    * </summary>
    * <param name="cancellationToken">Not used: reading two small files is quick.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (SettingDefinition setting in _contributors.SelectMany(contributor => contributor.GetSettings()))
        {
            _settings.Register(setting);
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            string files = string.Join(", ", _configuration.Locations);
            LogLoading(_settings.Definitions.Count, files);
        }

        _configuration.Load();
        if (!_options.ListKeys && !_options.CheckConfig)
        {
            _configuration.StartWatching();
        }

        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Stops watching the files.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _configuration.Dispose();
        return Task.CompletedTask;
    }

    /**
    * <summary>Logs the files about to be read.</summary>
    * <param name="settings">How many settings are registered.</param>
    * <param name="files">The files.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Registered {Settings} settings; reading {Files}")]
    private partial void LogLoading(int settings, string files);
}
