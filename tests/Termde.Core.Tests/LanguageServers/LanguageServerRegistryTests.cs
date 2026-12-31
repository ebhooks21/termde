/**
* LanguageServerRegistryTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the language servers known: their tables in a configuration file, and the
* layers of definitions they change.
*/

using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Configuration;
using Termde.Core.Events;
using Termde.Core.Extensions;
using Termde.Core.LanguageServers;
using Termde.Sdk.Configuration;
using Termde.Sdk.LanguageServers;

namespace Termde.Core.Tests.LanguageServers;

/**
* <summary>
* Tests for <see cref="LanguageServerRegistry"/> and the configuration's language servers.
* </summary>
*/
public sealed class LanguageServerRegistryTests : IDisposable
{
    /** <summary>The event bus.</summary> */
    private readonly EventBus _events = new(NullLogger<EventBus>.Instance);

    /** <summary>What the test contributes.</summary> */
    private readonly List<LanguageServerDefinition> _contributed =
    [
        new LanguageServerDefinition
        {
            Id = "clangd",
            Name = "clangd",
            Languages = ["c", "cpp"],
            Command = "clangd",
            Arguments = ["--log=error"],
            Environment = new Dictionary<string, string> { ["A"] = "1", ["B"] = "2" },
            RootMarkers = [".clangd"],
            Settings = JsonNode.Parse("""{ "clangd": { "a": 1, "b": { "c": 2 } } }""")!.AsObject(),
            InstallHint = "install clang",
        },
    ];

    /** <summary>The registry.</summary> */
    private readonly LanguageServerRegistry _registry;

    /** <summary>How often it said that it changed.</summary> */
    private int _changes;

    /** <summary>Creates the registry.</summary> */
    public LanguageServerRegistryTests()
    {
        _registry = new LanguageServerRegistry(() => [new Contributor(_contributed)], _events);
        _registry.Changed += (_, _) => _changes++;
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _registry.Dispose();
    }

    /** <summary>The user's table changes what it gives, and the workspace's changes that.</summary> */
    [Fact]
    public void LayersChangeWhatTheyGive()
    {
        Assert.True(_registry.SetLayer(ConfigurationLayer.User, Read("""
            [language-servers.clangd]
            command = "/opt/clangd"
            environment = { B = "3", C = "4" }
            settings.clangd.b.d = [1, 2.5, "x", true]
            """)));
        Assert.True(_registry.SetLayer(ConfigurationLayer.Workspace, Read("""
            [language-servers.clangd]
            enabled = false
            arguments = []
            languages = ["c"]
            settings.clangd.a = { deep = 1979-05-27 }
            """)));

        LanguageServerEntry entry = Assert.Single(_registry.Servers);
        LanguageServerDefinition server = entry.Definition;
        Assert.False(entry.IsEnabled);
        Assert.Equal(("/opt/clangd", "clangd", "install clang"), (server.Command, server.Name, server.InstallHint));
        Assert.Empty(server.Arguments);
        Assert.Equal(["c"], server.Languages);
        Assert.Equal([".clangd"], server.RootMarkers);
        Assert.Equal("A=1 B=3 C=4", string.Join(' ', server.Environment.OrderBy(variable => variable.Key).Select(variable => $"{variable.Key}={variable.Value}")));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "clangd": { "a": { "deep": "1979-05-27" }, "b": { "c": 2, "d": [1, 2.5, "x", true] } } }"""), server.Settings), server.Settings!.ToJsonString());
        Assert.Equal(2, _changes);

        _registry.SetLayer(ConfigurationLayer.Workspace, []);
        Assert.True(Assert.Single(_registry.Servers).IsEnabled);
    }

    /** <summary>The same tables again are no change, wherever they are in the file.</summary> */
    [Fact]
    public void TheSameTablesAreNoChange()
    {
        const string Text = "[language-servers.clangd]\nsettings = { a = { b = 1 } }\nlanguages = [\"c\"]\nenvironment = { X = \"1\" }\n";
        Assert.True(_registry.SetLayer(ConfigurationLayer.User, Read(Text)));
        Assert.False(_registry.SetLayer(ConfigurationLayer.User, Read("\n\n" + Text)));
        Assert.True(_registry.SetLayer(ConfigurationLayer.User, Read(Text.Replace("b = 1", "b = 2", StringComparison.Ordinal))));
        Assert.Equal(2, _changes);
    }

    /** <summary>A server of the user's own needs a command and languages, and others are told apart as incomplete.</summary> */
    [Fact]
    public void AServerCanBeAdded()
    {
        _registry.SetLayer(ConfigurationLayer.User, Read("""
            [language-servers.mine]
            command = "mine"
            languages = ["python"]
            [language-servers.clang]
            enabled = false
            """));

        Assert.Equal(["clangd", "mine"], _registry.Servers.Select(server => server.Definition.Name));
        LanguageServerConfiguration incomplete = Assert.Single(_registry.GetIncomplete(ConfigurationLayer.User));
        Assert.Equal(("clang", "config.toml line 4"), (incomplete.Id, incomplete.Origin));
    }

    /** <summary>The servers of extensions follow them being turned on and off.</summary> */
    [Fact]
    public void ExtensionsAreFollowed()
    {
        Assert.Single(_registry.Servers);
        _contributed.Clear();
        _events.Publish(new ExtensionsChanged([]));

        Assert.Empty(_registry.Servers);
        Assert.Equal(1, _changes);
    }

    /** <summary>Only what the program is started with makes it start again.</summary> */
    [Fact]
    public void NewSettingsNeedNoRestart()
    {
        LanguageServerDefinition server = _contributed[0];
        Assert.False(LanguageServerRegistry.NeedsRestart(server, server with { Settings = [], Languages = ["c"], Name = "x", InstallHint = null }));
        Assert.True(LanguageServerRegistry.NeedsRestart(server, server with { Command = "x" }));
        Assert.True(LanguageServerRegistry.NeedsRestart(server, server with { Arguments = [] }));
        Assert.True(LanguageServerRegistry.NeedsRestart(server, server with { Environment = new Dictionary<string, string>() }));
        Assert.True(LanguageServerRegistry.NeedsRestart(server, server with { InitializationOptions = [] }));
    }

    /** <summary>A wrong field is said with its line, and the others count.</summary> */
    [Theory]
    [InlineData("language-servers = 1", "Error line 1: language-servers must hold a table for each language server, such as [language-servers.clangd], not 1.")]
    [InlineData("[language-servers]\nclangd = 1", "Error line 2: language-servers.clangd must be a table, such as [language-servers.clangd] with enabled = false below it, not 1.")]
    [InlineData("[language-servers.Clang]\nenabled = true", "Error line 1: 'Clang' cannot be a language server's id, such as clangd or rust-analyzer, so [language-servers.Clang] was ignored.")]
    [InlineData("[language-servers.clangd]\ncommand = [\"a\"]", "Error line 2: language-servers.clangd.command must be a program, such as \"clangd\", with what follows it in arguments, not an array; it was ignored.")]
    [InlineData("[language-servers.clangd]\nenabled = \"no\"", "Error line 2: language-servers.clangd.enabled must be true or false, not \"no\"; it was ignored.")]
    [InlineData("[language-servers.clangd]\nlanguages = []", "Error line 2: language-servers.clangd.languages must be a list of file types' ids, such as [\"c\", \"cpp\"], not an array; it was ignored.")]
    [InlineData("[language-servers.clangd]\nargs = []", "Warning line 2: A language server has no field 'args'; its fields are enabled, name, languages, command, arguments, environment, root-markers, initialization-options, settings, install-hint.")]
    [InlineData("[language-servers.clangd]\ncomand = \"x\"", "Warning line 2: A language server has no field 'comand'; did you mean 'command'?")]
    [InlineData("[file-types.python.language-servers]\nx = 1", "Warning line 1: language-servers cannot be set for a file type, so file-types.python.language-servers is ignored; set it outside [file-types.python].")]
    public void MistakesAreSaid(string text, string expected)
    {
        ConfigurationProblem problem = Assert.Single(ConfigurationReader.Read(text, "config.toml", new Settings()).Problems);

        Assert.Equal(expected, $"{problem.Severity} {problem.Location["config.toml ".Length..]}: {problem.Message}");
    }

    /**
    * <summary>
    * Reads the language servers of a configuration file without mistakes.
    * </summary>
    * <param name="text">The file's text.</param>
    * <returns>The tables.</returns>
    */
    private static IReadOnlyList<LanguageServerConfiguration> Read(string text)
    {
        ConfigurationFileContents contents = ConfigurationReader.Read(text, "config.toml", new Settings());
        Assert.Empty(contents.Problems);
        return contents.LanguageServers;
    }

    /**
    * <summary>
    * Contributes the test's servers.
    * </summary>
    * <param name="servers">The servers, which the test may change.</param>
    */
    private sealed class Contributor(List<LanguageServerDefinition> servers) : ILanguageServerContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<LanguageServerDefinition> GetLanguageServers()
        {
            return servers;
        }
    }
}
