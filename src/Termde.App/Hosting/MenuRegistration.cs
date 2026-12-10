/**
* MenuRegistration.cs
* Author: Eric Hooks, 2026
* Purpose: Adds the menu items of every built-in feature to the workbench's menu bar when the
* host starts.
*/

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.Sdk.Views;

namespace Termde.App.Hosting;

/**
* <summary>
* Collects the items of every <see cref="IMenuContributor"/> service into the menu bar when
* the host starts. Contributors such as the tab commands need the workbench, so they cannot
* be handed to it when it is made.
* </summary>
*/
internal sealed partial class MenuRegistration : IHostedService
{
    /** <summary>The features' items.</summary> */
    private readonly IEnumerable<IMenuContributor> _contributors;

    /** <summary>The workbench whose menus get them.</summary> */
    private readonly IWorkbench _workbench;

    /** <summary>Records the items added.</summary> */
    private readonly ILogger<MenuRegistration> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="contributors">The features' items.</param>
    * <param name="workbench">The workbench whose menus get them.</param>
    * <param name="logger">The log.</param>
    */
    public MenuRegistration(IEnumerable<IMenuContributor> contributors, IWorkbench workbench, ILogger<MenuRegistration> logger)
    {
        _contributors = contributors;
        _workbench = workbench;
        _logger = logger;
    }

    /**
    * <summary>
    * Adds the items. A mistake in a built-in item is a bug in termde, and stops it from
    * starting, as a mistake in a built-in command does.
    * </summary>
    * <param name="cancellationToken">Not used: adding the items is immediate.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        MenuItemDefinition[] items = [.. _contributors.SelectMany(contributor => contributor.GetMenuItems())];
        foreach (MenuItemDefinition item in items)
        {
            _workbench.AddMenuItem(item);
        }

        LogAdded(items.Length);
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Does nothing: the items stay until termde exits.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /**
    * <summary>Logs the number of items added.</summary>
    * <param name="count">The number.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Added {Count} menu items")]
    private partial void LogAdded(int count);
}
