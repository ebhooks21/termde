/**
* CodeNavigation.cs
* Author: Eric Hooks, 2026
* Purpose: Goes to where the name at the cursor is defined or used, renames it, lays files out,
* offers fixes and refactorings, and lists what a file declares.
*/

using System.Globalization;
using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Views;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Navigation;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Navigation;

/**
* <summary>
* What can be done with the code at the cursor. An answer that comes after the cursor moved or
* the text changed is dropped. Used on the editor's loop.
* </summary>
*/
public sealed partial class CodeNavigation : IDisposable
{
    /** <summary>How long saving waits for a file to be laid out.</summary> */
    public static readonly TimeSpan FormatLimit = TimeSpan.FromSeconds(2);

    /** <summary>How long messages show.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(3);

    /** <summary>What knows code.</summary> */
    private readonly ICodeNavigator[] _navigators;

    /** <summary>Changes files.</summary> */
    private readonly IWorkspaceEditor _editor;

    /** <summary>Goes to places.</summary> */
    private readonly PlaceHistory _places;

    /** <summary>The open files.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>Shows the editors.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Asks the user.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>Names files.</summary> */
    private readonly ConfigurationFiles _names;

    /** <summary>Times saving.</summary> */
    private readonly TimeProvider _time;

    /** <summary>Records failures.</summary> */
    private readonly ILogger<CodeNavigation> _logger;

    /** <summary>Takes back the last question.</summary> */
    private CancellationTokenSource? _asking;

    /**
    * <summary>
    * Creates the service, which lays files out as they are saved from now on, where the
    * settings say so.
    * </summary>
    * <param name="navigators">What knows code; for a file, the first that knows is asked.</param>
    * <param name="editor">Changes files.</param>
    * <param name="places">Goes to places.</param>
    * <param name="buffers">The open files.</param>
    * <param name="workbench">Shows the editors.</param>
    * <param name="dialogs">Asks the user.</param>
    * <param name="names">Names files.</param>
    * <param name="time">Times saving.</param>
    * <param name="logger">Records failures.</param>
    */
    public CodeNavigation(
        IEnumerable<ICodeNavigator> navigators,
        IWorkspaceEditor editor,
        PlaceHistory places,
        BufferManager buffers,
        Workbench workbench,
        IDialogService dialogs,
        ConfigurationFiles names,
        TimeProvider time,
        ILogger<CodeNavigation> logger)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        _navigators = [.. navigators];
        _editor = editor;
        _places = places;
        _buffers = buffers;
        _workbench = workbench;
        _dialogs = dialogs;
        _names = names;
        _time = time;
        _logger = logger;
        _buffers.BeforeSave = FormatBeforeSaveAsync;
    }

    /**
    * <summary>
    * Goes to where the name at the cursor is defined, declared, or implemented, or where its
    * type is; lists the places when there are several.
    * </summary>
    * <param name="feature">Which.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when the place shows.</returns>
    */
    public async Task GoToAsync(CodeFeature feature, CancellationToken cancellationToken = default)
    {
        string what = feature switch
        {
            CodeFeature.Declaration => "declaration",
            CodeFeature.TypeDefinition => "type definition",
            CodeFeature.Implementation => "implementation",
            _ => "definition",
        };
        if (await AskAsync(feature, $"find a {what}", (navigator, place, token) => navigator.FindAsync(feature, place, token), cancellationToken) is not { } asked)
        {
            return;
        }

        (CodePlace from, IReadOnlyList<CodeLocation> found) = asked;
        TextPosition cursor = from.Text.GetPosition(from.Offset);
        if (found.Count == 0)
        {
            Say($"No {what} found");
        }
        else if (found is [var only] && FilePaths.Comparer.Equals(only.Path, from.Path) && only.Range.Start <= cursor && cursor <= only.Range.End)
        {
            Say($"This is the {what}");
        }
        else if (found is [var single])
        {
            _places.GoTo(single.Path, single.Range.Start);
        }
        else
        {
            await ChooseAsync($"{char.ToUpperInvariant(what[0])}{what[1..]}s", found, cancellationToken);
        }
    }

    /**
    * <summary>
    * Lists where the name at the cursor is used, and goes to the one chosen.
    * </summary>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when the list is closed.</returns>
    */
    public async Task FindReferencesAsync(CancellationToken cancellationToken = default)
    {
        if (await AskAsync(CodeFeature.References, "find references", (navigator, place, token) => navigator.FindAsync(CodeFeature.References, place, token), cancellationToken) is not { } asked)
        {
            return;
        }

        if (asked.Answer.Count == 0)
        {
            Say("No references found");
            return;
        }

        await ChooseAsync(string.Create(CultureInfo.InvariantCulture, $"References ({asked.Answer.Count})"), asked.Answer, cancellationToken);
    }

    /**
    * <summary>
    * Goes back to where the cursor was before it went to a definition, a problem, or the like,
    * or forward again.
    * </summary>
    * <param name="back">True for back.</param>
    */
    public void Step(bool back)
    {
        if (!_places.Step(back))
        {
            Say(back ? "There is nowhere to go back to" : "There is nowhere to go forward to");
        }
    }

    /**
    * <summary>
    * Gives the name at the cursor another one, everywhere.
    * </summary>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when it is renamed.</returns>
    */
    public async Task RenameAsync(CancellationToken cancellationToken = default)
    {
        if (await AskAsync(CodeFeature.Rename, "rename", (navigator, place, token) => navigator.GetNameAsync(place, token), cancellationToken) is not { } asked)
        {
            return;
        }

        if (asked.Answer is not { } name)
        {
            Say("Nothing here can be renamed");
            return;
        }

        string? typed = await _dialogs.PromptAsync(
            new TextPrompt { Title = "Rename", Message = $"The new name of {name.Name}, wherever it is used:", Text = name.Name, Validate = text => string.IsNullOrWhiteSpace(text) ? "Enter a name" : null },
            cancellationToken);
        if (typed?.Trim() is not { } chosen || chosen == name.Name)
        {
            return;
        }

        if (await AskAsync(CodeFeature.Rename, "rename", (navigator, place, token) => navigator.RenameAsync(place, chosen, token), cancellationToken) is not { } changes)
        {
            return;
        }

        int count = _editor.Apply(changes.Answer);
        Say(count switch
        {
            0 => "Nothing was renamed",
            1 => $"Renamed {name.Name} to {chosen}",
            _ => string.Create(CultureInfo.InvariantCulture, $"Renamed {name.Name} to {chosen} in {count} files, not saved yet"),
        });
    }

    /**
    * <summary>
    * Lays the file out, or what is selected of it.
    * </summary>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    public async Task FormatAsync(CancellationToken cancellationToken = default)
    {
        if (_workbench.ActiveEditor is not { } editor)
        {
            return;
        }

        Selection selection = editor.Selections.Primary;
        bool isWhole = selection.IsCaret;
        TextSpan? span = isWhole ? null : selection.Kind == SelectionKind.Line ? LinesOf(editor.Text, selection) : TextSpan.FromBounds(selection.Start, selection.End);
        if (await AskAsync(
            isWhole ? CodeFeature.Format : CodeFeature.FormatSelection,
            isWhole ? "format this file" : "format a part of this file",
            (navigator, place, token) => navigator.FormatAsync(RequestFor(editor, place, span), token),
            cancellationToken) is not { } asked)
        {
            return;
        }

        if (asked.Answer is not { } file || _editor.Apply([file]) == 0)
        {
            Say("Already formatted");
        }
    }

    /**
    * <summary>
    * Lists the fixes and refactorings for the code at the cursor, or what is selected, and
    * does the one chosen.
    * </summary>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    public async Task ShowActionsAsync(CancellationToken cancellationToken = default)
    {
        if (_workbench.ActiveEditor is not { Buffer.Path: { } path } editor)
        {
            return;
        }

        Selection selection = editor.Selections.Primary;
        TextSpan span = selection.Kind == SelectionKind.Line ? LinesOf(editor.Text, selection) : TextSpan.FromBounds(selection.Start, selection.End);
        Diagnostic[] problems =
        [
            .. editor.Buffer.Diagnostics.Where(problem => problem.Span.Offset <= span.End && problem.Span.End >= span.Offset).Select(problem => problem.Diagnostic),
        ];
        if (await AskAsync(
            CodeFeature.Actions,
            "find code actions",
            (navigator, place, token) => navigator.GetActionsAsync(new CodeActionRequest(path, place.Text, span, problems), token),
            cancellationToken) is not { } asked)
        {
            return;
        }

        CodeAction? action = null;
        IReadOnlyList<CodeAction> choices = asked.Answer;
        do
        {
            if (choices.Count == 0)
            {
                Say("No code actions here");
                return;
            }

            PickList<CodeAction> list = new()
            {
                Title = action?.Title ?? "Code Actions",
                Items = [.. choices.Select(choice => new PickListItem<CodeAction>(choice, choice.Choices.Count > 0 ? choice.Title + "..." : choice.Title) { Description = choice.Kind.Length > 0 ? choice.Kind : null })],
                Placeholder = "Type to find an action",
            };
            action = (await _dialogs.PickAsync(list, cancellationToken))?.Value;
            choices = action?.Choices ?? [];
        }
        while (choices.Count > 0);

        if (action is not null && Find(CodeFeature.Actions, path) is { } navigator)
        {
            await navigator.RunActionAsync(action, cancellationToken);
        }
    }

    /**
    * <summary>
    * Lists what the file declares, from what the cursor is in, and goes to the one chosen.
    * </summary>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when the list is closed.</returns>
    */
    public async Task ShowOutlineAsync(CancellationToken cancellationToken = default)
    {
        if (await AskAsync(CodeFeature.Symbols, "list what this file declares", (navigator, place, token) => navigator.GetSymbolsAsync(place, token), cancellationToken) is not { } asked)
        {
            return;
        }

        (CodePlace from, IReadOnlyList<CodeSymbol> symbols) = asked;
        if (symbols.Count == 0)
        {
            Say("This file declares nothing");
            return;
        }

        CodeLines lines = new(_buffers);
        await lines.ReadAsync([from.Path], cancellationToken);
        TextPosition cursor = from.Text.GetPosition(from.Offset);
        int around = symbols.ToList().FindLastIndex(symbol => symbol.Whole.Start <= cursor && cursor <= symbol.Whole.End);
        PickList<CodeSymbol> list = new()
        {
            Title = "Outline",
            Items = [.. symbols.Select(symbol => new PickListItem<CodeSymbol>(symbol, new string(' ', symbol.Depth * 2) + symbol.Name) { Description = symbol.Kind })],
            Placeholder = "Type to find a name",
            SelectedIndex = around >= 0 ? around : null,
            Preview = (item, _) => Task.FromResult(lines.Around(new CodeLocation(from.Path, item.Value.Range))),
        };
        if (await _dialogs.PickAsync(list, cancellationToken) is { } chosen)
        {
            _places.GoTo(from.Path, chosen.Value.Range.Start);
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _buffers.BeforeSave = null;
        _asking?.Cancel();
        _asking = null;
    }

    /**
    * <summary>
    * Finds what knows something about a file.
    * </summary>
    * <param name="feature">What.</param>
    * <param name="path">The file.</param>
    * <returns>What knows; null when nothing does.</returns>
    */
    private ICodeNavigator? Find(CodeFeature feature, string path)
    {
        return Array.Find(_navigators, navigator => navigator.Supports(feature, path));
    }

    /**
    * <summary>
    * Asks about the code at the cursor, in the place of what was asked before.
    * </summary>
    * <typeparam name="T">The type of the answer.</typeparam>
    * <param name="feature">What to ask.</param>
    * <param name="purpose">What for, to tell the user when nothing knows, such as "rename".</param>
    * <param name="ask">Asks it.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>The place asked about, and the answer; null when nothing knows, which the user is told, or it came too late.</returns>
    */
    private async Task<(CodePlace Place, T Answer)?> AskAsync<T>(
        CodeFeature feature, string purpose, Func<ICodeNavigator, CodePlace, CancellationToken, Task<T>> ask, CancellationToken cancellationToken)
    {
        if (_workbench.ActiveEditor is not { } editor)
        {
            return null;
        }

        if (editor.Buffer.Path is not { } path || Find(feature, path) is not { } navigator)
        {
            Say($"No language server can {purpose} here");
            return null;
        }

        _asking?.Cancel();
        using CancellationTokenSource asking = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _asking = asking;
        CodePlace place = new(path, editor.Text, editor.Selections.Primary.Active);
        T answer;
        try
        {
            answer = await ask(navigator, place, asking.Token);
        }
        catch (OperationCanceledException) when (asking.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (_asking == asking)
            {
                _asking = null;
            }
        }

        // What the user does since is what matters now
        bool isCurrent = !asking.IsCancellationRequested && !_workbench.IsDialogOpen && _workbench.ActiveEditor == editor
            && ReferenceEquals(editor.Text, place.Text) && editor.Selections.Primary.Active == place.Offset;
        return isCurrent ? (place, answer) : null;
    }

    /**
    * <summary>
    * Lists places, and goes to the one chosen.
    * </summary>
    * <param name="title">The list's title.</param>
    * <param name="found">The places.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when the list is closed.</returns>
    */
    private async Task ChooseAsync(string title, IReadOnlyList<CodeLocation> found, CancellationToken cancellationToken)
    {
        CodeLines lines = new(_buffers);
        await lines.ReadAsync(found.Select(location => location.Path), cancellationToken);
        PickList<CodeLocation> list = new()
        {
            Title = title,
            Items =
            [
                .. found.Select(location => new PickListItem<CodeLocation>(location, string.Create(CultureInfo.InvariantCulture, $"{_names.DisplayInWorkspace(location.Path)}:{location.Range.Start.Line + 1}"))
                {
                    Description = lines.LineOf(location),
                }),
            ],
            Placeholder = "Type to find a place",
            SearchesDescriptions = true,
            Preview = (item, _) => Task.FromResult(lines.Around(item.Value)),
        };
        if (await _dialogs.PickAsync(list, cancellationToken) is { } chosen)
        {
            _places.GoTo(chosen.Value.Path, chosen.Value.Range.Start);
        }
    }

    /**
    * <summary>
    * Lays a file out before it is saved, where the settings say so. A file that cannot be laid
    * out, or not in time, is saved as it is.
    * </summary>
    * <param name="buffer">The file.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when it can be saved.</returns>
    */
    private async Task FormatBeforeSaveAsync(EditorBuffer buffer, CancellationToken cancellationToken)
    {
        if (buffer.Path is not { } path
            || _workbench.Editors.FirstOrDefault(open => open.Buffer == buffer) is not { } editor
            || !editor.GetSetting(EditorSettings.FormatOnSave)
            || Find(CodeFeature.Format, path) is not { } navigator)
        {
            return;
        }

        using CancellationTokenSource limit = new(FormatLimit, _time);
        using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        try
        {
            CodePlace place = new(path, editor.Text, 0);
            if (await navigator.FormatAsync(RequestFor(editor, place, span: null), either.Token) is { } file && !buffer.IsClosed)
            {
                _editor.Apply([file]);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Say($"{buffer.Name} was saved as it is: formatting took too long");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Whatever is wrong with it, the text is saved
            LogNotFormatted(exception, path);
            Say($"{buffer.Name} was saved as it is: {exception.Message}");
        }
    }

    /**
    * <summary>
    * Asks for a file to be laid out as it is indented.
    * </summary>
    * <param name="editor">Its editor.</param>
    * <param name="place">The file.</param>
    * <param name="span">The part; null for all of it.</param>
    * <returns>What to ask.</returns>
    */
    private static FormatRequest RequestFor(Editor editor, CodePlace place, TextSpan? span)
    {
        EditorOptions options = editor.Options;
        return new FormatRequest(place.Path, place.Text, span, options.IndentSize, options.InsertSpaces);
    }

    /**
    * <summary>
    * Gives the whole lines a selection of lines covers.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection.</param>
    * <returns>The lines, without the last one's end.</returns>
    */
    private static TextSpan LinesOf(ITextSnapshot text, Selection selection)
    {
        int last = text.GetPosition(selection.End).Line;
        return TextSpan.FromBounds(text.GetLineStart(text.GetPosition(selection.Start).Line), text.GetLineStart(last) + text.GetLineLength(last));
    }

    /**
    * <summary>
    * Tells the user something in the status bar.
    * </summary>
    * <param name="message">What.</param>
    */
    private void Say(string message)
    {
        _workbench.ShowStatusMessage(message, MessageDuration);
    }

    /**
    * <summary>
    * Records that a file was saved without being laid out.
    * </summary>
    * <param name="exception">Why.</param>
    * <param name="path">The file.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Path} was saved without being formatted.")]
    private partial void LogNotFormatted(Exception exception, string path);
}
