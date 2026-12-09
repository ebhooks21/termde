/**
* TermdeHost.cs
* Author: Eric Hooks, 2026
* Purpose: Builds the .NET Generic Host that wires termde together: the service container,
* logging to the log file, and the host lifetime that handles termination signals.
*/

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;
using Termde.Core;
using Termde.Core.Platform;
using Termde.Tui;
using Termde.Tui.Terminal;
using Termde.Tui.Terminal.Unix;

namespace Termde.App.Hosting;

/**
* <summary>
* Creates the host. It starts from an empty builder: the default builder would add console
* logging (the terminal belongs to the renderer), read appsettings.json and environment
* variables (termde has its own configuration system), and interpret the command line itself.
* </summary>
*/
internal static class TermdeHost
{
    /**
    * <summary>
    * Builds the host with every termde service registered.
    * </summary>
    * <param name="options">The parsed command line.</param>
    * <param name="directories">Where termde keeps its files.</param>
    * <param name="logProvider">Writes the log file, or null to run without one. The caller owns
    * it and disposes it after the host, so shutdown messages are still written.</param>
    * <param name="replaceServices">Changes registrations after the defaults, for tests (for
    * example a fake terminal device); null in the real application.</param>
    * <returns>The host, not yet started.</returns>
    */
    public static IHost Build(
        CommandLineOptions options,
        IAppDirectories directories,
        ILoggerProvider? logProvider,
        Action<IServiceCollection>? replaceServices = null)
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = ProductInfo.Name,
            ContentRootPath = Environment.CurrentDirectory,
        });

        // Report wiring mistakes when the host is built, not when a service is first used
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        }));

        builder.Logging.SetMinimumLevel(options.LogLevel);
        if (logProvider is not null)
        {
            builder.Logging.AddProvider(logProvider);
        }

        // Startup values and platform services
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(directories);
        builder.Services.AddSingleton(TimeProvider.System);

        // The terminal frontend
        builder.Services.AddSingleton<ITerminalDevice>(CreateTerminalDevice);
        builder.Services.AddSingleton<TerminalSession>();
        builder.Services.AddSingleton<TerminalFrontend>();

        // The host lifetime, also resolvable by its own type so Program can ask which signal ended termde
        builder.Services.AddSingleton<TermdeHostLifetime>();
        builder.Services.AddSingleton<IHostLifetime>(services => services.GetRequiredService<TermdeHostLifetime>());

        replaceServices?.Invoke(builder.Services);
        return builder.Build();
    }

    /**
    * <summary>
    * Creates the terminal device for the current operating system.
    * </summary>
    * <param name="services">The service container.</param>
    * <returns>The device.</returns>
    * <exception cref="PlatformNotSupportedException">On Windows, until Phase 15.</exception>
    */
    private static ITerminalDevice CreateTerminalDevice(IServiceProvider services)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("termde does not support the Windows console yet (planned for Phase 15).");
        }

        return new UnixTerminalDevice(services.GetRequiredService<ILogger<UnixTerminalDevice>>());
    }
}
