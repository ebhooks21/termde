/**
* VimSpeedTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests that Vim's commands are fast enough on many lines. They measure time, so they run
* by themselves, after the tests that run side by side.
*/

using System.Diagnostics;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for the speed of Vim's commands, which no other test runs beside (findings/0068).
* </summary>
*/
[CollectionDefinition(nameof(VimSpeedTests), DisableParallelization = true)]
[Collection(nameof(VimSpeedTests))]
public sealed class VimSpeedTests : IDisposable
{
    /** <summary>The editor the commands run in.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>:g is fast enough on many lines, whether its command takes them away, changes them, or moves them.</summary> */
    [Theory]
    [InlineData("g/a/d", 1)]
    [InlineData("g/a/s/a/bc/", 20_000)]
    [InlineData("g/a/m0", 20_000)]
    [InlineData("%s/a/b\\r/", 40_000)]
    [InlineData("%s/\\n/,/", 1)]
    public void ManyLinesAreFast(string line, int expected)
    {
        _kit.Open("|" + string.Join('\n', Enumerable.Repeat("a line", 20_000)));
        long start = Stopwatch.GetTimestamp();

        _kit.Press($":{line}<CR>");

        Assert.Equal(expected, _kit.Editor.Text.LineCount);
        Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(20), $"It took {Stopwatch.GetElapsedTime(start)}.");
    }
}
