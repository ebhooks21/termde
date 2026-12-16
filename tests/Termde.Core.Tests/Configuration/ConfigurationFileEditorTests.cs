/**
* ConfigurationFileEditorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests that changing a setting in a configuration file's text changes only that
* setting: values replaced where the file writes them, lines taken out, keys added in their
* section's table or at the top, the file's line breaks and indentation kept, and files that
* are not valid TOML, or that cannot be changed safely, left alone.
*/

using Termde.Core.Configuration;

namespace Termde.Core.Tests.Configuration;

/**
* <summary>
* Tests for <see cref="ConfigurationFileEditor"/>.
* </summary>
*/
public sealed class ConfigurationFileEditorTests
{
    /**
    * <summary>
    * A value is replaced where the file writes it, in a table, as a dotted key, in a table
    * with the rest of the key dotted, in an inline table, and with quoted key parts; its
    * comments stay.
    * </summary>
    */
    [Theory]
    [InlineData("# mine\n[editor]\ntab-size = 2 # two\n", "# mine\n[editor]\ntab-size = 4 # two\n")]
    [InlineData("editor.tab-size = 2\n", "editor.tab-size = 4\n")]
    [InlineData("[editor]\n  tab-size   =   2\n[explorer]\n", "[editor]\n  tab-size   =   4\n[explorer]\n")]
    [InlineData("editor = { tab-size = 2, soft-wrap = true }\n", "editor = { tab-size = 4, soft-wrap = true }\n")]
    [InlineData("[\"editor\"]\n'tab-size' = 2\n", "[\"editor\"]\n'tab-size' = 4\n")]
    [InlineData("[editor]\ntab-size = \"two\"\n", "[editor]\ntab-size = 4\n")]
    public void AValueIsReplacedWhereTheFileWritesIt(string before, string after)
    {
        Assert.Equal(new ConfigurationEdit(ConfigurationEditOutcome.Changed, after, null), ConfigurationFileEditor.Set(before, "editor.tab-size", 4L));
    }

    /**
    * <summary>
    * A key taken out leaves with its line, a comment after it, and its line break; the lines
    * around it stay. One the file lacks, or a value it already has, changes nothing.
    * </summary>
    */
    [Fact]
    public void AKeyTakenOutLeavesWithItsLine()
    {
        Assert.Equal("[editor]\nsoft-wrap = true\n", ConfigurationFileEditor.Set("[editor]\ntab-size = 2 # two\nsoft-wrap = true\n", "editor.tab-size", null).Text);
        Assert.Equal("# top\n[editor]\n", ConfigurationFileEditor.Set("# top\n[editor]\n    tab-size = 2", "editor.tab-size", null).Text);
        Assert.Equal("a = 1\r\n", ConfigurationFileEditor.Set("a = 1\r\neditor.tab-size = 2\r\n", "editor.tab-size", null).Text);
        Assert.Equal(new ConfigurationEdit(ConfigurationEditOutcome.Unchanged, "[editor]\n", null), ConfigurationFileEditor.Set("[editor]\n", "editor.tab-size", null));
        Assert.Equal(new ConfigurationEdit(ConfigurationEditOutcome.Unchanged, "editor.tab-size = 4\n", null), ConfigurationFileEditor.Set("editor.tab-size = 4\n", "editor.tab-size", 4L));
    }

    /**
    * <summary>
    * A key the file lacks goes after the last key of its section's table, with that key's
    * indentation, or after the table's header; the longest start of the key wins.
    * </summary>
    */
    [Theory]
    [InlineData("[editor]\n  tab-size = 2\n\n[explorer]\n", "editor.soft-wrap", "[editor]\n  tab-size = 2\n  soft-wrap = true\n\n[explorer]\n")]
    [InlineData("[editor]\n# nothing yet\n\n[explorer]\n", "editor.soft-wrap", "[editor]\nsoft-wrap = true\n# nothing yet\n\n[explorer]\n")]
    [InlineData("[editor]", "editor.soft-wrap", "[editor]\nsoft-wrap = true\n")]
    [InlineData("[editor]\ntab-size = 2", "editor.soft-wrap", "[editor]\ntab-size = 2\nsoft-wrap = true\n")]
    [InlineData("[extensions]\nother.enabled = true\n\n[extensions.file-finder]\n", "extensions.file-finder.enabled", "[extensions]\nother.enabled = true\n\n[extensions.file-finder]\nenabled = true\n")]
    [InlineData("[extensions]\nother.enabled = true\n", "extensions.file-finder.enabled", "[extensions]\nother.enabled = true\nfile-finder.enabled = true\n")]
    [InlineData("[keys]\nsequence-timeout = 500\n\n[[keys.bindings]]\nkeys = \"f5\"\ncommand = \"x\"\n", "keys.flag", "[keys]\nsequence-timeout = 500\nflag = true\n\n[[keys.bindings]]\nkeys = \"f5\"\ncommand = \"x\"\n")]
    public void AKeyGoesInItsSectionsTable(string before, string key, string after)
    {
        Assert.Equal(new ConfigurationEdit(ConfigurationEditOutcome.Changed, after, null), ConfigurationFileEditor.Set(before, key, true));
    }

    /**
    * <summary>
    * Without a table for it, a key goes after the dotted keys at the top of the file; in an
    * empty file, or one of comments, at its end; and in a file of tables, in a new table at
    * its end.
    * </summary>
    */
    [Theory]
    [InlineData("editor.tab-size = 2\n\n[explorer]\nauto-reveal = false\n", "editor.tab-size = 2\nfiles.encoding = \"utf-8\"\n\n[explorer]\nauto-reveal = false\n")]
    [InlineData(null, "files.encoding = \"utf-8\"\n")]
    [InlineData("", "files.encoding = \"utf-8\"\n")]
    [InlineData("# my settings\n", "# my settings\nfiles.encoding = \"utf-8\"\n")]
    [InlineData("# my settings", "# my settings\nfiles.encoding = \"utf-8\"\n")]
    [InlineData("[editor]\ntab-size = 2\n", "[editor]\ntab-size = 2\n\n[files]\nencoding = \"utf-8\"\n")]
    [InlineData("[editor]\ntab-size = 2\n\n", "[editor]\ntab-size = 2\n\n[files]\nencoding = \"utf-8\"\n")]
    [InlineData("[editor]\ntab-size = 2", "[editor]\ntab-size = 2\n\n[files]\nencoding = \"utf-8\"\n")]
    [InlineData("[[keys.bindings]]\nkeys = \"f5\"\ncommand = \"x\"\n", "[[keys.bindings]]\nkeys = \"f5\"\ncommand = \"x\"\n\n[files]\nencoding = \"utf-8\"\n")]
    public void AKeyWithoutATableGoesAtTheTopOrInANewTable(string? before, string after)
    {
        Assert.Equal(new ConfigurationEdit(ConfigurationEditOutcome.Changed, after, null), ConfigurationFileEditor.Set(before, "files.encoding", "utf-8"));
    }

    /**
    * <summary>
    * Lines added take the file's line breaks, and text is quoted with what TOML needs
    * escaped.
    * </summary>
    */
    [Fact]
    public void LinesAddedTakeTheFilesLineBreaksAndTextIsQuoted()
    {
        Assert.Equal("[editor]\r\ntab-size = 2\r\nsoft-wrap = true\r\n", ConfigurationFileEditor.Set("[editor]\r\ntab-size = 2\r\n", "editor.soft-wrap", true).Text);
        Assert.Equal("[editor]\r\n\r\n[files]\r\nencoding = \"x\"\r\n", ConfigurationFileEditor.Set("[editor]\r\n", "files.encoding", "x").Text);
        Assert.Equal("\"a \\\"b\\\" c:\\\\d\\te\\u0001\"", ConfigurationFileEditor.Format("a \"b\" c:\\d\te\u0001"));
        Assert.Equal("-3", ConfigurationFileEditor.Format(-3L));
        Assert.Equal("false", ConfigurationFileEditor.Format(false));
        string quoted = ConfigurationFileEditor.Set(null, "files.encoding", "a \"b\" c:\\d\te\u0001").Text;
        Assert.Equal("files.encoding = \"a \\\"b\\\" c:\\\\d\\te\\u0001\"\n", quoted);
    }

    /**
    * <summary>
    * A file that is not valid TOML is left alone, saying where it is wrong; and one that
    * would need an inline table changed, or a value replaced by a table, is left alone,
    * saying why.
    * </summary>
    */
    [Fact]
    public void FilesThatCannotBeChangedSafelyAreLeftAlone()
    {
        ConfigurationEdit broken = ConfigurationFileEditor.Set("[editor\ntab-size = 2\n", "editor.tab-size", 4L);
        Assert.Equal((ConfigurationEditOutcome.InvalidFile, "[editor\ntab-size = 2\n"), (broken.Outcome, broken.Text));
        Assert.StartsWith("It is not valid TOML (line 1, column ", broken.Problem, StringComparison.Ordinal);

        ConfigurationEdit twice = ConfigurationFileEditor.Set("a = 1\na = 2\n", "editor.tab-size", 4L);
        Assert.Equal(ConfigurationEditOutcome.InvalidFile, twice.Outcome);
        Assert.StartsWith("It is not valid TOML (line 2", twice.Problem, StringComparison.Ordinal);

        ConfigurationEdit inline = ConfigurationFileEditor.Set("editor = { tab-size = 2 }\n", "editor.soft-wrap", true);
        Assert.Equal(new ConfigurationEdit(ConfigurationEditOutcome.Failed, "editor = { tab-size = 2 }\n", "It sets editor as an inline table, which termde does not add keys to: edit the file to add editor.soft-wrap."), inline);
        Assert.Equal("It sets editor.tab-size in an inline table, which termde does not take keys out of: edit the file to take it out.", ConfigurationFileEditor.Set("editor = { tab-size = 2 }\n", "editor.tab-size", null).Problem);
        Assert.Equal("It sets editor to a value, so editor.tab-size cannot be added: edit the file.", ConfigurationFileEditor.Set("editor = 3\n", "editor.tab-size", 4L).Problem);
    }
}
