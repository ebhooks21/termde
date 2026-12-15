/**
* FreedesktopTrash.cs
* Author: Eric Hooks, 2026
* Purpose: Moves files and folders to the trash defined by the freedesktop.org Trash
* specification, which desktop file managers on Linux (Files, Dolphin, Thunar, Nemo) show
* and restore from.
*/

using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Termde.Core.Platform.Processes;
using Termde.Core.Platform.Unix;

namespace Termde.Core.Platform.Trash;

/**
* <summary>
* <see cref="ITrash"/> following the freedesktop.org Trash specification 1.0.
* <para>
* An item on the same file system as the home trash ($XDG_DATA_HOME/Trash) is moved there
* directly: an info file recording its original path and the deletion time is created in
* Trash/info, then the item is renamed into Trash/files under the same name. An item on
* another file system (a second disk, a USB stick) cannot be renamed into the home trash;
* the specification puts it in a trash directory at the top of its own file system, which
* gio(1) or trash-put(1) is asked to do. Without either, the move fails and the caller can
* offer to delete permanently.
* </para>
* </summary>
*/
public sealed partial class FreedesktopTrash : ITrash
{
    /**
    * <summary>
    * How long a trash helper may take. It renames or, at worst, copies within one file
    * system, so it can take a while for a large folder.
    * </summary>
    */
    public static readonly TimeSpan HelperTimeout = TimeSpan.FromMinutes(2);

    /** <summary>Permissions of the trash directories: the user's alone.</summary> */
    private const UnixFileMode PrivateDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /** <summary>The extension of info files.</summary> */
    private const string InfoExtension = ".trashinfo";

    /** <summary>The home trash: $XDG_DATA_HOME/Trash.</summary> */
    private readonly string _trashDirectory;

    /** <summary>Where trashed items go: Trash/files.</summary> */
    private readonly string _filesDirectory;

    /** <summary>Where info files go: Trash/info.</summary> */
    private readonly string _infoDirectory;

    /** <summary>Finds the trash helpers.</summary> */
    private readonly IExecutableLocator _locator;

    /** <summary>Runs the trash helpers.</summary> */
    private readonly IProcessRunner _runner;

    /** <summary>Gives the deletion time.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<FreedesktopTrash> _logger;

    /** <summary>Renames a path, returning 0 or an errno; replaceable so tests can simulate other file systems.</summary> */
    private readonly Func<string, string, int> _rename;

    /**
    * <summary>
    * Creates the trash for the user's data directory.
    * </summary>
    * <param name="baseDirectories">The user's XDG directories; the trash is in the data directory.</param>
    * <param name="locator">Finds the trash helpers.</param>
    * <param name="runner">Runs them.</param>
    * <param name="time">Gives the deletion time.</param>
    * <param name="logger">The log.</param>
    */
    public FreedesktopTrash(XdgBaseDirectories baseDirectories, IExecutableLocator locator, IProcessRunner runner, TimeProvider time, ILogger<FreedesktopTrash> logger)
        : this(baseDirectories, locator, runner, time, logger, UnixFileSystem.Rename)
    {
    }

    /**
    * <summary>
    * Creates the trash with a replacement for rename(2), for tests.
    * </summary>
    * <param name="baseDirectories">The user's XDG directories.</param>
    * <param name="locator">Finds the trash helpers.</param>
    * <param name="runner">Runs them.</param>
    * <param name="time">Gives the deletion time.</param>
    * <param name="logger">The log.</param>
    * <param name="rename">Renames a path, returning 0 or an errno.</param>
    */
    internal FreedesktopTrash(XdgBaseDirectories baseDirectories, IExecutableLocator locator, IProcessRunner runner, TimeProvider time, ILogger<FreedesktopTrash> logger, Func<string, string, int> rename)
    {
        ArgumentNullException.ThrowIfNull(baseDirectories);

        _trashDirectory = Path.Combine(baseDirectories.DataHome, "Trash");
        _filesDirectory = Path.Combine(_trashDirectory, "files");
        _infoDirectory = Path.Combine(_trashDirectory, "info");
        _locator = locator;
        _runner = runner;
        _time = time;
        _logger = logger;
        _rename = rename;
    }

    /** <inheritdoc/> */
    public async Task MoveToTrashAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        cancellationToken.ThrowIfCancellationRequested();

        // The item itself, even when it is a symbolic link (the link is trashed, not its target)
        string item = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Path.Exists(item))
        {
            throw new FileNotFoundException($"Nothing to move to the trash: {item} does not exist.", item);
        }

        if (IsSameOrInside(_trashDirectory, item) || IsSameOrInside(item, _trashDirectory))
        {
            throw new IOException($"{item} is the trash, is inside it, or contains it.");
        }

        CreateTrashDirectories();
        (string name, string infoFile) = ReserveName(item);

        int error = _rename(item, Path.Combine(_filesDirectory, name));
        if (error == 0)
        {
            LogTrashed(item, name);
            return;
        }

        File.Delete(infoFile);
        if (error == UnixFileSystem.CrossDeviceError)
        {
            await TrashWithHelperAsync(item, cancellationToken).ConfigureAwait(false);
            return;
        }

        string reason = Marshal.GetPInvokeErrorMessage(error);
        if (!Path.Exists(item))
        {
            throw new FileNotFoundException($"{item} disappeared before it could be moved to the trash.", item);
        }

        throw new IOException($"{item} could not be moved to the trash: {reason}.");
    }

    /**
    * <summary>
    * Escapes a path for the Path key of an info file: each segment percent-encoded as in a
    * URI path, with the slashes kept.
    * </summary>
    * <param name="path">The absolute path.</param>
    * <returns>The escaped path.</returns>
    */
    internal static string EscapePath(string path)
    {
        return string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
    }

    /**
    * <summary>
    * Checks whether a path is another path or lies inside it.
    * </summary>
    * <param name="path">The path to check.</param>
    * <param name="directory">The directory.</param>
    * <returns>True when <paramref name="path"/> is <paramref name="directory"/> or inside it.</returns>
    */
    private static bool IsSameOrInside(string path, string directory)
    {
        return path == directory || path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Creates Trash, Trash/files, and Trash/info if they are missing, readable by the user only.
    * </summary>
    */
    private void CreateTrashDirectories()
    {
        foreach (string directory in new[] { _trashDirectory, _filesDirectory, _infoDirectory })
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(directory);
            }
            else
            {
                Directory.CreateDirectory(directory, PrivateDirectory);
            }
        }
    }

    /**
    * <summary>
    * Chooses a name in the trash and claims it by creating its info file, which only
    * succeeds when the file does not exist yet, so two programs trashing at the same time
    * never pick the same name. The item's own name is tried first, then "name.2",
    * "name.3", and so on.
    * </summary>
    * <param name="item">The item's full path.</param>
    * <returns>The name and the info file created for it.</returns>
    */
    private (string Name, string InfoFile) ReserveName(string item)
    {
        string baseName = Path.GetFileName(item);
        string contents = string.Create(
            CultureInfo.InvariantCulture,
            $"[Trash Info]\nPath={EscapePath(item)}\nDeletionDate={_time.GetLocalNow():yyyy-MM-ddTHH:mm:ss}\n");

        for (int attempt = 1; ; attempt++)
        {
            string name = attempt == 1 ? baseName : string.Create(CultureInfo.InvariantCulture, $"{baseName}.{attempt}");
            string infoFile = Path.Combine(_infoDirectory, name + InfoExtension);

            // A file left in files/ without its info file is also taken
            if (Path.Exists(Path.Combine(_filesDirectory, name)))
            {
                continue;
            }

            try
            {
                using FileStream stream = new(infoFile, FileMode.CreateNew, FileAccess.Write);
                using StreamWriter writer = new(stream);
                writer.Write(contents);
                return (name, infoFile);
            }
            catch (IOException) when (File.Exists(infoFile))
            {
                // The name is in use: try the next one
            }
        }
    }

    /**
    * <summary>
    * Asks gio or trash-put to trash an item on another file system.
    * </summary>
    * <param name="item">The item's full path.</param>
    * <param name="cancellationToken">Stops waiting for the helper.</param>
    * <returns>A task that completes when the item is in the trash.</returns>
    */
    private async Task TrashWithHelperAsync(string item, CancellationToken cancellationToken)
    {
        ProcessRequest? request = null;
        if (_locator.Find("gio") is not null)
        {
            request = new ProcessRequest { FileName = "gio", Arguments = ["trash", "--", item] };
        }
        else if (_locator.Find("trash-put") is not null)
        {
            request = new ProcessRequest { FileName = "trash-put", Arguments = ["--", item] };
        }

        if (request is null)
        {
            throw new IOException($"{item} is on another file system than the trash, and no trash helper (gio or trash-put) is installed to trash it there.");
        }

        ProcessResult result;
        try
        {
            result = await _runner.RunAsync(request with { Timeout = HelperTimeout }, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new IOException($"{item} could not be moved to the trash by {request.FileName}: it did not finish in {HelperTimeout.TotalMinutes:0} minutes.", exception);
        }

        if (!result.Succeeded)
        {
            string reason = result.StandardError.Trim();
            throw new IOException($"{item} could not be moved to the trash by {request.FileName}: {(reason.Length > 0 ? reason : $"exit code {result.ExitCode}")}");
        }

        LogTrashedWithHelper(item, request.FileName);
    }

    /**
    * <summary>Logs an item moved to the home trash.</summary>
    * <param name="item">The item.</param>
    * <param name="name">Its name in the trash.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Moved {Item} to the trash as {Name}")]
    private partial void LogTrashed(string item, string name);

    /**
    * <summary>Logs an item trashed by a helper.</summary>
    * <param name="item">The item.</param>
    * <param name="helper">The helper.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Moved {Item} to the trash of its file system with {Helper}")]
    private partial void LogTrashedWithHelper(string item, string helper);
}
