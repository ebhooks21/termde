/**
* ShownLanguageServers.cs
* Author: Eric Hooks, 2026
* Purpose: Finds the running server of the file shown, for the commands of extensions.
*/

using Termde.Core.Views;
using Termde.Lsp.Protocol;
using Termde.Sdk.Commands;
using Termde.Sdk.LanguageServers;

namespace Termde.Lsp;

/**
* <summary>
* Gives extensions the servers <see cref="LanguageServerService"/> runs.
* </summary>
* <param name="service">Runs the servers.</param>
* <param name="workbench">Has the editor on top.</param>
*/
public sealed class ShownLanguageServers(LanguageServerService service, Workbench workbench) : ILanguageServers
{
    /** <inheritdoc/> */
    public LanguageServerFile GetShownFile(string id)
    {
        if (workbench.ActiveEditor?.Buffer is not { Path: { } path } buffer)
        {
            throw new CommandException("No file is shown.");
        }

        LanguageServerStatus? status = service.GetServers(buffer).FirstOrDefault(server => server.Definition.Id == id);
        return status switch
        {
            null => throw new CommandException($"The language server {id} is not used for this file."),
            { Client: { } client } => new LanguageServerFile(client, path, DocumentUri.FromPath(path)),
            _ => throw new CommandException($"{status.Definition.Name} does not run: {status.Problem} Tools > Language Servers says more."),
        };
    }

    /** <inheritdoc/> */
    public string? GetPath(string uri)
    {
        return DocumentUri.ToPath(uri);
    }
}
