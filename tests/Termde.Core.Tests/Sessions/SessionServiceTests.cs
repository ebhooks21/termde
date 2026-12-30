/**
* SessionServiceTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests of the session file: saved and restored only in a workspace, each part with
* a table of its own, restored in order, the state folder kept out of git, a file that cannot
* be used left alone; and of a part's table, read back from a file edited by hand.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Sessions;
using Termde.Core.Tests.Workspaces;
using Tomlyn.Model;

namespace Termde.Core.Tests.Sessions;

/**
* <summary>
* Tests of <see cref="SessionService"/> and <see cref="SessionTable"/>, with parts that record
* what they are given.
* </summary>
*/
public sealed class SessionServiceTests : IDisposable
{
    /** <summary>The folder termde opened, a plain folder until a test makes it a workspace.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-session-").FullName;

    /** <summary>The workspace of the folder.</summary> */
    private readonly TestWorkspace _workspace;

    /**
    * <summary>
    * Creates the workspace of a plain folder.
    * </summary>
    */
    public SessionServiceTests()
    {
        _workspace = new TestWorkspace(_folder);
    }

    /** <summary>Where the workspace's session file goes.</summary> */
    private string SessionFile => Path.Combine(_folder, ".termde", "state", "session.toml");

    /** <inheritdoc/> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * A plain folder has no session: nothing is written, and a session file there is not
    * restored.
    * </summary>
    */
    [Fact]
    public void APlainFolderHasNoSession()
    {
        FakePart part = new("one") { Saved = table => table.Set("x", 1) };
        SessionService sessions = Create(part);
        Assert.Null(sessions.SessionFile);
        Assert.False(sessions.Save());
        Assert.False(Directory.Exists(Path.Combine(_folder, ".termde")));

        Write("version = 1\n[one]\nx = 2\n");
        Assert.False(sessions.Restore());
        Assert.Empty(part.Restored);
    }

    /**
    * <summary>
    * A workspace's session is written to its state folder, with a comment, its version, and
    * each part's table, paths relative to the root; a part with nothing to keep is left out.
    * The folder gets an ignore file of everything, which is left as it is once there.
    * Restoring hands the parts their tables in their order, an empty one to a part the file
    * does not have.
    * </summary>
    */
    [Fact]
    public void AWorkspaceSavesEachPartsTableAndRestoresThemInOrder()
    {
        _workspace.ShowFolders(_folder);
        List<string> order = [];
        FakePart editors = new("editors", order)
        {
            Saved = table =>
            {
                SessionTable tab = table.AddTable("tabs");
                tab.SetPath("path", Path.Combine(_folder, "src", "a.cs"));
                tab.Set("selections", [(IEnumerable<int>)[1, 2, 3, 4]]);
                table.Set("recent", [0]);
            },
        };
        FakePart empty = new("empty", order);
        FakePart palette = new("palette", order) { Saved = table => table.Set("recent", ["a.b", "c"]) };
        SessionService sessions = Create(editors, empty, palette);
        Assert.Equal(SessionFile, sessions.SessionFile);
        Assert.True(sessions.Save());

        string text = File.ReadAllText(SessionFile);
        Assert.StartsWith("# The session termde restores when it opens this workspace again", text);
        Assert.Contains("version = 1\n", text);
        Assert.Contains("path = \"src/a.cs\"\n", text);
        Assert.Contains("selections = [[1, 2, 3, 4]]\n", text);
        Assert.Contains("recent = [\"a.b\", \"c\"]\n", text);
        Assert.DoesNotContain("[empty]", text);
        string ignore = Path.Combine(_folder, ".termde", "state", ".gitignore");
        Assert.Equal("# termde's own state for this workspace, never committed. termde writes this file.\n*\n", File.ReadAllText(ignore));

        Assert.True(sessions.Restore());
        Assert.Equal(["editors", "empty", "palette"], order);
        SessionTable restored = Assert.Single(Assert.Single(editors.Restored).GetTables("tabs"));
        Assert.Equal(Path.Combine(_folder, "src", "a.cs"), restored.GetPath("path"));
        Assert.Equal([[1, 2, 3, 4]], restored.GetIntLists("selections"));
        Assert.Equal([0], editors.Restored[0].GetInts("recent"));
        Assert.True(Assert.Single(empty.Restored).IsEmpty);
        Assert.Equal(["a.b", "c"], Assert.Single(palette.Restored).GetStrings("recent"));

        File.WriteAllText(ignore, "*\n!notes.md\n");
        Assert.True(sessions.Save());
        Assert.Equal("*\n!notes.md\n", File.ReadAllText(ignore));
    }

    /**
    * <summary>
    * A session file that is not valid TOML, is of another version or none, or is far
    * larger than termde writes is not restored; a part whose table is not a table gets an
    * empty one.
    * </summary>
    */
    [Fact]
    public void AFileThatCannotBeUsedIsLeftAlone()
    {
        _workspace.ShowFolders(_folder);
        FakePart part = new("one");
        SessionService sessions = Create(part);
        Assert.False(sessions.Restore());
        foreach (string text in new[] { "version = 1\n[one\n", "version = 2\n[one]\nx = 1\n", "[one]\nx = 1\n", "version = \"1\"\n" })
        {
            Write(text);
            Assert.False(sessions.Restore(), text);
        }

        Write("version = 1\n# " + new string('x', (int)SessionService.MaxFileSize) + "\n");
        Assert.False(sessions.Restore());
        Assert.Empty(part.Restored);

        Write("version = 1\none = 3\n");
        Assert.True(sessions.Restore());
        Assert.True(Assert.Single(part.Restored).IsEmpty);
    }

    /**
    * <summary>
    * A session that cannot be written, as when the state folder cannot be made, is not
    * saved; parts need names of their own.
    * </summary>
    */
    [Fact]
    public void ASessionThatCannotBeWrittenIsNotSaved()
    {
        _workspace.ShowFolders(_folder);
        File.WriteAllText(Path.Combine(_folder, ".termde"), "a file where the folder goes");
        Assert.False(Create(new FakePart("one") { Saved = table => table.Set("x", 1) }).Save());
        Assert.Throws<ArgumentException>(() => Create(new FakePart("one"), new FakePart("one")));
    }

    /**
    * <summary>
    * A table read from a file edited by hand gives the fallback for a value missing or of
    * the wrong type, skips what does not belong in a list, clamps whole numbers, and reads
    * paths from the workspace's root, full ones as they are, leaving out what cannot be a
    * path.
    * </summary>
    */
    [Fact]
    public void ValuesOfTheWrongTypeFallBack()
    {
        _workspace.ShowFolders(_folder);
        Write("""
            version = 1
            [one]
            number = "seven"
            big = 99999999999
            flag = 1
            name = 3
            names = ["a", 2, "b"]
            numbers = [1, "x", -99999999999]
            lists = [[1, 2], "x", [3, "y", 4]]
            tables = 5
            path = "../elsewhere/a.txt"
            absolute = "/etc/hosts"
            paths = ["src/", "", 7]

            """);
        FakePart part = new("one");
        Assert.True(Create(part).Restore());
        SessionTable table = Assert.Single(part.Restored);
        Assert.Equal(4, table.GetInt("number", 4));
        Assert.Equal(int.MaxValue, table.GetInt("big", 0));
        Assert.True(table.GetBool("flag", true));
        Assert.Null(table.GetString("name"));
        Assert.Equal(["a", "b"], table.GetStrings("names"));
        Assert.Equal([1, int.MinValue], table.GetInts("numbers"));
        Assert.Equal([[1, 2], [3, 4]], table.GetIntLists("lists"));
        Assert.Empty(table.GetTables("tables"));
        Assert.Equal(Path.GetFullPath(Path.Combine(_folder, "..", "elsewhere", "a.txt")), table.GetPath("path"));
        Assert.Equal("/etc/hosts", table.GetPath("absolute"));
        Assert.Equal([Path.Combine(_folder, "src")], table.GetPaths("paths"));
        Assert.Equal(9, table.GetInt("missing", 9));
        Assert.Null(table.GetPath("missing"));

        SessionTable direct = new(new TomlTable { ["paths"] = new TomlArray { "a\0b", "c" } }, _folder);
        Assert.Equal([Path.Combine(_folder, "c")], direct.GetPaths("paths"));
    }

    /**
    * <summary>
    * Creates the service of the test's workspace.
    * </summary>
    * <param name="parts">The parts, in the order they are restored.</param>
    * <returns>The service.</returns>
    */
    private SessionService Create(params ISessionPart[] parts)
    {
        return new SessionService(_workspace, parts, NullLogger<SessionService>.Instance);
    }

    /**
    * <summary>
    * Writes the session file, making its folder.
    * </summary>
    * <param name="text">What it says.</param>
    */
    private void Write(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SessionFile)!);
        File.WriteAllText(SessionFile, text);
    }

    /**
    * <summary>
    * A part that writes what the test says, and records the tables it is given to restore.
    * </summary>
    * <param name="name">Its table's name.</param>
    * <param name="order">Where the names of the parts restored go, in order; none when null.</param>
    */
    private sealed class FakePart(string name, List<string>? order = null) : ISessionPart
    {
        /** <summary>Writes the part's table; nothing when null.</summary> */
        public Action<SessionTable>? Saved { get; init; }

        /** <summary>The tables given to restore, in order.</summary> */
        public List<SessionTable> Restored { get; } = [];

        /** <inheritdoc/> */
        public string Name => name;

        /** <inheritdoc/> */
        public void Save(SessionTable table)
        {
            Saved?.Invoke(table);
        }

        /** <inheritdoc/> */
        public void Restore(SessionTable table)
        {
            order?.Add(name);
            Restored.Add(table);
        }
    }
}
