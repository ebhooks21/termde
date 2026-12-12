/**
* GitIgnoreChecker.cs
* Author: Eric Hooks, 2026
* Purpose: Asks git which entries of a folder it ignores, so the Explorer can dim or hide
* them: "git check-ignore", run in the folder with the entries' names on its input, which
* reads every .gitignore, .git/info/exclude, and the user's excludes file exactly as git
* does. Phase 10's git support may take this over.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Platform.Processes;

namespace Termde.Core.Explorer;

/**
* <summary>
* Finds the entries of a folder that git ignores.
* </summary>
*/
public interface IGitIgnoreChecker
{
    /**
    * <summary>
    * Finds which of a folder's entries git ignores, by their names or because the folder, or
    * one above it, is ignored. Files git tracks are never ignored, even when a pattern
    * matches them, as git treats them.
    * </summary>
    * <param name="folder">The folder's full path.</param>
    * <param name="names">The names of entries in it.</param>
    * <param name="cancellationToken">Stops asking.</param>
    * <returns>The names git ignores; none when the folder is not in a repository, or git is not installed or fails.</returns>
    */
    Task<IReadOnlySet<string>> GetIgnoredAsync(string folder, IReadOnlyList<string> names, CancellationToken cancellationToken);
}

/**
* <summary>
* Finds ignored entries with "git check-ignore -z --stdin", run in the folder: names go in
* and the ignored ones come out, each ending in a NUL, so any name passes unquoted, and
* starting with ./, so git does not read a name such as ":(x)" as a pattern. Exit code 0
* means some are ignored, 1 none, and 128 that the folder is not in a repository. Opening a
* folder must not run its code, so the repository's fsmonitor hook, which git would run, is
* turned off, and a bare repository inside another folder is not used (findings/0039).
* </summary>
* <param name="processes">Runs git.</param>
* <param name="logger">Records git being missing, once, and its failures.</param>
*/
public sealed partial class GitIgnoreChecker(IProcessRunner processes, ILogger<GitIgnoreChecker> logger) : IGitIgnoreChecker
{
    /** <summary>Goes before each name given to git, and comes back with it.</summary> */
    private const string Here = "./";

    /** <summary>The longest git may take for one folder.</summary> */
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /** <summary>Nothing ignored.</summary> */
    private static readonly IReadOnlySet<string> None = new HashSet<string>();

    /** <summary>Set when git was not found, so it is not looked for again.</summary> */
    private volatile bool _missing;

    /** <inheritdoc/> */
    public async Task<IReadOnlySet<string>> GetIgnoredAsync(string folder, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        if (_missing || names.Count == 0)
        {
            return None;
        }

        ProcessRequest request = new()
        {
            FileName = "git",
            Arguments = ["-c", "core.fsmonitor=false", "-c", "safe.bareRepository=explicit", "check-ignore", "-z", "--stdin"],
            WorkingDirectory = folder,
            StandardInput = string.Concat(names.Select(name => Here + name + '\0')),
            Timeout = Timeout,
        };
        ProcessResult result;
        try
        {
            result = await processes.RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            _missing = true;
            LogGitMissing();
            return None;
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogFailed(folder, exception.Message);
            return None;
        }

        // 1: none ignored; 128: not in a repository (or the folder went)
        if (result.ExitCode != 0)
        {
            if (result.ExitCode is not 1 and not 128)
            {
                LogFailed(folder, result.StandardError.Trim());
            }

            return None;
        }

        return result.StandardOutput
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(path => path[Here.Length..])
            .ToHashSet(StringComparer.Ordinal);
    }

    /**
    * <summary>
    * Logs that git is not installed, so nothing is shown as ignored.
    * </summary>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "git was not found; the Explorer shows no files as ignored")]
    private partial void LogGitMissing();

    /**
    * <summary>
    * Logs git failing for a folder.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="problem">What went wrong.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "git check-ignore failed in {Folder}: {Problem}")]
    private partial void LogFailed(string folder, string problem);
}
