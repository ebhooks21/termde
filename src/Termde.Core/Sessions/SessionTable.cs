/**
* SessionTable.cs
* Author: Eric Hooks, 2026
* Purpose: A part's table in the session file: values written by type, and read back with a
* fallback when the file lacks them or has another type there (edited by hand, or written by
* another version of termde), and paths kept relative to the workspace's root, so a workspace
* moved with its state still finds its files.
*/

using Tomlyn.Model;

namespace Termde.Core.Sessions;

/**
* <summary>
* A table of the session file, as an <see cref="ISessionPart"/> writes and reads it. Whole
* numbers are kept as TOML integers, read back clamped to <see cref="int"/>.
* </summary>
*/
public sealed class SessionTable
{
    /** <summary>The TOML table this one writes to and reads from.</summary> */
    private readonly TomlTable _table;

    /**
    * <summary>
    * Wraps a TOML table.
    * </summary>
    * <param name="table">The table.</param>
    * <param name="root">The workspace's root, which paths are kept relative to.</param>
    */
    internal SessionTable(TomlTable table, string root)
    {
        _table = table;
        Root = root;
    }

    /** <summary>The workspace's root, which paths are kept relative to.</summary> */
    public string Root { get; }

    /** <summary>Whether the table has no values: nothing was kept, or the file has no such table.</summary> */
    public bool IsEmpty => _table.Count == 0;

    /**
    * <summary>
    * Reads a whole number.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="fallback">What to give when there is no whole number there.</param>
    * <returns>The number, clamped to <see cref="int"/>, or the fallback.</returns>
    */
    public int GetInt(string key, int fallback)
    {
        return _table.TryGetValue(key, out object? value) && value is long number ? Clamp(number) : fallback;
    }

    /**
    * <summary>
    * Reads a yes or no.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="fallback">What to give when there is no boolean there.</param>
    * <returns>The value, or the fallback.</returns>
    */
    public bool GetBool(string key, bool fallback)
    {
        return _table.TryGetValue(key, out object? value) && value is bool flag ? flag : fallback;
    }

    /**
    * <summary>
    * Reads a string.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The string; null when there is none there.</returns>
    */
    public string? GetString(string key)
    {
        return _table.TryGetValue(key, out object? value) && value is string text ? text : null;
    }

    /**
    * <summary>
    * Reads a list of strings, skipping what is not one.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The strings, in order; none when there is no list there.</returns>
    */
    public IReadOnlyList<string> GetStrings(string key)
    {
        return _table.TryGetValue(key, out object? value) && value is TomlArray list ? [.. list.OfType<string>()] : [];
    }

    /**
    * <summary>
    * Reads a list of whole numbers, skipping what is not one.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The numbers, clamped to <see cref="int"/>, in order; none when there is no list there.</returns>
    */
    public IReadOnlyList<int> GetInts(string key)
    {
        return _table.TryGetValue(key, out object? value) && value is TomlArray list ? Ints(list) : [];
    }

    /**
    * <summary>
    * Reads a list of lists of whole numbers, such as positions, skipping what is not one.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The lists, in order; none when there is no list there.</returns>
    */
    public IReadOnlyList<IReadOnlyList<int>> GetIntLists(string key)
    {
        return _table.TryGetValue(key, out object? value) && value is TomlArray list ? [.. list.OfType<TomlArray>().Select(Ints)] : [];
    }

    /**
    * <summary>
    * Reads a list of tables, as written by <see cref="AddTable"/>.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The tables, in order; none when there is no list of tables there.</returns>
    */
    public IReadOnlyList<SessionTable> GetTables(string key)
    {
        return _table.TryGetValue(key, out object? value) && value is TomlTableArray tables ? [.. tables.Select(table => new SessionTable(table, Root))] : [];
    }

    /**
    * <summary>
    * Reads a path written by <see cref="SetPath"/>.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The full path; null when there is no path there.</returns>
    */
    public string? GetPath(string key)
    {
        return GetString(key) is { } path && IsPath(path) ? Full(path) : null;
    }

    /**
    * <summary>
    * Reads a list of paths written by <see cref="SetPaths"/>, skipping what is not one.
    * </summary>
    * <param name="key">The key.</param>
    * <returns>The full paths, in order; none when there is no list there.</returns>
    */
    public IReadOnlyList<string> GetPaths(string key)
    {
        return [.. GetStrings(key).Where(IsPath).Select(Full)];
    }

    /**
    * <summary>
    * Writes a whole number.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="value">The number.</param>
    */
    public void Set(string key, int value)
    {
        _table[key] = (long)value;
    }

    /**
    * <summary>
    * Writes a yes or no.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="value">The value.</param>
    */
    public void Set(string key, bool value)
    {
        _table[key] = value;
    }

    /**
    * <summary>
    * Writes a string.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="value">The string.</param>
    */
    public void Set(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _table[key] = value;
    }

    /**
    * <summary>
    * Writes a list of strings.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="values">The strings, in order.</param>
    */
    public void Set(string key, IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        TomlArray list = [];
        foreach (string value in values)
        {
            list.Add(value);
        }

        _table[key] = list;
    }

    /**
    * <summary>
    * Writes a list of whole numbers.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="values">The numbers, in order.</param>
    */
    public void Set(string key, IEnumerable<int> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _table[key] = Array(values);
    }

    /**
    * <summary>
    * Writes a list of lists of whole numbers, such as positions.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="values">The lists, in order.</param>
    */
    public void Set(string key, IEnumerable<IEnumerable<int>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        TomlArray list = [];
        foreach (IEnumerable<int> value in values)
        {
            list.Add(Array(value));
        }

        _table[key] = list;
    }

    /**
    * <summary>
    * Writes a path, relative to the workspace's root.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="path">The full path.</param>
    */
    public void SetPath(string key, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _table[key] = Relative(path);
    }

    /**
    * <summary>
    * Writes a list of paths, each relative to the workspace's root.
    * </summary>
    * <param name="key">The key.</param>
    * <param name="paths">The full paths, in order.</param>
    */
    public void SetPaths(string key, IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        Set(key, paths.Select(Relative));
    }

    /**
    * <summary>
    * Adds a table to a list of tables, making the list the first time.
    * </summary>
    * <param name="key">The list's key.</param>
    * <returns>The new table, to write to.</returns>
    */
    public SessionTable AddTable(string key)
    {
        if (!(_table.TryGetValue(key, out object? value) && value is TomlTableArray tables))
        {
            tables = [];
            _table[key] = tables;
        }

        TomlTable added = new();
        tables.Add(added);
        return new SessionTable(added, Root);
    }

    /**
    * <summary>
    * Whether a string read can be a path: not empty, and without characters no path has.
    * </summary>
    * <param name="path">The string.</param>
    * <returns>True when it can.</returns>
    */
    private static bool IsPath(string path)
    {
        return path.Length > 0 && path.IndexOfAny(Path.GetInvalidPathChars()) < 0;
    }

    /**
    * <summary>
    * Clamps a TOML integer to <see cref="int"/>.
    * </summary>
    * <param name="number">The integer.</param>
    * <returns>The clamped value.</returns>
    */
    private static int Clamp(long number)
    {
        return (int)Math.Clamp(number, int.MinValue, int.MaxValue);
    }

    /**
    * <summary>
    * The whole numbers of a TOML array, skipping what is not one.
    * </summary>
    * <param name="list">The array.</param>
    * <returns>The numbers, clamped, in order.</returns>
    */
    private static int[] Ints(TomlArray list)
    {
        return [.. list.OfType<long>().Select(Clamp)];
    }

    /**
    * <summary>
    * Makes a TOML array of whole numbers.
    * </summary>
    * <param name="values">The numbers.</param>
    * <returns>The array.</returns>
    */
    private static TomlArray Array(IEnumerable<int> values)
    {
        TomlArray list = [];
        foreach (int value in values)
        {
            list.Add((long)value);
        }

        return list;
    }

    /**
    * <summary>
    * Makes a path relative to the workspace's root, as written; one on another drive stays
    * full.
    * </summary>
    * <param name="path">The full path.</param>
    * <returns>The relative path.</returns>
    */
    private string Relative(string path)
    {
        return Path.GetRelativePath(Root, path);
    }

    /**
    * <summary>
    * Makes a path read back full, from the workspace's root; a full one stays as it is.
    * </summary>
    * <param name="path">The path read.</param>
    * <returns>The full path.</returns>
    */
    private string Full(string path)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path, Root));
    }
}
