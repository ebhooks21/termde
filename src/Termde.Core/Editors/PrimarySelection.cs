/**
* PrimarySelection.cs
* Author: Eric Hooks, 2026
* Purpose: The primary selection of X11 and Wayland, kept as their programs keep it: text
* selected with the mouse in an editor goes to it, and a middle click in an editor pastes
* it at the pointer, unless editor.primary-selection is off. While termde has the mouse,
* the terminal cannot do either itself.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Follows the workbench's mouse selections and middle clicks for the primary selection.
* Its handlers run on the loop thread, where the workbench raises its events, and they
* continue there after reading the primary selection.
* </summary>
*/
public sealed partial class PrimarySelection : IDisposable
{
    /** <summary>The workbench whose editors it follows.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The primary selection.</summary> */
    private readonly IClipboard _primary;

    /** <summary>Whether it is on.</summary> */
    private readonly ISettings _settings;

    /** <summary>Writes failures to the log.</summary> */
    private readonly ILogger<PrimarySelection> _logger;

    /** <summary>Stops waiting for the primary selection when termde ends.</summary> */
    private readonly CancellationTokenSource _stop = new();

    /** <summary>Guards the text waiting to be set and whether a write is under way.</summary> */
    private readonly Lock _gate = new();

    /** <summary>The newest selected text not yet written; null when none waits.</summary> */
    private string? _waiting;

    /** <summary>Whether a write is under way, which writes what waits when it is done.</summary> */
    private bool _writing;

    /** <summary>Whether a failure was logged as a warning; later ones are logged for debugging only.</summary> */
    private bool _warned;

    /**
    * <summary>
    * Starts following the workbench.
    * </summary>
    * <param name="workbench">The workbench.</param>
    * <param name="clipboards">The session's clipboards.</param>
    * <param name="settings">The settings, for editor.primary-selection.</param>
    * <param name="logger">The log.</param>
    */
    public PrimarySelection(Workbench workbench, Clipboards clipboards, ISettings settings, ILogger<PrimarySelection> logger)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(clipboards);
        _workbench = workbench;
        _primary = clipboards.PrimarySelection;
        _settings = settings;
        _logger = logger;
        _workbench.MouseSelectionEnded += OnMouseSelectionEnded;
        _workbench.EditorMiddleClicked += OnMiddleClicked;
    }

    /**
    * <summary>
    * Stops following the workbench, and stops waiting for the primary selection.
    * </summary>
    */
    public void Dispose()
    {
        _workbench.MouseSelectionEnded -= OnMouseSelectionEnded;
        _workbench.EditorMiddleClicked -= OnMiddleClicked;
        _stop.Cancel();
        _stop.Dispose();
    }

    /** <summary>Whether editor.primary-selection is on.</summary> */
    private bool IsOn => _settings.GetValue(EditorSettings.PrimarySelection);

    /**
    * <summary>
    * Puts the text a mouse selection left selected in the primary selection.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The editor.</param>
    */
    private void OnMouseSelectionEnded(object? sender, Editor editor)
    {
        Selection selected = editor.Selections.Primary;
        if (!IsOn || selected.IsCaret)
        {
            return;
        }

        string text = editor.Text.GetText(selected.Start, selected.End - selected.Start);
        lock (_gate)
        {
            _waiting = text;
            if (_writing)
            {
                return;
            }

            _writing = true;
        }

        _ = WriteWaitingAsync();
    }

    /**
    * <summary>
    * Writes the text that waits, then whatever was selected meanwhile, one write at a time,
    * so the newest selection is the one that stays.
    * </summary>
    * <returns>A task that completes when nothing waits.</returns>
    */
    private async Task WriteWaitingAsync()
    {
        while (true)
        {
            string text;
            lock (_gate)
            {
                if (_waiting is null)
                {
                    _writing = false;
                    return;
                }

                text = _waiting;
                _waiting = null;
            }

            try
            {
                await _primary.SetTextAsync(text, _stop.Token);
            }
            catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException or ObjectDisposedException)
            {
                LogFailure("set", exception);
            }
        }
    }

    /**
    * <summary>
    * Places the cursor where the middle button was pressed, and pastes the primary
    * selection there, as X11 and Wayland programs do.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="click">Where.</param>
    */
    private void OnMiddleClicked(object? sender, EditorClick click)
    {
        if (!IsOn)
        {
            return;
        }

        _workbench.Focus(WorkbenchRegion.Editor);
        click.Editor.Click(click.Column, click.Row);
        _ = PasteAsync(click.Editor);
    }

    /**
    * <summary>
    * Pastes the primary selection in an editor, if it is still open when the text arrives.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>A task that completes when the text is pasted.</returns>
    */
    private async Task PasteAsync(Editor editor)
    {
        string text;
        try
        {
            text = await _primary.GetTextAsync(_stop.Token);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException or ObjectDisposedException)
        {
            LogFailure("read", exception);
            return;
        }

        if (text.Length > 0 && _workbench.Editors.Contains(editor))
        {
            editor.InsertText(text);
        }
    }

    /**
    * <summary>
    * Logs a primary selection that could not be written or read: the first time as a
    * warning, then for debugging only, since every selection would repeat it.
    * </summary>
    * <param name="action">"set" or "read".</param>
    * <param name="exception">What went wrong.</param>
    */
    private void LogFailure(string action, Exception exception)
    {
        if (exception is OperationCanceledException or ObjectDisposedException)
        {
            return;
        }

        if (!_warned)
        {
            _warned = true;
            LogFailed(_primary.Name, action, exception.Message);
        }
        else if (_logger.IsEnabled(LogLevel.Debug))
        {
            LogFailedAgain(_primary.Name, action, exception.Message);
        }
    }

    /**
    * <summary>Logs the first failure.</summary>
    * <param name="clipboard">The primary selection's name.</param>
    * <param name="action">"set" or "read".</param>
    * <param name="message">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "The primary selection ({Clipboard}) could not be {Action}: {Message}")]
    private partial void LogFailed(string clipboard, string action, string message);

    /**
    * <summary>Logs a later failure.</summary>
    * <param name="clipboard">The primary selection's name.</param>
    * <param name="action">"set" or "read".</param>
    * <param name="message">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "The primary selection ({Clipboard}) could not be {Action}: {Message}")]
    private partial void LogFailedAgain(string clipboard, string action, string message);
}
