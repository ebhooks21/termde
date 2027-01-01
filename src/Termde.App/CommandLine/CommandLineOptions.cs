/**
* CommandLineOptions.cs
* Author: Eric Hooks, 2026
* Purpose: The options termde was started with, as read from the command line.
*/

using Microsoft.Extensions.Logging;

namespace Termde.App.CommandLine;

/**
* <summary>
* The parsed command line: termde [options] [path...]. Registered in the service container
* so the features that use an option can read it.
* </summary>
*/
internal sealed record CommandLineOptions
{
    /**
    * <summary>
    * The files and folders to open, as given (relative paths are relative to the current
    * folder): each file opens in an editor, and the first path names the workspace, as
    * <see cref="Path"/> says.
    * </summary>
    */
    public IReadOnlyList<string> Paths { get; init; } = [];

    /**
    * <summary>
    * The path that names the workspace: the first one, a folder or a file in it; null to
    * open the current folder. Workspaces arrive in Phase 5.
    * </summary>
    */
    public string? Path => Paths.Count > 0 ? Paths[0] : null;

    /**
    * <summary>
    * The configuration file given with --config, used instead of the user configuration
    * file, or null for the default. Read by the configuration system (Phase 1).
    * </summary>
    */
    public string? ConfigFile { get; init; }

    /**
    * <summary>
    * The least severe log messages written to the log file (--log-level).
    * </summary>
    */
    public LogLevel LogLevel { get; init; } = LogLevel.Information;

    /**
    * <summary>
    * True when --version was given: print the version and exit.
    * </summary>
    */
    public bool ShowVersion { get; init; }

    /**
    * <summary>
    * True when --list-keys was given: print the key bindings in effect and exit.
    * </summary>
    */
    public bool ListKeys { get; init; }

    /**
    * <summary>
    * True when --check-config was given: check the configuration files, print their
    * problems, and exit.
    * </summary>
    */
    public bool CheckConfig { get; init; }

    /**
    * <summary>
    * The question of git or ssh given with --askpass: have the running termde ask it, print
    * the answer, and exit. Null when termde is not run for that.
    * </summary>
    */
    public string? Askpass { get; init; }

    /**
    * <summary>
    * True when -h or --help was given: print the usage and exit.
    * </summary>
    */
    public bool ShowHelp { get; init; }
}
