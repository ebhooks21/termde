/**
* FileLoggerProvider.cs
* Author: Eric Hooks, 2026
* Purpose: Writes log messages to one file per termde run. The terminal belongs to the
* renderer, so logs never go to the console.
*/

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Termde.App.Logging;

/**
* <summary>
* A logger provider that appends every message to a log file, one line per message plus
* the exception, if any, on the lines after it. Each message is flushed to the file before
* the call returns, so the log is complete up to the moment of a crash. Messages are filtered
* by level before they get here (see --log-level).
* </summary>
*/
internal sealed class FileLoggerProvider : ILoggerProvider
{
    /** <summary>Writes the file.</summary> */
    private readonly StreamWriter _writer;

    /** <summary>Keeps messages from different threads on separate lines.</summary> */
    private readonly Lock _writeLock = new();

    /** <summary>Supplies the time stamps.</summary> */
    private readonly TimeProvider _timeProvider;

    /** <summary>True once the file is closed; later messages are dropped.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Opens (or creates) the log file for appending.
    * </summary>
    * <param name="filePath">The log file.</param>
    * <param name="timeProvider">Supplies the time stamps.</param>
    * <exception cref="IOException">The file cannot be opened.</exception>
    * <exception cref="UnauthorizedAccessException">The file cannot be written.</exception>
    */
    public FileLoggerProvider(string filePath, TimeProvider timeProvider)
    {
        FilePath = filePath;
        _timeProvider = timeProvider;

        // Other programs may read the log while termde runs (for example tail -f)
        FileStream stream = new(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
    }

    /**
    * <summary>
    * The path of the log file.
    * </summary>
    */
    public string FilePath { get; }

    /**
    * <summary>
    * Creates a logger for a category (usually the name of the class that logs).
    * </summary>
    * <param name="categoryName">The category.</param>
    * <returns>The logger.</returns>
    */
    public ILogger CreateLogger(string categoryName)
    {
        return new FileLogger(categoryName, this);
    }

    /**
    * <summary>
    * Closes the log file.
    * </summary>
    */
    public void Dispose()
    {
        lock (_writeLock)
        {
            _disposed = true;
            _writer.Dispose();
        }
    }

    /**
    * <summary>
    * Formats one message the way it appears in the file, for example
    * "2026-12-08 21:14:03.512 INF Termde.Tui.TerminalFrontend: Terminal frontend started at 120x40".
    * </summary>
    * <param name="time">When the message was logged.</param>
    * <param name="level">Its level.</param>
    * <param name="category">Its category.</param>
    * <param name="message">The message text.</param>
    * <param name="exception">The exception logged with it, if any.</param>
    * <returns>The text, ending with a line break.</returns>
    */
    public static string Format(DateTimeOffset time, LogLevel level, string category, string message, Exception? exception)
    {
        StringBuilder entry = new();
        entry.Append(time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(' ')
            .Append(LevelLabel(level))
            .Append(' ')
            .Append(category)
            .Append(": ")
            .Append(message)
            .Append('\n');

        if (exception is not null)
        {
            entry.Append(exception).Append('\n');
        }

        return entry.ToString();
    }

    /**
    * <summary>
    * Writes one message. Called by <see cref="FileLogger"/> from any thread.
    * </summary>
    * <param name="level">Its level.</param>
    * <param name="category">Its category.</param>
    * <param name="message">The message text.</param>
    * <param name="exception">The exception logged with it, if any.</param>
    */
    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        lock (_writeLock)
        {
            if (_disposed)
            {
                return;
            }

            // Stamped inside the lock so the time stamps in the file never go backwards
            string entry = Format(_timeProvider.GetLocalNow(), level, category, message, exception);
            try
            {
                _writer.Write(entry);
            }
            catch (IOException)
            {
                // A full disk must not crash the editor; the message is lost
            }
        }
    }

    /**
    * <summary>
    * The three-letter label for a level, so the columns line up.
    * </summary>
    * <param name="level">The level.</param>
    * <returns>The label.</returns>
    */
    private static string LevelLabel(LogLevel level)
    {
        return level switch
        {
            LogLevel.Trace => "TRC",
            LogLevel.Debug => "DBG",
            LogLevel.Information => "INF",
            LogLevel.Warning => "WRN",
            LogLevel.Error => "ERR",
            LogLevel.Critical => "CRT",
            _ => "???",
        };
    }
}
