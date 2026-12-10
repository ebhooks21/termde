/**
* TerminalInputParserTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the terminal input parser: the sequences the Phase 0 spike checked in
* real terminals, the kitty keyboard protocol, mouse reports, bracketed paste, focus reports,
* replies, sequences split across reads, and the escape timeout.
*/

using System.Text;
using Termde.Sdk.Input;
using Termde.Sdk.Keys;
using Termde.Tui.Input;

namespace Termde.Tui.Tests;

/**
* <summary>
* Tests for <see cref="TerminalInputParser"/>.
* </summary>
*/
public sealed class TerminalInputParserTests
{
    /** <summary>The parser under test.</summary> */
    private readonly TerminalInputParser _parser = new();

    /**
    * <summary>
    * Keys in the legacy encoding: control bytes, text, Alt as an Escape prefix, and CSI and
    * SS3 sequences with xterm modifiers (the spike's sequences, findings/0004).
    * </summary>
    * <param name="input">The bytes, with \e for Escape.</param>
    * <param name="expected">The chord, in key binding form.</param>
    */
    [Theory]
    [InlineData("\u0013", "ctrl+s")]
    [InlineData("\u0003", "ctrl+c")]
    [InlineData("\u0011", "ctrl+q")]
    [InlineData("\u0000", "ctrl+space")]
    [InlineData("\u0008", "ctrl+h")]
    [InlineData("\u001c", "ctrl+\\")]
    [InlineData("\u001f", "ctrl+_")]
    [InlineData("\t", "tab")]
    [InlineData("\r", "enter")]
    [InlineData("\u007f", "backspace")]
    [InlineData("a", "a")]
    [InlineData("G", "G")]
    [InlineData(" ", "space")]
    [InlineData("é", "é")]
    [InlineData("😀", "😀")]
    [InlineData("\ex", "alt+x")]
    [InlineData("\eX", "alt+shift+x")]
    [InlineData("\e\r", "alt+enter")]
    [InlineData("\e\u0001", "ctrl+alt+a")]
    [InlineData("\e\u007f", "alt+backspace")]
    [InlineData("\e[A", "up")]
    [InlineData("\e[B", "down")]
    [InlineData("\e[1;5D", "ctrl+left")]
    [InlineData("\e[1;5C", "ctrl+right")]
    [InlineData("\e[1;2C", "shift+right")]
    [InlineData("\e[1;6C", "ctrl+shift+right")]
    [InlineData("\e[1;3D", "alt+left")]
    [InlineData("\e[1;9A", "super+up")]
    [InlineData("\e\e[A", "alt+up")]
    [InlineData("\eOA", "up")]
    [InlineData("\eO5C", "ctrl+right")]
    [InlineData("\e[Z", "shift+tab")]
    [InlineData("\e[H", "home")]
    [InlineData("\e[F", "end")]
    [InlineData("\eOH", "home")]
    [InlineData("\e[1~", "home")]
    [InlineData("\e[4~", "end")]
    [InlineData("\e[2~", "insert")]
    [InlineData("\e[3~", "delete")]
    [InlineData("\e[3;5~", "ctrl+delete")]
    [InlineData("\e[5~", "pageup")]
    [InlineData("\e[6~", "pagedown")]
    [InlineData("\eOP", "f1")]
    [InlineData("\eOS", "f4")]
    [InlineData("\e[1;2P", "shift+f1")]
    [InlineData("\e[15~", "f5")]
    [InlineData("\e[21~", "f10")]
    [InlineData("\e[24~", "f12")]
    [InlineData("\e[24;5~", "ctrl+f12")]
    [InlineData("\e[25~", "f13")]
    [InlineData("\e[34~", "f20")]
    [InlineData("\e[[A", "f1")]
    [InlineData("\e[[E", "f5")]
    [InlineData("\eOM", "enter")]
    [InlineData("\eOp", "0")]
    [InlineData("\eOk", "plus")]
    [InlineData("\e[27;5;105~", "ctrl+i")]
    [InlineData("\e[27;6;115~", "ctrl+shift+s")]
    public void ParsesLegacyKeys(string input, string expected)
    {
        Assert.Equal([KeyChord.Parse(expected)], Keys(Parse(input)));
    }

    /**
    * <summary>
    * The kitty keyboard protocol reports keys by code point with all their modifiers, so
    * chords the legacy encoding merges are told apart; key releases are ignored.
    * </summary>
    * <param name="input">The bytes.</param>
    * <param name="expected">The chord, in key binding form.</param>
    */
    [Theory]
    [InlineData("\e[112;6u", "ctrl+shift+p")]
    [InlineData("\e[115;6u", "ctrl+shift+s")]
    [InlineData("\e[105;5u", "ctrl+i")]
    [InlineData("\e[9;5u", "ctrl+tab")]
    [InlineData("\e[13;5u", "ctrl+enter")]
    [InlineData("\e[127;5u", "ctrl+backspace")]
    [InlineData("\e[27u", "escape")]
    [InlineData("\e[27;3u", "alt+escape")]
    [InlineData("\e[97;3u", "alt+a")]
    [InlineData("\e[32;5u", "ctrl+space")]
    [InlineData("\e[97;9u", "super+a")]
    [InlineData("\e[97;69u", "ctrl+a")]
    [InlineData("\e[97;5:1u", "ctrl+a")]
    [InlineData("\e[97:65;6u", "ctrl+shift+a")]
    [InlineData("\e[57376u", "f13")]
    [InlineData("\e[57387;2u", "shift+f24")]
    [InlineData("\e[57399u", "0")]
    [InlineData("\e[57413u", "plus")]
    [InlineData("\e[57414u", "enter")]
    [InlineData("\e[57419;5u", "ctrl+up")]
    [InlineData("\e[57426u", "delete")]
    [InlineData("\e[13~", "f3")]
    public void ParsesKittyKeys(string input, string expected)
    {
        Assert.Equal([KeyChord.Parse(expected)], Keys(Parse(input)));
    }

    /**
    * <summary>
    * Key releases and keys termde does not use (Caps Lock, media keys, F25 and up, the
    * keypad's middle key) produce nothing.
    * </summary>
    * <param name="input">The bytes.</param>
    */
    [Theory]
    [InlineData("\e[97;1:3u")]
    [InlineData("\e[97;5:3u")]
    [InlineData("\e[57358u")]
    [InlineData("\e[57428u")]
    [InlineData("\e[57441;2u")]
    [InlineData("\e[57388u")]
    [InlineData("\e[57427~")]
    public void IgnoresKeysTermdeDoesNotUse(string input)
    {
        Assert.Empty(Parse(input));
        Assert.False(_parser.HasPending);
    }

    /**
    * <summary>
    * SGR mouse reports: buttons, drags, releases, moves, the wheel, and modifiers, with
    * columns and rows from 0.
    * </summary>
    * <param name="input">The bytes.</param>
    * <param name="action">The action.</param>
    * <param name="button">The button.</param>
    * <param name="column">The column.</param>
    * <param name="row">The row.</param>
    * <param name="modifiers">The modifiers.</param>
    */
    [Theory]
    [InlineData("\e[<0;10;5M", MouseAction.Press, MouseButton.Left, 9, 4, KeyModifiers.None)]
    [InlineData("\e[<32;11;5M", MouseAction.Drag, MouseButton.Left, 10, 4, KeyModifiers.None)]
    [InlineData("\e[<0;11;5m", MouseAction.Release, MouseButton.Left, 10, 4, KeyModifiers.None)]
    [InlineData("\e[<2;20;6M", MouseAction.Press, MouseButton.Right, 19, 5, KeyModifiers.None)]
    [InlineData("\e[<1;1;1M", MouseAction.Press, MouseButton.Middle, 0, 0, KeyModifiers.None)]
    [InlineData("\e[<35;3;4M", MouseAction.Move, MouseButton.None, 2, 3, KeyModifiers.None)]
    [InlineData("\e[<64;30;10M", MouseAction.Press, MouseButton.WheelUp, 29, 9, KeyModifiers.None)]
    [InlineData("\e[<65;30;10M", MouseAction.Press, MouseButton.WheelDown, 29, 9, KeyModifiers.None)]
    [InlineData("\e[<16;5;5M", MouseAction.Press, MouseButton.Left, 4, 4, KeyModifiers.Ctrl)]
    [InlineData("\e[<12;5;5M", MouseAction.Press, MouseButton.Left, 4, 4, KeyModifiers.Shift | KeyModifiers.Alt)]
    [InlineData("\e[<0;300;100M", MouseAction.Press, MouseButton.Left, 299, 99, KeyModifiers.None)]
    public void ParsesSgrMouseReports(string input, MouseAction action, MouseButton button, int column, int row, KeyModifiers modifiers)
    {
        Assert.Equal([new TerminalInput.Mouse(action, button, column, row, modifiers)], Parse(input));
    }

    /**
    * <summary>
    * Legacy mouse reports (three bytes, each a value plus 32) are decoded, not typed as text.
    * </summary>
    */
    [Fact]
    public void ParsesLegacyMouseReports()
    {
        Assert.Equal(
            [
                new TerminalInput.Mouse(MouseAction.Press, MouseButton.Left, 9, 4, KeyModifiers.None),
                new TerminalInput.Mouse(MouseAction.Release, MouseButton.None, 9, 4, KeyModifiers.None),
                new TerminalInput.Mouse(MouseAction.Press, MouseButton.WheelDown, 0, 0, KeyModifiers.None),
            ],
            Parse("\e[M *%\e[M#*%\e[Ma!!"));
    }

    /**
    * <summary>
    * Bracketed paste is one event with the text exactly as pasted, even when it contains
    * what would otherwise be keys and sequences, and even when it and its end marker are
    * split across reads.
    * </summary>
    */
    [Fact]
    public void ParsesBracketedPaste()
    {
        Assert.Equal([new TerminalInput.Paste("hello\r\nworld")], Parse("\e[200~hello\r\nworld\e[201~"));
        Assert.Equal([new TerminalInput.Paste("\u0011\e[A ctrl+q and up")], Parse("\e[200~\u0011\e[A ctrl+q and up\e[201~"));
        Assert.Equal([new TerminalInput.Paste(string.Empty)], Parse("\e[200~\e[201~"));

        string[] reads = ["x\e[2", "00~fi", "rst é", "© \e[2", "01", "~y"];
        List<TerminalInput> events = [];
        foreach (string read in reads)
        {
            events.AddRange(Parse(read));
            Assert.False(_parser.HasPending && _parser.IsPasting);
        }

        Assert.Equal([Key("x"), new TerminalInput.Paste("first é© "), Key("y")], events);
        Assert.False(_parser.IsPasting);
    }

    /**
    * <summary>
    * A long paste arriving in many reads is collected whole.
    * </summary>
    */
    [Fact]
    public void ParsesALongPasteInManyReads()
    {
        string text = string.Concat(Enumerable.Range(0, 20_000).Select(number => $"line {number}\n"));
        byte[] bytes = Encoding.UTF8.GetBytes($"\e[200~{text}\e[201~");
        List<TerminalInput> events = [];
        for (int offset = 0; offset < bytes.Length; offset += 4096)
        {
            _parser.Parse(bytes.AsSpan(offset, Math.Min(4096, bytes.Length - offset)), events);
        }

        Assert.Equal([new TerminalInput.Paste(text)], events);
    }

    /**
    * <summary>
    * Focus reports and the replies to the keyboard protocol and device attributes queries.
    * </summary>
    */
    [Fact]
    public void ParsesFocusReportsAndReplies()
    {
        Assert.Equal(
            [
                new TerminalInput.Focus(false),
                new TerminalInput.Focus(true),
                new TerminalInput.KeyboardProtocolReply(0),
                new TerminalInput.KeyboardProtocolReply(1),
                new TerminalInput.DeviceAttributesReply("62;22"),
            ],
            Parse("\e[O\e[I\e[?0u\e[?1u\e[?62;22c"));
    }

    /**
    * <summary>
    * Sequences termde does not know are reported as unrecognized and skipped whole, so their
    * bytes are never typed as text; control strings end at ST or BEL.
    * </summary>
    */
    [Fact]
    public void SkipsUnrecognizedSequencesWhole()
    {
        Assert.Equal(
            [
                new TerminalInput.Unrecognized("\\e[>1;10;0c"),
                Key("a"),
                new TerminalInput.Unrecognized("\\eP>|kitty(0.36)\\e\\"),
                Key("b"),
                new TerminalInput.Unrecognized("\\e]52;c;aGk=\\x07"),
                Key("c"),
                new TerminalInput.Unrecognized("\\e[9q"),
                new TerminalInput.Unrecognized("\\eOz"),
                new TerminalInput.Unrecognized("\\xFF"),
                new TerminalInput.Unrecognized("\\xC2\\x80"),
            ],
            Parse("\e[>1;10;0ca\eP>|kitty(0.36)\e\\b\e]52;c;aGk=\u0007c\e[9q\eOz"u8.ToArray().Concat(new byte[] { 0xFF, 0xC2, 0x80 }).ToArray()));
    }

    /**
    * <summary>
    * A sequence split across reads waits for its rest; so does a UTF-8 character.
    * </summary>
    */
    [Fact]
    public void JoinsSequencesSplitAcrossReads()
    {
        Assert.Empty(Parse("\e"));
        Assert.True(_parser.HasPending);
        Assert.Empty(Parse("[1;"));
        Assert.Equal([KeyChord.Parse("ctrl+left")], Keys(Parse("5D")));
        Assert.False(_parser.HasPending);

        Assert.Empty(Parse([0xC3]));
        Assert.Equal([KeyChord.Parse("é")], Keys(Parse([0xA9])));

        Assert.Empty(Parse("\e[<0;10"));
        Assert.Equal([new TerminalInput.Mouse(MouseAction.Press, MouseButton.Left, 9, 4, KeyModifiers.None)], Parse(";5M"));
    }

    /**
    * <summary>
    * When the escape timeout passes, a lone Escape is the Escape key and an unfinished
    * sequence was Alt with its next key, followed by the rest as typed keys.
    * </summary>
    */
    [Fact]
    public void TheEscapeTimeoutResolvesWhatWaits()
    {
        Assert.Empty(Parse("\e"));
        Assert.Equal([KeyChord.Parse("escape")], Keys(Flush()));
        Assert.False(_parser.HasPending);

        Assert.Empty(Parse("\e["));
        Assert.Equal([KeyChord.Parse("alt+[")], Keys(Flush()));

        Assert.Empty(Parse("\eO"));
        Assert.Equal([KeyChord.Parse("alt+shift+o")], Keys(Flush()));

        Assert.Empty(Parse("\e[12"));
        Assert.Equal([KeyChord.Parse("alt+["), KeyChord.Parse("1"), KeyChord.Parse("2")], Keys(Flush()));

        Assert.Empty(Parse("\e\e"));
        Assert.Equal([KeyChord.Parse("escape"), KeyChord.Parse("escape")], Keys(Flush()));

        Assert.Empty(Parse([0xE2, 0x82]));
        Assert.Equal([new TerminalInput.Unrecognized("\\xE2\\x82")], Flush());

        Assert.Empty(Flush());
    }

    /**
    * <summary>
    * An Escape that cannot start a sequence with what follows is Alt with that key, or the
    * Escape key, at once, without waiting for the timeout.
    * </summary>
    */
    [Fact]
    public void ResolvesEscapeWithoutWaitingWhenItCan()
    {
        Assert.Equal([KeyChord.Parse("escape"), KeyChord.Parse("alt+a")], Keys(Parse("\e\ea")));
        Assert.Equal([KeyChord.Parse("alt+["), KeyChord.Parse("up")], Keys(Parse("\e[\e[A")));
        Assert.Equal([KeyChord.Parse("alt+shift+o"), KeyChord.Parse("escape")], Keys(Parse("\eO\e").Concat(Flush()).ToList()));
        Assert.False(_parser.HasPending);
    }

    /**
    * <summary>
    * A paste is not ended by the escape timeout: it waits for its end marker.
    * </summary>
    */
    [Fact]
    public void APasteWaitsForItsEndMarker()
    {
        Assert.Empty(Parse("\e[200~half"));
        Assert.True(_parser.IsPasting);
        Assert.False(_parser.HasPending);
        Assert.Empty(Flush());
        Assert.Equal([new TerminalInput.Paste("half done")], Parse(" done\e[201~"));
    }

    /**
    * <summary>
    * An unfinished sequence that grows past any real one is given up, so a broken stream
    * cannot keep everything after it waiting.
    * </summary>
    */
    [Fact]
    public void GivesUpOnSequencesThatNeverEnd()
    {
        IReadOnlyList<TerminalInput> events = Parse("\e[" + new string('1', 300));

        TerminalInput.Unrecognized unrecognized = Assert.IsType<TerminalInput.Unrecognized>(Assert.Single(events));
        Assert.EndsWith("...", unrecognized.Text, StringComparison.Ordinal);
        Assert.False(_parser.HasPending);
    }

    /**
    * <summary>
    * Several events in one read come out in order.
    * </summary>
    */
    [Fact]
    public void ParsesSeveralEventsInOrder()
    {
        Assert.Equal(
            [Key("a"), Key("ctrl+s"), Key("up"), new TerminalInput.Focus(true), Key("alt+b"), new TerminalInput.Paste("p"), Key("enter")],
            Parse("a\u0013\e[A\e[I\eb\e[200~p\e[201~\r"));
    }

    /**
    * <summary>
    * Parses text, with each char as one byte when below 0x80 and as UTF-8 otherwise.
    * </summary>
    * <param name="input">The text.</param>
    * <returns>The events.</returns>
    */
    private List<TerminalInput> Parse(string input)
    {
        return Parse(Encoding.UTF8.GetBytes(input));
    }

    /**
    * <summary>
    * Parses bytes.
    * </summary>
    * <param name="input">The bytes.</param>
    * <returns>The events.</returns>
    */
    private List<TerminalInput> Parse(byte[] input)
    {
        List<TerminalInput> events = [];
        _parser.Parse(input, events);
        return events;
    }

    /**
    * <summary>
    * Flushes the parser.
    * </summary>
    * <returns>The events.</returns>
    */
    private List<TerminalInput> Flush()
    {
        List<TerminalInput> events = [];
        _parser.Flush(events);
        return events;
    }

    /**
    * <summary>
    * Takes the chords of key events, failing on any other event.
    * </summary>
    * <param name="events">The events.</param>
    * <returns>The chords.</returns>
    */
    private static List<KeyChord> Keys(List<TerminalInput> events)
    {
        return [.. events.Select(input => Assert.IsType<TerminalInput.Key>(input).Chord)];
    }

    /**
    * <summary>
    * Creates a key event from a chord in key binding form.
    * </summary>
    * <param name="chord">The chord.</param>
    * <returns>The event.</returns>
    */
    private static TerminalInput.Key Key(string chord)
    {
        return new TerminalInput.Key(KeyChord.Parse(chord));
    }
}
