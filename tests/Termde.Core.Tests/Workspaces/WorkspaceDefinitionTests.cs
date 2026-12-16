/**
* WorkspaceDefinitionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for reading workspace files: the name, folders written in each TOML form,
* paths from the root, from ~, and full, folders left out (missing, twice, or one inside
* another) with their lines, misspelled keys, and files that are not valid TOML.
*/

using Termde.Core.Configuration;
using Termde.Core.Workspaces;
using Termde.Sdk.Notifications;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Tests.Workspaces;

/**
* <summary>
* Tests for <see cref="WorkspaceDefinition"/>, on real folders.
* </summary>
*/
public sealed class WorkspaceDefinitionTests : IDisposable
{
    /** <summary>How the file is named in messages.</summary> */
    private const string Location = "workspace.toml";

    /** <summary>A folder for the test: the home folder, with the workspace's root and a folder beside it.</summary> */
    private readonly string _home = Directory.CreateTempSubdirectory("termde-workspace-").FullName;

    /** <summary>The workspace's root.</summary> */
    private readonly string _root;

    /**
    * <summary>
    * Makes the root, with the folders src and docs, and a folder shared beside it.
    * </summary>
    */
    public WorkspaceDefinitionTests()
    {
        _root = Directory.CreateDirectory(Path.Combine(_home, "project")).FullName;
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        Directory.CreateDirectory(Path.Combine(_home, "shared"));
    }

    /** <summary>Deletes the folders.</summary> */
    public void Dispose()
    {
        Directory.Delete(_home, recursive: true);
    }

    /**
    * <summary>
    * The template that Initialize Workspace writes sets nothing, so the defaults apply, and
    * neither does an empty file.
    * </summary>
    */
    [Fact]
    public void TheTemplateSetsNothing()
    {
        foreach (string text in (string[])[WorkspaceDefinition.Template, string.Empty])
        {
            WorkspaceDefinition definition = Read(text);
            Assert.True(definition.IsValid);
            Assert.Null(definition.Name);
            Assert.Empty(definition.Folders);
            Assert.Empty(definition.Problems);
        }
    }

    /**
    * <summary>
    * The name and the folders are read; a path goes from the root, from the home folder after
    * ~, or is full, and a folder's name is the one given or its own.
    * </summary>
    */
    [Fact]
    public void ReadsTheNameAndTheFolders()
    {
        WorkspaceDefinition definition = Read($"""
            name = "Shop"

            [[folders]]
            path = "src"

            [[folders]]
            path = "~/shared/"
            name = "Shared code"

            [[folders]]
            path = "{Path.Combine(_root, "docs")}"
            """);

        Assert.True(definition.IsValid);
        Assert.Empty(definition.Problems);
        Assert.Equal("Shop", definition.Name);
        Assert.Equal(
            [
                new WorkspaceFolder(Path.Combine(_root, "src"), "src"),
                new WorkspaceFolder(Path.Combine(_home, "shared"), "Shared code"),
                new WorkspaceFolder(Path.Combine(_root, "docs"), "docs"),
            ],
            definition.Folders);
    }

    /**
    * <summary>
    * Folders can be written as a list of paths, or of inline tables, too; "." is the root,
    * and ".." the folder above it.
    * </summary>
    */
    [Fact]
    public void ReadsFoldersWrittenAsLists()
    {
        Assert.Equal(
            [new WorkspaceFolder(_root, "project")],
            Read("folders = [\".\"]").Folders);
        Assert.Equal(
            [new WorkspaceFolder(_home, "Everything")],
            Read("folders = [{ path = \"..\", name = \"Everything\" }]").Folders);
        Assert.Equal(
            [new WorkspaceFolder(Path.Combine(_root, "src"), "src"), new WorkspaceFolder(Path.Combine(_root, "docs"), "Docs")],
            Read("folders = [\"src\", { path = \"docs\", name = \"Docs\" }]").Folders);
    }

    /**
    * <summary>
    * A folder that does not exist, one listed twice, and one inside or around another are
    * left out, each with a warning at its line, so the Explorer never shows a file twice.
    * </summary>
    */
    [Fact]
    public void LeavesOutFoldersItCannotShow()
    {
        const string Text = """
            [[folders]]
            path = "src"

            [[folders]]
            path = "missing"

            [[folders]]
            path = "./src"

            [[folders]]
            path = "."

            [[folders]]
            path = "src/inner"
            """;
        string src = Path.Combine(_root, "src");
        string inner = Path.Combine(src, "inner");

        WorkspaceDefinition definition = Read(Text);
        Assert.Equal([new WorkspaceFolder(src, "src")], definition.Folders);
        Assert.Equal(
            [
                Warning("line 5", $"The folder {Path.Combine(_root, "missing")} does not exist, so it is left out."),
                Warning("line 8", $"The folder {src} is listed twice; the second is left out."),
                Warning("line 11", $"The folder {_root} and {src} are one inside the other, so {_root} is left out: the Explorer would show the same files twice."),
                Warning("line 14", $"The folder {inner} does not exist, so it is left out."),
            ],
            definition.Problems);

        // Once it exists, the folder inside src is left out for that
        Directory.CreateDirectory(inner);
        definition = Read(Text);
        Assert.Equal([new WorkspaceFolder(src, "src")], definition.Folders);
        Assert.Equal(
            Warning("line 14", $"The folder {inner} and {src} are one inside the other, so {inner} is left out: the Explorer would show the same files twice."),
            definition.Problems[^1]);
    }

    /**
    * <summary>
    * Values of the wrong type, empty ones, a folder without a path, and misspelled keys are
    * reported at their lines, with a suggestion when a key is close to one that exists.
    * </summary>
    */
    [Fact]
    public void ReportsWrongValuesAndKeys()
    {
        WorkspaceDefinition definition = Read("""
            nmae = "Shop"
            name = 3
            folders = "src"
            """);
        Assert.True(definition.IsValid);
        Assert.Null(definition.Name);
        Assert.Empty(definition.Folders);
        Assert.Equal(
            [
                Warning("line 1", "A workspace's file has no nmae; did you mean name?"),
                Error("line 2", "The workspace's name must be text, not 3."),
                Error("line 3", "folders must be a list of folders, not \"src\": write [[folders]] with a path for each."),
            ],
            definition.Problems);

        definition = Read("""
            run = []
            name = " "

            [[folders]]
            name = "No path"

            [[folders]]
            path = ""

            [[folders]]
            path = 7

            [[folders]]
            pth = "src"
            path = "docs"
            name = ""
            """);
        Assert.Equal([new WorkspaceFolder(Path.Combine(_root, "docs"), "docs")], definition.Folders);
        Assert.Equal(
            [
                Warning("line 1", "A workspace's file has no run: only name and folders."),
                Error("line 2", "The workspace's name is empty."),
                Error("line 5", "A folder has no path, so it is left out."),
                Error("line 8", "A folder's path is empty; write \".\" for the root."),
                Error("line 11", "A folder's path must be text, not 7."),
                Warning("line 14", "A folder has no pth; did you mean path?"),
                Error("line 16", "A folder's name is empty."),
            ],
            definition.Problems);
    }

    /**
    * <summary>
    * A file that is not valid TOML applies nothing, and says where it is wrong.
    * </summary>
    */
    [Fact]
    public void AFileThatIsNotTomlAppliesNothing()
    {
        WorkspaceDefinition definition = Read("""
            name = "Shop"
            [[folders]
            path = "src"
            """);
        Assert.False(definition.IsValid);
        Assert.Null(definition.Name);
        Assert.Empty(definition.Folders);
        ConfigurationProblem problem = Assert.Single(definition.Problems, problem => problem.Severity == NotificationSeverity.Error);
        Assert.StartsWith($"{Location} line 2, column ", problem.Location, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Reads a workspace file's text with the test's root and home folder, naming folders by
    * their full paths.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>What it says.</returns>
    */
    private WorkspaceDefinition Read(string text)
    {
        return WorkspaceDefinition.Read(text, Location, _root, _home, path => path);
    }

    /**
    * <summary>
    * Makes the warning expected at a line of the file.
    * </summary>
    * <param name="line">The line, such as "line 3".</param>
    * <param name="message">The message.</param>
    * <returns>The problem.</returns>
    */
    private static ConfigurationProblem Warning(string line, string message)
    {
        return new ConfigurationProblem(NotificationSeverity.Warning, $"{Location} {line}", message);
    }

    /**
    * <summary>
    * Makes the error expected at a line of the file.
    * </summary>
    * <param name="line">The line, such as "line 3".</param>
    * <param name="message">The message.</param>
    * <returns>The problem.</returns>
    */
    private static ConfigurationProblem Error(string line, string message)
    {
        return new ConfigurationProblem(NotificationSeverity.Error, $"{Location} {line}", message);
    }
}
