/**
* KeyPlayer.cs
* Author: Eric Hooks, 2026
* Purpose: Records the keys the user types, and plays keys as if typed, for macros. Keys typed
* while others are played wait their turn, except the one that stops the playing, and keys
* can be made to wait until something a command started is done, such as reading the
* clipboard.
*/

using System.Diagnostics;
using Termde.Sdk.Keys;
using Termde.Sdk.Threading;

namespace Termde.Core.Keymaps;

/**
* <summary>
* The keys on their way to <see cref="KeyInput"/>: those typed, and those played. Not
* thread-safe: used on the editor's loop.
* </summary>
* <param name="loop">Goes on playing after other work had its turn, so a long macro neither blocks the screen nor the key that stops it.</param>
*/
public sealed class KeyPlayer(IEditorLoop loop)
{
    /** <summary>How deep keys may play others before they are taken for a macro that never ends.</summary> */
    public const int MostNested = 1000;

    /** <summary>How long keys are played before other work has its turn.</summary> */
    private static readonly TimeSpan Turn = TimeSpan.FromMilliseconds(20);

    /** <summary>The key that stops the playing.</summary> */
    private static readonly KeyChord Interrupt = KeyChord.Parse("ctrl+c");

    /** <summary>What is played, the innermost last.</summary> */
    private readonly List<Playing> _playing = [];

    /** <summary>The keys typed that wait their turn.</summary> */
    private readonly Queue<KeyChord> _typed = [];

    /** <summary>The keys recorded; null while none are.</summary> */
    private List<KeyChord>? _recorded;

    /** <summary>How many keys were recorded when the command being typed began.</summary> */
    private int _commandStart;

    /** <summary>Handles a key.</summary> */
    private Action<KeyChord>? _press;

    /** <summary>Whether a sequence of keys is in progress.</summary> */
    private Func<bool>? _isInSequence;

    /** <summary>Whether keys are being handled, or will be when other work had its turn.</summary> */
    private bool _isPumping;

    /** <summary>How many things the keys wait for.</summary> */
    private int _holds;

    /** <summary>Raised when what was played is done, or was stopped.</summary> */
    public event EventHandler? Ended;

    /** <summary>Whether keys are played.</summary> */
    public bool IsPlaying { get; private set; }

    /** <summary>Whether the keys typed are recorded.</summary> */
    public bool IsRecording => _recorded is not null;

    /**
    * <summary>
    * Says what handles the keys.
    * </summary>
    * <param name="press">Handles a key.</param>
    * <param name="isInSequence">Whether a sequence of keys is in progress.</param>
    */
    public void Connect(Action<KeyChord> press, Func<bool> isInSequence)
    {
        _press = press;
        _isInSequence = isInSequence;
    }

    /**
    * <summary>
    * Takes a key the user typed: handled now, or after those that are played, which Ctrl+C
    * stops, with the keys that wait.
    * </summary>
    * <param name="chord">The key.</param>
    */
    public void Type(KeyChord chord)
    {
        if (IsPlaying && chord == Interrupt)
        {
            // Handled as a key too, which drops a command the playing stopped in the middle of
            _typed.Clear();
            Stop();
        }

        _typed.Enqueue(chord);
        if (!_isPumping && _holds == 0)
        {
            Pump();
        }
    }

    /**
    * <summary>
    * Plays keys, before any that wait. Called while a key is handled, or on its own.
    * </summary>
    * <param name="keys">The keys.</param>
    * <param name="times">How often.</param>
    * <returns>False when they are nested too deep, and nothing is played.</returns>
    */
    public bool Play(IReadOnlyList<KeyChord> keys, int times)
    {
        ArgumentNullException.ThrowIfNull(keys);

        // A macro that ends by playing itself goes on in its own place, however often
        DropFinished();
        if (_playing.Count >= MostNested)
        {
            return false;
        }

        if (keys.Count == 0 || times < 1)
        {
            return true;
        }

        IsPlaying = true;
        _playing.Add(new Playing(keys, times));
        if (!_isPumping && _holds == 0)
        {
            Pump();
        }

        return true;
    }

    /**
    * <summary>
    * Stops what is played, as when a command in it failed. Keys the user typed meanwhile are
    * still handled.
    * </summary>
    */
    public void Stop()
    {
        _playing.Clear();
        if (!_isPumping)
        {
            End();
        }
    }

    /**
    * <summary>
    * Makes the keys wait until something is done.
    * </summary>
    * <param name="task">What to wait for; how it ends does not matter.</param>
    */
    public void HoldUntil(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.IsCompleted)
        {
            return;
        }

        _holds++;
        task.ContinueWith(
            _ => loop.Post(() =>
            {
                _holds--;
                if (!_isPumping && _holds == 0)
                {
                    Pump();
                }
            }),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    /**
    * <summary>
    * Starts recording the keys typed after the one being handled.
    * </summary>
    */
    public void StartRecording()
    {
        _recorded = [];
        _commandStart = 0;
    }

    /**
    * <summary>
    * Ends the recording.
    * </summary>
    * <param name="byKey">Whether the command being typed ends it, whose keys are left out.</param>
    * <returns>The keys typed.</returns>
    */
    public IReadOnlyList<KeyChord> StopRecording(bool byKey)
    {
        List<KeyChord> recorded = _recorded ?? [];
        _recorded = null;
        return byKey ? recorded[..Math.Min(_commandStart, recorded.Count)] : recorded;
    }

    /**
    * <summary>
    * Handles the keys that are played and typed, until there are none, one makes the others
    * wait, or other work should have its turn.
    * </summary>
    */
    private void Pump()
    {
        _isPumping = true;
        long start = Stopwatch.GetTimestamp();
        try
        {
            while (_holds == 0)
            {
                DropFinished();
                if (_playing.Count > 0)
                {
                    if (Stopwatch.GetElapsedTime(start) > Turn)
                    {
                        loop.Post(Pump);
                        return;
                    }

                    _press?.Invoke(_playing[^1].Next());
                    continue;
                }

                End();
                if (!_typed.TryDequeue(out KeyChord chord))
                {
                    break;
                }

                if (_recorded is not null)
                {
                    _commandStart = _isInSequence?.Invoke() is true ? _commandStart : _recorded.Count;
                    _recorded.Add(chord);
                }

                _press?.Invoke(chord);
            }
        }
        catch
        {
            _isPumping = false;
            throw;
        }

        _isPumping = false;
    }

    /**
    * <summary>
    * Says that the playing ended, if keys were played.
    * </summary>
    */
    private void End()
    {
        if (IsPlaying)
        {
            IsPlaying = false;
            Ended?.Invoke(this, EventArgs.Empty);
        }
    }

    /**
    * <summary>
    * Forgets what was played to its end.
    * </summary>
    */
    private void DropFinished()
    {
        while (_playing is [.., { IsFinished: true }])
        {
            _playing.RemoveAt(_playing.Count - 1);
        }
    }

    /**
    * <summary>
    * Keys being played.
    * </summary>
    * <param name="keys">The keys, at least one.</param>
    * <param name="times">How often to play them.</param>
    */
    private sealed class Playing(IReadOnlyList<KeyChord> keys, int times)
    {
        /** <summary>The next key's index.</summary> */
        private int _index;

        /** <summary>How often they are still to be played, this time included.</summary> */
        private int _left = times;

        /** <summary>Whether they were played as often as asked.</summary> */
        public bool IsFinished => _left == 0;

        /**
        * <summary>
        * Takes the next key.
        * </summary>
        * <returns>The key.</returns>
        */
        public KeyChord Next()
        {
            KeyChord key = keys[_index++];
            if (_index == keys.Count)
            {
                _index = 0;
                _left--;
            }

            return key;
        }
    }
}
