/**
* PathCompletion.cs
* Author: Eric Hooks, 2026
* Purpose: The items of the Open File pick list for the path typed: the entries of the folder
* the path names so far (folders first, each completing the path with Tab or Enter, then
* files), filtered by the name after the last slash; hidden entries only once the name typed
* starts with a dot, as shells complete them. For Open Folder, the folders alone, which Enter
* chooses, with the folder typed itself first.
*/

using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Lists a folder's entries for a pick list whose text is a path (<see cref="PickList{T}.ItemsFor"/>).
* The values are full paths. The last folder listed is kept, so typing a name does not read
* the folder again.
* </summary>
* <param name="resolve">Turns the folder part of the text into a full path, such as from the workspace folder.</param>
* <param name="foldersOnly">Whether to list folders alone, which Enter chooses and Tab completes, after an item "." for the folder typed itself.</param>
*/
public sealed class PathCompletion(Func<string, string> resolve, bool foldersOnly = false)
{
    /** <summary>The title of the item for the folder typed itself, when listing folders alone.</summary> */
    public const string ThisFolder = ".";

    /** <summary>The most entries a folder lists, so a huge folder cannot stall the editor.</summary> */
    public const int MaxEntries = 10_000;

    /** <summary>The folder part of the text last listed; null before the first.</summary> */
    private string? _folderText;

    /** <summary>Whether hidden entries were listed.</summary> */
    private bool _hidden;

    /** <summary>The items last listed.</summary> */
    private IReadOnlyList<PickListItem<string>> _items = [];

    /**
    * <summary>
    * The items for a path typed: the entries of the folder up to its last slash, filtered by
    * the rest.
    * </summary>
    * <param name="text">The path typed, from the workspace folder, "~", or "/".</param>
    * <returns>The items, and the name that filters them.</returns>
    */
    public PickListItems<string> ItemsFor(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int slash = text.LastIndexOf('/');
        string folderText = text[..(slash + 1)];
        string name = text[(slash + 1)..];
        bool hidden = name.StartsWith('.');
        if (folderText != _folderText || hidden != _hidden)
        {
            _folderText = folderText;
            _hidden = hidden;
            _items = List(folderText, hidden);
        }

        return new PickListItems<string>(_items, name);
    }

    /**
    * <summary>
    * Lists a folder's entries: folders first, each with a slash and completing the path,
    * then files, each in order of name. A folder that cannot be read lists nothing.
    * </summary>
    * <param name="folderText">The folder as typed, ending in a slash, or empty for the folder paths start from.</param>
    * <param name="hidden">Whether to list entries whose names start with a dot.</param>
    * <returns>The items.</returns>
    */
    private List<PickListItem<string>> List(string folderText, bool hidden)
    {
        List<(string Name, string Path, bool IsFolder)> entries = [];
        string folder;
        try
        {
            folder = resolve(folderText.Length == 0 ? "." : folderText);
            foreach (string path in Directory.EnumerateFileSystemEntries(folder).Take(MaxEntries))
            {
                string name = Path.GetFileName(path);
                bool isFolder = Directory.Exists(path);
                if ((hidden || !name.StartsWith('.')) && (isFolder || !foldersOnly))
                {
                    entries.Add((name, path, isFolder));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }

        List<PickListItem<string>> items =
        [
            .. entries
                .OrderBy(entry => !entry.IsFolder)
                .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Name, StringComparer.Ordinal)
                .Select(entry => entry.IsFolder
                    ? new PickListItem<string>(entry.Path, entry.Name + "/") { Completion = folderText + entry.Name + "/", CompletesOnAccept = !foldersOnly }
                    : new PickListItem<string>(entry.Path, entry.Name)),
        ];
        if (foldersOnly)
        {
            items.Insert(0, new PickListItem<string>(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), ThisFolder) { Description = "this folder" });
        }

        return items;
    }
}
