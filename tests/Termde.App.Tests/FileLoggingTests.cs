/**
* FileLoggingTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the log file: the line format, exceptions, writes after closing, the
* file name, and the cleanup that keeps only the most recent log files.
*/

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Termde.App.Logging;

namespace Termde.App.Tests;

/**
* <summary>
* Tests for <see cref="FileLoggerProvider"/>, <see cref="FileLogger"/>, and <see cref="LogFiles"/>.
* </summary>
*/
public sealed class FileLoggingTests : IDisposable
{
    /** <summary>A fixed point in time for the time stamps and file names.</summary> */
    private static readonly DateTimeOffset StartTime = new(2026, 12, 8, 21, 14, 3, 512, TimeSpan.Zero);

    /** <summary>A temporary log directory, deleted after each test.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-log-tests-").FullName;

    /** <summary>Supplies <see cref="StartTime"/> as the time.</summary> */
    private readonly FakeTimeProvider _time = new(StartTime);

    /**
    * <summary>
    * Sets the fake local time zone to UTC, so the tests do not depend on the machine's.
    * </summary>
    */
    public FileLoggingTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.Utc);
    }

    /**
    * <summary>
    * Deletes the temporary directory.
    * </summary>
    */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * A line holds the time stamp, a three-letter level, the category, and the message.
    * </summary>
    */
    [Fact]
    public void LineFormat()
    {
        string line = FileLoggerProvider.Format(StartTime, LogLevel.Warning, "Termde.Tui.TerminalFrontend", "Could not draw", null);

        Assert.Equal("2026-12-08 21:14:03.512 WRN Termde.Tui.TerminalFrontend: Could not draw\n", line);
    }

    /**
    * <summary>
    * Messages written through a logger end up in the file, with the exception on the lines
    * after the message.
    * </summary>
    */
    [Fact]
    public void LoggerWritesMessagesAndExceptions()
    {
        string file = Path.Combine(_folder, "test.log");
        using (FileLoggerProvider provider = new(file, _time))
        {
            ILogger logger = provider.CreateLogger("Termde.Test");
            Log(logger, LogLevel.Information, "first", null);
            Log(logger, LogLevel.Error, "second", new InvalidOperationException("the cause"));
        }

        string[] lines = File.ReadAllLines(file);
        Assert.Equal("2026-12-08 21:14:03.512 INF Termde.Test: first", lines[0]);
        Assert.Equal("2026-12-08 21:14:03.512 ERR Termde.Test: second", lines[1]);
        Assert.Equal("System.InvalidOperationException: the cause", lines[2]);
    }

    /**
    * <summary>
    * Messages logged after the file was closed (during process exit) are dropped without
    * an exception.
    * </summary>
    */
    [Fact]
    public void MessagesAfterDisposeAreDropped()
    {
        string file = Path.Combine(_folder, "test.log");
        FileLoggerProvider provider = new(file, _time);
        ILogger logger = provider.CreateLogger("Termde.Test");
        provider.Dispose();

        Log(logger, LogLevel.Critical, "too late", null);

        Assert.Empty(File.ReadAllText(file));
    }

    /**
    * <summary>
    * Log files are named after the start time and process id.
    * </summary>
    */
    [Fact]
    public void FileNameHoldsStartTimeAndProcessId()
    {
        Assert.Equal(Path.Combine(_folder, "termde-20261208-211403-4242.log"), LogFiles.NewFilePath(_folder, StartTime, 4242));
    }

    /**
    * <summary>
    * Opening the log creates the directory and the run's file.
    * </summary>
    */
    [Fact]
    public void OpenCreatesTheDirectoryAndFile()
    {
        string directory = Path.Combine(_folder, "state", "termde", "logs");

        using FileLoggerProvider provider = LogFiles.Open(directory, _time, 4242);

        Assert.Equal(LogFiles.NewFilePath(directory, StartTime, 4242), provider.FilePath);
        Assert.True(File.Exists(provider.FilePath));
    }

    /**
    * <summary>
    * Opening the log deletes the oldest files so that, with the new one,
    * <see cref="LogFiles.FilesToKeep"/> remain. Other files in the directory are left alone.
    * </summary>
    */
    [Fact]
    public void OpenKeepsOnlyTheNewestFiles()
    {
        for (int day = 1; day <= 25; day++)
        {
            File.WriteAllText(Path.Combine(_folder, $"termde-202611{day:00}-120000-100.log"), "old");
        }

        File.WriteAllText(Path.Combine(_folder, "notes.txt"), "not a log");

        using FileLoggerProvider provider = LogFiles.Open(_folder, _time, 4242);

        string[] logs = [.. Directory.GetFiles(_folder, "termde-*.log").Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        Assert.Equal(LogFiles.FilesToKeep, logs.Length);
        Assert.Equal("termde-20261107-120000-100.log", logs[0]);
        Assert.Equal(Path.GetFileName(provider.FilePath), logs[^1]);
        Assert.True(File.Exists(Path.Combine(_folder, "notes.txt")));
    }

    /**
    * <summary>
    * Logs a message through the logger interface, as the logging framework does.
    * </summary>
    * <param name="logger">The logger.</param>
    * <param name="level">The level.</param>
    * <param name="message">The message.</param>
    * <param name="exception">The exception, if any.</param>
    */
    private static void Log(ILogger logger, LogLevel level, string message, Exception? exception)
    {
        logger.Log(level, default, message, exception, (state, _) => state);
    }
}
