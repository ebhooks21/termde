/**
* SettingChanger.cs
* Author: Eric Hooks, 2026
* Purpose: Changes a setting for a command, such as choosing a colorscheme or turning Vim mode
* on: in the file that sets it, saying what went wrong when it cannot.
*/

using Termde.Sdk.Configuration;
using Termde.Sdk.Notifications;

namespace Termde.Core.Configuration;

/**
* <summary>
* Writes settings where they are set.
* </summary>
* <param name="settings">Tells which layer sets a setting.</param>
* <param name="writer">Writes the files.</param>
* <param name="configuration">Names the files.</param>
* <param name="notifications">Says what went wrong.</param>
*/
public sealed class SettingChanger(ISettings settings, ConfigurationWriter writer, ConfigurationService configuration, INotificationService notifications)
{
    /**
    * <summary>
    * Writes a value in the file that sets the setting: the workspace's when that does, since
    * the user's would not apply, or else the user's. A default takes the setting out of the
    * user's file, as the settings editor does.
    * </summary>
    * <typeparam name="T">The setting's type.</typeparam>
    * <param name="setting">The setting.</param>
    * <param name="value">The value.</param>
    * <param name="source">What a message about a failure comes from.</param>
    * <param name="cancellationToken">Cancels the wait for changes written before.</param>
    * <returns>True when the value is in use; false when it could not be written, and the reason is posted.</returns>
    */
    public async Task<bool> ChangeAsync<T>(Setting<T> setting, T value, string source, CancellationToken cancellationToken)
        where T : notnull
    {
        return await ChangeAsync((SettingDefinition)setting, value, source, cancellationToken);
    }

    /**
    * <summary>
    * Writes a value of a setting known only by its key, as the other does.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="value">The value, of the setting's type and accepted by it.</param>
    * <param name="source">What a message about a failure comes from.</param>
    * <param name="cancellationToken">Cancels the wait for changes written before.</param>
    * <returns>True when the value is in use; false when it could not be written, and the reason is posted.</returns>
    */
    public async Task<bool> ChangeAsync(SettingDefinition setting, object value, string source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(setting);
        ArgumentNullException.ThrowIfNull(value);
        ConfigurationLayer layer = settings.GetLayer(setting) == ConfigurationLayer.Workspace ? ConfigurationLayer.Workspace : ConfigurationLayer.User;
        object? written = layer == ConfigurationLayer.User && value.Equals(setting.DefaultValue) ? null : value;

        // The new value waits on the loop to be applied; going on there even when the file is already written goes on after it
        ConfigurationEdit edit = await writer.SetAsync(layer, setting, written, cancellationToken)
            .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
        if (edit.Outcome is ConfigurationEditOutcome.InvalidFile or ConfigurationEditOutcome.Failed)
        {
            notifications.Post(NotificationSeverity.Error, $"Cannot change {setting.Key} in {configuration.GetLocation(layer)}: {edit.Problem}", source);
            return false;
        }

        return true;
    }
}
