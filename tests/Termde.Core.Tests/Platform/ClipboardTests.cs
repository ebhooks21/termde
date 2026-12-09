/**
* ClipboardTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the clipboards: choosing the tool for the desktop session, the
* commands run to copy and paste, failures, and the internal clipboard.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Platform.Processes;

namespace Termde.Core.Tests.Platform;

/**
* <summary>
* Tests for <see cref="CommandClipboard"/> and <see cref="InMemoryClipboard"/>. No test
* touches the real clipboard.
* </summary>
*/
public sealed class ClipboardTests
{
    /** <summary>Records the clipboard commands.</summary> */
    private readonly RecordingProcessRunner _runner = new();

    /**
    * <summary>
    * The clipboard follows the session: wl-clipboard under Wayland, xclip (then xsel) under
    * X11, and the internal clipboard without a display or without a tool for it.
    * </summary>
    * <param name="wayland">The value of WAYLAND_DISPLAY.</param>
    * <param name="display">The value of DISPLAY.</param>
    * <param name="installed">The installed tools, comma separated.</param>
    * <param name="expected">The expected clipboard name.</param>
    */
    [Theory]
    [InlineData("wayland-0", ":0", "wl-copy,wl-paste,xclip", "wl-clipboard")]
    [InlineData("wayland-0", ":0", "wl-copy,xclip", "xclip")]
    [InlineData("wayland-0", null, "xclip,xsel", "internal")]
    [InlineData(null, ":0", "wl-copy,wl-paste,xclip,xsel", "xclip")]
    [InlineData(null, ":0", "xsel", "xsel")]
    [InlineData("", "", "wl-copy,wl-paste,xclip,xsel", "internal")]
    [InlineData(null, ":0", "", "internal")]
    public void DetectFollowsTheSession(string? wayland, string? display, string installed, string expected)
    {
        IClipboard clipboard = Detect(wayland, display, installed.Split(',', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(expected, clipboard.Name);
    }

    /**
    * <summary>
    * Copying runs the copy command with the text as input and the output discarded (the
    * tool keeps serving the clipboard in the background), within the command time limit.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CopyPassesTextAsInput()
    {
        IClipboard clipboard = Detect(null, ":0", "xclip");

        await clipboard.SetTextAsync("héllo\nworld", TestContext.Current.CancellationToken);

        ProcessRequest request = Assert.Single(_runner.Requests);
        Assert.Equal("xclip", request.FileName);
        Assert.Equal(["-selection", "clipboard", "-in"], request.Arguments);
        Assert.Equal("héllo\nworld", request.StandardInput);
        Assert.True(request.DiscardOutput);
        Assert.Equal(CommandClipboard.CommandTimeout, request.Timeout);
    }

    /**
    * <summary>
    * Pasting returns the paste command's output exactly, without trimming the final newline.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task PasteReturnsOutputExactly()
    {
        IClipboard clipboard = Detect("wayland-0", null, "wl-copy", "wl-paste");
        _runner.Result = new ProcessResult(0, "line\n", string.Empty, TimeSpan.Zero);

        string text = await clipboard.GetTextAsync(TestContext.Current.CancellationToken);

        Assert.Equal("line\n", text);
        ProcessRequest request = Assert.Single(_runner.Requests);
        Assert.Equal("wl-paste", request.FileName);
        Assert.Contains("--no-newline", request.Arguments);
        Assert.False(request.DiscardOutput);
    }

    /**
    * <summary>
    * A failing paste (an empty clipboard, or one holding an image) gives empty text; a
    * failing copy is an error the user must hear about.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task FailuresAreReported()
    {
        IClipboard clipboard = Detect(null, ":0", "xsel");
        _runner.Result = new ProcessResult(1, "ignored", "Error: target STRING not available", TimeSpan.Zero);

        Assert.Equal(string.Empty, await clipboard.GetTextAsync(TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<IOException>(() => clipboard.SetTextAsync("text", TestContext.Current.CancellationToken));
    }

    /**
    * <summary>
    * The internal clipboard starts empty and returns what was last copied.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task InMemoryClipboardKeepsTheLastText()
    {
        InMemoryClipboard clipboard = new();
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(string.Empty, await clipboard.GetTextAsync(cancellation));
        await clipboard.SetTextAsync("first", cancellation);
        await clipboard.SetTextAsync("second", cancellation);

        Assert.Equal("second", await clipboard.GetTextAsync(cancellation));
    }

    /**
    * <summary>
    * Chooses a clipboard for a simulated session.
    * </summary>
    * <param name="wayland">The value of WAYLAND_DISPLAY.</param>
    * <param name="display">The value of DISPLAY.</param>
    * <param name="installed">The installed tools.</param>
    * <returns>The chosen clipboard.</returns>
    */
    private IClipboard Detect(string? wayland, string? display, params string[] installed)
    {
        return CommandClipboard.Detect(
            name => name switch
            {
                "WAYLAND_DISPLAY" => wayland,
                "DISPLAY" => display,
                _ => null,
            },
            new FixedExecutableLocator(installed),
            _runner,
            NullLoggerFactory.Instance);
    }
}
