/**
* ColorschemePicker.cs
* Author: Eric Hooks, 2026
* Purpose: The command that chooses a colorscheme from a list, showing each while it is
* selected, and writes the one chosen in the settings.
*/

using Termde.Core.Configuration;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Core.Themes;

/**
* <summary>
* Chooses the colorscheme: a pick list of every scheme there is, each shown in the whole
* window while it is selected. Enter writes it in the settings file that sets it, the user's
* unless the workspace's does; Escape goes back to the one in use.
* </summary>
*/
public sealed class ColorschemePicker : ICommandContributor, IKeyBindingContributor, IMenuContributor
{
    /** <summary>Chooses the colorscheme.</summary> */
    public const string ChooseId = "colorscheme.choose";

    /** <summary>What messages come from.</summary> */
    private const string NotificationSource = "Colorscheme";

    /** <summary>Finds and loads the schemes.</summary> */
    private readonly ColorschemeCatalog _catalog;

    /** <summary>Shows them.</summary> */
    private readonly ColorschemeService _colorschemes;

    /** <summary>Shows the list.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>Names the scheme in use, and the layer that sets it.</summary> */
    private readonly ISettings _settings;

    /** <summary>Writes the scheme chosen.</summary> */
    private readonly ConfigurationWriter _writer;

    /** <summary>Names the files written.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Says what went wrong.</summary> */
    private readonly INotificationService _notifications;

    /**
    * <summary>
    * Creates the picker.
    * </summary>
    * <param name="catalog">Finds and loads the schemes.</param>
    * <param name="colorschemes">Shows them.</param>
    * <param name="dialogs">Shows the list.</param>
    * <param name="settings">Names the scheme in use, and the layer that sets it.</param>
    * <param name="writer">Writes the scheme chosen.</param>
    * <param name="configuration">Names the files written.</param>
    * <param name="notifications">Says what went wrong.</param>
    */
    public ColorschemePicker(
        ColorschemeCatalog catalog,
        ColorschemeService colorschemes,
        IDialogService dialogs,
        ISettings settings,
        ConfigurationWriter writer,
        ConfigurationService configuration,
        INotificationService notifications)
    {
        _catalog = catalog;
        _colorschemes = colorschemes;
        _dialogs = dialogs;
        _settings = settings;
        _writer = writer;
        _configuration = configuration;
        _notifications = notifications;
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = ChooseId,
            Title = "Choose Colorscheme",
            Category = "Preferences",
            Handler = (_, cancellationToken) => new ValueTask(ChooseAsync(cancellationToken)),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        // VS Code's chord for its color themes
        yield return new KeyBindingDefinition { Keys = "ctrl+k ctrl+t", Command = ChooseId };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // Below Settings, which it is one of
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = ChooseId, Title = "Colorscheme...", Group = 90, Order = 200 };
    }

    /**
    * <summary>
    * Shows the list, and writes the scheme chosen.
    * </summary>
    * <param name="cancellationToken">Closes the list.</param>
    * <returns>A task that completes when the scheme is written, or the list closed.</returns>
    */
    private async Task ChooseAsync(CancellationToken cancellationToken)
    {
        if (!_colorschemes.ShowsColors)
        {
            _notifications.Post(NotificationSeverity.Information, "This terminal shows no colors (NO_COLOR may be set), so colorschemes do not apply.", NotificationSource);
            return;
        }

        // Loaded off the loop, all at once, so each shows as soon as it is selected
        Colorscheme[] schemes = await Task.Run(() => _catalog.GetNames().Select(_catalog.Load).ToArray(), cancellationToken);
        string current = _settings.GetValue(WorkbenchSettings.ColorschemeSetting);
        int selected = Array.FindIndex(schemes, scheme => scheme.Name == current);
        try
        {
            PickListItem<Colorscheme>? chosen = await _dialogs.PickAsync(
                new PickList<Colorscheme>
                {
                    Title = "Colorscheme",
                    Placeholder = "Type to search colorschemes",
                    SearchesDescriptions = true,
                    SelectedIndex = selected < 0 ? null : selected,
                    SelectionChanged = Show,
                    Items = [.. schemes.Select(scheme => new PickListItem<Colorscheme>(scheme, scheme.Title) { Description = Describe(scheme, current) })],
                },
                cancellationToken);
            if (chosen is not null)
            {
                await WriteAsync(chosen.Value.Name, cancellationToken);
            }
        }
        finally
        {
            // After a scheme was written, the settings have put it in use by now
            _colorschemes.EndPreview();
        }
    }

    /**
    * <summary>
    * Shows the scheme selected, or the one in use when nothing matches what is typed.
    * </summary>
    * <param name="item">The item selected; null for none.</param>
    */
    private void Show(PickListItem<Colorscheme>? item)
    {
        if (item is null)
        {
            _colorschemes.EndPreview();
        }
        else
        {
            _colorschemes.Preview(item.Value);
        }
    }

    /**
    * <summary>
    * Writes the scheme in the file that sets it: the workspace's when that does, since the
    * user's would not show, or else the user's. The default is no scheme, so it takes the
    * setting out of the user's file, as the settings editor does with a default.
    * </summary>
    * <param name="name">The scheme's name.</param>
    * <param name="cancellationToken">Cancels the wait for changes written before.</param>
    * <returns>A task that completes when it is written and in use, or the reason it could not be is posted.</returns>
    */
    private async Task WriteAsync(string name, CancellationToken cancellationToken)
    {
        ConfigurationLayer layer = _settings.GetLayer(WorkbenchSettings.ColorschemeSetting) == ConfigurationLayer.Workspace ? ConfigurationLayer.Workspace : ConfigurationLayer.User;
        string? value = layer == ConfigurationLayer.User && name == ThemeService.DefaultThemeName ? null : name;
        ConfigurationEdit edit = await _writer.SetAsync(layer, WorkbenchSettings.ColorschemeSetting, value, cancellationToken);
        if (edit.Outcome is ConfigurationEditOutcome.InvalidFile or ConfigurationEditOutcome.Failed)
        {
            _notifications.Post(
                NotificationSeverity.Error,
                $"Cannot change {WorkbenchSettings.ColorschemeSetting.Key} in {_configuration.GetLocation(layer)}: {edit.Problem}",
                NotificationSource);
        }
    }

    /**
    * <summary>
    * Describes a scheme in the list: where it comes from, whether it is in use, and whether
    * it cannot be used.
    * </summary>
    * <param name="scheme">The scheme.</param>
    * <param name="current">The name of the one in use.</param>
    * <returns>The description.</returns>
    */
    private static string Describe(Colorscheme scheme, string current)
    {
        string source = scheme.Name == ThemeService.DefaultThemeName ? "the terminal's own colors"
            : scheme.IsBundled ? "bundled"
            : scheme.Location ?? string.Empty;
        string mistakes = !scheme.IsUsable ? ", cannot be read" : string.Empty;
        return source + mistakes + (scheme.Name == current ? ", current" : string.Empty);
    }
}
