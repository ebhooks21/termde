/**
* LanguageServerCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands for language servers: a list of them with how each stands and how to
* install it, and starting them again.
*/

using Termde.Core.Configuration;
using Termde.Core.LanguageServers;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Lsp;

/**
* <summary>
* Contributes the language servers' commands and menu item.
* </summary>
* <param name="registry">The servers known.</param>
* <param name="service">Runs them.</param>
* <param name="workbench">Shows the file whose servers are started again.</param>
* <param name="dialogs">Shows the list.</param>
* <param name="files">Shortens folders' paths.</param>
* <param name="notifications">Tells what came of a command.</param>
*/
public sealed class LanguageServerCommands(
    LanguageServerRegistry registry,
    LanguageServerService service,
    Workbench workbench,
    IDialogService dialogs,
    ConfigurationFiles files,
    INotificationService notifications) : ICommandContributor, IMenuContributor
{
    /** <summary>The id of the command that lists the servers.</summary> */
    public const string ShowId = "languageServers.show";

    /** <summary>The id of the command that starts the shown file's servers again.</summary> */
    public const string RestartId = "languageServers.restart";

    /** <summary>What the commands are about, for the palette and notifications.</summary> */
    private const string Category = "Language Servers";

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = ShowId,
            Title = "Show Language Servers",
            Category = Category,
            Handler = (_, cancellationToken) => new ValueTask(ShowAsync(cancellationToken)),
        };
        yield return new CommandDefinition
        {
            Id = RestartId,
            Title = "Restart the File's Language Servers",
            Category = Category,
            Handler = CommandDefinition.Run(_ => RestartShown()),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        yield return new MenuItemDefinition { Menu = Menus.Tools, Command = ShowId, Title = "Language Servers...", Group = 10, Order = 100 };
    }

    /**
    * <summary>
    * Lists the servers; the one chosen is started again.
    * </summary>
    * <param name="cancellationToken">Closes the list.</param>
    * <returns>A task that completes when the list is closed.</returns>
    */
    private async Task ShowAsync(CancellationToken cancellationToken)
    {
        List<PickListItem<LanguageServerStatus?>> items = [];
        foreach (LanguageServerEntry entry in registry.Servers)
        {
            LanguageServerStatus[] running = [.. service.Servers.Where(server => server.Definition.Id == entry.Definition.Id)];
            if (running.Length == 0)
            {
                items.Add(new PickListItem<LanguageServerStatus?>(null, entry.Definition.Name) { Description = Describe(entry) });
            }

            items.AddRange(running.Select(server => new PickListItem<LanguageServerStatus?>(server, server.Definition.Name) { Description = Describe(server) }));
        }

        if (items.Count == 0)
        {
            notifications.Post(NotificationSeverity.Information, $"termde knows no language servers. Add one to config.toml in [{ConfigurationReader.LanguageServersKey}.<name>].", Category);
            return;
        }

        PickListItem<LanguageServerStatus?>? chosen = await dialogs.PickAsync(
            new PickList<LanguageServerStatus?> { Title = "Language Servers", Placeholder = "Enter starts a server again", SearchesDescriptions = true, Items = items },
            cancellationToken);
        if (chosen?.Value is { } server)
        {
            service.Restart(server);
        }
    }

    /** <summary>Starts the servers of the file shown again.</summary> */
    private void RestartShown()
    {
        IReadOnlyList<LanguageServerStatus> servers = workbench.ActiveEditor is { } editor ? service.GetServers(editor.Buffer) : [];
        if (servers.Count == 0)
        {
            throw new CommandException("No language server is used for this file.");
        }

        foreach (LanguageServerStatus server in servers)
        {
            service.Restart(server);
        }
    }

    /**
    * <summary>
    * Says how a server no file uses stands.
    * </summary>
    * <param name="entry">The server.</param>
    * <returns>The description.</returns>
    */
    private string Describe(LanguageServerEntry entry)
    {
        string languages = string.Join(", ", entry.Definition.Languages);
        return !entry.IsEnabled ? "turned off in the configuration"
            : service.IsRestricted ? $"waits until you trust the workspace, for {languages}"
            : $"not in use, for {languages}";
    }

    /**
    * <summary>
    * Says how a server in use stands.
    * </summary>
    * <param name="server">The server.</param>
    * <returns>The description.</returns>
    */
    private string Describe(LanguageServerStatus server)
    {
        string folder = files.Display(server.RootFolder);
        LanguageServerDefinition definition = server.Definition;
        return server.State switch
        {
            LanguageServerState.NotInstalled => $"not installed{(definition.InstallHint is null ? $": {definition.Command} was not found" : $"; to install it: {definition.InstallHint}")}",
            LanguageServerState.Starting => $"starting in {folder}",
            LanguageServerState.Running => $"running in {folder}",
            LanguageServerState.Waiting => $"starting again in {folder}: {server.Problem}",
            _ => $"stopped in {folder}: {server.Problem}",
        };
    }
}
