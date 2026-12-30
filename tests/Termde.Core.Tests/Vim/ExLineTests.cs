/**
* ExLineTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading what is typed in Vim's command line: the lines before a command,
* its name, !, argument, and the commands after it.
*/
using Termde.Core.Vim;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for <see cref="ExLine"/>.
* </summary>
*/
public sealed class ExLineTests
{
    /** <summary>The lines before a command are read in their parts.</summary> */
    [Theory]
    [InlineData("d", "")]
    [InlineData("5d", "5")]
    [InlineData(" : 2 , $ d", "2, $")]
    [InlineData("%d", "1, $")]
    [InlineData("*d", "'<, '>")]
    [InlineData("'<,'>d", "'<, '>")]
    [InlineData(",d", ", ")]
    [InlineData("3;d", "3; ")]
    [InlineData("2,3,4d", "2, 3, 4")]
    [InlineData(".+2-d", ".+2-1")]
    [InlineData("++d", "+1+1")]
    [InlineData("3 1d", "3+1")]
    [InlineData("+ 3d", "+1+3")]
    [InlineData("'a-2d", "'a-2")]
    [InlineData("/a b/d", "/a b/0")]
    [InlineData("?a?-;/b\\/c/+2d", "?a?-1; /b\\/c/2")]
    [InlineData("/a//b/d", "/a/0/b/0")]
    [InlineData("\\/,\\?d", "/\\, ?\\")]
    [InlineData("/a/ +2d", "/a/0+2")]
    [InlineData("/a/3-1d", "/a/3-1")]
    [InlineData("//d", "//0")]
    [InlineData("99999999999d", "999999999")]
    public void LinesAreRead(string text, string expected)
    {
        ExLine line = ExLine.Read(text);

        Assert.Equal(expected, string.Join(' ', line.Addresses.Select((address, index) => string.Concat(address.Parts.Select(Write)) + (address.MovesCursor ? ";" : index < line.Addresses.Count - 1 ? "," : ""))));
        Assert.Equal("d", line.Name);
        Assert.Null(line.Error);
    }

    /** <summary>An address that is not whole says what is missing.</summary> */
    [Theory]
    [InlineData("'", "Expected the name of a mark after '")]
    [InlineData("2,'", "Expected the name of a mark after '")]
    [InlineData("\\", "Expected /, ? or & after \\")]
    [InlineData("\\&d", "No previous substitute pattern")]
    public void AWrongAddressSaysWhy(string text, string expected)
    {
        Assert.Equal(expected, ExLine.Read(text).Error);
    }

    /** <summary>A | ends a command, but not in a pattern or after a backslash, and a quote starts a comment only in a command's place.</summary> */
    [Theory]
    [InlineData("", "()")]
    [InlineData("e a|3|b 2", "e(a) 3() b(2)")]
    [InlineData("e a\\|b | w! x ", "e(a|b) w!(x)")]
    [InlineData("/a|b/|d", "1() d()")]
    [InlineData("|", "() ()")]
    [InlineData("3\" a | d", "3()")]
    [InlineData("e \"a", "e(\"a)")]
    public void CommandsFollowEachOther(string text, string expected)
    {
        List<string> read = [];
        for (ExLine? line = ExLine.Read(text); line is not null; line = line.ReadNext())
        {
            string first = line.Addresses.Count == 0 ? "" : Math.Max(1, line.Addresses[0].Parts[0].Amount).ToString(System.Globalization.CultureInfo.InvariantCulture);
            read.Add($"{first}{line.Name}{(line.HasBang ? "!" : "")}({(line.IsEmpty ? "" : line.ArgumentText)})");
            Assert.Equal(line.Name.Length == 0, line.IsEmpty);
        }

        Assert.Equal(expected, string.Join(' ', read));
    }

    /** <summary>A pattern without its last / is open.</summary> */
    [Theory]
    [InlineData("/a", true)]
    [InlineData("/a/", false)]
    [InlineData("?a?;/b", true)]
    [InlineData("e /a", false)]
    public void AnOpenPatternIsTold(string text, bool expected)
    {
        Assert.Equal(expected, ExLine.Read(text).IsInPattern);
    }

    /**
    * <summary>
    * Writes a part of an address as it could be typed.
    * </summary>
    * <param name="part">The part.</param>
    * <returns>The text.</returns>
    */
    private static string Write(ExAddressPart part)
    {
        return part.Kind switch
        {
            ExAddressKind.Number => $"{part.Amount}",
            ExAddressKind.Current => ".",
            ExAddressKind.Last => "$",
            ExAddressKind.Mark => $"'{part.Mark}",
            ExAddressKind.Next => $"/{Write(part.Search)}",
            ExAddressKind.Previous => $"?{Write(part.Search)}",
            _ => $"{part.Amount:+0;-0}",
        };
    }

    /**
    * <summary>
    * Writes the search of an address, after its first delimiter.
    * </summary>
    * <param name="search">The search; null for the last one's pattern.</param>
    * <returns>The pattern and its offset, which is empty for the last one's.</returns>
    */
    private static string Write(VimSearch? search)
    {
        return search is null ? "\\" : $"{search.Pattern}{(search.Backward ? '?' : '/')}{search.Offset?.Amount}";
    }
}
