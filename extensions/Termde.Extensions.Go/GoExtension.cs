/**
* GoExtension.cs
* Author: Eric Hooks, 2026
* Purpose: Go in termde: the gopls language server.
*/

using Termde.Sdk.Extensions;
using Termde.Sdk.LanguageServers;

namespace Termde.Extensions.Go;

/**
* <summary>
* The Go extension: its language server.
* </summary>
*/
public sealed class GoExtension : IExtension, ILanguageServerContributor
{
    /** <summary>The id of its language server.</summary> */
    public const string ServerId = "gopls";

    /** <inheritdoc/> */
    public string Id => "go";

    /** <inheritdoc/> */
    public string Name => "Go";

    /** <inheritdoc/> */
    public string Description => "Go files get the gopls language server, when it is installed.";

    /** <inheritdoc/> */
    public IEnumerable<LanguageServerDefinition> GetLanguageServers()
    {
        yield return new LanguageServerDefinition
        {
            Id = ServerId,
            Name = "gopls",
            Languages = ["go"],
            Command = "gopls",

            // A work space of several modules shares a server
            RootMarkers = ["go.work", "go.mod"],
            InstallHint = "go install golang.org/x/tools/gopls@latest",
        };
    }
}
