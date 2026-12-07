/**
* SpikeContext.cs
* Author: Eric Hooks, 2026
* Purpose: Services shared by the spike's screens: the raw mode controller, the log, and
* the options given on the command line.
*/

using SpectreTuiSpike.Terminal;

namespace SpectreTuiSpike;

/**
* <summary>
* Shared services for one spike run.
* </summary>
* <param name="RawMode">Controls raw terminal mode.</param>
* <param name="Log">The run's log file.</param>
* <param name="KittyKeyboard">True when the kitty keyboard protocol was requested.</param>
* <param name="EscapeTimeoutMilliseconds">The Escape key timeout in use.</param>
*/
internal sealed record SpikeContext(RawMode RawMode, SpikeLog Log, bool KittyKeyboard, int EscapeTimeoutMilliseconds);
