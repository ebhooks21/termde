/**
* ExQuitCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the commands of Vim's command line that close files and quit: the table of
* the plan, with one file open and with several, and the keys ZZ and ZQ.
*/
using Termde.Core.Buffers;
using Termde.Core.Vim;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for <see cref="ExQuitCommands"/>.
* </summary>
*/
public sealed class ExQuitCommandsTests : IDisposable
{
    /** <summary>What is said when a command would lose changes.</summary> */
    private const string Unsaved = "No write since last change (add ! to override)";

    /** <summary>What the commands work in, with the keys it gets.</summary> */
    private readonly VimTestKit _kit = new();

    /** <summary>The names of the open files.</summary> */
    private IEnumerable<string> Open => _kit.Buffers.Buffers.Select(buffer => buffer.Name);

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>With one file open, every command quits, and only those that save, save.</summary> */
    [Theory]
    [InlineData("q!", "one")]
    [InlineData("quit!", "one")]
    [InlineData("qa!", "one")]
    [InlineData("quita!", "one")]
    [InlineData("wq", "ne")]
    [InlineData("wq!", "ne")]
    [InlineData("x", "ne")]
    [InlineData("exi", "ne")]
    [InlineData("wqa", "ne")]
    [InlineData("wqa!", "ne")]
    [InlineData("xa", "ne")]
    public void WithOneFileTheyQuit(string line, string saved)
    {
        Files("a.txt");
        _kit.Press("x");

        _kit.Enter(line);

        Assert.Equal((1, saved), (_kit.Quits, Read("a.txt")));
    }

    /** <summary>With several files open, those without an "a" close the one shown, and show the one before it; the others quit.</summary> */
    [Theory]
    [InlineData("q!", 0, "one", "one")]
    [InlineData("wq", 0, "ne", "one")]
    [InlineData("wq!", 0, "ne", "one")]
    [InlineData("x", 0, "ne", "one")]
    [InlineData("qa!", 1, "one", "one")]
    [InlineData("wqa", 1, "ne", "ne")]
    [InlineData("wqa!", 1, "ne", "ne")]
    [InlineData("xa", 1, "ne", "ne")]
    public void WithSeveralOnlyThoseForAllQuit(string line, int quits, string shown, string other)
    {
        Files("a.txt", "b.txt");
        _kit.Press("x:e a.txt<CR>x");

        _kit.Enter(line);

        Assert.Equal((quits, shown, other), (_kit.Quits, Read("a.txt"), Read("b.txt")));
        if (quits == 0)
        {
            Assert.Equal(["b.txt"], Open);
            Assert.Equal(("b.txt", true), (_kit.Editor.Buffer.Name, _kit.Editor.Buffer.IsModified));
        }
    }

    /** <summary>Without changes, :q and :qa need no !, and :x writes nothing.</summary> */
    [Fact]
    public void WithoutChangesNothingIsAsked()
    {
        Files("a.txt", "b.txt", "c.txt");
        DateTime written = File.GetLastWriteTimeUtc(Path.Combine(_kit.Home, "c.txt"));

        Assert.Equal(string.Empty, _kit.Enter("x"));
        Assert.Equal(["a.txt", "b.txt"], Open);
        Assert.Equal(written, File.GetLastWriteTimeUtc(Path.Combine(_kit.Home, "c.txt")));

        Assert.Equal("\"b.txt\" 1L written", _kit.Enter("wq"));
        Assert.Equal(["a.txt"], Open);
        Assert.Equal(0, _kit.Quits);

        _kit.Enter("q");
        Assert.Equal(1, _kit.Quits);
        _kit.Enter("qa");
        Assert.Equal(2, _kit.Quits);
    }

    /** <summary>The plain commands refuse to lose changes; :qa shows the file that has them.</summary> */
    [Fact]
    public void ChangesAreNotLost()
    {
        Files("a.txt");
        _kit.Press("x");
        Assert.Equal(Unsaved, _kit.Enter("q"));

        Files("b.txt");
        Assert.Equal($"No write since last change for buffer {_kit.Buffers.Buffers[0].Id} (add ! to override)", _kit.Enter("qa"));
        Assert.Equal("a.txt", _kit.Editor.Buffer.Name);

        Assert.StartsWith("No write since last change", _kit.Enter("q"), StringComparison.Ordinal);
        Assert.Equal(["a.txt", "b.txt"], Open);
        Assert.Equal(0, _kit.Quits);
    }

    /** <summary>A file that cannot be saved keeps the commands that save from closing or quitting, with ! too.</summary> */
    [Theory]
    [InlineData("wq")]
    [InlineData("wq!")]
    [InlineData("x")]
    [InlineData("wqa")]
    [InlineData("wqa!")]
    public void AFailedSaveKeepsTheFile(string line)
    {
        EditorBuffer buffer = _kit.Buffers.CreateUntitled();
        _kit.Workbench.ShowBuffer(buffer);
        buffer.Text.Insert(0, "new");

        Assert.Equal($"No file name for buffer {buffer.Id}", _kit.Enter(line));

        Assert.Equal((0, 1), (_kit.Quits, _kit.Buffers.Buffers.Count));
    }

    /** <summary>A file changed on disk is only saved, and closed, with !.</summary> */
    [Theory]
    [InlineData("wq")]
    [InlineData("wqa")]
    public void AFileChangedOnDiskNeedsABang(string line)
    {
        Files("a.txt");
        _kit.Press("x");
        File.WriteAllText(Path.Combine(_kit.Home, "a.txt"), "from elsewhere");

        Assert.Equal("a.txt changed on disk since it was read (add ! to override)", _kit.Enter(line));
        Assert.Equal((0, "from elsewhere"), (_kit.Quits, Read("a.txt")));

        _kit.Enter(line + "!");
        Assert.Equal((1, "ne"), (_kit.Quits, Read("a.txt")));
    }

    /** <summary>:wq with a path gives a new file its name; a file that has one keeps its changes, and stays unless ! was typed.</summary> */
    [Fact]
    public void APathIsWrittenTo()
    {
        Files("a.txt");
        _kit.Press("x");

        Assert.Equal(Unsaved, _kit.Enter("wq b.txt"));
        Assert.Equal(("ne", "one", 0), (Read("b.txt"), Read("a.txt"), _kit.Quits));

        _kit.Enter("wq! b.txt");
        Assert.Equal(("one", 1), (Read("a.txt"), _kit.Quits));

        EditorBuffer buffer = _kit.Buffers.CreateUntitled();
        _kit.Workbench.ShowBuffer(buffer);
        buffer.Text.Insert(0, "new");
        _kit.Enter("x c.txt");
        Assert.Equal(("new", 1), (Read("c.txt"), _kit.Quits));
        Assert.Equal(["a.txt"], Open);
    }

    /** <summary>With no file open they all quit, and a view that shows no file closes alone.</summary> */
    [Theory]
    [InlineData("q")]
    [InlineData("wq")]
    [InlineData("x")]
    [InlineData("qa")]
    [InlineData("wqa")]
    public void WithoutAFileTheyQuit(string line)
    {
        if (!line.EndsWith('a'))
        {
            Files("a.txt");
            _kit.Workbench.OpenTextView("list", "List", [StyledLine.Plain("a")]);
            _kit.Enter(line);
            Assert.Equal((0, "a.txt"), (_kit.Quits, _kit.Editor.Buffer.Name));
            _kit.Enter("bd");
        }

        _kit.Enter(line);
        Assert.Equal(1, _kit.Quits);
        Assert.Equal("No file open", _kit.Enter("2wq"));
    }

    /** <summary>ZZ is :x and ZQ is :q!, and neither is one after an operator.</summary> */
    [Fact]
    public void KeysClose()
    {
        Files("a.txt", "b.txt", "c.txt");

        _kit.Press("xZZ");
        _kit.Loop.Until(() => _kit.Buffers.Buffers.Count == 2);
        Assert.Equal(("ne", "b.txt"), (Read("c.txt"), _kit.Editor.Buffer.Name));

        _kit.Press("xZQ");
        _kit.Loop.Until(() => _kit.Buffers.Buffers.Count == 1);
        Assert.Equal("one", Read("b.txt"));

        _kit.Press("dZ<Esc>");
        Assert.Equal(0, _kit.Quits);
        _kit.Press("ZQ");
        _kit.Loop.Until(() => _kit.Quits == 1);
    }

    /**
    * <summary>
    * Writes files and opens them.
    * </summary>
    * <param name="names">Their names; the last is shown.</param>
    */
    private void Files(params string[] names)
    {
        foreach (string name in names)
        {
            File.WriteAllText(Path.Combine(_kit.Home, name), "one");
            _kit.Enter($"e {name}");
        }
    }

    /**
    * <summary>
    * Reads a file.
    * </summary>
    * <param name="name">Its name.</param>
    * <returns>Its text.</returns>
    */
    private string Read(string name)
    {
        return File.ReadAllText(Path.Combine(_kit.Home, name));
    }
}
