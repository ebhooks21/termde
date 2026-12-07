/**
* Program.cs
* Author: Eric Hooks, 2026
* Purpose: Entry point of the Spectre.Tui spike. Chooses the mode (layout mock, key
* inspector, benchmark, or Console.ReadKey comparison), sets up raw mode and the terminal,
* and always restores the terminal on the way out.
*/

using System.Globalization;
using System.Runtime.InteropServices;
using Spectre.Tui.App;
using SpectreTuiSpike.Bench;
using SpectreTuiSpike.Input;
using SpectreTuiSpike.Screens;
using SpectreTuiSpike.Terminal;

namespace SpectreTuiSpike;

/**
* <summary>
* Contains the spike's entry point.
* </summary>
*/
internal static class Program
{
    /** <summary>Usage text printed by "help" or for an unknown mode.</summary> */
    private const string Usage = """
        Spectre.Tui spike for termde.

        Usage: dotnet run --project spikes/SpectreTuiSpike -- [mode] [options]

        Modes:
          layout    Mock of the termde window (default)
          keys      Key and mouse inspector with a checklist; writes a log
          bench     Rendering and idle CPU measurements
          readkey   Console.ReadKey comparison (what Spectre.Tui.App uses by default)

        Options:
          --kitty            Request the kitty keyboard protocol
          --esc-timeout N    Escape key timeout in milliseconds (default 25)
          --no-sigcont       Do not re-apply raw mode after the process is resumed (SIGCONT)

        Logs are written to logs/spectre-tui-spike/ in the current folder.
        """;

    /**
    * <summary>
    * Runs the spike.
    * </summary>
    * <param name="args">The mode and options.</param>
    * <returns>0 on success, 1 when not run in a terminal, 2 for an unknown mode.</returns>
    */
    public static async Task<int> Main(string[] args)
    {
        string mode = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal)) ?? "layout";
        bool kitty = args.Contains("--kitty");
        bool reapplyOnResume = !args.Contains("--no-sigcont");
        int escapeTimeout = ReadOption(args, "--esc-timeout", 25);

        if (mode is not ("layout" or "keys" or "bench" or "readkey"))
        {
            Console.WriteLine(Usage);
            return mode == "help" ? 0 : 2;
        }

        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.Error.WriteLine("The spike must run in a terminal (input and output must not be redirected).");
            return 1;
        }

        using SpikeLog log = new(mode);
        log.Write($"options: {(args.Length == 0 ? "(none)" : string.Join(' ', args))}");
        if (mode == "readkey")
        {
            ReadKeyLogger.Run(log);
            return 0;
        }

        List<string> results = [];
        RawMode? raw = null;
        int restored = 0;

        // Registered before raw mode is entered, so .NET's console layer saves the original
        // terminal settings first, as it will in the real editor
        using PosixSignalRegistration? resume = OperatingSystem.IsWindows()
            ? null
            : PosixSignalRegistration.Create(PosixSignal.SIGCONT, context => OnResume(context, raw, reapplyOnResume, log));

        // An on-demand render loop learns about resizes from SIGWINCH instead of polling the
        // size every frame; log it to confirm the signal arrives and the size is current. The
        // default handling is left on: it refreshes the size .NET caches
        using PosixSignalRegistration? resize = OperatingSystem.IsWindows()
            ? null
            : PosixSignalRegistration.Create(PosixSignal.SIGWINCH, _ => log.Write($"SIGWINCH received: size now {Console.WindowWidth}x{Console.WindowHeight}"));

        // Restore the terminal when the process is ended from outside. .NET's default handling
        // of SIGTERM and SIGHUP (on Windows: console close and shutdown) restores only its own
        // saved terminal settings, then ends the process without running ProcessExit or any
        // finally block, which would leave the alternate screen and mouse reporting on
        void RestoreOnUnexpectedExit(string reason)
        {
            if (raw is not null && Interlocked.Exchange(ref restored, 1) == 0)
            {
                Console.Out.Write(SpikeTerminalMode.RestoreSequence(kitty));
                Console.Out.Flush();
                log.Write($"unexpected exit ({reason}): terminal restored");
                raw.Dispose();
            }
        }

        using PosixSignalRegistration terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => RestoreOnUnexpectedExit("SIGTERM"));
        using PosixSignalRegistration hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, _ => RestoreOnUnexpectedExit("SIGHUP"));
        AppDomain.CurrentDomain.UnhandledException += (_, _) => RestoreOnUnexpectedExit("unhandled exception");

        using (raw = new RawMode())
        {
            SpikeContext spike = new(raw, log, kitty, escapeTimeout);
            if (mode == "bench")
            {
                results = await RenderBenchmark.RunAsync(spike).ConfigureAwait(false);
            }
            else
            {
                Screen screen = mode == "keys" ? new KeyInspectorScreen(spike) : new LayoutScreen(spike);
                await RunScreenAsync(spike, screen).ConfigureAwait(false);
            }

            log.Write($"raw mode active at exit: {raw.IsActive()}");

            // The normal path restored everything; the signal handlers have nothing left to do
            Interlocked.Exchange(ref restored, 1);
        }

        foreach (string line in results)
        {
            Console.WriteLine(line);
        }

        Console.WriteLine($"Log written to {log.FilePath}");
        return 0;
    }

    /**
    * <summary>
    * Runs a screen with Spectre.Tui.App, using the spike's own terminal and input reader in
    * place of the built-in ones.
    * </summary>
    * <param name="spike">Shared services.</param>
    * <param name="screen">The screen to show.</param>
    * <returns>A task that completes when the application quits.</returns>
    */
    private static async Task RunScreenAsync(SpikeContext spike, Screen screen)
    {
        using RawInputReader reader = new(spike.EscapeTimeoutMilliseconds);
        ApplicationSettings settings = new()
        {
            Terminal = new SpikeTerminal(new SpikeTerminalMode(spike.KittyKeyboard)),
            InputReader = reader,
            TargetFps = 60,
        };

        await Application.Create(settings).RunAsync(screen).ConfigureAwait(false);
    }

    /**
    * <summary>
    * Called when the process is resumed after being stopped. .NET's default handling of
    * SIGCONT, which runs after this handler unless it is canceled, restores the terminal
    * settings .NET saved at startup and so turns raw mode off. Re-applying raw mode and
    * canceling the default keeps it on.
    * </summary>
    * <param name="context">The signal context; setting Cancel skips .NET's default handling.</param>
    * <param name="raw">The raw mode controller, once created.</param>
    * <param name="reapply">False when the --no-sigcont experiment is running.</param>
    * <param name="log">The log.</param>
    */
    private static void OnResume(PosixSignalContext context, RawMode? raw, bool reapply, SpikeLog log)
    {
        bool activeBefore = raw?.IsActive() ?? false;
        if (reapply)
        {
            raw?.Reapply();
            context.Cancel = true;
        }

        log.Write($"SIGCONT received: raw mode active = {activeBefore}, re-applied and default handling canceled = {reapply}");
    }

    /**
    * <summary>
    * Reads a numeric option such as "--esc-timeout 50".
    * </summary>
    * <param name="args">The arguments.</param>
    * <param name="name">The option name.</param>
    * <param name="fallback">The value when the option is missing or invalid.</param>
    * <returns>The value.</returns>
    */
    private static int ReadOption(string[] args, string name, int fallback)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value
            : fallback;
    }
}
