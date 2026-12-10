/**
* IconBarRegistration.cs
* Author: Eric Hooks, 2026
* Purpose: Adds the icon bar entries of every built-in feature to the workbench when the host
* starts, and shows the first entry's view in the side panel, as termde opens with the
* Explorer.
*/

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.Sdk.Views;

namespace Termde.App.Hosting;

/**
* <summary>
* Collects the entries of every <see cref="IIconBarContributor"/> service into the icon bar
* when the host starts. The contributors open their views through the workbench, so they
* cannot be handed to it when it is made.
* </summary>
*/
internal sealed partial class IconBarRegistration : IHostedService
{
    /** <summary>The features' entries.</summary> */
    private readonly IEnumerable<IIconBarContributor> _contributors;

    /** <summary>The workbench whose icon bar gets them.</summary> */
    private readonly IWorkbench _workbench;

    /** <summary>Records the entries added.</summary> */
    private readonly ILogger<IconBarRegistration> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="contributors">The features' entries.</param>
    * <param name="workbench">The workbench whose icon bar gets them.</param>
    * <param name="logger">The log.</param>
    */
    public IconBarRegistration(IEnumerable<IIconBarContributor> contributors, IWorkbench workbench, ILogger<IconBarRegistration> logger)
    {
        _contributors = contributors;
        _workbench = workbench;
        _logger = logger;
    }

    /**
    * <summary>
    * Adds the entries, then shows the first one's view. A mistake in a built-in entry is a
    * bug in termde, and stops it from starting, as a mistake in a built-in command does.
    * </summary>
    * <param name="cancellationToken">Not used: adding the entries is immediate.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        IconBarEntry[] entries = [.. _contributors.SelectMany(contributor => contributor.GetIconBarEntries())];
        foreach (IconBarEntry entry in entries)
        {
            _workbench.AddIconBarEntry(entry);
        }

        LogAdded(entries.Length);
        if (_workbench.Current.IconBar.Items is [var first, ..])
        {
            _workbench.OpenIconBarEntry(first.Id);
        }

        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Does nothing: the entries stay until termde exits.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /**
    * <summary>Logs the number of entries added.</summary>
    * <param name="count">The number.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Added {Count} icon bar entries")]
    private partial void LogAdded(int count);
}
