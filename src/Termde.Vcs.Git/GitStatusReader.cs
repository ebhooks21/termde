/**
* GitStatusReader.cs
* Author: Eric Hooks, 2026
* Purpose: Reads what "git status --porcelain=v2 --branch -z" prints.
*/

using System.Globalization;
using Termde.Sdk.VersionControl;

namespace Termde.Vcs.Git;

/**
* <summary>
* Reads git's status.
* </summary>
*/
public static class GitStatusReader
{
    /**
    * <summary>
    * Reads a status.
    * </summary>
    * <param name="output">What git printed.</param>
    * <param name="root">The repository's folder, which git's paths are from.</param>
    * <returns>What is checked out, and the changes, in git's order.</returns>
    */
    public static (BranchStatus Branch, IReadOnlyList<FileChange> Changes) Read(string output, string root)
    {
        ArgumentNullException.ThrowIfNull(output);
        BranchStatus branch = new(null, null);
        List<FileChange> changes = [];
        string[] entries = output.Split('\0');
        for (int index = 0; index < entries.Length; index++)
        {
            string entry = entries[index];
            if (entry.Length < 3)
            {
                continue;
            }

            switch (entry[0])
            {
                case '#':
                    branch = ReadHeader(branch, entry);
                    break;
                case '1' when Field(entry, 8) is { } path:
                    changes.Add(new FileChange(FullPath(path), KindOf(entry[2]), KindOf(entry[3])));
                    break;
                case '2' when Field(entry, 9) is { } path:
                    // The next entry is the name it had
                    string? original = index + 1 < entries.Length ? FullPath(entries[++index]) : null;
                    changes.Add(new FileChange(FullPath(path), KindOf(entry[2]), KindOf(entry[3]), original));
                    break;
                case 'u' when Field(entry, 10) is { } path:
                    changes.Add(new FileChange(FullPath(path), null, FileChangeKind.Conflicted));
                    break;
                case '?':
                    changes.Add(new FileChange(FullPath(entry[2..]), null, FileChangeKind.Untracked));
                    break;
            }
        }

        return (branch, changes);

        string FullPath(string path)
        {
            return Path.Combine(root, path);
        }
    }

    /**
    * <summary>
    * Reads a line about the branch.
    * </summary>
    * <param name="branch">What the lines before said.</param>
    * <param name="line">The line.</param>
    * <returns>What is known with it.</returns>
    */
    private static BranchStatus ReadHeader(BranchStatus branch, string line)
    {
        string[] words = line.Split(' ', 3);
        return words is not [_, string name, string value] ? branch : name switch
        {
            "branch.oid" => branch with { Commit = value == "(initial)" ? null : value },
            "branch.head" => branch with { Name = value == "(detached)" ? null : value },
            "branch.upstream" => branch with { Upstream = value },
            "branch.ab" when value.Split(' ') is [string ahead, string behind] => branch with { Ahead = Count(ahead), Behind = Count(behind) },
            _ => branch,
        };

        static int Count(string text)
        {
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int count) ? Math.Abs(count) : 0;
        }
    }

    /**
    * <summary>
    * Gives the last field of an entry, which may have spaces in it.
    * </summary>
    * <param name="entry">The entry.</param>
    * <param name="before">How many fields are before it.</param>
    * <returns>The field; null when the entry has fewer.</returns>
    */
    private static string? Field(string entry, int before)
    {
        string[] fields = entry.Split(' ', before + 1);
        return fields.Length > before ? fields[before] : null;
    }

    /**
    * <summary>
    * Reads git's letter for a change.
    * </summary>
    * <param name="letter">The letter.</param>
    * <returns>The change; null for none.</returns>
    */
    private static FileChangeKind? KindOf(char letter)
    {
        return letter switch
        {
            '.' => null,
            'A' => FileChangeKind.Added,
            'D' => FileChangeKind.Deleted,
            'R' or 'C' => FileChangeKind.Renamed,
            'U' => FileChangeKind.Conflicted,
            _ => FileChangeKind.Modified,
        };
    }
}
