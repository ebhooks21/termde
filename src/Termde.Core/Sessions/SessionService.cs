/**
* SessionService.cs
* Author: Eric Hooks, 2026
* Purpose: Saves the session as termde exits in a workspace, and restores it when termde opens
* that workspace again: each part's table in .termde/state/session.toml, a folder with a
* .gitignore of its own so the state is never committed. A plain folder has no session and
* opens fresh every time, as the design requires.
*/

using System.Text;
using Microsoft.Extensions.Logging;
using Termde.Core.Configuration;
using Termde.Core.Files;
using Termde.Sdk.Workspaces;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Serialization;

namespace Termde.Core.Sessions;

/**
* <summary>
* Writes and reads the session file of the workspace, handing each <see cref="ISessionPart"/>
* its table. Runs on the editor's loop thread: restoring as the host starts, saving once the
* frontend stopped, before the host does.
* </summary>
*/
public sealed partial class SessionService
{
    /** <summary>The session file's name in the state folder.</summary> */
    public const string FileName = "session.toml";

    /** <summary>The name of the state folder's own ignore file.</summary> */
    public const string GitIgnoreName = ".gitignore";

    /** <summary>The version of the file's layout; a file of another version is not restored.</summary> */
    public const int Version = 1;

    /** <summary>The largest session file read; a larger one was not written by termde, and is not restored.</summary> */
    public const long MaxFileSize = 1024 * 1024;

    /** <summary>The workspace's state folder, from its root: termde's own files about the workspace.</summary> */
    public static readonly string StateFolder = Path.Combine(".termde", "state");

    /** <summary>The key of the file's version.</summary> */
    private const string VersionKey = "version";

    /** <summary>What the session file says at its top.</summary> */
    private const string Comment = """
        The session termde restores when it opens this workspace again: its editors, its
        layout, and what the Explorer had expanded. termde writes this file as it exits.
        """;

    /** <summary>The state folder's ignore file: everything in the folder, itself too.</summary> */
    private const string GitIgnoreText = """
        # termde's own state for this workspace, never committed. termde writes this file.
        *

        """;

    /** <summary>Text written without a byte order mark, as TOML files are.</summary> */
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /** <summary>The workspace whose session it is.</summary> */
    private readonly IWorkspace _workspace;

    /** <summary>The parts, in the order they are restored.</summary> */
    private readonly ISessionPart[] _parts;

    /** <summary>Records sessions saved and restored, and files that cannot be.</summary> */
    private readonly ILogger<SessionService> _logger;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="workspace">The workspace whose session it is.</param>
    * <param name="parts">The parts, in the order they are restored.</param>
    * <param name="logger">The log.</param>
    * <exception cref="ArgumentException">Two parts have the same name.</exception>
    */
    public SessionService(IWorkspace workspace, IEnumerable<ISessionPart> parts, ILogger<SessionService> logger)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(parts);
        _workspace = workspace;
        _parts = [.. parts];
        _logger = logger;
        if (_parts.GroupBy(part => part.Name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            throw new ArgumentException($"Two session parts are named '{twice.Key}'.", nameof(parts));
        }
    }

    /** <summary>The workspace's session file; null in a plain folder, which has no session.</summary> */
    public string? SessionFile => _workspace.IsWorkspace ? Path.Combine(_workspace.Folder, StateFolder, FileName) : null;

    /**
    * <summary>
    * Restores the session, part by part, in a workspace with a session file. A file that
    * cannot be read, is not valid TOML, is too large, or is of another version is logged and
    * left alone, and termde opens fresh.
    * </summary>
    * <returns>True when a session was restored.</returns>
    */
    public bool Restore()
    {
        if (SessionFile is not { } file || Read(file) is not { } model)
        {
            return false;
        }

        foreach (ISessionPart part in _parts)
        {
            TomlTable table = model.TryGetValue(part.Name, out object? value) && value is TomlTable found ? found : new TomlTable();
            part.Restore(new SessionTable(table, _workspace.Folder));
        }

        LogRestored(file);
        return true;
    }

    /**
    * <summary>
    * Saves the session in a workspace: every part's table, written whole and atomically,
    * with the state folder and its ignore file made first when they are missing. A file
    * that cannot be written is logged; the session before it stays.
    * </summary>
    * <returns>True when the session was saved; false in a plain folder, and when it could not be.</returns>
    */
    public bool Save()
    {
        if (SessionFile is not { } file)
        {
            return false;
        }

        TomlTable model = new() { [VersionKey] = (long)Version };
        foreach (ISessionPart part in _parts)
        {
            TomlTable table = new();
            part.Save(new SessionTable(table, _workspace.Folder));
            if (table.Count > 0)
            {
                model[part.Name] = table;
            }
        }

        StringBuilder text = new();
        foreach (string line in Comment.Split('\n'))
        {
            text.Append("# ").Append(line).Append('\n');
        }

        text.Append('\n').Append(TomlSerializer.Serialize(model));
        byte[] bytes = Utf8.GetBytes(text.ToString());
        try
        {
            string folder = Path.GetDirectoryName(file)!;
            Directory.CreateDirectory(folder);
            string ignore = Path.Combine(folder, GitIgnoreName);
            if (!File.Exists(ignore))
            {
                File.WriteAllText(ignore, GitIgnoreText, Utf8);
            }

            SafeFileWriter.Write(file, stream => stream.Write(bytes));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCannotSave(file, exception.Message);
            return false;
        }

        LogSaved(file);
        return true;
    }

    /**
    * <summary>
    * Reads the session file's top table, logging why it cannot be used.
    * </summary>
    * <param name="file">The file.</param>
    * <returns>The table; null when there is no file, or it cannot be used.</returns>
    */
    private TomlTable? Read(string file)
    {
        string text;
        try
        {
            FileInfo info = new(file);
            if (!info.Exists)
            {
                return null;
            }

            if (info.Length > MaxFileSize || SpecialFiles.IsSpecial(file))
            {
                LogCannotRestore(file, $"It is not a file termde wrote: larger than {MaxFileSize} bytes, or not a file at all.");
                return null;
            }

            text = File.ReadAllText(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogCannotRestore(file, exception.Message);
            return null;
        }

        List<ConfigurationProblem> problems = [];
        if (!ConfigurationReader.TryParse(text, file, problems, out TomlTable model, out TomlMetadataStore _))
        {
            LogCannotRestore(file, problems.FirstOrDefault()?.ToString() ?? "It is not valid TOML.");
            return null;
        }

        if (!(model.TryGetValue(VersionKey, out object? version) && version is long number && number == Version))
        {
            LogCannotRestore(file, $"It is not of version {Version}, which this termde reads.");
            return null;
        }

        return model;
    }

    /**
    * <summary>Logs a session restored.</summary>
    * <param name="file">The session file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Restored the session from {File}")]
    private partial void LogRestored(string file);

    /**
    * <summary>Logs a session saved.</summary>
    * <param name="file">The session file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Saved the session to {File}")]
    private partial void LogSaved(string file);

    /**
    * <summary>Logs a session file that cannot be restored.</summary>
    * <param name="file">The session file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{File} cannot be restored, so termde opens fresh: {Problem}")]
    private partial void LogCannotRestore(string file, string problem);

    /**
    * <summary>Logs a session that cannot be saved.</summary>
    * <param name="file">The session file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot save the session to {File}: {Problem}")]
    private partial void LogCannotSave(string file, string problem);
}
