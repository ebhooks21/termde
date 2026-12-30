/**
* ConfigurationReaderTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading configuration files: settings with their checks and lines,
* unknown settings with suggestions, TOML errors, key bindings in both TOML forms, settings
* for file types, and file associations.
*/

using Termde.Core.Configuration;
using Termde.Core.FileTypes;
using Termde.Core.Keymaps;
using Termde.Sdk.Configuration;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;

namespace Termde.Core.Tests.Configuration;

/**
* <summary>
* Tests for <see cref="ConfigurationReader"/>.
* </summary>
*/
public sealed class ConfigurationReaderTests
{
    /** <summary>How the file is named in messages.</summary> */
    private const string Location = "~/.config/termde/config.toml";

    /** <summary>The registered settings: the key binding settings and two test settings.</summary> */
    private readonly Settings _settings = new();

    /**
    * <summary>
    * Registers the settings the tests read.
    * </summary>
    */
    public ConfigurationReaderTests()
    {
        foreach (SettingDefinition setting in new KeymapSettings().GetSettings())
        {
            _settings.Register(setting);
        }

        _settings.Register(new Setting<bool>("editor.line-numbers", true, "Show line numbers.") { PerFileType = true });
        _settings.Register(new Setting<string>("editor.theme-name", "dark", "The theme."));
        _settings.Register(new Setting<long>("editor.indent-size", 4, "The indentation.") { PerFileType = true });
    }

    /**
    * <summary>
    * Settings are read from tables, dotted keys, or both, converted to their types.
    * </summary>
    */
    [Fact]
    public void ReadsSettings()
    {
        ConfigurationFileContents contents = Read("""
            # Key bindings
            [keys]
            sequence-timeout = 500

            [editor]
            line-numbers = false
            """);

        Assert.True(contents.IsValid);
        Assert.Empty(contents.Problems);
        Assert.Equal(500L, contents.Values["keys.sequence-timeout"]);
        Assert.Equal(false, contents.Values["editor.line-numbers"]);

        ConfigurationFileContents dotted = Read("editor.theme-name = \"light\"\nkeys.sequence-timeout = 0\n");
        Assert.Empty(dotted.Problems);
        Assert.Equal("light", dotted.Values["editor.theme-name"]);
        Assert.Equal(0L, dotted.Values["keys.sequence-timeout"]);
    }

    /**
    * <summary>
    * An empty file is valid and sets nothing.
    * </summary>
    */
    [Fact]
    public void AnEmptyFileSetsNothing()
    {
        ConfigurationFileContents contents = Read("# nothing yet\n");

        Assert.True(contents.IsValid);
        Assert.Empty(contents.Values);
        Assert.Empty(contents.Bindings);
        Assert.Empty(contents.Problems);
    }

    /**
    * <summary>
    * A value of the wrong type, or one the setting refuses, is an error at its line, and
    * the setting is left out.
    * </summary>
    */
    [Fact]
    public void RefusesBadValuesWithTheirLines()
    {
        ConfigurationFileContents contents = Read("""
            [keys]
            sequence-timeout = "fast"

            [editor]
            line-numbers = 1
            theme-name = "light"
            """);

        Assert.True(contents.IsValid);
        Assert.Equal(["editor.theme-name"], contents.Values.Keys);
        Assert.Equal(
            [
                $"error: {Location} line 2: keys.sequence-timeout must be a whole number, not \"fast\"; it keeps the value it would have without this line.",
                $"error: {Location} line 5: editor.line-numbers must be true or false, not 1; it keeps the value it would have without this line.",
            ],
            contents.Problems.Select(problem => problem.ToString()));

        ConfigurationFileContents range = Read("keys.sequence-timeout = 20000\n");
        Assert.Equal($"error: {Location} line 1: keys.sequence-timeout must be between 0 and 10000 milliseconds, not 20000; it keeps the value it would have without this line.", Assert.Single(range.Problems).ToString());
    }

    /**
    * <summary>
    * Unknown settings are warnings, with the closest known key when it is probably meant,
    * including for a misspelled table.
    * </summary>
    */
    [Fact]
    public void WarnsAboutUnknownSettings()
    {
        ConfigurationFileContents contents = Read("""
            [keys]
            sequence-timout = 500

            [key]
            sequence-timeout = 400

            [editor]
            tab-size = 4
            """);

        Assert.Empty(contents.Values);
        Assert.Equal(
            [
                $"warning: {Location} line 2: There is no setting keys.sequence-timout; did you mean keys.sequence-timeout?",
                $"warning: {Location} line 5: There is no setting key.sequence-timeout; did you mean keys.sequence-timeout?",
                $"warning: {Location} line 8: There is no setting editor.tab-size.",
            ],
            contents.Problems.Select(problem => problem.ToString()));
    }

    /**
    * <summary>
    * A file that is not valid TOML is not applied at all: syntax errors and keys defined
    * twice are reported with their line and column.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="location">The expected location.</param>
    * <param name="message">A part of the expected message.</param>
    */
    [Theory]
    [InlineData("[keys]\nsequence-timeout = \n", "line 2, column 20", "expecting a value")]
    [InlineData("[keys]\nsequence-timeout = 1\nsequence-timeout = 2\n", "line 3, column 1", "already defined")]
    [InlineData("[keys]\n[keys]\n", "line 2, column 1", "already defined")]
    [InlineData("keys.sequence-timeout = 1 2\n", "line 1, column 27", "Unexpected token found `2`")]
    public void RefusesInvalidToml(string text, string location, string message)
    {
        ConfigurationFileContents contents = Read(text);

        Assert.False(contents.IsValid);
        Assert.Empty(contents.Values);
        ConfigurationProblem problem = contents.Problems[0];
        Assert.Equal(NotificationSeverity.Error, problem.Severity);
        Assert.Equal($"{Location} {location}", problem.Location);
        Assert.Contains(message, problem.Message, StringComparison.Ordinal);
        Assert.EndsWith(".", problem.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Key bindings are read from [[keys.bindings]] tables and from an array of inline tables,
    * each with the line of its keys as its origin.
    * </summary>
    */
    [Fact]
    public void ReadsKeyBindings()
    {
        ConfigurationFileContents tables = Read("""
            [keys]
            sequence-timeout = 800

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "app.quit"

            [[keys.bindings]]
            command = "editor.goToLine"
            keys = "ctrl+g"
            when = "editorFocus"
            args = { line = 42, select = true, name = "x", ratio = 0.5 }
            """);

        Assert.Empty(tables.Problems);
        Assert.Equal(800L, tables.Values["keys.sequence-timeout"]);
        Assert.Equal(2, tables.Bindings.Count);
        KeyBindingDefinition first = tables.Bindings[0];
        Assert.Equal(("ctrl+t", "app.quit", (string?)null, $"{Location} line 5"), (first.Keys, first.Command, first.When, first.Origin));
        Assert.Null(first.Arguments);
        KeyBindingDefinition second = tables.Bindings[1];
        Assert.Equal(("ctrl+g", "editor.goToLine", "editorFocus", $"{Location} line 10"), (second.Keys, second.Command, second.When, second.Origin));
        Assert.Equal(42L, second.Arguments!.GetWholeNumber("line"));
        Assert.Equal(true, second.Arguments.GetBoolean("select"));
        Assert.Equal("x", second.Arguments.GetText("name"));
        Assert.True(second.Arguments.TryGetValue("ratio", out object? ratio));
        Assert.Equal(0.5, ratio);

        ConfigurationFileContents inline = Read("""
            [keys]
            bindings = [
                { keys = "ctrl+t", command = "app.quit" },
                { keys = "g g", command = "-app.quit" },
            ]
            """);

        Assert.Empty(inline.Problems);
        Assert.Equal(["ctrl+t app.quit", "g g -app.quit"], inline.Bindings.Select(binding => $"{binding.Keys} {binding.Command}"));
        Assert.Equal($"{Location} line 3", inline.Bindings[0].Origin);
    }

    /**
    * <summary>
    * A key binding with a missing or mistyped field is skipped and reported; unknown fields
    * are warnings with a suggestion.
    * </summary>
    */
    [Fact]
    public void ReportsBadKeyBindings()
    {
        ConfigurationFileContents contents = Read("""
            [[keys.bindings]]
            keys = "ctrl+t"

            [[keys.bindings]]
            keys = 5
            command = "app.quit"
            args = [1, 2]

            [[keys.bindings]]
            keys = "ctrl+w"
            comand = "app.quit"
            command = "app.quit"
            colour = "red"

            [[keys.bindings]]
            keys = "ctrl+e"
            command = "app.quit"
            args = { list = [1], when = 2026-12-08 }
            """);

        Assert.Equal(["ctrl+w"], contents.Bindings.Select(binding => binding.Keys));
        Assert.Equal(
            [
                $"error: {Location} line 2: The key binding was ignored: It needs 'command', such as command = \"app.quit\".",
                $"error: {Location} line 5: The key binding was ignored: 'keys' must be text in quotes, not 5. 'args' must be a table, such as {{ line = 42 }}, not an array.",
                $"warning: {Location} line 11: A key binding has no field 'comand'; did you mean 'command'?",
                $"warning: {Location} line 13: A key binding has no field 'colour'; its fields are keys, command, when, and args.",
                $"error: {Location} line 16: The key binding was ignored: The argument 'list' must be text, a number, or true or false, not an array. The argument 'when' must be text, a number, or true or false, not a date.",
            ],
            contents.Problems.Select(problem => problem.ToString()));
    }

    /**
    * <summary>
    * The key binding list must be a list of tables.
    * </summary>
    */
    [Fact]
    public void ReportsABindingListThatIsNotAList()
    {
        Assert.Equal(
            $"error: {Location} line 1: keys.bindings must be a list of key bindings, written as [[keys.bindings]] tables, not \"ctrl+t\".",
            Assert.Single(Read("keys.bindings = \"ctrl+t\"\n").Problems).ToString());
        Assert.Equal(
            $"error: {Location} line 1: Key binding 2 of keys.bindings must be a table, such as {{ keys = \"ctrl+t\", command = \"app.quit\" }}, not \"ctrl+q\".",
            Assert.Single(Read("keys.bindings = [{ keys = \"ctrl+t\", command = \"app.quit\" }, \"ctrl+q\"]\n").Problems).ToString());
    }

    /**
    * <summary>
    * Suggestions are the closest name within a few edits.
    * </summary>
    */
    [Fact]
    public void SuggestsTheClosestName()
    {
        string[] names = ["keys.sequence-timeout", "editor.line-numbers", "keys.bindings"];

        Assert.Equal("keys.bindings", ConfigurationReader.FindClosest("keys.binding", names));
        Assert.Equal("editor.line-numbers", ConfigurationReader.FindClosest("editor.linenumbers", names));
        Assert.Null(ConfigurationReader.FindClosest("vcs.git", names));
        Assert.Null(ConfigurationReader.FindClosest("x", []));
    }

    /**
    * <summary>
    * A file type's table holds settings for its files, in tables or dotted keys; only
    * settings that can differ by file type are read there, a misspelled one is named with the
    * one meant, and a value of the wrong type is an error naming the whole key.
    * </summary>
    */
    [Fact]
    public void ReadsSettingsForFileTypes()
    {
        ConfigurationFileContents contents = Read("""
            [editor]
            line-numbers = false

            [file-types.makefile]
            editor.indent-size = 8
            editor.line-numbers = true

            [file-types.python.editor]
            indent-size = 4
            indent-sise = 2
            theme-name = "light"
            line-numbers = "yes"
            """, FileTypeRegistry.BuiltIn);

        Assert.Equal(false, contents.Values["editor.line-numbers"]);
        Assert.Equal(["makefile", "python"], contents.FileTypeValues.Keys.Order());
        Assert.Equal(8L, contents.FileTypeValues["makefile"]["editor.indent-size"]);
        Assert.Equal(true, contents.FileTypeValues["makefile"]["editor.line-numbers"]);
        Assert.Equal(["editor.indent-size"], contents.FileTypeValues["python"].Keys);
        Assert.Equal(
            [
                $"warning: {Location} line 10: There is no setting editor.indent-sise; did you mean editor.indent-size?",
                $"warning: {Location} line 11: editor.theme-name cannot differ by file type, so file-types.python.editor.theme-name is ignored; set editor.theme-name for every file instead.",
                $"error: {Location} line 12: file-types.python.editor.line-numbers must be true or false, not \"yes\"; it keeps the value it would have without this line.",
            ],
            contents.Problems.Select(problem => problem.ToString()));
    }

    /**
    * <summary>
    * A file type's table must be a table under a file type's id; an id no file type has is a
    * warning naming the one meant, whose settings are still read; the key bindings and the
    * associations cannot be set for a file type.
    * </summary>
    */
    [Fact]
    public void FileTypesTablesAreChecked()
    {
        ConfigurationFileContents contents = Read("""
            file-types.shell = 2
            file-types.Shell.editor.indent-size = 2

            [file-types.pyhton]
            editor.indent-size = 4

            [[file-types.python.keys.bindings]]
            keys = "ctrl+t"
            command = "app.quit"
            """, FileTypeRegistry.BuiltIn);

        Assert.Equal(["pyhton"], contents.FileTypeValues.Keys);
        Assert.Equal(
            [
                $"error: {Location} line 1: file-types.shell must be a table of settings, such as [file-types.shell] with editor.tab-size = 2 below it, not 2.",
                $"error: {Location} line 2: 'Shell' is not a file type's id, such as python or git-commit, so [file-types.Shell] was ignored.",
                $"warning: {Location} line 4: There is no file type pyhton; did you mean python? Meanwhile its settings wait for a file type with that id.",
                $"warning: {Location} line 7: keys.bindings cannot be set for a file type, so file-types.python.keys.bindings is ignored; set it outside [file-types.python].",
            ],
            contents.Problems.Select(problem => problem.ToString()));
    }

    /**
    * <summary>
    * The file associations are read in the file's order; a value that is not a file type's
    * id is an error, and an id no file type has a warning naming the one meant.
    * </summary>
    */
    [Fact]
    public void ReadsFileAssociations()
    {
        ConfigurationFileContents contents = Read("""
            [files.associations]
            "*.h" = "c"
            "docs/*.txt" = "markdown"
            "Jenkinsfile" = 3
            "*.inc" = "C++"
            "*.tpl" = "pyhton"
            """, FileTypeRegistry.BuiltIn);

        Assert.Equal([new FileAssociation("*.h", "c"), new FileAssociation("docs/*.txt", "markdown"), new FileAssociation("*.tpl", "pyhton")], contents.Associations);
        Assert.Equal(
            [
                $"error: {Location} line 4: The file type of \"Jenkinsfile\" in files.associations must be a file type's id in quotes, such as \"python\", not 3; the pattern was ignored.",
                $"error: {Location} line 5: The file type of \"*.inc\" in files.associations must be a file type's id in quotes, such as \"python\", not \"C++\"; the pattern was ignored.",
                $"warning: {Location} line 6: There is no file type pyhton; did you mean python? Meanwhile files matching \"*.tpl\" keep the type they would have without this line.",
            ],
            contents.Problems.Select(problem => problem.ToString()));

        Assert.Equal(
            [$"error: {Location} line 1: files.associations must be a table of patterns and file types, such as {{ \"*.h\" = \"c\" }}, not \"c\"."],
            Read("files.associations = \"c\"").Problems.Select(problem => problem.ToString()));
    }

    /**
    * <summary>
    * Reads text with the test settings.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="fileTypes">The file types known; null not to check names of file types.</param>
    * <returns>What it contains.</returns>
    */
    private ConfigurationFileContents Read(string text, IFileTypes? fileTypes = null)
    {
        return ConfigurationReader.Read(text, Location, _settings, fileTypes);
    }
}
