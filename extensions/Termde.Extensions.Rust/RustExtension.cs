/**
* RustExtension.cs
* Author: Eric Hooks, 2026
* Purpose: Rust in termde: the rust-analyzer language server, and two commands it answers: open
* the Cargo.toml of the file shown, and read the project again after its dependencies changed.
*/

using System.Text.Json.Nodes;
using Termde.Sdk.Commands;
using Termde.Sdk.Extensions;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Views;

namespace Termde.Extensions.Rust;

/**
* <summary>
* The Rust extension: its language server, and its commands.
* </summary>
* <param name="servers">Finds the rust-analyzer of the file shown.</param>
* <param name="opener">Opens Cargo.toml.</param>
*/
public sealed class RustExtension(ILanguageServers servers, IFileOpener opener) : IExtension, ICommandContributor, ILanguageServerContributor
{
    /** <summary>The id of its language server.</summary> */
    public const string ServerId = "rust-analyzer";

    /** <summary>The id of the command that opens the Cargo.toml of the file shown.</summary> */
    public const string OpenCargoTomlId = "rust.openCargoToml";

    /** <summary>The id of the command that has rust-analyzer read the project again.</summary> */
    public const string ReloadId = "rust.reloadWorkspace";

    /** <summary>The commands' category.</summary> */
    private const string Category = "Rust";

    /** <summary>While a Rust file is shown.</summary> */
    private const string InRust = "editorFileType == rust";

    /** <inheritdoc/> */
    public string Id => "rust";

    /** <inheritdoc/> */
    public string Name => "Rust";

    /** <inheritdoc/> */
    public string Description => "Rust files get the rust-analyzer language server, when it is installed, and commands to open Cargo.toml and to read the project again.";

    /** <inheritdoc/> */
    public IEnumerable<LanguageServerDefinition> GetLanguageServers()
    {
        yield return new LanguageServerDefinition
        {
            Id = ServerId,
            Name = "rust-analyzer",
            Languages = ["rust"],
            Command = "rust-analyzer",

            // Cargo.lock is where a work space of several crates has its root, so they share a server
            RootMarkers = ["rust-project.json", "Cargo.lock", "Cargo.toml"],
            InstallHint = "rustup component add rust-analyzer",
            TokenScopes = new Dictionary<string, string>
            {
                ["builtinType"] = "entity.name.type",
                ["const"] = "constant.other",
                ["constParameter"] = "constant.other",
                ["derive"] = "entity.name.type",
                ["procMacro"] = "entity.name.function.macro",
                ["typeAlias"] = "entity.name.type",
                ["union"] = "entity.name.type.union",
            },
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = OpenCargoTomlId,
            Title = "Open Cargo.toml",
            Category = Category,
            Enablement = InRust,
            Handler = (_, cancellationToken) => new ValueTask(OpenCargoTomlAsync(cancellationToken)),
        };
        yield return new CommandDefinition
        {
            Id = ReloadId,
            Title = "Reload the Cargo Workspace",
            Category = Category,
            Enablement = InRust,
            Handler = (_, cancellationToken) => new ValueTask(servers.GetShownFile(ServerId).Server.RequestAsync("rust-analyzer/reloadWorkspace", null, cancellationToken)),
        };
    }

    /**
    * <summary>
    * Opens the Cargo.toml of the crate the file shown is in.
    * </summary>
    * <param name="cancellationToken">Takes the request back.</param>
    * <returns>A task that completes when the file is open.</returns>
    */
    private async Task OpenCargoTomlAsync(CancellationToken cancellationToken)
    {
        LanguageServerFile file = servers.GetShownFile(ServerId);
        JsonObject parameters = new() { ["textDocument"] = new JsonObject { ["uri"] = file.Uri } };
        JsonNode? answer = await file.Server.RequestAsync("experimental/openCargoToml", parameters, cancellationToken);

        // A place in a file, whose address is all that is needed; nothing for a file of no crate
        string? path = answer is JsonObject place && place["uri"] is JsonValue value && value.TryGetValue(out string? uri) ? servers.GetPath(uri) : null;
        opener.OpenFile(path ?? throw new CommandException($"rust-analyzer knows no Cargo.toml for {Path.GetFileName(file.Path)}."));
    }
}
