/**
* CodeNotes.cs
* Author: Eric Hooks, 2026
* Purpose: Shows what the name at the cursor means, and how the call being typed is written,
* in a box by the cursor.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Diagnostics;
using Termde.Core.Editors;
using Termde.Core.Keymaps;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.Context;
using Termde.Sdk.Navigation;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Navigation;

/**
* <summary>
* Shows notes on the code at the cursor. What a name means shows until the cursor moves; how
* a call is written shows as it is typed, until it ends. Used on the editor's loop.
* </summary>
*/
public sealed partial class CodeNotes : IDisposable
{
    /** <summary>True while either note shows.</summary> */
    public const string OpenKey = "noteOpen";

    /** <summary>True while what a name means shows.</summary> */
    public const string HoverKey = "hoverOpen";

    /** <summary>The most paragraphs of what there is to read about a call: the call is being typed, not studied.</summary> */
    private const int CallParagraphs = 3;

    /** <summary>How long messages show.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(3);

    /** <summary>What knows code.</summary> */
    private readonly ICodeNavigator[] _navigators;

    /** <summary>Shows the editors and the note.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Holds the context keys.</summary> */
    private readonly IContextKeys _context;

    /** <summary>Tells whether a macro types.</summary> */
    private readonly KeyPlayer _player;

    /** <summary>Records failures.</summary> */
    private readonly ILogger<CodeNotes> _logger;

    /** <summary>The editor followed; null for none.</summary> */
    private Editor? _editor;

    /** <summary>What the editor had when it was last looked at.</summary> */
    private (ITextSnapshot Text, int Cursor) _seen;

    /** <summary>What was last done in the editor.</summary> */
    private EditorAction? _action;

    /** <summary>Which note shows, or is asked for.</summary> */
    private NoteKind _kind;

    /** <summary>Whether the note shows, rather than being asked for.</summary> */
    private bool _isShown;

    /** <summary>Takes back what is asked for.</summary> */
    private CancellationTokenSource? _asking;

    /** <summary>Whether the call changed while it was asked for.</summary> */
    private bool _asksAgain;

    /** <summary>The ways to write the call; null for none.</summary> */
    private CodeSignatures? _signatures;

    /** <summary>Which of them the user chose; null for the one that fits.</summary> */
    private int? _chosen;

    /**
    * <summary>
    * Creates the service, which follows the editor shown from now on.
    * </summary>
    * <param name="navigators">What knows code; for a file, the first that knows is asked.</param>
    * <param name="workbench">Shows the editors and the note.</param>
    * <param name="context">Holds the context keys.</param>
    * <param name="player">Tells whether a macro types.</param>
    * <param name="logger">Records failures.</param>
    */
    public CodeNotes(IEnumerable<ICodeNavigator> navigators, Workbench workbench, IContextKeys context, KeyPlayer player, ILogger<CodeNotes> logger)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        _navigators = [.. navigators];
        _workbench = workbench;
        _context = context;
        _player = player;
        _logger = logger;
        _workbench.ActiveEditorChanged += OnActiveEditorChanged;
        _workbench.NoteClosed += OnClosed;
        Attach(_workbench.ActiveEditor);
    }

    /** <summary>What a note is about.</summary> */
    private enum NoteKind
    {
        /** <summary>There is none.</summary> */
        None,

        /** <summary>What the name at the cursor means.</summary> */
        Hover,

        /** <summary>How the call at the cursor is written.</summary> */
        Signatures,
    }

    /**
    * <summary>
    * Shows what the name at the cursor means, after the problem there, if any.
    * </summary>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when it shows.</returns>
    */
    public async Task ShowHoverAsync(CancellationToken cancellationToken = default)
    {
        if (_workbench.TypingEditor is not { } editor || editor != _editor)
        {
            return;
        }

        List<StyledLine> lines = [];
        if (editor.CurrentDiagnostic is { } diagnostic)
        {
            lines.AddRange(MarkdownText.PlainLines(DiagnosticText.Title(diagnostic) + "\n" + diagnostic.Message));
        }

        ICodeNavigator? navigator = Find(CodeFeature.Hover, editor);
        if (navigator is null && lines.Count == 0)
        {
            _workbench.ShowStatusMessage("No language server knows this file", MessageDuration);
            return;
        }

        using CancellationTokenSource asking = Begin(NoteKind.Hover, cancellationToken);
        CodePlace place = PlaceIn(editor);
        if (navigator is not null)
        {
            try
            {
                foreach (CodeNote note in await navigator.HoverAsync(place, asking.Token))
                {
                    lines.AddRange(lines.Count > 0 ? [StyledLine.Empty, .. LinesOf(note)] : LinesOf(note));
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                LogFailed(exception, place.Path);
            }
        }

        if (_asking != asking)
        {
            return;
        }

        _asking = null;
        if (lines.Count == 0)
        {
            Close();
            _workbench.ShowStatusMessage("Nothing is known about this", MessageDuration);
            return;
        }

        int start = WordMotions.WordAt(place.Text, place.Offset).Start;
        Show(new NotePopup(editor, Math.Clamp(start, place.Text.GetLineStart(place.Text.GetPosition(place.Offset).Line), place.Offset), lines));
    }

    /**
    * <summary>
    * Shows how the call at the cursor is written; while it shows, the next way to write it.
    * </summary>
    */
    public void ShowSignatures()
    {
        if (_workbench.TypingEditor is not { } editor || editor != _editor)
        {
            return;
        }

        if (_kind == NoteKind.Signatures && _isShown && _signatures is { } signatures)
        {
            _chosen = ((_chosen ?? signatures.Active) + 1) % signatures.Signatures.Count;
            ShowCall(editor, signatures);
            return;
        }

        if (Find(CodeFeature.Signatures, editor) is not { } navigator)
        {
            _workbench.ShowStatusMessage("No language server knows the calls in this file", MessageDuration);
            return;
        }

        _ = AskSignaturesAsync(navigator, editor, isAsked: true);
    }

    /**
    * <summary>
    * Closes the note, or gives up the one asked for.
    * </summary>
    */
    public void Close()
    {
        _asking?.Cancel();
        _asking = null;
        _kind = NoteKind.None;
        _isShown = false;
        _signatures = null;
        _chosen = null;
        _workbench.ShowNote(null);
        UpdateContext();
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _workbench.ActiveEditorChanged -= OnActiveEditorChanged;
        _workbench.NoteClosed -= OnClosed;
        _asking?.Cancel();
        _asking = null;
        Attach(null);
    }

    /**
    * <summary>
    * Finds what knows something about an editor's file.
    * </summary>
    * <param name="feature">What.</param>
    * <param name="editor">The editor.</param>
    * <returns>What knows; null when nothing does.</returns>
    */
    private ICodeNavigator? Find(CodeFeature feature, Editor editor)
    {
        return editor.Buffer.Path is { } path ? Array.Find(_navigators, navigator => navigator.Supports(feature, path)) : null;
    }

    /**
    * <summary>
    * Gives an editor's cursor as a place.
    * </summary>
    * <param name="editor">The editor of a file.</param>
    * <returns>The place.</returns>
    */
    private static CodePlace PlaceIn(Editor editor)
    {
        return new CodePlace(editor.Buffer.Path!, editor.Text, editor.Selections.Primary.Active);
    }

    /**
    * <summary>
    * Turns a note into lines.
    * </summary>
    * <param name="note">The note.</param>
    * <returns>The lines.</returns>
    */
    private static IReadOnlyList<StyledLine> LinesOf(CodeNote note)
    {
        return note.IsMarkdown ? MarkdownText.ToLines(note.Text) : MarkdownText.PlainLines(note.Text);
    }

    /**
    * <summary>
    * Starts asking for a note, in the place of the one before.
    * </summary>
    * <param name="kind">Which.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>What takes the question back.</returns>
    */
    private CancellationTokenSource Begin(NoteKind kind, CancellationToken cancellationToken)
    {
        if (_kind != kind || kind == NoteKind.Hover)
        {
            Close();
        }

        _kind = kind;
        _asking = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        return _asking;
    }

    /**
    * <summary>
    * Shows a note.
    * </summary>
    * <param name="popup">The note.</param>
    */
    private void Show(NotePopup popup)
    {
        _isShown = true;
        _workbench.ShowNote(popup);
        UpdateContext();
    }

    /** <summary>Sets the context keys.</summary> */
    private void UpdateContext()
    {
        _context.SetValue(OpenKey, _isShown);
        _context.SetValue(HoverKey, _isShown && _kind == NoteKind.Hover);
    }

    /**
    * <summary>
    * Asks how the call at the cursor is written, and shows it. A call that changes meanwhile is
    * asked for again after that, so a server slower than the typing still shows something.
    * </summary>
    * <param name="navigator">What knows.</param>
    * <param name="editor">The editor.</param>
    * <param name="isAsked">Whether the user asks, who is told when there is nothing.</param>
    * <returns>A task that completes when it shows.</returns>
    */
    private async Task AskSignaturesAsync(ICodeNavigator navigator, Editor editor, bool isAsked)
    {
        if (_kind == NoteKind.Signatures && _asking is not null)
        {
            _asksAgain = true;
            return;
        }

        using CancellationTokenSource asking = Begin(NoteKind.Signatures, CancellationToken.None);
        do
        {
            _asksAgain = false;
            CodeSignatures? signatures = null;
            CodePlace place = PlaceIn(editor);
            try
            {
                signatures = await navigator.GetSignaturesAsync(place, asking.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                LogFailed(exception, place.Path);
            }

            if (_asking != asking)
            {
                return;
            }

            if (_asksAgain && signatures is null)
            {
                continue;
            }

            _asking = _asksAgain ? asking : null;
            if (signatures is null)
            {
                Close();
                if (isAsked)
                {
                    _workbench.ShowStatusMessage("There is no call here", MessageDuration);
                }

                return;
            }

            // Another call has its own ways
            if (_signatures?.Signatures.Count != signatures.Signatures.Count || _signatures.Signatures[0].Label != signatures.Signatures[0].Label)
            {
                _chosen = null;
            }

            _signatures = signatures;
            ShowCall(editor, signatures);
        }
        while (_asksAgain);
    }

    /**
    * <summary>
    * Shows a way to write the call, the argument at the cursor marked, and what there is to
    * read about both.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="signatures">The ways.</param>
    */
    private void ShowCall(Editor editor, CodeSignatures signatures)
    {
        int index = Math.Clamp(_chosen ?? signatures.Active, 0, signatures.Signatures.Count - 1);
        CodeSignature signature = signatures.Signatures[index];
        string label = signature.Label.Replace('\n', ' ').Replace('\r', ' ');
        List<StyledSpan> spans = [];
        if (signatures.Signatures.Count > 1)
        {
            spans.Add(new StyledSpan($"{index + 1}/{signatures.Signatures.Count} ", StyleTokens.Muted));
        }

        if (signature.Parameter is { } parameter && parameter.Offset >= 0 && parameter.End <= label.Length)
        {
            spans.AddRange([new(label[..parameter.Offset]), new(label.Substring(parameter.Offset, parameter.Length), StyleTokens.CompletionMatch), new(label[parameter.End..])]);
        }
        else
        {
            spans.Add(new StyledSpan(label));
        }

        List<StyledLine> lines = [new StyledLine([.. spans.Where(span => span.Text.Length > 0)])];
        foreach (CodeNote note in new[] { signature.ParameterNote, signature.Note }.OfType<CodeNote>())
        {
            lines.AddRange(LinesOf(note).Where(line => line.Spans.Any(span => span.Text.Length > 0)).Take(CallParagraphs));
        }

        Show(new NotePopup(editor, editor.Selections.Primary.Active, lines));
    }

    /**
    * <summary>
    * Closes the note when another editor is shown, and follows that one.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="editor">The editor; null for none.</param>
    */
    private void OnActiveEditorChanged(object? sender, Editor? editor)
    {
        Close();
        Attach(editor);
    }

    /**
    * <summary>
    * Forgets a note that closed with its editor's losing the keyboard.
    * </summary>
    * <param name="sender">The workbench.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnClosed(object? sender, EventArgs e)
    {
        Close();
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
        }

        _editor = editor;
        _action = null;
        if (editor is not null)
        {
            editor.Acting += OnActing;
            editor.Changed += OnChanged;
            _seen = (editor.Text, editor.Selections.Primary.Active);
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
    * Closes what a name means once the cursor moves, follows the call at it, and starts to
    * when a character that asks for it is typed.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnChanged(object? sender, EventArgs e)
    {
        EditorAction? action = _action;
        _action = null;
        if (_editor is not { } editor)
        {
            return;
        }

        (ITextSnapshot Text, int Cursor) now = (editor.Text, editor.Selections.Primary.Active);
        if (ReferenceEquals(now.Text, _seen.Text) && now.Cursor == _seen.Cursor)
        {
            return;
        }

        bool isEdited = !ReferenceEquals(now.Text, _seen.Text);
        _seen = now;
        if (_kind == NoteKind.Hover)
        {
            Close();
        }

        bool goesOn = _kind == NoteKind.Signatures;
        if (goesOn && _workbench.CompletableEditor != editor)
        {
            Close();
            return;
        }

        if (!goesOn && !(isEdited && action is { Kind: EditorActionKind.Type, Text: [char typed] } && Starts(editor, typed)))
        {
            return;
        }

        if (Find(CodeFeature.Signatures, editor) is { } navigator)
        {
            _ = AskSignaturesAsync(navigator, editor, isAsked: false);
        }
    }

    /**
    * <summary>
    * Whether a character just typed asks how the call at the cursor is written.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="typed">The character.</param>
    * <returns>True when it does.</returns>
    */
    private bool Starts(Editor editor, char typed)
    {
        return !_player.IsPlaying
            && _workbench.CompletableEditor == editor
            && editor.Buffer.Path is { } path
            && editor.GetSetting(EditorSettings.AutoSignatures)
            && Array.Exists(_navigators, navigator => navigator.GetSignatureTriggers(path).Contains(typed))
            && editor.KindAtCursor == SyntaxKind.Other;
    }

    /**
    * <summary>
    * Records that a question failed: the user goes on typing.
    * </summary>
    * <param name="exception">Why.</param>
    * <param name="path">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Asking about the code in {Path} failed.")]
    private partial void LogFailed(Exception exception, string path);
}
