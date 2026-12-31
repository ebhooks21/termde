/**
* CompletionService.cs
* Author: Eric Hooks, 2026
* Purpose: Completes what is typed: asks for completions as a word starts or the user asks,
* shows those that match, and puts the one accepted in the text with the import it needs.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Editors;
using Termde.Core.Keymaps;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.Completion;
using Termde.Sdk.Context;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;

namespace Termde.Core.Completion;

/**
* <summary>
* The completing of what is typed, in the editor shown. It is used on the editor's loop.
* </summary>
*/
public sealed partial class CompletionService : IDisposable
{
    /** <summary>True while the list of completions is open.</summary> */
    public const string OpenKey = "completionOpen";

    /** <summary>True while Enter accepts the selected completion: the settings say so, and it would change the text.</summary> */
    public const string TakesEnterKey = "completionTakesEnter";

    /** <summary>True while the cursor is after a word, or what comes before a member's name, that Tab completes.</summary> */
    public const string AtWordKey = "completionAtWord";

    /** <summary>How long a completion is selected before the rest about it is asked for, so going through the list asks for few.</summary> */
    public static readonly TimeSpan ResolveDelay = TimeSpan.FromMilliseconds(80);

    /** <summary>How long the rest about an accepted completion may take: an import added much later would surprise.</summary> */
    public static readonly TimeSpan ImportLimit = TimeSpan.FromSeconds(5);

    /** <summary>Characters some names have beside letters, digits, and _, as in CSS and PHP.</summary> */
    private const string OtherNameCharacters = "-$@#";

    /** <summary>How long a message in the status bar stays.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(3);

    /** <summary>What knows completions.</summary> */
    private readonly IReadOnlyList<ICompletionProvider> _providers;

    /** <summary>Shows the editors and the list.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Holds the context keys.</summary> */
    private readonly IContextKeys _context;

    /** <summary>Tells whether a macro types.</summary> */
    private readonly KeyPlayer _player;

    /** <summary>Where the service is used.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>The time.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Logs.</summary> */
    private readonly ILogger<CompletionService> _logger;

    /** <summary>The edits since the accepted completions whose rest is waited for.</summary> */
    private readonly List<(Editor Editor, EditsSince Edits)> _accepted = [];

    /** <summary>The editor shown; null for none.</summary> */
    private Editor? _editor;

    /** <summary>The word being completed; null for none.</summary> */
    private CompletionSession? _session;

    /** <summary>What was done in the editor since it last told of a change; null for nothing.</summary> */
    private EditorAction? _action;

    /** <summary>The text and the selections when the editor last told of a change.</summary> */
    private (ITextSnapshot Text, SelectionSet Selections)? _seen;

    /** <summary>Whether a completion is being put in the text.</summary> */
    private bool _accepting;

    /** <summary>Waits before the rest about the selected completion is asked for.</summary> */
    private ITimer? _timer;

    /** <summary>Whether the service was disposed.</summary> */
    private bool _disposed;

    /**
    * <summary>
    * Creates the service, which follows the editor shown from now on.
    * </summary>
    * <param name="providers">What knows completions; for a file, the first that can complete it is asked.</param>
    * <param name="workbench">Shows the editors and the list.</param>
    * <param name="context">Holds the context keys.</param>
    * <param name="player">Tells whether a macro types.</param>
    * <param name="loop">Where the service is used.</param>
    * <param name="time">The time.</param>
    * <param name="logger">Logs.</param>
    */
    public CompletionService(IEnumerable<ICompletionProvider> providers, Workbench workbench, IContextKeys context, KeyPlayer player, IEditorLoop loop, TimeProvider time, ILogger<CompletionService> logger)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        _providers = [.. providers];
        _workbench = workbench;
        _context = context;
        _player = player;
        _loop = loop;
        _time = time;
        _logger = logger;
        _workbench.ActiveEditorChanged += OnActiveEditorChanged;
        _workbench.CompletionClosed += OnClosed;
        _workbench.CompletionPressed += OnPressed;
        Attach(_workbench.ActiveEditor);
    }

    /**
    * <summary>
    * Shows what can complete the text at the cursor, as the user asks.
    * </summary>
    */
    public void Show()
    {
        if (_workbench.CompletableEditor is not { } editor || editor != _editor || !editor.Selections.Primary.IsCaret)
        {
            return;
        }

        if (FindProvider(editor) is not { } provider)
        {
            _workbench.ShowStatusMessage("No language server completes this file", MessageDuration);
            return;
        }

        if (_session is { IsDismissed: false } session && (session.Asking is not null || _workbench.IsCompletionOpen))
        {
            // They are on their way, or there already
            session.IsAsked = session.Asking is not null;
            return;
        }

        int cursor = editor.Selections.Primary.Active;
        Begin(new CompletionSession(editor, provider.Provider, editor.Buffer.Path!, WordStart(editor.Text, cursor), isAsked: true) { MayBeEmpty = true }, trigger: null);
    }

    /**
    * <summary>
    * Selects another completion of the open list.
    * </summary>
    * <param name="steps">How many further on, or back when negative.</param>
    * <param name="wraps">Whether after the last comes the first.</param>
    */
    public void Step(int steps, bool wraps)
    {
        if (_session is { } session && _workbench.IsCompletionOpen)
        {
            int count = session.Matches.Count;
            int index = session.Selected + steps;
            Select(session, wraps ? ((index % count) + count) % count : Math.Clamp(index, 0, count - 1));
        }
    }

    /**
    * <summary>
    * Closes the list, which stays closed until another word is typed.
    * </summary>
    */
    public void Dismiss()
    {
        if (_session is { } session)
        {
            // With nothing of a word typed yet, it is the next word's to open again
            if (session.Start == session.Editor.Selections.Primary.Active)
            {
                End();
                return;
            }

            session.IsDismissed = true;
            Publish();
        }
    }

    /**
    * <summary>
    * Puts the selected completion in the text. What it changes elsewhere follows as soon as
    * it is known.
    * </summary>
    */
    public void Accept()
    {
        if (_session is not { SelectedItem: { } item, Answer: { } answer } session || !_workbench.IsCompletionOpen)
        {
            return;
        }

        Editor editor = session.Editor;
        TextSpan replaced = session.ReplacedBy(item, editor.Selections.Primary.Active);
        string text = item.NewText ?? item.Label;
        TextEdit[] others = [.. item.OtherEdits.Select(answer.Edits.Map)];
        bool hasMore = item.HasMore && others.Length == 0;
        if (hasMore)
        {
            _accepted.Add((editor, answer.Edits));
        }

        End();
        _accepting = true;
        try
        {
            editor.Complete(replaced, text, others);
        }
        finally
        {
            _accepting = false;
            See();
        }

        if (hasMore)
        {
            _ = AddRestAsync(session.Provider, item, editor, answer.Edits, text);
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
        _workbench.ActiveEditorChanged -= OnActiveEditorChanged;
        _workbench.CompletionClosed -= OnClosed;
        _workbench.CompletionPressed -= OnPressed;
        _session?.Dispose();
        _session = null;
        Attach(null);
        _timer?.Dispose();
    }

    /**
    * <summary>
    * Follows another editor.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The editor shown now.</param>
    */
    private void OnActiveEditorChanged(object? sender, Editor? editor)
    {
        End();
        Attach(editor);
    }

    /**
    * <summary>
    * Follows an editor in the place of the one followed.
    * </summary>
    * <param name="editor">The editor; null for none.</param>
    */
    private void Attach(Editor? editor)
    {
        if (_editor is { } before)
        {
            before.Acting -= OnActing;
            before.Changed -= OnChanged;
            before.Buffer.Text.Changed -= OnEdited;
        }

        // What an accepted completion adds is not put in a file no longer shown
        _accepted.Clear();
        _editor = editor;
        _action = null;
        if (editor is not null)
        {
            editor.Acting += OnActing;
            editor.Changed += OnChanged;
            editor.Buffer.Text.Changed += OnEdited;
            See();
        }
    }

    /**
    * <summary>
    * Notes what is done in the editor.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="action">What is done.</param>
    */
    private void OnActing(object? sender, EditorAction action)
    {
        _action = action;
    }

    /**
    * <summary>
    * Moves the places kept with an edit.
    * </summary>
    * <param name="sender">The text.</param>
    * <param name="edit">The edit.</param>
    */
    private void OnEdited(object? sender, TextChangeSet edit)
    {
        _session?.Follow(edit);
        foreach ((Editor _, EditsSince edits) in _accepted)
        {
            edits.Add(edit);
        }
    }

    /**
    * <summary>
    * Follows what was typed, and starts completing a word.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnChanged(object? sender, EventArgs e)
    {
        if (_editor is not { } editor || _accepting)
        {
            return;
        }

        EditorAction? action = _action;
        _action = null;
        bool isEdited = _seen is not { } seen || !ReferenceEquals(seen.Text, editor.Text);
        if (!isEdited && _seen!.Value.Selections.Equals(editor.Selections))
        {
            return;
        }

        See();
        bool isTyped = isEdited && action?.Kind == EditorActionKind.Type;
        if (_session is { } session && !((isTyped || (isEdited && action?.Kind == EditorActionKind.DeleteLeft)) && GoesOn(session)))
        {
            End();
        }

        if (_session is { } same)
        {
            GoOn(same);
        }

        if (isTyped && action is { Text: [char typed] })
        {
            Start(editor, typed);
        }
    }

    /**
    * <summary>
    * Whether the word a session completes is still being typed.
    * </summary>
    * <param name="session">The session.</param>
    * <returns>True when it is.</returns>
    */
    private static bool GoesOn(CompletionSession session)
    {
        Selection selection = session.Editor.Selections.Primary;
        ITextSnapshot text = session.Editor.Text;
        int length = selection.Active - session.Start;
        if (!selection.IsCaret || length < 0 || session.IsCut)
        {
            return false;
        }

        string word = text.GetText(session.Start, length);
        if (word.Length == 0 || char.IsAsciiDigit(word[0]) || word.All(IsWord))
        {
            return word.Length == 0 ? session.MayBeEmpty : !char.IsAsciiDigit(word[0]);
        }

        // A - may subtract as well as go on a name, which the completions tell
        if (!word.All(character => IsWord(character) || OtherNameCharacters.Contains(character, StringComparison.Ordinal)))
        {
            return false;
        }

        session.Filter();
        return session.Matches.Count > 0;
    }

    /**
    * <summary>
    * Starts completing what was just typed, when it starts a word or is a character that asks
    * for it, and the settings say so.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="typed">The character typed.</param>
    */
    private void Start(Editor editor, char typed)
    {
        ITextSnapshot text = editor.Text;
        int cursor = editor.Selections.Primary.Active;
        if (_player.IsPlaying || _workbench.CompletableEditor != editor || !editor.Selections.Primary.IsCaret
            || cursor == 0 || text[cursor - 1] != typed
            || !editor.GetSetting(EditorSettings.AutoComplete) || FindProvider(editor) is not { } provider)
        {
            return;
        }

        bool isTrigger = provider.Triggers.Contains(typed) && !IsWord(typed);
        int start = isTrigger ? cursor : WordStart(text, cursor);
        SyntaxKind kind = editor.KindAtCursor;
        bool applies = isTrigger
            ? kind != SyntaxKind.Comment
            : _session is null && IsWord(typed) && !char.IsDigit(text[start]) && (cursor == text.Length || !IsWord(text[cursor])) && kind == SyntaxKind.Other;
        if (applies)
        {
            Begin(new CompletionSession(editor, provider.Provider, editor.Buffer.Path!, start, isAsked: false) { MayBeEmpty = isTrigger }, isTrigger ? typed : null);
        }
    }

    /**
    * <summary>
    * Starts a session, in the place of the one before.
    * </summary>
    * <param name="session">The session.</param>
    * <param name="trigger">The character that asks for it; null for none.</param>
    */
    private void Begin(CompletionSession session, char? trigger)
    {
        End();
        _session = session;
        _ = AskAsync(session, trigger);
    }

    /**
    * <summary>
    * Shows what matches after more was typed, or less, and asks again when there may be others.
    * </summary>
    * <param name="session">The session.</param>
    */
    private void GoOn(CompletionSession session)
    {
        // Closed by the user: it would be asked for in vain
        if (session.IsDismissed)
        {
            return;
        }

        session.Filter();
        Publish();
        if (session.Asking is not null)
        {
            session.AsksAgain = true;
        }
        else if (session.Answer is { Answer: { } answer } && (answer.IsIncomplete || answer.Items.Count == 0))
        {
            _ = AskAsync(session, trigger: null);
        }
    }

    /**
    * <summary>
    * Asks what can complete the text at the cursor, and shows it. What is typed meanwhile is
    * asked for after that, so a server slower than the typing still shows something.
    * </summary>
    * <param name="session">The session.</param>
    * <param name="trigger">The character that asks for it; null for none.</param>
    * <returns>A task that completes when the answer shows.</returns>
    */
    private async Task AskAsync(CompletionSession session, char? trigger)
    {
        do
        {
            EditsSince edits = new();
            session.Asking = edits;
            session.AsksAgain = false;
            CompletionAnswer? answer = null;
            try
            {
                answer = await session.Provider.CompleteAsync(new CompletionRequest(session.Path, session.Editor.Text, session.Editor.Selections.Primary.Active, trigger), session.Ended);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                LogFailed(exception, session.Path);
            }

            if (_session != session)
            {
                return;
            }

            // What was found before is better than nothing
            answer ??= session.Answer?.Answer ?? CompletionAnswer.Empty;
            CompletionItem? chosen = session.IsChosen ? session.Matches[session.Selected].Item : null;
            session.Asking = null;
            if (trigger is not null && answer.Items.Count == 0)
            {
                // Nothing follows such a character here, as a string's quote; a word typed since may still be completed
                End();
                if (session.AsksAgain && session.Editor.Selections.Primary.Active is > 0 and int cursor)
                {
                    Start(session.Editor, session.Editor.Text[cursor - 1]);
                }

                return;
            }

            session.Answer = new AnswerSince(answer, edits);
            session.Filter();
            if (chosen is not null && session.Matches.ToList().FindIndex(match => match.Item.Label == chosen.Label && match.Item.Description == chosen.Description) is >= 0 and int index)
            {
                session.Selected = index;
                session.IsChosen = true;
            }

            Publish();
            if (session.IsAsked && session.Matches.Count == 0 && !session.AsksAgain)
            {
                _workbench.ShowStatusMessage("No completions", MessageDuration);
            }

            session.IsAsked &= session.AsksAgain;
            trigger = null;
        }
        while (session.AsksAgain && (session.Answer.Answer.IsIncomplete || session.Answer.Answer.Items.Count == 0));
    }

    /**
    * <summary>
    * Selects a completion.
    * </summary>
    * <param name="session">The session.</param>
    * <param name="index">Which.</param>
    */
    private void Select(CompletionSession session, int index)
    {
        session.Selected = index;
        session.IsChosen = true;
        Publish();
    }

    /**
    * <summary>
    * Ends the session, and closes its list.
    * </summary>
    */
    private void End()
    {
        if (_session is { } session)
        {
            _session = null;
            session.Dispose();
            Publish();
        }
    }

    /**
    * <summary>
    * Shows the list as it is now, or none, and has the rest about the selected completion
    * asked for.
    * </summary>
    */
    private void Publish()
    {
        _timer?.Dispose();
        _timer = null;
        CompletionPopup? popup = null;
        if (_session is { IsDismissed: false, SelectedItem: { } item } session && _workbench.CompletableEditor == session.Editor)
        {
            popup = new CompletionPopup(
                session.Editor,
                session.Start,
                [.. session.Matches.Select(match => new CompletionEntry(match.Item, match.Query.TrimStart('.', ' ')))],
                session.Selected,
                DetailsOf(item));
            if (item.HasMore)
            {
                _timer = _time.CreateTimer(_ => _loop.Post(() => _ = ResolveAsync(session, item)), null, ResolveDelay, Timeout.InfiniteTimeSpan);
            }
        }

        _workbench.ShowCompletion(popup);
        UpdateContext();
    }

    /**
    * <summary>
    * Asks for the rest about the selected completion, and shows it.
    * </summary>
    * <param name="session">The session.</param>
    * <param name="item">The completion.</param>
    * <returns>A task that completes when it shows.</returns>
    */
    private async Task ResolveAsync(CompletionSession session, CompletionItem item)
    {
        if (_session != session || session.SelectedItem != item)
        {
            return;
        }

        CompletionItem resolved = item with { HasMore = false };
        try
        {
            resolved = await session.Provider.ResolveAsync(item, session.Ended);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            LogFailed(exception, session.Path);
        }

        if (_session == session)
        {
            session.Learn(item, resolved);
            if (ReferenceEquals(session.SelectedItem, resolved))
            {
                Publish();
            }
        }
    }

    /**
    * <summary>
    * Asks for the rest about a completion that was accepted before it was known, and makes the
    * changes it has elsewhere, unless the completion was taken back meanwhile.
    * </summary>
    * <param name="provider">What knows the completion.</param>
    * <param name="item">The completion.</param>
    * <param name="editor">The editor it is in.</param>
    * <param name="edits">The edits since it was answered.</param>
    * <param name="text">What it put in the text.</param>
    * <returns>A task that completes when they are made.</returns>
    */
    private async Task AddRestAsync(ICompletionProvider provider, CompletionItem item, Editor editor, EditsSince edits, string text)
    {
        // Where it is, followed apart from the edits since the answer
        EditsSince since = new();
        int end = editor.Selections.Primary.Active;
        _accepted.Add((editor, since));
        IReadOnlyList<TextEdit> others = [];
        using CancellationTokenSource limit = new(ImportLimit, _time);
        try
        {
            others = (await provider.ResolveAsync(item, limit.Token)).OtherEdits;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            LogFailed(exception, editor.Buffer.Path ?? editor.Buffer.Name);
        }

        bool isFollowed = _accepted.RemoveAll(accepted => accepted.Edits == edits || accepted.Edits == since) > 0;
        int now = since.Map(end, OffsetBias.Before);
        if (others.Count > 0 && isFollowed && !limit.IsCancellationRequested && now >= text.Length && editor.Text.GetText(now - text.Length, text.Length) == text)
        {
            _accepting = true;
            try
            {
                editor.EditElsewhere([.. others.Select(edits.Map)]);
            }
            finally
            {
                _accepting = false;
                See();
            }
        }
    }

    /**
    * <summary>
    * Writes what there is to read about a completion: its declaration, and its documentation.
    * </summary>
    * <param name="item">The completion.</param>
    * <returns>The lines; empty for nothing.</returns>
    */
    private static List<StyledLine> DetailsOf(CompletionItem item)
    {
        List<StyledLine> lines = [.. MarkdownText.PlainLines(item.Detail).Select(line => StyledLine.Plain(string.Concat(line.Spans.Select(span => span.Text)), StyleTokens.Heading))];
        IReadOnlyList<StyledLine> documentation = item.IsMarkdown ? MarkdownText.ToLines(item.Documentation) : MarkdownText.PlainLines(item.Documentation);
        if (lines.Count > 0 && documentation.Count > 0)
        {
            lines.Add(StyledLine.Empty);
        }

        lines.AddRange(documentation);
        return lines;
    }

    /**
    * <summary>
    * Ends the session whose list the workbench closed, as when a dialog opened.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnClosed(object? sender, EventArgs e)
    {
        End();
    }

    /**
    * <summary>
    * Follows the mouse in the list.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="press">What was pressed.</param>
    */
    private void OnPressed(object? sender, CompletionPress press)
    {
        if (_session is { } session && press.Index < session.Matches.Count)
        {
            Select(session, press.Index);
            if (press.IsAccepted)
            {
                Accept();
            }
        }
    }

    /**
    * <summary>
    * Finds what completes the file of an editor.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>The provider, and the characters that ask it; null when nothing completes it now.</returns>
    */
    private (ICompletionProvider Provider, IReadOnlySet<char> Triggers)? FindProvider(Editor editor)
    {
        if (editor.Buffer.Path is { } path)
        {
            foreach (ICompletionProvider provider in _providers)
            {
                if (provider.GetTriggers(path) is { } triggers)
                {
                    return (provider, triggers);
                }
            }
        }

        return null;
    }

    /** <summary>Remembers the text and the selections, and brings the context keys in line.</summary> */
    private void See()
    {
        _seen = _editor is { } editor ? (editor.Text, editor.Selections) : null;
        _action = null;
        UpdateContext();
    }

    /** <summary>Sets the context keys.</summary> */
    private void UpdateContext()
    {
        bool isOpen = _session is not null && _workbench.IsCompletionOpen;
        _context.SetValue(OpenKey, isOpen);
        _context.SetValue(TakesEnterKey, isOpen && _session!.Editor.GetSetting(EditorSettings.EnterCompletes) && Changes(_session));
        _context.SetValue(AtWordKey, !isOpen && _editor is { } editor && IsAtWord(editor));
    }

    /**
    * <summary>
    * Whether accepting the selected completion changes the text.
    * </summary>
    * <param name="session">The session.</param>
    * <returns>True when it does, as far as is known.</returns>
    */
    private static bool Changes(CompletionSession session)
    {
        if (session.SelectedItem is not { } item)
        {
            return false;
        }

        TextSpan replaced = session.ReplacedBy(item, session.Editor.Selections.Primary.Active);
        return item.OtherEdits.Count > 0 || session.Editor.Text.GetText(replaced.Offset, replaced.Length) != (item.NewText ?? item.Label);
    }

    /**
    * <summary>
    * Whether Tab completes where the cursor is: after a word, a ., a ::, or a ->, in code.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>True when it does.</returns>
    */
    private bool IsAtWord(Editor editor)
    {
        ITextSnapshot text = editor.Text;
        int cursor = editor.Selections.Primary.Active;
        if (_player.IsPlaying || cursor == 0 || !editor.Selections.Primary.IsCaret || !editor.GetSetting(EditorSettings.TabCompletes))
        {
            return false;
        }

        char last = text[cursor - 1];
        bool applies = IsWord(last)
            ? !char.IsDigit(text[WordStart(text, cursor)])
            : last == '.' || (cursor > 1 && (text[cursor - 2], last) is (':', ':') or ('-', '>'));
        return applies && editor.KindAtCursor == SyntaxKind.Other && FindProvider(editor) is not null;
    }

    /**
    * <summary>
    * Finds where the word before the cursor starts.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="cursor">Where the cursor is.</param>
    * <returns>The start; the cursor when no word is before it.</returns>
    */
    private static int WordStart(ITextSnapshot text, int cursor)
    {
        int start = cursor;
        while (start > 0 && IsWord(text[start - 1]))
        {
            start--;
        }

        return start;
    }

    /**
    * <summary>
    * Whether a character is part of a name in every language.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True for letters, digits, and _.</returns>
    */
    private static bool IsWord(char character)
    {
        return char.IsLetterOrDigit(character) || character == '_';
    }

    /**
    * <summary>Logs that completions could not be asked for.</summary>
    * <param name="exception">Why.</param>
    * <param name="file">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "The completions of {File} could not be asked for")]
    private partial void LogFailed(Exception exception, string file);
}
