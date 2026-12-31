/**
* ExFileCommandsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the commands of Vim's command line for files and buffers, with real files.
*/
using Termde.Core.Buffers;
using Termde.Core.Vim;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for <see cref="ExFileCommands"/>.
* </summary>
*/
public sealed class ExFileCommandsTests : IDisposable
{
    /** <summary>What the commands work in, with the keys it gets.</summary> */
    private readonly VimTestKit _kit = new();

    /** <summary>The file shown.</summary> */
    private EditorBuffer Shown => _kit.Editor.Buffer;

    /** <inheritdoc/> */
    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_kit.Home))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        _kit.Dispose();
    }

    /** <summary>:w saves the file, and refuses what a menu would ask about until ! is typed.</summary> */
    [Fact]
    public void AFileIsSaved()
    {
        string path = Put("a.txt", "one\ntwo\n");
        _kit.Enter("e a.txt");
        _kit.Press("x");

        Assert.Equal("\"a.txt\" 3L written", _kit.Enter("w"));
        Assert.Equal("ne\ntwo\n", File.ReadAllText(path));
        Assert.False(Shown.IsModified);

        _kit.Press("x");
        Put("a.txt", "from elsewhere\n");
        Assert.Equal("a.txt changed on disk since it was read (add ! to override)", _kit.Enter("w"));
        Assert.Equal("from elsewhere\n", File.ReadAllText(path));
        Assert.True(Shown.IsModified);
        Assert.Equal("\"a.txt\" 3L written", _kit.Enter("w!"));
        Assert.Equal("e\ntwo\n", File.ReadAllText(path));
    }

    /** <summary>A read-only file is only saved with !, and stays read-only.</summary> */
    [Fact]
    public void AReadOnlyFileNeedsABang()
    {
        string path = Put("a.txt", "one");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        _kit.Enter("e a.txt");
        _kit.Press("x");

        Assert.Equal("a.txt is read-only (add ! to override)", _kit.Enter("w"));
        Assert.Equal("one", File.ReadAllText(path));

        Assert.Equal("\"a.txt\" 1L written", _kit.Enter("w!"));
        Assert.Equal("ne", File.ReadAllText(path));
        Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly));
        Assert.True(Shown.File.IsReadOnly);
        Assert.False(Shown.IsModified);
    }

    /** <summary>:w with a path writes a copy, or some lines, and the file shown keeps its name and its changes.</summary> */
    [Fact]
    public void ACopyIsWritten()
    {
        Put("a.txt", "one\r\ntwo\r\nthree\r\n");
        string copy = Path.Combine(_kit.Home, "b c.txt");
        _kit.Enter("e a.txt");
        _kit.Press("x");

        Assert.Equal("\"b c.txt\" 4L written", _kit.Enter("w b\\ c.txt"));
        Assert.Equal("ne\r\ntwo\r\nthree\r\n", File.ReadAllText(copy));
        Assert.Equal(("a.txt", true), (Shown.Name, Shown.IsModified));

        Assert.Equal("File exists (add ! to override)", _kit.Enter("1,2w b\\ c.txt"));
        Assert.Equal("\"b c.txt\" 2L written", _kit.Enter("1,2w! b\\ c.txt"));
        Assert.Equal("ne\r\ntwo\r\n", File.ReadAllText(copy));

        Assert.Equal("Use ! to write partial buffer", _kit.Enter("1w"));
        Assert.Equal("Use ! to write partial buffer", _kit.Enter("1w a.txt"));
        Assert.Equal("one\r\ntwo\r\nthree\r\n", File.ReadAllText(Path.Combine(_kit.Home, "a.txt")));
        Assert.Equal("\"a.txt\" 4L written", _kit.Enter("w %"));

        _kit.Enter("e b\\ c.txt");
        Assert.Equal($"The file is open in buffer {_kit.Buffers.Buffers[0].Id}", _kit.Enter("w! a.txt"));
        Assert.Equal("\"new/d.txt\" 3L written", _kit.Enter("w new/d.txt"));
        Assert.StartsWith("Cannot write a.txt/x: ", _kit.Enter("w a.txt/x"), StringComparison.Ordinal);
        Assert.Equal("Writing to a program is not supported", _kit.Enter("w !sh"));
        Assert.Equal("Adding to a file is not supported", _kit.Enter("w >>a.txt"));
    }

    /** <summary>A new file has to be given a name, which it then keeps; :saveas gives another.</summary> */
    [Fact]
    public void AFileGetsAName()
    {
        New("one\ntwo");
        Assert.Equal($"No file name for buffer {Shown.Id}", _kit.Enter("w"));
        Assert.Equal("No file name", _kit.Enter("1w!"));
        Assert.Equal("No file name", _kit.Enter("e!"));

        Assert.Equal("\"a.txt\" 2L written", _kit.Enter("w a.txt"));
        Assert.Equal(("a.txt", false), (Shown.Name, Shown.IsModified));

        Put("b.txt", "b");
        Assert.Equal("File exists (add ! to override)", _kit.Enter("sav b.txt"));
        Assert.Equal("a.txt", Shown.Name);
        Assert.Equal("\"b.txt\" 2L written", _kit.Enter("sav! b.txt"));
        Assert.Equal("b.txt", Shown.Name);
        Assert.Equal("one\ntwo", File.ReadAllText(Path.Combine(_kit.Home, "b.txt")));

        Directory.CreateDirectory(Path.Combine(_kit.Home, "folder"));
        Assert.Equal("folder is a folder", _kit.Enter("w folder"));
    }

    /** <summary>:wa saves what has changes, also past a file that cannot be saved.</summary> */
    [Fact]
    public void AllFilesAreSaved()
    {
        Assert.Equal("0 files written", _kit.Enter("wa"));

        New("new");
        int unnamed = Shown.Id;
        foreach (string name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            Put(name, "one");
            _kit.Enter($"e {name}");
            _kit.Press(name == "c.txt" ? string.Empty : "x");
        }

        Assert.Equal($"No file name for buffer {unnamed}", _kit.Enter("wa"));
        Assert.Equal("ne", File.ReadAllText(Path.Combine(_kit.Home, "a.txt")));
        Assert.Equal("ne", File.ReadAllText(Path.Combine(_kit.Home, "b.txt")));

        _kit.Enter($"bd! {unnamed}");
        _kit.Press("x");
        Assert.Equal("1 file written", _kit.Enter("wa"));
    }

    /** <summary>:e reads the file again, with ! also over changes, which undo brings back; and :e # goes to the file before.</summary> */
    [Fact]
    public void AFileIsReadAgain()
    {
        Put("a.txt", "one");
        Put("b.txt", "two");
        _kit.Enter("e a.txt");
        Assert.Equal("No alternate file", _kit.Enter("e #"));

        _kit.Press("x");
        Assert.Equal("No write since last change (add ! to override)", _kit.Enter("e"));
        Assert.Equal("|ne", _kit.Shown);

        Assert.Equal(string.Empty, _kit.Enter("e!"));
        Assert.Equal(("one", false), (Shown.Text.Current.GetText(), Shown.IsModified));
        _kit.Press("u0");
        Assert.Equal("|ne", _kit.Shown);
        Assert.Equal(string.Empty, _kit.Enter("e! a.txt"));
        _kit.Press("0");
        Assert.Equal("|one", _kit.Shown);

        // Another file is shown with the changes kept
        _kit.Press("x");
        _kit.Enter("e! b.txt");
        _kit.Enter("e #");
        Assert.Equal(("a.txt", true), (Shown.Name, Shown.IsModified));
        File.Delete(Path.Combine(_kit.Home, "a.txt"));
        Assert.StartsWith("Cannot read a.txt: ", _kit.Enter("e!"), StringComparison.Ordinal);
    }

    /** <summary>:ls lists the open files in the bottom panel, and :b, :bn, :bp, and :b# go to them.</summary> */
    [Fact]
    public void OpenFilesAreListedAndShown()
    {
        Assert.Equal("No file open", _kit.Enter("ls"));
        Assert.Equal("No file open", _kit.Enter("bn"));
        int[] ids = [.. OpenThree().Select(buffer => buffer.Id)];
        _kit.Press("x");

        Assert.Equal(string.Empty, _kit.Enter("ls"));
        TextView list = Assert.IsType<TextView>(_kit.Workbench.Current.BottomPanel.ActiveView);
        Assert.Equal(ExFileCommands.BuffersViewId, _kit.Workbench.GetPanelViewId(WorkbenchRegion.BottomPanel));
        Assert.Equal([$"{ids[0],3}  h   \"a.txt\"", $"{ids[1],3} #h   \"b.txt\"", $"{ids[2],3} %a + \"c.txt\""], list.Lines.Select(line => line.Text));
        Assert.True(_kit.Workbench.IsRegionVisible(WorkbenchRegion.BottomPanel));

        AssertShown("bn", "a.txt");
        AssertShown("bp", "c.txt");
        AssertShown("bN 2", "a.txt");
        AssertShown("4bn", "b.txt");
        AssertShown("b#", "a.txt");
        AssertShown($"b {ids[2]}", "c.txt");
        AssertShown($"{ids[1]}b", "b.txt");
        AssertShown("b", "b.txt");
        Assert.Equal("Positive count required", _kit.Enter("bn 0"));
        Assert.Equal("Trailing characters: x", _kit.Enter("bn x"));
        Assert.Equal("More than one match for txt", _kit.Enter("b txt"));
        Assert.Equal("Buffer 99 does not exist", _kit.Enter("99b"));
    }

    /** <summary>:bd closes files, but not one with changes unless ! is typed, nor any when one of them is not there.</summary> */
    [Fact]
    public void FilesAreClosed()
    {
        int[] ids = [.. OpenThree().Select(buffer => buffer.Id)];
        _kit.Press("x");

        Assert.Equal($"No write since last change for buffer {ids[2]} (add ! to override)", _kit.Enter("bd"));
        Assert.Equal("No matching buffer for zz", _kit.Enter("bd a.txt zz"));
        Assert.Equal(3, _kit.Buffers.Buffers.Count);

        Assert.Equal(string.Empty, _kit.Enter($"bd! a.txt {ids[2]}"));
        Assert.Equal(["b.txt"], _kit.Buffers.Buffers.Select(buffer => buffer.Name));
        Assert.Equal("b.txt", Shown.Name);
        Assert.Equal(string.Empty, _kit.Enter("bd!"));
        Assert.Empty(_kit.Buffers.Buffers);
        Assert.Equal("No file open", _kit.Enter("w"));
        Assert.Equal("No file open", _kit.Enter("sav x"));
    }

    /** <summary>:checktime notices a file changed elsewhere.</summary> */
    [Fact]
    public void FilesAreCheckedForChanges()
    {
        string path = Put("a.txt", "one");
        _kit.Enter("e a.txt");
        File.WriteAllText(path, "two, longer");

        _kit.Enter("checkt");

        _kit.Loop.Until(() => _kit.Shown == "|two, longer");
    }

    /**
    * <summary>
    * Writes a file.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="text">Its text.</param>
    * <returns>Its path.</returns>
    */
    private string Put(string name, string text)
    {
        string path = Path.Combine(_kit.Home, name);
        File.WriteAllText(path, text);
        return path;
    }

    /**
    * <summary>
    * Shows a new file, with changes.
    * </summary>
    * <param name="text">Its text.</param>
    */
    private void New(string text)
    {
        EditorBuffer buffer = _kit.Buffers.CreateUntitled();
        _kit.Workbench.ShowBuffer(buffer);
        buffer.Text.Insert(0, text);
    }

    /**
    * <summary>
    * Opens three files.
    * </summary>
    * <returns>The files; the last is shown, and the second was before it.</returns>
    */
    private IReadOnlyList<EditorBuffer> OpenThree()
    {
        foreach (string name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            Put(name, name);
            _kit.Enter($"e {name}");
        }

        return _kit.Buffers.Buffers;
    }

    /**
    * <summary>
    * Checks which file a command shows.
    * </summary>
    * <param name="line">The command.</param>
    * <param name="name">The file's name.</param>
    */
    private void AssertShown(string line, string name)
    {
        Assert.Equal((string.Empty, name), (_kit.Enter(line), Shown.Name));
    }
}
