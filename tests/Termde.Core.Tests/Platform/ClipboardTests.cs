/**
* ClipboardTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the clipboards: choosing the tool for the desktop session, the
* commands run to copy and paste, the primary selection's, failures, the internal clipboard,
* and OSC 52 for sessions without a tool.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Events;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Platform.Processes;
using Termde.Sdk.Events;

namespace Termde.Core.Tests.Platform;

/**
* <summary>
* Tests for <see cref="CommandClipboard"/>, <see cref="InMemoryClipboard"/>, and
* <see cref="Osc52Clipboard"/>. No test touches the real clipboard.
* </summary>
*/
public sealed class ClipboardTests
{
    /** <summary>Records the clipboard commands.</summary> */
    private readonly RecordingProcessRunner _runner = new();

    /** <summary>Carries OSC 52 copies.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /**
    * <summary>
    * The clipboards follow the session: wl-clipboard under Wayland, xclip (then xsel) under
    * X11, both for the clipboard and the primary selection; without a display or a tool for
    * it, OSC 52 for the clipboard and the internal primary selection.
    * </summary>
    * <param name="wayland">The value of WAYLAND_DISPLAY.</param>
    * <param name="display">The value of DISPLAY.</param>
    * <param name="installed">The installed tools, comma separated.</param>
    * <param name="clipboard">The expected clipboard's name.</param>
    * <param name="primary">The expected primary selection's name.</param>
    */
    [Theory]
    [InlineData("wayland-0", ":0", "wl-copy,wl-paste,xclip", "wl-clipboard", "wl-clipboard primary")]
    [InlineData("wayland-0", ":0", "wl-copy,xclip", "xclip", "xclip primary")]
    [InlineData("wayland-0", null, "xclip,xsel", "osc52", "internal")]
    [InlineData(null, ":0", "wl-copy,wl-paste,xclip,xsel", "xclip", "xclip primary")]
    [InlineData(null, ":0", "xsel", "xsel", "xsel primary")]
    [InlineData("", "", "wl-copy,wl-paste,xclip,xsel", "osc52", "internal")]
    [InlineData(null, ":0", "", "osc52", "internal")]
    public void DetectFollowsTheSession(string? wayland, string? display, string installed, string clipboard, string primary)
    {
        Clipboards clipboards = Detect(wayland, display, installed.Split(',', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal((clipboard, primary), (clipboards.Clipboard.Name, clipboards.PrimarySelection.Name));
    }

    /**
    * <summary>
    * The primary selection runs each tool with its option for the primary selection.
    * </summary>
    * <param name="wayland">The value of WAYLAND_DISPLAY.</param>
    * <param name="display">The value of DISPLAY.</param>
    * <param name="tool">The tool installed, or the copy and paste tools, comma separated.</param>
    * <param name="copy">The copy command's arguments, space separated.</param>
    * <param name="paste">The paste command's arguments, space separated.</param>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Theory]
    [InlineData("wayland-0", null, "wl-copy,wl-paste", "--primary --type text/plain;charset=utf-8", "--primary --no-newline --type text")]
    [InlineData(null, ":0", "xclip", "-selection primary -in", "-selection primary -out")]
    [InlineData(null, ":0", "xsel", "--primary --input", "--primary --output")]
    public async Task ThePrimarySelectionUsesTheToolsOption(string? wayland, string? display, string tool, string copy, string paste)
    {
        IClipboard primary = Detect(wayland, display, tool.Split(',')).PrimarySelection;

        await primary.SetTextAsync("selected", TestContext.Current.CancellationToken);
        await primary.GetTextAsync(TestContext.Current.CancellationToken);

        Assert.Equal([copy, paste], _runner.Requests.Select(request => string.Join(' ', request.Arguments)));
        Assert.Equal("selected", _runner.Requests[0].StandardInput);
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
        IClipboard clipboard = Detect(null, ":0", "xclip").Clipboard;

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
        IClipboard clipboard = Detect("wayland-0", null, "wl-copy", "wl-paste").Clipboard;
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
        IClipboard clipboard = Detect(null, ":0", "xsel").Clipboard;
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
    * Without a tool, a copy is published for the frontend to send with OSC 52, and pasting
    * returns the text last copied; no program runs.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task Osc52CopiesGoToTheTerminal()
    {
        IClipboard clipboard = Detect(null, null, "xclip").Clipboard;
        List<string> sent = [];
        using IDisposable subscription = _events.Subscribe<TerminalCopyRequested>(request => sent.Add(request.Text));
        CancellationToken cancellation = TestContext.Current.CancellationToken;

        Assert.Equal(string.Empty, await clipboard.GetTextAsync(cancellation));
        await clipboard.SetTextAsync("over ssh\n", cancellation);

        Assert.Equal(["over ssh\n"], sent);
        Assert.Equal("over ssh\n", await clipboard.GetTextAsync(cancellation));
        Assert.Empty(_runner.Requests);
    }

    /**
    * <summary>
    * Chooses the clipboards for a simulated session.
    * </summary>
    * <param name="wayland">The value of WAYLAND_DISPLAY.</param>
    * <param name="display">The value of DISPLAY.</param>
    * <param name="installed">The installed tools.</param>
    * <returns>The chosen clipboards.</returns>
    */
    private Clipboards Detect(string? wayland, string? display, params string[] installed)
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
            _events,
            NullLoggerFactory.Instance);
    }
}
