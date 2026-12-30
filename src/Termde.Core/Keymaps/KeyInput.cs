/**
* KeyInput.cs
* Author: Eric Hooks, 2026
* Purpose: Turns the key presses a frontend hands over into commands: resolves them against the
* key bindings, runs the commands they complete, and reports sequences in progress and keys
* without a binding on the event bus.
*/

using Microsoft.Extensions.Logging;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Runs the commands that key presses complete. A binding applies when its condition holds
* and its command is enabled, so a binding to a command that is missing or disabled lets a
* lower binding with the same keys run. Not thread-safe: used on the frontend's loop thread.
* </summary>
*/
public sealed partial class KeyInput : IKeyInput
{
    /** <summary>Runs commands.</summary> */
    private readonly ICommandDispatcher _commands;

    /** <summary>Reports sequences in progress and keys without a binding.</summary> */
    private readonly IEventBus _events;

    /** <summary>Writes diagnostics to the log file.</summary> */
    private readonly ILogger<KeyInput> _logger;

    /** <summary>Resolves presses against the keymap.</summary> */
    private readonly KeySequenceResolver _resolver;

    /** <summary>Hands over the keys in their turn, those of macros too.</summary> */
    private readonly KeyPlayer? _player;

    /** <summary>Holds the sequence timeout.</summary> */
    private readonly ISettings _settings;

    /**
    * <summary>
    * Creates the key input.
    * </summary>
    * <param name="keymap">The bindings.</param>
    * <param name="commands">Runs commands and tells whether they are enabled.</param>
    * <param name="context">The context keys that binding conditions read.</param>
    * <param name="events">The event bus.</param>
    * <param name="settings">Holds the sequence timeout (<see cref="KeymapSettings.SequenceTimeout"/>).</param>
    * <param name="logger">The log.</param>
    * <param name="player">Hands over the keys in their turn, those of macros too; null to handle each as it is pressed.</param>
    */
    public KeyInput(Keymap keymap, ICommandDispatcher commands, IContextKeys context, IEventBus events, ISettings settings, ILogger<KeyInput> logger, KeyPlayer? player = null)
    {
        _commands = commands;
        _events = events;
        _settings = settings;
        _logger = logger;
        _resolver = new KeySequenceResolver(keymap, binding => binding.When.Evaluate(context) && commands.IsEnabled(binding.Binding.CommandId));
        _player = player;
        _player?.Connect(Handle, () => _resolver.Pending.Count > 0);
    }

    /** <inheritdoc/> */
    public KeySequence Pending => _resolver.Pending;

    /**
    * <summary>
    * How long a sequence in progress waits for its next key: the setting
    * keys.sequence-timeout (one second unless configured), or null when it is 0, to wait
    * until the next key.
    * </summary>
    */
    public TimeSpan? SequenceTimeout
    {
        get
        {
            long milliseconds = _settings.GetValue(KeymapSettings.SequenceTimeout);
            return milliseconds > 0 ? TimeSpan.FromMilliseconds(milliseconds) : null;
        }
    }

    /** <inheritdoc/> */
    public void Press(KeyChord chord)
    {
        if (_player is null)
        {
            Handle(chord);
            return;
        }

        _player.Type(chord);
    }

    /**
    * <summary>
    * Handles a key whose turn it is, typed or played.
    * </summary>
    * <param name="chord">The key.</param>
    */
    private void Handle(KeyChord chord)
    {
        KeySequence before = _resolver.Pending;
        Perform(_resolver.Press(chord), before);
    }

    /** <inheritdoc/> */
    public void EndPending()
    {
        KeySequence before = _resolver.Pending;
        if (before.Count > 0)
        {
            LogSequenceTimedOut(before);
            Perform(_resolver.End(), before);
        }
    }

    /**
    * <summary>
    * Starts the commands in order, reports keys without a binding, and announces a change of
    * the sequence in progress.
    * </summary>
    * <param name="actions">What the keys lead to, each found once the one before it was performed.</param>
    * <param name="before">The sequence in progress before the keys.</param>
    */
    private void Perform(IEnumerable<KeyAction> actions, KeySequence before)
    {
        foreach (KeyAction action in actions)
        {
            switch (action)
            {
                case KeyAction.Run run:
                    LogRunning(run.Binding.Keys, run.Binding.CommandId, run.Binding.Layer);

                    // The dispatcher never throws, and reports failures itself
                    _ = _commands.ExecuteAsync(run.Binding.CommandId, run.Binding.Arguments, CommandSource.KeyBinding);
                    break;

                case KeyAction.NotBound notBound:
                    LogNotBound(notBound.Keys);
                    _events.Publish(new KeysNotBound(notBound.Keys));
                    break;

                default:
                    break;
            }
        }

        KeySequence after = _resolver.Pending;
        if (after != before)
        {
            if (after.Count > 0)
            {
                LogWaiting(after);
            }

            _events.Publish(new PendingKeysChanged(after));
        }
    }

    /**
    * <summary>Logs a binding about to run.</summary>
    * <param name="keys">Its keys.</param>
    * <param name="commandId">Its command.</param>
    * <param name="layer">Its layer.</param>
    */
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Keys} runs {CommandId} ({Layer} binding)")]
    private partial void LogRunning(KeySequence keys, string commandId, KeymapLayer layer);

    /**
    * <summary>Logs keys without a binding; at trace level, because typed text arrives this way.</summary>
    * <param name="keys">The keys.</param>
    */
    [LoggerMessage(Level = LogLevel.Trace, Message = "{Keys} is not bound")]
    private partial void LogNotBound(KeySequence keys);

    /**
    * <summary>Logs a sequence waiting for its next key.</summary>
    * <param name="keys">The keys so far.</param>
    */
    [LoggerMessage(Level = LogLevel.Trace, Message = "{Keys} waits for the next key")]
    private partial void LogWaiting(KeySequence keys);

    /**
    * <summary>Logs a sequence that timed out.</summary>
    * <param name="keys">The keys so far.</param>
    */
    [LoggerMessage(Level = LogLevel.Trace, Message = "{Keys} timed out waiting for the next key")]
    private partial void LogSequenceTimedOut(KeySequence keys);
}
