/**
* SyntaxService.cs
* Author: Eric Hooks, 2026
* Purpose: Gives each open buffer the highlighter and the language configuration of its file
* type, keeps the highlighter in step with the buffer's edits and the theme, and has it work
* through the lines not shown in short turns on the editor loop, so keys are answered between
* them. A language's first file is shown without colors until its grammar is loaded, on
* another thread.
*/

using System.Diagnostics;
using Termde.Core.Buffers;
using Termde.Core.Languages;
using Termde.Sdk.Events;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Themes;
using Termde.Sdk.Threading;
using TextMateSharp.Grammars;

namespace Termde.Core.Syntax;

/**
* <summary>
* Highlights the open buffers. It belongs to the editor loop, like the buffers. Make it before
* any editor, so it hears of each edit before the editors that draw it.
* </summary>
*/
public sealed class SyntaxService : IDisposable
{
    /** <summary>How long one turn on the loop tokenizes.</summary> */
    private static readonly TimeSpan TurnBudget = TimeSpan.FromMilliseconds(8);

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The grammars.</summary> */
    private readonly TextMateGrammars _grammars;

    /** <summary>The languages, for their configurations.</summary> */
    private readonly LanguageRegistry _languages;

    /** <summary>The theme in use.</summary> */
    private readonly IThemeService _themes;

    /** <summary>The editor loop.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>What stops following the theme.</summary> */
    private readonly IDisposable _themeSubscription;

    /** <summary>The buffers followed, each with its handler of edits.</summary> */
    private readonly Dictionary<EditorBuffer, EventHandler<TextChangeSet>> _followed = [];

    /** <summary>Whether a turn waits on the loop.</summary> */
    private bool _scheduled;

    /** <summary>Whether <see cref="Dispose"/> has run.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Starts highlighting the buffers.
    * </summary>
    * <param name="buffers">The buffers.</param>
    * <param name="grammars">The grammars.</param>
    * <param name="languages">The languages.</param>
    * <param name="themes">The theme in use.</param>
    * <param name="events">Says when the theme changes.</param>
    * <param name="loop">The editor loop.</param>
    */
    public SyntaxService(BufferManager buffers, TextMateGrammars grammars, LanguageRegistry languages, IThemeService themes, IEventBus events, IEditorLoop loop)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(events);
        _buffers = buffers;
        _grammars = grammars;
        _languages = languages;
        _themes = themes;
        _loop = loop;
        foreach (EditorBuffer buffer in buffers.Buffers)
        {
            Follow(buffer);
        }

        _buffers.Changed += OnBufferChanged;
        _themeSubscription = events.Subscribe<ThemeChanged>(OnThemeChanged);
    }

    /**
    * <summary>
    * Stops highlighting the buffers.
    * </summary>
    */
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _buffers.Changed -= OnBufferChanged;
        _themeSubscription.Dispose();
        foreach (EditorBuffer buffer in _followed.Keys.ToList())
        {
            Unfollow(buffer);
        }
    }

    /**
    * <summary>
    * Follows a buffer opened, gives one whose file type changed the new type's highlighter,
    * and lets go of one closed.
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
            case BufferChangeKind.FileTypeChanged:
                SetLanguage(change.Buffer);
                break;
            case BufferChangeKind.Closed:
                Unfollow(change.Buffer);
                break;
        }
    }

    /**
    * <summary>
    * Starts following a buffer.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Follow(EditorBuffer buffer)
    {
        EventHandler<TextChangeSet> handler = (_, changes) =>
        {
            buffer.Highlighter?.Apply(changes);
            Schedule();
        };
        if (_followed.TryAdd(buffer, handler))
        {
            buffer.Text.Changed += handler;
            SetLanguage(buffer);
        }
    }

    /**
    * <summary>
    * Stops following a buffer.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void Unfollow(EditorBuffer buffer)
    {
        if (_followed.Remove(buffer, out EventHandler<TextChangeSet>? handler))
        {
            buffer.Text.Changed -= handler;
            buffer.Highlighter = null;
        }
    }

    /**
    * <summary>
    * Gives a buffer the configuration of its file type's language, and its highlighter, or
    * none until the grammar is loaded.
    * </summary>
    * <param name="buffer">The buffer.</param>
    */
    private void SetLanguage(EditorBuffer buffer)
    {
        string language = buffer.FileType.Id;
        buffer.Language = _languages.GetConfiguration(language);
        Task<IGrammar?> loading = _grammars.GetAsync(language, buffer.Text.Current);
        if (loading.IsCompletedSuccessfully)
        {
            SetGrammar(buffer, loading.Result);
            return;
        }

        SetGrammar(buffer, grammar: null);
        _ = loading.ContinueWith(
            loaded => _loop.Post(() =>
            {
                // It may have been closed, or given another type, meanwhile
                if (!_disposed && _followed.ContainsKey(buffer) && buffer.FileType.Id == language && buffer.Highlighter is null)
                {
                    SetGrammar(buffer, loaded.Result);
                }
            }),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.Default);
    }

    /**
    * <summary>
    * Gives a buffer a highlighter with a grammar.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="grammar">The grammar; null for no highlighter.</param>
    */
    private void SetGrammar(EditorBuffer buffer, IGrammar? grammar)
    {
        TextMateHighlighter? highlighter = grammar is null ? null : new TextMateHighlighter(grammar, buffer.Text.Current, _themes.Current);
        if (highlighter is null && buffer.Highlighter is null)
        {
            return;
        }

        buffer.Highlighter = highlighter;
        buffer.RaiseHighlightingChanged(new SyntaxLinesChanged(0, int.MaxValue));
        if (highlighter is not null)
        {
            highlighter.LinesChanged += (_, lines) => buffer.RaiseHighlightingChanged(lines);
            Schedule();
        }
    }

    /**
    * <summary>
    * Has the highlighters work out their styles for the new theme.
    * </summary>
    * <param name="change">The change.</param>
    */
    private void OnThemeChanged(ThemeChanged change)
    {
        foreach (EditorBuffer buffer in _followed.Keys)
        {
            buffer.Highlighter?.SetTheme(change.Theme);
        }

        Schedule();
    }

    /**
    * <summary>
    * Posts a turn to the loop when a highlighter has lines left and none waits.
    * </summary>
    */
    private void Schedule()
    {
        if (!_scheduled && !_disposed && _followed.Keys.Any(buffer => buffer.Highlighter is { IsComplete: false }))
        {
            _scheduled = true;
            _loop.Post(TakeTurn);
        }
    }

    /**
    * <summary>
    * Tokenizes for one turn, the most recently used buffer first, and posts another turn
    * when lines remain, behind whatever the loop got meanwhile.
    * </summary>
    */
    private void TakeTurn()
    {
        _scheduled = false;
        if (_disposed)
        {
            return;
        }

        long start = Stopwatch.GetTimestamp();
        foreach (EditorBuffer buffer in _buffers.RecentlyUsed.ToList())
        {
            TimeSpan left = TurnBudget - Stopwatch.GetElapsedTime(start);
            if (left <= TimeSpan.Zero)
            {
                break;
            }

            buffer.Highlighter?.TokenizeMore(left);
        }

        Schedule();
    }
}
