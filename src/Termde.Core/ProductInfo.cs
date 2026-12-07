/**
* ProductInfo.cs
* Author: Eric Hooks, 2026
* Purpose: Provides the product name and the version of the running build, for display in
* the user interface and for "termde --version".
*/

using System.Reflection;

namespace Termde.Core;

/**
* <summary>
* Identifies the product: its name and the version of the running build.
* </summary>
*/
public static class ProductInfo
{
    /**
    * <summary>
    * The product name shown to users.
    * </summary>
    */
    public const string Name = "termde";

    /**
    * <summary>
    * The version of the running build, such as "0.1.0" or "0.2.0-preview.1".
    * Build metadata (the "+commit" suffix the SDK adds) is removed.
    * </summary>
    */
    public static string Version { get; } = ReadVersion();

    /**
    * <summary>
    * Reads the version stamped into this assembly at build time.
    * </summary>
    * <returns>The version without build metadata.</returns>
    */
    private static string ReadVersion()
    {
        Assembly assembly = typeof(ProductInfo).Assembly;
        string? informationalVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        // Fall back to the numeric assembly version if no informational version was stamped
        if (string.IsNullOrWhiteSpace(informationalVersion))
        {
            return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        }

        // The SDK appends "+<commit hash>" as build metadata; users only need the version itself
        int metadataStart = informationalVersion.IndexOf('+', StringComparison.Ordinal);
        return metadataStart >= 0 ? informationalVersion[..metadataStart] : informationalVersion;
    }
}
