/**
* Keymap.cs
* Author: Eric Hooks, 2026
* Purpose: Holds the key bindings in their layers, works out the bindings in effect after
* overrides and removals, and reports problems with them.
*/

using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using Termde.Core.Commands;
using Termde.Core.Conditions;
using Termde.Sdk.Commands;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;

namespace Termde.Core.Keymaps;

/**
* <summary>
* The key bindings, in layers from <see cref="KeymapLayer.Default"/> to
* <see cref="KeymapLayer.Workspace"/>. Bad bindings never throw: they are skipped and
* reported by <see cref="GetDiagnostics"/>. Thread-safe: readers see an immutable snapshot,
* replaced whenever a layer changes.
* </summary>
*/
public sealed partial class Keymap : IKeymap
{
    /** <summary>The commands, to check what bindings run.</summary> */
    private readonly CommandRegistry _commands;

    /** <summary>Announces changed layers.</summary> */
    private readonly IEventBus _events;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<Keymap> _logger;

    /** <summary>Serializes layer changes.</summary> */
    private readonly Lock _gate = new();

    /** <summary>The checked entries of each layer that has been set, guarded by the gate.</summary> */
    private readonly Dictionary<KeymapLayer, LayerContents> _layers = [];

    /** <summary>The bindings in effect; replaced as a whole.</summary> */
    private volatile Snapshot _snapshot = Snapshot.Empty;

    /**
    * <summary>
    * Creates an empty keymap.
    * </summary>
    * <param name="commands">The command registry.</param>
    * <param name="events">The event bus.</param>
    * <param name="logger">The log.</param>
    */
    public Keymap(CommandRegistry commands, IEventBus events, ILogger<Keymap> logger)
    {
        _commands = commands;
        _events = events;
        _logger = logger;
    }

    /** <inheritdoc/> */
    public IReadOnlyList<KeyBinding> Bindings => _snapshot.Bindings;

    /**
    * <summary>
    * The bindings in effect with their parsed conditions, highest priority first.
    * </summary>
    */
    internal IReadOnlyList<ActiveBinding> ActiveBindings => _snapshot.Active;

    /** <inheritdoc/> */
    public void SetLayer(KeymapLayer layer, IEnumerable<KeyBindingDefinition> bindings)
    {
        if (!Enum.IsDefined(layer))
        {
            throw new ArgumentOutOfRangeException(nameof(layer), layer, "Unknown keymap layer.");
        }

        ArgumentNullException.ThrowIfNull(bindings);
        LayerContents contents = Read(layer, bindings);

        Snapshot snapshot;
        lock (_gate)
        {
            _layers[layer] = contents;
            snapshot = Snapshot.Build(_layers);
            _snapshot = snapshot;
        }

        LogLayerSet(layer, contents.Entries.Count, contents.Problems.Count, snapshot.Active.Count);
        _events.Publish(new KeymapChanged(layer));
    }

    /** <inheritdoc/> */
    public IReadOnlyList<KeymapDiagnostic> GetDiagnostics()
    {
        Snapshot snapshot = _snapshot;
        List<KeymapDiagnostic> diagnostics = [.. snapshot.Problems];
        HashSet<KeySequence> reportedPrefixes = [];

        // Lowest priority first, so each layer's problems read in the order they were written
        for (int index = snapshot.Active.Count - 1; index >= 0; index--)
        {
            KeyBinding binding = snapshot.Active[index].Binding;
            CheckCommand(binding, diagnostics);
            CheckChords(snapshot, binding, diagnostics);
            CheckDuplicate(snapshot, index, diagnostics);
            CheckPrefix(snapshot, index, reportedPrefixes, diagnostics);
        }

        return [.. diagnostics.OrderBy(diagnostic => diagnostic.Layer)];
    }

    /** <inheritdoc/> */
    public IReadOnlyList<KeyBinding> GetBindingsFor(string commandId)
    {
        return [.. _snapshot.Bindings.Where(binding => string.Equals(binding.CommandId, commandId, StringComparison.Ordinal))];
    }

    /**
    * <summary>
    * The bindings in effect whose keys start with a chord, highest priority first.
    * </summary>
    * <param name="first">The first chord.</param>
    * <returns>The bindings; empty when none starts with it.</returns>
    */
    internal IReadOnlyList<ActiveBinding> GetBindingsStartingWith(KeyChord first)
    {
        return _snapshot.GetBindingsStartingWith(first);
    }

    /**
    * <summary>
    * Checks a layer's bindings as written, keeping the valid ones and describing the rest.
    * </summary>
    * <param name="layer">The layer.</param>
    * <param name="bindings">Its bindings.</param>
    * <returns>The valid entries and the problems.</returns>
    */
    private static LayerContents Read(KeymapLayer layer, IEnumerable<KeyBindingDefinition> bindings)
    {
        List<Entry> entries = [];
        List<KeymapDiagnostic> problems = [];
        foreach (KeyBindingDefinition? definition in bindings)
        {
            if (definition is null)
            {
                problems.Add(new KeymapDiagnostic(NotificationSeverity.Error, "A key binding is missing (null).", layer, null));
                continue;
            }

            List<string> errors = [];
            if (!KeySequence.TryParse(definition.Keys, out KeySequence? keys, out string keysError))
            {
                errors.Add(keysError);
            }

            string command = definition.Command?.Trim() ?? string.Empty;
            bool isRemoval = command.StartsWith('-');
            string commandId = isRemoval ? command[1..] : command;
            if (!CommandRegistry.IsValidId(commandId))
            {
                errors.Add($"'{command}' is not a command id, such as app.quit (or -app.quit, to remove a binding).");
            }

            Condition when = Condition.Always;
            try
            {
                when = Condition.Parse(definition.When);
            }
            catch (ConditionSyntaxException exception)
            {
                errors.Add($"The condition is not valid: {exception.Message}");
            }

            if (errors.Count > 0)
            {
                string message = $"The binding of '{definition.Keys}' to '{definition.Command}' was ignored: {string.Join(" ", errors)}";
                problems.Add(new KeymapDiagnostic(NotificationSeverity.Error, message, layer, definition.Origin));
                continue;
            }

            entries.Add(new Entry(keys!, commandId, isRemoval, when, definition.Arguments ?? CommandArguments.Empty, layer, definition.Origin));
        }

        return new LayerContents(entries, problems);
    }

    /**
    * <summary>
    * Reports a binding to a command that does not exist, or with arguments it does not accept.
    * </summary>
    * <param name="binding">The binding.</param>
    * <param name="diagnostics">Where to add the problem.</param>
    */
    private void CheckCommand(KeyBinding binding, List<KeymapDiagnostic> diagnostics)
    {
        if (!_commands.TryGetRegistered(binding.CommandId, out RegisteredCommand? command))
        {
            diagnostics.Add(new KeymapDiagnostic(
                NotificationSeverity.Warning,
                $"{binding.Keys} runs {binding.CommandId}, which is not a command, so it does nothing.",
                binding.Layer,
                binding.Origin));
        }
        else if (!ArgumentBinder.TryBind(command.Definition, binding.Arguments, out _, out IReadOnlyList<string> problems))
        {
            diagnostics.Add(new KeymapDiagnostic(
                NotificationSeverity.Error,
                $"{binding.Keys} runs {binding.CommandId} ({command.Definition.DisplayName}) with arguments it does not accept: {string.Join(" ", problems)}",
                binding.Layer,
                binding.Origin));
        }
    }

    /**
    * <summary>
    * Reports chords that terminals send as other chords, or never send, unless the layer
    * also binds the command to the chord sent instead, as ctrl+6 and ctrl+^ are bound
    * together so the key works with and without the kitty keyboard protocol.
    * </summary>
    * <param name="snapshot">The bindings in effect.</param>
    * <param name="binding">The binding.</param>
    * <param name="diagnostics">Where to add the problems.</param>
    */
    private static void CheckChords(Snapshot snapshot, KeyBinding binding, List<KeymapDiagnostic> diagnostics)
    {
        foreach (KeyChord chord in binding.Keys.Chords.Distinct())
        {
            string? limit = KeyChordLimits.DescribeTerminalLimit(chord, out bool neverArrives);
            if (limit is not null && !(KeyChordLimits.SentInstead(chord) is { } instead && HasPartner(snapshot, binding, chord, instead)))
            {
                string message = neverArrives
                    ? $"{binding.Keys} ({binding.CommandId}) can never be pressed: {limit}"
                    : $"{binding.Keys} ({binding.CommandId}) may not work: {limit}";
                diagnostics.Add(new KeymapDiagnostic(neverArrives ? NotificationSeverity.Warning : NotificationSeverity.Information, message, binding.Layer, binding.Origin));
            }
        }
    }

    /**
    * <summary>
    * Whether a layer binds the same command, condition, and arguments to the same keys with
    * one chord replaced by another.
    * </summary>
    * <param name="snapshot">The bindings in effect.</param>
    * <param name="binding">The binding.</param>
    * <param name="chord">The chord to replace.</param>
    * <param name="instead">The chord in its place.</param>
    * <returns>True when there is such a binding.</returns>
    */
    private static bool HasPartner(Snapshot snapshot, KeyBinding binding, KeyChord chord, KeyChord instead)
    {
        KeySequence keys = new(binding.Keys.Chords.Select(each => each == chord ? instead : each));
        return snapshot.Active.Any(active => active.Binding is { } other
            && other.Layer == binding.Layer
            && other.Keys.Equals(keys)
            && other.CommandId == binding.CommandId
            && other.When == binding.When
            && other.Arguments.Count == binding.Arguments.Count
            && other.Arguments.Names.All(name => binding.Arguments.TryGetValue(name, out object? value) && other.Arguments.TryGetValue(name, out object? otherValue) && value.Equals(otherValue)));
    }

    /**
    * <summary>
    * Reports a binding that a later one in the same layer replaces: same keys, same condition.
    * </summary>
    * <param name="snapshot">The bindings in effect.</param>
    * <param name="index">The binding's index, highest priority first.</param>
    * <param name="diagnostics">Where to add the problem.</param>
    */
    private static void CheckDuplicate(Snapshot snapshot, int index, List<KeymapDiagnostic> diagnostics)
    {
        ActiveBinding active = snapshot.Active[index];
        for (int other = index - 1; other >= 0; other--)
        {
            ActiveBinding later = snapshot.Active[other];
            if (later.Binding.Layer != active.Binding.Layer)
            {
                break;
            }

            if (later.Binding.Keys == active.Binding.Keys && later.Binding.When == active.Binding.When)
            {
                string condition = active.Binding.When.Length == 0 ? string.Empty : $" with the same condition ({active.Binding.When})";
                diagnostics.Add(new KeymapDiagnostic(
                    NotificationSeverity.Warning,
                    $"{active.Binding.Keys} is bound twice in this layer{condition}: the later binding to {later.Binding.CommandId} replaces the one to {active.Binding.CommandId}.",
                    active.Binding.Layer,
                    active.Binding.Origin));
                return;
            }
        }
    }

    /**
    * <summary>
    * Reports keys that are bound and also begin a longer bound sequence, so they wait for the
    * next key. Reported once per keys, on the binding with the highest priority.
    * </summary>
    * <param name="snapshot">The bindings in effect.</param>
    * <param name="index">The binding's index, highest priority first.</param>
    * <param name="reported">Keys already reported.</param>
    * <param name="diagnostics">Where to add the note.</param>
    */
    private static void CheckPrefix(Snapshot snapshot, int index, HashSet<KeySequence> reported, List<KeymapDiagnostic> diagnostics)
    {
        KeyBinding binding = snapshot.Active[index].Binding;
        bool isHighest = !snapshot.Active.Take(index).Any(other => other.Binding.Keys == binding.Keys);
        if (!isHighest || reported.Contains(binding.Keys))
        {
            return;
        }

        KeyBinding? longer = snapshot.GetBindingsStartingWith(binding.Keys.Chords[0])
            .Select(other => other.Binding)
            .FirstOrDefault(other => other.Keys.Count > binding.Keys.Count && other.Keys.StartsWith(binding.Keys));
        if (longer is null)
        {
            return;
        }

        reported.Add(binding.Keys);
        diagnostics.Add(new KeymapDiagnostic(
            NotificationSeverity.Information,
            $"{binding.Keys} ({binding.CommandId}) waits for the next key, because {longer.Keys} ({longer.CommandId}) is also bound: it runs when the next key does not continue a sequence, or after the sequence timeout.",
            binding.Layer,
            binding.Origin));
    }

    /**
    * <summary>Logs a replaced layer.</summary>
    * <param name="layer">The layer.</param>
    * <param name="count">Its valid entries.</param>
    * <param name="ignored">Its entries that were ignored.</param>
    * <param name="active">The bindings now in effect, in all layers.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "Key bindings of the {Layer} layer set: {Count} read, {Ignored} ignored; {Active} bindings in effect")]
    private partial void LogLayerSet(KeymapLayer layer, int count, int ignored, int active);

    /**
    * <summary>
    * A binding in effect with its parsed condition.
    * </summary>
    * <param name="Binding">The binding.</param>
    * <param name="When">Its parsed condition.</param>
    */
    internal sealed record ActiveBinding(KeyBinding Binding, Condition When);

    /**
    * <summary>
    * A checked binding or removal, as written in its layer.
    * </summary>
    * <param name="Keys">The keys.</param>
    * <param name="CommandId">The command's id, without the "-" of a removal.</param>
    * <param name="IsRemoval">True for a removal.</param>
    * <param name="When">The condition.</param>
    * <param name="Arguments">The arguments.</param>
    * <param name="Layer">The layer.</param>
    * <param name="Origin">Where it was written.</param>
    */
    private sealed record Entry(KeySequence Keys, string CommandId, bool IsRemoval, Condition When, CommandArguments Arguments, KeymapLayer Layer, string? Origin);

    /**
    * <summary>
    * A layer's valid entries, in order, and the problems with the others.
    * </summary>
    * <param name="Entries">The valid entries.</param>
    * <param name="Problems">The ignored ones.</param>
    */
    private sealed record LayerContents(IReadOnlyList<Entry> Entries, IReadOnlyList<KeymapDiagnostic> Problems);

    /**
    * <summary>
    * The bindings in effect, worked out from all layers.
    * </summary>
    */
    private sealed class Snapshot
    {
        /**
        * <summary>
        * Creates a snapshot.
        * </summary>
        * <param name="active">The bindings in effect, highest priority first.</param>
        * <param name="problems">Ignored bindings and removals that removed nothing.</param>
        */
        private Snapshot(IReadOnlyList<ActiveBinding> active, IReadOnlyList<KeymapDiagnostic> problems)
        {
            Active = active;
            Bindings = [.. active.Select(binding => binding.Binding)];
            Problems = problems;
            ByFirstChord = active
                .GroupBy(binding => binding.Binding.Keys.Chords[0])
                .ToFrozenDictionary(group => group.Key, group => group.ToArray());
        }

        /** <summary>The snapshot without bindings.</summary> */
        public static Snapshot Empty { get; } = new([], []);

        /** <summary>The bindings in effect with their conditions, highest priority first.</summary> */
        public IReadOnlyList<ActiveBinding> Active { get; }

        /** <summary>The bindings in effect, highest priority first.</summary> */
        public IReadOnlyList<KeyBinding> Bindings { get; }

        /** <summary>Ignored bindings and removals that removed nothing, by layer.</summary> */
        public IReadOnlyList<KeymapDiagnostic> Problems { get; }

        /** <summary>The bindings in effect by their first chord, highest priority first.</summary> */
        public FrozenDictionary<KeyChord, ActiveBinding[]> ByFirstChord { get; }

        /**
        * <summary>
        * The bindings whose keys start with a chord, highest priority first.
        * </summary>
        * <param name="first">The chord.</param>
        * <returns>The bindings.</returns>
        */
        public ActiveBinding[] GetBindingsStartingWith(KeyChord first)
        {
            return ByFirstChord.TryGetValue(first, out ActiveBinding[]? bindings) ? bindings : [];
        }

        /**
        * <summary>
        * Works out the bindings in effect: layer by layer from the lowest, each binding added
        * and each removal applied to everything before it.
        * </summary>
        * <param name="layers">The layers that have been set.</param>
        * <returns>The snapshot.</returns>
        */
        public static Snapshot Build(IReadOnlyDictionary<KeymapLayer, LayerContents> layers)
        {
            List<ActiveBinding> accumulated = [];
            List<KeymapDiagnostic> problems = [];
            foreach (KeymapLayer layer in Enum.GetValues<KeymapLayer>())
            {
                if (!layers.TryGetValue(layer, out LayerContents? contents))
                {
                    continue;
                }

                problems.AddRange(contents.Problems);
                foreach (Entry entry in contents.Entries)
                {
                    if (!entry.IsRemoval)
                    {
                        KeyBinding binding = new(entry.Keys, entry.CommandId, entry.When.Text, entry.Arguments, entry.Layer, entry.Origin);
                        accumulated.Add(new ActiveBinding(binding, entry.When));
                        continue;
                    }

                    int removed = accumulated.RemoveAll(active => active.Binding.Keys == entry.Keys
                        && active.Binding.CommandId == entry.CommandId
                        && (entry.When.Text.Length == 0 || active.Binding.When == entry.When.Text));
                    if (removed == 0)
                    {
                        string condition = entry.When.Text.Length == 0 ? string.Empty : $" with the condition {entry.When.Text}";
                        problems.Add(new KeymapDiagnostic(
                            NotificationSeverity.Warning,
                            $"-{entry.CommandId} on {entry.Keys} removes nothing: no binding of {entry.Keys} to {entry.CommandId}{condition} comes before it.",
                            entry.Layer,
                            entry.Origin));
                    }
                }
            }

            accumulated.Reverse();
            return new Snapshot(accumulated, problems);
        }
    }
}
