/**
* CodeNavigation.cs
* Author: Eric Hooks, 2026
* Purpose: What is known of code: where names are defined and used, what they mean, how a call
* is written, what a file declares, and the changes that can be made to it.
*/

using Termde.Sdk.Diagnostics;
using Termde.Sdk.Text;

namespace Termde.Sdk.Navigation;

/**
* <summary>
* What can be asked about code.
* </summary>
*/
public enum CodeFeature
{
    /** <summary>What the name at a place means.</summary> */
    Hover,

    /** <summary>How the call at a place is written.</summary> */
    Signatures,

    /** <summary>Where a name is defined.</summary> */
    Definition,

    /** <summary>Where a name is declared, as in a C header.</summary> */
    Declaration,

    /** <summary>Where the type of a name is defined.</summary> */
    TypeDefinition,

    /** <summary>Where an interface or its member is implemented.</summary> */
    Implementation,

    /** <summary>Where a name is used.</summary> */
    References,

    /** <summary>Giving a name another one, everywhere.</summary> */
    Rename,

    /** <summary>Laying a whole file out as its language is usually written.</summary> */
    Format,

    /** <summary>Laying a part of a file out.</summary> */
    FormatSelection,

    /** <summary>Fixes and refactorings.</summary> */
    Actions,

    /** <summary>What a file declares.</summary> */
    Symbols,
}

/**
* <summary>
* A place in a file, to ask about.
* </summary>
* <param name="Path">The file's full path.</param>
* <param name="Text">Its text.</param>
* <param name="Offset">Where in it.</param>
*/
public sealed record CodePlace(string Path, ITextSnapshot Text, int Offset);

/**
* <summary>
* A part of a file, open or not.
* </summary>
* <param name="Path">The file's full path.</param>
* <param name="Range">The part, such as a name.</param>
*/
public sealed record CodeLocation(string Path, TextRange Range);

/**
* <summary>
* Something to read about code.
* </summary>
* <param name="Text">The text.</param>
* <param name="IsMarkdown">Whether it is written in Markdown.</param>
*/
public sealed record CodeNote(string Text, bool IsMarkdown);

/**
* <summary>
* One way to write a call.
* </summary>
* <param name="Label">The whole of it, such as "add(int a, int b)".</param>
*/
public sealed record CodeSignature(string Label)
{
    /** <summary>The part of the label that is the argument at the cursor; null for none.</summary> */
    public TextSpan? Parameter { get; init; }

    /** <summary>What to read about that argument; null for nothing.</summary> */
    public CodeNote? ParameterNote { get; init; }

    /** <summary>What to read about the call; null for nothing.</summary> */
    public CodeNote? Note { get; init; }
}

/**
* <summary>
* The ways to write the call at the cursor.
* </summary>
* <param name="Signatures">The ways, at least one.</param>
* <param name="Active">Which of them fits what is written so far.</param>
*/
public sealed record CodeSignatures(IReadOnlyList<CodeSignature> Signatures, int Active);

/**
* <summary>
* Something a file declares.
* </summary>
* <param name="Name">Its name.</param>
* <param name="Kind">What it is, in one or two words, such as "class".</param>
* <param name="Range">Where its name is.</param>
* <param name="Whole">Where all of it is.</param>
* <param name="Depth">How many others it is in.</param>
*/
public sealed record CodeSymbol(string Name, string Kind, TextRange Range, TextRange Whole, int Depth);

/**
* <summary>
* What to change in a file.
* </summary>
* <param name="Path">The file's full path.</param>
* <param name="Text">The text the changes are for, which the file must still have when it is open; null for the text it has.</param>
* <param name="GetEdits">Gives the changes, for the file's text: files not open are only read when they are changed.</param>
*/
public sealed record FileEdits(string Path, ITextSnapshot? Text, Func<ITextSnapshot, IReadOnlyList<TextEdit>> GetEdits);

/**
* <summary>
* The name at a place, to give another one.
* </summary>
* <param name="Span">Where it is.</param>
* <param name="Name">What it is called now.</param>
*/
public sealed record CodeName(TextSpan Span, string Name);

/**
* <summary>
* A change that can be made to the code at a place: a fix, or a refactoring.
* </summary>
* <param name="Title">What it does, such as "Import HashMap".</param>
*/
public sealed record CodeAction(string Title)
{
    /** <summary>What kind it is, for the user, such as "quick fix"; empty when it does not say.</summary> */
    public string Kind { get; init; } = string.Empty;

    /** <summary>Whether it is the likeliest one.</summary> */
    public bool IsPreferred { get; init; }

    /** <summary>The ones to choose from in its place; empty for an action that is one itself.</summary> */
    public IReadOnlyList<CodeAction> Choices { get; init; } = [];

    /** <summary>What the source keeps with it to do it.</summary> */
    public object? Data { get; init; }
}

/**
* <summary>
* Asks for the changes that can be made to a part of a file.
* </summary>
* <param name="Path">The file's full path.</param>
* <param name="Text">Its text.</param>
* <param name="Span">The part: what is selected, or only the cursor.</param>
* <param name="Diagnostics">The problems there, to fix.</param>
*/
public sealed record CodeActionRequest(string Path, ITextSnapshot Text, TextSpan Span, IReadOnlyList<Diagnostic> Diagnostics);

/**
* <summary>
* Asks for a file to be laid out.
* </summary>
* <param name="Path">The file's full path.</param>
* <param name="Text">Its text.</param>
* <param name="Span">The part to lay out; null for all of it.</param>
* <param name="IndentSize">The cells of a level of indentation.</param>
* <param name="InsertSpaces">Whether to indent with spaces rather than tabs.</param>
*/
public sealed record FormatRequest(string Path, ITextSnapshot Text, TextSpan? Span, int IndentSize, bool InsertSpaces);
