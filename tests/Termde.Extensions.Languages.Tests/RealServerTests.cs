/**
* RealServerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Runs each built-in language server that is installed on a project of two files, as
* its extension defines it: it must find the project, know a name of the other file, and shut
* down.
*/

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Events;
using Termde.Core.Notifications;
using Termde.Core.Platform.Processes;
using Termde.Core.Text;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Lsp;
using Termde.Lsp.Protocol;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Text;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* Tests for the real language servers; those not installed are skipped.
* </summary>
*/
public sealed class RealServerTests : IDisposable
{
    /** <summary>How long a server may take to know its project.</summary> */
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /** <summary>The project's folder.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-lang-").FullName;

    /** <inheritdoc/> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * A server finds the definition of a name in the project's other file. The file asked
    * about has an edit that is not saved, with characters whose length differs in UTF-8.
    * </summary>
    * <param name="server">The server's id.</param>
    * <param name="language">The files' language.</param>
    * <param name="project">The project's file, with its text after a line break.</param>
    * <param name="other">The file with the definition of "target", and its text.</param>
    * <param name="shown">The file that uses it, and its text, with $ where the edit goes.</param>
    */
    [Theory]
    [InlineData(CppExtension.ServerId, "c", "compile_flags.txt\n-Wall\n", "lib.h\nstatic int target(void) { return 1; }\n", "main.c\n#include \"lib.h\"\n$int main(void) { return target(); }\n")]
    [InlineData(CSharpExtension.ServerId, "csharp", "a.csproj\n<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n", "Lib.cs\nstatic class Lib { public static int target() { return 1; } }\n", "Use.cs\nclass Use { $int M() { return Lib.target(); } }\n")]
    [InlineData(GoExtension.ServerId, "go", "go.mod\nmodule example.com/a\n\ngo 1.21\n", "lib.go\npackage main\n\nfunc target() int { return 1 }\n", "main.go\npackage main\n\n$func main() { target() }\n")]
    [InlineData(PythonExtension.ServerId, "python", "pyproject.toml\n[project]\nname = \"a\"\nversion = \"1\"\n", "lib.py\ndef target():\n    return 1\n", "main.py\nfrom lib import target\nx = \"$\"; target()\n")]
    [InlineData(RustExtension.ServerId, "rust", "Cargo.toml\n[package]\nname = \"a\"\nversion = \"0.1.0\"\nedition = \"2021\"\n", "src/lib2.rs\npub fn target() {}\n", "src/main.rs\nmod lib2;\n$fn main() { lib2::target(); }\n")]
    [InlineData(TypeScriptExtension.ServerId, "typescript", "tsconfig.json\n{}\n", "lib.ts\nexport function target() { return 1; }\n", "main.ts\nimport { target } from \"./lib\";\n$target();\n")]
    public async Task AServerKnowsItsProject(string server, string language, string project, string other, string shown)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        LanguageServerDefinition definition = Definitions().Single(definition => definition.Id == server);
        PathExecutableLocator locator = new();
        ProcessRunner runner = new(locator, NullLogger<ProcessRunner>.Instance);
        Assert.SkipWhen(locator.Find(definition.Command) is null, $"{definition.Command} is not installed.");
        Write(project);
        string definitionPath = Write(other);
        string path = Write(shown);
        string text = shown[(shown.IndexOf('\n', StringComparison.Ordinal) + 1)..];

        Assert.Equal(_folder, ProjectRoot.Find(path, definition.RootMarkers, []));
        NotificationService notifications = new(new EventBus(NullLogger<EventBus>.Instance), TimeProvider.System, NullLogger<NotificationService>.Instance);
        await using LspClient client = LspClient.Start(definition, _folder, runner, notifications, NullLogger.Instance);
        try
        {
            await client.Ready.WaitAsync(Limit, cancel);
        }
        catch (LanguageServerException) when (client.LastError?.Contains("Unknown binary", StringComparison.Ordinal) == true)
        {
            Assert.Skip($"{definition.Command} is only rustup's stand-in for it.");
        }

        TextBuffer buffer = TextBuffer.FromText(text);
        string uri = DocumentUri.FromPath(path);
        buffer.Changed += (_, edit) => client.ChangeDocument(uri, edit);
        client.OpenDocument(uri, language, buffer.Current);
        int mark = text.IndexOf('$', StringComparison.Ordinal);
        buffer.Replace(mark, 1, language == "python" ? "é😀" : "/* é😀 */ ");

        // Asked until it answers: it reads the project in the background
        TextPosition use = buffer.Current.GetPosition(buffer.Current.GetText().LastIndexOf("target", StringComparison.Ordinal));
        LspPosition position = Positions.ToServer(buffer.Current, use, client.Encoding);
        string? found = null;
        for (DateTime end = DateTime.UtcNow + Limit; found != definitionPath && DateTime.UtcNow < end; await Task.Delay(200, cancel))
        {
            JsonObject parameters = new()
            {
                ["textDocument"] = new JsonObject { ["uri"] = uri },
                ["position"] = new JsonObject { ["line"] = position.Line, ["character"] = position.Character },
            };
            try
            {
                JsonNode? answer = await client.RequestAsync("textDocument/definition", parameters, cancel).WaitAsync(Limit, cancel);
                JsonNode? place = answer is JsonArray places ? places.FirstOrDefault() : answer;
                found = (place?["uri"] ?? place?["targetUri"])?.ToString() is { } address ? DocumentUri.ToPath(address) : null;
            }
            catch (LanguageServerException exception) when (exception.Code != LanguageServerException.NotRunning)
            {
                // Its content changed, or it is not ready
            }
        }

        Assert.Equal(definitionPath, found);
        await client.DisposeAsync();
        Assert.Equal(0, await client.Ended);
    }

    /**
    * <summary>
    * Lists the servers of the extensions.
    * </summary>
    * <returns>The definitions.</returns>
    */
    private static IEnumerable<LanguageServerDefinition> Definitions()
    {
        ILanguageServerContributor[] extensions = [new CppExtension(null!, null!), new CSharpExtension(), new GoExtension(), new PythonExtension(), new RustExtension(null!, null!), new TypeScriptExtension()];
        return extensions.SelectMany(extension => extension.GetLanguageServers());
    }

    /**
    * <summary>
    * Writes a file of the project, without the mark for the edit.
    * </summary>
    * <param name="file">Its path in the project, a line break, and its text.</param>
    * <returns>Its full path.</returns>
    */
    private string Write(string file)
    {
        int end = file.IndexOf('\n', StringComparison.Ordinal);
        string path = Path.Combine(_folder, file[..end]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, file[(end + 1)..].Replace("$", string.Empty, StringComparison.Ordinal));
        return path;
    }
}
