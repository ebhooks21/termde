/**
* BufferSettings.cs
* Author: Eric Hooks, 2026
* Purpose: The settings of open buffers: for now, how many steps undo keeps.
*/

using Termde.Sdk.Configuration;

namespace Termde.Core.Buffers;

/**
* <summary>
* Defines and contributes the buffer settings.
* </summary>
*/
public sealed class BufferSettings : ISettingContributor
{
    /** <summary>How many steps each buffer's undo history keeps. Vim's 'undolevels'.</summary> */
    public static readonly Setting<long> UndoLimit = new(
        "editor.undo-limit",
        1000,
        "How many steps undo keeps for each buffer; beyond it the oldest are dropped.",
        value => value is >= 1 and <= 100_000 ? null : "must be between 1 and 100000 steps");

    /** <inheritdoc/> */
    public IEnumerable<SettingDefinition> GetSettings()
    {
        yield return UndoLimit;
    }
}
