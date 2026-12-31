/**
* ExSettingCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands of Vim mode's command line for settings: :set, which knows termde's
* settings and Vim's options for them, and :colorscheme.
*/
using System.Globalization;
using System.Text;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Themes;
using Termde.Core.Views;
using Termde.Sdk.Configuration;

namespace Termde.Core.Vim;

/**
* <summary>
* Contributes :set and :colorscheme.
* </summary>
* <param name="workbench">Shows the file whose settings may be its own.</param>
* <param name="settings">The settings.</param>
* <param name="changer">Writes them.</param>
* <param name="colorschemes">Names the colorschemes.</param>
*/
public sealed class ExSettingCommands(Workbench workbench, Settings settings, SettingChanger changer, ColorschemeCatalog colorschemes) : IExCommandContributor
{
    /** <summary>What messages about settings that could not be written come from.</summary> */
    private const string MessageSource = "Vim";

    /** <inheritdoc/> */
    public IEnumerable<ExCommand> GetExCommands()
    {
        yield return new ExCommand { Name = "set", Shortest = 2, Argument = ExArgument.Required, Run = call => SetAsync(call.Argument), Complete = CompleteSetting };
        yield return new ExCommand { Name = "colorscheme", Shortest = 4, Run = call => SetColorschemeAsync(call.Argument), Complete = CompleteColorscheme };
    }

    /**
    * <summary>
    * Shows or changes settings, by their keys or by Vim's names, one after another, until one cannot be: a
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
            else if (setting is not null && value is not null)
            {
                if (!await changer.ChangeAsync(setting, value, MessageSource, CancellationToken.None))
                {
                    return ExMessage.Error($"Not changed: {setting.Key}");
                }

                if (Kept(setting, value) is { } kept)
                {
                    shown.Add(kept);
                }
            }
        }

        return shown.Count > 0 ? new ExMessage(string.Join("  ", shown)) : null;
    }

    /**
    * <summary>
    * Says that the file shown keeps an indentation of its own, which otherwise would look as
    * if nothing had changed.
    * </summary>
    * <param name="setting">The setting changed.</param>
    * <param name="value">Its value.</param>
    * <returns>What to say; null when the file follows it.</returns>
    */
    private string? Kept(SettingDefinition setting, object value)
    {
        if (workbench.ActiveEditor?.Options is not { } options)
        {
            return null;
        }

        return setting == EditorSettings.TabSize && !value.Equals((long)options.TabSize) ? $"This file keeps {options.TabSize}, by its own indentation or .editorconfig"
            : setting == EditorSettings.InsertSpaces && !value.Equals(options.InsertSpaces) ? $"This file keeps {(options.InsertSpaces ? "spaces" : "tabs")}, by its own indentation or .editorconfig"
            : null;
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
        string typed = end < 0 ? word : word[..end];
        char mark = end < 0 ? '\0' : word[end];
        string rest = end < 0 ? string.Empty : word[(end + 1)..];
        string? prefix = null;
        if (Find(typed) is not { } found)
        {
            // Vim's invwrap is wrap!
            prefix = typed.StartsWith("no", StringComparison.Ordinal) ? "no" : typed.StartsWith("inv", StringComparison.Ordinal) ? "inv" : null;
            if (prefix is null || Find(typed[prefix.Length..]) is not { Default: bool } named)
            {
                return (ExMessage.Error($"Unknown setting: {typed}"), null, null);
            }

            found = named;
        }

        SettingDefinition setting = found.Setting;
        object held = Current(setting);
        object current = found.Read(held);
        bool isValue = mark is '=' or ':';
        if ((prefix is not null && end >= 0) || (!isValue && rest.Length > 0) || (mark == '!' && current is not bool))
        {
            return (ExMessage.Error($"Invalid argument: {word}"), null, null);
        }

        if (mark == '?' || (mark == '\0' && current is not bool))
        {
            return (new ExMessage(Describe(found.Name, current)), null, null);
        }

        object value = mark switch
        {
            '&' => setting.DefaultValue,
            '!' => found.Write(held, !(bool)current),
            '\0' => found.Write(held, prefix switch { "no" => false, "inv" => !(bool)current, _ => true }),
            _ => found.Write(held, ReadValue(found.Default, rest)),
        };
        return setting.TryConvert(value, out object converted, out string problem)
            ? (null, converted, setting)
            : (ExMessage.Error($"{found.Name} {problem}"), null, null);
    }

    /**
    * <summary>
    * What a name after :set is for.
    * </summary>
    * <param name="Name">The name: a setting's key, or that of an option of Vim.</param>
    * <param name="Setting">The setting.</param>
    * <param name="Default">The value it has by default, by that name.</param>
    * <param name="Read">The value by that name for one of the setting's.</param>
    * <param name="Write">The setting's value for one by that name, from its value now.</param>
    */
    private sealed record Named(string Name, SettingDefinition Setting, object Default, Func<object, object> Read, Func<object, object, object> Write);

    /**
    * <summary>
    * Finds what a name is for.
    * </summary>
    * <param name="name">A setting's key, or an option of Vim.</param>
    * <returns>What it is for; null for nothing.</returns>
    */
    private Named? Find(string name)
    {
        if (settings.TryGetDefinition(name, out SettingDefinition? setting))
        {
            return new Named(name, setting, setting.DefaultValue, value => value, (_, value) => value);
        }

        if (VimOptions.Find(name) is not { } option)
        {
            return null;
        }

        object Read(object value)
        {
            return option.Read is { } read ? read(value) : value;
        }

        return new Named(option.Name, option.Setting, Read(option.Setting.DefaultValue), Read, (held, value) => option.Write is { } write && value is bool isOn ? write(held, isOn) : value);
    }

    /**
    * <summary>
    * Reads a value as the kind a setting has; one that is not of that kind stays text, which
    * the setting then refuses.
    * </summary>
    * <param name="kind">A value of the setting.</param>
    * <param name="text">The value typed.</param>
    * <returns>The value.</returns>
    */
    private static object ReadValue(object kind, string text)
    {
        return kind switch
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
    * <param name="name">Its name.</param>
    * <param name="value">Its value.</param>
    * <returns>The text.</returns>
    */
    private static string Describe(string name, object value)
    {
        return value is bool isOn ? (isOn ? string.Empty : "no") + name : $"{name}={Write(value)}";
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
            string[] keys = [.. VimOptions.All.Select(option => option.Name), .. settings.Definitions.Select(setting => setting.Key)];
            IEnumerable<string> off = word.StartsWith("no", StringComparison.Ordinal) ? keys.Where(key => Find(key) is { Default: bool }).Select(key => "no" + key) : [];
            return ExChoices.Of(start, keys.Concat(off).Where(key => key.StartsWith(word, StringComparison.Ordinal)));
        }

        if (Find(word[..equals]) is not { } named)
        {
            return ExChoices.None;
        }

        string typed = word[(equals + 1)..];
        IEnumerable<object> values = named.Default is bool ? [true, false] : named.Setting.AllowedValues.Count > 0 ? named.Setting.AllowedValues : typed.Length == 0 ? [Current(named.Setting)] : [];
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
