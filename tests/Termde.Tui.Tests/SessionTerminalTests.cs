/**
* SessionTerminalTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the terminal termde draws on: the text cursor is moved before it is
* shown and hidden while a frame is drawn (findings/0029), its shape is written when it
* changes and again after the terminal is taken back, and leaving the terminal gives the
* cursor back its own shape; and an underline's color takes the place of what stands for it.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Spectre.Tui;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;
using Termde.Tui.Rendering;
using Termde.Tui.Terminal;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="SessionTerminal"/> and the cursor sequences of <see cref="TerminalSequences"/>.
* </summary>
*/
public sealed class SessionTerminalTests : IDisposable
{
    /** <summary>The terminal device, 10 by 3 cells.</summary> */
    private readonly FakeTerminalDevice _device = new() { Size = new TerminalSize(10, 3) };

    /** <summary>The session, entered.</summary> */
    private readonly TerminalSession _session;

    /** <summary>The terminal under test.</summary> */
    private readonly SessionTerminal _terminal;

    /** <summary>Draws frames on it.</summary> */
    private readonly Renderer _renderer;

    /**
    * <summary>
    * Enters a session over a fake terminal and starts drawing on it.
    * </summary>
    */
    public SessionTerminalTests()
    {
        _session = new TerminalSession(_device, NullLogger<TerminalSession>.Instance);
        _session.Enter();
        _terminal = new SessionTerminal(_session, _device, Spectre.Console.ColorSystem.Standard);
        _renderer = new Renderer(_terminal);
        _renderer.NoTargetFps();
    }

    /**
    * <summary>
    * A frame with a cursor moves it to its cell and then shows it; the next frame hides it
    * first, so it does not jump from cell to cell as the frame is drawn, and a frame without
    * a cursor leaves it hidden.
    * </summary>
    */
    [Fact]
    public void TheCursorMovesBeforeItShows()
    {
        string first = Frame("ab", (2, 1));
        Assert.DoesNotContain(TerminalSequences.HideCursor, first, StringComparison.Ordinal);
        Assert.EndsWith(TerminalSequences.MoveTo(1, 2) + TerminalSequences.ShowCursor, first, StringComparison.Ordinal);
        Assert.Equal(1, Count(first, TerminalSequences.ShowCursor));

        string second = Frame("ac", (5, 2));
        Assert.StartsWith(TerminalSequences.HideCursor, second, StringComparison.Ordinal);
        Assert.EndsWith(TerminalSequences.MoveTo(2, 5) + TerminalSequences.ShowCursor, second, StringComparison.Ordinal);

        string hidden = Frame("ac", null);
        Assert.Equal(TerminalSequences.HideCursor + TerminalSequences.HideCursor, hidden);

        string after = Frame("ad", null);
        Assert.StartsWith(TerminalSequences.MoveTo(0, 1), after, StringComparison.Ordinal);
    }

    /** <summary>An underline's color is written where the terminal has exact colors, and nowhere does text blink or hide in its place.</summary> */
    [Fact]
    public void UnderlinesHaveTheirColors()
    {
        ThemeColor red = ThemeColor.Red;
        ThemeColor exact = ThemeColor.Rgb(1, 2, 3);
        ThemeColor[] more = [.. Enumerable.Range(20, 6).Select(ThemeColor.Indexed)];
        Dictionary<string, ThemeStyle> styles = new ThemeColor[] { red, exact }.Concat(more)
            .Select((color, index) => (Token: $"mark.t{index}", Style: new ThemeStyle { Underline = true, UnderlineColor = color, Bold = true }))
            .ToDictionary(style => style.Token, style => style.Style);
        styles["code"] = new ThemeStyle { Foreground = ThemeColor.Green };
        TuiTheme theme = TuiTheme.For(new Theme("test", styles));
        Assert.Equal([red, exact, .. more[..5]], theme.UnderlineColors);

        string Written(Spectre.Console.ColorSystem colors, string mark)
        {
            SessionTerminal terminal = new(_session, _device, colors);
            Assert.True(terminal.SetUnderlineColors(theme.UnderlineColors));
            Assert.False(terminal.SetUnderlineColors(theme.UnderlineColors));
            Renderer renderer = new(terminal);
            renderer.NoTargetFps();
            int from = _device.Output.Length;
            renderer.Draw((context, _) => context.SetString(0, 0, "ab", theme.Get(mark, "code", "", ""), 10));
            return _device.Output[from..];
        }

        Assert.Contains("\e[1;4m\e[58:5:1m\e[38;5;2mab", Written(Spectre.Console.ColorSystem.TrueColor, "mark.t0"), StringComparison.Ordinal);
        Assert.Contains("\e[1;4m\e[58:2::1:2:3m\e[38;5;2mab", Written(Spectre.Console.ColorSystem.TrueColor, "mark.t1"), StringComparison.Ordinal);
        Assert.Contains("\e[1;4m\e[58:5:24m\e[38;5;2mab", Written(Spectre.Console.ColorSystem.TrueColor, "mark.t6"), StringComparison.Ordinal);
        Assert.Contains("\e[1;4m\e[38;5;2mab", Written(Spectre.Console.ColorSystem.TrueColor, "mark.t7"), StringComparison.Ordinal);
        Assert.Contains("\e[1;4m\e[38;5;2mab", Written(Spectre.Console.ColorSystem.EightBit, "mark.t6"), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The cursor's shape is written before the frame when it changes, and again after the
    * terminal was taken back.
    * </summary>
    */
    [Fact]
    public void TheShapeIsWrittenWhenItChanges()
    {
        _terminal.SetCursorStyle(CursorShape.Block, blinking: true);
        Assert.StartsWith(TerminalSequences.CursorStyle(CursorShape.Block, true), Frame("a", (0, 0)), StringComparison.Ordinal);
        Assert.DoesNotContain(" q", Frame("b", (0, 0)), StringComparison.Ordinal);

        _terminal.SetCursorStyle(CursorShape.Bar, blinking: false);
        Assert.Contains("\e[6 q", Frame("c", (0, 0)), StringComparison.Ordinal);

        _terminal.ForgetCursorStyle();
        Assert.Contains("\e[6 q", Frame("d", (0, 0)), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Each shape has DECSCUSR's blinking and steady style.
    * </summary>
    * <param name="shape">The shape.</param>
    * <param name="blinking">Whether it blinks.</param>
    * <param name="expected">The sequence.</param>
    */
    [Theory]
    [InlineData(CursorShape.Block, true, "\e[1 q")]
    [InlineData(CursorShape.Block, false, "\e[2 q")]
    [InlineData(CursorShape.Underline, true, "\e[3 q")]
    [InlineData(CursorShape.Underline, false, "\e[4 q")]
    [InlineData(CursorShape.Bar, true, "\e[5 q")]
    [InlineData(CursorShape.Bar, false, "\e[6 q")]
    public void ShapesHaveTheirSequences(CursorShape shape, bool blinking, string expected)
    {
        Assert.Equal(expected, TerminalSequences.CursorStyle(shape, blinking));
    }

    /**
    * <summary>
    * Leaving the terminal gives the cursor the terminal's own shape before showing it.
    * </summary>
    */
    [Fact]
    public void LeavingResetsTheShape()
    {
        Assert.Contains(TerminalSequences.ResetCursorStyle + TerminalSequences.ShowCursor, TerminalSequences.Leave, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Ends the session.
    * </summary>
    */
    public void Dispose()
    {
        _terminal.Dispose();
        _session.Dispose();
    }

    /**
    * <summary>
    * Counts a text's occurrences in another.
    * </summary>
    * <param name="text">The text searched.</param>
    * <param name="value">The text counted.</param>
    * <returns>The occurrences.</returns>
    */
    private static int Count(string text, string value)
    {
        return (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;
    }

    /**
    * <summary>
    * Draws a frame of text on the first row, with the cursor at a cell or hidden.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="cursor">The cursor's column and row; null to hide it.</param>
    * <returns>What the frame wrote.</returns>
    */
    private string Frame(string text, (int Column, int Row)? cursor)
    {
        int from = _device.Output.Length;
        _renderer.Draw((context, _) =>
        {
            context.SetString(0, 0, text, Spectre.Console.Style.Plain, 10);
            if (cursor is { } cell)
            {
                context.SetCursorPosition(cell.Column, cell.Row);
            }
        });
        return _device.Output[from..];
    }
}
