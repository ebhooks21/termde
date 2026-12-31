/**
* CSharpExtension.cs
* Author: Eric Hooks, 2026
* Purpose: C# in termde: the Roslyn language server.
*/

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
        };
    }
}
