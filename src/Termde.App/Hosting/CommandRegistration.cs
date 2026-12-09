/**
* CommandRegistration.cs
* Author: Eric Hooks, 2026
* Purpose: Registers the commands of every built-in feature when the host starts, so a
* mistake in a command (an invalid id, a duplicate, a bad condition) stops termde at
* startup with a clear message instead of surfacing when the user first runs it.
*/

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.Sdk.Commands;

namespace Termde.App.Hosting;

/**
* <summary>
* Collects the commands of every <see cref="ICommandContributor"/> service into the registry
* when the host starts. Registering after the container is built, rather than in the
* registry's constructor, lets a feature's commands depend on the dispatcher (to run other
* commands) without a dependency cycle.
* </summary>
*/
internal sealed partial class CommandRegistration : IHostedService
{
    /** <summary>The features' command sources.</summary> */
    private readonly IEnumerable<ICommandContributor> _contributors;

    /** <summary>Where the commands go.</summary> */
    private readonly ICommandRegistry _registry;

    /** <summary>Records how many commands were registered.</summary> */
    private readonly ILogger<CommandRegistration> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="contributors">The features' command sources.</param>
    * <param name="registry">Where the commands go.</param>
    * <param name="logger">The log.</param>
    */
    public CommandRegistration(IEnumerable<ICommandContributor> contributors, ICommandRegistry registry, ILogger<CommandRegistration> logger)
    {
        _contributors = contributors;
        _registry = registry;
        _logger = logger;
    }

    /**
    * <summary>
    * Registers every contributed command.
    * </summary>
    * <param name="cancellationToken">Not used: registration is immediate.</param>
    * <returns>A completed task.</returns>
    * <exception cref="ArgumentException">A built-in command is not valid.</exception>
    * <exception cref="InvalidOperationException">Two built-in commands have the same id.</exception>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        int count = 0;
        foreach (ICommandContributor contributor in _contributors)
        {
            foreach (CommandDefinition command in contributor.GetCommands())
            {
                // Built-in commands live as long as termde, so their registrations are never disposed
                _registry.Register(command);
                count++;
            }
        }

        LogRegistered(count);
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Does nothing: the commands stay registered until termde exits.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /**
    * <summary>Logs the number of built-in commands.</summary>
    * <param name="count">The number.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Registered {Count} built-in commands")]
    private partial void LogRegistered(int count);
}
