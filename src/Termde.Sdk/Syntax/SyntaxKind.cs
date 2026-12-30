/**
* SyntaxKind.cs
* Author: Eric Hooks, 2026
* Purpose: What kind of text a piece of highlighted code is, as VS Code's standard token types
* say: a comment, a string, a regular expression, or other code. Typing help asks it, so a
* quote typed in a comment is not paired and a bracket in a string is not matched.
*/

namespace Termde.Sdk.Syntax;

/**
* <summary>
* What kind of text a piece of code is: VS Code's standard token types, which a language's
* configuration names in an auto-closing pair's <c>notIn</c> ("string", "comment").
* </summary>
*/
public enum SyntaxKind
{
    /** <summary>Code: none of the others.</summary> */
    Other,

    /** <summary>A comment.</summary> */
    Comment,

    /** <summary>A string literal.</summary> */
    StringLiteral,

    /** <summary>A regular expression.</summary> */
    RegularExpression,
}
