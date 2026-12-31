/**
* DocumentUri.cs
* Author: Eric Hooks, 2026
* Purpose: Writes files' paths as the addresses language servers name them by, and reads them.
*/

namespace Termde.Lsp.Protocol;

/**
* <summary>
* Converts paths to <c>file:</c> addresses and back, escaping as VS Code does, which servers
* are tried with: everything but letters, digits, and <c>- . _ ~ /</c>. .NET's Uri leaves
* characters some servers do not take, and reads "%20" in a path as a space.
* </summary>
*/
public static class DocumentUri
{
    /** <summary>What the address of a file starts with.</summary> */
    private const string Scheme = "file://";

    /**
    * <summary>
    * Writes a path as an address.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The address, such as "file:///home/me/a%20b.cs".</returns>
    */
    public static string FromPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string slashed = Path.DirectorySeparatorChar == '\\' ? path.Replace('\\', '/') : path;
        string escaped = string.Join('/', slashed.Split('/').Select(Uri.EscapeDataString));

        // C:/a is /C:/a in an address, and //server/share already names its host
        return slashed.StartsWith("//", StringComparison.Ordinal) ? $"file:{escaped}" : slashed[0] == '/' ? Scheme + escaped : $"{Scheme}/{escaped}";
    }

    /**
    * <summary>
    * Reads the path of an address.
    * </summary>
    * <param name="uri">The address, escaped in any way.</param>
    * <returns>The full path; null when it is not a file's.</returns>
    */
    public static string? ToPath(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string rest = Uri.UnescapeDataString(uri[Scheme.Length..]);
        if (Path.DirectorySeparatorChar == '\\')
        {
            string path = rest.Length > 2 && rest[0] == '/' && rest[2] == ':' ? rest[1..] : $"//{rest}";
            return path.Replace('/', '\\');
        }

        int start = rest.IndexOf('/', StringComparison.Ordinal);
        return start < 0 ? null : rest[start..];
    }
}
