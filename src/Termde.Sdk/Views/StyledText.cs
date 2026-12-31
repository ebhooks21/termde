/**
* StyledText.cs
* Author: Eric Hooks, 2026
* Purpose: Text with styles, as the workbench gives it to a frontend: spans of text, each
* with a style token that the frontend's theme turns into colors.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* A run of text drawn in one style. The style is a token from <see cref="StyleTokens"/>
* (such as "text.heading"), not a color: the frontend's theme decides how it looks, so a
* graphical frontend can draw the same text its own way.
* </summary>
* <param name="Text">The text, without line breaks.</param>
* <param name="Style">The style token; empty for the default style of the place it is shown.</param>
*/
public sealed record StyledSpan(string Text, string Style = StyleTokens.Default)
{
    /** <summary>The token of a mark laid over the style, such as an error's underline, which keeps the text's colors; empty for none.</summary> */
    public string Mark { get; init; } = StyleTokens.Default;
}

/**
* <summary>
* One line of styled text, without a line break.
* </summary>
* <param name="Spans">The spans, left to right.</param>
*/
public sealed record StyledLine(IReadOnlyList<StyledSpan> Spans)
{
    /** <summary>A line with no text.</summary> */
    public static StyledLine Empty { get; } = new([]);

    /** <summary>The text of the line, without styles.</summary> */
    public string Text => string.Concat(Spans.Select(span => span.Text));

    /**
    * <summary>
    * Creates a line in one style.
    * </summary>
    * <param name="text">The text, without line breaks.</param>
    * <param name="style">The style token; empty for the default style.</param>
    * <returns>The line.</returns>
    */
    public static StyledLine Plain(string text, string style = StyleTokens.Default)
    {
        return new StyledLine([new StyledSpan(text, style)]);
    }
}
