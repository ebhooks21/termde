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
