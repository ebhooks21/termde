/**
* IKeyInput.cs
* Author: Eric Hooks, 2026
* Purpose: Declares how a frontend hands key presses to the core, which finds the key binding
* they complete and runs its command, and the events that report sequences in progress and
* keys without a binding.
*/

using Termde.Sdk.Keys;

namespace Termde.Sdk.Keymaps;

/**
* <summary>
* Turns key presses into commands through the key bindings. A press either completes a
* binding, whose command runs; starts or continues a sequence, which waits for the next key;
* or matches nothing, which is reported with <see cref="KeysNotBound"/>.
* <para>
* When a sequence cannot continue, its longest beginning that is bound runs and the keys
* after it are handled again, as in Vim (with "g" and "g g" bound, "g j" runs "g", then "j").
* If no beginning is bound, a sequence that started with Ctrl, Alt, or Super is dropped
* along with the key that ended it, as a whole (as in VS Code: "ctrl+k x" is reported once);
* one that started with another key reports that key and handles the rest again (with Vim's
* insert-mode "j k" bound, "j x" reports "j", then "x", so both can be typed).
* </para>
* <para>
* Not thread-safe: call it on the frontend's loop thread, where commands run.
* </para>
* </summary>
*/
public interface IKeyInput
{
    /**
    * <summary>
    * The keys of the sequence in progress, waiting for the next key; empty when none.
    * </summary>
    */
    KeySequence Pending { get; }

    /**
    * <summary>
    * How long a sequence in progress waits for its next key before
    * <see cref="EndPending"/> should be called; null to wait until the next key.
    * </summary>
    */
    TimeSpan? SequenceTimeout { get; }

    /**
    * <summary>
    * Handles a key press: runs the commands it completes and reports keys that are not bound.
    * Commands start in order; this does not wait for asynchronous ones to finish.
    * </summary>
    * <param name="chord">The key pressed.</param>
    */
    void Press(KeyChord chord);

    /**
    * <summary>
    * Ends the sequence in progress, because <see cref="SequenceTimeout"/> passed without a
    * key: as if the next key could not continue it. Does nothing when no sequence is in
    * progress.
    * </summary>
    */
    void EndPending();
}

/**
* <summary>
* Published when the sequence in progress changes: a key started or continued it, or it
* ended. A status bar shows it; a frontend schedules <see cref="IKeyInput.EndPending"/>.
* </summary>
* <param name="Pending">The keys so far; empty when no sequence is in progress.</param>
*/
public sealed record PendingKeysChanged(KeySequence Pending);

/**
* <summary>
* Published for keys that are not bound to a command. One key that types text
* (<see cref="Termde.Sdk.Keys.KeyChord.Text"/>) is inserted where the user is typing: an open
* dialog's text field, or the editor; a longer sequence was dropped as a whole. Published
* on the editor's loop thread as the key is pressed, so a handler that inserts the text at
* once keeps it in order with the commands the keys before and after it run; one that posts
* to the loop instead would insert it after the rest of the keys read with it.
* </summary>
* <param name="Keys">The keys.</param>
*/
public sealed record KeysNotBound(KeySequence Keys);
