/**
* VimCompatibilityTests.cs
* Author: Eric Hooks, 2026
* Purpose: The Vim compatibility suite: a text with its cursor, the keys typed, and the text
* and cursor they leave, one line for each case. The expected results are Vim's own, with its
* 'autoindent' on; every later feature of Vim mode adds its lines here.
*/

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Compares Vim mode with Vim, case by case.
* </summary>
*/
public sealed class VimCompatibilityTests
{
    /**
    * <summary>
    * The motions, in Normal mode, with counts, at the edges of lines and of the text.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("on|e two", "l", "one| two")]
    [InlineData("on|e two", "3l", "one t|wo")]
    [InlineData("one |two", "9l", "one tw|o")]
    [InlineData("on|e", "l", "on|e")]
    [InlineData("one |two", "h", "one| two")]
    [InlineData("one |two", "2h", "on|e two")]
    [InlineData("on|e", "9h", "|one")]
    [InlineData("one\n|two", "h", "one\n|two")]
    [InlineData("one\n\n|two", "<BS>", "one\n|\ntwo")]
    [InlineData("|one\n\ntwo", "3<Space>", "one\n|\ntwo")]
    [InlineData("|one\n\ntwo", "4<Space>", "one\n\n|two")]
    [InlineData("on|e\ntwo\nsix", "j", "one\ntw|o\nsix")]
    [InlineData("on|e\ntwo\nsix", "2j", "one\ntwo\nsi|x")]
    [InlineData("on|e\ntwo\nsix", "9j", "one\ntwo\nsi|x")]
    [InlineData("one\ntwo\nsi|x", "2k", "on|e\ntwo\nsix")]
    [InlineData("one\ntwo\nsi|x", "j", "one\ntwo\nsi|x")]
    [InlineData("long|er\nab\nlonger", "j", "longer\na|b\nlonger")]
    [InlineData("long|er\nab\nlonger", "jj", "longer\nab\nlong|er")]
    [InlineData("long|er\n\nlonger", "jj", "longer\n\nlong|er")]
    [InlineData("  on|e", "0", "|  one")]
    [InlineData("  on|e", "^", "  |one")]
    [InlineData("  |  ", "^", "   | ")]
    [InlineData("|one two", "$", "one tw|o")]
    [InlineData("|one\ntwo", "2$", "one\ntw|o")]
    [InlineData("|ab\nlonger\nabc", "$jj", "ab\nlonger\nab|c")]
    [InlineData("|ab\nlonger", "$jh", "ab\nlong|er")]
    [InlineData("|ab\nlonger", "$j", "ab\nlonge|r")]
    [InlineData("a|b\ncd", "<Space>", "ab\n|cd")]
    [InlineData("|ab\ncd", "3<Space>", "ab\nc|d")]
    [InlineData("ab\n|cd", "<BS>", "a|b\ncd")]
    [InlineData("ab\n\n|cd", "2<BS>", "a|b\n\ncd")]
    [InlineData("o|ne\n  two", "<CR>", "one\n  |two")]
    [InlineData("|one\ntwo\n  six", "2<CR>", "one\ntwo\n  |six")]
    [InlineData("|abcdefghijklmnop", "10l", "abcdefghij|klmnop")]
    [InlineData("|abcdefghijklmnop", "<right><right><left><down>", "a|bcdefghijklmnop")]
    [InlineData("abc|def", "<home>", "|abcdef")]
    [InlineData("abc|def", "<end>", "abcde|f")]
    public void Motions(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Words go to starts and ends of words, across lines and empty lines, and operators take
    * no line break after a line's last word.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|one two three", "w", "one |two three")]
    [InlineData("one| two three", "2w", "one two |three")]
    [InlineData("|a.b, c", "w", "a|.b, c")]
    [InlineData("|a.b, c", "W", "a.b, |c")]
    [InlineData("|a.b, c", "3w", "a.b|, c")]
    [InlineData("one t|wo\n\n  six", "w", "one two\n|\n  six")]
    [InlineData("one t|wo\n\n  six", "2w", "one two\n\n  |six")]
    [InlineData("one tw|o", "w", "one tw|o")]
    [InlineData("|one two", "9w", "one tw|o")]
    [InlineData("|one two", "e", "on|e two")]
    [InlineData("on|e two", "e", "one tw|o")]
    [InlineData("|a.b, c", "E", "a.b|, c")]
    [InlineData("|one\n\n  two", "2e", "one\n\n  tw|o")]
    [InlineData("one two| three", "b", "one |two three")]
    [InlineData("one two thr|ee", "2b", "one |two three")]
    [InlineData("a.b, |c", "b", "a.b|, c")]
    [InlineData("a.b, |c", "B", "|a.b, c")]
    [InlineData("one\n\n  t|wo", "2b", "one\n|\n  two")]
    [InlineData("one\n\n  t|wo", "3b", "|one\n\n  two")]
    [InlineData("|one", "b", "|one")]
    [InlineData("one two| three", "ge", "one tw|o three")]
    [InlineData("one two th|ree", "ge", "one tw|o three")]
    [InlineData("one two th|ree", "2ge", "on|e two three")]
    [InlineData("a.b, |c", "gE", "a.b|, c")]
    [InlineData("a.b c.|d", "gE", "a.|b c.d")]
    [InlineData("one\n\n  t|wo", "ge", "one\n|\n  two")]
    [InlineData("|snake_case9 x", "w", "snake_case9 |x")]
    [InlineData("|漢字かな x", "w", "漢字|かな x")]
    [InlineData("é|a ñb", "w", "éa |ñb")]
    [InlineData("|one two three", "dw", "|two three")]
    [InlineData("|one two three", "d2w", "|three")]
    [InlineData("one |two\nsix", "dw", "one| \nsix")]
    [InlineData("one t|wo\n  six", "d2w", "one |t")]
    [InlineData("|one\n\nsix", "dw", "|\n\nsix")]
    [InlineData("one\n|\nsix", "dw", "one\n|six")]
    [InlineData("on|e two", "de", "o|n")]
    [InlineData("one two th|ree", "db", "one two |ree")]
    [InlineData("one two th|ree", "dge", "one tw|ee")]
    [InlineData("|one\n  two", "de", "|\n  two")]
    [InlineData("|a.b, c", "dW", "|c")]
    [InlineData("a.b, |c", "dB", "|c")]
    [InlineData("|one two\nsix", "dE", "| two\nsix")]
    [InlineData("|one two", "cwX<Esc>", "|X two")]
    [InlineData("on|e two", "cwX<Esc>", "on|X two")]
    [InlineData("one|   two", "cwX<Esc>", "one|Xtwo")]
    [InlineData("|one two three", "c2wX<Esc>", "|X three")]
    [InlineData("|a.b, c", "cWX<Esc>", "|X c")]
    [InlineData("on|e two", "ceX<Esc>", "on|X")]
    [InlineData("|one two three four", "dw.", "|three four")]
    [InlineData("|one two three four", "cwX<Esc>w.", "X |X three four")]
    [InlineData("|one two three four", "dw2.", "|four")]
    [InlineData("|one two", "vwd", "|wo")]
    [InlineData("|one two three", "v2ed", "| three")]
    [InlineData("one two th|ree", "vbd", "one two |ee")]
    [InlineData("one two th|ree", "vged", "one tw|ee")]
    [InlineData("|one two", "vwcX<Esc>", "|Xwo")]
    [InlineData("one\n|two six\nten", "Vwd", "one\n|ten")]
    [InlineData("|one two\nsix ten", "<C-v>jwd", "|wo\nen")]
    public void Words(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * gg, G, and % with a count go to lines, taken whole by operators; braces go to the empty
    * lines around paragraphs.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("one\n  two\ns|ix", "gg", "|one\n  two\nsix")]
    [InlineData("one\n  two\ns|ix", "2gg", "one\n  |two\nsix")]
    [InlineData("o|ne\n  two\nsix", "G", "one\n  two\n|six")]
    [InlineData("o|ne\n  two\nsix", "2G", "one\n  |two\nsix")]
    [InlineData("o|ne\n  two\nsix", "99G", "one\n  two\n|six")]
    [InlineData("one\n    \ns|ix", "2G", "one\n   | \nsix")]
    [InlineData("one\nt|wo\nsix", "dG", "|one")]
    [InlineData("one\nt|wo\nsix", "dgg", "|six")]
    [InlineData("o|ne\ntwo\nsix\nten", "d2G", "|six\nten")]
    [InlineData("one\nt|wo\nsix", "cGX<Esc>", "one\n|X")]
    [InlineData("o|ne\ntwo\nsix", "VGd", "|")]
    [InlineData("o|ne\ntwo\nsix", "vGd", "o|ix")]
    [InlineData("o|ne\ntwo\nsix\nten", "50%", "one\n|two\nsix\nten")]
    [InlineData("o|ne\ntwo\nsix\nten", "51%", "one\ntwo\n|six\nten")]
    [InlineData("o|ne\ntwo\nsix\nten", "100%", "one\ntwo\nsix\n|ten")]
    [InlineData("one\ntwo\nsix\nte|n", "1%", "|one\ntwo\nsix\nten")]
    [InlineData("o|ne\ntwo\nsix\nten", "d50%", "|six\nten")]
    [InlineData("o|ne\ntwo\n\nsix", "}", "one\ntwo\n|\nsix")]
    [InlineData("o|ne\ntwo\n\nsix\nten", "2}", "one\ntwo\n\nsix\nte|n")]
    [InlineData("one\n|\n\n\nsix\n\nten", "}", "one\n\n\n\nsix\n|\nten")]
    [InlineData("one\n\nsix\nt|en", "{", "one\n|\nsix\nten")]
    [InlineData("one\n\nsix\nt|en", "2{", "|one\n\nsix\nten")]
    [InlineData("one\n\nsix\nt|en", "3{", "one\n\nsix\nt|en")]
    [InlineData("o|ne\n \ntwo\n\nsix", "}", "one\n \ntwo\n|\nsix")]
    [InlineData("|one\ntwo\n\nsix", "d}", "|\nsix")]
    [InlineData("o|ne\ntwo\n\nsix", "d}", "|o\n\nsix")]
    [InlineData("one\n\nsix\nt|en", "d{", "one\n|en")]
    [InlineData("one\n\ns|ix ten", "d}", "one\n\n|s")]
    [InlineData("|one\n\nsix", "c}X<Esc>", "|X\n\nsix")]
    [InlineData("o|ne\n\nsix", "v}d", "o|six")]
    [InlineData("|one\n\ntwo\n\nsix", "d}.", "|\nsix")]
    public void LinesAndParagraphs(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * f, F, t, and T find a character in the line, and semicolon and comma find it again.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|one two two", "ft", "one |two two")]
    [InlineData("|one two two", "2ft", "one two |two")]
    [InlineData("|one two two", "3ft", "|one two two")]
    [InlineData("|one two two", "tt", "one| two two")]
    [InlineData("|one two two", "2tt", "one two| two")]
    [InlineData("one two t|wo", "Ft", "one two |two")]
    [InlineData("one two t|wo", "Tt", "one two t|wo")]
    [InlineData("one two t|wo", "2Ft", "one |two two")]
    [InlineData("|one\ntwo", "ft", "|one\ntwo")]
    [InlineData("|one two", "f ", "one| two")]
    [InlineData("|one two", "fé", "|one two")]
    [InlineData("|one é two", "fé", "one |é two")]
    [InlineData("|a\tb", "f<Tab>", "a|\tb")]
    [InlineData("|one two two two", "ft;", "one two |two two")]
    [InlineData("|one two two two", "ft2;", "one two two |two")]
    [InlineData("|one two two two", "ft;,", "one |two two two")]
    [InlineData("|one two two two", "tt;", "one two| two two")]
    [InlineData("|one two two two", "tt2;", "one two| two two")]
    [InlineData("one two two t|wo", "Ft;", "one two |two two")]
    [InlineData("one two two t|wo", "Tt;", "one two t|wo two")]
    [InlineData("one two two t|wo", "Ft,", "one two two |two")]
    [InlineData("|one two two two", "2tt,", "one t|wo two two")]
    [InlineData("|one two", "ft<Esc>;", "one |two")]
    [InlineData("|one two two", "dft", "|wo two")]
    [InlineData("|one two two", "dtt", "|two two")]
    [InlineData("|one two two", "d2ft", "|wo")]
    [InlineData("one two t|wo", "dFt", "one two |wo")]
    [InlineData("one two t|wo", "dTt", "one two t|wo")]
    [InlineData("|one two two", "2dft", "|wo")]
    [InlineData("|one two two", "dfx", "|one two two")]
    [InlineData("|one two two two", "dft.", "|wo two")]
    [InlineData("|one two two two", "dft;", "wo |two two")]
    [InlineData("|one two two two", "ftd;", "one |wo two")]
    [InlineData("one two two t|wo", "Ftd,", "one two two |two")]
    [InlineData("|one two two", "cttX<Esc>", "|Xtwo two")]
    [InlineData("|one two two", "vftd", "|wo two")]
    [InlineData("|one two two", "vtt;d", "|two")]
    [InlineData("|one two two", "df<Esc>x", "|ne two two")]
    [InlineData("|one two two", "vf<Esc>d", "|ne two two")]
    [InlineData("|a,b,c,d", "dt,.", "|,c,d")]
    [InlineData("|a1b1c", "f1x;x", "ab|c")]
    public void Finding(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * % goes to the bracket that goes with the next one in the line.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|(one) two", "%", "(one|) two")]
    [InlineData("(one|) two", "%", "|(one) two")]
    [InlineData("o|ne (two) six", "%", "one (two|) six")]
    [InlineData("a(b[c|]d)", "%", "a(b|[c]d)")]
    [InlineData("a|(b[c]d)", "%", "a(b[c]d|)")]
    [InlineData("{|\n  a {}\n}", "%", "{\n  a {}\n|}")]
    [InlineData("|{\n  a {}\n}", "%", "{\n  a {}\n|}")]
    [InlineData("{\n  a {}\n|}", "%", "|{\n  a {}\n}")]
    [InlineData("|(one", "%", "|(one")]
    [InlineData("|one", "%", "|one")]
    [InlineData("one|(two) six", "d%", "one| six")]
    [InlineData("one(two|) six", "d%", "one| six")]
    [InlineData("o|ne(two) six", "d%", "o| six")]
    [InlineData("|{\n  a\n}\nb", "d%", "|b")]
    [InlineData("one|(two) six", "c%X<Esc>", "one|X six")]
    [InlineData("one|(two) six", "v%d", "one| six")]
    [InlineData("|(a) (b)", "d%.", "|")]
    public void Matching(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Text that fits in the view still moves the cursor with it.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("o|ne\ntwo\n  six", "L", "one\ntwo\n  |six")]
    [InlineData("o|ne\n  two\nsix", "M", "one\n  |two\nsix")]
    [InlineData("o|ne\ntwo\nsix", "2H", "one\n|two\nsix")]
    [InlineData("o|ne\ntwo\nsix", "2L", "one\n|two\nsix")]
    [InlineData("one\ntw|o\nsix", "dL", "|one")]
    [InlineData("o|ne\ntwo\nsix", "VLd", "|")]
    [InlineData("o|ne\ntwo\nsix", "2<C-d>", "one\ntwo\n|six")]
    [InlineData("one\ntwo\nsi|x", "1<C-u>", "one\n|two\nsix")]
    [InlineData("one\ntw|o\nsix", "zz", "one\ntw|o\nsix")]
    [InlineData("on|e\ntwo\nsix", "3zz", "one\ntwo\nsi|x")]
    public void Scrolling(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The operators, with motions, counts on both sides, and themselves for lines.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("o|ne two", "dl", "o|e two")]
    [InlineData("o|ne two", "3dl", "o|two")]
    [InlineData("o|ne two", "d3l", "o|two")]
    [InlineData("|abcdefgh", "2d3l", "|gh")]
    [InlineData("on|e", "dl", "o|n")]
    [InlineData("on|e", "dh", "o|e")]
    [InlineData("|one", "dh", "|one")]
    [InlineData("one |two\nsix", "d$", "one| \nsix")]
    [InlineData("one\nt|wo\nsix", "d0", "one\n|wo\nsix")]
    [InlineData("  one t|wo", "d^", "  |wo")]
    [InlineData("|one\ntwo\nsix", "d2$", "|six")]
    [InlineData("o|ne\ntwo\nsix", "d2$", "|o\nsix")]
    [InlineData("on|e\n  two\nsix", "dd", "  |two\nsix")]
    [InlineData("one\ntwo\ns|ix", "dd", "one\n|two")]
    [InlineData("on|e", "dd", "|")]
    [InlineData("on|e\ntwo\nsix\nten", "3dd", "|ten")]
    [InlineData("on|e\ntwo\nsix\nten", "d3d", "|ten")]
    [InlineData("one\n|two\nsix", "9dd", "|one")]
    [InlineData("one\n|two", "2dd", "one\n|two")]
    [InlineData("on|e\ntwo\nsix", "dj", "|six")]
    [InlineData("one\nt|wo\nsix", "dk", "|six")]
    [InlineData("one\nt|wo", "dj", "one\nt|wo")]
    [InlineData("a|b\ncd", "d<Space>", "|a\ncd")]
    [InlineData("on|e\ntwo\nsix", "d<CR>", "|six")]
    [InlineData("o|ne two", "clX<Esc>", "o|Xe two")]
    [InlineData("on|e", "clX<Esc>", "on|X")]
    [InlineData("|", "clX<Esc>", "|X")]
    [InlineData("one |two", "c$X<Esc>", "one |X")]
    [InlineData("one\n  t|wo\nsix", "ccX<Esc>", "one\n  |X\nsix")]
    [InlineData("|one\ntwo\nsix", "2ccX<Esc>", "|X\nsix")]
    [InlineData("one\nt|wo\nsix", "ckX<Esc>", "|X\nsix")]
    [InlineData("o|ne two", "x", "o|e two")]
    [InlineData("o|ne two", "3x", "o|two")]
    [InlineData("on|e", "9x", "o|n")]
    [InlineData("|", "x", "|")]
    [InlineData("o|ne two", "<Del>", "o|e two")]
    [InlineData("o|ne two", "\"ad2l", "o| two")]
    [InlineData("|abcdefgh", "2\"a2x", "|efgh")]
    [InlineData("o|ne two", "dcl", "on|e two")]
    [InlineData("one\n|\ntwo", "dd", "one\n|two")]
    [InlineData("one\n|\ntwo", "x", "one\n|\ntwo")]
    [InlineData("one\n|\ntwo", "d<Space>", "one\n|two")]
    [InlineData("one\n|two", "d<BS>", "one|two")]
    [InlineData("one|   \n   two\nx", "d2$", "on|e\nx")]
    [InlineData("  one\n  t|wo", "cc<Esc>", "  one\n|")]
    [InlineData("o|ne two", "d<Esc>l", "on|e two")]
    [InlineData("o|ne two", "3<Esc>l", "on|e two")]
    public void Operators(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The ways into Insert and Replace mode, their counts, and where Escape leaves the cursor.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("o|ne", "iX<Esc>", "o|Xne")]
    [InlineData("o|ne", "i<Esc>", "|one")]
    [InlineData("|one", "i<Esc>", "|one")]
    [InlineData("o|ne", "aX<Esc>", "on|Xe")]
    [InlineData("|", "aX<Esc>", "|X")]
    [InlineData("  on|e", "IX<Esc>", "  |Xone")]
    [InlineData("o|ne\ntwo", "AX<Esc>", "one|X\ntwo")]
    [InlineData("  o|ne\ntwo", "oX<Esc>", "  one\n  |X\ntwo")]
    [InlineData("one\n  t|wo", "OX<Esc>", "one\n  |X\n  two")]
    [InlineData("  o|ne\ntwo", "o<Esc>", "  one\n|\ntwo")]
    [InlineData("  o|ne", "O<Esc>", "|\n  one")]
    [InlineData("  o|ne", "2o<Esc>", "  one\n\n|")]
    [InlineData("  o|ne", "oX<CR><Esc>", "  one\n  X\n|")]
    [InlineData("o|ne two", "R<BS>X<Esc>", "|Xne two")]
    [InlineData("one\n|two", "R<BS>X<Esc>", "one|X\ntwo")]
    [InlineData("o|ne two", "RX<BS><BS>Y<Esc>", "|Yne two")]
    [InlineData("o|ne two", "2RXY<BS>Z<Esc>", "oXZX|Zwo")]
    [InlineData("o|ne", "3iX-<Esc>", "oX-X-X|-ne")]
    [InlineData("o|ne", "3AX<Esc>", "oneXX|X")]
    [InlineData("o|ne\ntwo", "2oX<Esc>", "one\nX\n|X\ntwo")]
    [InlineData("o|ne\ntwo", "2OX<Esc>", "X\n|X\none\ntwo")]
    [InlineData("o|ne", "iX<CR>Y<Esc>", "oX\n|Yne")]
    [InlineData("o|ne", "iXY<BS>Z<Esc>", "oX|Zne")]
    [InlineData("on|e", "iX<left>Y<Esc>", "on|YXe")]
    [InlineData("o|ne two", "RXY<Esc>", "oX|Y two")]
    [InlineData("on|e", "RXYZ<Esc>", "onXY|Z")]
    [InlineData("o|ne two", "RXYZ<BS><BS><Esc>", "o|Xe two")]
    [InlineData("on|e", "RXYZ<BS><BS><BS><Esc>", "o|ne")]
    [InlineData("|abcdefgh", "3RXY<Esc>", "XYXYX|Ygh")]
    [InlineData("a|b\ncd", "RX<CR>Y<Esc>", "aX\n|Y\ncd")]
    public void InsertAndReplace(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Visual selections of characters, lines, and blocks, and what is done with them.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("o|ne two", "vd", "o|e two")]
    [InlineData("o|ne two", "vlld", "o|two")]
    [InlineData("o|ne two", "v2lx", "o|two")]
    [InlineData("one |two", "vhhd", "on|wo")]
    [InlineData("o|ne\ntwo", "v$d", "o|two")]
    [InlineData("o|ne\ntwo", "vjd", "o|o")]
    [InlineData("o|ne two", "vllcX<Esc>", "o|Xtwo")]
    [InlineData("o|ne two", "vll<Esc>", "one| two")]
    [InlineData("o|ne two", "vllvx", "one|two")]
    [InlineData("on|e two", "vllohd", "o|wo")]
    [InlineData("o|ne\ntwo\nsix", "Vd", "|two\nsix")]
    [InlineData("o|ne\ntwo\nsix", "Vjd", "|six")]
    [InlineData("one\ntwo\ns|ix", "Vkd", "|one")]
    [InlineData("o|ne\ntwo\nsix", "vjVd", "|six")]
    [InlineData("o|ne\n  two\nsix", "jVcX<Esc>", "one\n  |X\nsix")]
    [InlineData("a|bcd\nabcd\nabcd", "<C-v>jld", "a|d\nad\nabcd")]
    [InlineData("a|bcd\nabcd\nabcd", "<C-v>jlcX<Esc>", "a|Xd\naXd\nabcd")]
    [InlineData("ab|cd\na\nabcd", "<C-v>jjd", "ab|d\na\nabd")]
    [InlineData("a|bcd\nabcdef\nab", "<C-v>jj$d", "|a\na\na")]
    [InlineData("a|bcd\nabcd", "<C-v>jIX<Esc>", "a|Xbcd\naXbcd")]
    [InlineData("a|bcd\nabcd", "<C-v>jlAX<Esc>", "a|bcXd\nabcXd")]
    [InlineData("ab|cd\na\nabcd", "<C-v>jjIX<Esc>", "ab|Xcd\na\nabXcd")]
    [InlineData("a|b\nabcd", "<C-v>j$AX<Esc>", "a|bX\nabcdX")]
    [InlineData("a|bcd\nabcd", "<C-v>jlAXY<Esc>", "a|bcXYd\nabcXYd")]
    [InlineData("a|bcd\nabcd", "<C-v>jlIXY<Esc>", "a|XYbcd\naXYbcd")]
    [InlineData("a|bcd\nabcd", "<C-v>jlcXY<Esc>", "aX|Yd\naXYd")]
    [InlineData("ab\nabc|d", "<C-v>kAX<Esc>", "ab|  X\nabcdX")]
    [InlineData("|\nabcd", "<C-v>jAX<Esc>", "| X\naXbcd")]
    [InlineData("abc|d\nab\nabcd", "<C-v>jjAX<Esc>", "abc|dX\nab  X\nabcdX")]
    [InlineData("o|ne two", "vlAXY<Esc>", "oneX|Y two")]
    [InlineData("one tw|o", "vhhAX<Esc>", "one t|Xwo")]
    [InlineData("  o|ne\ntwo", "VIX<Esc>", "|X  one\ntwo")]
    [InlineData("  o|ne\ntwo", "VjAX<Esc>", "  one\ntwo|X")]
    [InlineData("a|bcd\nabcd", "<C-v>jlOd", "a|d\nad")]
    [InlineData("a|bcd\nabcd", "<C-v>jlOhd", "|d\nd")]
    public void Visual(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The dot command: every kind of change made again, with its count or a new one.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("|abcdef", "x.", "|cdef")]
    [InlineData("|abcdef", "2x.", "|ef")]
    [InlineData("|abcdefgh", "2x3.", "|fgh")]
    [InlineData("|abcdefghijk", "2x3..", "|ijk")]
    [InlineData("|1\n2\n3\n4", "dd.", "|3\n4")]
    [InlineData("|1\n2\n3\n4\n5", "dj.", "|5")]
    [InlineData("o|ne", "iX<Esc>.", "o|XXne")]
    [InlineData("|one", "aX<Esc>.", "oX|Xne")]
    [InlineData("o|ne\ntwo", "AX<Esc>j.", "oneX\ntwo|X")]
    [InlineData("o|ne\n  two", "oX<Esc>j.", "one\nX\n  two\n  |X")]
    [InlineData("|one", "3iX<Esc>$.", "XXXonXX|Xe")]
    [InlineData("|one", "iX<Esc>$2.", "XonX|Xe")]
    [InlineData("|abc\nabc", "clX<Esc>j.", "Xbc\n|Xbc")]
    [InlineData("|1\n2\n3", "ccX<Esc>j.", "X\n|X\n3")]
    [InlineData("|abcdef", "RXY<Esc>l.", "XYX|Yef")]
    [InlineData("|abcdef", "vld.", "|ef")]
    [InlineData("|1\n2\n3\n4\n5", "Vjd.", "|5")]
    [InlineData("|abcd\nabcd\nabcd\nabcd", "<C-v>jldjj.", "cd\ncd\n|cd\ncd")]
    [InlineData("|abcd\nabcd\nabcd\nabcd", "<C-v>jIX<Esc>jj.", "Xabcd\nXabcd\n|Xabcd\nXabcd")]
    [InlineData("on|e", "iX<left>Y<Esc>$.", "onYX|Ye")]
    [InlineData("a|bc\nabcd\nabcd", "<C-v>jAX<Esc>jj.", "abXc\nabXcd\na|bXcd")]
    [InlineData("o|ne two", "RX<left>Y<Esc>$.", "oYe tw|Yo")]
    [InlineData("|ab\ncdef\nghij", "v$dj.", "cdef\n|")]
    [InlineData("|abcd\nab\nabcd\nab", "vjld.", "|cd\nab")]
    [InlineData("|abcdef", "xu.", "|bcdef")]
    public void Repeat(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Undo and redo, step by step, and where they leave the cursor.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("o|ne two", "x$u", "o|ne two")]
    [InlineData("o|ne two", "xxu", "o|e two")]
    [InlineData("o|ne two", "xx2u", "o|ne two")]
    [InlineData("o|ne two", "xxuu<C-r>", "o|e two")]
    [InlineData("o|ne two", "xx9u9<C-r>", "o| two")]
    [InlineData("o|ne\ntwo", "ddu", "|one\ntwo")]
    [InlineData("one\ntw|o", "ddu", "one\n|two")]
    [InlineData("one\ntw|o\nsix", "dku", "on|e\ntwo\nsix")]
    [InlineData("o|ne", "iab cd<CR>ef<Esc>u", "o|ne")]
    [InlineData("o|ne\ntwo", "oX<Esc>u", "o|ne\ntwo")]
    [InlineData("one\nt|wo", "OX<Esc>u", "one\nt|wo")]
    [InlineData("o|ne\ntwo", "3oX<Esc>u", "o|ne\ntwo")]
    [InlineData("o|ne", "3iX<Esc>u", "o|ne")]
    [InlineData("o|ne", "clXY<Esc>u", "o|ne")]
    [InlineData("o|ne", "iX<Esc>.u", "o|Xne")]
    [InlineData("  on|e\ntwo", "ddu", "  |one\ntwo")]
    [InlineData("|  one\ntwo", "ddu", "|  one\ntwo")]
    [InlineData("on|e\ntwo\nsix", "2ddu", "on|e\ntwo\nsix")]
    [InlineData("on|e\ntwo\nsix", "dju", "on|e\ntwo\nsix")]
    [InlineData("  on|e\ntwo", "Vdu", "|  one\ntwo")]
    [InlineData("one\ntw|o\nsix", "Vkdu", "on|e\ntwo\nsix")]
    [InlineData("  on|e\ntwo", "ccX<Esc>u", "  |one\ntwo")]
    [InlineData("o|ne\ntwo", "ddu<C-r>", "|two")]
    [InlineData("one\ntwo\nsi|x", "ddu<C-r>", "one\n|two")]
    [InlineData("one\ntwo\nsi|x", "oX<Esc>u<C-r>", "one\ntwo\nsi|x\nX")]
    [InlineData("one\ntwo\nsi|x", "OX<Esc>u<C-r>", "one\ntwo\n|X\nsix")]
    [InlineData("o|ne", "AX<Esc>u", "on|e")]
    [InlineData("o|ne", "AX<Esc>0u<C-r>", "one|X")]
    [InlineData("one t|wo six", "vhhdu", "one| two six")]
    [InlineData("o|ne\ntwo", "vjdu", "o|ne\ntwo")]
    [InlineData("a|bcd\nabcd", "<C-v>jlAXY<Esc>u", "abc|d\nabcd")]
    [InlineData("o|ne two", "i<left>X<Esc>u", "|one two")]
    [InlineData("a|bcd\nabcd", "<C-v>jlcX<Esc>u", "a|bcd\nabcd")]
    [InlineData("|1\n2\n3\n4", "jjddkku", "1\n2\n|3\n4")]
    [InlineData("o|ne", "u<C-r>", "o|ne")]
    public void UndoAndRedo(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Operators and motions that cross line breaks, take whole lines, or find nothing to take.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("  a|b cd\n    ef\ngh", "cj<Esc>", "|\ngh")]
    [InlineData("  a|b cd\n    ef\ngh", "cc<Esc>", "|\n    ef\ngh")]
    [InlineData("  a|b cd\n    ef\ngh", "c2j<Esc>", "|")]
    [InlineData("  a|b cd\n    ef\ngh", "Vc<Esc>", "|\n    ef\ngh")]
    [InlineData("  a|b cd\n    ef\ngh", "Vjc<Esc>", "|\ngh")]
    [InlineData("one\nt|w\nthree\nfour", "2d<Space>", "one\n|t\nthree\nfour")]
    [InlineData("one\n|tw\nthree\nfour", "2d<Space>", "one\n|\nthree\nfour")]
    [InlineData("one\n|tw\nthree\nfour", "3d<Space>", "one\n|three\nfour")]
    [InlineData("one\n|tw\nthree\nfour", "4d<Space>", "one\n|hree\nfour")]
    [InlineData("one\nt|w\nthree\nfour", "d<Space>", "one\n|t\nthree\nfour")]
    [InlineData("one\n|t\n  three\nfour", "d<Space>", "one\n|\n  three\nfour")]
    [InlineData("one\n|t\n  three\nfour", "2d<Space>", "one\n  |three\nfour")]
    [InlineData("one\n|t\n  three\nfour", "c<Space>X<Esc>", "one\n|X\n  three\nfour")]
    [InlineData("one\nt|w\nthree\nfour", "2c<Space>X<Esc>", "one\nt|X\nthree\nfour")]
    [InlineData("|b\n\nlonger", "d<BS>", "|b\n\nlonger")]
    [InlineData("|b\n\nlonger", "d<BS>u", "|b\n\nlonger")]
    [InlineData("|b\n\nlonger", "c<BS>XY<Esc>", "X|Yb\n\nlonger")]
    [InlineData("|b\n\nlonger", "dh.", "|b\n\nlonger")]
    [InlineData("one\n|two\nsix", "d<BS>", "one|two\nsix")]
    [InlineData("one\n|two\nsix", "2d<BS>", "on|two\nsix")]
    [InlineData("one\nt|wo\nsix", "2d<BS>", "one|wo\nsix")]
    [InlineData("one\nt|wo\nsix", "3d<BS>", "on|wo\nsix")]
    [InlineData("o|e two", "$lj", "oe tw|o")]
    [InlineData("o|e two\nabc\n  xyz w", "$l2j", "oe two\nabc\n  xyz |w")]
    [InlineData("o|e two\nabc\n  xyz w", "$hl2j", "oe two\nabc\n  xyz| w")]
    [InlineData("one\ntw|o\nthree", "ckXY<Esc>u", "one\ntw|o\nthree")]
    [InlineData("one\ntw|o\nthree", "xckXY<Esc>u", "one\nt|w\nthree")]
    [InlineData("b\nX|X\nlonger", "cjX<Esc>u", "b\nXX\nl|onger")]
    [InlineData("b\nX|X\nlonger", "VjcX<Esc>u", "b\nXX\n|longer")]
    [InlineData("b\nX|X\nlonger", "Vjdu", "b\n|XX\nlonger")]
    [InlineData("|", "c<Space>X<Esc>", "|X")]
    [InlineData("one\n|", "d<Space>", "one\n|")]
    [InlineData("one\n|two", "4d<Space>", "one\n|")]
    [InlineData("one\n|two", "9d<Space>", "one\n|")]
    [InlineData("one\nt|wo", "9d<Space>", "one\n|t")]
    [InlineData("one\n|two\nsix", "4c<Space>X<Esc>", "one\n|X\nsix")]
    [InlineData("one\nt|wo\nsix", "3c<Space>X<Esc>", "one\nt|X\nsix")]
    [InlineData("one\n|two\nsix\nten", "8d<Space>", "one\n|ten")]
    [InlineData("one\n|two\nsix\nten", "8d<Space>u", "one\n|two\nsix\nten")]
    [InlineData("one\nt|wo\nsix\nten", "3d<Space>u", "one\nt|wo\nsix\nten")]
    [InlineData("|one", "chX<Esc>", "|Xone")]
    [InlineData("one\n|two", "chX<Esc>", "one\n|Xtwo")]
    [InlineData("|one\ntwo\nsix", "$lj", "one\ntw|o\nsix")]
    [InlineData("one\n|two\nlonger", "$jl<BS>k", "one\ntw|o\nlonger")]
    [InlineData("  o|ne\n  two\nsix", "Vjc<Esc>", "|\nsix")]
    [InlineData("  o|ne\n  two\nsix", "vc<Esc>", "  |oe\n  two\nsix")]
    [InlineData("  o|ne", "c$<Esc>", "  |o")]
    [InlineData("  |one", "c$<Esc>", " | ")]
    [InlineData("one\n|\ntwo", "d<BS>", "on|e\ntwo")]
    [InlineData("one\n|\ntwo", "2d<BS>", "o|n\ntwo")]
    [InlineData("one\n|\ntwo", "c<BS>X<Esc>", "one|X\ntwo")]
    [InlineData("one\n|\ntwo", "2c<BS>X<Esc>", "on|X\ntwo")]
    [InlineData("one\n\n|two", "d<BS>", "one\n|two")]
    [InlineData("one\n\n|two", "2d<BS>", "one|two")]
    [InlineData("|abc\nab\na\nabcdef", "vlldj.", "\n|a\nabcdef")]
    [InlineData("|abc\nab\na\nabcdef", "vlldjj.", "\nab\n|abcdef")]
    [InlineData("|abc\nab\na\nabcdef", "vllcX<Esc>j.", "X\n|Xa\nabcdef")]
    [InlineData("|abcd\nab\nabcdef", "$vjd", "abc|abcdef")]
    [InlineData("|abcd\nab\nabcdef", "$vd", "ab|c\nab\nabcdef")]
    public void AcrossLines(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Blocks over lines shorter than they are, to the ends of lines, and made again.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    [Theory]
    [InlineData("o|e two\nabc", "<C-v><CR>lod2l.", "o t|o\nac")]
    [InlineData("o|e two\nabc", "<C-v>jod", "o| two\nac")]
    [InlineData("o|e two\nabc", "<C-v>jod2l.", "o t|o\nac")]
    [InlineData("o|e two\nabc", "<C-v>jd2l.", "o t|o\nac")]
    [InlineData("abc\n|\nlonger", "<C-v>jld", "abc\n|\nnger")]
    [InlineData("abc\n|\nlonger", "<C-v>jlcX<Esc>", "abc\n|X\nXnger")]
    [InlineData("abc\n|\nlonger", "<C-v>jlIX<Esc>", "abc\n|X\nXlonger")]
    [InlineData("abc\nlo|nger\nab\nabcdef", "<C-v>jjcX<Esc>", "abc\nlo|Xger\nabX\nabXdef")]
    [InlineData("abc\nlo|nger\nab\nabcdef", "<C-v>jjld", "abc\nlo|er\nab\nabef")]
    [InlineData("abc\nlo|nger\na\nabcdef", "<C-v>jjcX<Esc>", "abc\nlo|Xger\na\nabXdef")]
    [InlineData("ab\nlon|ger\nabcdef", "<C-v>kd", "a|b\nloer\nabcdef")]
    [InlineData("ab\nlon|ger\nabcdef", "<C-v>kcX<Esc>", "ab|X\nloXer\nabcdef")]
    [InlineData("ab\nlon|ger\nabcdef", "<C-v>jd", "ab\nlon|er\nabcef")]
    [InlineData("|abcd\nab\nabcdef", "$<C-v>jd", "a|b\nab\nabcdef")]
    [InlineData("|abcd\nab\nabcdef", "$<C-v>jjAX<Esc>", "abc|dX\nabX\nabcdefX")]
    [InlineData("ab\nlon|ger\nabcdef", "<C-v>kIX<Esc>", "ab|X\nloXnger\nabcdef")]
    public void UnevenBlocks(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * y, d, c, and x keep text, and p and P put it: characters at the cursor, lines below or
    * above, and blocks side by side.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|one two", "ywP", "one| one two")]
    [InlineData("|one two", "ywwp", "one tone| wo")]
    [InlineData("|one two", "yw3p", "oone one one| ne two")]
    [InlineData("one t|wo\nsix", "yyp", "one two\n|one two\nsix")]
    [InlineData("one t|wo\nsix", "yyP", "|one two\none two\nsix")]
    [InlineData("one t|wo\nsix", "yy2p", "one two\n|one two\none two\nsix")]
    [InlineData("one\n  t|wo\nsix", "yykP", "  |two\none\n  two\nsix")]
    [InlineData("one\ntwo\ns|ix", "ykp", "one\ntwo\n|two\nsix\nsix")]
    [InlineData("one\nt|wo", "yyjp", "one\ntwo\n|two")]
    [InlineData("o|ne\ntwo\nsix", "2yyjp", "one\ntwo\n|one\ntwo\nsix")]
    [InlineData("o|ne\ntwo\nsix", "Yjp", "one\ntwo\n|one\nsix")]
    [InlineData("o|ne\ntwo\nsix", "ddp", "two\n|one\nsix")]
    [InlineData("o|ne\ntwo\nsix", "ddjp", "two\nsix\n|one")]
    [InlineData("one\nt|wo", "ddP", "|two\none")]
    [InlineData("|one", "xp", "n|oe")]
    [InlineData("|abc", "xpxp", "bc|a")]
    [InlineData("|one two", "dwep", "twoone| ")]
    [InlineData("|one two", "cwsix<Esc>p", "sixon|e two")]
    [InlineData("o|ne\ntwo", "ccsix<Esc>p", "six\n|one\ntwo")]
    [InlineData("o|ne\ntwo", "ylVp", "|n\ntwo")]
    [InlineData("|one two", "ywwvep", "one one| ")]
    [InlineData("|one two", "ywwvepp", "one one tw|o")]
    [InlineData("|one two", "ywwveP", "one one| ")]
    [InlineData("|one two", "yiwwviwPp", "one oneon|e")]
    [InlineData("o|ne\ntwo\nsix", "yyjVp", "one\n|one\nsix")]
    [InlineData("o|ne\ntwo\nsix", "yyjvp", "one\nt\n|one\no\nsix")]
    [InlineData("o|ne\ntwo\nsix", "yyjVpp", "one\none\n|two\nsix")]
    [InlineData("|one\n\nsix", "vj$yGp", "one\n\ns|one\n\nix")]
    [InlineData("|one\ntwo\nsix", "<C-v>jyGp", "one\ntwo\ns|oix\n t")]
    [InlineData("|one\ntwo\nsix", "<C-v>jy$p", "one|o\ntwot\nsix")]
    [InlineData("|one\ntwo\nsix", "<C-v>jyP", "|oone\nttwo\nsix")]
    [InlineData("|one\ntwo\nsix", "<C-v>j$y$p", "one|one\ntwotwo\nsix")]
    [InlineData("|one\ntwo\nsix", "yl<C-v>jlp", "|oe\noo\nsix")]
    [InlineData("|one two", "ywP.", "oneone|  one two")]
    [InlineData("o|ne\ntwo", "yyp2.", "one\none\n|one\none\ntwo")]
    [InlineData("o|ne\ntwo", "yypu", "o|ne\ntwo")]
    [InlineData("|one two", "ywPuP", "one| one two")]
    [InlineData("o|ne\ntwo\nsix", "yjGp", "one\ntwo\nsix\n|one\ntwo")]
    [InlineData("one |two", "y0P", "one| one two")]
    [InlineData("one tw|o", "yb", "one |two")]
    [InlineData("one\nt|wo\nsix", "Vky", "o|ne\ntwo\nsix")]
    [InlineData("one\nt|wo\nsix", "vky", "o|ne\ntwo\nsix")]
    [InlineData("o|ne two", "vwY", "|one two")]
    [InlineData("o|ne\ntwo", "ylj$pp", "one\ntwon|n")]
    public void CopiesAndPuts(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * r replaces characters, ~ swaps their case, and J and gJ join lines.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("o|ne", "rx", "o|xe")]
    [InlineData("o|ne", "2rx", "ox|x")]
    [InlineData("o|ne", "3rx", "o|ne")]
    [InlineData("o|ne", "r<CR>", "o\n|e")]
    [InlineData("one |two", "r<CR>", "one \n|wo")]
    [InlineData("o|ne", "rx.", "o|xe")]
    [InlineData("o|ne two", "rxw.", "oxe |xwo")]
    [InlineData("o|ne", "r<Esc>x", "o|e")]
    [InlineData("o|ne", "r漢", "o|漢e")]
    [InlineData("|漢字", "rx", "|x字")]
    [InlineData("o|ne two", "vwrx", "o|xxxxwo")]
    [InlineData("o|ne\ntwo\nsix", "Vjrx", "|xxx\nxxx\nsix")]
    [InlineData("o|ne\ntwo\nsix", "<C-v>jrx", "o|xe\ntxo\nsix")]
    [InlineData("o|ne\ntwo\nsix", "<C-v>j$rx", "o|xx\ntxx\nsix")]
    [InlineData("o|ne", "~", "oN|e")]
    [InlineData("o|ne two", "4~", "oNE T|wo")]
    [InlineData("o|ne", "9~", "oN|E")]
    [InlineData("o|Ne", "~.", "on|E")]
    [InlineData("|éa", "~", "É|a")]
    [InlineData("o|ne\ntwo\nsix", "J", "one| two\nsix")]
    [InlineData("o|ne\n   two\nsix", "J", "one| two\nsix")]
    [InlineData("o|ne \n   two\nsix", "J", "one |two\nsix")]
    [InlineData("o|ne\n\nsix", "J", "on|e\nsix")]
    [InlineData("o|ne(\n  )two", "J", "one(|)two")]
    [InlineData("o|ne\ntwo\nsix", "3J", "one two| six")]
    [InlineData("o|ne\ntwo\nsix\nten", "J.", "one two| six\nten")]
    [InlineData("o|ne\n  two\nsix", "gJ", "one|  two\nsix")]
    [InlineData("o|ne\n  two\nsix", "3gJ", "one  two|six")]
    [InlineData("o|ne\ntwo\nsix", "VjJ", "one| two\nsix")]
    [InlineData("o|ne\ntwo\nsix", "vGJ", "one two| six")]
    [InlineData("o|ne\ntwo\nsix", "VJ", "one| two\nsix")]
    [InlineData("o|ne\n  two\nsix", "VGgJ", "one  two|six")]
    [InlineData("|\ntwo", "J", "|two")]
    [InlineData("o|ne\ntwo", "Ju", "o|ne\ntwo")]
    public void Characters(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * X, D, C, Y, s, and S, and the capitals in Visual mode, which take whole lines or a block
    * to the ends of its lines.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("on|e", "X", "o|e")]
    [InlineData("on|e", "2X", "|e")]
    [InlineData("on|e", "9X", "|e")]
    [InlineData("|one", "X", "|one")]
    [InlineData("one\n|two", "X", "one\n|two")]
    [InlineData("o|ne two\nsix", "D", "|o\nsix")]
    [InlineData("o|ne two\nsix\nten", "2D", "|o\nten")]
    [InlineData("|\ntwo", "D", "|\ntwo")]
    [InlineData("o|ne two\nsix", "Cx<Esc>", "o|x\nsix")]
    [InlineData("o|ne two\nsix\nten", "2Cx<Esc>", "o|x\nten")]
    [InlineData("o|ne\ntwo", "Yp", "one\n|one\ntwo")]
    [InlineData("o|ne", "sx<Esc>", "o|xe")]
    [InlineData("o|ne two", "3sx<Esc>", "o|xtwo")]
    [InlineData("o|ne two", "sx<Esc>w.", "oxe |xwo")]
    [InlineData("  o|ne\ntwo", "Sx<Esc>", "  |x\ntwo")]
    [InlineData("o|ne\ntwo\nsix", "2Sx<Esc>", "|x\nsix")]
    [InlineData("o|ne two\nsix", "vlX", "|six")]
    [InlineData("o|ne two\nsix", "vlD", "|six")]
    [InlineData("o|ne two\nsix", "vlCx<Esc>", "|x\nsix")]
    [InlineData("o|ne two\nsix", "vlSx<Esc>", "|x\nsix")]
    [InlineData("o|ne two\nsix", "vlRx<Esc>", "|x\nsix")]
    [InlineData("o|ne two\nsix", "vlsx<Esc>", "o|x two\nsix")]
    [InlineData("o|ne two\nsix", "vlYjp", "one two\nsix\n|one two")]
    [InlineData("o|ne two\nsix ten", "<C-v>jD", "|o\ns")]
    [InlineData("o|ne two\nsix ten", "<C-v>jX", "o|e two\nsx ten")]
    [InlineData("o|ne two\nsix ten", "<C-v>jCx<Esc>", "o|x\nsx")]
    [InlineData("o|ne two\nsix ten", "<C-v>jSx<Esc>", "|x")]
    [InlineData("o|ne two\nsix ten", "<C-v>jsx<Esc>", "o|xe two\nsxx ten")]
    public void ShortForms(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The angle brackets move lines a level, and a block's text from its left edge; in Visual
    * mode a count says how many levels.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("o|ne\ntwo", ">>", "    |one\ntwo")]
    [InlineData("o|ne\ntwo\nsix", "2>>", "    |one\n    two\nsix")]
    [InlineData("o|ne\ntwo\nsix", ">j", "    |one\n    two\nsix")]
    [InlineData("one\ntwo\ns|ix", ">gg", "    |one\n    two\n    six")]
    [InlineData("o|ne\n\nsix", ">G", "    |one\n\n    six")]
    [InlineData("o|ne\ntwo", ">>.", "        |one\ntwo")]
    [InlineData("o|ne\ntwo\nsix", ">>j.", "    one\n    |two\nsix")]
    [InlineData("      o|ne\n  two", "<lt>j", "  |one\ntwo")]
    [InlineData("  o|ne", "<lt><lt>", "|one")]
    [InlineData("o|ne\ntwo\nsix", "Vj>", "    |one\n    two\nsix")]
    [InlineData("o|ne\ntwo\nsix", "Vj2>", "        |one\n        two\nsix")]
    [InlineData("o|ne\ntwo\nsix", "vj>.", "        |one\n        two\nsix")]
    [InlineData("one\nt|wo", "Vk>", "    |one\n    two")]
    [InlineData("            o|ne", "V2<lt>", "    |one")]
    [InlineData("o|ne\ntwo", "<C-v>j>", "o|    ne\nt    wo")]
    [InlineData("o|    ne\nt    wo", "<C-v>j<lt>", "o|ne\ntwo")]
    [InlineData("o|ne two", ">w", "    |one two")]
    [InlineData("o|ne\ntwo", ">>u", "|one\ntwo")]
    public void Indenting(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * gu, gU, and g~ change case with motions, on lines, and in Visual mode as u, U, and ~.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|one two", "gUw", "|ONE two")]
    [InlineData("|one two", "gUiw", "|ONE two")]
    [InlineData("on|e two", "gUiw", "|ONE two")]
    [InlineData("one tw|o", "gUb", "one |TWo")]
    [InlineData("ONE T|WO", "guu", "|one two")]
    [InlineData("one t|wo", "gUU", "|ONE TWO")]
    [InlineData("One T|wo", "g~~", "|oNE tWO")]
    [InlineData("o|ne\ntwo\nsix", "2gUU", "O|NE\nTWO\nsix")]
    [InlineData("o|ne\ntwo\nsix", "gUj", "O|NE\nTWO\nsix")]
    [InlineData("one\nt|wo", "gUk", "O|NE\nTWO")]
    [InlineData("|one two", "gUw.", "|ONE two")]
    [InlineData("|one two", "gUww.", "ONE |TWO")]
    [InlineData("|one two", "veU", "|ONE two")]
    [InlineData("|ONE two", "veu", "|one two")]
    [InlineData("|One Two", "v$~", "|oNE tWO")]
    [InlineData("one\nt|wo", "VkU", "O|NE\nTWO")]
    [InlineData("one tw|o", "VbU", "|ONE TWO")]
    [InlineData("o|ne\ntwo", "<C-v>jU", "o|Ne\ntWo")]
    [InlineData("stra|ße é", "gUU", "|STRAẞE É")]
    [InlineData("o|ne two", "gUU~", "o|NE TWO")]
    [InlineData("|one", "gUwu", "|one")]
    [InlineData("|one two", "gU<Esc>x", "|ne two")]
    [InlineData("|ONE two", "gugu", "|one two")]
    [InlineData("|one two", "gUgU", "|ONE TWO")]
    [InlineData("|One two", "g~g~", "|oNE TWO")]
    public void Cases(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * iw and aw, iW and aW: the word at the cursor, or the blanks, and the blanks beside it.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("one t|wo six", "diw", "one | six")]
    [InlineData("one t|wo six", "daw", "one |six")]
    [InlineData("one t|wo", "daw", "on|e")]
    [InlineData("one | two", "diw", "one|two")]
    [InlineData("one | two six", "daw", "one| six")]
    [InlineData("a.b|c, d", "diw", "a.|, d")]
    [InlineData("a.b|c, d", "diW", "| d")]
    [InlineData("a.b|c, d", "daW", "|d")]
    [InlineData("o|ne two six", "d2iw", "|two six")]
    [InlineData("o|ne two six", "d2aw", "|six")]
    [InlineData("one t|wo six", "ciwx<Esc>", "one |x six")]
    [InlineData("one t|wo six", "ciwx<Esc>w.", "one x |x")]
    [InlineData("one t|wo six", "cawx<Esc>", "one |xsix")]
    [InlineData("one t|wo six", "yiwP", "one tw|otwo six")]
    [InlineData("o|ne two", "daw.", "|")]
    [InlineData("one\n|\ntwo", "diw", "one\n|\ntwo")]
    [InlineData("one t|wo six ten", "viwd", "one | six ten")]
    [InlineData("one t|wo six ten", "viwiwd", "one |six ten")]
    [InlineData("one t|wo six ten", "vawd", "one |six ten")]
    [InlineData("one t|wo six ten", "vawawd", "one |ten")]
    [InlineData("one t|wo six ten", "v3iwd", "one | ten")]
    [InlineData("one two s|ix", "vhiwd", "one two|x")]
    [InlineData("one two s|ix", "vhawd", "one |x")]
    [InlineData("|漢字 kana", "daw", "|kana")]
    public void WordObjects(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * is, as, ip, and ap.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("One. T|wo. Six.", "dis", "One. | Six.")]
    [InlineData("One. T|wo. Six.", "das", "One. |Six.")]
    [InlineData("One. Two. S|ix.", "das", "One. Two|.")]
    [InlineData("One.| Two. Six.", "dis", "One.|Two. Six.")]
    [InlineData("O|ne. Two. Six.", "d2as", "|Six.")]
    [InlineData("O|ne. Two. Six.", "d3is", "| Six.")]
    [InlineData("One.) T|wo\nsix! Ten", "das", "One.) |Ten")]
    [InlineData("One. T|wo. Six.", "visd", "One. | Six.")]
    [InlineData("One. T|wo. Six.", "visisd", "One. |Six.")]
    [InlineData("One. T|wo. Six.", "cisX<Esc>", "One. |X Six.")]
    [InlineData("one\nt|wo\n\nsix", "dip", "|\nsix")]
    [InlineData("one\nt|wo\n\nsix", "dap", "|six")]
    [InlineData("one\n\ns|ix", "dap", "|one")]
    [InlineData("one\n|\n\nsix", "dip", "one\n|six")]
    [InlineData("one\n|\n\nsix\n\nten", "dap", "one\n|\nten")]
    [InlineData("o|ne\n\nsix\n\nten", "d2ap", "|ten")]
    [InlineData("o|ne\n\nsix\n\nten", "d3ip", "|\nten")]
    [InlineData("o|ne\ntwo\n\nsix", "vipd", "|\nsix")]
    [InlineData("o|ne\n\nsix\n\nten", "vipipd", "|six\n\nten")]
    [InlineData("o|ne\n\nsix\n\nten", "vapd", "|six\n\nten")]
    [InlineData("o|ne\ntwo\n\nsix", "yipGp", "one\ntwo\n\nsix\n|one\ntwo")]
    [InlineData("o|ne\ntwo\n\nsix", ">ip", "    |one\n    two\n\nsix")]
    [InlineData("o|ne\ntwo\n\nsix", "cipX<Esc>", "|X\n\nsix")]
    [InlineData("o|ne\ntwo\n\nsix\nten", "gUipG.", "ONE\nTWO\n\n|SIX\nTEN")]
    [InlineData("o|ne\n\nsix", "dap.", "|")]
    public void SentencesAndParagraphs(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The text in quotes, with and without them; before the first ones, the next in the line.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("a \"o|ne\" b", "di\"", "a \"|\" b")]
    [InlineData("a \"o|ne\" b", "da\"", "a |b")]
    [InlineData("a \"o|ne\"", "da\"", "|a")]
    [InlineData("a \"o|ne\" b", "d2i\"", "a | b")]
    [InlineData("a|a \"one\" b", "di\"", "aa \"|\" b")]
    [InlineData("a 'o|ne' b", "ci'x<Esc>", "a '|x' b")]
    [InlineData("a `o|ne` b", "ci`x<Esc>", "a `|x` b")]
    [InlineData("a \"o\\\"n|e\" b", "di\"", "a \"|\" b")]
    [InlineData("a \"|\" b", "di\"", "a \"|\" b")]
    [InlineData("a \"one\"| \"two\"", "di\"", "a \"one\"|\"two\"")]
    [InlineData("a |\"one\" b", "di\"", "a \"|\" b")]
    [InlineData("a \"one|\" b", "di\"", "a \"|\" b")]
    [InlineData("a \"o|ne b", "di\"x", "a \"o|e b")]
    [InlineData("a o|ne\n\"b\"", "di\"x", "a o|e\n\"b\"")]
    [InlineData("a \"o|ne\" b", "vi\"d", "a \"|\" b")]
    [InlineData("a \"o|ne\" b", "vi\"i\"d", "a | b")]
    [InlineData("a \"o|ne\" b", "va\"d", "a |b")]
    [InlineData("a \"o|ne\" \"b\"", "di\"f\"l.", "a \"\" \"|\"")]
    public void Quotes(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The text in brackets, by either of the pair or b and B; a count goes further out.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("f(o|ne) b", "di(", "f(|) b")]
    [InlineData("f(o|ne) b", "da)", "f| b")]
    [InlineData("f(o|ne) b", "dib", "f(|) b")]
    [InlineData("f{o|ne} b", "diB", "f{|} b")]
    [InlineData("f[o|ne] b", "di]", "f[|] b")]
    [InlineData("f<o|ne> b", "di<lt>", "f<|> b")]
    [InlineData("f(a(o|ne)) b", "d2i(", "f(|) b")]
    [InlineData("f(a(o|ne)) b", "d2ab", "f| b")]
    [InlineData("f(a(o|ne)) b", "d3ab", "f(a(o|ne)) b")]
    [InlineData("f|(one) b", "di(", "f(|) b")]
    [InlineData("f(one|) b", "di(", "f(|) b")]
    [InlineData("f|x(one) b", "di(", "fx(|) b")]
    [InlineData("f(|) b", "ci(x<Esc>", "f(|x) b")]
    [InlineData("f {\n  o|ne\n  two\n}\nb", "diB", "f {\n|}\nb")]
    [InlineData("f {\n  o|ne\n  two\n}\nb", "daB", "f| \nb")]
    [InlineData("f {\n  o|ne\n  two\n}\nb", "ciBx<Esc>", "f {\n  |x\n}\nb")]
    [InlineData("f {\n  o|ne\n  two\n}\nb", "yiBP", "f {\n  |one\n  two\n  one\n  two\n}\nb")]
    [InlineData("f(o|ne,\n  two) b", "di(", "f(|) b")]
    [InlineData("f(o|ne", "di(x", "f(o|e")]
    [InlineData("f(a(o|ne)) b", "vibd", "f(a(|)) b")]
    [InlineData("f(a(o|ne)) b", "vibibd", "f(|) b")]
    [InlineData("f(a(o|ne)) b", "vabd", "f(a|) b")]
    [InlineData("f(a(o|ne)) b", "vababd", "f| b")]
    [InlineData("f(o|ne) g(two)", "cibx<Esc>f(.", "f(x) g(|x)")]
    public void Brackets(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The text in a tag, or with it; a count goes further out.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("<a>o|ne</a> b", "dit", "<a>|</a> b")]
    [InlineData("<a>o|ne</a> b", "dat", "| b")]
    [InlineData("<a><b>o|ne</b></a>", "d2it", "<a>|</a>")]
    [InlineData("<a><b>o|ne</b></a>", "d2at", "|")]
    [InlineData("<|a>one</a> b", "dit", "<a>|</a> b")]
    [InlineData("<a>one</|a> b", "dit", "<a>|</a> b")]
    [InlineData("<a c=\"d\">o|ne<br/>two</a>", "citx<Esc>", "<a c=\"d\">|x</a>")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "dit", "<a>|</a>\nb")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "dat", "|b")]
    [InlineData("<a>o|ne", "ditx", "<a>o|e")]
    [InlineData("<a>o|ne</a> b", "vitd", "<a>|</a> b")]
    [InlineData("<a>o|ne</a> b", "vitatd", "| b")]
    [InlineData("<a><b>o|ne</b></a>", "vititd", "<a>|</a>")]
    [InlineData("<a><b>o|ne</b></a>", "vatatd", "|")]
    public void Tags(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Brackets and tags around whole lines, what only blanks are beside, and letters whose case
    * changes in Vim's own way.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("<a>\n  o|ne\n</a>\nb", "dit", "<a>|</a>\nb")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "citx<Esc>", "<a>|x</a>\nb")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "yitP", "<|a\n  one\n>\n  one\n</a>\nb")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "yitGp", "<a>\n  one\n</a>\n|b\n  one\n")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "vitd", "<a>|</a>\nb")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "vity", "<a|>\n  one\n</a>\nb")]
    [InlineData("<a>\n  o|ne\n  </a>\nb", "dit", "<a>|</a>\nb")]
    [InlineData("<a>\no|ne\n</a>\nb", "dit", "<a>|</a>\nb")]
    [InlineData("  <a>\no|ne\n</a>\nb", "dat", "|b")]
    [InlineData("<a>x\n  o|ne\n</a>\nb", "dit", "<a>|</a>\nb")]
    [InlineData("<a>\n    o|ne\n</a>\nb", ">it", "    |<a>\n        one\n    </a>\nb")]
    [InlineData("<a>\n  o|ne\n</a>\nb", "gUit", "<a|>\n  ONE\n</a>\nb")]
    [InlineData("<a>\n\n</a|>\nb", "dit", "<a>|</a>\nb")]
    [InlineData("<a>\n</a|>\nb", "dit", "<a>|</a>\nb")]
    [InlineData("<a>\n</a|>\nb", "vitd", "<a>|</a>\nb")]
    [InlineData("a|ß", "~", "a|ẞ")]
    [InlineData("a|ßẞ", "g~~", "|Aẞß")]
    [InlineData("a|ßẞ", "guu", "|aßß")]
    [InlineData("a|ßŉǆ", "gUU", "|AẞŉǄ")]
    [InlineData("f(\n  o|ne\n) b", "di(", "f(\n|) b")]
    [InlineData("f(\n  o|ne\n  ) b", "di(", "f(\n  |) b")]
    [InlineData("f(a\n  o|ne\n) b", "di(", "f|(\n) b")]
    [InlineData("f(\n  o|ne\n) b", "ci(x<Esc>", "f(\n  |x\n) b")]
    [InlineData("f(\n  o|ne\n) b", "vi(d", "f(\n|) b")]
    [InlineData("f[\n  o|ne\n] b", "yi]P", "f[\n  |one\n  one\n] b")]
    [InlineData("f(\n  o|ne\n) b", "da(", "f| b")]
    [InlineData("f(\n)|) b", "di(", "f(\n)|) b")]
    [InlineData("f(|\n) b", "di(", "f(\n|) b")]
    [InlineData("f(\n|\n) b", "di(", "f(\n|) b")]
    [InlineData("f(\n  o|ne\n  ) b", "yi(P", "f(\n  |one\n  one\n  ) b")]
    [InlineData("f(\n  o|ne\n  ) b", "vi(d", "f(\n|  ) b")]
    [InlineData("f[\n  o|ne\n  ] b", "di]", "f[\n  |] b")]
    [InlineData("f(a\n  o|ne\n  ) b", "di(", "f|(\n  ) b")]
    [InlineData("f{a\n  o|ne\n  } b", "di{", "f|{\n  } b")]
    [InlineData("f(  \n  o|ne\n  ) b", "di(", "f|(\n  ) b")]
    [InlineData("f{  \n  o|ne\n  } b", "di{", "f|{\n  } b")]
    [InlineData("f(o|ne\n  ) b", "di(", "f|(\n  ) b")]
    [InlineData("f<\n  o|ne\n  > b", "di<lt>", "f<\n  |> b")]
    [InlineData("f(\n  o|ne\n  ) b", "ci(x<Esc>", "f(\n  |x\n  ) b")]
    [InlineData("o|ne two\nsix", "yiwVlp", "|one\nsix")]
    [InlineData("o|ne two\nsix", "yiwVlP", "|one\nsix")]
    [InlineData("o|ne two\nsix", "yiwVjp", "|one")]
    [InlineData("o|ne two", "yiwVlp", "|one")]
    [InlineData("o|ne two", "yiwVp", "|one")]
    [InlineData("o|ne two\nsix", "yiwjVp", "one two\n|one")]
    [InlineData("o|ne two\nsix", "yiwjVlp", "one two\n|one")]
    [InlineData("o|ne  two\nsix", "ey2lVp", "|e \nsix")]
    [InlineData("o|ne  two\nsix", "eyjVp", "|one  two\nsix\nsix")]
    [InlineData("o|ne  two\nsix", "yiwV2p", "|one\none\nsix")]
    [InlineData("o|ne  two\nsix", "e<C-v>jyVp", "|e\nx\nsix")]
    [InlineData("    one\n        t|wo", "<lt><lt>", "    one\n    |two")]
    [InlineData("f {\n    o|ne\n    two\n}\nb", ">iB", "f {\n        |one\n        two\n}\nb")]
    [InlineData("|\nab\ncd", "Vjy", "|\nab\ncd")]
    [InlineData("a|b\ncd\nef", "Vju$x", "|a\ncd\nef")]
    [InlineData("a|b\ncd\nef", "VjUu", "|ab\ncd\nef")]
    [InlineData("f(o|ne g(two) b", "di(", "f(o|ne g(two) b")]
    [InlineData("f(o|ne g(two) b", "vi(d", "f(o|e g(two) b")]
    [InlineData("f(o|ne\ng(two) b", "di(", "f(o|ne\ng(two) b")]
    [InlineData("|one", "y0pp", "|one")]
    [InlineData("o|ne", "y0p", "o|one")]
    [InlineData("one |two", "ylvy0p", "o|tne two")]
    [InlineData("f(o|ne) two", "v$i(d", "f(|) two")]
    [InlineData("f(o|ne) two", "v$a(d", "f| two")]
    [InlineData("f(o|ne) two", "Vi(d", "f(|) two")]
    [InlineData("f(o|ne) two", "V$i(d", "f(|) two")]
    [InlineData("<a>o|ne</a> two", "v$itd", "<a>|o")]
    [InlineData("<a>o|ne</a> two", "v$atd", "<a>|o")]
    [InlineData("<a><b>o|ne</b></a> two", "v$itd", "<a><b>|o")]
    public void ObjectsAcrossLines(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Registers by name, added to by capitals, those numbered and for small deletions, and what
    * p and . read of them.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("o|ne\ntwo\nsix", "\"ayyj\"Ayy\"ap", "one\ntwo\n|one\ntwo\nsix")]
    [InlineData("o|ne two", "\"ayiww\"Ayiw\"ap", "one tonetw|owo")]
    [InlineData("o|ne\ntwo\nsix\nten", "dddddd\"1pu.u.", "ten\n|one")]
    [InlineData("o|ne two six", "dwyiwP\"1p", "otw|ootwo six")]
    [InlineData("o|ne two six", "dwdw\"-p", "ostwo| ix")]
    [InlineData("o|ne two (six)", "d0f(d%\"1p\"-p", "ne two (six)(six|)")]
    [InlineData("o|ne two", "\"_dwp", "o|two")]
    [InlineData("o|ne two", "yiwdw\"0P", "on|etwo")]
    [InlineData("o|ne two", "yiwviw\"_dp", " on|etwo")]
    [InlineData("o|ne two", "ihey<Esc>\".p", "oheyhe|yne two")]
    [InlineData("o|ne two six", "ihey<Esc>w\"adw\".p.", "oheyne sheyhe|yix")]
    [InlineData("o|ne", "\"ayw\"ap\"bpx", "onn|e")]
    [InlineData("o|ne two", "\"\"yw\"0P", "one| ne two")]
    [InlineData("o|ne\ntwo", "\"ayl\"Ayy\"ap", "one\n|n\none\ntwo")]
    [InlineData("o|ne\ntwo", "\"ayy\"Ayl\"ap", "one\n|one\nn\ntwo")]
    [InlineData("o|ne\ntwo\nsix", "\"add\"1p", "two\n|one\nsix")]
    [InlineData("o|ne\ntwo\nsix", "\"adw\"1p\"-p", "|o\ntwo\nsix")]
    [InlineData("o|ne\ntwo\nsix", "\"2yy\"2p\"0p", "one\n|one\ntwo\nsix")]
    [InlineData("o|ne two\nsix", "yiw~\"Ayiwp", "OOn|ene two\nsix")]
    [InlineData("one tw|o", "mawb\"ay`a\"ap", "one tt|wwo")]
    [InlineData("|w", "xxp", "|w")]
    [InlineData("|w", "xXp", "|w")]
    [InlineData("o|ne two", "yw\"byd2x", "o| two")]
    public void Registers(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Marks, those Vim sets itself, the jumps of Ctrl-O and Tab, and gv.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("one two\nthr|ee\nsix", "mbjx`bx", "one two\nthr|e\nsi")]
    [InlineData("  one two\nthr|ee\nsix", "majd'a", "  |one two")]
    [InlineData("one t|wo\nthree\nsix", "majd`a", "one t|e\nsix")]
    [InlineData("one t|wo\nthree\nsix", "mak``x", "|ne two\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix", "G``x", "one t|o\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix", "G''x", "|ne two\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix", "majddk`ax", "one t|o\nsix")]
    [InlineData("one t|wo\nthree\nsix", "maddu`ax", "one t|o\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix", "maIabc<Esc>`ax", "abcon| two\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix\nseven", "Ggg<C-o>x", "one two\nthree\nsix\n|even")]
    [InlineData("one t|wo\nthree\nsix\nseven", "Gggj<C-o><C-o>x", "one t|o\nthree\nsix\nseven")]
    [InlineData("one t|wo\nthree\nsix\nseven", "Ggg<C-o><C-o><C-i>x", "|ne two\nthree\nsix\nseven")]
    [InlineData("one t|wo\nthree\nsix", "yiw`[x`]x", "one |o\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix", "yyjp`[x`]x", "one two\nthree\n|e two\nsix")]
    [InlineData("one t|wo\nthree\nsix", "gUiw0`]x", "one T|W\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix", "vj<Esc>gg`<lt>x`>x", "one to\nthr|e\nsix")]
    [InlineData("one t|wo\nthree\nsix", "vj<Esc>gggvd", "one t|six")]
    [InlineData("one t|wo\nthree\nsix", "Vj<Esc>gg`>x", "one two\nthr|e\nsix")]
    [InlineData("one t|wo\nthree\nsix", "xG`.x", "one |t\nthree\nsix")]
    [InlineData("one t|wo\nthree\nsix\nseven", "Gggj<C-o><C-o><C-o>x", "one t|o\nthree\nsix\nseven")]
    [InlineData("one t|wo\nthree\nsix\nseven", "Gggj2<C-o><Tab>x", "one two\nthree\nsix\n|even")]
    [InlineData("one t|wo\nthree\nsix\nseven", "G''''x", "one two\nthree\nsix\n|even")]
    [InlineData("o|ne two", "vly`>x", "on| two")]
    [InlineData("o|ne two\nsix", "Vyj`<lt>x", "|ne two\nsix")]
    [InlineData("o|ne two\nsix", "vjdgvd", "|o")]
    [InlineData("o|ne two\nsix\nten", "jmakdd`ax", "s|x\nten")]
    [InlineData("o|ne two\nsix\nten", "jmakJ`ax", "one two s|x\nten")]
    [InlineData("o|ne two\nsix\nten", "jmakOab<Esc>`ax", "ab\none two\ns|x\nten")]
    [InlineData("o|ne two\nsix\nten", "jlmakvjd`ax", "|o\nten")]
    [InlineData("o|ne\ntwo\nsix", "jjm'gg''x", "one\ntwo\n|ix")]
    [InlineData("o|ne two six", "wdiwgg`.x", "one |six")]
    [InlineData("o|ne two\nsix", "yy`]x", "one t|w\nsix")]
    [InlineData("o|ne\ntwo\nsix", "ddd'`", "|two\nsix")]
    [InlineData("one\nt|wo\nsix", "m'dd``rx", "one\n|xix")]
    [InlineData("o|ne two", "$``x''x", "|e two")]
    [InlineData("o|ne two\nsix", "wP`[x", "one |wo\nsix")]
    [InlineData("o|ne two\nsix", "yww\"0p`]rx", "one tne|xwo\nsix")]
    [InlineData("f(a|b, x) d", "guib<C-o>x", "f(a|, x) d")]
    [InlineData("one |two\nsix", "']<C-o>x", "one |wo\nsix")]
    [InlineData("o|ne two six", "gUee`]rx", "oN|x two six")]
    [InlineData("o|ne\ntwo", ">j`]rx", "    one\n    tw|x")]
    public void MarksAndJumps(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * q records keys and @ plays them, until one fails; undo takes a macro back whole.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("o|ne\ntwo\nsix", "qaxjq@a", "oe\nto\ns|ix")]
    [InlineData("o|ne\ntwo\nsix", "qaxjq5@a", "oe\nto\ns|x")]
    [InlineData("o|ne two six", "qadwqu@au", "o|ne two six")]
    [InlineData("|a bc", "qawxq@a", "a |c")]
    [InlineData("|a bc", "qaWxq@a", "a |c")]
    [InlineData("|a bc", "qa2exq@a", "a |b")]
    [InlineData("o|ne two six", "qaxq3@au", "o|e two six")]
    [InlineData("o|ne two six", "qaxqqAxq0@ax", "|wo six")]
    [InlineData("o|ne two six", "qaciwhi<Esc>wq@a@@", "hi hi h|i")]
    [InlineData("o|ne\ntwo\nsix", "qa0i-<Esc>jq2@a", "-one\n-two\n|-six")]
    [InlineData("o|ne two six", "qaxq\"ap", "oe|x two six")]
    [InlineData("o|ne\ntwo\nsix\nten", "qa0xjq20@a", "ne\nwo\nix\n|en")]
    [InlineData("o|ne\ntwo\nsix\nten", "ddqqjq\"qp", "two\ns|jix\nten")]
    [InlineData("o|ne two six", "qaxq2@a.", "o|wo six")]
    [InlineData("o|ne two", "qaylwiX<Esc>qu@a", "one tw|Xo")]
    [InlineData("one| two\nsix", "qayd2xqu@a", "one| two\nsix")]
    [InlineData("o|ne two\nsix", "qa`zxqx@a", "o| two\nsix")]
    [InlineData("o|ne", "qaxxxXqu3@a", "|")]
    public void Macros(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * / and ? go to what is typed, n and N repeat them, and * and # look for the word at the cursor; operators take the text up to there.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|a foo b foo c foo", "/foo<CR>x", "a |oo b foo c foo")]
    [InlineData("|a foo b foo c foo", "2/foo<CR>x", "a foo b |oo c foo")]
    [InlineData("|a foo b foo c foo", "/foo<CR>nx", "a foo b |oo c foo")]
    [InlineData("|a foo b foo c foo", "/foo<CR>nnnx", "a |oo b foo c foo")]
    [InlineData("|a foo b foo c foo", "?foo<CR>x", "a foo b foo c |oo")]
    [InlineData("|a foo b foo c foo", "?foo<CR>nx", "a foo b |oo c foo")]
    [InlineData("|a foo b foo c foo", "?foo<CR>Nx", "a |oo b foo c foo")]
    [InlineData("|abababababab", "/abab<CR>x", "abab|bababab")]
    [InlineData("|abababababab", "/abab<CR>nx", "abababab|bab")]
    [InlineData("|aaaaaa", "/aa<CR>x", "aa|aaa")]
    [InlineData("|aaaaaa", "/aa<CR>nx", "aaaa|a")]
    [InlineData("aaaaa|a", "?aa<CR>x", "aaaa|a")]
    [InlineData("|one\ntwo\nthree", "/$<CR>x", "o|n\ntwo\nthree")]
    [InlineData("|one\ntwo\nthree", "/$<CR>nx", "one\nt|w\nthree")]
    [InlineData("|one\ntwo\nthree", "/^<CR>x", "one\n|wo\nthree")]
    [InlineData("|one\ntwo\nthree", "/^<CR>nx", "one\ntwo\n|hree")]
    [InlineData("|one two three two x", "d/two<CR>", "|two three two x")]
    [InlineData("|one two three two x", "d/two<CR>.", "|two x")]
    [InlineData("|one two three two x", "d2/two<CR>", "|two x")]
    [InlineData("one two |three two x", "d?two<CR>", "one |three two x")]
    [InlineData("|one two three two x", "d/two/e<CR>", "| three two x")]
    [InlineData("|one\ntwo\nthree two\nx", "d/two/+0<CR>", "|three two\nx")]
    [InlineData("|one\ntwo\nthree\nx", "d/three<CR>", "|three\nx")]
    [InlineData("|one\ntwo\nthree\nx", "/two/+1<CR>x", "one\ntwo\n|hree\nx")]
    [InlineData("|one\ntwo\nthree\nx", "/two/-1<CR>x", "|ne\ntwo\nthree\nx")]
    [InlineData("|one\ntwo\nthree\nx", "/two/e<CR>x", "one\nt|w\nthree\nx")]
    [InlineData("|one\ntwo\nthree\nx", "/two/e+1<CR>x", "one\ntwo\n|hree\nx")]
    [InlineData("|one\ntwo\nthree\nx", "/two/s-1<CR>x", "o|n\ntwo\nthree\nx")]
    [InlineData("|one\ntwo\nthree\nx", "/two/b+1<CR>x", "one\nt|o\nthree\nx")]
    [InlineData("|one\ntwo one\nthree one two\nx", "/two/;/one/<CR>x", "one\ntwo |ne\nthree one two\nx")]
    [InlineData("|foo bar foo bar foo", "*x", "foo bar |oo bar foo")]
    [InlineData("f|oo bar foo bar foo", "#x", "foo bar foo bar |oo")]
    [InlineData("foo bar f|oo bar foo", "#x", "|oo bar foo bar foo")]
    [InlineData("foo bar f|oo bar foo", "*x", "foo bar foo bar |oo")]
    [InlineData("|foo food foo", "*x", "foo food |oo")]
    [InlineData("|foo food foo", "g*x", "foo |ood foo")]
    [InlineData("foo| food foo", "*x", "foo |ood foo")]
    [InlineData("|foo (a) + (b) + c", "w*x", "foo (|) + (b) + c")]
    [InlineData("a |++ b ++ c", "*x", "a ++ | ++ c")]
    [InlineData("|foo bar foo", "/bar<CR>x``x", "|oo ar foo")]
    [InlineData("|foo bar foo", "/zzz<CR>x", "|oo bar foo")]
    [InlineData("|foo bar foo", "d/zzz<CR>x", "|oo bar foo")]
    [InlineData("|foo bar foo", "v/bar<CR>d", "|ar foo")]
    [InlineData("|foo bar foo", "/bar<CR>//e<CR>x", "foo ba| foo")]
    [InlineData("|foo bar foo bar", "/bar/e<CR>nx", "foo bar foo b|a")]
    [InlineData("|foo bar foo bar", "/bar/e<CR>nN<CR>x", "foo ba| foo bar")]
    [InlineData("|foo\n  bar foo", "/bar<CR>\"/p", "foo\n  bba|rar foo")]
    [InlineData("|foo bar foo bar", "dnx", "|oo bar foo bar")]
    [InlineData("|foo bar foo bar", "/bar<CR>0dnx", "|ar foo bar")]
    [InlineData("foo bar| foo bar", "/bar<CR>dNx", "foo |ar")]
    [InlineData("|a B b", "/b<CR>x", "a B| ")]
    [InlineData("|foo bar", "/<CR>x", "|oo bar")]
    [InlineData("|foo bar", "nx", "|oo bar")]
    [InlineData("|one\ntwo\n", "/two<CR>rX", "one\n|Xwo\n")]
    [InlineData("|one\ntwo\n   three\nx", "/two/+1<CR>x", "one\ntwo\n|  three\nx")]
    [InlineData("|a^b c", "/a^b<CR>rX", "|X^b c")]
    [InlineData("|a$b c", "/a$b<CR>rX", "|X$b c")]
    [InlineData("|ab *b c", "/*b<CR>rX", "ab |Xb c")]
    [InlineData("|x a+b aab", "/a+b<CR>rX", "x |X+b aab")]
    [InlineData("|x é aé", "/a.$<CR>rX", "x é |Xé")]
    [InlineData("|one foo", "d/foo<CR>", "|foo")]
    [InlineData("one |foo x", "d/foo<CR>", "one |foo x")]
    [InlineData("one |foo x", "dn", "one |foo x")]
    [InlineData("|one\n  foo x", "d/foo<CR>", "|foo x")]
    [InlineData("o|ne\n  foo x", "d/foo/+0<CR>", "|")]
    [InlineData("|a foo b foo", "d/foo<CR>/b<CR>.", "foo |foo")]
    [InlineData("|a foo b foo", "c/foo<CR>X<Esc>n.", "X|Xfoo")]
    [InlineData("|a foo b foo", "y/foo<CR>P", "a| a foo b foo")]
    [InlineData("|a foo b foo", "/foo/<CR>rXnrX", "a Xoo b |Xoo")]
    [InlineData("|a foo b foo", "/foo/e<CR>nrX", "a foo b fo|X")]
    [InlineData("|a foo b foo", "/foo/e<CR>//<CR>rX", "a foo b |Xoo")]
    [InlineData("|a foo b foo", "/foo/e<CR>?<CR>rX", "a foo b fo|X")]
    [InlineData("|a foo b foo", "/foo/e<CR>?<CR>nrX", "a fo|X b foo")]
    [InlineData("|a foo b foo", "?foo?e<CR>nrX", "a fo|X b foo")]
    [InlineData("|a foo b foo", "/foo/;?a?<CR>rX", "|X foo b foo")]
    [InlineData("|a foo b foo", "/foo/;x<CR>rX", "|X foo b foo")]
    [InlineData("|a foo b foo", "/foo<CR>/<Up><CR>rX", "a foo b |Xoo")]
    [InlineData("|a foo b foo", "/fXX<C-w>foo<CR>rX", "a |Xoo b foo")]
    [InlineData("|a foo b foo", "/fXX<C-u>foo<CR>rX", "a |Xoo b foo")]
    [InlineData("|foo-bar foo-bar", "*rX", "foo-bar |Xoo-bar")]
    [InlineData("foo|-bar foo-bar", "*rX", "foo-bar foo-|Xar")]
    [InlineData("|   foo foo", "*rX", "   foo |Xoo")]
    [InlineData("foo   |", "*rX", "foo  |X")]
    [InlineData("foo $$| x $$", "#rX", "foo $$ |X $$")]
    [InlineData("|foo Foo FOO", "*rX", "|Xoo Foo FOO")]
    [InlineData("|a foo b foo", "v/foo<CR>y$p", "a foo b fooa |f")]
    [InlineData("|a foo b foo", "V/foo/e<CR>d", "|")]
    [InlineData("|a\nb foo\nc", "d/foo/-1<CR>", "|b foo\nc")]
    [InlineData("|a\nb foo\nc", "d/foo/e+1<CR>", "|")]
    [InlineData("|foo\nfoo", "3n/foo<CR>rX", "foo\n|Xoo")]
    [InlineData("|foo a foo b foo", "5/foo<CR>rX", "foo a foo b |Xoo")]
    [InlineData("|foo a foo b foo", "5?foo<CR>rX", "foo a |Xoo b foo")]
    [InlineData("|a** b", "/a**<CR>rX", "|X** b")]
    [InlineData("|foo bar", "y/foo<CR>P", "|foo bar")]
    [InlineData("|foo bar", "c/foo<CR>7<Esc>", "|7foo bar")]
    [InlineData("|foo bar", "d/foo<CR>", "|foo bar")]
    [InlineData("o|ne two  three one\nabc two\n\n  one w", "d3?$<CR>", "o|o\n\n  one w")]
    [InlineData("o|ne two  three one\nabc two\n\n  one w", "d3?$<CR>dN", "|o\n\n  one w")]
    [InlineData("one two\nabc two\n|\n  one w", "d?$<CR>", "one two\nabc t|w\n\n  one w")]
    [InlineData("o|ne two  three one\nabc two\n\n  one w", "dg*", "o|one\nabc two\n\n  one w")]
    [InlineData("o|ne two  three one\nabc two\n\n  one w", "dg*2n", "o|one\nabc two\n\n  one w")]
    [InlineData("o|ne two  three one\nabc two\n\n  one w", "dg*2nw", "oone\n|abc two\n\n  one w")]
    [InlineData("o|one\nabc two\n\n  one w", "d/two/;/a<CR>", "|o\nabc two\n\n  one w")]
    [InlineData("ab|c two\n\n  one w", "/two/;/a<CR>", "|abc two\n\n  one w")]
    [InlineData("|ab b ab", "2/ab/;/b<CR>rX", "ab |X ab")]
    [InlineData("|a foo b foo c foo", "/b<CR>//<CR>rX", "a foo |X foo c foo")]
    [InlineData("o|ne two one", "/two<CR>x``rX", "o|Xe wo one")]
    [InlineData("|a foo b foo", "qa/foo<CR>cwx<Esc>q@a", "a x b |x")]
    [InlineData("|a b a b a", "/a/;?b<CR>nrX", "a b a |X a")]
    [InlineData("|one two one two", "d/two<CR>u/one<CR>.", "one two |two")]
    [InlineData("|one two one two", "dnx", "|ne two one two")]
    [InlineData("|a foo b foo", "qa/zzz<CR>xqrX@a", "|Xfoo b foo")]
    [InlineData("|a foo b foo", "/foo<CR>Nd/foo/e<CR>", "a foo b| ")]
    [InlineData("|a foo b foo", "/foo<CR>\"ad/foo<CR>\"ap", "a ffoo b| oo")]
    [InlineData("|a foo\nb foo", "d/foo/0<CR>p", "b foo\n|a foo")]
    [InlineData("|foo a foo", "g#rX", "foo a |Xoo")]
    [InlineData("|ab abc ab", "g*rX", "ab |Xbc ab")]
    [InlineData("ab abc |ab", "g#rX", "ab |Xbc ab")]
    [InlineData("|foo x foo", "d*", "|foo")]
    [InlineData("|a x(1) x(1)", "wd/x(<CR>nrX", "a |X(1)")]
    public void Searches(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Patterns mean what they mean in Vim: the magic modes, multis, groups, look-arounds, and classes.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|one\ntwo\nthree", "/\\n<CR>x", "o|n\ntwo\nthree")]
    [InlineData("|one\ntwo\nthree", "/\\n<CR>nx", "one\nt|w\nthree")]
    [InlineData("|a b/c d b/c", "/b\\/c<CR>x", "a |/c d b/c")]
    [InlineData("|a b?c d", "?b\\?c<CR>x", "a |?c d")]
    [InlineData("|a.b axb", "/x\\|\\.<CR>x", "a|b axb")]
    [InlineData("|foo bar baz", "/ba\\zsz<CR>x", "foo bar b|a")]
    [InlineData("|foobar foobaz", "/foo\\(bar\\)\\@!<CR>x", "foobar |oobaz")]
    [InlineData("|foo bar", "/\\vb(a|o)r<CR>x", "foo |ar")]
    [InlineData("xx |a^b c^b", "/\\v^b<CR>rX", "xx |X^b c^b")]
    [InlineData("xx |a$b c", "/\\va$b<CR>rX", "xx |X$b c")]
    [InlineData("|ab ^b c", "/\\^b<CR>rX", "ab |Xb c")]
    [InlineData("|x a+b aab", "/\\va+b<CR>rX", "x a+b |Xab")]
    [InlineData("|x a[b c", "/a[b<CR>rX", "x |X[b c")]
    [InlineData("|x a]b c", "/[]]b<CR>rX", "x a|Xb c")]
    [InlineData("|x a-b c", "/[a\\-c]b<CR>rX", "x a|Xb c")]
    [InlineData("|x 5 q", "/[^x ]<CR>rX", "x |X q")]
    [InlineData("|x foo1 foobar", "/foo\\%[bar] <CR>rX", "|X foo1 foobar")]
    [InlineData("|x a{2} aa", "/a\\{2}<CR>rX", "x a{2} |Xa")]
    [InlineData("|x foobar", "/.*bar\\&foo.*<CR>rX", "x |Xoobar")]
    [InlineData("|x abab", "/\\(ab\\)\\1<CR>rX", "x |Xbab")]
    [InlineData("|x foo barfoo", "/\\(bar\\)\\@<lt>=foo<CR>rX", "x foo bar|Xoo")]
    [InlineData("|x foo barfoo", "/\\(bar\\)\\@<lt>!foo<CR>rX", "x |Xoo barfoo")]
    [InlineData("|x a.b ab", "/\\Va.b<CR>rX", "x |X.b ab")]
    [InlineData("|x A b", "/\\ca<CR>rX", "x |X b")]
    [InlineData("|foo\nbar\nbaz", "/o\\nb<CR>rX", "fo|X\nbar\nbaz")]
    [InlineData("|foo\nbar\nbaz", "/o\\nb/e<CR>rX", "foo\n|Xar\nbaz")]
    [InlineData("|foo\nbar\nbaz", "/o\\n/e<CR>rX", "fo|X\nbar\nbaz")]
    [InlineData("|foo\nbar\nbaz", "/o\\_.*z/e<CR>rX", "foo\nbar\nba|X")]
    [InlineData("|a [b] c", "/[[]b<CR>rX", "a |Xb] c")]
    [InlineData("|a b\tc", "/b\\s\\+c<CR>rX", "a |X\tc")]
    [InlineData("|a b1 c", "/[[:digit:]]<CR>rX", "a b|X c")]
    [InlineData("|fo o_x", "/\\<lt>o<CR>rX", "fo |X_x")]
    [InlineData("|fo o_x", "/o\\><CR>rX", "f|X o_x")]
    [InlineData("|a\nb", "/\\n<CR>nrX", "|X\nb")]
    [InlineData("xx |a^b q", "/\\va^b<CR>rX", "xx |X^b q")]
    [InlineData("xx |ya^b q", "/\\va^b<CR>rX", "xx |Xa^b q")]
    [InlineData("xx |ya^b\nb q", "/\\v(a|^)b<CR>rX", "xx ya^b\n|X q")]
    [InlineData("xx |ya^b\nb q", "/\\vq|(q)@!^b<CR>rX", "xx ya^b\n|X q")]
    [InlineData("xx |ya^b\nb q", "/\\(q\\)\\@!^b<CR>rX", "xx ya|Xb\nb q")]
    [InlineData("xx |ya^b\nb q", "/\\va\\n^b<CR>rX", "xx |Xa^b\nb q")]
    [InlineData("xx |ya$b\nb q", "/\\va$b<CR>rX", "xx |Xa$b\nb q")]
    [InlineData("xx |yb$\nb q", "/b$\\nb<CR>rX", "xx |Xb$\nb q")]
    [InlineData("xx |ya+b\nb q", "/\\v^^b<CR>rX", "xx ya+b\n|X q")]
    [InlineData("xx |ya\nb q", "/a$\\n^b<CR>rX", "xx y|X\nb q")]
    [InlineData("xx |yFa foO", "/\\cf\\ua<CR>rX", "xx |XFa foO")]
    [InlineData("xx |yFa foO", "/\\co\\u<CR>rX", "xx yFa f|XO")]
    [InlineData("xx |yFa foO", "/\\c[[:upper:]]o<CR>rX", "xx |XFa foO")]
    [InlineData("xx |yFa foO", "/\\cf\\L<CR>rX", "xx |XFa foO")]
    [InlineData("xx |ya a.b", "/a\\.<CR>rX", "xx ya |X.b")]
    [InlineData("xx |ya a*b", "/\\va\\*<CR>rX", "xx ya |X*b")]
    [InlineData("xx |ya a{b", "/a{<CR>rX", "xx ya |X{b")]
    [InlineData("xx |ya a-b", "/\\va-<CR>rX", "xx ya |X-b")]
    [InlineData("xx |ya aab", "/\\va{2}<CR>rX", "xx ya |Xab")]
    [InlineData("xx |ya aab", "/\\n*b<CR>rX", "xx ya aa|X")]
    [InlineData("xx |yq zq", "/\\%(z\\|\\<lt>\\)q<CR>rX", "xx yq |Xq")]
    [InlineData("xx |yq z]", "/[xz]]<CR>rX", "xx yq |X]")]
    [InlineData("xx |yq a/b", "/[/]b<CR>rX", "xx yq a|Xb")]
    [InlineData("xx |yq a?b", "?a[?]b<CR>rX", "xx yq |X?b")]
    [InlineData("xx |yq a\\b", "/a\\\\b<CR>rX", "xx yq |X\\b")]
    [InlineData("xx |yq A foo", "/\\C\\<lt>[a-z]\\+$<CR>rX", "xx yq A |Xoo")]
    [InlineData("xx |yq foobar foo", "/foo\\ze$<CR>rX", "xx yq foobar |Xoo")]
    [InlineData("xx |yq foobar foo", "/foo\\zsbar/e<CR>rX", "xx yq fooba|X foo")]
    [InlineData("xx |yq foobar foo", "/\\%x66oo\\%[bar]\\><CR>rX", "xx yq |Xoobar foo")]
    [InlineData("xx |yq a~b", "/a\\~<CR>rX", "xx yq |X~b")]
    public void SearchPatterns(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * The keys of Insert and Replace mode delete back, insert registers, and run one command.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("|one two", "A foo bar<C-w>X<Esc>", "one two foo |X")]
    [InlineData("one two|", "A<C-w>X<Esc>", "one |X")]
    [InlineData("one two|", "A<C-w><C-w><C-w>X<Esc>", "|X")]
    [InlineData("one two|", "Afoo<C-w><C-w>X<Esc>", "one |X")]
    [InlineData("one two|", "Afoo.bar<C-w>X<Esc>", "one twofoo.|X")]
    [InlineData("one\n|two", "I<C-w>X<Esc>", "one|Xtwo")]
    [InlineData("one\n  |two", "i<C-w>X<Esc>", "one\n|Xtwo")]
    [InlineData("one\n  |two", "i<C-w><C-w>X<Esc>", "one|Xtwo")]
    [InlineData("one two|", "Afoo bar<C-u>X<Esc>", "one two|X")]
    [InlineData("one two|", "Afoo bar<C-u><C-u>X<Esc>", "|X")]
    [InlineData("one\n  two|", "A<C-u>X<Esc>", "one\n  |X")]
    [InlineData("one\n  two|", "A<C-u><C-u>X<Esc>", "one\n|X")]
    [InlineData("one\n  two|", "A<C-u><C-u><C-u>X<Esc>", "one|X")]
    [InlineData("one\n  |two", "ofoo<C-u>X<Esc>", "one\n  two\n  |X")]
    [InlineData("one\n  |two", "ofoo<C-u><C-u>X<Esc>", "one\n  two\n|X")]
    [InlineData("one\n  |two", "ofoo<C-u><C-u><C-u>X<Esc>", "one\n  two|X")]
    [InlineData("one two| x", "ifoo<Left>a<C-w>X<Esc>", "one two|Xo x")]
    [InlineData("one two x|", "ciwfoo bar<C-w>X<Esc>bb.", "one foo |X foo X")]
    [InlineData("one two x|", "A y<C-w>z<Esc>0.", "one two x z |z")]
    [InlineData("one two x|", "A<C-w>z<Esc>.", "one two |z")]
    [InlineData("one two x|", "A<C-u>z<Esc>.", "|z")]
    [InlineData("one two x|", "3a.b<C-w>z<Esc>", "one two x.z.z.|z")]
    [InlineData("|one two", "yeA <C-r>\"<Esc>", "one two on|e")]
    [InlineData("|one two", "yeA <C-r>0<Esc>.", "one two one on|e")]
    [InlineData("|one\ntwo", "yyA<C-r>\"<Esc>", "oneone\n|\ntwo")]
    [InlineData("|one\ntwo", "yyA<C-r>\"X<Esc>", "oneone\n|X\ntwo")]
    [InlineData("|  one\ntwo", "yyo<C-r>\"X<Esc>", "  one\n    one\n    |X\ntwo")]
    [InlineData("|  one\n  two", "yjo<C-r>\"X<Esc>", "  one\n    one\n      two\n      |X\n  two")]
    [InlineData("|one\ntwo", "ia<C-r>zb<Esc>", "a|bone\ntwo")]
    [InlineData("|one two", "yeea<C-r>\"x<Esc>0.", "oone|xneonex two")]
    [InlineData("|one two", "ye2A<C-r>\"-<Esc>", "one twoone-one|-")]
    [InlineData("|one\ntwo", "l<C-v>jyA<C-r>\"X<Esc>", "onen\nw|X\ntwo")]
    [InlineData("|one two", "ywR<C-r>\"<Esc>", "one| two")]
    [InlineData("|one two", "ifoo<Esc>A <C-r>.<Esc>", "fooone two fo|o")]
    [InlineData("|one two", "ifoo<C-o>xbar<Esc>", "fooba|rne two")]
    [InlineData("|one two", "ifoo<C-o>xbar<Esc>u", "foo|ne two")]
    [InlineData("|one two", "ifoo<C-o>xbar<Esc>uu", "foo|one two")]
    [InlineData("|one two", "ifoo<C-o>xbar<Esc>.", "foobaba|rrne two")]
    [InlineData("|one two", "ifoo<C-o>xbar<Esc>w.", "foobarne ba|rtwo")]
    [InlineData("|one two", "A<C-o>0X<Esc>", "|Xone two")]
    [InlineData("|one two", "A<C-o>bX<Esc>", "one |Xtwo")]
    [InlineData("|one two", "A<C-o>hX<Esc>", "one t|Xwo")]
    [InlineData("|one two", "A<C-o><Esc>X<Esc>", "one two|X")]
    [InlineData("|one two", "A<C-o>D X<Esc>", "one tw |X")]
    [InlineData("|one two\nsix", "A<C-o>jX<Esc>", "one two\nsix|X")]
    [InlineData("|one two\nsix", "i<C-o>$X<Esc>", "one two|X\nsix")]
    [InlineData("|one two\nsix", "i<C-o>ddX<Esc>", "|Xsix")]
    [InlineData("|one two\nsix", "i<C-o>oX<Esc>Y<Esc>", "one two\n|X\nsix")]
    [InlineData("|one two\nsix", "i<C-o>cwX<Esc>Y<Esc>", "|X two\nsix")]
    [InlineData("|one two\nsix", "A<C-o>pX<Esc>", "one two|X\nsix")]
    [InlineData("|one two\nsix", "ywA<C-o>pX<Esc>", "one twoone |X\nsix")]
    [InlineData("|one two\nsix", "ywA<C-o>PX<Esc>", "one twone o|X\nsix")]
    [InlineData("|one two\nsix", "A<C-o>vX<Esc>", "|six")]
    [InlineData("|one two\nsix", "i<C-o>veyX<Esc>", "|Xone two\nsix")]
    [InlineData("|one two\nsix", "i<C-o>vedX<Esc>", "|X two\nsix")]
    [InlineData("|one two\nsix", "i<C-o>v<Esc>X<Esc>", "|Xone two\nsix")]
    [InlineData("|one two\nsix", "i<C-o>2wX<Esc>", "one two\n|Xsix")]
    [InlineData("|one two\nsix", "2ia<C-o>wb<Esc>", "aone |btwo\nsix")]
    [InlineData("|one two\nsix", "R<C-o>lX<Esc>", "o|Xe two\nsix")]
    [InlineData("|one two\nsix", "ia<C-o>uX<Esc>", "|Xone two\nsix")]
    [InlineData("|one two\nsix", "ia<Esc>A<C-o>uX<Esc>", "|Xone two\nsix")]
    [InlineData("|one two\nsix", "A<C-o>/six<CR>X<Esc>", "one two\n|Xsix")]
    [InlineData("|one two\nsix", "A<C-o>~X<Esc>", "one twO|X\nsix")]
    [InlineData("|one two\nsix", "i<C-o>JX<Esc>", "one two|X six")]
    [InlineData("|one two\nsix", "A<C-o>xX<Esc>", "one tw|X\nsix")]
    [InlineData("|one two\nsix", "A<C-o>iX<Esc>Y<Esc>", "one tw|Xo\nsix")]
    [InlineData("|one two\nsix", "$i<C-o>lX<Esc>", "one tw|Xo\nsix")]
    [InlineData("|one two\nsix", "$a<C-o>lX<Esc>", "one two|X\nsix")]
    [InlineData("|one two\nsix", "$i<C-o>yyX<Esc>", "one tw|Xo\nsix")]
    [InlineData("|\nsix", "i<C-o>xX<Esc>", "|X\nsix")]
    [InlineData("|one two\nsix", "A<C-o>zzX<Esc>", "one two|X\nsix")]
    [InlineData("|one two", "ifoo<C-o>x<Esc>.", "fo|ne two")]
    [InlineData("|one two", "ix<C-o>w<Esc>.", "xone|x two")]
    [InlineData("|one two", "R<C-o>lXY<Esc>0.", "X|YoXY two")]
    [InlineData("  |one", "o<C-o>0X<Esc>", "  one\n|X")]
    [InlineData("  |one", "o<C-o>zzX<Esc>", "  one\n|X")]
    [InlineData("  |one", "ofoo<C-u><Esc>", "  one\n | ")]
    [InlineData("  |one", "ofoo<C-w><Esc>", "  one\n | ")]
    [InlineData("|one two", "wRab<C-w>X<Esc>", "one |Xwo")]
    [InlineData("|one two", "wRab<C-u>X<Esc>", "one |Xwo")]
    [InlineData("|one two", "wR<C-w>X<Esc>", "|Xne two")]
    [InlineData("|one two", "wR<C-u>X<Esc>", "|Xne two")]
    [InlineData("|one two", "wRab<C-w><C-w>X<Esc>", "|Xne two")]
    [InlineData("|one two", "ia<C-r><Esc>X<Esc>", "a|Xone two")]
    [InlineData("|one two", "ia<C-r><C-r>zX<Esc>", "a|Xone two")]
    [InlineData("|  one\n  two", "yjo<C-r><C-o>\"X<Esc>", "  one\n  one\n  two\n|X  \n  two")]
    [InlineData("|  one\n  two", "yjo<C-r><C-r>\"X<Esc>", "  one\n    one\n      two\n      |X\n  two")]
    [InlineData("|one\ntwo", "yyA<C-r><C-o>\"X<Esc>", "one\n|Xone\ntwo")]
    [InlineData("|one\ntwo", "yyww<Esc>i<C-r><C-o>\"X<Esc>", "one\none\n|Xtwo")]
    [InlineData("|one\ntwo", "yyR<C-r>\"X<Esc>", "one\n|X\ntwo")]
    [InlineData("|one two six", "ywwi<C-o>PX<Esc>", "one one |Xtwo six")]
    [InlineData("|one two six", "ywwi<C-o>pX<Esc>", "one tone |Xwo six")]
    [InlineData("|one two\nsix", "yyi<C-o>pX<Esc>", "one two\n|Xone two\nsix")]
    [InlineData("|one two\nsix", "vjyi<C-o>pX<Esc>", "o|Xone two\nsne two\nsix")]
    [InlineData("|one two\nsix", "vjyi<C-o>PX<Esc>", "|Xone two\nsone two\nsix")]
    [InlineData("|one two\nsix", "$i<C-o>~X<Esc>", "one twO|X\nsix")]
    [InlineData("|one two\nsix", "i<C-o>rZX<Esc>", "|XZne two\nsix")]
    [InlineData("|one two\nsix", "A<C-o>rZX<Esc>", "one twZ|X\nsix")]
    [InlineData("|one two\nsix", "A<C-o>wX<Esc>", "one two\n|Xsix")]
    [InlineData("|one two\nsix", "A<C-o>eX<Esc>", "one two\nsi|Xx")]
    [InlineData("|one two\nsix", "i<C-o>eX<Esc>", "on|Xe two\nsix")]
    [InlineData("|one two\nsix", "A<C-o>gUbX<Esc>", "one |XTWo\nsix")]
    [InlineData("|one two\nsix", "i<C-o>gUwX<Esc>", "|XONE two\nsix")]
    [InlineData("|one two\nsix", "A<C-o>db X<Esc>", "one o |X\nsix")]
    [InlineData("|one two\nsix", "3i<C-o>2xX<Esc>", "|Xe two\nsix")]
    [InlineData("|one two\nsix", "i<C-o>v$dX<Esc>", "|Xsix")]
    [InlineData("|one two\nsix", "i<C-o>ma<Esc>x`aY<Esc>", "|ne two\nsix")]
    [InlineData("|one two\nsix", "A<C-e>X<Esc>", "one two|X\nsix")]
    [InlineData("|one two\nsix", "i<C-e><C-e>X<Esc>", "si|Xone two\nsix")]
    [InlineData("one two\n|six", "i<C-y><C-y>X<Esc>", "one two\non|Xsix")]
    [InlineData("|one two\nsix", "i<C-y><C-y>X<Esc>", "|Xone two\nsix")]
    [InlineData("|one ab\ntwo ac", "$<C-v>jAx<C-w>y<Esc>", "one a|by\ntwo acy")]
    [InlineData("|one ab\ntwo ac", "<C-v>jIxx<C-w>y<Esc>", "|yone ab\nytwo ac")]
    [InlineData("one two x|", "aab<Left><Left><Left>cd<C-w>X<Esc>", "one two |Xxab")]
    [InlineData("one two x|", "aab<Left>cd<C-w>X<Esc>", "one two x|Xb")]
    [InlineData("one two x|", "aab<Left>cd<C-u>X<Esc>", "one two x|Xb")]
    [InlineData("one two|", "Aab<CR>cd<C-u><C-u><C-w>X<Esc>", "one two|X")]
    [InlineData("one two|", "Aab<CR>cd<C-w><C-w><C-w><C-w>X<Esc>", "one |X")]
    [InlineData("one   two  |", "A  <C-w><C-w>X<Esc>", "one   |X")]
    [InlineData("one ..two...|", "A<C-w><C-w><C-w>X<Esc>", "one |X")]
    [InlineData("one 漢字かな|", "A<C-w><C-w>X<Esc>", "one |X")]
    [InlineData("one\n|", "i<C-u><C-u>X<Esc>", "|X")]
    [InlineData("|six\none two", "A<C-o>jX<Esc>", "six\none|X two")]
    [InlineData("|six\none two", "Aa<C-o>jX<Esc>", "sixa\none |Xtwo")]
    [InlineData("|six\none two", "ia<C-o>jX<Esc>", "asix\no|Xne two")]
    [InlineData("|six\none two", "Aa<C-o>vjd<Esc>", "si|xwo")]
    [InlineData("|one two\n\nsix", "Aa<C-o>jX<C-o>jY<Esc>", "one twoa\nX\ns|Yix")]
    [InlineData("|six\none two\nab", "A<C-o>kX<Esc>", "six|X\none two\nab")]
    [InlineData("one two\n|six\nab", "A<C-o>kX<Esc>", "one|X two\nsix\nab")]
    [InlineData("one two\n|six\nab", "A<C-o><C-o>X<Esc>", "one two\nsix|X\nab")]
    [InlineData("|a bc de", "A<C-o>cwq<Esc>ab<Esc>", "a bc dq|b")]
    [InlineData("|a bc de", "ixy<C-o>cwq<Esc>ab<Esc>", "xyq|b bc de")]
    [InlineData("|a bc de", "Axy<C-o>oq<Esc>x", "a bc dexy\n|")]
    [InlineData("|a bc de", "Axy<C-o>sq<Esc>ab<Esc>", "a bc dexq|b")]
    public void TypingKeys(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Ctrl-N and Ctrl-P complete words from those in the text, in Vim's order.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor after.</param>
    */
    [Theory]
    [InlineData("foo four\nfive |fo", "A<C-n>X<Esc>", "foo four\nfive foo|X")]
    [InlineData("foo four\nfive |fo", "A<C-p>X<Esc>", "foo four\nfive four|X")]
    [InlineData("foo four\nfive |fo", "A<C-n><C-n>X<Esc>", "foo four\nfive four|X")]
    [InlineData("foo four\nfive |fo", "A<C-p><C-p>X<Esc>", "foo four\nfive foo|X")]
    [InlineData("foo four\nfive |fo", "A<C-n><C-n><C-n>X<Esc>", "foo four\nfive fo|X")]
    [InlineData("foo four\nfive |fo", "A<C-p><C-p><C-p>X<Esc>", "foo four\nfive fo|X")]
    [InlineData("foo four\nfive |fo", "A<C-p><C-n>X<Esc>", "foo four\nfive fo|X")]
    [InlineData("foo four\n|fo\nfork foo fond", "A<C-n>X<Esc>", "foo four\nfork|X\nfork foo fond")]
    [InlineData("foo four\n|fo\nfork foo fond", "A<C-n><C-n>X<Esc>", "foo four\nfoo|X\nfork foo fond")]
    [InlineData("foo four\n|fo\nfork foo fond", "A<C-n><C-n><C-n>X<Esc>", "foo four\nfond|X\nfork foo fond")]
    [InlineData("foo four\n|fo\nfork foo fond", "A<C-p>X<Esc>", "foo four\nfour|X\nfork foo fond")]
    [InlineData("foo four\n|fo\nfork foo fond", "A<C-p><C-p>X<Esc>", "foo four\nfoo|X\nfork foo fond")]
    [InlineData("foo four\n|fo\nfork foo fond", "A<C-p><C-p><C-p>X<Esc>", "foo four\nfond|X\nfork foo fond")]
    [InlineData("foo four\n|\nfork", "i<C-n>X<Esc>", "foo four\nfork|X\nfork")]
    [InlineData("foo four\n|\nfork", "i<C-p>X<Esc>", "foo four\nfour|X\nfork")]
    [InlineData("foo four\nzz|", "A<C-n>X<Esc>", "foo four\nzz|X")]
    [InlineData("foo four\nfo|", "A<C-n><Esc>o<C-r>.<Esc>", "foo four\nfoo\n|o")]
    [InlineData("foo four\nfo|", "A <C-p>X<Esc>", "foo four\nfo fo|X")]
    [InlineData("foo four\nfo|", "Ab.fo<C-p><Esc>", "foo four\nfob.fo|b")]
    [InlineData("foo four\nx|", "ofo<C-p>X<Esc>.", "foo four\nx\nfourX\nfour|X")]
    [InlineData("foo four\nx|", "ofo<C-p><C-w>X<Esc>.", "foo four\nx\nX\n|X")]
    [InlineData("foo four\nx|", "ofo<C-p><BS>X<Esc>", "foo four\nx\nfou|X")]
    [InlineData("foo four\nx|", "ofo<C-p><C-e>X<Esc>", "foo four\nx\nfo|X")]
    [InlineData("foo four\nx|", "ofo<C-p><C-y>X<Esc>", "foo four\nx\nfour|X")]
    [InlineData("foo four\nfo|ur", "i<C-p>X<Esc>", "foo four\nfour|Xur")]
    [InlineData("foo four\nfo|xx", "i<C-p>X<Esc>", "foo four\nfour|Xxx")]
    [InlineData("Foo four\nfo|", "A<C-p><C-p>X<Esc>", "Foo four\nfo|X")]
    [InlineData("foo four\nx|", "ofo<C-p><CR>X<Esc>", "foo four\nx\nfour\n|X")]
    [InlineData("foo four\nx|", "o2o<C-p>X<Esc>", "foo four\nx\n2o|X")]
    [InlineData("foo-bar four\nx|", "ofoo<C-p>X<Esc>", "foo-bar four\nx\nfoo|X")]
    [InlineData("foo four\nx|", "ofo<C-p><C-n><C-n>X<Esc>", "foo four\nx\nfoo|X")]
    [InlineData("foo four\nx|", "ofo<C-p><Esc>u", "foo four\n|x")]
    [InlineData("foo four\nx|", "2ofo<C-p>-<Esc>", "foo four\nx\nfour-\nfour|-")]
    [InlineData("foo four\nfive |fo", "A<C-n><Esc>.", "foo four\nfive foo|o")]
    [InlineData("a ab b\n|", "i<C-p><C-p>X<Esc>", "a ab b\n|X")]
    [InlineData("a ab b\nx.|", "i<C-p><C-p>X<Esc>", "a ab b\nx|X.")]
    [InlineData("ab abc\n|xyz", "Rab<C-p><Esc>", "ab abc\nab|c")]
    [InlineData("ab abcd\n|xyz", "Rab<C-p><C-p>q<Esc>", "ab abcd\nab|q")]
    [InlineData("ab abcd\n|xyz", "Rab<C-p><BS><BS><BS><Esc>", "ab abcd\n|ayz")]
    [InlineData("one two\nx|", "oon<C-p> tw<C-p>.<Esc>0x.", "one two\nx\n|e two.")]
    [InlineData("one two\nx|", "oon<C-p><C-u>q<Esc>", "one two\nx\n|q")]
    [InlineData("one-two\nx|", "oon<C-p><C-w>q<Esc>", "one-two\nx\n|q")]
    [InlineData("one two\nx|", "2oon<C-p>,<Esc>", "one two\nx\none,\none|,")]
    [InlineData("foxx four\nfo|xx", "i<C-p><C-p><C-p>X<Esc>", "foxx four\nfo|Xxx")]
    [InlineData("four\nfo|xx", "i<C-p><C-p>X<Esc>", "four\nfo|Xxx")]
    [InlineData("four\nfo|xx four", "i<C-n><C-n>X<Esc>", "four\nfo|Xxx four")]
    [InlineData("one\n|two", "i<C-n>X<Esc>", "one\ntwo|Xtwo")]
    [InlineData("one\n|two", "i<C-p><C-p>X<Esc>", "one\ntwo|Xtwo")]
    [InlineData("one\n|two", "I<C-n><C-n>X<Esc>", "one\none|Xtwo")]
    [InlineData("four\nfo|nd", "R<C-n>X<Esc>", "four\nfond|X")]
    [InlineData("four\nfo|nd", "R<C-n><C-n>X<Esc>", "four\nfour|X")]
    [InlineData("four\nfo|nd", "R<C-p>X<Esc>", "four\nfour|X")]
    [InlineData("four\nfo|nd", "i<C-n>X<Esc>", "four\nfour|Xnd")]
    [InlineData("four\nfo|nd foo", "R<C-n>X<Esc>", "four\nfond|Xfoo")]
    [InlineData("four\nfo|nd foo", "i<C-n>X<Esc>", "four\nfoo|Xnd foo")]
    [InlineData("two\none tw|o", "R<C-p>X<Esc>", "two\none two|X")]
    [InlineData("xx\none tw|o", "i<C-p>X<Esc>", "xx\none tw|Xo")]
    [InlineData("xx\none tw|o", "i<C-n>X<Esc>", "xx\none tw|Xo")]
    [InlineData("one tw|o\ntwx", "i<C-n>X<Esc>", "one twx|Xo\ntwx")]
    [InlineData("one tw|o\ntwx", "i<C-n><C-n>X<Esc>", "one tw|Xo\ntwx")]
    [InlineData("one tw|o\ntwx", "i<C-p>X<Esc>", "one twx|Xo\ntwx")]
    [InlineData("one tw|o\ntwx", "i<C-p><C-p>X<Esc>", "one tw|Xo\ntwx")]
    public void WordCompletion(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /** <summary>The command line, as far as the text shows it: the cursor and the mode after it, and its registers.</summary> */
    [Theory]
    [InlineData("one |two", ":zz<CR>x", "one |wo")]
    [InlineData("|abc", ":<CR>x", "|bc")]
    [InlineData("|abc", ": :<CR>x", "|bc")]
    [InlineData("|abc", ":zz<C-u><CR>x", "|bc")]
    [InlineData("o|ne two", "vl:zz<CR>x", "o|e two")]
    [InlineData("o|ne two\nthree", "vj:zz<CR>x", "o|e two\nthree")]
    [InlineData("o|ne two\nthree", "Vj:zz<CR>x", "|ne two\nthree")]
    [InlineData("o|ne two\nthree", "V:zz<CR>x", "|ne two\nthree")]
    [InlineData("one two\nth|ree", "Vk:zz<CR>x", "on| two\nthree")]
    [InlineData("one two\nth|ree", "vk:zz<CR>x", "on| two\nthree")]
    [InlineData("one| two\nthree", "<C-v>jh:zz<CR>x", "on| two\nthree")]
    [InlineData("one two\nth|ree", "<C-v>kl:zz<CR>x", "on| two\nthree")]
    [InlineData("one two\nth|ree", "<C-v>khh:zz<CR>x", "|ne two\nthree")]
    [InlineData("o|ne two\nthree", "v$:zz<CR>jx", "one two\nt|ree")]
    [InlineData("|abcdef", "3:<C-u>zz<CR>x", "|bcdef")]
    [InlineData("|abc", ":zz<CR>\":p", "az|zbc")]
    [InlineData("|abc", ":zz<CR>@:\":p", "az|zbc")]
    [InlineData("|abc", "i<C-o>:zz<CR>x<Esc>", "|xabc")]
    [InlineData("|one two", "yw:<C-r>\"<C-b>zz<CR>\":p", "ozzone| ne two")]
    [InlineData("|abc", ":zz<CR>i<C-r>:<Esc>", "z|zabc")]
    public void CommandLine(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /** <summary>The lines of the command line: numbers, marks, and patterns, one after another, and what a selection or a count starts it with.</summary> */
    [Theory]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":2<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":99<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":0<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":$<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":%<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":+2<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":+<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":++<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":+ +<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":2+3-1<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":.3<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3 1<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/a/<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/a<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/b/+1<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/b//a/<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3;+1<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3,+1<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":5,2<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":2,3,4<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":,3<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3,<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":-1<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":$+1<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/zz/<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":'a<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/b/<CR>nx", "1a\n  |2\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":4<CR>``x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":4<CR>''x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3|zz<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3|5<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3|<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/3\\|5/<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/3\\|5/|+1<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":\"note<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3\"note<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3;/a/<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":0;/a/<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":0/a/<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/a/;/b/<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", "i<C-o>:3<CR>x<Esc>", "1a\n  2b\n|x3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/b/<CR>:$<CR>:\\/<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":3<CR>@:x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", "Vj:<C-u>5<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", "Vj:<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", "3:<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", "1:<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("|1a\n  2b\n3c\n4d\n5a\n6b", ":/b<CR>N``x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":?a?<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":?a<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":-<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":-2<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":?b?-1<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":,2<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":/a/<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":/d/<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":?d?<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "ma:1<CR>:'a<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "ma:1<CR>:'a+1<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "ma:1<CR>:'a,'a-1<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vk<Esc>:1<CR>:'><CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vk<Esc>:'<lt><CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vk<Esc>:*<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vk:<C-u>1<CR>:'<lt><CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "2|:1<CR>:`a<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":6<CR>''x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":6<CR><C-o>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":4<CR>G''x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vjj:<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vk:<CR>x", "1a\n  2b\n|c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "vj:<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:+1<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":zz|6<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":'a|6<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":'azz|6<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":-9<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":-4<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":-3,9<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "99:<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "2:<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "qa:'b<CR>xq", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":/zz/|2<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":3||5<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":3 | 5<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":\\&<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":'<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":%+1<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":3,%<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":3%<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":2,<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":.<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":;+1<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":/6/;?1?+1<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":/<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "://<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":99-94<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":9999999999<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "i<C-o>:2<CR>x<Esc>", "1a\n  |x2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "i<C-o>:zz<CR>x<Esc>", "1a\n  2b\n3c\n|x4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "R<C-o>:2<CR>x<Esc>", "1a\n  |xb\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "A<C-o>:2<CR>x<Esc>", "1a\n  |x2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "$:2<CR>jx", "1a\n  2b\n|3\n4d\n5a\n6b")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", "?b<CR>:/a/<CR>nx", "a b\nb a\nc| \nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", "/a/e<CR>:/b/<CR>nx", "a b\nb a\nc a\nb | a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", "/b/+1<CR>gg:/a/<CR>nx", "a b\nb| \nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", ":?a?<CR>nx", "| b\nb a\nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", ":?a?<CR>Nx", "a b\nb| \nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", ":/a/;?b?<CR>nx", "a| \nb a\nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", "/a<CR>:\\?<CR>x", "a b\n| a\nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", "/a<CR>gg://<CR>x", "a b\n| a\nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", "/a<CR>gg:/<CR>x", "a b\n| a\nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", ":/zz/<CR>/<CR>x", "a b\nb a\n| a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", "/a<CR>:/zz/<CR>gg0nx", "| b\nb a\nc a\nb b a\na a")]
    [InlineData("a b\nb a\n|c a\nb b a\na a", ":/b/<CR>/<Up><CR>x", "a b\nb a\nc a\nb | a\na a")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj<Esc>gg:'<lt>,'><CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj<Esc>:'<lt>,'><CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj<Esc>gg:4,5<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj<Esc>gg:'<lt>,'>|<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:|2<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:;+1<CR>x", "1a\n  2b\n3c\n4d\n5a\n|b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:<C-u>'<lt>,'><CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj<Esc>gg: '<lt>,'><CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj<Esc>gg:'<lt>,'> <CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "v:<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:<Esc>:<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "llvj:<CR>x", "1a\n  2b\n3c\n|4\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj<Esc>gg:<C-u>*<CR>x", "1a\n  2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:<CR>@:x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "Vj:<CR>gv:<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":2,3:4<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":2 :4<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":|2<CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":|zz|2<CR>x", "1a\n  2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":2<CR>:3<CR>:<Up><Up><CR>x", "1a\n  |b\n3c\n4d\n5a\n6b")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:5<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:5|<CR>''x", "a b\n  b c\n| a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:/b/<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:/b/<CR><C-o>x", "a b\n  b c\nc a\n| b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:/zz/<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:/b/|zz<CR>''x", "a b\n  b c\n| a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:?b?<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:/b/<CR>:?b?<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "jj:/b/,5<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "G:\\/<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/b<CR>gg:\\/<CR>''x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/b<CR>gg:\\?<CR>nx", "a| \n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":2:4<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":2:+1<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":2 +1<CR>x", "a b\n  b c\n| a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":2: :5<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":3,4:'x<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":4,2|<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":4,2|5<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":9|<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":0|<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":2|<CR>x", "a b\n  | c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "ll:2|<CR>x", "a b\n  | c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/+2<CR>nx", "a b\n  b c\n| a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/ +2<CR>nx", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/+9<CR>x", "a b\n  b c\nc a\nd b\na\n| d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/+9-1<CR>x", "a b\n  b c\nc a\nd b\n|\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":?a?-9+1<CR>x", "a b\n  | c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/-9|<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/a/+1<CR>gg:/<CR>x", "a b\n  b c\nc a\n| b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/a/+1<CR>gg://<CR>x", "a b\n  b c\n| a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/a/+1<CR>gg:\\/<CR>x", "a b\n  b c\n| a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/a/+1<CR>gg:\\/<CR>nx", "a b\n  b c\nc a\n| b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/b/e<CR>gg:/<CR>nx", "a b\n  b c\nc a\nd| \na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", "/b/+1<CR>gg:/a/<CR>nx", "a b\n  b c\nc| \nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/e<CR>nx", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a//b/+1<CR>nx", "a b\n  b c\nc a\nd b\na\n| d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/1<CR>nx", "a b\n  b c\nc a\nd b\na\n| d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/a/--<CR>nx", "a b\n| b c\nc a\nd b\na\nb d")]
    [InlineData("|a b\n  b c\nc a\nd b\na\nb d", ":/zz/+1<CR>/<CR>x", "| b\n  b c\nc a\nd b\na\nb d")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":2;'a<CR>x", "1a\n| 2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", "$:5;/zz/<CR>x", "1a\n  2b\n3c\n4d\n|5\n6b")]
    [InlineData("1a\n  2b\n3c\n|4d\n5a\n6b", ":0;'a<CR>x", "|a\n  2b\n3c\n4d\n5a\n6b")]
    public void CommandLineLines(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /** <summary>The commands for lines, :s, and :g, and the cursor, marks, and registers after them.</summary> */
    [Theory]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":d<CR>x", "1a\n    2b\n3c\n|a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2d<CR>x", "1a\n|c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":$d<CR>x", "1a\n    2b\n3c\n4d\n|a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":%d<CR>ia<Esc>", "|a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3d<CR>p", "1a\n4d\n    |2b\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3d a<CR>\"ap", "1a\n4d\n    |2b\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":d a 2<CR>\"ap", "1a\n    2b\n3c\n6b\n|4d\n5a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2d<CR>u", "1a\n    |2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", "G:2d<CR>u", "1a\n    |2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3d<CR>ux", "1a\n    |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2d<CR>''x", "1a\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3y<CR>p", "1a\n    2b\n3c\n4d\n    |2b\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3y<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2y A<CR>:3y A<CR>\"ap", "1a\n    2b\n3c\n4d\n    |2b\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":y 2<CR>P", "1a\n    2b\n3c\n|4d\n5a\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2y<CR>\"0p", "1a\n    2b\n3c\n4d\n    |2b\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2d<CR>\"1p", "1a\n3c\n    |2b\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m0<CR>x", "|d\n1a\n    2b\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m$<CR>x", "1a\n    2b\n3c\n5a\n6b\n|d")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m 1<CR>x", "1a\n|d\n    2b\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3m$<CR>x", "1a\n4d\n5a\n6b\n    2b\n|c")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3m0<CR>x", "    2b\n|c\n1a\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m.<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m-<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m+<CR>x", "1a\n    2b\n3c\n5a\n|d\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m-2<CR>x", "1a\n    2b\n|d\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m+1<CR>x", "1a\n    2b\n3c\n5a\n|d\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,4m3<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,4m5<CR>x", "1a\n5a\n    2b\n3c\n|d\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,4m4<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,4m1<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m99<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":m/6/<CR>x", "1a\n    2b\n3c\n5a\n6b\n|d")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":t.<CR>x", "1a\n    2b\n3c\n4d\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":t0<CR>x", "|d\n1a\n    2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":t$<CR>x", "1a\n    2b\n3c\n4d\n5a\n6b\n|d")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3t.<CR>x", "1a\n    2b\n3c\n4d\n    2b\n|c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3co0<CR>x", "    2b\n|c\n1a\n    2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":t.<CR>u", "1a\n    2b\n3c\n|4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":t.<CR>p", "1a\n    2b\n3c\n4d\n|4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,5t3<CR>x", "1a\n    2b\n3c\n    2b\n3c\n4d\n|a\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":><CR>x", "1a\n    2b\n3c\n    |d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":>><CR>x", "1a\n    2b\n3c\n        |d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":> 2<CR>x", "1a\n    2b\n3c\n    4d\n    |a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3><CR>x", "1a\n        2b\n    |c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3>><CR>x", "1a\n            2b\n        |c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":<lt><CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2<lt><CR>x", "1a\n|b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3<lt><CR>x", "1a\n2b\n|c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":3><CR>u", "1a\n    2b\n|3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":3>|2<CR>x", "1a\n    |b\n    3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":d|d<CR>", "1a\n    2b\n3c\n|6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":d<CR>:u<CR>", "1a\n    2b\n3c\n|4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":d<CR>:u<CR>:red<CR>", "1a\n    2b\n3c\n|5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":d<CR>dd:u<CR>", "1a\n    2b\n3c\n|5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":d<CR>dd:u|u<CR>", "1a\n    2b\n3c\n|4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", "x:d<CR>.", "1a\n    2b\n3c\n|a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,3>|d<CR>", "1a\n        2b\n|4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", "ma:m0<CR>'ax", "|d\n1a\n    2b\n3c\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/d<CR>x", "    2b\n3c\n4d\n|b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":v/a/d<CR>x", "1a\n|a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g!/a/d<CR>x", "1a\n|a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/m0<CR>x", "|a\n1a\n    2b\n3c\n4d\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/t.<CR>x", "1a\n1a\n    2b\n3c\n4d\n5a\n|a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/./m0<CR>x", "|b\n5a\n4d\n3c\n    2b\n1a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/s/a/X/<CR>x", "1X\n    2b\n3c\n4d\n|X\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/d<CR>u", "|1a\n    2b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/><CR>x", "    1a\n    2b\n3c\n4d\n    |a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/zz/d<CR>x", "1a\n    2b\n3c\n|d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":2,4g/./d<CR>x", "1a\n|a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/d<CR>``x", "    2b\n3c\n|d\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/+1d<CR>x", "1a\n3c\n4d\n|a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/d|d<CR>x", "3c\n|d")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/2<CR>x", "1a\n    |b\n3c\n4d\n5a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g#a#d<CR>x", "    2b\n3c\n4d\n|b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", "/b<CR>:g//d<CR>x", "1a\n3c\n4d\n|a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a<CR>x", "1a\n    2b\n3c\n4d\n|a\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/b/y A<CR>\"ap", "1a\n    2b\n3c\n4d\n5a\n6b\n    |2b\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/d<CR>nx", "    2b\n3c\n4d\n|b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/d<CR>p", "    2b\n3c\n4d\n6b\n|5a")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/s/$/X/|s/^/Y/<CR>x", "Y1aX\n    2b\n3c\n4d\n|5aX\n6b")]
    [InlineData("1a\n    2b\n3c\n|4d\n5a\n6b", ":g/a/g/b/d<CR>x", "1a\n    2b\n3c\n4d\n|a\n6b")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>x", "foo bar foo\n  foo\n| X foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/g<CR>x", "foo bar foo\n  foo\n| X X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/<CR>x", "X bar foo\n  X\na X foo b\nbar\n|")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/g<CR>x", "X bar X\n  X\na X X b\nbar\n|")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/g<CR>u", "|foo bar foo\n  foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/|s/foo/Y/<CR>x", "foo bar foo\n  foo\n| X Y b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/zz/X/<CR>x", "foo bar foo\n  foo\n| foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/zz/X/e<CR>x", "foo bar foo\n  foo\n| foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/o/&&/<CR>x", "foo bar foo\n  foo\n| fooo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/o/\\&/<CR>x", "foo bar foo\n  foo\n| f&o foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/\\(f\\)\\(o\\)/\\2\\1/<CR>x", "foo bar foo\n  foo\n| ofo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/o/\\0-/<CR>x", "foo bar foo\n  foo\n| fo-o foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/ /\\r/<CR>x", "foo bar foo\n  foo\na\n|oo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/ /\\r/g<CR>x", "foo bar foo\n  foo\na\nfoo\nfoo\n|\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/ /\\t/<CR>x", "foo bar foo\n  foo\n|\tfoo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/\\u&/<CR>x", "foo bar foo\n  foo\n| Foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/\\U&x/<CR>x", "foo bar foo\n  foo\n| FOOX foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/\\U&\\Ex/<CR>x", "foo bar foo\n  foo\n| FOOx foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/\\ux\\U&\\ey/<CR>x", "foo bar foo\n  foo\n| XFOOy foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/\\LAB\\u&/<CR>x", "foo bar foo\n  foo\n| abFoo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/x*/-/g<CR>x", "foo bar foo\n  foo\n|a- -f-o-o- -f-o-o- -b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/o*/-/g<CR>x", "foo bar foo\n  foo\n|a- -f- -f- -b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/$/!/<CR>x", "foo bar foo\n  foo\n| foo foo b!\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/^/!/g<CR>x", "foo bar foo\n  foo\n|a foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/$/!/g<CR>x", "foo bar foo\n  foo\n| foo foo b!\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/\\n/+/<CR>x", "foo bar foo\n  foo\n| foo foo b+bar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/\\n/+/<CR>x", "|oo bar foo+  foo+a foo foo b+bar+foo+")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/\\n//<CR>x", "foo bar foo  fooa foo foo bbar|oo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>:s<CR>x", "foo bar foo\n  foo\n| X X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>:&<CR>x", "foo bar foo\n  foo\n| X X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>:&&<CR>x", "foo bar foo\n  foo\n| X X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/o/X/g<CR>:2&&<CR>x", "foo bar foo\n  |XX\na fXX fXX b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>1G&x", "| bar foo\n  foo\na X foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/o/X/g<CR>1G&x", "|Xo bar foo\n  foo\na fXX fXX b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/o/X/<CR>1Gg&x", "fXo bar foo\n  fXo\na fXX foo b\nbar\n|Xo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>/foo<CR>x", "foo bar foo\n  foo\na X |oo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>nx", "foo bar foo\n  foo\na X |oo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", "/bar<CR>gg:s//Y/<CR>x", "|oo Y foo\n  foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>:s/b/~~/<CR>x", "foo bar foo\n  foo\n| X foo XX\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/ 2<CR>x", "foo bar foo\n  foo\n| X foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/g 3<CR>x", "foo bar foo\n  foo\na X X b\nbar\n|")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":1,2s/foo/X/g3<CR>x", "foo bar foo\n  X\n| X X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/FOO/X/i<CR>x", "foo bar foo\n  foo\n| X foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/FOO/X/I<CR>x", "foo bar foo\n  foo\n| foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/n<CR>x", "foo bar foo\n  foo\n| foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s#foo#a/b#<CR>x", "foo bar foo\n  foo\n| a/b foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/a|b/<CR>x", "foo bar foo\n  foo\n| a|b foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo\\|b/Z/g<CR>x", "foo bar foo\n  foo\n| Z Z Z\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X<CR>x", "foo bar foo\n  foo\n| X foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo<CR>x", "foo bar foo\n  foo\n|  foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/<CR>x", "foo bar foo\n  foo\n|  foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo//g<CR>x", "foo bar foo\n  foo\n|   b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/a\\/b/<CR>x", "foo bar foo\n  foo\n| a/b foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/c<CR>yx", "foo bar foo\n  foo\n| X foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/gc<CR>ynx", "foo bar foo\n  foo\na X |oo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/gc<CR>nyx", "foo bar foo\n  foo\n| foo X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/gc<CR>ax", "X bar X\n  X\na X X b\nbar\n|")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/gc<CR>nax", "foo bar X\n  X\na X X b\nbar\n|")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/gc<CR>nyqx", "foo bar X\n  |oo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/gc<CR>ylx", "| bar X\n  foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/gc<CR>y<Esc>x", "X bar |oo\n  foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/gc<CR>yyqu", "|foo bar foo\n  foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/gc<CR>ax:u<CR>", "X bar X\n  X\na X X b\nbar\n|X")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/c|1<CR>yx", "|oo bar foo\n  foo\na X foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", "Vj:s/a/X/<CR>x", "foo bar foo\n  foo\nX foo foo b\n|Xr\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>u", "foo bar foo\n  foo\n|a foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", "G:%s/foo/X/<CR>u", "|foo bar foo\n  foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", "G:%s/foo/X/<CR>``x", "X bar foo\n  X\n| X foo b\nbar\nX")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo\\zs /_/<CR>x", "foo bar foo\n  foo\n| foo_foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/\\<lt>f/X/g<CR>x", "foo bar foo\n  foo\n| Xoo Xoo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/g|s/X/Y/<CR>x", "foo bar foo\n  foo\n| Y X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>:3s<CR>x", "foo bar foo\n  foo\n| X X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/foo/X/<CR>:sg<CR>x", "foo bar foo\n  foo\n| X X b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/foo/X/|noh<CR>nx", "X bar |oo\n  X\na X foo b\nbar\nX")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/a foo/\\r&\\r/<CR>x", "foo bar foo\n  foo\n\na foo\n |oo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/\\s\\+/ /g<CR>x", "foo bar foo\n  foo\n| foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":s/f\\(o\\)\\?/(\\1)/<CR>x", "foo bar foo\n  foo\n| (o)o foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":%s/^\\n//<CR>x", "foo bar foo\n  foo\n| foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":g/foo/s//Y/g<CR>x", "Y bar Y\n  Y\na Y Y b\nbar\n|")]
    [InlineData("foo bar foo\n  foo\n|a foo foo b\nbar\nfoo", ":g/foo/s/$/!/<CR>u", "|foo bar foo\n  foo\na foo foo b\nbar\nfoo")]
    [InlineData("a b\n    b |c\nc a\nd b", ":s/b/X/n<CR>x", "a b\n    | c\nc a\nd b")]
    [InlineData("a b\n    b |c\nc a\nd b", ":s/b/X/n<CR>``x", "a b\n    b| \nc a\nd b")]
    [InlineData("a b\n    b |c\nc a\nd b", ":s/zz/X/<CR>x", "a b\n    b| \nc a\nd b")]
    [InlineData("a b\n    b |c\nc a\nd b", ":%s/c/X/<CR>1G&x", "| b\n    b X\nX a\nd b")]
    [InlineData("a b\n    b |c\nc a\nd b", ":s/b/X/<CR>gg3&x", "| X\n    X c\nc a\nd b")]
    [InlineData("a b\n    b |c\nc a\nd b", ":s/b/X/g<CR>/a<CR>g&x", "X b\n    X c\n| X\nd b")]
    [InlineData("a b\n    b |c\nc a\nd b", ":s/b/X/<CR>:1<CR>:\\&<CR>x", "a b\n    X c\nc a\n| b")]
    [InlineData("a b\n    b |c\nc a\nd b", "qa:s/b/X/c<CR>yq:4<CR>@ax", "a b\n    X c\nc a\n| X")]
    [InlineData("a b\n    b |c\nc a\nd b", ":g/b/s/b/X/c<CR>yny:1<CR>x", "| X\n    b c\nc a\nd X")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":v/foo/.,.+1s,\\nb,[&],e<CR>x", "ab ab[\nb]\n    aab b\n[\nb]a\n|bab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":g!/foo/.,.+1s/b\\n/[&]/g<CR>x", "ab a[b\n][b\n]    aab b\n\nba\naba[b\n|")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":g!/foo/-d|d<CR>p", "\n|abab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", "ma:m0<CR>'ax", "| a\na b\n    b c\nd b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", "ma:3,4m$<CR>`ax", "a b\n    b c\na\nb d\nc| \nd b")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", "mxgg:d a<CR>``x", "    b c\nc| \nd b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":.,$d<CR>``x", "| b\n    b c")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":2d|$<CR>``x", "a b\nc| \nd b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":2,3y b<CR>G\"bpx", "a b\n    b c\nc a\nd b\na\nb d\n    | c\nc a")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":2d _<CR>Px", "a b\n| a\nd b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":2,3d \"x<CR>x", "a b\n| b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", "Vjj:<lt>|'<lt>,'>>><CR>x", "a b\n    b c\n        c a\n        d b\n       | \nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", "3:d<CR>x", "a b\n    b c\n| d")]
    public void CommandLineEditing(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /** <summary>Random ones of these commands, which were compared with Vim to find where they differ. The first one gives &amp; and ~ something to repeat.</summary> */
    [Theory]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>?a<CR>:.,.+1co+<CR>''x", "foo bar foo\n    foo\nfoo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:s++\\0,+g|s/ *$/\\u\\1\\L&/I<CR>x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:.-1,.d|s#\\s\\+#\\2-\\1#g<CR>x", "aXbX\n\naa  bb\n|b")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>mxgg:co 4<CR>x", "foo bar foo\n    foo\na foo foo b\nbar\n|oo bar foo\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>G:1,3><CR>x", "    ab ab\n    b\n        |ab b\n\nba\nabab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>/b<CR>:2,4m+|s/a\\|$/&&/g<CR>x", "foo bar foo\n    foo\na foo foo b\n|aar\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>G:y A|+<CR>x", "ab ab\nb\n    aab b\n\nba\n|bab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:>>|+<CR>x", "foo bar foo\n    foo\n        a foo foo b\n|ar\nfoo")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>/b<CR>:.-1,.m+<CR>x", "foo bar foo\nbar\n    foo\n| foo foo b\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:3,5y|.,$s,^a,~Y,g<CR>x", "QYb ab\nb\n    aab b\n\nba\n|Ybab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>mxgg:g!/foo/d<CR>:s<CR>x", "|")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>/b<CR>:.-1,.s/x*/\\r/<CR>iZ<Esc>", "foo bar foo\n\n    foo\n\n|Za foo foo b\nbar\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>?a<CR>:3,5s/^a/\\rX\\r/g<CR>x", "ab ab\nb\n    aab b\n\nba\nab|b")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>G:.,$s/\\n    /\\r/<CR>x", "foo bar foo\n    foo\na foo foo b\nbar\n|oo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>/b<CR>:2,$y<CR>x", "a b\n    b c\nc a\nd| \na\nb d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>mxgg:1,3y|&g<CR>\"ap", "|foo bar foo\n    foo\na foo foo b\nbar\nfoo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:%s/[ab]/\\u\\1\\L&/ 2<CR>:s<CR>x", "a b\n    b c\nc a\nd b\na\n| d")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>mxgg:2,$co1<CR>x", "aXbX\n\naa  bb\n    a.b.\nxx\n|b\n\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>?a<CR>:m 4<CR>''x", "aXbX\n\naa  bb\n    a.b.\n|x\nab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>mxgg:2,4g/b/m$<CR>x", "a b\nc a\na\nb d\n    b c\n| b")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:1,3~<CR>x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:.,.+1t2|s,o*,[&],<CR>``x", "|XbX\n\nxx\n[]ab\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:2,4s g<CR>''x", "|oo bar foo\n    foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>mxgg:.,.+1co.+1|+<CR>''x", "foo bar foo\n    foo\nfoo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>yyj:.d<CR>``x", "|XbX\n\naa  bb\n    a.b.\nxx")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>G:3,5m$|+<CR>iZ<Esc>", "a b\n    b c\nb d\nc a\nd b\n|Za")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>G:.-1,.<lt><CR>''x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:.,.+1s/ab/~/e<CR>x", "| ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>/b<CR>:.,$y2|+<CR>''x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>?a<CR>:1,3y<CR>p", "foo bar foo\n|foo bar foo\n    foo\na foo foo b\n    foo\na foo foo b\nbar\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>/b<CR>:.,.+1sgi<CR>x", "a| ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:.-1,.s,b$,\\u&,n|+<CR>``x", "|XbX\n\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>G:s#x*#\\rX\\r#<CR>:s<CR>x", "foo bar foo\n    foo\na foo foo b\nbar\n\nX\n\nX\n|oo")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>/b<CR>:2,$d|+<CR>x", "|XbX")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:3,5d<CR>iZ<Esc>", "ab ab\nb\n|Zabab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>yyj:.-1,.> 2|+<CR>x", "foo bar foo\n    foo\na foo foo b\n    bar\n    |oo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:$s/ *$//|+<CR>x", "ab ab\nb\n    aab b\n\nba\n|bab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:>|.,$d<CR>x", "|")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>G:.-1,.y2<CR>iZ<Esc>", "aXbX\n\naa  bb\n    a.b.\nxx\n|Zab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>?a<CR>:2,4g!/^a/.,.+1> 2<CR>x", "a b\n    b c\n    c a\n        d b\n        a\n    | d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:.+1s/ab/&&/ 2<CR>:s<CR>x", "foo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>G:g/./d|d<CR>x", "|")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>yyj:2,4s/^a/\\&/<CR>x", "aXbX\n\n|a  bb\n    a.b.\nxx\nab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>mxgg:v/b/+s/$/\\0,/ 2<CR>x", "aXbX\n\naa  bb,\n    a.b.,\nxx\n|b,")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>?a<CR>:2,$<lt><CR>:s<CR>x", "a b\nb c\nc a\nd b\na\n| d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:.,.+1m$|&r<CR>x", "a b\n    b c\na\nb d\nc a\n| b")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:%y<CR>x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:g/b/.,.+1><CR>``x", "    foo bar foo\n        foo\n|   a foo foo b\n        bar\n    foo")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:3,5y A<CR>iZ<Esc>", "aXbX\n\naa  bb\n    a.b.\n|Zxx\nab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:3,5y2<CR>iZ<Esc>", "a b\n    b c\nc |Za\nd b\na\nb d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>yyj:.-1,.y A<CR>:s<CR>x", "foo bar foo\n    foo\na foo foo b\n|ar\nfoo")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>mxgg:.-1,.y|+<CR>:s<CR>x", "foo bar foo\n    |oo\na foo foo b\nbar\nfoo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>/b<CR>:v/a/+s/\\(a\\)\\(b\\)/y\\tz/g<CR>p", "a b\n    b c\nc a\nd b\na\n|b d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>mxgg:.-1,.s/./\\U&\\ez/n|.-1,.m3<CR>``x", "    b c\nc| \na b\nd b\na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>?a<CR>:1,3s,\\(a\\)\\(b\\),[&],g<CR>:s<CR>x", "[ab] [ab]\nb\n    |[[ab]] b\n\nba\nabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:2,$s/\\s\\+/\\r/gg|+<CR>:s<CR>x", "aXbX\n\naa\nbb\n\na.b.\n|x\nab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>?a<CR>:3,5s+a\\|$+~Y+e|+<CR>iZ<Esc>", "aXbX\n\nQYa  bb\n    QY.b.\nxxQY\n|Zab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:3,5y A<CR>x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:y2<CR>x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:2,4s+\\(a\\)\\(b\\)+\\2-\\1+g|2,4m$<CR>``x", "| b\n    b c\nc a\nd b\na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>G:v/^a/.,.+1s/foo/\\0,/n|s/$/;/<CR>``x", "ab ab\nb;\n    aab b;\n;\nba;\n|bab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>/b<CR>:.-1,.y<CR>x", "aXbX\n\naa  bb\n    a.b.\nxx\n|a")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:%>>|s/\\w\\+/\\1\\1/I<CR>x", "        foo bar foo\n            foo\n        a foo foo b\n        bar\n      | ")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:2,4>><CR>iZ<Esc>", "aXbX\n\n        aa  bb\n            |Za.b.\nxx\nab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:s/\\s\\+/\\U&\\ez/ 2|+<CR>:s<CR>x", "a b\n    b c\nc za\nd zb\n|\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>G:2,$t.+1<CR>''x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:.,$> 2<CR>''x", "|b ab\nb\n    aab b\n\nba\n    abab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>yyj:3,5d 2<CR>iZ<Esc>", "foo bar foo\n    foo\na foo foo b\n|Zbar")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:2,4&g|&&<CR>``x", "|XbX\n\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>yyj:>><CR>:s<CR>x", "a b\n    b c\nc a\n        | b\na\nb d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:%sgi<CR>x", "foo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>?a<CR>:d a<CR>x", "ab ab\nb\n    aab b\n\n|a")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>/b<CR>:m0<CR>''x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:?a?~|s/A\\c/X\\r/n<CR>x", "ab ab\nb\n    aab b\n\nba\n|bab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>?a<CR>:g/foo/d<CR>x", "|ar")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>/b<CR>:%s/^a/\\0,/g 2<CR>x", "aXbX\n\naa  bb\n    a.b.\nxx\n|,b")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>yyj:/b/s/\\u/[&]/gi<CR>x", "|[X]b[X]\n\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>?a<CR>:s/^\\n/\\2-\\1/ 2|s/a*/\\U&\\ez/gi<CR>x", "foo b|r foo\n    foo\na foo foo b\nbar\nfoo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:&<CR>x", "a b\n    b c\nc| \nd b\na\nb d")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>/b<CR>:co2<CR>x", "aXbX\n\n|b\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>yyj:2,$&g<CR>''x", "| b\n    b c\nc a\nd b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>?a<CR>:2,$s/\\(a\\)\\(b\\)/\\rX\\r/gg|2,$><CR>:s<CR>x", "| b\n    b c\nc a\nd b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:3,5y2|sg<CR>x", "a b\n    b c\nc| \nd b\na\nb d")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:1,3y<CR>:s<CR>x", "aXbX\n\naa  bb\n    a.b.\n|x\nab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>/b<CR>:v/^a/~&|d<CR>x", "| foo foo b")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:2,4m0|s#a\\zsb#X\\r#<CR>x", "    b c\nc a\n| b\na b\na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:.,$s/b/\\u\\1\\L&/g<CR>''x", "|B aB\nB\n    aaB B\n\nBa\naBaB")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>?a<CR>:t2|y A<CR>iZ<Esc>", "foo bar foo\n    foo\n|Zfoo bar foo\na foo foo b\nbar\nfoo")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>?a<CR>:g/b/+d a|s/$/;/<CR>p", "aXbX\naa  bb;\nxx;\nab\n    |a.b.")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>yyj:.,.+1t1|s+o*+\\u&+ 2<CR>x", "a b\nd b\na\n    | c\nc a\nd b\na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>/b<CR>:> 2<CR>``x", " |  ab ab\n    b\n    aab b\n\nba\nabab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:.,$~<CR>x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:3,5m-<CR>iZ<Esc>", "aXbX\n\naa  bb\n    a.b.\n|Zxx\nab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:co.|><CR>x", "foo bar foo\n    foo\na foo foo b\n    | foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>?a<CR>:3,5s/a\\|$/~Y/g|.,.+1y2<CR>''x", "|oo bar foo\n    foo\nQY foo foo bQY\nbQYrQY\nfooQY")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>?a<CR>:3,5d 2<CR>iZ<Esc>", "a b\n    b c\nc a\n|Zd b")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>G:2,4s+b$+X\\r+ 2<CR>x", "aXbX\n\naa  bb\n    a.b.\nxx\n|b")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:2,$d 2|+<CR>x", "foo bar foo\n    foo\na foo foo b\n|ar")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>mxgg:%m$<CR>iZ<Esc>", "ab ab\nb\n    aab b\n\nba\n|Zabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:1,3d a|s/b$/~/<CR>x", "    |.b.\nxx\nab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>?a<CR>:g/o/&g<CR>iZ<Esc>", "fQQ bar fQQ\n    fQQ\na fQQ fQQ b\nbar\n|ZfQQ")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>?a<CR>:.-1> 2|.+1co/b/<CR>''x", "    | b\n        b c\nc a\nd b\nc a\na\nb d")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>yyj:.-1,.s/$//<CR>''x", "|XbX\n\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:2,4s#^#&&#I<CR>x", "a b\n    b c\nc a\n| b\na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:.,.+1s/./\\u&/g 2<CR>''x", "|b ab\nB\n    AAB B\n\nba\nabab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>mxgg:.,.+1d a<CR>x", "| a\nd b\na\nb d")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>/b<CR>:g!/foo/y A<CR>``x", "aXbX\n\naa  bb\n    a.b.\nxx\n|a")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:g/o/-m0<CR>iZ<Esc>", "|Zab ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>mxgg:1,3co/b/<CR>:s<CR>x", "a b\n    b c\na b\n    b c\n| a\nc a\nd b\na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:0co+|s+x*+~Y+e<CR>:s<CR>x", "ab ab\nb\n|YYQYab ab\n    aab b\n\nba\nabab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>mxgg:.,$s/$/y\\tz/g|+<CR>p", "ab aby\tz\nby\tz\n    aab by\tz\ny\tz\nbay\tz\n|ababy\tz")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:s#[ab]#X\\r#g 2<CR>x", "X\nX\n X\nX\n\nX\n|\n    aab b\n\nba\nabab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>mxgg:2,4d a|.-1,.~<CR>x", "a b\n|\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>/b<CR>:.,.+1&g<CR>x", "a| ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>G:2,4s/a\\zsb//n<CR>''x", "foo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>yyj:3,5t+|s g<CR>x", "a b\n    b c\nc a\nd b\na\nc a\nd b\n|\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>mxgg:2,4v/./s<CR>iZ<Esc>", "|Za b\n    b c\nc a\nd b\na\nb d")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:.-1,.s/o\\{2}/~/g<CR>iZ<Esc>", "a b\n    b c\nc |Za\nd b\na\nb d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>mxgg:3,5s g|+<CR>iZ<Esc>", "|Zfoo bar foo\n    foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:.,.+1t1<CR>x", "foo bar foo\na foo foo b\n|ar\n    foo\na foo foo b\nbar\nfoo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:%y2<CR>x", "a b\n    b c\nc| \nd b\na\nb d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:.-1,.s#ab#[&]#g<CR>:s<CR>x", "foo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>mxgg:.,.+1y<CR>iZ<Esc>", "|ZaXbX\n\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:g!/^a/t.|s/$/;/<CR>``x", "|b ab\nb\nb;\n    aab b\n    aab b;\n\n;\nba\nba;\nabab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>yyj:.-1,.m$<CR>x", "a b\n    b c\na\nb d\nc a\n| b")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>:.-1,.s+\\(foo\\|bar\\)+[&]+gg<CR>:s<CR>x", "|b ab\nb\n    aab b\n\nba\nabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>?a<CR>:$><CR>''x", "aXbX\n\naa  bb\n    |.b.\nxx\n    ab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>/b<CR>:2,$d 2<CR>x", "a b\n    b c\nc a\nd b\n|")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>yyj:s/\\u/X/g<CR>iZ<Esc>", "foo bar foo\n    foo\na foo foo b\n|Zbar\nfoo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:s/a\\zsb/\\0,/n|+<CR>x", "a b\n    b c\nc| \nd b\na\nb d")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:s#\\u#\\rX\\r#g<CR>x", "aXbX\n\naa  bb\n    a.b.\n|x\nab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>mxgg:%s/a*/\\rX\\r/<CR>x", "\nX\nXbX\n\nX\n\n\nX\n  bb\n\nX\n    a.b.\n\nX\nxx\n\nX\n|")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>/b<CR>:.-1,.<lt><CR>:s<CR>x", "a b\n    b c\nc a\n| b\na\nb d")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:%m/b/<CR>''x", "|XbX\n\naa  bb\n    a.b.\nxx\nab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>:2,4s/b$/[&]/&<CR>iZ<Esc>", "aXbX\n\n|Zaa  b[b]\n    a.b.\nxx\nab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>:v/./y2<CR>x", "a b\n    b c\nc| \nd b\na\nb d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>G:3,5m.-2<CR>''x", "foo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>?a<CR>:<lt>|+<CR>iZ<Esc>", "a b\n    |Zb c\nc a\nd b\na\nb d")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>:3,5s//\\U&\\ez/g<CR>:s<CR>x", "foo bar foo\n    foo\n| foo foo b\nbar\nfoo")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>/b<CR>:g/foo/+><CR>x", "aXbX\n\naa  bb\n    a.b.\nxx\n|a")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>/b<CR>:.,$d<CR>x", "|")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>mxgg:2,$co-<CR>x", "    foo\na foo foo b\nbar\n|oo\nfoo bar foo\n    foo\na foo foo b\nbar\nfoo")]
    [InlineData("foo bar foo\n    foo\n|a foo foo b\nbar\nfoo", ":s/zq/Q/e<CR>G:d 2|+<CR>iZ<Esc>", "foo bar foo\n    foo\na foo foo b\n|Zbar")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>?a<CR>:1,3d a|.,.+1s,o\\{2},X\\r,gi<CR>p", "\n|ab ab\nb\n    aab b\nba\nabab")]
    [InlineData("aXbX\n\naa  bb\n    a.b.\n|xx\nab", ":s/zq/Q/e<CR>mxgg:2,4d|+<CR>x", "aXbX\nxx\n|b")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>/b<CR>:&|s++\\0,+g 2<CR>x", "a b\n    b c\nc a\nd| \na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>?a<CR>:.,$s/o\\{2}/\\u&/gi|s/\\n\\zsb/y\\tz/e<CR>iZ<Esc>", "ab ab\nb\n    aab b\n\nba\nab|Zab")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>/b<CR>:1,3d<CR>\"ap", "|\nba\nabab")]
    [InlineData("a b\n    b c\nc |a\nd b\na\nb d", ":s/zq/Q/e<CR>?a<CR>:.-1,.d|s//[&]/I<CR>iZ<Esc>", "    |Zb c\nc a\nd b\na\nb d")]
    [InlineData("|ab ab\nb\n    aab b\n\nba\nabab", ":s/zq/Q/e<CR>G:2,$~|s#\\nb#\\u&#n<CR>x", "ab ab\nb\n    aab b\n\nba\n|bab")]
    public void CommandLineEditingAtRandom(string text, string keys, string expected)
    {
        Check(text, keys, expected);
    }

    /**
    * <summary>
    * Types keys in a text and compares what they leave.
    * </summary>
    * <param name="text">The text, a bar before the character the cursor is on.</param>
    * <param name="keys">The keys, as Vim writes them.</param>
    * <param name="expected">The text and cursor afterwards.</param>
    */
    private static void Check(string text, string keys, string expected)
    {
        using VimTestKit kit = new();
        kit.Open(text);

        kit.Press(keys);

        Assert.Equal(expected, kit.Shown);
        Assert.Equal(("NORMAL", string.Empty), (kit.ShownMode, kit.Pending));
    }
}
