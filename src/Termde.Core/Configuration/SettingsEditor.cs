/**
* SettingsEditor.cs
* Author: Eric Hooks, 2026
* Purpose: The settings editor, Edit > Settings: a large list of every setting over the
* workbench, found by key or description, each with its value, where the value comes from, and
* a mark when it differs from its default, the selected one described beside the list. Enter
* or Space switches a true or false setting in place; a setting with a fixed set of values is
* picked from a list, and a number or text is typed and checked as it is typed. Changes go to
* the user's file, or the workspace's, through the configuration writer, and apply at once.
*/

using System.Globalization;
using Termde.Core.Conditions;
using Termde.Core.Views;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Threading;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;

namespace Termde.Core.Configuration;

/**
* <summary>
* Contributes the settings editor's commands, their keys in the list, and its item in the
* Edit menu, and runs the editor. The list shows one scope's settings, the user's or, in a
* workspace the user trusts, the workspace's: a setting shows the value that scope gives it,
* and a change goes to that scope's file. A change that makes a setting what it would be
* without that file's key (its default, or for the workspace the user's value) takes the key
* out, so the file keeps only what differs. The list shows a change at once, and the file's
* value once it is read again.
* </summary>
*/
public sealed class SettingsEditor : ICommandContributor, IKeyBindingContributor, IMenuContributor, IDisposable
{
    /** <summary>The command that opens the user's settings.</summary> */
    public const string OpenId = "settings.open";

    /** <summary>The command that opens the workspace's settings.</summary> */
    public const string OpenWorkspaceId = "settings.openWorkspace";

    /** <summary>The command that changes the selected setting: Enter, and Space while nothing is typed.</summary> */
    public const string ChangeId = "settings.change";

    /** <summary>The command that takes the selected setting out of the scope's file.</summary> */
    public const string ResetId = "settings.reset";

    /** <summary>The command that shows the other scope's settings.</summary> */
    public const string SwitchScopeId = "settings.switchScope";

    /** <summary>The command that opens the scope's file in an editor, or the user's outside the list.</summary> */
    public const string OpenFileId = "settings.openFile";

    /** <summary>The list's id, for key bindings (<see cref="PickListContextKeys.Id"/>).</summary> */
    public const string ListId = "settings";

    /** <summary>The title of the user's settings, before their file.</summary> */
    public const string UserTitle = "User Settings";

    /** <summary>The title of the workspace's settings, before their file.</summary> */
    public const string WorkspaceTitle = "Workspace Settings";

    /** <summary>The mark before a value that differs from the setting's default.</summary> */
    public const string ChangedMark = "• ";

    /** <summary>The category of the commands in the command palette.</summary> */
    private const string Category = "Preferences";

    /** <summary>Where notifications say they come from.</summary> */
    private const string NotificationSource = "Settings";

    /** <summary>True while the settings list is open.</summary> */
    private const string InList = $"{PickListContextKeys.Id} == {ListId}";

    /** <summary>How long a status message stays.</summary> */
    private static readonly TimeSpan MessageDuration = TimeSpan.FromSeconds(4);

    /** <summary>Answers the list's commands.</summary> */
    private readonly IWorkbench _workbench;

    /** <summary>Shows the list and the editors of values.</summary> */
    private readonly IDialogService _dialogs;

    /** <summary>The settings and each layer's values.</summary> */
    private readonly Settings _settings;

    /** <summary>Names the files, and says whether they are valid TOML.</summary> */
    private readonly ConfigurationService _configuration;

    /** <summary>Writes the changes.</summary> */
    private readonly ConfigurationWriter _writer;

    /** <summary>Whether a workspace is open, and trusted.</summary> */
    private readonly IWorkspace _workspace;

    /** <summary>Opens a settings file in an editor.</summary> */
    private readonly IFileOpener _opener;

    /** <summary>Reports changes that could not be written.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Finds the keys of the list's commands, for its hints.</summary> */
    private readonly IKeymap _keymap;

    /** <summary>Tells which of those keys apply in the list, as it opens.</summary> */
    private readonly InTheList _context;

    /** <summary>Where a written change is shown, after the files were read again.</summary> */
    private readonly IEditorLoop _loop;

    /** <summary>The subscriptions to changed settings and workspace trust.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>Changes being written, by scope and key, shown until the file is read again.</summary> */
    private readonly Dictionary<(ConfigurationLayer Scope, string Key), Pending> _pending = [];

    /** <summary>The settings the open list shows, sorted by key.</summary> */
    private SettingDefinition[] _definitions = [];

    /** <summary>The scope shown: the user's or the workspace's settings.</summary> */
    private ConfigurationLayer _scope = ConfigurationLayer.User;

    /** <summary>The list's text, kept when it opens again.</summary> */
    private string _text = string.Empty;

    /** <summary>The setting selected in the list; null when nothing matches.</summary> */
    private SettingDefinition? _selected;

    /** <summary>What a command asked for when it closed the list.</summary> */
    private ListAction _action;

    /** <summary>True while the editor runs, from opening the list until it is done.</summary> */
    private bool _isRunning;

    /** <summary>True while the list itself is open, not an editor of a value.</summary> */
    private bool _isListOpen;

    /** <summary>Numbers the changes, so only the last of a setting's ends its pending value.</summary> */
    private long _changes;

    /**
    * <summary>
    * Creates the editor, which fills the open list again when settings change or the
    * workspace's trust does, and shows the user's settings when the workspace's stop
    * applying.
    * </summary>
    * <param name="workbench">Answers the list's commands.</param>
    * <param name="dialogs">Shows the list and the editors of values.</param>
    * <param name="settings">The settings and each layer's values.</param>
    * <param name="configuration">Names the files, and says whether they are valid TOML.</param>
    * <param name="writer">Writes the changes.</param>
    * <param name="workspace">Whether a workspace is open, and trusted.</param>
    * <param name="opener">Opens a settings file in an editor.</param>
    * <param name="notifications">Reports changes that could not be written.</param>
    * <param name="keymap">Finds the keys of the list's commands, for its hints.</param>
    * <param name="context">Tells which of those keys apply now.</param>
    * <param name="loop">Where a written change is shown, after the files were read again.</param>
    * <param name="events">Announces changed settings and trust.</param>
    */
    public SettingsEditor(
        IWorkbench workbench,
        IDialogService dialogs,
        Settings settings,
        ConfigurationService configuration,
        ConfigurationWriter writer,
        IWorkspace workspace,
        IFileOpener opener,
        INotificationService notifications,
        IKeymap keymap,
        IContextKeys context,
        IEditorLoop loop,
        IEventBus events)
    {
        _workbench = workbench;
        _dialogs = dialogs;
        _settings = settings;
        _configuration = configuration;
        _writer = writer;
        _workspace = workspace;
        _opener = opener;
        _notifications = notifications;
        _keymap = keymap;
        _context = new InTheList(context);
        _loop = loop;
        ArgumentNullException.ThrowIfNull(events);
        _subscriptions =
        [
            events.Subscribe<ConfigurationChanged>(_ => Refresh()),
            events.Subscribe<WorkspaceTrustChanged>(TrustChanged),
        ];
    }

    /**
    * <summary>
    * What a command closed the list for.
    * </summary>
    */
    private enum ListAction
    {
        /** <summary>Nothing: the list was closed, or an item chosen with the mouse.</summary> */
        None,

        /** <summary>Edit the selected setting's value in an editor of its own.</summary> */
        Edit,

        /** <summary>Show the other scope's settings.</summary> */
        SwitchScope,

        /** <summary>Open the scope's file in an editor.</summary> */
        OpenFile,

        /** <summary>Say that the scope's file is not valid TOML, and offer to open it.</summary> */
        InvalidFile,
    }

    /** <inheritdoc/> */
    public IEnumerable<CommandDefinition> GetCommands()
    {
        yield return new CommandDefinition
        {
            Id = OpenId,
            Title = "Open Settings",
            Category = Category,
            Handler = (_, cancellationToken) => new ValueTask(OpenAsync(ConfigurationLayer.User, cancellationToken)),
        };
        yield return new CommandDefinition
        {
            Id = OpenWorkspaceId,
            Title = "Open Workspace Settings",
            Category = Category,
            Enablement = WorkspaceContextKeys.IsTrusted,
            Handler = (_, cancellationToken) => new ValueTask(OpenAsync(ConfigurationLayer.Workspace, cancellationToken)),
        };
        yield return new CommandDefinition
        {
            Id = OpenFileId,
            Title = "Open Settings File",
            Category = Category,
            AvailableInDialogs = true,
            Handler = CommandDefinition.Run(_ => OpenFile()),
        };
        yield return new CommandDefinition
        {
            Id = ChangeId,
            Title = "Change Setting",
            Category = Category,
            Enablement = InList,
            AvailableInDialogs = true,
            Handler = CommandDefinition.Run(_ => Change()),
        };
        yield return new CommandDefinition
        {
            Id = ResetId,
            Title = "Reset Setting to Default",
            Category = Category,
            Enablement = InList,
            AvailableInDialogs = true,
            Handler = CommandDefinition.Run(_ => Reset()),
        };
        yield return new CommandDefinition
        {
            Id = SwitchScopeId,
            Title = "Switch Settings Scope",
            Category = Category,
            Enablement = $"{InList} && {WorkspaceContextKeys.IsTrusted}",
            AvailableInDialogs = true,
            Handler = CommandDefinition.Run(_ => SwitchScope()),
        };
    }

    /** <inheritdoc/> */
    public IEnumerable<KeyBindingDefinition> GetKeyBindings()
    {
        // Only in the list, after the dialogs' own keys, so these win there: no default key opens it, as terminals send Ctrl+, only with the kitty protocol
        // Space while nothing is typed, so it can be typed in the filter; Enter after it, so the hints name it first
        yield return new KeyBindingDefinition { Keys = "space", Command = ChangeId, When = $"{InList} && !{Workbench.DialogHasTextKey}" };
        yield return new KeyBindingDefinition { Keys = "enter", Command = ChangeId, When = InList };
        yield return new KeyBindingDefinition { Keys = "ctrl+r", Command = ResetId, When = InList };
        yield return new KeyBindingDefinition { Keys = "ctrl+o", Command = OpenFileId, When = InList };
        yield return new KeyBindingDefinition { Keys = "ctrl+w", Command = SwitchScopeId, When = $"{InList} && {WorkspaceContextKeys.IsTrusted}" };
    }

    /** <inheritdoc/> */
    public IEnumerable<MenuItemDefinition> GetMenuItems()
    {
        // After Find and Replace, in a group of its own
        yield return new MenuItemDefinition { Menu = Menus.Edit, Command = OpenId, Title = "Settings...", Group = 90, Order = 100 };
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }

    /**
    * <summary>
    * Shows the settings of a scope, and the editors of their values, until the list is
    * closed or a file opened from it. The list opens again after each editor, with its text
    * and the setting selected. Does nothing while the editor runs already.
    * </summary>
    * <param name="scope">The user's or the workspace's settings.</param>
    * <param name="cancellationToken">Takes the dialogs back.</param>
    * <returns>A task that completes when the editor is done.</returns>
    */
    private async Task OpenAsync(ConfigurationLayer scope, CancellationToken cancellationToken)
    {
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        _scope = scope;
        _text = string.Empty;
        int? selected = null;
        try
        {
            while (true)
            {
                _action = ListAction.None;
                _selected = null;
                _definitions = [.. _settings.Definitions];
                PickListItem<SettingDefinition>? chosen;
                _isListOpen = true;
                try
                {
                    chosen = await _dialogs.PickAsync(List(selected), cancellationToken);
                }
                finally
                {
                    _isListOpen = false;
                }

                SettingDefinition? setting = chosen?.Value ?? _selected;
                selected = setting is null ? selected : Array.IndexOf(_definitions, setting);
                if (!await AfterListAsync(chosen, setting, cancellationToken))
                {
                    return;
                }
            }
        }
        finally
        {
            _isRunning = false;
        }
    }

    /**
    * <summary>
    * Does what the list closed for.
    * </summary>
    * <param name="chosen">The item chosen with the mouse; null when a command or Escape closed it.</param>
    * <param name="setting">The setting chosen or selected; null when nothing matched.</param>
    * <param name="cancellationToken">Takes the dialogs back.</param>
    * <returns>True to open the list again; false when the editor is done.</returns>
    */
    private async Task<bool> AfterListAsync(PickListItem<SettingDefinition>? chosen, SettingDefinition? setting, CancellationToken cancellationToken)
    {
        switch (_action)
        {
            case ListAction.SwitchScope:
                _scope = _scope == ConfigurationLayer.User && _workspace.IsTrusted ? ConfigurationLayer.Workspace : ConfigurationLayer.User;
                return true;
            case ListAction.OpenFile:
                Open(_scope);
                return false;
            case ListAction.InvalidFile:
                return !await OfferToOpenAsync(cancellationToken);
            case ListAction.Edit when setting is not null:
                await EditAsync(setting, cancellationToken);
                return true;
            case ListAction.None when chosen is not null:
                if (!_configuration.IsValidToml(_scope))
                {
                    return !await OfferToOpenAsync(cancellationToken);
                }

                await EditAsync(chosen.Value, cancellationToken);
                return true;
            default:
                return false;
        }
    }

    /**
    * <summary>
    * Makes the list of the scope's settings, titled with the scope and its file.
    * </summary>
    * <param name="selected">The index of the setting to select; null for the first.</param>
    * <returns>The list.</returns>
    */
    private PickList<SettingDefinition> List(int? selected)
    {
        return new PickList<SettingDefinition>
        {
            Title = $"{(_scope == ConfigurationLayer.User ? UserTitle : WorkspaceTitle)} ({_configuration.GetLocation(_scope)})",
            Id = ListId,
            Items = [.. _definitions.Select(Item)],
            ItemsFor = text =>
            {
                _text = text;
                return new PickListItems<SettingDefinition>([.. _definitions.Select(Item)], text);
            },
            Text = _text,
            Placeholder = "Type to find a setting",
            SelectedIndex = selected,
            SearchesDescriptions = true,
            SelectionChanged = item => _selected = item?.Value,
            Preview = (item, _) => Task.FromResult<IReadOnlyList<StyledLine>>(Preview(item.Value)),
            WrapsPreview = true,
            ListWidthPercent = 60,
        };
    }

    /**
    * <summary>
    * Makes a setting's row: its key, its description, dimmer, and at the right the value
    * the scope gives it, marked when it differs from the default, with the file it comes
    * from.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The row.</returns>
    */
    private PickListItem<SettingDefinition> Item(SettingDefinition setting)
    {
        object value = ScopeValue(setting);
        string mark = Equals(value, setting.DefaultValue) ? string.Empty : ChangedMark;
        string from = Source(setting) switch
        {
            ConfigurationLayer.User => " (user)",
            ConfigurationLayer.Workspace => " (workspace)",
            _ => string.Empty,
        };
        return new PickListItem<SettingDefinition>(setting, setting.Key) { Description = setting.Description, Keys = mark + Display(value) + from };
    }

    /**
    * <summary>
    * Describes a setting beside the list: its key and description, its default, the value
    * each file gives it and the one in effect, the values it allows, and the keys that change
    * it.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The lines, wrapped by the list.</returns>
    */
    private List<StyledLine> Preview(SettingDefinition setting)
    {
        List<StyledLine> lines =
        [
            StyledLine.Plain(setting.Key),
            StyledLine.Plain(setting.Description),
            StyledLine.Plain(string.Empty),
            Row("Default", Display(setting.DefaultValue)),
            Row("User", LayerText(setting, ConfigurationLayer.User)),
        ];
        if (_workspace.IsWorkspace)
        {
            lines.Add(_workspace.IsTrusted
                ? Row("Workspace", LayerText(setting, ConfigurationLayer.Workspace))
                : Row("Workspace", "not applied, as the workspace is not trusted"));
        }

        if (_scope == ConfigurationLayer.User && !Equals(EffectiveValue(setting), ScopeValue(setting)))
        {
            lines.Add(Row("In effect", $"{Display(EffectiveValue(setting))}, from the workspace's settings"));
        }

        lines.Add(Row("Values", Values(setting)));
        if (Hints(setting) is { } hints)
        {
            lines.Add(StyledLine.Plain(string.Empty));
            lines.Add(new StyledLine([new StyledSpan(hints, StyleTokens.Muted)]));
        }

        return lines;
    }

    /**
    * <summary>
    * A labeled line of the preview.
    * </summary>
    * <param name="label">The label.</param>
    * <param name="text">The text.</param>
    * <returns>The line.</returns>
    */
    private static StyledLine Row(string label, string text)
    {
        return new StyledLine([new StyledSpan($"{label}:", StyleTokens.Muted), new StyledSpan($" {text}")]);
    }

    /**
    * <summary>
    * The value a file gives a setting, for the preview.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="layer">The user or workspace layer.</param>
    * <returns>The value, or "not set".</returns>
    */
    private string LayerText(SettingDefinition setting, ConfigurationLayer layer)
    {
        return LayerValue(setting, layer) is { } value ? Display(value) : "not set";
    }

    /**
    * <summary>
    * Describes the values a setting allows.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>Its values, or the kind of value it takes.</returns>
    */
    private static string Values(SettingDefinition setting)
    {
        if (setting.AllowedValues.Count > 0)
        {
            string[] values = [.. setting.AllowedValues.Select(Display)];
            return values.Length == 1 ? values[0] : string.Join(", ", values[..^1]) + (values.Length > 2 ? ", or " : " or ") + values[^1];
        }

        return setting.DefaultValue switch
        {
            bool => "true or false",
            long => "a whole number",
            _ => "text",
        };
    }

    /**
    * <summary>
    * Says which keys change a setting in the list, as they are bound now, and as they work
    * in the list as it opens, with nothing typed (when Space switches a true or false
    * setting).
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The sentence; null when no key does anything in the list.</returns>
    */
    private string? Hints(SettingDefinition setting)
    {
        List<string> hints = [];
        if (KeysFor(ChangeId) is { Count: > 0 } change)
        {
            hints.Add($"{string.Join(" or ", change)} {(setting is Setting<bool> ? "switches" : "changes")} it");
        }

        if (KeysFor(ResetId) is [string reset, ..])
        {
            hints.Add($"{reset} resets it");
        }

        if (KeysFor(OpenFileId) is [string file, ..])
        {
            hints.Add($"{file} opens the file");
        }

        if (KeysFor(SwitchScopeId) is [string scope, ..])
        {
            hints.Add($"{scope} shows the {(_scope == ConfigurationLayer.User ? "workspace's" : "user's")} settings");
        }

        return hints.Count == 0 ? null : string.Join("; ", hints) + ".";
    }

    /**
    * <summary>
    * The keys that run a command in the list: those of its bindings whose conditions hold,
    * highest priority first.
    * </summary>
    * <param name="commandId">The command.</param>
    * <returns>The keys, such as "ctrl+r"; empty when none run it now.</returns>
    */
    private List<string> KeysFor(string commandId)
    {
        List<string> keys = [];
        foreach (KeyBinding binding in _keymap.GetBindingsFor(commandId))
        {
            try
            {
                if (binding.Arguments.Count == 0 && Condition.Parse(binding.When).Evaluate(_context) && !keys.Contains(binding.Keys.ToString()))
                {
                    keys.Add(binding.Keys.ToString());
                }
            }
            catch (ConditionSyntaxException)
            {
                // A user's binding that does not read is never taken
            }
        }

        return keys;
    }

    /**
    * <summary>
    * Changes the selected setting: switches a true or false one in place, or closes the list
    * to edit the value in an editor of its own. A file that is not valid TOML is offered to
    * be opened instead.
    * </summary>
    */
    private void Change()
    {
        if (!_isListOpen || _selected is not { } setting)
        {
            return;
        }

        if (!_configuration.IsValidToml(_scope))
        {
            Close(ListAction.InvalidFile);
        }
        else if (setting is Setting<bool>)
        {
            Write(setting, !(bool)ScopeValue(setting));
        }
        else
        {
            Close(ListAction.Edit);
        }
    }

    /**
    * <summary>
    * Takes the selected setting out of the scope's file, so a lower layer's value applies;
    * says so when the file does not set it.
    * </summary>
    */
    private void Reset()
    {
        if (!_isListOpen || _selected is not { } setting)
        {
            return;
        }

        if (LayerValue(setting, _scope) is null)
        {
            _workbench.ShowStatusMessage($"{_configuration.GetLocation(_scope)} does not set {setting.Key}", MessageDuration);
        }
        else if (!_configuration.IsValidToml(_scope))
        {
            Close(ListAction.InvalidFile);
        }
        else
        {
            Start(setting, null);
        }
    }

    /**
    * <summary>
    * Shows the other scope's settings, in a workspace the user trusts.
    * </summary>
    */
    private void SwitchScope()
    {
        if (_isListOpen && _workspace.IsTrusted)
        {
            Close(ListAction.SwitchScope);
        }
    }

    /**
    * <summary>
    * Fills the list again when the workspace's trust changes, and shows the user's settings
    * in place of the workspace's when they stop applying.
    * </summary>
    * <param name="changed">The workspace's trust.</param>
    */
    private void TrustChanged(WorkspaceTrustChanged changed)
    {
        if (!changed.IsTrusted && _isListOpen && _scope == ConfigurationLayer.Workspace)
        {
            Close(ListAction.SwitchScope);
            return;
        }

        Refresh();
    }

    /**
    * <summary>
    * Opens the scope's file in an editor, closing the list; outside the list, the user's.
    * </summary>
    */
    private void OpenFile()
    {
        if (_isListOpen)
        {
            Close(ListAction.OpenFile);
        }
        else
        {
            Open(ConfigurationLayer.User);
        }
    }

    /**
    * <summary>
    * Closes the list for an action.
    * </summary>
    * <param name="action">What to do once it is closed.</param>
    */
    private void Close(ListAction action)
    {
        _action = action;
        _workbench.CancelDialog();
    }

    /**
    * <summary>
    * Opens a scope's file in an editor; one that does not exist yet opens empty, and saving
    * creates it.
    * </summary>
    * <param name="scope">The user or workspace layer.</param>
    */
    private void Open(ConfigurationLayer scope)
    {
        _opener.OpenFile(_configuration.GetFile(scope));
    }

    /**
    * <summary>
    * Says that the scope's file is not valid TOML, where it first goes wrong, and offers to
    * open it.
    * </summary>
    * <param name="cancellationToken">Takes the question back.</param>
    * <returns>True when the file was opened.</returns>
    */
    private async Task<bool> OfferToOpenAsync(CancellationToken cancellationToken)
    {
        string location = _configuration.GetLocation(_scope);
        ConfigurationProblem? problem = _configuration.GetProblems()
            .FirstOrDefault(found => found.Severity == NotificationSeverity.Error && found.Location.StartsWith(location + " line ", StringComparison.Ordinal));
        string where = problem is null ? string.Empty : $" At {problem.Location[(location.Length + 1)..]}: {problem.Message}";
        string? answer = await _dialogs.ConfirmAsync(
            new Confirmation
            {
                Title = "Settings File Not Valid",
                Message = $"{location} is not valid TOML, so termde will not change it: fix it, and its settings apply again.{where}",
                Buttons = [new DialogButton("open", "Open the File"), new DialogButton("cancel", "Cancel")],
            },
            cancellationToken);
        if (answer != "open")
        {
            return false;
        }

        Open(_scope);
        return true;
    }

    /**
    * <summary>
    * Edits a setting's value in an editor of its own: a true or false one is switched, one
    * with a fixed set of values picked from a list, and a number or text typed, checked as
    * it is typed.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="cancellationToken">Takes the editor back.</param>
    * <returns>A task that completes when the value is chosen, or the editor closed.</returns>
    */
    private async Task EditAsync(SettingDefinition setting, CancellationToken cancellationToken)
    {
        object current = ScopeValue(setting);
        object? value = setting switch
        {
            Setting<bool> => !(bool)current,
            _ when setting.AllowedValues.Count > 0 => await PickValueAsync(setting, current, cancellationToken),
            _ => await TypeValueAsync(setting, current, cancellationToken),
        };
        if (value is not null && !Equals(value, current))
        {
            Write(setting, value);
        }
    }

    /**
    * <summary>
    * Asks for one of a setting's values, the current one selected and the default marked.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="current">The value the scope gives it.</param>
    * <param name="cancellationToken">Takes the list back.</param>
    * <returns>The value chosen; null when the list was closed.</returns>
    */
    private async Task<object?> PickValueAsync(SettingDefinition setting, object current, CancellationToken cancellationToken)
    {
        IReadOnlyList<object> values = setting.AllowedValues;
        PickListItem<object>[] items = [.. values.Select(value => new PickListItem<object>(value, Display(value)) { Description = Equals(value, setting.DefaultValue) ? "default" : null })];
        int index = values.ToList().FindIndex(value => Equals(value, current));
        PickListItem<object>? chosen = await _dialogs.PickAsync(
            new PickList<object>
            {
                Title = setting.Key,
                Items = items,
                Placeholder = "Type to find a value",
                SelectedIndex = index >= 0 ? index : null,
            },
            cancellationToken);
        return chosen?.Value;
    }

    /**
    * <summary>
    * Asks for a number or text, with the setting's description, checked by the setting as
    * it is typed.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="current">The value the scope gives it.</param>
    * <param name="cancellationToken">Takes the prompt back.</param>
    * <returns>The value; null when the prompt was closed.</returns>
    */
    private async Task<object?> TypeValueAsync(SettingDefinition setting, object current, CancellationToken cancellationToken)
    {
        string? text = await _dialogs.PromptAsync(
            new TextPrompt
            {
                Title = setting.Key,
                Message = setting.Description,
                Text = Text(current),
                Validate = typed => Problem(setting, typed),
            },
            cancellationToken);
        return text is not null && TryParse(setting, text, out object? value) ? value : null;
    }

    /**
    * <summary>
    * Checks a value typed for a setting.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="text">The text typed.</param>
    * <returns>What is wrong with it, as a sentence; null when the setting accepts it.</returns>
    */
    private static string? Problem(SettingDefinition setting, string text)
    {
        if (!TryParse(setting, text, out object? value))
        {
            return "It must be a whole number.";
        }

        return setting.TryConvert(value, out _, out string problem) ? null : $"It {problem}.";
    }

    /**
    * <summary>
    * Reads a value typed for a setting: a whole number for a number setting, the text as it
    * is for a text one.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="text">The text typed.</param>
    * <param name="value">The value.</param>
    * <returns>False when a number setting's text is not a whole number.</returns>
    */
    private static bool TryParse(SettingDefinition setting, string text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out object? value)
    {
        if (setting.DefaultValue is long)
        {
            bool isNumber = long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number);
            value = isNumber ? number : null;
            return isNumber;
        }

        value = text;
        return true;
    }

    /**
    * <summary>
    * Sets a setting in the scope's file, or takes it out when the value is what the setting
    * would have without the file's key.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="value">The value.</param>
    */
    private void Write(SettingDefinition setting, object value)
    {
        object? written = Equals(value, Inherited(setting, _scope)) ? null : value;
        if (written is null && LayerValue(setting, _scope) is null)
        {
            return;
        }

        Start(setting, written);
    }

    /**
    * <summary>
    * Starts writing a change: the list shows it at once, and the file's value once it is
    * read again; a change that cannot be written is reported, and the list shows the value
    * as it was.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="written">The value to write; null to take the key out.</param>
    */
    private void Start(SettingDefinition setting, object? written)
    {
        ConfigurationLayer scope = _scope;
        long change = ++_changes;
        _pending[(scope, setting.Key)] = new Pending(change, written);
        Refresh();
        _ = WriteAsync(scope, setting, written, change);
    }

    /**
    * <summary>
    * Writes a change, and then shows the file's value on the loop.
    * </summary>
    * <param name="scope">The user or workspace layer.</param>
    * <param name="setting">The setting.</param>
    * <param name="written">The value to write; null to take the key out.</param>
    * <param name="change">The change's number.</param>
    * <returns>A task that completes when the change is written, and its outcome posted.</returns>
    */
    private async Task WriteAsync(ConfigurationLayer scope, SettingDefinition setting, object? written, long change)
    {
        ConfigurationEdit edit = await _writer.SetAsync(scope, setting, written).ConfigureAwait(false);

        // Posted after the writer posted the files' new values, so the list goes from the change to the file's value without showing the old one between
        _loop.Post(() => Finish(scope, setting, change, edit));
    }

    /**
    * <summary>
    * Shows a written change: the file's value in place of the change, unless a later change
    * to the setting is being written, or the reason the change could not be.
    * </summary>
    * <param name="scope">The user or workspace layer.</param>
    * <param name="setting">The setting.</param>
    * <param name="change">The change's number.</param>
    * <param name="edit">How the writing went.</param>
    */
    private void Finish(ConfigurationLayer scope, SettingDefinition setting, long change, ConfigurationEdit edit)
    {
        if (_pending.TryGetValue((scope, setting.Key), out Pending? pending) && pending.Change == change)
        {
            _pending.Remove((scope, setting.Key));
        }

        if (edit.Outcome is ConfigurationEditOutcome.InvalidFile or ConfigurationEditOutcome.Failed)
        {
            _notifications.Post(NotificationSeverity.Error, $"Cannot change {setting.Key} in {_configuration.GetLocation(scope)}: {edit.Problem}", NotificationSource);
        }

        Refresh();
    }

    /**
    * <summary>
    * Fills the list again, if it is open, with the values as they are now.
    * </summary>
    */
    private void Refresh()
    {
        _workbench.RefreshPickList(ListId);
    }

    /**
    * <summary>
    * The value the scope gives a setting: its file's, or else what it inherits.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The value.</returns>
    */
    private object ScopeValue(SettingDefinition setting)
    {
        return LayerValue(setting, _scope) ?? Inherited(setting, _scope);
    }

    /**
    * <summary>
    * The value a setting has without a scope's key: its default for the user's settings,
    * and the user's value or the default for the workspace's.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="scope">The scope.</param>
    * <returns>The value.</returns>
    */
    private object Inherited(SettingDefinition setting, ConfigurationLayer scope)
    {
        return scope == ConfigurationLayer.Workspace ? LayerValue(setting, ConfigurationLayer.User) ?? setting.DefaultValue : setting.DefaultValue;
    }

    /**
    * <summary>
    * The value in effect: the workspace's, else the user's, else the default.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The value.</returns>
    */
    private object EffectiveValue(SettingDefinition setting)
    {
        return LayerValue(setting, ConfigurationLayer.Workspace) ?? Inherited(setting, ConfigurationLayer.Workspace);
    }

    /**
    * <summary>
    * The layer the scope's value for a setting comes from.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The scope's own layer, the user's for the workspace's settings, or the default.</returns>
    */
    private ConfigurationLayer Source(SettingDefinition setting)
    {
        if (LayerValue(setting, _scope) is not null)
        {
            return _scope;
        }

        return _scope == ConfigurationLayer.Workspace && LayerValue(setting, ConfigurationLayer.User) is not null ? ConfigurationLayer.User : ConfigurationLayer.Default;
    }

    /**
    * <summary>
    * The value a file gives a setting: a change being written, or what the file set when it
    * was last read; the workspace's only while it applies.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="layer">The user or workspace layer.</param>
    * <returns>The value; null when the file does not set it.</returns>
    */
    private object? LayerValue(SettingDefinition setting, ConfigurationLayer layer)
    {
        if (_pending.TryGetValue((layer, setting.Key), out Pending? pending))
        {
            return pending.Value;
        }

        if (layer == ConfigurationLayer.Workspace && !_configuration.WorkspaceFileApplies)
        {
            return null;
        }

        return _settings.TryGetLayerValue(setting, layer, out object? value) ? value : null;
    }

    /**
    * <summary>
    * Shows a value: true or false, a number, or text as it is, an empty text as two quotes.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The text.</returns>
    */
    private static string Display(object value)
    {
        return value switch
        {
            bool flag => flag ? "true" : "false",
            long number => number.ToString(CultureInfo.InvariantCulture),
            "" => "\"\"",
            _ => value.ToString() ?? string.Empty,
        };
    }

    /**
    * <summary>
    * A value as the prompt starts with it.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The text.</returns>
    */
    private static string Text(object value)
    {
        return value is long number ? number.ToString(CultureInfo.InvariantCulture) : value.ToString() ?? string.Empty;
    }

    /**
    * <summary>
    * The context keys as they are, but with the settings list open and nothing typed in it:
    * the preview is made when an item is selected, not as text is typed, and the first one
    * before the list's context keys are set, so its hints say what the keys do in the list
    * as it opens.
    * </summary>
    * <param name="context">The context keys.</param>
    */
    private sealed class InTheList(IContextKeys context) : IContextKeys
    {
        /** <inheritdoc/> */
        public void SetValue(string key, object? value)
        {
            context.SetValue(key, value);
        }

        /** <inheritdoc/> */
        public object? GetValue(string key)
        {
            return key switch
            {
                PickListContextKeys.Id => ListId,
                Workbench.DialogHasTextKey => false,
                _ => context.GetValue(key),
            };
        }
    }

    /**
    * <summary>
    * A change being written.
    * </summary>
    * <param name="Change">Its number.</param>
    * <param name="Value">The value written; null for a key taken out.</param>
    */
    private sealed record Pending(long Change, object? Value);
}
