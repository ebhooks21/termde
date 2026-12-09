/**
* KeymapTestKit.cs
* Author: Eric Hooks, 2026
* Purpose: The real keymap and key input on top of the command test kit, with commands that
* record their runs, for the keymap tests.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Configuration;
using Termde.Core.Keymaps;
using Termde.Core.Tests.Commands;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;

namespace Termde.Core.Tests.Keymaps;

/**
* <summary>
* A keymap and key input wired to real command services.
* </summary>
*/
internal sealed class KeymapTestKit : IDisposable
{
    /** <summary>The event subscriptions to dispose.</summary> */
    private readonly List<IDisposable> _subscriptions = [];

    /**
    * <summary>
    * Creates the services and registers a recording command for each id given.
    * </summary>
    * <param name="commandIds">The commands to register.</param>
    */
    public KeymapTestKit(params string[] commandIds)
    {
        Keymap = new Keymap(Commands.Registry, Commands.Events, NullLogger<Keymap>.Instance);
        Input = new KeyInput(Keymap, Commands.Dispatcher, Commands.Context, Commands.Events, Settings, NullLogger<KeyInput>.Instance);
        foreach (string id in commandIds)
        {
            AddCommand(id);
        }

        _subscriptions.Add(Commands.Events.Subscribe<KeysNotBound>(notBound => Log.Add($"not bound: {notBound.Keys}")));
        _subscriptions.Add(Commands.Events.Subscribe<PendingKeysChanged>(changed => PendingChanges.Add(changed.Pending.ToString())));
        _subscriptions.Add(Commands.Events.Subscribe<KeymapChanged>(changed => LayersChanged.Add(changed.Layer)));
    }

    /** <summary>The command services.</summary> */
    public CommandTestKit Commands { get; } = new();

    /** <summary>The settings, with nothing registered or set until a test does.</summary> */
    public Settings Settings { get; } = new();

    /** <summary>The keymap.</summary> */
    public Keymap Keymap { get; }

    /** <summary>The key input.</summary> */
    public KeyInput Input { get; }

    /** <summary>What happened, in order: "run: id" (with the arguments, if any) and "not bound: keys".</summary> */
    public List<string> Log { get; } = [];

    /** <summary>Each sequence in progress announced, as text (empty when it ended).</summary> */
    public List<string> PendingChanges { get; } = [];

    /** <summary>The layers announced as changed.</summary> */
    public List<KeymapLayer> LayersChanged { get; } = [];

    /**
    * <summary>
    * Registers a command that records its runs in <see cref="Log"/>.
    * </summary>
    * <param name="id">The id.</param>
    * <param name="enablement">Its enablement condition.</param>
    * <param name="parameters">Its parameters.</param>
    * <returns>The registration.</returns>
    */
    public IDisposable AddCommand(string id, string? enablement = null, params CommandParameter[] parameters)
    {
        return Commands.Registry.Register(CommandTestKit.Command(
            id,
            CommandDefinition.Run(invocation =>
            {
                string arguments = string.Join(", ", invocation.Arguments.Names.Order(StringComparer.Ordinal).Select(name => $"{name}={(invocation.Arguments.TryGetValue(name, out object? value) ? value : null)}"));
                Log.Add(arguments.Length == 0 ? $"run: {id}" : $"run: {id} ({arguments})");
            }),
            enablement,
            parameters));
    }

    /**
    * <summary>
    * Sets a layer from (keys, command) pairs.
    * </summary>
    * <param name="layer">The layer.</param>
    * <param name="bindings">The bindings.</param>
    */
    public void Bind(KeymapLayer layer, params (string Keys, string Command)[] bindings)
    {
        Keymap.SetLayer(layer, bindings.Select(binding => new KeyBindingDefinition { Keys = binding.Keys, Command = binding.Command }));
    }

    /**
    * <summary>
    * Presses keys, each chord of the text in turn.
    * </summary>
    * <param name="keys">The keys, as a sequence, such as "ctrl+k ctrl+s".</param>
    */
    public void Press(string keys)
    {
        foreach (KeyChord chord in KeySequence.Parse(keys).Chords)
        {
            Input.Press(chord);
        }
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        Commands.Dispose();
    }
}
