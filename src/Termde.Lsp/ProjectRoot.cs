/**
* ProjectRoot.cs
* Author: Eric Hooks, 2026
* Purpose: Finds the root folder of the project a file belongs to, which a language server is
* started for.
*/

using System.IO.Enumeration;
using Termde.Core.Files;

namespace Termde.Lsp;

/**
* <summary>
* Finds projects' root folders by the files that mark them.
* </summary>
*/
internal static class ProjectRoot
{
    /**
    * <summary>
    * Finds the root folder of a file's project: the nearest folder above the file with the
    * first marker that is found at all. In a workspace folder, folders above it are left out.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <param name="markers">The names that mark a root, the most telling first; * is any text, ? one character.</param>
    * <param name="folders">The workspace's folders.</param>
    * <returns>The folder; null when there is no marker, and the file is in no workspace folder.</returns>
    */
    public static string? Find(string path, IReadOnlyList<string> markers, IEnumerable<string> folders)
    {
        string? top = folders.Where(folder => FilePaths.IsAtOrBelow(path, folder)).MaxBy(folder => folder.Length);
        List<string> above = [];
        for (string? folder = Path.GetDirectoryName(path); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            above.Add(folder);
            if (top is not null && FilePaths.Comparer.Equals(folder, top))
            {
                break;
            }
        }

        return markers.Select(marker => above.Find(folder => Has(folder, marker))).FirstOrDefault(folder => folder is not null) ?? top;
    }

    /**
    * <summary>
    * Whether a folder has a file or folder with a marker's name.
    * </summary>
    * <param name="folder">The folder.</param>
    * <param name="marker">The marker.</param>
    * <returns>True when it has; false when the folder cannot be read.</returns>
    */
    private static bool Has(string folder, string marker)
    {
        if (!marker.AsSpan().ContainsAny('*', '?'))
        {
            return Path.Exists(Path.Combine(folder, marker));
        }

        try
        {
            return Directory.EnumerateFileSystemEntries(folder).Any(entry => FileSystemName.MatchesSimpleExpression(marker, Path.GetFileName(entry.AsSpan())));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
