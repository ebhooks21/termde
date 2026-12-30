/**
* ExCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The first commands of Vim mode's command line, one for each thing its completion
* knows: :edit for files, :buffer for open ones, :set for settings, and :colorscheme.
*/
using System.Globalization;
using System.Text;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* Contributes :edit, :buffer, :set, and :colorscheme.
* </summary>
* <param name="files">Opens files.</param>
* <param name="buffers">The open files.</param>
* <param name="workbench">Shows them.</param>
* <param name="settings">The settings.</param>
* <param name="changer">Writes them.</param>
* <param name="colorschemes">Names the colorschemes.</param>
*/
public sealed class ExCommands(FileActions files, BufferManager buffers, Workbench workbench, Settings settings, SettingChanger changer, ColorschemeCatalog colorschemes) : IExCommandContributor
{
    /** <summary>What messages about settings that could not be written come from.</summary> */
    private const string MessageSource = "Vim";

    /** <summary>What a command that needs an argument says without one.</summary> */
    private const string ArgumentRequired = "Argument required";

    /** <inheritdoc/> */
    public IEnumerable<ExCommand> GetExCommands()
    {
        yield return new ExCommand { Name = "edit", Shortest = 1, Run = argument => Task.FromResult(Edit(argument)), Complete = CompletePath };
        yield return new ExCommand { Name = "buffer", Shortest = 1, Run = argument => Task.FromResult(ShowBuffer(argument)), Complete = CompleteBuffer };
        yield return new ExCommand { Name = "set", Shortest = 2, Run = SetAsync, Complete = CompleteSetting };
        yield return new ExCommand { Name = "colorscheme", Shortest = 4, Run = SetColorschemeAsync, Complete = CompleteColorscheme };
    }

    /**
    * <summary>
    * Opens a file in the tab on top, as Vim does in its window; the one it showed stays open.
    * </summary>
    * <param name="argument">The path, whose blanks may have a backslash before them, as Vim wants it.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? Edit(string argument)
    {
        if (argument.Length == 0)
        {
            return ExMessage.Error(ArgumentRequired);
        }

        string path = files.Resolve(argument.Replace("\\ ", " ", StringComparison.Ordinal));
        if (Directory.Exists(path))
        {
            return ExMessage.Error($"{files.Display(path)} is a folder");
        }

        // Why it did not open is said by a notification, or asked, for a file that looks binary
        return files.Open(path, EditorPlacement.ActiveTab) is null ? ExMessage.Error($"Not opened: {files.Display(path)}") : null;
    }

    /**
    * <summary>
    * Completes a path from the workspace folder, "~", or "/".
    * </summary>
    * <param name="argument">What is typed of it.</param>
    * <returns>The files and folders that start so.</returns>
    */
    private ExChoices CompletePath(string argument)
    {
        // A folder is listed anew each time, so the completion knows files made since
        PickListItems<string> entries = new PathCompletion(files.Resolve).ItemsFor(argument.Replace("\\ ", " ", StringComparison.Ordinal));
        string folder = argument[..(argument.LastIndexOf('/') + 1)];
        return new ExChoices(0, [.. entries.Items.Where(item => item.Title.StartsWith(entries.Filter, StringComparison.Ordinal)).Select(item => new ExChoice(folder + item.Title, item.Title))]);
    }

    /**
    * <summary>
    * Shows an open file by its number, its name, or a part of its name that no other has.
    * Without an argument, the file shown stays.
    * </summary>
    * <param name="argument">The number or name.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? ShowBuffer(string argument)
    {
        if (argument.Length == 0)
        {
            return null;
        }

        EditorBuffer? found;
        if (argument.All(char.IsAsciiDigit))
        {
            if (!int.TryParse(argument, CultureInfo.InvariantCulture, out int id) || !buffers.TryGet(id, out found))
            {
                return ExMessage.Error($"Buffer {argument} does not exist");
            }
        }
        else
        {
            found = buffers.Buffers.FirstOrDefault(buffer => NameOf(buffer) == argument);
            if (found is null)
            {
                EditorBuffer[] matching = [.. buffers.Buffers.Where(buffer => NameOf(buffer).Contains(argument, StringComparison.Ordinal))];
                if (matching.Length != 1)
                {
                    return ExMessage.Error(matching.Length == 0 ? $"No matching buffer for {argument}" : $"More than one match for {argument}");
                }

                found = matching[0];
            }
        }

        workbench.ShowBuffer(found, EditorPlacement.ActiveTab);
        return null;
    }

    /**
    * <summary>
    * Completes the name of an open file from any part of it.
    * </summary>
    * <param name="argument">The part typed.</param>
    * <returns>The names that have it.</returns>
    */
    private ExChoices CompleteBuffer(string argument)
    {
        return ExChoices.Of(0, buffers.Buffers.Select(NameOf).Where(name => name.Contains(argument, StringComparison.Ordinal)));
    }

    /**
    * <summary>
    * How an open file is named: its path from the workspace folder, or Untitled and a number.
    * </summary>
    * <param name="buffer">The file.</param>
    * <returns>The name.</returns>
    */
    private string NameOf(EditorBuffer buffer)
    {
        return buffer.Path is { } path ? files.Display(path) : buffer.Name;
    }

    /**
    * <summary>
    * Shows or changes settings by their keys, one after another, until one cannot be: a
    * setting that is on or off as <c>key</c>, <c>nokey</c>, or <c>key!</c> for the other;
    * another as <c>key=value</c>; <c>key?</c> shows it, and <c>key&amp;</c> puts its default
    * back. Changes are written where the settings editor writes them.
    * </summary>
    * <param name="argument">What to set, separated by blanks; a blank in a value has a backslash before it.</param>
    * <returns>What was asked to be shown, or what went wrong.</returns>
    */
    private async Task<ExMessage?> SetAsync(string argument)
    {
        List<string> shown = [];
        foreach (string word in SplitWords(argument))
        {
            (ExMessage? said, object? value, SettingDefinition? setting) = ReadSetting(word);
            if (said is { IsError: true })
            {
                return said;
            }

            if (said is not null)
            {
                shown.Add(said.Text);
            }
            else if (setting is not null && value is not null && !await changer.ChangeAsync(setting, value, MessageSource, CancellationToken.None))
            {
                return ExMessage.Error($"Not changed: {setting.Key}");
            }
        }

        return argument.Length == 0 ? ExMessage.Error(ArgumentRequired) : shown.Count > 0 ? new ExMessage(string.Join("  ", shown)) : null;
    }

    /**
    * <summary>
    * Reads one of the words after :set.
    * </summary>
    * <param name="word">The word.</param>
    * <returns>What to say, or else the setting and its new value.</returns>
    */
    private (ExMessage? Said, object? Value, SettingDefinition? Setting) ReadSetting(string word)
    {
        int end = word.IndexOfAny(['=', ':', '?', '!', '&']);
        string key = end < 0 ? word : word[..end];
        char mark = end < 0 ? '\0' : word[end];
        string rest = end < 0 ? string.Empty : word[(end + 1)..];
        bool isOff = false;
        if (!settings.TryGetDefinition(key, out SettingDefinition? setting))
        {
            isOff = key.StartsWith("no", StringComparison.Ordinal) && settings.TryGetDefinition(key[2..], out setting) && setting.DefaultValue is bool;
            if (!isOff || setting is null)
            {
                return (ExMessage.Error($"Unknown setting: {key}"), null, null);
            }
        }

        object current = Current(setting);
        bool isValue = mark is '=' or ':';
        if ((isOff && end >= 0) || (!isValue && rest.Length > 0) || (mark == '!' && current is not bool))
        {
            return (ExMessage.Error($"Invalid argument: {word}"), null, null);
        }

        if (mark == '?' || (mark == '\0' && current is not bool))
        {
            return (new ExMessage(Describe(setting, current)), null, null);
        }

        object value = mark switch
        {
            '&' => setting.DefaultValue,
            '!' => !(bool)current,
            '\0' => !isOff,
            _ => ReadValue(setting, rest),
        };
        return setting.TryConvert(value, out object converted, out string problem)
            ? (null, converted, setting)
            : (ExMessage.Error($"{setting.Key} {problem}"), null, null);
    }

    /**
    * <summary>
    * Reads a value as the kind a setting has; one that is not of that kind stays text, which
    * the setting then refuses.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="text">The value typed.</param>
    * <returns>The value.</returns>
    */
    private static object ReadValue(SettingDefinition setting, string text)
    {
        return setting.DefaultValue switch
        {
            bool when text is "true" or "false" => text == "true",
            long when long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) => number,
            _ => text,
        };
    }

    /**
    * <summary>
    * The value of a setting for every file.
    * </summary>
    * <param name="setting">The setting.</param>
    * <returns>The value.</returns>
    */
    private object Current(SettingDefinition setting)
    {
        return settings.TryGetLayerValue(setting, settings.GetLayer(setting), out object? value) ? value : setting.DefaultValue;
    }

    /**
    * <summary>
    * Shows a setting's value as Vim does: the key alone or after "no", or the key and value.
    * </summary>
    * <param name="setting">The setting.</param>
    * <param name="value">Its value.</param>
    * <returns>The text.</returns>
    */
    private static string Describe(SettingDefinition setting, object value)
    {
        return value is bool isOn ? (isOn ? string.Empty : "no") + setting.Key : $"{setting.Key}={Write(value)}";
    }

    /**
    * <summary>
    * Writes a value as it is typed.
    * </summary>
    * <param name="value">The value.</param>
    * <returns>The text.</returns>
    */
    private static string Write(object value)
    {
        return value is bool isOn ? (isOn ? "true" : "false") : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /**
    * <summary>
    * Completes the last word after :set: a setting's key, also after "no" for one that is on
    * or off, or its value after "=": those it allows, or the one it has.
    * </summary>
    * <param name="argument">The words typed.</param>
    * <returns>The choices.</returns>
    */
    private ExChoices CompleteSetting(string argument)
    {
        int start = argument.Length;
        while (start > 0 && (argument[start - 1] != ' ' || (start > 1 && argument[start - 2] == '\\')))
        {
            start--;
        }

        string word = argument[start..];
        int equals = word.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0)
        {
            IEnumerable<string> keys = settings.Definitions.Select(setting => setting.Key);
            IEnumerable<string> off = word.StartsWith("no", StringComparison.Ordinal) ? settings.Definitions.Where(setting => setting.DefaultValue is bool).Select(setting => "no" + setting.Key) : [];
            return ExChoices.Of(start, keys.Concat(off).Where(key => key.StartsWith(word, StringComparison.Ordinal)));
        }

        if (!settings.TryGetDefinition(word[..equals], out SettingDefinition? named))
        {
            return ExChoices.None;
        }

        string typed = word[(equals + 1)..];
        IEnumerable<object> values = named.DefaultValue is bool ? [true, false] : named.AllowedValues.Count > 0 ? named.AllowedValues : typed.Length == 0 ? [Current(named)] : [];
        return ExChoices.Of(start + equals + 1, values.Select(value => Write(value).Replace(" ", "\\ ", StringComparison.Ordinal)).Where(value => value.StartsWith(typed, StringComparison.Ordinal)));
    }

    /**
    * <summary>
    * Splits an argument at its blanks, except those with a backslash before them, which it
    * takes off.
    * </summary>
    * <param name="argument">The argument.</param>
    * <returns>The words.</returns>
    */
    private static List<string> SplitWords(string argument)
    {
        List<string> words = [];
        StringBuilder word = new();
        for (int index = 0; index < argument.Length; index++)
        {
            if (argument[index] == '\\' && index + 1 < argument.Length && argument[index + 1] == ' ')
            {
                word.Append(' ');
                index++;
            }
            else if (argument[index] != ' ')
            {
                word.Append(argument[index]);
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }

    /**
    * <summary>
    * Puts a colorscheme in use, as Edit > Colorscheme does, or without a name says which one is.
    * </summary>
    * <param name="argument">The scheme's name.</param>
    * <returns>What to say.</returns>
    */
    private async Task<ExMessage?> SetColorschemeAsync(string argument)
    {
        if (argument.Length == 0)
        {
            return new ExMessage(settings.GetValue(WorkbenchSettings.ColorschemeSetting));
        }

        if (!colorschemes.GetNames().Contains(argument))
        {
            return ExMessage.Error($"Cannot find colorscheme {argument}");
        }

        return await changer.ChangeAsync(WorkbenchSettings.ColorschemeSetting, argument, MessageSource, CancellationToken.None) ? null : ExMessage.Error("Colorscheme not changed");
    }

    /**
    * <summary>
    * Completes a colorscheme's name.
    * </summary>
    * <param name="argument">What is typed of it.</param>
    * <returns>The names that start so.</returns>
    */
    private ExChoices CompleteColorscheme(string argument)
    {
        return ExChoices.Of(0, colorschemes.GetNames().Where(name => name.StartsWith(argument, StringComparison.Ordinal)));
    }
}
