/**
* CppExtension.cs
* Author: Eric Hooks, 2026
* Purpose: C and C++ in termde: the clangd language server, and switching between a header and
* its source, which clangd answers.
*/

using System.Text.Json.Nodes;
using Termde.Sdk.Commands;
using Termde.Sdk.Extensions;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Views;

namespace Termde.Extensions.Cpp;

/**
* <summary>
* The C and C++ extension: its language server, and its command.
* </summary>
* <param name="servers">Finds the clangd of the file shown.</param>
* <param name="opener">Opens the other file.</param>
*/
public sealed class CppExtension(ILanguageServers servers, IFileOpener opener) : IExtension, ICommandContributor, ILanguageServerContributor
{
    /** <summary>The id of its language server.</summary> */
    public const string ServerId = "clangd";

    /** <summary>The id of the command that switches between a header and its source.</summary> */
    public const string SwitchId = "cpp.switchHeaderSource";

    /** <inheritdoc/> */
    public string Id => "cpp";

    /** <inheritdoc/> */
    public string Name => "C and C++";

    /** <inheritdoc/> */
    public string Description => "C and C++ files get the clangd language server, when it is installed, and a command that switches between a header and its source.";

    /** <inheritdoc/> */
    public IEnumerable<LanguageServerDefinition> GetLanguageServers()
    {
        yield return new LanguageServerDefinition
        {
            Id = ServerId,
            Name = "clangd",
            Languages = ["c", "cpp"],
            Command = "clangd",

            // clangd finds compile_commands.json for each file itself, in a build folder too
            RootMarkers = [".clangd", "compile_flags.txt", "compile_commands.json", ".git"],
            InstallHint = "install your system's clangd package (in some named clang or clang-tools), or see https://clangd.llvm.org/installation",

            // Its comments are the code an #if leaves out
            TokenScopes = new Dictionary<string, string> { ["comment"] = "comment.block.preprocessor", ["concept"] = "entity.name.type.concept" },
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = SwitchId,
            Title = "Switch Between Header and Source",
            Category = "C/C++",
            Enablement = "editorFileType == c || editorFileType == cpp",
            Handler = (_, cancellationToken) => new ValueTask(SwitchAsync(cancellationToken)),
        };
    }

    /**
    * <summary>
    * Opens the source of the header shown, or the header of the source.
    * </summary>
    * <param name="cancellationToken">Takes the request back.</param>
    * <returns>A task that completes when the file is open.</returns>
    */
    private async Task SwitchAsync(CancellationToken cancellationToken)
    {
        LanguageServerFile file = servers.GetShownFile(ServerId);
        JsonNode? answer = await file.Server.RequestAsync("textDocument/switchSourceHeader", new JsonObject { ["uri"] = file.Uri }, cancellationToken);

        // The address of the other file; empty, or nothing, when clangd found none
        string? path = answer is JsonValue value && value.TryGetValue(out string? uri) ? servers.GetPath(uri) : null;
        opener.OpenFile(path ?? throw new CommandException($"clangd found no other file for {Path.GetFileName(file.Path)}."));
    }
}
