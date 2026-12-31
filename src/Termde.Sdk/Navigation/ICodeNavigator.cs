/**
* ICodeNavigator.cs
* Author: Eric Hooks, 2026
* Purpose: Lets any feature know its way around the code of some files, and change it. The
* language servers do.
*/

namespace Termde.Sdk.Navigation;

/**
* <summary>
* Knows its way around the code of some files. Its methods are called on the editor's loop;
* one that asks for something <see cref="Supports"/> denies gets nothing.
* </summary>
*/
public interface ICodeNavigator
{
    /**
    * <summary>
    * Tells whether something can be asked about a file now.
    * </summary>
    * <param name="feature">What.</param>
    * <param name="path">The file's full path.</param>
    * <returns>True when it can.</returns>
    */
    bool Supports(CodeFeature feature, string path);

    /**
    * <summary>
    * Tells which characters ask for <see cref="CodeFeature.Signatures"/> as they are typed,
    * such as the ( of a call. Called at every key, so it must be quick.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <returns>The characters; none when it knows no calls of the file.</returns>
    */
    IReadOnlySet<char> GetSignatureTriggers(string path);

    /**
    * <summary>
    * Finds what the name at a place means.
    * </summary>
    * <param name="place">The place.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>What there is to read about it; empty for nothing.</returns>
    */
    Task<IReadOnlyList<CodeNote>> HoverAsync(CodePlace place, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds how the call at a place is written.
    * </summary>
    * <param name="place">The place.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The ways to write it; null when there is no call.</returns>
    */
    Task<CodeSignatures?> GetSignaturesAsync(CodePlace place, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds where the name at a place is defined, declared, implemented, or used.
    * </summary>
    * <param name="feature">Which: <see cref="CodeFeature.Definition"/> to <see cref="CodeFeature.References"/>, which has the definition too.</param>
    * <param name="place">The place.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The places, each once.</returns>
    */
    Task<IReadOnlyList<CodeLocation>> FindAsync(CodeFeature feature, CodePlace place, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds the name at a place that can be given another one.
    * </summary>
    * <param name="place">The place.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The name; null when there is none that can.</returns>
    */
    Task<CodeName?> GetNameAsync(CodePlace place, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds what to change to give the name at a place another one, in every file.
    * </summary>
    * <param name="place">The place.</param>
    * <param name="name">The new name.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The changes; empty for none.</returns>
    */
    Task<IReadOnlyList<FileEdits>> RenameAsync(CodePlace place, string name, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds what to change to lay a file, or a part of it, out.
    * </summary>
    * <param name="request">The file, and how it is indented.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The changes; null for none.</returns>
    */
    Task<FileEdits?> FormatAsync(FormatRequest request, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds the fixes and refactorings for a part of a file.
    * </summary>
    * <param name="request">The part.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>The actions, the likeliest first.</returns>
    */
    Task<IReadOnlyList<CodeAction>> GetActionsAsync(CodeActionRequest request, CancellationToken cancellationToken);

    /**
    * <summary>
    * Does an action it gave.
    * </summary>
    * <param name="action">The action, one without <see cref="CodeAction.Choices"/>.</param>
    * <param name="cancellationToken">Gives it up.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    Task RunActionAsync(CodeAction action, CancellationToken cancellationToken);

    /**
    * <summary>
    * Finds what a file declares.
    * </summary>
    * <param name="place">The file; where in it does not matter.</param>
    * <param name="cancellationToken">Canceled when the answer is no longer wanted.</param>
    * <returns>What it declares, each before what is in it.</returns>
    */
    Task<IReadOnlyList<CodeSymbol>> GetSymbolsAsync(CodePlace place, CancellationToken cancellationToken);
}
