/**
* FakeNavigator.cs
* Author: Eric Hooks, 2026
* Purpose: Knows of code what a test says, and records what it is asked.
*/

using Termde.Sdk.Navigation;
using Termde.Sdk.Text;

namespace Termde.Core.Tests.Navigation;

/**
* <summary>
* Answers with what a test sets.
* </summary>
*/
internal sealed class FakeNavigator : ICodeNavigator
{
    /** <summary>What it cannot do.</summary> */
    public HashSet<CodeFeature> Lacks { get; } = [];

    /** <summary>What was asked, such as "Hover 4".</summary> */
    public List<string> Asked { get; } = [];

    /** <summary>What names mean.</summary> */
    public List<CodeNote> Notes { get; } = [];

    /** <summary>How calls are written; null for no call.</summary> */
    public Func<CodePlace, CodeSignatures?> Signatures { get; set; } = _ => null;

    /** <summary>The places found.</summary> */
    public List<CodeLocation> Locations { get; } = [];

    /** <summary>The name that can be renamed.</summary> */
    public CodeName? Name { get; set; }

    /** <summary>What renaming changes, for the new name.</summary> */
    public Func<CodePlace, string, IReadOnlyList<FileEdits>> Renaming { get; set; } = (_, _) => [];

    /** <summary>What formatting changes.</summary> */
    public Func<FormatRequest, IReadOnlyList<TextEdit>> Formatting { get; set; } = _ => [];

    /** <summary>The actions.</summary> */
    public List<CodeAction> Actions { get; } = [];

    /** <summary>What the file declares.</summary> */
    public List<CodeSymbol> Symbols { get; } = [];

    /** <summary>What answers wait for; null to answer at once.</summary> */
    public TaskCompletionSource? Held { get; set; }

    /** <inheritdoc/> */
    public bool Supports(CodeFeature feature, string path)
    {
        return !Lacks.Contains(feature);
    }

    /** <inheritdoc/> */
    public IReadOnlySet<char> GetSignatureTriggers(string path)
    {
        return new HashSet<char> { '(', ',' };
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<CodeNote>> HoverAsync(CodePlace place, CancellationToken cancellationToken)
    {
        return AnswerAsync<IReadOnlyList<CodeNote>>($"Hover {place.Offset}", () => [.. Notes], cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<CodeSignatures?> GetSignaturesAsync(CodePlace place, CancellationToken cancellationToken)
    {
        return AnswerAsync($"Signatures {place.Offset}", () => Signatures(place), cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<CodeLocation>> FindAsync(CodeFeature feature, CodePlace place, CancellationToken cancellationToken)
    {
        return AnswerAsync<IReadOnlyList<CodeLocation>>($"{feature} {place.Offset}", () => [.. Locations], cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<CodeName?> GetNameAsync(CodePlace place, CancellationToken cancellationToken)
    {
        return AnswerAsync($"Name {place.Offset}", () => Name, cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<FileEdits>> RenameAsync(CodePlace place, string name, CancellationToken cancellationToken)
    {
        return AnswerAsync($"Rename {name}", () => Renaming(place, name), cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<FileEdits?> FormatAsync(FormatRequest request, CancellationToken cancellationToken)
    {
        return AnswerAsync<FileEdits?>(
            $"Format {request.Span?.Offset}-{request.Span?.End} {request.IndentSize} {request.InsertSpaces}",
            () => new FileEdits(request.Path, request.Text, _ => Formatting(request)),
            cancellationToken);
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<CodeAction>> GetActionsAsync(CodeActionRequest request, CancellationToken cancellationToken)
    {
        return AnswerAsync<IReadOnlyList<CodeAction>>($"Actions {request.Span.Offset}-{request.Span.End} {request.Diagnostics.Count}", () => [.. Actions], cancellationToken);
    }

    /** <inheritdoc/> */
    public Task RunActionAsync(CodeAction action, CancellationToken cancellationToken)
    {
        Asked.Add($"Run {action.Title}");
        return Task.CompletedTask;
    }

    /** <inheritdoc/> */
    public Task<IReadOnlyList<CodeSymbol>> GetSymbolsAsync(CodePlace place, CancellationToken cancellationToken)
    {
        return AnswerAsync<IReadOnlyList<CodeSymbol>>("Symbols", () => [.. Symbols], cancellationToken);
    }

    /**
    * <summary>
    * Answers, once nothing holds it.
    * </summary>
    * <typeparam name="T">The type of the answer.</typeparam>
    * <param name="asked">What was asked.</param>
    * <param name="answer">Gives the answer.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>The answer.</returns>
    */
    private async Task<T> AnswerAsync<T>(string asked, Func<T> answer, CancellationToken cancellationToken)
    {
        Asked.Add(asked);
        if (Held is { } held)
        {
            await held.Task.WaitAsync(cancellationToken);
        }

        return answer();
    }
}
