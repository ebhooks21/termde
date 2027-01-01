/**
* Program.cs
* Author: Eric Hooks, 2026
* Purpose: Entry point of the termde executable. It reads the command line, checks that
* termde runs in a terminal, opens the log file, builds the host, and runs the terminal
* frontend on the main thread, making sure the terminal is given back however termde ends.
* With --list-keys it prints the key bindings instead, without a terminal.
*/

using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;
using Termde.App.Hosting;
using Termde.App.Logging;
using Termde.Core;
using Termde.Core.Configuration;
using Termde.Core.Keymaps;
using Termde.Core.Platform;
using Termde.Core.Sessions;
using Termde.Core.Themes;
using Termde.Core.Threading;
using Termde.Core.Workspaces;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Tui;
using Termde.Tui.Terminal;
using Termde.Vcs.Git;

namespace Termde.App;

/**
* <summary>
* Contains the entry point the operating system calls when termde starts.
* </summary>
*/
internal static partial class Program
{
    /**
    * <summary>
    * Starts termde.
    * </summary>
    * <param name="args">The command-line arguments: termde [options] [path].</param>
    * <returns>The process exit code (see <see cref="ExitCodes"/>).</returns>
    */
    public static int Main(string[] args)
    {
        CommandLineParseResult parsed = CommandLineParser.Parse(args);
        if (!parsed.Succeeded)
        {
            Console.Error.WriteLine($"termde: {parsed.Error}");
            Console.Error.WriteLine("Run 'termde --help' to see the options.");
            return ExitCodes.Usage;
        }

        CommandLineOptions options = parsed.Options;
        if (options.ShowHelp)
        {
            Console.WriteLine(CommandLineParser.Usage);
            return ExitCodes.Success;
        }

        if (options.Askpass is { } question)
        {
            return GitAskpass.Ask(question, Console.Out) == 0 ? ExitCodes.Success : ExitCodes.Failure;
        }

        // Print only the version number so scripts and packaging checks can read it
        if (options.ShowVersion)
        {
            Console.WriteLine(ProductInfo.Version);
            return ExitCodes.Success;
        }

        if (options.ConfigFile is not null && !File.Exists(options.ConfigFile))
        {
            Console.Error.WriteLine($"termde: configuration file not found: {options.ConfigFile}");
            return ExitCodes.Usage;
        }

        if (OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("termde does not run on Windows yet; Windows support is planned for Phase 15 (see plan.md).");
            return ExitCodes.Failure;
        }

        // Listing the key bindings and checking the configuration need no terminal, so their output can go to a pipe or a file
        if (!options.ListKeys && !options.CheckConfig && (Console.IsInputRedirected || Console.IsOutputRedirected))
        {
            Console.Error.WriteLine("termde must run in a terminal: standard input and output must not be redirected.");
            return ExitCodes.Failure;
        }

        return Run(options);
    }

    /**
    * <summary>
    * Opens the log file, then builds and runs the host.
    * </summary>
    * <param name="options">The parsed command line.</param>
    * <returns>The process exit code.</returns>
    */
    private static int Run(CommandLineOptions options)
    {
        XdgBaseDirectories baseDirectories;
        try
        {
            baseDirectories = new XdgBaseDirectories();
        }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine($"termde: {exception.Message}");
            return ExitCodes.Failure;
        }

        XdgAppDirectories directories = new(baseDirectories);
        if (options.ListKeys || options.CheckConfig)
        {
            // No log file: printing changes nothing worth recording
            using IHost printingHost = TermdeHost.Build(options, baseDirectories, directories, logProvider: null);
            printingHost.Start();
            int checkedCode = options.CheckConfig ? CheckConfig(printingHost.Services, Console.Out) : ExitCodes.Success;
            if (options.CheckConfig && options.ListKeys)
            {
                Console.Out.WriteLine();
            }

            int listedCode = options.ListKeys ? ListKeys(printingHost.Services, Console.Out) : ExitCodes.Success;
            printingHost.StopAsync().GetAwaiter().GetResult();
            return Math.Max(checkedCode, listedCode);
        }

        // Disposed last, after every host, so the shutdown messages are written too
        using FileLoggerProvider? logProvider = OpenLog(directories.LogDirectory, options.LogLevel);
        CommandLineOptions current = options;
        while (true)
        {
            string? nextFolder;
            int exitCode;
            using (IHost host = TermdeHost.Build(current, baseDirectories, directories, logProvider))
            {
                exitCode = RunHost(host, current, logProvider?.FilePath, out nextFolder);
            }

            // Another folder opens as termde started anew in it, in the same terminal
            if (nextFolder is null)
            {
                return exitCode;
            }

            current = current with { Paths = [nextFolder] };
        }
    }

    /**
    * <summary>
    * Prints the key bindings in effect and the problems found in them, for --list-keys.
    * </summary>
    * <param name="services">The services of a started host, whose start set the default bindings.</param>
    * <param name="output">Where to print.</param>
    * <returns>1 when a binding has an error, otherwise 0.</returns>
    */
    internal static int ListKeys(IServiceProvider services, TextWriter output)
    {
        IKeymap keymap = services.GetRequiredService<IKeymap>();
        output.Write(KeymapReport.Format(keymap, services.GetRequiredService<ICommandRegistry>()));
        output.Flush();
        return keymap.GetDiagnostics().Any(diagnostic => diagnostic.Severity == NotificationSeverity.Error) ? ExitCodes.Failure : ExitCodes.Success;
    }

    /**
    * <summary>
    * Prints the workspace's file, the configuration files, and their problems, for
    * --check-config: the workspace's settings file is read only in a workspace the user
    * trusts. Run after the host started, which opened the workspace and loaded the files.
    * </summary>
    * <param name="services">The started host's services.</param>
    * <param name="output">Where to print.</param>
    * <returns>1 when a file has an error, otherwise 0.</returns>
    */
    internal static int CheckConfig(IServiceProvider services, TextWriter output)
    {
        ConfigurationFiles files = services.GetRequiredService<ConfigurationFiles>();
        WorkspaceService workspace = services.GetRequiredService<WorkspaceService>();
        Colorscheme? scheme = services.GetRequiredService<ColorschemeService>().Scheme;
        IReadOnlyList<ConfigurationProblem> problems = [.. workspace.Problems, .. services.GetRequiredService<ConfigurationService>().GetProblems(), .. scheme?.Problems ?? []];
        if (workspace.IsWorkspace)
        {
            string trust = workspace.IsTrusted ? "trusted"
                : workspace.NeedsTrustAnswer ? "not trusted yet: termde asks when it opens the workspace"
                : "not trusted";
            output.WriteLine($"Workspace {workspace.Name}:");
            output.WriteLine($"  {files.Display(workspace.DefinitionFile)} ({trust})");
            output.WriteLine();
        }

        output.WriteLine("Configuration files:");
        output.WriteLine(Describe(files, files.UserFile, null));
        output.WriteLine(Describe(
            files,
            files.WorkspaceFile,
            !workspace.IsWorkspace ? "not read: the folder is not a workspace"
                : !workspace.IsTrusted ? "not read: the workspace is not trusted"
                : null));

        output.WriteLine();
        if (scheme is not null && scheme.Name != ThemeService.DefaultThemeName)
        {
            string where = scheme.Location is null ? "not found" : scheme.IsBundled ? "bundled" : scheme.Location;
            output.WriteLine($"Colorscheme {scheme.Name}: {where}{(scheme.IsUsable ? string.Empty : ", not used")}");
            output.WriteLine();
        }

        foreach (ConfigurationProblem problem in problems)
        {
            output.WriteLine(problem.ToString());
        }

        int errors = problems.Count(problem => problem.Severity == NotificationSeverity.Error);
        int warnings = problems.Count(problem => problem.Severity == NotificationSeverity.Warning);
        int notes = problems.Count - errors - warnings;
        if (problems.Count == 0)
        {
            output.WriteLine("No problems found.");
        }
        else
        {
            output.WriteLine();
            output.WriteLine(string.Join(", ", ((string?[])[Count(errors, "error"), Count(warnings, "warning"), Count(notes, "note")]).OfType<string>()) + ".");
        }

        output.Flush();
        return errors > 0 ? ExitCodes.Failure : ExitCodes.Success;
    }

    /**
    * <summary>
    * Describes a configuration file for --check-config: its name, and why it is not read
    * or that it does not exist.
    * </summary>
    * <param name="files">Names the file.</param>
    * <param name="file">The file.</param>
    * <param name="notRead">Why it is not read, or null when it is.</param>
    * <returns>The line, indented.</returns>
    */
    private static string Describe(ConfigurationFiles files, string file, string? notRead)
    {
        string? note = notRead ?? (File.Exists(file) ? null : "does not exist");
        return note is null ? $"  {files.Display(file)}" : $"  {files.Display(file)} ({note})";
    }

    /**
    * <summary>
    * Counts things in words, such as "2 errors".
    * </summary>
    * <param name="count">How many.</param>
    * <param name="noun">The thing, singular.</param>
    * <returns>The words, or null when there are none.</returns>
    */
    private static string? Count(int count, string noun)
    {
        return count switch
        {
            0 => null,
            1 => $"1 {noun}",
            _ => $"{count} {noun}s",
        };
    }

    /**
    * <summary>
    * Opens this run's log file. termde still runs without one, so a failure only prints a
    * warning; it stays readable after exit because the alternate screen keeps the shell's
    * screen as it was.
    * </summary>
    * <param name="logDirectory">The log directory.</param>
    * <param name="logLevel">The --log-level; no file is opened for none.</param>
    * <returns>The log provider, or null.</returns>
    */
    private static FileLoggerProvider? OpenLog(string logDirectory, LogLevel logLevel)
    {
        if (logLevel == LogLevel.None)
        {
            return null;
        }

        try
        {
            return LogFiles.Open(logDirectory, TimeProvider.System, Environment.ProcessId);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"termde: warning: no log file, {logDirectory} cannot be written: {exception.Message}");
            return null;
        }
    }

    /**
    * <summary>
    * Starts the host, runs the terminal frontend until it ends, and stops the host.
    * </summary>
    * <param name="host">The built host.</param>
    * <param name="options">The parsed command line, for the log.</param>
    * <param name="logFilePath">The log file, mentioned to the user after a crash; null without one.</param>
    * <param name="nextFolder">The folder to open next, when the user quit to open it; null otherwise, as after a signal or a closed terminal.</param>
    * <returns>The process exit code.</returns>
    */
    private static int RunHost(IHost host, CommandLineOptions options, string? logFilePath, out string? nextFolder)
    {
        nextFolder = null;
        ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(Program).FullName!);
        TermdeHostLifetime lifetime = host.Services.GetRequiredService<TermdeHostLifetime>();
        TerminalSession terminal = host.Services.GetRequiredService<TerminalSession>();
        IHostApplicationLifetime applicationLifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

        // Until the frontend's loop runs, what resumes after an await waits for it, as work posted does, instead of
        // changing the workbench from the thread pool while the hosted services start (findings/0045)
        SynchronizationContext? previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new EditorLoopSynchronizationContext(host.Services.GetRequiredService<EditorLoop>()));
        int exitCode;
        try
        {
            // Starting the host registers the termination signal handlers (TermdeHostLifetime)
            host.Start();
            LogStartup(logger, options);

            TerminalFrontend frontend = host.Services.GetRequiredService<TerminalFrontend>();
            FrontendExitReason reason = frontend.Run(applicationLifetime.ApplicationStopping);

            // However termde stopped, short of a crash, with the editors still open; only a workspace has a session
            host.Services.GetRequiredService<SessionService>().Save();
            exitCode = ChooseExitCode(reason, lifetime.ReceivedSignal);
            if (reason == FrontendExitReason.UserQuit && lifetime.ReceivedSignal is null)
            {
                nextFolder = host.Services.GetRequiredService<WorkspaceSwitch>().NextFolder;
            }
        }
        catch (Exception exception)
        {
            // The frontend already gave the terminal back if it got that far; this covers the rest
            terminal.Restore();
            LogCrashed(logger, exception);
            TellUser($"termde stopped because of an unexpected error: {exception.Message}");
            if (logFilePath is not null)
            {
                TellUser($"Details are in {logFilePath}");
            }

            exitCode = ExitCodes.Failure;
        }

        SynchronizationContext.SetSynchronizationContext(previousContext);
        host.StopAsync().GetAwaiter().GetResult();
        LogExiting(logger, exitCode);
        return exitCode;
    }

    /**
    * <summary>
    * Writes what this run started with to the log, for reading after a problem.
    * </summary>
    * <param name="logger">The log.</param>
    * <param name="options">The parsed command line.</param>
    */
    private static void LogStartup(ILogger logger, CommandLineOptions options)
    {
        if (!logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        string path = Path.GetFullPath(options.Path ?? ".");
        string configFile = options.ConfigFile ?? "(default)";
        string term = Environment.GetEnvironmentVariable("TERM") ?? "(unset)";
        LogStarting(logger, ProductInfo.Version, Environment.ProcessId, path, configFile, term, RuntimeInformation.OSDescription, RuntimeInformation.FrameworkDescription);
    }

    /**
    * <summary>
    * Writes a message to standard error after the terminal was given back. The terminal may
    * be gone by then (after a hang-up), so a failed write is ignored rather than turned into
    * a second crash.
    * </summary>
    * <param name="message">The message.</param>
    */
    private static void TellUser(string message)
    {
        try
        {
            Console.Error.WriteLine(message);
        }
        catch (IOException)
        {
            // Nobody is left to read it; the log file has the details
        }
    }

    /**
    * <summary>
    * Chooses the exit code once the frontend has ended.
    * </summary>
    * <param name="reason">Why the frontend ended.</param>
    * <param name="signal">The termination signal received, if any.</param>
    * <returns>128 plus the signal number after a signal, 1 when the terminal went away, otherwise 0.</returns>
    */
    internal static int ChooseExitCode(FrontendExitReason reason, TerminationSignal? signal)
    {
        if (signal is { } received)
        {
            return ExitCodes.ForSignal(received);
        }

        return reason == FrontendExitReason.TerminalClosed ? ExitCodes.Failure : ExitCodes.Success;
    }

    /**
    * <summary>Logs the start of a run.</summary>
    * <param name="logger">The log.</param>
    * <param name="version">termde's version.</param>
    * <param name="processId">The process id.</param>
    * <param name="path">The file or folder to open.</param>
    * <param name="configFile">The configuration file given with --config.</param>
    * <param name="term">The TERM environment variable.</param>
    * <param name="operatingSystem">The operating system.</param>
    * <param name="runtime">The .NET runtime.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "termde {Version} starting: process {ProcessId}, path {Path}, config {ConfigFile}, TERM {Term}, {OperatingSystem}, {Runtime}")]
    private static partial void LogStarting(ILogger logger, string version, int processId, string path, string configFile, string term, string operatingSystem, string runtime);

    /**
    * <summary>Logs an exception that ended the run.</summary>
    * <param name="logger">The log.</param>
    * <param name="exception">The exception.</param>
    */
    [LoggerMessage(Level = LogLevel.Critical, Message = "termde stopped because of an unexpected error")]
    private static partial void LogCrashed(ILogger logger, Exception exception);

    /**
    * <summary>Logs the end of a run.</summary>
    * <param name="logger">The log.</param>
    * <param name="exitCode">The exit code.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "termde exiting with code {ExitCode}")]
    private static partial void LogExiting(ILogger logger, int exitCode);
}
