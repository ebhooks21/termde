/**
* TermdeHostTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for TermdeHost and Program's exit code choice: the host builds with every
* service wired, uses termde's own lifetime, logs to the file at the chosen level, and
* returns the right exit code for each way termde ends.
*/

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;
using Termde.App.Hosting;
using Termde.App.Logging;
using Termde.Core.Commands;
using Termde.Core.Keymaps;
using Termde.Core.Platform;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Platform.Processes;
using Termde.Core.Platform.Trash;
using Termde.Sdk.Commands;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Tui;
using Termde.Tui.Terminal;

namespace Termde.App.Tests;

/**
* <summary>
* Tests for <see cref="TermdeHost"/> and <see cref="Program.ChooseExitCode"/>.
* </summary>
*/
public sealed class TermdeHostTests : IDisposable
{
    /** <summary>A temporary folder for directories and log files, deleted after each test.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-host-tests-").FullName;

    /**
    * <summary>
    * Deletes the temporary folder.
    * </summary>
    */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Every service resolves (the container also validates the wiring when it is built), and
    * termde's lifetime replaces the Generic Host's console lifetime.
    * </summary>
    */
    [Fact]
    public void HostResolvesEveryServiceWithTermdesLifetime()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);

        TermdeHostLifetime lifetime = host.Services.GetRequiredService<TermdeHostLifetime>();
        Assert.Same(lifetime, host.Services.GetRequiredService<IHostLifetime>());
        Assert.NotNull(host.Services.GetRequiredService<TerminalFrontend>());
        Assert.IsType<RecordingTerminalDevice>(host.Services.GetRequiredService<ITerminalDevice>());
        Assert.Same(host.Services.GetRequiredService<TerminalSession>(), host.Services.GetRequiredService<TerminalSession>());
    }

    /**
    * <summary>
    * The command system resolves as singletons, and starting the host registers the
    * built-in commands: the quit command runs and asks the frontend to quit.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostRegistersTheBuiltInCommands()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        Assert.Same(services.GetRequiredService<IEventBus>(), services.GetRequiredService<IEventBus>());
        Assert.Same(services.GetRequiredService<ICommandRegistry>(), services.GetRequiredService<CommandRegistry>());
        Assert.NotNull(services.GetRequiredService<IContextKeys>());
        Assert.NotNull(services.GetRequiredService<INotificationService>());
        ICommandRegistry registry = services.GetRequiredService<ICommandRegistry>();
        Assert.Empty(registry.Commands);

        // Only the hosted services are started: TermdeHostLifetime would register signal handlers
        foreach (IHostedService hostedService in services.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }

        int quitRequests = 0;
        using IDisposable subscription = services.GetRequiredService<IEventBus>().Subscribe<QuitRequested>(_ => quitRequests++);
        CommandResult result = await services.GetRequiredService<ICommandDispatcher>().ExecuteAsync(
            ApplicationCommands.QuitId,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(registry.Commands, command => command.Id == ApplicationCommands.QuitId);
        Assert.True(result.Succeeded);
        Assert.Equal(1, quitRequests);
    }

    /**
    * <summary>
    * Starting the host puts the default key bindings in the keymap after the commands are
    * registered, so Ctrl+Q runs the quit command through the key input, and --list-keys
    * prints them without problems.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostSetsTheDefaultKeyBindings()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        Assert.Same(services.GetRequiredService<IKeymap>(), services.GetRequiredService<Keymap>());
        Assert.Empty(services.GetRequiredService<IKeymap>().Bindings);

        // Only the hosted services are started: TermdeHostLifetime would register signal handlers
        foreach (IHostedService hostedService in services.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }

        int quitRequests = 0;
        using IDisposable subscription = services.GetRequiredService<IEventBus>().Subscribe<QuitRequested>(_ => quitRequests++);
        services.GetRequiredService<IKeyInput>().Press(Termde.Sdk.Keys.KeyChord.Parse("ctrl+q"));

        Assert.Equal(1, quitRequests);
        Assert.Contains(services.GetRequiredService<IKeymap>().Bindings, binding => binding.CommandId == ApplicationCommands.QuitId && binding.Layer == KeymapLayer.Default);

        using StringWriter output = new();
        Assert.Equal(ExitCodes.Success, Program.ListKeys(services, output));
        Assert.Equal(
            """
            Keys    Command   Title       When  Layer
            ctrl+q  app.quit  File: Quit        default

            No problems found.

            """.ReplaceLineEndings(),
            output.ToString());
    }

    /**
    * <summary>
    * --list-keys exits with 1 when a binding has an error.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ListingKeysFailsWhenABindingHasAnError()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        foreach (IHostedService hostedService in services.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }

        services.GetRequiredService<IKeymap>().SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "gg", Command = "app.quit" }]);
        using StringWriter output = new();

        Assert.Equal(ExitCodes.Failure, Program.ListKeys(services, output));
        Assert.Contains("error: user: The binding of 'gg' to 'app.quit' was ignored", output.ToString(), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The platform services resolve as singletons, with the implementation for the system:
    * on Linux the freedesktop trash in the user's data directory and the Unix shells.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task PlatformServicesResolve()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);

        Assert.IsType<PathExecutableLocator>(host.Services.GetRequiredService<IExecutableLocator>());
        Assert.Same(host.Services.GetRequiredService<IProcessRunner>(), host.Services.GetRequiredService<IProcessRunner>());
        Assert.Same(host.Services.GetRequiredService<IClipboard>(), host.Services.GetRequiredService<IClipboard>());
        ITrash trash = host.Services.GetRequiredService<ITrash>();
        if (OperatingSystem.IsWindows())
        {
            Assert.Throws<PlatformNotSupportedException>(host.Services.GetRequiredService<IShell>);
            await Assert.ThrowsAsync<IOException>(() => trash.MoveToTrashAsync(_folder, TestContext.Current.CancellationToken));
            return;
        }

        Assert.IsType<UnixShell>(host.Services.GetRequiredService<IShell>());
        if (OperatingSystem.IsLinux())
        {
            string file = Path.Combine(_folder, "deleted.txt");
            await File.WriteAllTextAsync(file, "x", TestContext.Current.CancellationToken);

            await trash.MoveToTrashAsync(file, TestContext.Current.CancellationToken);

            Assert.True(File.Exists(Path.Combine(_folder, ".local", "share", "Trash", "files", "deleted.txt")));
        }
    }

    /**
    * <summary>
    * The parsed command line is available to every service.
    * </summary>
    */
    [Fact]
    public void CommandLineOptionsAreRegistered()
    {
        CommandLineOptions options = new() { Path = "src" };
        using IHost host = BuildHost(options, logProvider: null);

        Assert.Same(options, host.Services.GetRequiredService<CommandLineOptions>());
    }

    /**
    * <summary>
    * Messages at or above --log-level reach the log file; those below it do not.
    * </summary>
    */
    [Fact]
    public void LogFileReceivesMessagesAtTheChosenLevel()
    {
        string logFile = Path.Combine(_folder, "test.log");
        using (FileLoggerProvider provider = new(logFile, TimeProvider.System))
        {
            using IHost host = BuildHost(new CommandLineOptions { LogLevel = LogLevel.Warning }, provider);
            ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Termde.Test");

            logger.Log(LogLevel.Warning, default, "kept", null, (state, _) => state);
            logger.Log(LogLevel.Information, default, "dropped", null, (state, _) => state);
        }

        string log = File.ReadAllText(logFile);
        Assert.Contains("WRN Termde.Test: kept\n", log, StringComparison.Ordinal);
        Assert.DoesNotContain("dropped", log, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The exit code: 128 plus the signal number after a signal (even if the terminal also
    * closed, as on a hang-up), 1 when the terminal went away, otherwise 0.
    * </summary>
    */
    [Fact]
    public void ExitCodeReflectsHowTermdeEnded()
    {
        Assert.Equal(0, Program.ChooseExitCode(FrontendExitReason.UserQuit, null));
        Assert.Equal(1, Program.ChooseExitCode(FrontendExitReason.TerminalClosed, null));
        Assert.Equal(143, Program.ChooseExitCode(FrontendExitReason.StopRequested, TerminationSignal.Terminate));
        Assert.Equal(129, Program.ChooseExitCode(FrontendExitReason.TerminalClosed, TerminationSignal.Hangup));
    }

    /**
    * <summary>
    * Builds the host with a recording terminal device and directories in the temporary folder.
    * </summary>
    * <param name="options">The command line.</param>
    * <param name="logProvider">The log file provider, or null.</param>
    * <returns>The host.</returns>
    */
    private IHost BuildHost(CommandLineOptions options, ILoggerProvider? logProvider)
    {
        XdgBaseDirectories baseDirectories = new(_ => null, _folder);
        return TermdeHost.Build(options, baseDirectories, new XdgAppDirectories(baseDirectories), logProvider, services => services.AddSingleton<ITerminalDevice>(new RecordingTerminalDevice()));
    }
}
