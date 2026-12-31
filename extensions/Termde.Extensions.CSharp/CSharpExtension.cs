/**
* CSharpExtension.cs
* Author: Eric Hooks, 2026
* Purpose: C# in termde: the Roslyn language server.
*/

using System.Text.Json.Nodes;
using Termde.Sdk.Extensions;
using Termde.Sdk.LanguageServers;

namespace Termde.Extensions.CSharp;

/**
* <summary>
* The C# extension: its language server.
* </summary>
*/
public sealed class CSharpExtension : IExtension, ILanguageServerContributor
{
    /** <summary>The id of its language server.</summary> */
    public const string ServerId = "roslyn-language-server";

    /** <summary>The command that has the editor offer the actions in its arguments.</summary> */
    private const string NestedCommand = "roslyn.client.nestedCodeAction";

    /** <inheritdoc/> */
    public string Id => "csharp";

    /** <inheritdoc/> */
    public string Name => "C#";

    /** <inheritdoc/> */
    public string Description => "C# files get Microsoft's Roslyn language server, when it is installed.";

    /** <inheritdoc/> */
    public IEnumerable<LanguageServerDefinition> GetLanguageServers()
    {
        yield return new LanguageServerDefinition
        {
            Id = ServerId,
            Name = "Roslyn",
            Languages = ["csharp"],
            Command = "roslyn-language-server",
            Arguments = ["--stdio", "--autoLoadProjects"],

            // Microsoft's, which VS Code uses. A solution's folder comes before a project's, so the projects of a solution share a server
            RootMarkers = ["*.slnx", "*.sln", "*.csproj"],
            InstallHint = "dotnet tool install --global roslyn-language-server --prerelease",
            NestedActions = NestedActions,
            TokenScopes = new Dictionary<string, string>
            {
                ["constant"] = "constant.other",
                ["delegate"] = "entity.name.type.delegate",
                ["excludedCode"] = "comment.block.preprocessor",
                ["extensionMethod"] = "entity.name.function.member",
                ["recordClass"] = "entity.name.type.class",
                ["recordStruct"] = "entity.name.type.struct",
            },
        };
    }

    /**
    * <summary>
    * Finds the actions Roslyn puts under one title: in the arguments of a command it leaves to
    * the editor.
    * </summary>
    * <param name="action">The action.</param>
    * <returns>The actions; null when it is one itself.</returns>
    */
    private static IReadOnlyList<JsonObject>? NestedActions(JsonObject action)
    {
        return action["command"] is JsonObject command
            && command["command"]?.ToString() == NestedCommand
            && (command["arguments"] as JsonArray)?.FirstOrDefault()?["NestedCodeActions"] is JsonArray nested
            ? [.. nested.OfType<JsonObject>()]
            : null;
    }
}
