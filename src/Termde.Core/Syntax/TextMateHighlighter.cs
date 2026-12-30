/**
* TextMateHighlighter.cs
* Author: Eric Hooks, 2026
* Purpose: Highlights a buffer's text with a TextMate grammar, line by line. A line's spans
* depend on the state the line before ended in, so each line's start state is kept: an edit
* marks its lines, and tokenizing goes on from them only until a line ends in the state the
* next one started in before. The lines asked for come first, and a line far below the ones
* tokenized is guessed, from an empty state, until the rest catches up.
*/

using System.Diagnostics;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;
using TextMateSharp.Grammars;

namespace Termde.Core.Syntax;

/**
* <summary>
* A highlighter that interprets a TextMate grammar.
* </summary>
*/
public sealed class TextMateHighlighter : ISyntaxHighlighter
{
    /** <summary>The longest line tokenized, in code units; a longer one is left plain, as VS Code leaves it.</summary> */
    public const int MaxLineLength = 20_000;

    /** <summary>How many lines are tokenized at once to reach a line asked for; beyond that it is guessed.</summary> */
    public const int MaxLinesAhead = 500;

    /** <summary>How long one line may take.</summary> */
    internal TimeSpan LineTimeLimit { get; init; } = TimeSpan.FromMilliseconds(500);

    /** <summary>The grammar.</summary> */
    private readonly IGrammar _grammar;

    /** <summary>The state each line starts in; null for the first line's, and for one not known.</summary> */
    private readonly List<IStateStack?> _states;

    /** <summary>Each line's spans, perhaps out of date after <see cref="_next"/>; null for a line to tokenize.</summary> */
    private readonly List<SyntaxSpan[]?> _lines;

    /** <summary>The guessed lines, each with the state it ended in.</summary> */
    private readonly Dictionary<int, (SyntaxSpan[] Spans, IStateStack? End)> _guesses = [];

    /** <summary>The theme's styles.</summary> */
    private SyntaxStyles _styles;

    /** <summary>The first line to tokenize: the lines before it are done, and its start state is right. The line count when all are.</summary> */
    private int _next;

    /** <summary>The last line whose start state is known to be right.</summary> */
    private int _lastRightState;

    /**
    * <summary>
    * Creates a highlighter of a text, with nothing tokenized yet.
    * </summary>
    * <param name="grammar">The grammar.</param>
    * <param name="text">The text.</param>
    * <param name="theme">The theme.</param>
    */
    public TextMateHighlighter(IGrammar grammar, ITextSnapshot text, Theme theme)
    {
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(text);
        _grammar = grammar;
        _styles = new SyntaxStyles(theme);
        Text = text;
        _states = [.. Enumerable.Repeat<IStateStack?>(null, text.LineCount)];
        _lines = [.. Enumerable.Repeat<SyntaxSpan[]?>(null, text.LineCount)];
    }

    /** <inheritdoc/> */
    public event EventHandler<SyntaxLinesChanged>? LinesChanged;

    /** <inheritdoc/> */
    public ITextSnapshot Text { get; private set; }

    /** <inheritdoc/> */
    public bool IsComplete => _next >= _lines.Count;

    /** <summary>How many lines were tokenized since the highlighter was made, for tests of how little an edit costs.</summary> */
    internal int TokenizedLines { get; private set; }

    /** <inheritdoc/> */
    public IReadOnlyList<SyntaxSpan> GetLine(int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, _lines.Count);
        if (line >= _next && line - _next <= MaxLinesAhead)
        {
            while (_next <= line)
            {
                TokenizeNext();
            }
        }

        if (_lines[line] is { } known)
        {
            return known;
        }

        if (line <= _lastRightState)
        {
            (SyntaxSpan[] spans, IStateStack? end) = Tokenize(ReadLine(line), _states[line]);
            _lines[line] = spans;
            if (line + 1 < _lines.Count && line == _lastRightState)
            {
                if (_lines[line + 1] is null || !Equals(_states[line + 1], end))
                {
                    SetStart(line + 1, end);
                }

                _lastRightState = line + 1;
            }

            return spans;
        }

        if (!_guesses.TryGetValue(line, out (SyntaxSpan[] Spans, IStateStack? End) guess))
        {
            guess = Tokenize(ReadLine(line), _guesses.TryGetValue(line - 1, out (SyntaxSpan[] Spans, IStateStack? End) above) ? above.End : null);
            _guesses.Add(line, guess);
        }

        return guess.Spans;
    }

    /** <inheritdoc/> */
    public IReadOnlyList<SyntaxSpan>? PeekLine(int line)
    {
        return line >= 0 && line < _lines.Count ? _lines[line] : null;
    }

    /** <inheritdoc/> */
    public SyntaxKind GetKindAt(int line, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        GetLine(line);
        if (line > _lastRightState && !_guesses.ContainsKey(line))
        {
            return SyntaxKind.Other;
        }

        // A space typed at the place is in whatever is still open there
        IStateStack? start = line <= _lastRightState ? _states[line] : _guesses.GetValueOrDefault(line - 1).End;
        string text = ReadLine(line);
        string typed = text[..Math.Min(column, text.Length)] + " ";
        (SyntaxSpan[] spans, _) = Tokenize(typed, start);
        return spans.Length == 0 ? SyntaxKind.Other : spans[^1].Kind;
    }

    /** <inheritdoc/> */
    public void Apply(TextChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);

        // From the end of the text to its start, so each change's lines are still where it says
        foreach (TextChange change in changes.Changes)
        {
            int first = change.Start.Line;
            int removed = change.OldEnd.Line - first;
            int added = change.NewEnd.Line - first;
            _lines[first] = null;
            _lines.RemoveRange(first + 1, removed);
            _states.RemoveRange(first + 1, removed);
            _lines.InsertRange(first + 1, Enumerable.Repeat<SyntaxSpan[]?>(null, added));
            _states.InsertRange(first + 1, Enumerable.Repeat<IStateStack?>(null, added));
            _next = Math.Min(_next, first);
            _lastRightState = Math.Min(_lastRightState, first);
        }

        _guesses.Clear();
        Text = changes.After;
    }

    /** <inheritdoc/> */
    public bool TokenizeMore(TimeSpan budget)
    {
        if (IsComplete)
        {
            return false;
        }

        long start = Stopwatch.GetTimestamp();
        int first = _next;
        int last;
        do
        {
            last = _next;
            TokenizeNext();
        }
        while (!IsComplete && Stopwatch.GetElapsedTime(start) < budget);

        LinesChanged?.Invoke(this, new SyntaxLinesChanged(first, last));
        return !IsComplete;
    }

    /** <inheritdoc/> */
    public void SetTheme(Theme theme)
    {
        // The states do not depend on the theme, so a line below keeps its start state
        _styles = new SyntaxStyles(theme);
        _guesses.Clear();
        for (int line = 0; line < _lines.Count; line++)
        {
            _lines[line] = null;
        }

        _next = 0;
    }

    /**
    * <summary>
    * Tokenizes the next line, then goes on to the one after; or, when that one starts in the
    * state it did before, past every line whose spans still hold.
    * </summary>
    */
    private void TokenizeNext()
    {
        int line = _next;
        (SyntaxSpan[] spans, IStateStack? end) = Tokenize(ReadLine(line), _states[line]);
        _lines[line] = spans;
        _guesses.Remove(line);
        _next = line + 1;
        if (_next < _lines.Count)
        {
            if (_lines[_next] is not null && Equals(_states[_next], end))
            {
                while (_next < _lines.Count && _lines[_next] is not null)
                {
                    _next++;
                }
            }
            else
            {
                SetStart(_next, end);
            }
        }

        _lastRightState = Math.Max(_lastRightState, Math.Min(_next, _lines.Count - 1));
    }

    /**
    * <summary>
    * Gives a line another start state. Its spans go, as they came from the state it had: were
    * they kept, a later edit whose pass stops here would take them for right.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="state">The state.</param>
    */
    private void SetStart(int line, IStateStack? state)
    {
        _states[line] = state;
        _lines[line] = null;
    }

    /**
    * <summary>
    * Tokenizes a line.
    * </summary>
    * <param name="text">Its text.</param>
    * <param name="start">The state it starts in; null for the first line's.</param>
    * <returns>Its spans, neighbors alike joined, and the state it ends in.</returns>
    */
    private (SyntaxSpan[] Spans, IStateStack? End) Tokenize(string text, IStateStack? start)
    {
        TokenizedLines++;
        if (text.Length > MaxLineLength)
        {
            return ([new SyntaxSpan(0, text.Length, StyleTokens.Default, SyntaxKind.Other)], start);
        }

        // The first lines of a language also compile its regular expressions, which can take the
        // limit on a busy machine; the second time, they are compiled
        ITokenizeLineResult result = Tokenize(text, start, LineTimeLimit, out bool stopped);
        if (stopped)
        {
            result = Tokenize(text, start, LineTimeLimit * 4, out stopped);
        }

        List<SyntaxSpan> spans = [];
        foreach (IToken token in result.Tokens)
        {
            // The last token takes in the line break the grammar sees
            int end = Math.Min(token.EndIndex, text.Length);
            if (end <= token.StartIndex)
            {
                continue;
            }

            SyntaxSpan span = new(token.StartIndex, end - token.StartIndex, _styles.GetStyle(token.Scopes), _styles.GetKind(token.Scopes));
            if (spans.Count > 0 && spans[^1].Style == span.Style && spans[^1].Kind == span.Kind && spans[^1].End == span.Start)
            {
                spans[^1] = spans[^1] with { Length = span.End - spans[^1].Start };
            }
            else
            {
                spans.Add(span);
            }
        }

        if (!stopped)
        {
            return ([.. spans], result.RuleStack);
        }

        // The rest of the line is plain, and the state where the time ran out says nothing about the next line
        int done = spans.Count > 0 ? spans[^1].End : 0;
        if (done < text.Length)
        {
            spans.Add(new SyntaxSpan(done, text.Length - done, StyleTokens.Default, SyntaxKind.Other));
        }

        return ([.. spans], start);
    }

    /**
    * <summary>
    * Runs the grammar on a line for at most some time.
    * </summary>
    * <param name="text">The line's text.</param>
    * <param name="start">The state it starts in; null for the first line's.</param>
    * <param name="limit">The time.</param>
    * <param name="stopped">Whether the time was up, so the tokens and state may not be the whole line's. TextMateSharp knows, but keeps it to itself.</param>
    * <returns>The tokens and the state.</returns>
    */
    private ITokenizeLineResult Tokenize(string text, IStateStack? start, TimeSpan limit, out bool stopped)
    {
        long began = Stopwatch.GetTimestamp();
        ITokenizeLineResult result = _grammar.TokenizeLine(new LineText(text), start, limit);
        stopped = Stopwatch.GetElapsedTime(began) >= limit;
        return result;
    }

    /**
    * <summary>
    * Reads a line.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>Its text.</returns>
    */
    private string ReadLine(int line)
    {
        return Text.GetLineText(line);
    }
}
