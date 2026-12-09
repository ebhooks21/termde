/**
* FileLogger.cs
* Author: Eric Hooks, 2026
* Purpose: The logger handed to each category by FileLoggerProvider; it formats the message
* and passes it on to the provider's file.
*/

using Microsoft.Extensions.Logging;

namespace Termde.App.Logging;

/**
* <summary>
* Logs one category's messages to the provider's file. Scopes are not recorded.
* </summary>
*/
internal sealed class FileLogger : ILogger
{
    /** <summary>The category written on every line.</summary> */
    private readonly string _category;

    /** <summary>The provider that owns the file.</summary> */
    private readonly FileLoggerProvider _provider;

    /**
    * <summary>
    * Creates the logger.
    * </summary>
    * <param name="category">The category written on every line.</param>
    * <param name="provider">The provider that owns the file.</param>
    */
    public FileLogger(string category, FileLoggerProvider provider)
    {
        _category = category;
        _provider = provider;
    }

    /**
    * <summary>
    * Scopes are not recorded, so this returns nothing to dispose.
    * </summary>
    * <typeparam name="TState">The scope state type.</typeparam>
    * <param name="state">The scope state.</param>
    * <returns>Null.</returns>
    */
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    /**
    * <summary>
    * Every level except None is written; the logging framework applies --log-level first.
    * </summary>
    * <param name="logLevel">The level.</param>
    * <returns>True unless the level is None.</returns>
    */
    public bool IsEnabled(LogLevel logLevel)
    {
        return logLevel != LogLevel.None;
    }

    /**
    * <summary>
    * Formats the message and writes it to the file.
    * </summary>
    * <typeparam name="TState">The message state type.</typeparam>
    * <param name="logLevel">The level.</param>
    * <param name="eventId">The event id (not written).</param>
    * <param name="state">The message state.</param>
    * <param name="exception">The exception logged with the message, if any.</param>
    * <param name="formatter">Turns the state into the message text.</param>
    */
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        if (!IsEnabled(logLevel))
        {
            return;
        }

        _provider.Write(logLevel, _category, formatter(state, exception), exception);
    }
}
