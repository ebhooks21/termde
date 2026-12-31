/**
* LanguageExtensionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for what the built-in language extensions contribute, and for their commands,
* against servers whose answers the tests give.
*/

using System.Text.Json.Nodes;
using Termde.Core.FileTypes;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Lsp.Protocol;
using Termde.Sdk.Commands;
using Termde.Sdk.Extensions;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Views;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* Tests for the language extensions.
* </summary>
*/
public sealed class LanguageExtensionTests
{
    /** <summary>The editor and the server the commands use.</summary> */
    private readonly FakeEditor _editor = new();

    /** <summary>Every language is served by one server, which can be named, found, and installed.</summary> */
    [Fact]
    public void EachLanguageHasAServer()
    {
        IExtension[] extensions = All(_editor);
        LanguageServerDefinition[] servers = [.. extensions.Cast<ILanguageServerContributor>().SelectMany(extension => extension.GetLanguageServers())];

        Assert.Equal(["cpp", "csharp", "go", "python", "rust", "typescript"], extensions.Select(extension => extension.Id));
        Assert.Equal(["clangd", "roslyn-language-server", "gopls", "pyright", "rust-analyzer", "typescript-language-server"], servers.Select(server => server.Id));
        Assert.All(servers, server =>
        {
            Assert.True(LanguageServerDefinition.IsValidId(server.Id));
            Assert.NotEmpty(server.RootMarkers);
            Assert.False(string.IsNullOrEmpty(server.InstallHint));
        });
        string[] languages = [.. servers.SelectMany(server => server.Languages)];
        Assert.Equal(["c", "cpp", "csharp", "go", "javascript", "javascriptreact", "python", "rust", "typescript", "typescriptreact"], languages.Order(StringComparer.Ordinal));
        Assert.Subset(new BuiltInFileTypes().GetFileTypes().Select(type => type.Id).ToHashSet(), languages.ToHashSet());
    }

    /** <summary>A header's source is opened, as clangd names it.</summary> */
    [Fact]
    public async Task HeaderAndSourceAreSwitched()
    {
        _editor.Answer = "file:///p/a%20b.c";

        await RunAsync(CppExtension.SwitchId);

        Assert.Equal("""clangd textDocument/switchSourceHeader {"uri":"file:///p/shown"}""", Assert.Single(_editor.Requests));
        Assert.Equal(["/p/a b.c"], _editor.Opened);
    }

    /** <summary>A crate's Cargo.toml is opened, and the project read again.</summary> */
    [Fact]
    public async Task RustsCommandsAskTheServer()
    {
        _editor.Answer = JsonNode.Parse("""{ "uri": "file:///p/Cargo.toml", "range": {} }""");

        await RunAsync(RustExtension.OpenCargoTomlId);
        await RunAsync(RustExtension.ReloadId);

        Assert.Equal(["/p/Cargo.toml"], _editor.Opened);
        Assert.Equal(["""rust-analyzer experimental/openCargoToml {"textDocument":{"uri":"file:///p/shown"}}""", "rust-analyzer rust-analyzer/reloadWorkspace "], _editor.Requests);
    }

    /** <summary>A server that has no answer is said, and nothing is opened.</summary> */
    [Theory]
    [InlineData(CppExtension.SwitchId, null, "clangd found no other file for shown.")]
    [InlineData(CppExtension.SwitchId, "\"\"", "clangd found no other file for shown.")]
    [InlineData(RustExtension.OpenCargoTomlId, null, "rust-analyzer knows no Cargo.toml for shown.")]
    [InlineData(RustExtension.OpenCargoTomlId, "[]", "rust-analyzer knows no Cargo.toml for shown.")]
    public async Task NoAnswerIsSaid(string command, string? answer, string expected)
    {
        _editor.Answer = answer is null ? null : JsonNode.Parse(answer);

        CommandException exception = await Assert.ThrowsAsync<CommandException>(() => RunAsync(command));

        Assert.Equal(expected, exception.Message);
        Assert.Empty(_editor.Opened);
    }

    /**
    * <summary>
    * Creates the extensions.
    * </summary>
    * <param name="editor">What they use.</param>
    * <returns>The extensions, by id.</returns>
    */
    private static IExtension[] All(FakeEditor editor)
    {
        return [new CppExtension(editor, editor), new CSharpExtension(), new GoExtension(), new PythonExtension(), new RustExtension(editor, editor), new TypeScriptExtension()];
    }

    /**
    * <summary>
    * Runs a command of the extensions.
    * </summary>
    * <param name="id">The command.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task RunAsync(string id)
    {
        CommandDefinition command = All(_editor).OfType<ICommandContributor>().SelectMany(extension => extension.GetCommands()).Single(command => command.Id == id);
        await command.Handler(null!, TestContext.Current.CancellationToken);
    }

    /** <summary>Shows the file /p/shown, answers for every server, and records what is asked and opened.</summary> */
    private sealed class FakeEditor : ILanguageServers, IFileOpener
    {
        /** <summary>What the server answers.</summary> */
        public JsonNode? Answer { get; set; }

        /** <summary>The requests: the server, the method, and the parameters.</summary> */
        public List<string> Requests { get; } = [];

        /** <summary>The files opened.</summary> */
        public List<string> Opened { get; } = [];

        /** <inheritdoc/> */
        public LanguageServerFile GetShownFile(string id)
        {
            return new LanguageServerFile(new FakeServer(this, id), "/p/shown", "file:///p/shown");
        }

        /** <inheritdoc/> */
        public string? GetPath(string uri)
        {
            return DocumentUri.ToPath(uri);
        }

        /** <inheritdoc/> */
        public bool OpenFile(string path, EditorPlacement placement = EditorPlacement.OwnTab)
        {
            Opened.Add(path);
            return true;
        }
    }

    /**
    * <summary>
    * A server that answers what the editor says.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="id">The server's id.</param>
    */
    private sealed class FakeServer(FakeEditor editor, string id) : ILanguageServer
    {
        /** <inheritdoc/> */
        public LanguageServerDefinition Definition { get; } = new() { Id = id, Name = id, Languages = [], Command = id };

        /** <inheritdoc/> */
        public string RootFolder => "/p";

        /** <inheritdoc/> */
        public Task<JsonNode?> RequestAsync(string method, JsonNode? parameters = null, CancellationToken cancellationToken = default)
        {
            editor.Requests.Add($"{id} {method} {parameters?.ToJsonString()}");
            return Task.FromResult(editor.Answer);
        }

        /** <inheritdoc/> */
        public void Notify(string method, JsonNode? parameters = null)
        {
            Assert.Fail("No command sends a notification.");
        }
    }
}
