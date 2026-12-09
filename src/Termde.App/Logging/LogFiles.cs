/**
* LogFiles.cs
* Author: Eric Hooks, 2026
* Purpose: Names and opens the log file for a run, and deletes old log files so the log
* directory does not grow without limit.
*/

using System.Globalization;

namespace Termde.App.Logging;

/**
* <summary>
* Manages the log directory: one file per run, named after the start time and process id
* (termde-20261208-211403-4242.log), keeping only the most recent runs.
* </summary>
*/
internal static class LogFiles
{
    /** <summary>How many log files are kept, including the current run's.</summary> */
    public const int FilesToKeep = 20;

    /** <summary>Matches every termde log file in the directory.</summary> */
    private const string FilePattern = "termde-*.log";

    /**
    * <summary>
    * Creates the log directory if needed, deletes the oldest log files so that
    * <see cref="FilesToKeep"/> remain with the new one, and opens the new file.
    * </summary>
    * <param name="directory">The log directory.</param>
    * <param name="timeProvider">Supplies the start time for the file name and the time stamps.</param>
    * <param name="processId">The process id, which makes the name unique.</param>
    * <returns>The provider writing the new file.</returns>
    * <exception cref="IOException">The directory or file cannot be created.</exception>
    * <exception cref="UnauthorizedAccessException">The directory or file cannot be written.</exception>
    */
    public static FileLoggerProvider Open(string directory, TimeProvider timeProvider, int processId)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        Directory.CreateDirectory(directory);
        DeleteOldFiles(directory, FilesToKeep - 1);
        return new FileLoggerProvider(NewFilePath(directory, timeProvider.GetLocalNow(), processId), timeProvider);
    }

    /**
    * <summary>
    * The path of the log file for a run.
    * </summary>
    * <param name="directory">The log directory.</param>
    * <param name="startTime">When the run started.</param>
    * <param name="processId">The run's process id.</param>
    * <returns>The file path.</returns>
    */
    public static string NewFilePath(string directory, DateTimeOffset startTime, int processId)
    {
        string name = string.Create(CultureInfo.InvariantCulture, $"termde-{startTime:yyyyMMdd-HHmmss}-{processId}.log");
        return Path.Combine(directory, name);
    }

    /**
    * <summary>
    * Deletes all but the newest log files. The names start with the start time, so sorting
    * them by name sorts them by age. A file that cannot be deleted (for example because
    * another termde still writes it on Windows) is left alone.
    * </summary>
    * <param name="directory">The log directory.</param>
    * <param name="keep">How many of the newest files to keep.</param>
    */
    public static void DeleteOldFiles(string directory, int keep)
    {
        IEnumerable<string> oldFiles = Directory.EnumerateFiles(directory, FilePattern)
            .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
            .Skip(keep);

        foreach (string file in oldFiles)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Keeping an old log is harmless
            }
        }
    }
}
