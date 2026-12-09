/**
* IAppDirectories.cs
* Author: Eric Hooks, 2026
* Purpose: Declares where termde keeps its files on the current operating system: user
* configuration, saved state, and logs. Each platform supplies its own implementation.
*/

namespace Termde.Core.Platform;

/**
* <summary>
* The directories termde uses for its own files. The paths follow the conventions of the
* operating system (on Linux, the XDG Base Directory specification). The directories are not
* created by this interface; code that writes to one creates it first.
* </summary>
*/
public interface IAppDirectories
{
    /**
    * <summary>
    * The directory holding the user's configuration, such as config.toml
    * (on Linux: ~/.config/termde).
    * </summary>
    */
    string ConfigDirectory { get; }

    /**
    * <summary>
    * The directory holding state that persists between runs but is not configuration, such
    * as session state and recovery files (on Linux: ~/.local/state/termde).
    * </summary>
    */
    string StateDirectory { get; }

    /**
    * <summary>
    * The directory holding log files (on Linux: ~/.local/state/termde/logs).
    * </summary>
    */
    string LogDirectory { get; }
}
