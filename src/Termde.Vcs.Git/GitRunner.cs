/**
* GitRunner.cs
* Author: Eric Hooks, 2026
* Purpose: Runs git to read a repository: never waiting for the user, never writing to the
* repository, and, where the user has not said they trust it, never running a program that the
* repository's own configuration names.
*/

using System.Text;
using Microsoft.Extensions.Logging;
using Termde.Core.Platform.Processes;
using Termde.Sdk.VersionControl;

namespace Termde.Vcs.Git;

/**
* <summary>
* Runs git's commands. Any thread may use it.
* </summary>
*/
public sealed partial class GitRunner(IProcessRunner processes, IProcessStarter starter, ILogger<GitRunner> logger)
{
    /** <summary>How long a command may take: a big repository's first status can take seconds.</summary> */
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    /** <summary>How long a command that changes the repository may take: hooks can run a whole test suite.</summary> */
    private static readonly TimeSpan ChangeTimeout = TimeSpan.FromHours(1);

    /**
    * <summary>
    * What a program that started termde, such as a hook of git's, says about its own repository,
    * and would win over the folder git is run in: taken out of every command's environment.
    * </summary>
    */
    private static readonly IReadOnlyDictionary<string, string?> Own = new Dictionary<string, string?>
    {
        ["GIT_DIR"] = null,
        ["GIT_WORK_TREE"] = null,
        ["GIT_INDEX_FILE"] = null,
        ["GIT_COMMON_DIR"] = null,
        ["GIT_OBJECT_DIRECTORY"] = null,
        ["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = null,
        ["GIT_NAMESPACE"] = null,
        ["GIT_PREFIX"] = null,
        ["GIT_CONFIG_PARAMETERS"] = null,
        ["GIT_CONFIG_COUNT"] = null,
    };

    /**
    * <summary>
    * The environment of every command that only reads.
    * </summary>
    */
    private static readonly IReadOnlyDictionary<string, string?> Reading = new Dictionary<string, string?>(Own)
    {
        // Without these, git status writes the index, and runs a hook when it does; a lock of its
        // own would also make a command the user runs meanwhile fail
        ["GIT_OPTIONAL_LOCKS"] = "0",

        // In a partial clone, a file that is not there is not downloaded
        ["GIT_NO_LAZY_FETCH"] = "1",
        ["GIT_TERMINAL_PROMPT"] = "0",
    };

    /** <summary>Whether git is not installed, so it is looked for, and said, only once.</summary> */
    private volatile bool _missing;

    /**
    * <summary>
    * Runs a command and reads what it prints as text.
    * </summary>
    * <param name="folder">The folder to run it in.</param>
    * <param name="arguments">The command and its arguments.</param>
    * <param name="configuration">Settings that win over the repository's, from <see cref="GetGuardAsync"/>; null for none.</param>
    * <param name="cancellationToken">Stops it.</param>
    * <returns>What it printed; null when git is missing, or the command failed.</returns>
    */
    public async Task<string?> ReadAsync(string folder, IReadOnlyList<string> arguments, IReadOnlyList<KeyValuePair<string, string>>? configuration, CancellationToken cancellationToken)
    {
        if (_missing)
        {
            return null;
        }

        ProcessRequest request = Request(folder, arguments, configuration);
        try
        {
            ProcessResult result = await processes.RunAsync(request, cancellationToken).ConfigureAwait(false);
            if (result.Succeeded)
            {
                return result.StandardOutput;
            }

            Log(request, result.StandardError);
        }
        catch (FileNotFoundException)
        {
            SayMissing();
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log(request, exception.Message);
        }

        return null;
    }

    /**
    * <summary>
    * Runs a command and reads what it prints as bytes, such as a file.
    * </summary>
    * <param name="folder">The folder to run it in.</param>
    * <param name="arguments">The command and its arguments.</param>
    * <param name="configuration">Settings that win over the repository's, from <see cref="GetGuardAsync"/>; null for none.</param>
    * <param name="cancellationToken">Stops it.</param>
    * <returns>What it printed; null when git is missing, or the command failed.</returns>
    */
    public async Task<byte[]?> ReadBytesAsync(string folder, IReadOnlyList<string> arguments, IReadOnlyList<KeyValuePair<string, string>>? configuration, CancellationToken cancellationToken)
    {
        if (_missing)
        {
            return null;
        }

        ProcessRequest request = Request(folder, arguments, configuration);
        string error = string.Empty;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(Timeout);
        try
        {
            IRunningProcess git = starter.Start(request, line => error = line);
            await using (git.ConfigureAwait(false))
            {
                git.Input.Close();
                using MemoryStream output = new();
                await git.Output.CopyToAsync(output, stop.Token).ConfigureAwait(false);
                if (await git.Exited.WaitAsync(stop.Token).ConfigureAwait(false) == 0)
                {
                    return output.ToArray();
                }
            }

            Log(request, error);
        }
        catch (FileNotFoundException)
        {
            SayMissing();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Log(request, "it took too long");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log(request, exception.Message);
        }

        return null;
    }

    /**
    * <summary>
    * Runs a command that changes the repository, as it would run in the user's shell, except
    * that it asks for passwords through termde.
    * </summary>
    * <param name="folder">The folder to run it in.</param>
    * <param name="arguments">The command and its arguments.</param>
    * <param name="input">What it reads from its standard input.</param>
    * <param name="asking">The variables that have it ask through termde (<see cref="GitAskpass.GetEnvironment"/>).</param>
    * <param name="cancellationToken">Stops it.</param>
    * <returns>How it went, with all it printed in the order it came.</returns>
    */
    public async Task<OperationResult> ChangeAsync(string folder, IReadOnlyList<string> arguments, string input, IReadOnlyDictionary<string, string?> asking, CancellationToken cancellationToken)
    {
        Dictionary<string, string?> environment = new(Own);
        foreach ((string name, string? value) in asking)
        {
            environment[name] = value;
        }

        ProcessRequest request = new() { FileName = "git", Arguments = arguments, WorkingDirectory = folder, Environment = environment, StandardInput = input, Timeout = ChangeTimeout };
        StringBuilder output = new();
        try
        {
            ProcessResult result = await processes.StreamAsync(
                request,
                line =>
                {
                    lock (output)
                    {
                        output.Append(line.Text).Append('\n');
                    }
                },
                cancellationToken).ConfigureAwait(false);
            lock (output)
            {
                return new OperationResult(result.Succeeded, output.ToString());
            }
        }
        catch (FileNotFoundException)
        {
            return new OperationResult(false, "git was not found\n");
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            lock (output)
            {
                return new OperationResult(false, output.Append(exception.Message).Append('\n').ToString());
            }
        }
    }

    /**
    * <summary>
    * Finds the settings that keep git from running what a repository's own configuration names
    * while it is read: the program that says which files changed, the filters files go
    * through, and hooks. Filters the user configured for themselves, such as Git LFS, still run.
    * </summary>
    * <param name="folder">A folder in the repository.</param>
    * <param name="cancellationToken">Stops it.</param>
    * <returns>The settings; null when the configuration cannot be read, so git must not be run.</returns>
    */
    public async Task<IReadOnlyList<KeyValuePair<string, string>>?> GetGuardAsync(string folder, CancellationToken cancellationToken)
    {
        List<KeyValuePair<string, string>> guard =
        [
            new("core.fsmonitor", "false"),
            new("core.hooksPath", "/dev/null"),
            new("safe.bareRepository", "explicit"),
        ];

        // Reading the configuration runs nothing. Each name comes after where it is from: "local", or "worktree"
        if (await ReadAsync(folder, ["config", "--list", "--name-only", "--show-scope", "--includes", "-z"], guard, cancellationToken).ConfigureAwait(false) is not { } output)
        {
            return null;
        }

        string[] fields = output.Split('\0');
        foreach (string filter in Enumerable.Range(0, fields.Length / 2)
            .Where(index => fields[2 * index] is "local" or "worktree" && fields[(2 * index) + 1].StartsWith("filter.", StringComparison.Ordinal))
            .Select(index => fields[(2 * index) + 1])
            .Select(name => name[..name.LastIndexOf('.')])
            .Distinct(StringComparer.Ordinal))
        {
            // An empty command is none; a filter that is required would be an error without one
            guard.AddRange([new($"{filter}.clean", ""), new($"{filter}.smudge", ""), new($"{filter}.process", ""), new($"{filter}.required", "false")]);
        }

        return guard;
    }

    /**
    * <summary>
    * Makes the request to run a command.
    * </summary>
    * <param name="folder">The folder to run it in.</param>
    * <param name="arguments">The command and its arguments.</param>
    * <param name="configuration">Settings that win over the repository's; null for none.</param>
    * <returns>The request.</returns>
    */
    private static ProcessRequest Request(string folder, IReadOnlyList<string> arguments, IReadOnlyList<KeyValuePair<string, string>>? configuration)
    {
        Dictionary<string, string?> environment = new(Reading);
        if (configuration is { Count: > 0 })
        {
            // Not with -c, which cannot name a setting with "=" in it
            environment["GIT_CONFIG_COUNT"] = configuration.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for (int index = 0; index < configuration.Count; index++)
            {
                environment[$"GIT_CONFIG_KEY_{index}"] = configuration[index].Key;
                environment[$"GIT_CONFIG_VALUE_{index}"] = configuration[index].Value;
            }
        }

        return new ProcessRequest { FileName = "git", Arguments = arguments, WorkingDirectory = folder, Environment = environment, Timeout = Timeout };
    }

    /**
    * <summary>
    * Logs a command that failed, as it does in a folder that is in no repository.
    * </summary>
    * <param name="request">The command.</param>
    * <param name="problem">What git said.</param>
    */
    private void Log(ProcessRequest request, string problem)
    {
        if (logger.IsEnabled(LogLevel.Debug))
        {
            string command = request.Describe();
            string folder = request.WorkingDirectory!;
            string said = problem.Trim();
            LogFailed(command, folder, said);
        }
    }

    /** <summary>Remembers, and says once, that git is not installed.</summary> */
    private void SayMissing()
    {
        if (!_missing)
        {
            _missing = true;
            LogMissing();
        }
    }

    /** <summary>Logs that git is not installed.</summary> */
    [LoggerMessage(Level = LogLevel.Information, Message = "git was not found; termde shows no branch and no changes")]
    private partial void LogMissing();

    /**
    * <summary>Logs a command that failed.</summary>
    * <param name="command">The command.</param>
    * <param name="folder">The folder it ran in.</param>
    * <param name="problem">What git said.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Command} failed in {Folder}: {Problem}")]
    private partial void LogFailed(string command, string folder, string problem);
}
