/**
* CommandLineParser.cs
* Author: Eric Hooks, 2026
* Purpose: Reads termde's command-line arguments into CommandLineOptions, and holds the
* usage text printed by --help.
*/

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace Termde.App.CommandLine;

/**
* <summary>
* The outcome of parsing the command line: the options, or an error message for the user.
* </summary>
*/
internal sealed record CommandLineParseResult
{
    /**
    * <summary>
    * The options, when parsing succeeded.
    * </summary>
    */
    public CommandLineOptions? Options { get; private init; }

    /**
    * <summary>
    * What was wrong with the arguments, when parsing failed.
    * </summary>
    */
    public string? Error { get; private init; }

    /**
    * <summary>
    * True when the arguments were valid and <see cref="Options"/> is set.
    * </summary>
    */
    [MemberNotNullWhen(true, nameof(Options))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool Succeeded => Options is not null;

    /**
    * <summary>
    * Creates a successful result.
    * </summary>
    * <param name="options">The parsed options.</param>
    * <returns>The result.</returns>
    */
    public static CommandLineParseResult Success(CommandLineOptions options)
    {
        return new CommandLineParseResult { Options = options };
    }

    /**
    * <summary>
    * Creates a failed result.
    * </summary>
    * <param name="error">What was wrong, written for the user.</param>
    * <returns>The result.</returns>
    */
    public static CommandLineParseResult Failure(string error)
    {
        return new CommandLineParseResult { Error = error };
    }
}

/**
* <summary>
* Parses termde [options] [path...]. Options may be given before or after the paths, and a value
* may follow its option as the next argument (--log-level debug) or after an equals sign
* (--log-level=debug). When an option is given twice, the last one wins.
* </summary>
*/
internal static class CommandLineParser
{
    /**
    * <summary>
    * The text printed by termde --help.
    * </summary>
    */
    public const string Usage = """
        Usage: termde [options] [path...]

        termde is a keyboard-first IDE that runs in the terminal.

        Arguments:
          path                 Files to open, or a folder to open as the workspace
                               (default: the current folder; with files, the first one's folder)

        Options:
          --config <file>      Read settings from <file> instead of the user configuration file
          --check-config       Check the configuration files, print their problems, then exit
                               (exit code 1 if a file has an error)
          --log-level <level>  Least severe messages to write to the log: trace, debug,
                               information, warning, error, critical, or none
                               (default: information)
          --list-keys          Print the key bindings in effect and any problems with them,
                               then exit (exit code 1 if a binding has an error)
          --version            Print the version and exit
          -h, --help           Print this help and exit
          --                   Treat the arguments after it as paths, even if they start with "-"

        Settings are read from $XDG_CONFIG_HOME/termde/config.toml (default ~/.config/termde/config.toml),
        then from .termde/settings.toml in the folder opened, whose settings take precedence.
        Logs are written to $XDG_STATE_HOME/termde/logs (default ~/.local/state/termde/logs).
        """;

    /**
    * <summary>
    * The names --log-level accepts, matched without regard to case.
    * </summary>
    */
    private static readonly Dictionary<string, LogLevel> LogLevelNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["trace"] = LogLevel.Trace,
        ["debug"] = LogLevel.Debug,
        ["information"] = LogLevel.Information,
        ["info"] = LogLevel.Information,
        ["warning"] = LogLevel.Warning,
        ["warn"] = LogLevel.Warning,
        ["error"] = LogLevel.Error,
        ["critical"] = LogLevel.Critical,
        ["none"] = LogLevel.None,
    };

    /**
    * <summary>
    * Parses the arguments.
    * </summary>
    * <param name="args">The arguments, without the program name.</param>
    * <returns>The options, or an error message.</returns>
    */
    public static CommandLineParseResult Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        CommandLineOptions options = new();
        bool optionsEnded = false;

        for (int index = 0; index < args.Count; index++)
        {
            string argument = args[index];

            // A lone "-" is a path (by convention it can mean standard input), not an option
            bool isOption = !optionsEnded && argument.Length > 1 && argument[0] == '-';
            if (!isOption)
            {
                options = options with { Paths = [.. options.Paths, argument] };
                continue;
            }

            if (argument == "--")
            {
                optionsEnded = true;
                continue;
            }

            // Split "--name=value" into its name and inline value
            int equals = argument.IndexOf('=', StringComparison.Ordinal);
            string name = equals >= 0 ? argument[..equals] : argument;
            string? inlineValue = equals >= 0 ? argument[(equals + 1)..] : null;

            switch (name)
            {
                case "-h":
                case "--help":
                case "--version":
                case "--list-keys":
                case "--check-config":
                    if (inlineValue is not null)
                    {
                        return CommandLineParseResult.Failure($"{name} does not take a value");
                    }

                    options = name switch
                    {
                        "--version" => options with { ShowVersion = true },
                        "--list-keys" => options with { ListKeys = true },
                        "--check-config" => options with { CheckConfig = true },
                        _ => options with { ShowHelp = true },
                    };
                    break;

                case "--askpass":
                    // Not in the usage: for git and ssh, through termde-askpass
                    options = options with { Askpass = inlineValue ?? NextValue(args, ref index) ?? string.Empty };
                    break;

                case "--config":
                    string? file = inlineValue ?? NextValue(args, ref index);
                    if (string.IsNullOrEmpty(file))
                    {
                        return CommandLineParseResult.Failure("--config needs a file name");
                    }

                    options = options with { ConfigFile = file };
                    break;

                case "--log-level":
                    string? level = inlineValue ?? NextValue(args, ref index);
                    if (string.IsNullOrEmpty(level))
                    {
                        return CommandLineParseResult.Failure("--log-level needs a level: trace, debug, information, warning, error, critical, or none");
                    }

                    if (!LogLevelNames.TryGetValue(level, out LogLevel logLevel))
                    {
                        return CommandLineParseResult.Failure($"unknown log level '{level}'; use trace, debug, information, warning, error, critical, or none");
                    }

                    options = options with { LogLevel = logLevel };
                    break;

                default:
                    return CommandLineParseResult.Failure($"unknown option '{name}'");
            }
        }

        return CommandLineParseResult.Success(options);
    }

    /**
    * <summary>
    * Takes the argument after an option as its value.
    * </summary>
    * <param name="args">The arguments.</param>
    * <param name="index">The option's index; moved to the value when there is one.</param>
    * <returns>The value, or null when the option is the last argument.</returns>
    */
    private static string? NextValue(IReadOnlyList<string> args, ref int index)
    {
        if (index + 1 >= args.Count)
        {
            return null;
        }

        index++;
        return args[index];
    }
}
