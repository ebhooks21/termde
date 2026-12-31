/**
* TypeScriptExtension.cs
* Author: Eric Hooks, 2026
* Purpose: TypeScript and JavaScript in termde: typescript-language-server.
*/

using Termde.Sdk.Extensions;
using Termde.Sdk.LanguageServers;

namespace Termde.Extensions.TypeScript;

/**
* <summary>
* The TypeScript and JavaScript extension: its language server.
* </summary>
*/
public sealed class TypeScriptExtension : IExtension, ILanguageServerContributor
{
    /** <summary>The id of its language server.</summary> */
    public const string ServerId = "typescript-language-server";

    /** <inheritdoc/> */
    public string Id => "typescript";

    /** <inheritdoc/> */
    public string Name => "TypeScript and JavaScript";

    /** <inheritdoc/> */
    public string Description => "TypeScript and JavaScript files get typescript-language-server, when it is installed.";

    /** <inheritdoc/> */
    public IEnumerable<LanguageServerDefinition> GetLanguageServers()
    {
        yield return new LanguageServerDefinition
        {
            Id = ServerId,
            Name = "TypeScript",
            Languages = ["typescript", "typescriptreact", "javascript", "javascriptreact"],
            Command = "typescript-language-server",
            Arguments = ["--stdio"],

            // One server reads every tsconfig.json below it, so a lock file, which a repository of several packages has once, comes first
            RootMarkers = ["package-lock.json", "yarn.lock", "pnpm-lock.yaml", "bun.lock", "bun.lockb", "tsconfig.json", "jsconfig.json", "package.json"],
            InstallHint = "npm install --global typescript-language-server typescript",
        };
    }
}
