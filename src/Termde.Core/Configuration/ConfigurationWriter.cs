/**
* ConfigurationWriter.cs
* Author: Eric Hooks, 2026
* Purpose: Writes a setting into the user's or the workspace's configuration file, as a
* settings editor asks: the file is read, the one key changed in its text, and the text
* written safely, one change at a time and off the editor's loop; then the files are read
* again, so the setting comes in by the same road as after a hand edit. A file that is not
* valid TOML, or not UTF-8 text, is never written over.
*/

using System.Text;
using Microsoft.Extensions.Logging;
using Termde.Core.Files;
using Termde.Sdk.Configuration;

namespace Termde.Core.Configuration;

/**
* <summary>
* Writes settings into the configuration files. Changes are made in the order asked, each
* reading the file as it is then, so a hand edit made meanwhile is kept. A file and its
* folder are created when needed; a file that exists keeps its byte order mark, its line
* breaks, and, as <see cref="SafeFileWriter"/> writes it, its permissions and the link that
* leads to it.
* </summary>
*/
public sealed partial class ConfigurationWriter : IDisposable
{
    /** <summary>The byte order mark a UTF-8 file may start with.</summary> */
    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /** <summary>Reads UTF-8 strictly, so a file in another encoding is left alone rather than spoiled.</summary> */
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /** <summary>Names the files, and reads them again after a change.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<ConfigurationWriter> _logger;

    /** <summary>Lets one change through at a time, in the order asked.</summary> */
    private readonly SemaphoreSlim _gate = new(1, 1);

    /**
    * <summary>
    * Creates the writer.
    * </summary>
    * <param name="configuration">Names the files, and reads them again after a change.</param>
    * <param name="logger">The log.</param>
    */
    public ConfigurationWriter(ConfigurationService configuration, ILogger<ConfigurationWriter> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    /**
    * <summary>
    * Sets a setting's value in a layer's file, or takes the setting out of it, so a lower
    * layer's value applies; when the file changed, the files are read again, and the new value
    * applies on the editor's loop, announced as after a hand edit. Safe to call from any
    * thread.
    * </summary>
    * <param name="layer">The user or workspace layer.</param>
    * <param name="setting">The setting.</param>
    * <param name="value">The value, of the setting's type and accepted by it; null to take the setting out.</param>
    * <param name="cancellationToken">Cancels the wait for changes asked before.</param>
    * <returns>How it went: changed, already so, or why the file was left alone.</returns>
    * <exception cref="ArgumentException">The layer is the default layer, which no file sets.</exception>
    */
    public async Task<ConfigurationEdit> SetAsync(ConfigurationLayer layer, SettingDefinition setting, object? value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setting);
        string path = _configuration.GetFile(layer);
        string location = _configuration.GetLocation(layer);
        if (value is not null && !setting.TryConvert(value, out _, out string problem))
        {
            return new ConfigurationEdit(ConfigurationEditOutcome.Failed, string.Empty, $"{setting.Key} {problem}.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Write(path, location, setting.Key, value), CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _gate.Dispose();
    }

    /**
    * <summary>
    * Reads a file, changes the key in its text, writes it, and reads the files again.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="location">The file as messages name it.</param>
    * <param name="key">The setting's key.</param>
    * <param name="value">The value; null to take the key out.</param>
    * <returns>How it went.</returns>
    */
    private ConfigurationEdit Write(string path, string location, string key, object? value)
    {
        ConfigurationEdit edit;
        try
        {
            if (!TryRead(path, out string? text, out bool hasByteOrderMark, out string? unreadable))
            {
                edit = new ConfigurationEdit(ConfigurationEditOutcome.Failed, string.Empty, unreadable);
            }
            else
            {
                edit = ConfigurationFileEditor.Set(text, key, value);
                if (edit.Outcome == ConfigurationEditOutcome.Changed)
                {
                    byte[] contents = StrictUtf8.GetBytes(edit.Text);
                    SafeFileWriter.Write(path, stream =>
                    {
                        if (hasByteOrderMark)
                        {
                            stream.Write(ByteOrderMark);
                        }

                        stream.Write(contents);
                    });
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            edit = new ConfigurationEdit(ConfigurationEditOutcome.Failed, string.Empty, exception.Message);
        }

        switch (edit.Outcome)
        {
            case ConfigurationEditOutcome.Changed:
                LogChanged(value is null ? "Took out" : "Set", key, location);
                _configuration.Reload();
                break;
            case ConfigurationEditOutcome.InvalidFile:
            case ConfigurationEditOutcome.Failed:
                LogNotChanged(key, location, edit.Problem ?? string.Empty);
                break;
        }

        return edit;
    }

    /**
    * <summary>
    * Reads a configuration file as UTF-8 text.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="text">Its text without a byte order mark; null when it does not exist.</param>
    * <param name="hasByteOrderMark">True when it starts with one.</param>
    * <param name="problem">Why it is left alone, when it is not a file of UTF-8 text.</param>
    * <returns>False when it is left alone.</returns>
    */
    private static bool TryRead(string path, out string? text, out bool hasByteOrderMark, out string? problem)
    {
        text = null;
        hasByteOrderMark = false;
        problem = null;
        if (!File.Exists(path))
        {
            return true;
        }

        // Reading a pipe waits for a program to write to it
        if (SpecialFiles.IsSpecial(path))
        {
            problem = "It is a pipe, a socket, or a device, not a file with text.";
            return false;
        }

        byte[] bytes = File.ReadAllBytes(path);
        hasByteOrderMark = bytes.AsSpan().StartsWith(ByteOrderMark);
        int start = hasByteOrderMark ? ByteOrderMark.Length : 0;
        try
        {
            text = StrictUtf8.GetString(bytes, start, bytes.Length - start);
            return true;
        }
        catch (DecoderFallbackException)
        {
            problem = "It is not UTF-8 text, which TOML files are: edit the file.";
            return false;
        }
    }

    /**
    * <summary>Logs a setting written.</summary>
    * <param name="action">"Set" or "Took out".</param>
    * <param name="key">The setting's key.</param>
    * <param name="location">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "{Action} {Key} in {Location}")]
    private partial void LogChanged(string action, string key, string location);

    /**
    * <summary>Logs a setting not written.</summary>
    * <param name="key">The setting's key.</param>
    * <param name="location">The file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Did not change {Key} in {Location}: {Problem}")]
    private partial void LogNotChanged(string key, string location, string problem);
}
