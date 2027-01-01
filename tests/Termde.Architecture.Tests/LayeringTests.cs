/**
* LayeringTests.cs
* Author: Eric Hooks, 2026
* Purpose: Enforces the dependency rules between termde assemblies. Most importantly, the
* editor core must never depend on a user interface library, which keeps the planned
* client/server architecture possible, and the built-in extensions use only the contracts,
* as plugins do, with no library depending on them.
*/

using System.Reflection;

namespace Termde.Architecture.Tests;

/**
* <summary>
* Checks the assemblies each termde library references once compiled. The compiler records
* only the references that code actually uses, so these tests catch real dependencies, not
* just project file settings.
* </summary>
*/
public sealed class LayeringTests
{
    /**
    * <summary>
    * The assembly name of the termde executable (Termde.App). No library may depend on it.
    * </summary>
    */
    private const string AppAssembly = "termde";

    /**
    * <summary>
    * Matches every assembly from the Spectre family (Spectre.Tui, Spectre.Console, and so on).
    * </summary>
    */
    private const string SpectreFamily = "Spectre.*";

    /**
    * <summary>
    * Matches termde's built-in extensions, which only the application references: they are
    * leaves, added to termde as a plugin would be.
    * </summary>
    */
    private const string ExtensionsFamily = "Termde.Extensions.*";

    /**
    * <summary>
    * Each library and the assemblies it must not reference. A name ending in ".*" forbids
    * the whole family of assemblies with that prefix.
    * </summary>
    */
    public static TheoryData<string, string[]> ForbiddenReferences => new()
    {
        // Contracts stand alone, so plugins can reference them without the rest of the editor
        { "Termde.Sdk", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily, ExtensionsFamily] },

        // The core is headless: no frontend and no user interface library
        { "Termde.Core", ["Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily, ExtensionsFamily] },

        // The language server client is headless too, and knows no language
        { "Termde.Lsp", ["Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily, ExtensionsFamily] },

        // So is version control with git
        { "Termde.Vcs.Git", ["Termde.Lsp", "Termde.Tui", AppAssembly, SpectreFamily, ExtensionsFamily] },

        // Frontends never depend on the application host
        { "Termde.Tui", ["Termde.Lsp", "Termde.Vcs.Git", AppAssembly, ExtensionsFamily] },

        // Built-in extensions are written only against the contracts, as plugins are
        { "Termde.Extensions.Cpp", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily] },
        { "Termde.Extensions.CSharp", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily] },
        { "Termde.Extensions.FileFinder", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily] },
        { "Termde.Extensions.Go", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily] },
        { "Termde.Extensions.Python", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily] },
        { "Termde.Extensions.Rust", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily] },
        { "Termde.Extensions.TypeScript", ["Termde.Core", "Termde.Lsp", "Termde.Tui", "Termde.Vcs.Git", AppAssembly, SpectreFamily] },
    };

    /**
    * <summary>
    * Verifies that a library references none of the assemblies forbidden for it.
    * </summary>
    * <param name="assemblyName">The termde library under test.</param>
    * <param name="forbidden">Assembly names, or ".*" families, the library must not reference.</param>
    */
    [Theory]
    [MemberData(nameof(ForbiddenReferences))]
    public void LibraryDoesNotReferenceForbiddenAssemblies(string assemblyName, string[] forbidden)
    {
        Assembly assembly = Assembly.Load(new AssemblyName(assemblyName));

        string[] violations = assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(referenceName => forbidden.Any(rule => Matches(referenceName, rule)))
            .ToArray();

        Assert.True(
            violations.Length == 0,
            $"{assemblyName} must not reference: {string.Join(", ", violations)}");
    }

    /**
    * <summary>
    * Checks whether an assembly name matches a rule: an exact name, or a family such as
    * "Spectre.*" that matches every name starting with "Spectre.".
    * </summary>
    * <param name="referenceName">The referenced assembly's name.</param>
    * <param name="rule">An exact assembly name, or a prefix ending in ".*".</param>
    * <returns>True when the name matches the rule.</returns>
    */
    private static bool Matches(string referenceName, string rule)
    {
        if (rule.EndsWith(".*", StringComparison.Ordinal))
        {
            // Keep the trailing dot so "Spectre.*" does not match an unrelated "SpectreX"
            string prefix = rule[..^1];
            return referenceName.StartsWith(prefix, StringComparison.Ordinal);
        }

        return string.Equals(referenceName, rule, StringComparison.Ordinal);
    }
}
