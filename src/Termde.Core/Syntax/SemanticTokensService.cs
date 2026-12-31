/**
* SemanticTokensService.cs
* Author: Eric Hooks, 2026
* Purpose: Takes what the names in the open files are from whoever knows, unless the user turned
* that off, and gives it to their buffers.
*/

using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Sdk.Configuration;
using Termde.Sdk.Events;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Themes;

namespace Termde.Core.Syntax;

/**
* <summary>
* Keeps the semantic tokens of the open buffers. It belongs to the editor loop. Make it before
* any editor, so it hears of each edit before the editors that draw it.
* </summary>
*/
public sealed class SemanticTokensService : ISemanticTokens, IDisposable
{
    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The settings.</summary> */
    private readonly ISettings _settings;

    /** <summary>What stops following the theme and the settings.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>The buffers followed, each with its handler of edits.</summary> */
    private readonly Dictionary<EditorBuffer, EventHandler<TextChangeSet>> _followed = [];

    /** <summary>The styles of the theme in use.</summary> */
    private SyntaxStyles _styles;

    /** <summary>Whether <see cref="Dispose"/> has run.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the service, with no tokens.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <param name="settings">The settings.</param>
    * <param name="themes">The theme in use.</param>
    * <param name="events">Says when the theme or a setting changes.</param>
    */
    public SemanticTokensService(BufferManager buffers, ISettings settings, IThemeService themes, IEventBus events)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(themes);
        ArgumentNullException.ThrowIfNull(events);
        _buffers = buffers;
        _settings = settings;
        _styles = new SyntaxStyles(themes.Current);
        foreach (EditorBuffer buffer in buffers.Buffers)
        {
            Follow(buffer);
        }

        _buffers.Changed += OnBufferChanged;
        _subscriptions = [events.Subscribe<ThemeChanged>(OnThemeChanged), events.Subscribe<ConfigurationChanged>(OnConfigurationChanged)];
    }

    /** <inheritdoc/> */
    public event EventHandler? WantedChanged;

    /** <inheritdoc/> */
    public bool IsWanted(string path)
    {
        return _buffers.Find(path) is { } buffer && IsWanted(buffer);
    }

    /** <inheritdoc/> */
    public void Replace(string owner, string path, ITextSnapshot text, IReadOnlyList<SemanticToken> tokens)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        ArgumentNullException.ThrowIfNull(tokens);
        if (_disposed || _buffers.Find(path) is not { } buffer || !ReferenceEquals(buffer.Text.Current, text) || !IsWanted(buffer))
        {
            return;
        }

        SemanticHighlight highlight = buffer.Semantics ?? new SemanticHighlight(text);
        if (highlight.Replace(owner, tokens))
        {
            Set(buffer, highlight);
        }
    }

    /** <inheritdoc/> */
    public void Remove(string owner, string? path = null)
    {
        foreach (EditorBuffer buffer in path is null ? _buffers.Buffers : _buffers.Find(path) is { } found ? [found] : [])
        {
            if (buffer.Semantics is { } highlight && highlight.Replace(owner, []))
            {
                Set(buffer, highlight);
            }
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _buffers.Changed -= OnBufferChanged;
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        foreach ((EditorBuffer buffer, EventHandler<TextChangeSet> handler) in _followed)
        {
            buffer.Text.Changed -= handler;
            buffer.Semantics = null;
        }

        _followed.Clear();
    }

    /**
    * <summary>
    * Gives a buffer its tokens, and has it drawn again.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="highlight">The tokens; null for none.</param>
    */
    private void Set(EditorBuffer buffer, SemanticHighlight? highlight)
    {
        if (buffer.Semantics is null && highlight is null)
        {
            return;
        }

        buffer.SemanticStyles = _styles;
        buffer.Semantics = highlight is { IsEmpty: false } ? highlight : null;
        buffer.RaiseHighlightingChanged(new SyntaxLinesChanged(0, int.MaxValue));
    }

    /**
    * <summary>
    * Whether the user has tokens drawn in a buffer.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>What the setting says for its file type.</returns>
    */
    private bool IsWanted(EditorBuffer buffer)
    {
        return _settings.GetValue(EditorSettings.SemanticColors, buffer.FileType);
    }

    /**
    * <summary>
    * Follows a buffer opened, and lets go of one closed. One with another path or file type is
    * another file to those who know it, so what they said is forgotten.
    * </summary>
    * <param name="sender">The buffer manager.</param>
    * <param name="change">The change.</param>
    */
    private void OnBufferChanged(object? sender, BufferChange change)
    {
        switch (change.Kind)
        {
            case BufferChangeKind.Opened:
                Follow(change.Buffer);
                break;
            case BufferChangeKind.PathChanged or BufferChangeKind.FileTypeChanged:
                Set(change.Buffer, null);
                break;
            case BufferChangeKind.Closed when _followed.Remove(change.Buffer, out EventHandler<TextChangeSet>? handler):
                change.Buffer.Text.Changed -= handler;
                change.Buffer.Semantics = null;
                break;
            default:
                break;
        }
    }

    /**
    * <summary>
    * Moves a buffer's tokens with its edits from now on.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Follow(EditorBuffer buffer)
    {
        EventHandler<TextChangeSet> handler = (_, changes) => buffer.Semantics?.Apply(changes);
        if (_followed.TryAdd(buffer, handler))
        {
            buffer.Text.Changed += handler;
        }
    }

    /**
    * <summary>
    * Draws the tokens in the styles of the new theme.
    * </summary>
    * <param name="change">The change.</param>
    */
    private void OnThemeChanged(ThemeChanged change)
    {
        _styles = new SyntaxStyles(change.Theme);
        foreach (EditorBuffer buffer in _followed.Keys)
        {
            Set(buffer, buffer.Semantics);
        }
    }

    /**
    * <summary>
    * Takes the tokens away where they were turned off, and says that others may be wanted.
    * </summary>
    * <param name="change">The settings changed.</param>
    */
    private void OnConfigurationChanged(ConfigurationChanged change)
    {
        foreach (EditorBuffer buffer in _followed.Keys.Where(buffer => !IsWanted(buffer)))
        {
            Set(buffer, null);
        }

        WantedChanged?.Invoke(this, EventArgs.Empty);
    }
}
