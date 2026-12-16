/**
* ConfigurationFiles.cs
* Author: Eric Hooks, 2026
* Purpose: Locates the folder termde opens (the workspace folder) and the user's and the
* workspace's configuration files, and names files the way the user knows them: in messages
* with ~ for the home folder, and in the status bar relative to the workspace folder.
*/

using Termde.Core.Files;

namespace Termde.Core.Configuration;

/**
* <summary>
* The configuration files termde reads.
* </summary>
* <param name="UserFile">The user's file: the one given with --config, or config.toml in the configuration folder.</param>
* <param name="WorkspaceFolder">The workspace folder: the folder termde opens, which is a workspace's root when it has a .termde/workspace.toml.</param>
* <param name="Home">The home folder, for shorter names in messages.</param>
*/
public sealed record ConfigurationFiles(string UserFile, string WorkspaceFolder, string Home)
{
    /** <summary>The name of the user's configuration file in the configuration folder.</summary> */
    public const string UserFileName = "config.toml";

    /** <summary>The workspace's configuration file, relative to the workspace folder.</summary> */
    public static readonly string WorkspaceFileName = Path.Combine(".termde", "settings.toml");

    /** <summary>The workspace's file: .termde/settings.toml in the workspace folder, which applies only in a workspace the user trusts.</summary> */
    public string WorkspaceFile => Path.Combine(WorkspaceFolder, WorkspaceFileName);

    /**
    * <summary>
    * Locates the files. The workspace folder is the folder termde opens: the path given
    * when it is a folder; for a file, the current folder when the file is in it, or else the
    * file's own folder; and the current folder when no path is given. So termde started in a
    * workspace's root opens the workspace, whether it is given a file of it or nothing.
    * </summary>
    * <param name="configFile">The file given with --config, or null.</param>
    * <param name="configDirectory">termde's configuration folder.</param>
    * <param name="path">The path given on the command line, or null.</param>
    * <param name="currentDirectory">The current folder.</param>
    * <param name="home">The home folder.</param>
    * <returns>The files, as full paths.</returns>
    */
    public static ConfigurationFiles Locate(string? configFile, string configDirectory, string? path, string currentDirectory, string home)
    {
        string user = Path.GetFullPath(configFile ?? Path.Combine(configDirectory, UserFileName), currentDirectory);
        return new ConfigurationFiles(user, FindWorkspaceFolder(path, currentDirectory), home);
    }

    /**
    * <summary>
    * Names a file for messages, writing the home folder as ~.
    * </summary>
    * <param name="file">The file, as a full path.</param>
    * <returns>The name.</returns>
    */
    public string Display(string file)
    {
        string home = Path.TrimEndingDirectorySeparator(Home);
        return home.Length > 1 && file.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? "~" + file[home.Length..]
            : file;
    }

    /**
    * <summary>
    * Names a file in the workspace by its path from the workspace folder, and any other as
    * <see cref="Display(string)"/> does.
    * </summary>
    * <param name="file">The file, as a full path.</param>
    * <returns>The name, such as "src/Program.cs".</returns>
    */
    public string DisplayInWorkspace(string file)
    {
        string folder = Path.TrimEndingDirectorySeparator(WorkspaceFolder);
        if (folder.Length == 0 || !file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return Display(file);
        }

        // A file named "~" in the workspace must not read as the home folder
        string inside = file[(folder.Length + 1)..];
        return inside.StartsWith('~') ? "." + Path.DirectorySeparatorChar + inside : inside;
    }

    /**
    * <summary>
    * Finds the workspace folder for a command-line path.
    * </summary>
    * <param name="path">The path, or null.</param>
    * <param name="currentDirectory">The current folder.</param>
    * <returns>The folder, as a full path.</returns>
    */
    private static string FindWorkspaceFolder(string? path, string currentDirectory)
    {
        if (string.IsNullOrEmpty(path))
        {
            return Path.GetFullPath(currentDirectory);
        }

        string full = Path.GetFullPath(path, currentDirectory);
        if (Directory.Exists(full))
        {
            return Path.TrimEndingDirectorySeparator(full);
        }

        // A file, or a new file to create, in the current folder opens that folder, as when no path is given
        string current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(currentDirectory));
        if (FilePaths.IsAtOrBelow(full, current))
        {
            return current;
        }

        // Elsewhere: its own folder, when that exists
        string? folder = Path.GetDirectoryName(full);
        return folder is not null && Directory.Exists(folder) ? folder : current;
    }
}
