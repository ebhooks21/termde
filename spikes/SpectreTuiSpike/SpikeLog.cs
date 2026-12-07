/**
* SpikeLog.cs
* Author: Eric Hooks, 2026
* Purpose: Writes the spike's results to a log file under logs/spectre-tui-spike, starting
* with a description of the terminal, so results from different terminals can be compared.
*/

using System.Globalization;
using System.Runtime.InteropServices;
using Spectre.Console;

namespace SpectreTuiSpike;

/**
* <summary>
* A plain-text log for one spike run. The file name contains the mode, the terminal, and
* the start time.
* </summary>
*/
internal sealed class SpikeLog : IDisposable
{
    /** <summary>Environment variables that identify the terminal.</summary> */
    private static readonly string[] _terminalVariables =
    [
        "TERM", "TERM_PROGRAM", "TERM_PROGRAM_VERSION", "COLORTERM", "WT_SESSION",
        "KONSOLE_VERSION", "ALACRITTY_WINDOW_ID", "WEZTERM_EXECUTABLE", "KITTY_WINDOW_ID",
        "VTE_VERSION", "TMUX", "SSH_CONNECTION",
    ];

    /** <summary>The open log file.</summary> */
    private readonly StreamWriter _writer;

    /** <summary>Serializes writes from the input and render threads.</summary> */
    private readonly Lock _lock = new();

    /**
    * <summary>
    * Creates the log file and writes the terminal description.
    * </summary>
    * <param name="mode">The spike mode, used in the file name.</param>
    */
    public SpikeLog(string mode)
    {
        string directory = Path.Combine(Environment.CurrentDirectory, "logs", "spectre-tui-spike");
        Directory.CreateDirectory(directory);

        string terminal = TerminalName();
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        FilePath = Path.Combine(directory, $"{mode}-{terminal}-{stamp}.log");
        _writer = new StreamWriter(FilePath) { AutoFlush = true };

        Write($"mode: {mode}");
        Write($"os: {RuntimeInformation.OSDescription}");
        Write($"dotnet: {RuntimeInformation.FrameworkDescription}");
        Write($"size: {Console.WindowWidth}x{Console.WindowHeight}");
        Write($"color system detected by Spectre: {AnsiCapabilities.Create(Console.Out).ColorSystem}");
        foreach (string name in _terminalVariables)
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (value != null)
            {
                Write($"env {name}={value}");
            }
        }
    }

    /**
    * <summary>
    * The full path of the log file.
    * </summary>
    */
    public string FilePath { get; }

    /**
    * <summary>
    * Appends a line, prefixed with the time.
    * </summary>
    * <param name="line">The text to log.</param>
    */
    public void Write(string line)
    {
        lock (_lock)
        {
            _writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  {line}");
        }
    }

    /**
    * <summary>
    * Closes the log file.
    * </summary>
    */
    public void Dispose()
    {
        lock (_lock)
        {
            _writer.Dispose();
        }
    }

    /**
    * <summary>
    * Guesses a short terminal name for the file name from well-known environment variables.
    * </summary>
    * <returns>The terminal name, such as "WezTerm" or "konsole".</returns>
    */
    public static string TerminalName()
    {
        string name = Environment.GetEnvironmentVariable("TERM_PROGRAM")
            ?? (Environment.GetEnvironmentVariable("WT_SESSION") != null ? "WindowsTerminal" : null)
            ?? (Environment.GetEnvironmentVariable("KONSOLE_VERSION") != null ? "konsole" : null)
            ?? (Environment.GetEnvironmentVariable("ALACRITTY_WINDOW_ID") != null ? "alacritty" : null)
            ?? (Environment.GetEnvironmentVariable("KITTY_WINDOW_ID") != null ? "kitty" : null)
            ?? (Environment.GetEnvironmentVariable("VTE_VERSION") != null ? "vte" : null)
            ?? Environment.GetEnvironmentVariable("TERM")
            ?? "unknown";

        // Keep the name safe for a file name
        return string.Concat(name.Where(char.IsLetterOrDigit));
    }
}
