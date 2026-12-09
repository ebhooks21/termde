/**
* ConfigurationFiles.cs
* Author: Eric Hooks, 2026
* Purpose: Locates the user's and the workspace's configuration files and names them in
* messages the way the user knows them (with ~ for the home folder).
*/

namespace Termde.Core.Configuration;

/**
* <summary>
* The configuration files termde reads.
* </summary>
* <param name="UserFile">The user's file: the one given with --config, or config.toml in the configuration folder.</param>
* <param name="WorkspaceFile">The workspace's file: .termde/settings.toml in the workspace folder.</param>
* <param name="Home">The home folder, for shorter names in messages.</param>
*/
public sealed record ConfigurationFiles(string UserFile, string WorkspaceFile, string Home)
{
    /** <summary>The name of the user's configuration file in the configuration folder.</summary> */
    public const string UserFileName = "config.toml";

    /** <summary>The workspace's configuration file, relative to the workspace folder.</summary> */
    public static readonly string WorkspaceFileName = Path.Combine(".termde", "settings.toml");

    /**
    * <summary>
    * Locates the files. The workspace is, until workspaces exist (Phase 5), the folder
    * termde opens: the path given when it is a folder, the folder of a file, or the current
    * folder.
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
        string workspace = Path.Combine(FindWorkspaceFolder(path, currentDirectory), WorkspaceFileName);
        return new ConfigurationFiles(user, workspace, home);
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

        // A file, or a new file to create: its folder, when that exists
        string? folder = Path.GetDirectoryName(full);
        return folder is not null && Directory.Exists(folder) ? folder : Path.GetFullPath(currentDirectory);
    }
}
