/**
* Program.cs
* Author: Eric Hooks, 2026
* Purpose: Entry point of the termde executable. For now it only reports the product version;
* Phase 1 (application-host) replaces it with the host that starts the editor.
*/

using Termde.Core;

namespace Termde.App;

/**
* <summary>
* Contains the entry point the operating system calls when termde starts.
* </summary>
*/
internal static class Program
{
    /**
    * <summary>
    * Starts termde. With "--version" it prints only the version number; otherwise it prints
    * the product name and version and explains that the editor is not built yet.
    * </summary>
    * <param name="args">The command-line arguments passed to termde.</param>
    * <returns>The process exit code: 0 for success.</returns>
    */
    public static int Main(string[] args)
    {
        // Print only the version number so scripts and packaging checks can read it
        if (args.Contains("--version"))
        {
            Console.WriteLine(ProductInfo.Version);
            return 0;
        }

        Console.WriteLine($"{ProductInfo.Name} {ProductInfo.Version}");
        Console.WriteLine("The editor is under construction; see plan.md for the roadmap.");
        return 0;
    }
}
