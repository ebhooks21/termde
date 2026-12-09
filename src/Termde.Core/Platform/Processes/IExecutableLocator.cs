/**
* IExecutableLocator.cs
* Author: Eric Hooks, 2026
* Purpose: Declares how termde finds external programs (git, dotnet, language servers,
* clipboard tools) before running them or offering features that need them.
*/

namespace Termde.Core.Platform.Processes;

/**
* <summary>
* Finds executables the way a shell does. Features use it to check that a tool is installed
* (for example to show the NuGet view only when dotnet exists) and the process runner uses
* it to report a missing program clearly.
* </summary>
*/
public interface IExecutableLocator
{
    /**
    * <summary>
    * Finds an executable. A name without a directory (such as "git") is searched for in the
    * PATH directories; a name with a directory (such as "./build.sh") is checked as given,
    * relative to the current directory.
    * </summary>
    * <param name="name">The program name or path.</param>
    * <returns>The executable's full path, or null when it is not found or not executable.</returns>
    */
    string? Find(string name);
}
