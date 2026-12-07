/**
* RenderBenchmark.cs
* Author: Eric Hooks, 2026
* Purpose: Measures what rendering costs with Spectre.Tui: time and output bytes per frame
* while moving through a 10,000-line file, the cost of redrawing an unchanged layout, and
* CPU use while idle with on-demand rendering versus Spectre.Tui.App's fixed-rate loop.
*/

using System.Diagnostics;
using System.Globalization;
using Spectre.Tui;
using Spectre.Tui.App;
using SpectreTuiSpike.Input;
using SpectreTuiSpike.Screens;
using SpectreTuiSpike.Terminal;

namespace SpectreTuiSpike.Bench;

/**
* <summary>
* Runs the rendering and idle measurements and returns the results as text lines.
* </summary>
*/
internal static class RenderBenchmark
{
    /** <summary>How long each idle measurement runs.</summary> */
    private static readonly TimeSpan _idleDuration = TimeSpan.FromSeconds(3);

    /**
    * <summary>
    * Runs every measurement. Must be called in raw mode on a real terminal.
    * </summary>
    * <param name="spike">Shared services.</param>
    * <returns>The results, one line per measurement.</returns>
    */
    public static async Task<List<string>> RunAsync(SpikeContext spike)
    {
        List<string> results = [];
        MeasureRendering(spike, results);
        results.Add(MeasureOnDemandIdle(spike));
        results.Add(await MeasureApplicationIdleAsync(spike).ConfigureAwait(false));

        foreach (string line in results)
        {
            spike.Log.Write(line);
        }

        return results;
    }

    /**
    * <summary>
    * Measures frame time and output size with Spectre.Tui's renderer driven directly, with no
    * frame-rate cap: the first full frame, moving the cursor a line at a time, paging, and
    * redrawing the full layout when nothing changed.
    * </summary>
    * <param name="spike">Shared services.</param>
    * <param name="results">Receives the result lines.</param>
    */
    private static void MeasureRendering(SpikeContext spike, List<string> results)
    {
        SpikeTerminal terminal = new(new SpikeTerminalMode(kittyKeyboard: false));
        try
        {
            Renderer renderer = new(terminal);
            renderer.NoTargetFps();

            Size size = terminal.GetSize();
            results.Add(string.Create(CultureInfo.InvariantCulture, $"Terminal size: {size.Width}x{size.Height}"));

            // The full IDE layout, first frame (everything is new)
            LayoutScreen layout = new(spike);
            long startBytes = terminal.BytesWritten;
            long start = Stopwatch.GetTimestamp();
            renderer.Draw((context, _) => layout.Render(context));
            double firstFrame = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            results.Add(string.Create(CultureInfo.InvariantCulture, $"First full layout frame (includes JIT compilation): {firstFrame:0.00} ms, {terminal.BytesWritten - startBytes} bytes"));

            // Redrawing the unchanged layout: the cost Spectre.Tui.App pays on every idle frame
            results.Add(MeasureFrames("Unchanged layout redraw", 1000, terminal, renderer, () => { }, context => layout.Render(context)));

            // The editor alone, full screen, moving the cursor down one line per frame
            EditorPane editor = new() { Document = SampleDocument.CreateLargeCSharp(10_000) };
            int height = size.Height;
            results.Add(MeasureFrames("Cursor down one line", 1000, terminal, renderer, () => editor.MoveCursor(1, 0, height), context => editor.Render(context)));

            // Paging: nearly every cell changes on every frame
            editor.Document.TopLine = 0;
            editor.Document.CursorLine = 0;
            results.Add(MeasureFrames("Page down", 200, terminal, renderer, () => editor.MoveCursor(height, 0, height), context => editor.Render(context)));
        }
        finally
        {
            terminal.Dispose();
        }
    }

    /**
    * <summary>
    * Draws a number of frames, changing the state before each, and summarizes the time and
    * bytes per frame.
    * </summary>
    * <param name="name">The measurement name.</param>
    * <param name="frames">How many frames to draw.</param>
    * <param name="terminal">The terminal, for byte counts.</param>
    * <param name="renderer">The renderer.</param>
    * <param name="change">Changes the state before each frame.</param>
    * <param name="draw">Draws a frame.</param>
    * <returns>The result line.</returns>
    */
    private static string MeasureFrames(string name, int frames, SpikeTerminal terminal, Renderer renderer, Action change, Action<RenderContext> draw)
    {
        List<double> times = new(frames);
        List<double> renderTimes = new(frames);
        long startBytes = terminal.BytesWritten;
        for (int i = 0; i < frames; i++)
        {
            change();
            TimeSpan writeBefore = terminal.WriteTime;
            long start = Stopwatch.GetTimestamp();
            renderer.Draw((context, _) => draw(context));
            TimeSpan total = Stopwatch.GetElapsedTime(start);
            times.Add(total.TotalMilliseconds);
            renderTimes.Add((total - (terminal.WriteTime - writeBefore)).TotalMilliseconds);
        }

        long bytesPerFrame = (terminal.BytesWritten - startBytes) / frames;
        return string.Create(CultureInfo.InvariantCulture, $"{name}: {frames} frames, {bytesPerFrame} bytes/frame; total {Summarize(times)}; without terminal writes {Summarize(renderTimes)}");
    }

    /**
    * <summary>
    * Summarizes frame times as average, 95th percentile, and maximum.
    * </summary>
    * <param name="times">The frame times in milliseconds; sorted in place.</param>
    * <returns>The summary text.</returns>
    */
    private static string Summarize(List<double> times)
    {
        times.Sort();
        return string.Create(CultureInfo.InvariantCulture, $"avg {times.Average():0.000} ms, p95 {times[(int)(times.Count * 0.95)]:0.000} ms, max {times[^1]:0.000} ms");
    }

    /**
    * <summary>
    * Measures CPU use while idle with on-demand rendering: nothing is drawn until input
    * arrives, and only the input thread wakes up now and then.
    * </summary>
    * <param name="spike">Shared services.</param>
    * <returns>The result line.</returns>
    */
    private static string MeasureOnDemandIdle(SpikeContext spike)
    {
        using RawInputReader reader = new(spike.EscapeTimeoutMilliseconds);
        reader.Start();

        TimeSpan cpuBefore = CpuTime();
        Thread.Sleep(_idleDuration);
        TimeSpan cpu = CpuTime() - cpuBefore;
        return string.Create(CultureInfo.InvariantCulture, $"Idle, on-demand rendering: {cpu.TotalMilliseconds:0} ms CPU in {_idleDuration.TotalSeconds:0} s ({cpu / _idleDuration:P1} of one core)");
    }

    /**
    * <summary>
    * Measures CPU use while idle under Spectre.Tui.App, which redraws at its target frame
    * rate (60 FPS) even when nothing changes.
    * </summary>
    * <param name="spike">Shared services.</param>
    * <returns>The result line.</returns>
    */
    private static async Task<string> MeasureApplicationIdleAsync(SpikeContext spike)
    {
        using RawInputReader reader = new(spike.EscapeTimeoutMilliseconds);
        IdleScreen screen = new(new LayoutScreen(spike), _idleDuration);
        ApplicationSettings settings = new()
        {
            Terminal = new SpikeTerminal(new SpikeTerminalMode(kittyKeyboard: false)),
            InputReader = reader,
            TargetFps = 60,
        };

        TimeSpan cpuBefore = CpuTime();
        await Application.Create(settings).RunAsync(screen).ConfigureAwait(false);
        TimeSpan cpu = CpuTime() - cpuBefore;
        return string.Create(CultureInfo.InvariantCulture, $"Idle, Spectre.Tui.App at 60 FPS: {cpu.TotalMilliseconds:0} ms CPU in {_idleDuration.TotalSeconds:0} s ({cpu / _idleDuration:P1} of one core), {screen.Frames} frames rendered");
    }

    /**
    * <summary>
    * The CPU time this process has used so far.
    * </summary>
    * <returns>The total processor time.</returns>
    */
    private static TimeSpan CpuTime()
    {
        using Process process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }

    /**
    * <summary>
    * Shows another screen unchanged for a fixed time, counting frames, then quits.
    * </summary>
    */
    private sealed class IdleScreen : Screen
    {
        /** <summary>The screen to draw.</summary> */
        private readonly Screen _inner;

        /** <summary>How long to run before quitting.</summary> */
        private readonly TimeSpan _duration;

        /**
        * <summary>
        * Creates the idle screen.
        * </summary>
        * <param name="inner">The screen to draw.</param>
        * <param name="duration">How long to run.</param>
        */
        public IdleScreen(Screen inner, TimeSpan duration)
        {
            _inner = inner;
            _duration = duration;
        }

        /**
        * <summary>
        * The number of frames rendered.
        * </summary>
        */
        public int Frames { get; private set; }

        /**
        * <summary>
        * Schedules the quit when the screen starts.
        * </summary>
        * <param name="context">The application context.</param>
        */
        public override void OnEnter(ApplicationContext context)
        {
            _ = Task.Delay(_duration).ContinueWith(_ => context.Quit(), TaskScheduler.Default);
        }

        /**
        * <summary>
        * Draws the inner screen and counts the frame.
        * </summary>
        * <param name="context">The render context.</param>
        */
        public override void Render(RenderContext context)
        {
            Frames++;
            _inner.Render(context);
        }
    }
}
