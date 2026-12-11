/**
* CommandClipboard.cs
* Author: Eric Hooks, 2026
* Purpose: Reaches the system clipboard, or the primary selection, through a command-line
* tool (wl-copy and wl-paste, xclip, or xsel) run by the process runner, and chooses the
* clipboards for the current session: the tool for the desktop, or else OSC 52 through the
* terminal and a primary selection inside termde.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Platform.Processes;
using Termde.Sdk.Events;

namespace Termde.Core.Platform.Clipboard;

/**
* <summary>
* <see cref="IClipboard"/> that runs one command to copy (the text goes to its standard
* input) and another to paste (the text comes from its standard output).
* </summary>
*/
public sealed partial class CommandClipboard : IClipboard
{
    /**
    * <summary>
    * How long a clipboard command may take. The tools answer at once unless the display
    * server is unresponsive, in which case termde should not wait for it.
    * </summary>
    */
    public static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(5);

    /** <summary>The command that copies.</summary> */
    private readonly ProcessRequest _copy;

    /** <summary>The command that pastes.</summary> */
    private readonly ProcessRequest _paste;

    /** <summary>Runs the commands.</summary> */
    private readonly IProcessRunner _runner;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<CommandClipboard> _logger;

    /**
    * <summary>
    * Creates the clipboard.
    * </summary>
    * <param name="name">The tool's name, such as "xclip", or "xclip primary" for its primary selection.</param>
    * <param name="copy">The command that reads the text from its standard input onto the clipboard.</param>
    * <param name="paste">The command that writes the clipboard's text to its standard output.</param>
    * <param name="runner">Runs the commands.</param>
    * <param name="logger">The log.</param>
    */
    public CommandClipboard(string name, ProcessRequest copy, ProcessRequest paste, IProcessRunner runner, ILogger<CommandClipboard> logger)
    {
        Name = name;
        _copy = copy;
        _paste = paste;
        _runner = runner;
        _logger = logger;
    }

    /** <inheritdoc/> */
    public string Name { get; }

    /**
    * <summary>
    * Chooses the clipboards for the current session: wl-clipboard under Wayland, then xclip
    * or xsel under X11, for both the clipboard and the primary selection. When none of them
    * can be used, as over SSH or on a console, copied text goes to the terminal's clipboard
    * with OSC 52 (<see cref="Osc52Clipboard"/>), and the primary selection is kept inside
    * termde.
    * </summary>
    * <param name="getEnvironmentVariable">Reads WAYLAND_DISPLAY and DISPLAY.</param>
    * <param name="locator">Finds the tools.</param>
    * <param name="runner">Runs them.</param>
    * <param name="events">Where OSC 52 copies are published for the frontend.</param>
    * <param name="loggerFactory">Creates the clipboards' log.</param>
    * <returns>The clipboards to use.</returns>
    */
    public static Clipboards Detect(Func<string, string?> getEnvironmentVariable, IExecutableLocator locator, IProcessRunner runner, IEventBus events, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentNullException.ThrowIfNull(locator);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        ILogger<CommandClipboard> logger = loggerFactory.CreateLogger<CommandClipboard>();
        Clipboards clipboards = Choose(getEnvironmentVariable, locator, runner, logger) ?? new Clipboards(new Osc52Clipboard(events), new InMemoryClipboard());
        LogChosen(logger, clipboards.Clipboard.Name, clipboards.PrimarySelection.Name);
        return clipboards;
    }

    /**
    * <summary>
    * Chooses the clipboard tool, as described for <see cref="Detect"/>.
    * </summary>
    * <param name="getEnvironmentVariable">Reads WAYLAND_DISPLAY and DISPLAY.</param>
    * <param name="locator">Finds the tools.</param>
    * <param name="runner">Runs them.</param>
    * <param name="logger">The clipboards' log.</param>
    * <returns>The clipboard and the primary selection through the tool; null when no tool can be used.</returns>
    */
    private static Clipboards? Choose(Func<string, string?> getEnvironmentVariable, IExecutableLocator locator, IProcessRunner runner, ILogger<CommandClipboard> logger)
    {
        bool wayland = !string.IsNullOrEmpty(getEnvironmentVariable("WAYLAND_DISPLAY"));
        bool x11 = !string.IsNullOrEmpty(getEnvironmentVariable("DISPLAY"));

        if (wayland && locator.Find("wl-copy") is not null && locator.Find("wl-paste") is not null)
        {
            return Pair(
                "wl-clipboard",
                primary => new ProcessRequest { FileName = "wl-copy", Arguments = primary ? ["--primary", "--type", "text/plain;charset=utf-8"] : ["--type", "text/plain;charset=utf-8"] },
                primary => new ProcessRequest { FileName = "wl-paste", Arguments = primary ? ["--primary", "--no-newline", "--type", "text"] : ["--no-newline", "--type", "text"] },
                runner,
                logger);
        }

        // Under XWayland, DISPLAY is set too, so these also work in a Wayland session
        if (x11 && locator.Find("xclip") is not null)
        {
            return Pair(
                "xclip",
                primary => new ProcessRequest { FileName = "xclip", Arguments = ["-selection", primary ? "primary" : "clipboard", "-in"] },
                primary => new ProcessRequest { FileName = "xclip", Arguments = ["-selection", primary ? "primary" : "clipboard", "-out"] },
                runner,
                logger);
        }

        if (x11 && locator.Find("xsel") is not null)
        {
            return Pair(
                "xsel",
                primary => new ProcessRequest { FileName = "xsel", Arguments = [primary ? "--primary" : "--clipboard", "--input"] },
                primary => new ProcessRequest { FileName = "xsel", Arguments = [primary ? "--primary" : "--clipboard", "--output"] },
                runner,
                logger);
        }

        return null;
    }

    /**
    * <summary>
    * Makes the clipboard and the primary selection of one tool.
    * </summary>
    * <param name="name">The tool's name.</param>
    * <param name="copy">The command that copies, given true for the primary selection.</param>
    * <param name="paste">The command that pastes, given true for the primary selection.</param>
    * <param name="runner">Runs the commands.</param>
    * <param name="logger">The clipboards' log.</param>
    * <returns>The clipboards.</returns>
    */
    private static Clipboards Pair(string name, Func<bool, ProcessRequest> copy, Func<bool, ProcessRequest> paste, IProcessRunner runner, ILogger<CommandClipboard> logger)
    {
        return new Clipboards(
            new CommandClipboard(name, copy(false), paste(false), runner, logger),
            new CommandClipboard(name + " primary", copy(true), paste(true), runner, logger));
    }

    /** <inheritdoc/> */
    public async Task<string> GetTextAsync(CancellationToken cancellationToken)
    {
        ProcessResult result = await _runner.RunAsync(_paste with { Timeout = CommandTimeout }, cancellationToken).ConfigureAwait(false);

        // The tools fail when the clipboard is empty or holds no text (an image, for example)
        if (!result.Succeeded)
        {
            LogPasteFailed(result);
            return string.Empty;
        }

        return result.StandardOutput;
    }

    /** <inheritdoc/> */
    public async Task SetTextAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        // The tools keep running in the background to serve the clipboard, holding their
        // output open, so the output is discarded and only the exit is awaited
        ProcessRequest request = _copy with { StandardInput = text, DiscardOutput = true, Timeout = CommandTimeout };
        ProcessResult result = await _runner.RunAsync(request, cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw new IOException($"{Name} could not copy to the clipboard (exit code {result.ExitCode}).");
        }
    }

    /**
    * <summary>
    * Logs a paste that returned nothing.
    * </summary>
    * <param name="result">The paste command's result.</param>
    */
    private void LogPasteFailed(ProcessResult result)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            string error = result.StandardError.Trim();
            LogPasteFailedMessage(Name, result.ExitCode, error);
        }
    }

    /**
    * <summary>Logs the clipboards chosen for the session.</summary>
    * <param name="logger">The log.</param>
    * <param name="clipboard">The clipboard's name.</param>
    * <param name="primary">The primary selection's name.</param>
    */
    [LoggerMessage(Level = LogLevel.Information, Message = "Clipboard: {Clipboard}; primary selection: {Primary}")]
    private static partial void LogChosen(ILogger logger, string clipboard, string primary);

    /**
    * <summary>Logs a paste that returned nothing.</summary>
    * <param name="tool">The tool.</param>
    * <param name="exitCode">Its exit code.</param>
    * <param name="error">What it printed to standard error.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Tool} returned no text (exit code {ExitCode}): {Error}")]
    private partial void LogPasteFailedMessage(string tool, int exitCode, string error);
}
