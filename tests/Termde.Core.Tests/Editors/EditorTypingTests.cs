/**
* EditorTypingTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the help an editor gives while typing: Enter's indentation (kept, one
* level more after an opening bracket, between brackets, on a line of only indentation, and
* the settings that turn it down), a closing bracket going back a level, brackets and quotes
* closed in pairs, typed over, deleted together, and put around a selection, Backspace
* through indentation of spaces, and where the indentation comes from: .editorconfig, then
* the file's own, then the settings for the file's type, then the settings for every file.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Core.Notifications;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for the typing help of <see cref="Editor"/>.
* </summary>
*/
public sealed class EditorTypingTests : IDisposable
{
    /** <summary>A folder for the test's files, with an .editorconfig marked root so none above it applies.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-typing-").FullName;

    /** <summary>The settings, with the file, buffer, and editor settings registered.</summary> */
    private readonly Settings _settings = new();

    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The editors the test made, disposed at its end.</summary> */
    private readonly List<Editor> _editors = [];

    /** <summary>The settings the test set in the user's layer.</summary> */
    private readonly Dictionary<string, object> _userLayer = [];

    /**
    * <summary>
    * Registers the settings and creates the buffer manager.
    * </summary>
    */
    public EditorTypingTests()
    {
        File.WriteAllText(Path.Combine(_folder, ".editorconfig"), "root = true\n[*.ec]\nindent_style = tab\n");
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            _settings.Register(setting);
        }

        EventBus events = new(NullLogger<EventBus>.Instance);
        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(_settings, notifications, events, new ImmediateLoop(), TimeProvider.System, NullLogger<BufferManager>.Instance);
    }

    /**
    * <summary>
    * Enter gives the new line the indentation before the cursor, and the blanks after the
    * cursor go, so the text moved down starts there.
    * </summary>
    */
    [Fact]
    public void EnterKeepsTheIndentation()
    {
        Editor editor = Create("    foo", 7);
        editor.NewLine();
        editor.Type("b");
        Assert.Equal(("    foo\n    b", Selection.Caret(13)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("\tfoo   bar", 4);
        editor.NewLine();
        Assert.Equal(("\tfoo\n\tbar", Selection.Caret(6)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * After an opening bracket, Enter indents one level more; between a pair of brackets, the
    * closing one goes on the line after, at the first line's indentation.
    * </summary>
    */
    [Fact]
    public void EnterIndentsAfterAnOpeningBracket()
    {
        Editor editor = Create("if (x) { ", 9);
        editor.NewLine();
        Assert.Equal(("if (x) { \n    ", Selection.Caret(14)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("  call({})", 8);
        editor.NewLine();
        Assert.Equal(("  call({\n      \n  })", Selection.Caret(15)), (editor.Text.GetText(), editor.Selections.Primary));
        Assert.True(editor.Undo());
        Assert.Equal(("  call({})", Selection.Caret(8)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("x = [ ]", 5);
        editor.NewLine();
        Assert.Equal("x = [\n    \n]", editor.Text.GetText());
    }

    /**
    * <summary>
    * With only blanks before the cursor, Enter moves them down with it, so the line it
    * leaves is empty rather than holding trailing blanks.
    * </summary>
    */
    [Fact]
    public void EnterOnALineOfOnlyIndentationMovesItDown()
    {
        Editor editor = Create("{\n    ", 6);
        editor.NewLine();
        Assert.Equal(("{\n\n    ", Selection.Caret(7)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("  x", 2);
        editor.NewLine();
        Assert.Equal(("\n  x", Selection.Caret(3)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * With editor.auto-indent set to keep, Enter keeps the indentation and adds none after a
    * bracket; set to none, it only breaks the line. With tabs, a level is a tab.
    * </summary>
    */
    [Fact]
    public void TheSettingsDecideHowEnterIndents()
    {
        Set(EditorSettings.AutoIndentSetting.Key, EditorSettings.KeepIndent);
        Editor editor = Create("  {}", 3);
        editor.NewLine();
        Assert.Equal("  {\n  }", editor.Text.GetText());

        Set(EditorSettings.AutoIndentSetting.Key, EditorSettings.NoAutoIndent);
        editor = Create("  {   }", 3);
        editor.NewLine();
        Assert.Equal(("  {\n   }", Selection.Caret(4)), (editor.Text.GetText(), editor.Selections.Primary));

        Set(EditorSettings.AutoIndentSetting.Key, EditorSettings.BracketsIndent);
        Set(EditorSettings.InsertSpaces.Key, false);
        editor = Create("\tif {", 5);
        editor.NewLine();
        Assert.Equal("\tif {\n\t\t", editor.Text.GetText());
    }

    /**
    * <summary>
    * A closing bracket typed with only blanks before it goes back a level from the line
    * above, or to that line's indentation when it opens a bracket; elsewhere it is typed as
    * usual, and it never indents more.
    * </summary>
    */
    [Fact]
    public void AClosingBracketGoesBackALevel()
    {
        Editor editor = Create("if (x) {\n    foo();\n    ", 24);
        editor.Type("}");
        Assert.Equal(("if (x) {\n    foo();\n}", Selection.Caret(21)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("  [\n      ", 10);
        editor.Type("]");
        Assert.Equal("  [\n  ]", editor.Text.GetText());

        editor = Create("{\n    a\n  ", 10);
        editor.Type("}");
        Assert.Equal("{\n    a\n}", editor.Text.GetText());

        editor = Create("x\n  a", 5);
        editor.Type(")");
        Assert.Equal("x\n  a)", editor.Text.GetText());

        editor = Create("    a\n  ", 8);
        editor.Type(")");
        Assert.Equal("    a\n)", editor.Text.GetText());

        editor = Create("  {\n ", 5);
        editor.Type(")");
        Assert.Equal("  {\n )", editor.Text.GetText());

        Set(EditorSettings.AutoIndentSetting.Key, EditorSettings.KeepIndent);
        editor = Create("{\n    ", 6);
        editor.Type("}");
        Assert.Equal("{\n    }", editor.Text.GetText());
    }

    /**
    * <summary>
    * An opening bracket adds its closing one, with the cursor between them, and typing the
    * closing one goes over it; both are one undo step with the typing around them.
    * </summary>
    */
    [Fact]
    public void BracketsCloseThemselves()
    {
        Editor editor = Create(string.Empty, 0);
        editor.Type("f");
        editor.Type("(");
        Assert.Equal(("f()", Selection.Caret(2)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Type("[");
        editor.Type("x");
        Assert.Equal(("f([x])", Selection.Caret(4)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Type("]");
        editor.Type(")");
        Assert.Equal(("f([x])", Selection.Caret(6)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Type(")");
        Assert.Equal("f([x]))", editor.Text.GetText());

        Assert.True(editor.Undo());
        Assert.Equal(string.Empty, editor.Text.GetText());
    }

    /**
    * <summary>
    * An opening bracket adds its closing one only before a blank, the end of a line or the
    * text, or punctuation; before a word, it is typed alone.
    * </summary>
    */
    [Fact]
    public void BracketsCloseBeforeBlanksAndPunctuationOnly()
    {
        Editor editor = Create("foo", 0);
        editor.Type("(");
        Assert.Equal("(foo", editor.Text.GetText());

        editor = Create("x;", 1);
        editor.Type("{");
        Assert.Equal("x{};", editor.Text.GetText());

        editor = Create("a b", 1);
        editor.Type("[");
        Assert.Equal("a[] b", editor.Text.GetText());
    }

    /**
    * <summary>
    * A quote adds the one that ends it, but not right after a letter, a digit, or the same
    * quote, and the one added is typed over.
    * </summary>
    */
    [Fact]
    public void QuotesCloseExceptAfterAWord()
    {
        Editor editor = Create("don", 3);
        editor.Type("'");
        Assert.Equal("don'", editor.Text.GetText());

        editor = Create("x = ", 4);
        editor.Type("\"");
        Assert.Equal(("x = \"\"", Selection.Caret(5)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Type("a");
        editor.Type("\"");
        Assert.Equal(("x = \"a\"", Selection.Caret(7)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("`", 1);
        editor.Type("`");
        Assert.Equal("``", editor.Text.GetText());
    }

    /**
    * <summary>
    * Only closing characters the editor added are typed over, and only until the cursors
    * move; others are typed as usual.
    * </summary>
    */
    [Fact]
    public void OnlyAddedClosingCharactersAreTypedOver()
    {
        Editor editor = Create("()", 1);
        editor.Type(")");
        Assert.Equal("())", editor.Text.GetText());

        editor = Create(string.Empty, 0);
        editor.Type("(");
        editor.MoveCursor(CursorMove.Right);
        editor.MoveCursor(CursorMove.Left);
        editor.Type(")");
        Assert.Equal("())", editor.Text.GetText());
    }

    /**
    * <summary>
    * Backspace between an empty pair the editor added deletes both; between any other pair,
    * one character.
    * </summary>
    */
    [Fact]
    public void BackspaceDeletesAnEmptyPairTheEditorAdded()
    {
        Editor editor = Create("x", 1);
        editor.Type("[");
        editor.DeleteLeft();
        Assert.Equal(("x", Selection.Caret(1)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("[]", 1);
        editor.DeleteLeft();
        Assert.Equal("]", editor.Text.GetText());
    }

    /**
    * <summary>
    * An opening bracket or quote typed with text selected goes around the text, which stays
    * selected, in the direction it was selected.
    * </summary>
    */
    [Fact]
    public void PairsGoAroundTheSelection()
    {
        Editor editor = Create("foo bar", 0);
        editor.SetSelections(SelectionSet.Of(new Selection(4, 7)));
        editor.Type("(");
        Assert.Equal(("foo (bar)", new Selection(5, 8)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.Type("\"");
        Assert.Equal(("foo (\"bar\")", new Selection(6, 9)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("foo bar", 0);
        editor.SetSelections(SelectionSet.Of(new Selection(3, 0)));
        editor.Type("[");
        Assert.Equal(("[foo] bar", new Selection(4, 1)), (editor.Text.GetText(), editor.Selections.Primary));
    }

    /**
    * <summary>
    * Each cursor gets its pair, in one step.
    * </summary>
    */
    [Fact]
    public void EachCursorGetsItsPair()
    {
        Editor editor = Create("a\nb", 0);
        editor.SetSelections(new SelectionSet([Selection.Caret(1), Selection.Caret(3)]));
        editor.Type("(");
        Assert.Equal("a()\nb()", editor.Text.GetText());
        Assert.Equal([Selection.Caret(2), Selection.Caret(6)], editor.Selections.Selections);
        editor.Type(")");
        Assert.Equal([Selection.Caret(3), Selection.Caret(7)], editor.Selections.Selections);
        Assert.Equal("a()\nb()", editor.Text.GetText());
    }

    /**
    * <summary>
    * With the pair settings off, brackets and quotes are typed alone, replacing the
    * selected text.
    * </summary>
    */
    [Fact]
    public void ThePairSettingsTurnPairsOff()
    {
        Set(EditorSettings.AutoCloseBrackets.Key, false);
        Editor editor = Create(string.Empty, 0);
        editor.Type("(");
        editor.Type("\"");
        Assert.Equal("(\"\"", editor.Text.GetText());

        Set(EditorSettings.AutoCloseQuotes.Key, false);
        editor = Create("foo", 0);
        editor.SetSelections(SelectionSet.Of(new Selection(0, 3)));
        editor.Type("'");
        Assert.Equal("'", editor.Text.GetText());
    }

    /**
    * <summary>
    * Backspace in indentation that ends in spaces deletes back to the tab stop before;
    * after text, or after a tab, it deletes one character.
    * </summary>
    */
    [Fact]
    public void BackspaceDeletesIndentationALevelAtATime()
    {
        Editor editor = Create("      x", 6);
        editor.DeleteLeft();
        Assert.Equal(("    x", Selection.Caret(4)), (editor.Text.GetText(), editor.Selections.Primary));
        editor.DeleteLeft();
        Assert.Equal(("x", Selection.Caret(0)), (editor.Text.GetText(), editor.Selections.Primary));

        editor = Create("a   ", 4);
        editor.DeleteLeft();
        Assert.Equal("a  ", editor.Text.GetText());

        editor = Create("\t x", 2);
        editor.DeleteLeft();
        Assert.Equal("\tx", editor.Text.GetText());
    }

    /**
    * <summary>
    * The indentation in effect comes from the file's .editorconfig for what it says, then
    * from how the file is already indented, then from the settings; editor.detect-indentation
    * turns the second off.
    * </summary>
    */
    [Fact]
    public void IndentationComesFromEditorConfigThenTheFileThenTheSettings()
    {
        Editor tabs = Open("tabs.txt", "a {\n\tb\n}\n");
        Editor two = Open("two.txt", "a {\n  b\n  {\n    c\n  }\n}\n");
        Editor configured = Open("two.ec", "a {\n  b\n}\n");
        Editor plain = Open("plain.txt", "a\nb\n");

        Assert.Equal((false, 4), (tabs.Options.InsertSpaces, tabs.Options.IndentSize));
        Assert.Equal((true, 2), (two.Options.InsertSpaces, two.Options.IndentSize));
        Assert.Equal((false, 4), (configured.Options.InsertSpaces, configured.Options.IndentSize));
        Assert.Equal((true, 4), (plain.Options.InsertSpaces, plain.Options.IndentSize));

        two.SetSelections(SelectionSet.Caret(3));
        two.NewLine();
        Assert.StartsWith("a {\n  \n", two.Text.GetText(), StringComparison.Ordinal);

        Set(EditorSettings.DetectIndentation.Key, false);
        Assert.Equal((true, 4), (tabs.Options.InsertSpaces, tabs.Options.IndentSize));
        Assert.Equal((true, 4), (two.Options.InsertSpaces, two.Options.IndentSize));
        Assert.Equal((false, 4), (configured.Options.InsertSpaces, configured.Options.IndentSize));
    }

    /**
    * <summary>
    * Under the file's own indentation, the settings for its file type come first: the user's
    * over the type's own, which are over the settings for every file; a file type chosen for
    * a buffer brings its settings with it.
    * </summary>
    */
    [Fact]
    public void TheFileTypesSettingsComeBeforeThoseForEveryFile()
    {
        Editor makefile = Open("Makefile", "all:\n");
        Editor indented = Open("GNUmakefile", "all:\n  echo\n");
        Editor yaml = Open("a.yaml", "a: 1\n");
        Editor text = Open("a.txt", "a\n");
        Set(EditorSettings.TabSize.Key, 3L);

        Assert.Equal((false, 3), (makefile.Options.InsertSpaces, makefile.Options.TabSize));
        Assert.Equal((true, 2), (indented.Options.InsertSpaces, indented.Options.IndentSize));
        Assert.Equal((true, 2), (yaml.Options.InsertSpaces, yaml.Options.TabSize));
        Assert.Equal((true, 3), (text.Options.InsertSpaces, text.Options.TabSize));

        _settings.SetLayer(
            ConfigurationLayer.User,
            new Dictionary<string, object>(_userLayer),
            new Dictionary<string, IReadOnlyDictionary<string, object>> { ["yaml"] = new Dictionary<string, object> { [EditorSettings.TabSize.Key] = 6L } });
        Assert.Equal(6, yaml.Options.TabSize);

        Assert.True(FileTypeRegistry.BuiltIn.TryGet("makefile", out FileTypeDefinition? type));
        _buffers.SetFileType(text.Buffer, type);
        Assert.False(text.Options.InsertSpaces);
    }

    /**
    * <summary>
    * Disposes the editors and the buffers, and deletes the test's folder.
    * </summary>
    */
    public void Dispose()
    {
        foreach (Editor editor in _editors)
        {
            editor.Dispose();
        }

        _buffers.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Creates an editor of an untitled buffer with some text and the cursor at an offset.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The cursor's offset.</param>
    * <returns>The editor.</returns>
    */
    private Editor Create(string text, int caret)
    {
        EditorBuffer buffer = _buffers.CreateUntitled();
        buffer.Text.Insert(0, text);
        Editor editor = new(buffer, _settings);
        _editors.Add(editor);
        editor.SetSize(40, 10);
        editor.SetSelections(SelectionSet.Caret(caret));
        return editor;
    }

    /**
    * <summary>
    * Opens a file with some text in an editor.
    * </summary>
    * <param name="name">The file's name in the test's folder.</param>
    * <param name="text">The text.</param>
    * <returns>The editor.</returns>
    */
    private Editor Open(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, text);
        Editor editor = new(_buffers.Open(path), _settings);
        _editors.Add(editor);
        editor.SetSize(40, 10);
        return editor;
    }

    /**
    * <summary>
    * Sets a setting in the user's layer, keeping the others set there.
    * </summary>
    * <param name="key">The setting.</param>
    * <param name="value">Its value.</param>
    */
    private void Set(string key, object value)
    {
        _userLayer[key] = value;
        _settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object>(_userLayer));
    }

    /**
    * <summary>
    * A loop that runs posted work at once, on the caller's thread.
    * </summary>
    */
    private sealed class ImmediateLoop : IEditorLoop
    {
        /** <inheritdoc/> */
        public void Post(Action work)
        {
            work();
        }
    }
}
