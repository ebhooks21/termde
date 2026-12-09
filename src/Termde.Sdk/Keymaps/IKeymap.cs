/**
* IKeymap.cs
* Author: Eric Hooks, 2026
* Purpose: Declares the keymap: key bindings in layers (built-in defaults, the keymap preset,
* the user's and the workspace's overrides), the bindings in effect, and the problems found
* in them.
*/

using Termde.Sdk.Commands;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;

namespace Termde.Sdk.Keymaps;

/**
* <summary>
* Where a key binding comes from, from lowest to highest priority: a binding in a higher
* layer wins over one with the same keys in a lower layer.
* </summary>
*/
public enum KeymapLayer
{
    /** <summary>termde's built-in bindings, which apply in every preset.</summary> */
    Default,

    /** <summary>The keymap preset: standard or Vim bindings.</summary> */
    Preset,

    /** <summary>The user's configuration.</summary> */
    User,

    /** <summary>The workspace's configuration.</summary> */
    Workspace,
}

/**
* <summary>
* A key binding as written in code or configuration, before it is checked.
* </summary>
*/
public sealed record KeyBindingDefinition
{
    /**
    * <summary>
    * The keys, as a <see cref="KeySequence"/> text form such as "ctrl+s" or "ctrl+k ctrl+s".
    * </summary>
    */
    public required string Keys { get; init; }

    /**
    * <summary>
    * The command id to run, or the id with a "-" in front to remove that command's binding
    * to these keys from the layers below (and from earlier in the same layer), such as
    * "-app.quit".
    * </summary>
    */
    public required string Command { get; init; }

    /**
    * <summary>
    * When the binding applies, as a condition on context keys (the language of command
    * enablement conditions); null or empty means always. For a removal, a condition limits
    * it to the bindings with exactly this condition.
    * </summary>
    */
    public string? When { get; init; }

    /**
    * <summary>
    * The arguments passed to the command, or null for none.
    * </summary>
    */
    public CommandArguments? Arguments { get; init; }

    /**
    * <summary>
    * Where the binding was written, for messages, such as "config.toml line 12"; null for
    * built-in bindings.
    * </summary>
    */
    public string? Origin { get; init; }
}

/**
* <summary>
* A checked key binding in effect.
* </summary>
* <param name="Keys">The keys.</param>
* <param name="CommandId">The command it runs.</param>
* <param name="When">Its condition as written; empty when it always applies.</param>
* <param name="Arguments">The arguments passed to the command.</param>
* <param name="Layer">The layer it comes from.</param>
* <param name="Origin">Where it was written, or null for built-in bindings.</param>
*/
public sealed record KeyBinding(KeySequence Keys, string CommandId, string When, CommandArguments Arguments, KeymapLayer Layer, string? Origin);

/**
* <summary>
* A problem with a key binding, or something about it worth knowing.
* </summary>
* <param name="Severity">Error: the binding was ignored. Warning: it may not work as meant. Information: it works, with a side effect.</param>
* <param name="Message">What is wrong, naming the keys and the command.</param>
* <param name="Layer">The layer of the binding.</param>
* <param name="Origin">Where the binding was written, or null for built-in bindings.</param>
*/
public sealed record KeymapDiagnostic(NotificationSeverity Severity, string Message, KeymapLayer Layer, string? Origin)
{
    /**
    * <summary>
    * Formats the diagnostic as one line, such as "warning: user (config.toml line 3): ...".
    * </summary>
    * <returns>The line.</returns>
    */
    public override string ToString()
    {
        string severity = Severity switch
        {
            NotificationSeverity.Error => "error",
            NotificationSeverity.Warning => "warning",
            _ => "info",
        };
        string where = Origin is null ? Layer.ToString().ToLowerInvariant() : $"{Layer.ToString().ToLowerInvariant()} ({Origin})";
        return $"{severity}: {where}: {Message}";
    }
}

/**
* <summary>
* Published on the event bus when a layer's bindings are replaced.
* </summary>
* <param name="Layer">The layer.</param>
*/
public sealed record KeymapChanged(KeymapLayer Layer);

/**
* <summary>
* Provides a built-in feature's default key bindings, which go in the
* <see cref="KeymapLayer.Default"/> layer when termde starts.
* </summary>
*/
public interface IKeyBindingContributor
{
    /**
    * <summary>
    * Returns the feature's default bindings. Each must work without Alt, Ctrl+Shift, and
    * Super, or be an alternative to one that does: window managers and terminals often
    * take those chords for themselves.
    * </summary>
    * <returns>The bindings.</returns>
    */
    IEnumerable<KeyBindingDefinition> GetKeyBindings();
}

/**
* <summary>
* The key bindings. Safe to use from any thread.
* </summary>
*/
public interface IKeymap
{
    /**
    * <summary>
    * The bindings in effect, highest priority first: by layer (workspace first), and within
    * a layer the later binding first. Removed bindings are left out; bindings with the same
    * keys as a higher one are included, because a condition may let the lower one apply.
    * </summary>
    */
    IReadOnlyList<KeyBinding> Bindings { get; }

    /**
    * <summary>
    * Replaces the bindings of a layer, for example after the user's configuration changed.
    * Bindings that cannot be read are skipped and reported by <see cref="GetDiagnostics"/>;
    * this never throws for a bad binding.
    * </summary>
    * <param name="layer">The layer.</param>
    * <param name="bindings">Its new bindings, in order.</param>
    */
    void SetLayer(KeymapLayer layer, IEnumerable<KeyBindingDefinition> bindings);

    /**
    * <summary>
    * Checks every binding against the commands registered now: bindings that were skipped,
    * unknown commands, invalid arguments, duplicate bindings in one layer, keys that wait
    * for a longer sequence, and chords most terminals cannot send.
    * </summary>
    * <returns>The problems, in layer order.</returns>
    */
    IReadOnlyList<KeymapDiagnostic> GetDiagnostics();

    /**
    * <summary>
    * The bindings that run a command, highest priority first, for menus and the command
    * palette to show next to it.
    * </summary>
    * <param name="commandId">The command's id.</param>
    * <returns>The bindings; empty when the command has none.</returns>
    */
    IReadOnlyList<KeyBinding> GetBindingsFor(string commandId);
}
