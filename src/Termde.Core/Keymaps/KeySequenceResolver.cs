/**
* KeySequenceResolver.cs
* Author: Eric Hooks, 2026
* Purpose: Works out what key presses mean: which binding they complete, whether a sequence
* waits for its next key, and which keys are not bound, including what happens to a sequence
* that cannot continue.
*/

using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;

namespace Termde.Core.Keymaps;

/**
* <summary>
* Something a key press leads to.
* </summary>
*/
internal abstract record KeyAction
{
    /**
    * <summary>
    * Run a binding's command.
    * </summary>
    * <param name="Binding">The binding.</param>
    */
    public sealed record Run(KeyBinding Binding) : KeyAction;

    /**
    * <summary>
    * Keys that are not bound.
    * </summary>
    * <param name="Keys">The keys.</param>
    */
    public sealed record NotBound(KeySequence Keys) : KeyAction;
}

/**
* <summary>
* Resolves key presses against the keymap, keeping the sequence in progress. The rules are
* described on <see cref="IKeyInput"/>. Not thread-safe.
* </summary>
*/
internal sealed class KeySequenceResolver
{
    /** <summary>Ctrl, Alt, and Super: a sequence starting with one of them is dropped as a whole when it cannot continue.</summary> */
    private const KeyModifiers CommandModifiers = KeyModifiers.Ctrl | KeyModifiers.Alt | KeyModifiers.Super;

    /** <summary>The bindings.</summary> */
    private readonly Keymap _keymap;

    /** <summary>Whether a binding applies now: its condition holds and its command is enabled.</summary> */
    private readonly Func<Keymap.ActiveBinding, bool> _applies;

    /** <summary>The keys of the sequence in progress.</summary> */
    private readonly List<KeyChord> _pending = [];

    /** <summary>The sequence in progress as a sequence, built when first asked for.</summary> */
    private KeySequence? _pendingSequence = KeySequence.Empty;

    /**
    * <summary>
    * Creates a resolver.
    * </summary>
    * <param name="keymap">The bindings.</param>
    * <param name="applies">Whether a binding applies now.</param>
    */
    public KeySequenceResolver(Keymap keymap, Func<Keymap.ActiveBinding, bool> applies)
    {
        _keymap = keymap;
        _applies = applies;
    }

    /** <summary>The keys of the sequence in progress; empty when none.</summary> */
    public KeySequence Pending => _pendingSequence ??= new KeySequence(_pending);

    /**
    * <summary>
    * Handles a key press.
    * </summary>
    * <param name="chord">The key.</param>
    * <returns>What it leads to, in order; empty when it starts or continues a sequence. Each is found as it is asked for, so a key replayed after a command is resolved in the state the command left (findings/0052): perform each before asking for the next, and ask for them all.</returns>
    */
    public IEnumerable<KeyAction> Press(KeyChord chord)
    {
        return Feed(chord);
    }

    /**
    * <summary>
    * Ends the sequence in progress as if the next key could not continue it.
    * </summary>
    * <returns>What it leads to, in order, each found as it is asked for, as for <see cref="Press"/>.</returns>
    */
    public IEnumerable<KeyAction> End()
    {
        return _pending.Count > 0 ? EndSequence(TakePending(), null) : [];
    }

    /**
    * <summary>
    * Forgets the sequence in progress without running anything.
    * </summary>
    */
    public void Reset()
    {
        TakePending();
    }

    /**
    * <summary>
    * Adds a key to the sequence in progress and resolves the result.
    * </summary>
    * <param name="chord">The key.</param>
    * <returns>What it leads to, in order.</returns>
    */
    private IEnumerable<KeyAction> Feed(KeyChord chord)
    {
        KeySequence candidate = new([.. _pending, chord]);
        Keymap.ActiveBinding? exact = null;
        bool longer = false;
        foreach (Keymap.ActiveBinding binding in _keymap.GetBindingsStartingWith(candidate.Chords[0]))
        {
            KeySequence keys = binding.Binding.Keys;
            if (!keys.StartsWith(candidate))
            {
                continue;
            }

            // Conditions are only evaluated until both kinds of match are known
            bool isExact = keys.Count == candidate.Count;
            if ((isExact ? exact is not null : longer) || !_applies(binding))
            {
                continue;
            }

            if (isExact)
            {
                exact = binding;
            }
            else
            {
                longer = true;
            }

            if (exact is not null && longer)
            {
                break;
            }
        }

        if (longer)
        {
            _pending.Add(chord);
            _pendingSequence = null;
        }
        else if (exact is not null)
        {
            TakePending();
            yield return new KeyAction.Run(exact.Binding);
        }
        else if (_pending.Count == 0)
        {
            yield return new KeyAction.NotBound(candidate);
        }
        else
        {
            foreach (KeyAction action in EndSequence(TakePending(), chord))
            {
                yield return action;
            }
        }
    }

    /**
    * <summary>
    * Ends a sequence that cannot continue: runs its longest bound beginning and handles the
    * keys after it again; without one, drops a sequence that started with Ctrl, Alt, or
    * Super as a whole, or reports its first key and handles the rest again.
    * </summary>
    * <param name="keys">The sequence.</param>
    * <param name="next">The key that could not continue it, or null after the timeout.</param>
    * <returns>What it leads to, in order.</returns>
    */
    private IEnumerable<KeyAction> EndSequence(KeyChord[] keys, KeyChord? next)
    {
        for (int length = keys.Length; length >= 1; length--)
        {
            KeyBinding? bound = FindExact(new KeySequence(keys[..length]));
            if (bound is not null)
            {
                yield return new KeyAction.Run(bound);
                foreach (KeyAction action in Replay(keys[length..], next))
                {
                    yield return action;
                }

                yield break;
            }
        }

        if ((keys[0].Modifiers & CommandModifiers) != 0)
        {
            KeySequence dropped = next is { } last ? new KeySequence([.. keys, last]) : new KeySequence(keys);
            yield return new KeyAction.NotBound(dropped);
            yield break;
        }

        yield return new KeyAction.NotBound(new KeySequence([keys[0]]));
        foreach (KeyAction action in Replay(keys[1..], next))
        {
            yield return action;
        }
    }

    /**
    * <summary>
    * Handles keys again, from an empty sequence.
    * </summary>
    * <param name="keys">The keys left over from an ended sequence.</param>
    * <param name="next">The key that ended it, or null.</param>
    * <returns>What they lead to, in order.</returns>
    */
    private IEnumerable<KeyAction> Replay(KeyChord[] keys, KeyChord? next)
    {
        return (next is { } last ? keys.Append(last) : keys).SelectMany(Feed);
    }

    /**
    * <summary>
    * Finds the binding with exactly these keys that applies now and has the highest priority.
    * </summary>
    * <param name="keys">The keys.</param>
    * <returns>The binding, or null.</returns>
    */
    private KeyBinding? FindExact(KeySequence keys)
    {
        return _keymap.GetBindingsStartingWith(keys.Chords[0])
            .FirstOrDefault(binding => binding.Binding.Keys == keys && _applies(binding))?
            .Binding;
    }

    /**
    * <summary>
    * Empties the sequence in progress.
    * </summary>
    * <returns>Its keys.</returns>
    */
    private KeyChord[] TakePending()
    {
        KeyChord[] keys = [.. _pending];
        _pending.Clear();
        _pendingSequence = KeySequence.Empty;
        return keys;
    }
}
