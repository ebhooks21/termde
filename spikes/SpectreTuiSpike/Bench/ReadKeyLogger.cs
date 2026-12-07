/**
* ReadKeyLogger.cs
* Author: Eric Hooks, 2026
* Purpose: Logs what .NET's Console.ReadKey reports for each key, which is what
* Spectre.Tui.App's built-in input reader uses, for comparison with the spike's own parser.
*/

using System.Globalization;

namespace SpectreTuiSpike.Bench;

/**
* <summary>
* Reads keys with Console.ReadKey and logs each one until Ctrl+Q.
* </summary>
*/
internal static class ReadKeyLogger
{
    /**
    * <summary>
    * Runs the logger.
    * </summary>
    * <param name="log">The log to write to.</param>
    */
    public static void Run(SpikeLog log)
    {
        // Treat Ctrl+C as a key, as an editor must
        Console.TreatControlCAsInput = true;
        Console.WriteLine($"Console.ReadKey comparison. Press keys; Ctrl+Q quits. Log: {log.FilePath}");

        while (true)
        {
            ConsoleKeyInfo info = Console.ReadKey(intercept: true);
            string line = string.Create(CultureInfo.InvariantCulture, $"ReadKey Key={info.Key} KeyChar=0x{(int)info.KeyChar:X4} Modifiers={info.Modifiers}");
            log.Write(line);
            Console.WriteLine(line);

            if (info.Key == ConsoleKey.Q && info.Modifiers.HasFlag(ConsoleModifiers.Control))
            {
                return;
            }
        }
    }
}
