/**
* FileOpening.cs
* Author: Eric Hooks, 2026
* Purpose: Opens the files named on the command line in editors when the host starts, after
* the configuration is loaded and the icon bar's first view is shown, so the last file named
* is the one on screen with the focus. A folder named first is the workspace, not a file. A
* file that looks binary is asked about once the frontend runs.
*/

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;
using Termde.Core.Editors;

namespace Termde.App.Hosting;

/**
* <summary>
* Opens the command line's files through <see cref="FileActions"/>; a file that cannot be
* opened is reported as a notification, and termde starts anyway. It also creates the
* <see cref="EditorService"/>, which keeps the buffers and the editors in step from then on.
* </summary>
*/
internal sealed partial class FileOpening : IHostedService
{
    /** <summary>The command line.</summary> */
    private readonly CommandLineOptions _options;

    /** <summary>Keeps the buffers and the editors in step; created with this service.</summary> */
    private readonly EditorService _editors;

    /** <summary>Opens files in editors, asking about binary ones.</summary> */
    private readonly FileActions _files;

    /** <summary>Records the files opened.</summary> */
    private readonly ILogger<FileOpening> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="options">The command line.</param>
    * <param name="editors">Keeps the buffers and the editors in step.</param>
    * <param name="files">Opens files in editors, asking about binary ones.</param>
    * <param name="logger">The log.</param>
    */
    public FileOpening(CommandLineOptions options, EditorService editors, FileActions files, ILogger<FileOpening> logger)
    {
        _options = options;
        _editors = editors;
        _files = files;
        _logger = logger;
    }

    /**
    * <summary>
    * Opens each path named, in order, except a folder named first, which is the workspace.
    * A later folder is reported, as any path that is not a file is.
    * </summary>
    * <param name="cancellationToken">Not used: opening the files is immediate.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        int opened = 0;
        for (int index = 0; index < _options.Paths.Count; index++)
        {
            string path = _options.Paths[index];
            if (index == 0 && Directory.Exists(path))
            {
                continue;
            }

            if (_files.Open(path) is not null)
            {
                opened++;
            }
        }

        if (_options.Paths.Count > 0)
        {
            LogOpened(opened, _options.Paths.Count);
        }

        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Does nothing: the buffers close with the buffer manager.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /**
    * <summary>Logs how many of the paths named opened in editors.</summary>
    * <param name="opened">The files opened.</param>
    * <param name="named">The paths named.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Opened {Opened} of the {Named} paths named on the command line")]
    private partial void LogOpened(int opened, int named);
}
