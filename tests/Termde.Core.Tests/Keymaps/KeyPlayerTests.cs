/**
* KeyPlayerTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the order keys are handled in: those played before those typed, one set
* inside another, stopped by a failure or Ctrl+C, waiting for something slow, and recorded.
*/

using Termde.Core.Keymaps;
using Termde.Sdk.Keys;

namespace Termde.Core.Tests.Keymaps;

/**
* <summary>
* Tests for <see cref="KeyPlayer"/>.
* </summary>
*/
public sealed class KeyPlayerTests
{
    /** <summary>The loop the player goes on in.</summary> */
    private readonly TestEditorLoop _loop = new();

    /** <summary>The keys handled, in order.</summary> */
    private readonly List<string> _handled = [];

    /** <summary>What a key does, besides being handled.</summary> */
    private readonly Dictionary<string, Action> _does = [];

    /** <summary>The player under test.</summary> */
    private readonly KeyPlayer _player;

    /** <summary>Whether a sequence of keys is in progress.</summary> */
    private bool _isInSequence;

    /** <summary>Creates the player, connected to the lists above.</summary> */
    public KeyPlayerTests()
    {
        _player = new KeyPlayer(_loop);
        _player.Connect(
            chord =>
            {
                _handled.Add(chord.ToString());
                _does.GetValueOrDefault(chord.ToString())?.Invoke();
            },
            () => _isInSequence);
    }

    /** <summary>Keys played inside others come before the rest of those, as often as asked.</summary> */
    [Fact]
    public void PlaysNestedKeysInPlace()
    {
        _does["p"] = () => _player.Play(Keys("ab"), 2);
        _does["q"] = () => _player.Play(Keys("xpy"), 1);

        Type("qz");

        Assert.Equal("qxpababyz", string.Concat(_handled));
        Assert.False(_player.IsPlaying);
    }

    /** <summary>Stopping drops everything played, however deep, and says so once; keys typed later are handled.</summary> */
    [Fact]
    public void StopDropsAllThatIsPlayed()
    {
        int ended = 0;
        _player.Ended += (_, _) => ended++;
        _does["f"] = _player.Stop;
        _does["p"] = () => _player.Play(Keys("afb"), 5);
        _does["q"] = () => _player.Play(Keys("pc"), 5);

        Type("qz");

        Assert.Equal("qpafz", string.Concat(_handled));
        Assert.Equal(1, ended);
    }

    /** <summary>Keys that play themselves as their last go on until Ctrl+C, which is handled after them, so it ends a command they were in; other work has its turn meanwhile.</summary> */
    [Fact]
    public void CtrlCEndsAnEndlessMacro()
    {
        _does["p"] = () => Assert.True(_player.Play(Keys("ap"), 1));
        _loop.Post(EndOnceDeep);

        Type("p");

        Assert.False(_player.IsPlaying);
        Assert.Equal("ctrl+c", _handled[^1]);
        Assert.True(_handled.Count > KeyPlayer.MostNested);
        Type("z");
        Assert.Equal("z", _handled[^1]);

        void EndOnceDeep()
        {
            // How many keys a turn plays depends on the machine
            if (_handled.Count > KeyPlayer.MostNested)
            {
                _player.Type(KeyChord.Parse("ctrl+c"));
            }
            else
            {
                _loop.Post(EndOnceDeep);
            }
        }
    }

    /** <summary>Without keys being played, Ctrl+C is a key like any other.</summary> */
    [Fact]
    public void CtrlCIsAKeyOtherwise()
    {
        _loop.Run(() => _player.Type(KeyChord.Parse("ctrl+c")));

        Assert.Equal(["ctrl+c"], _handled);
    }

    /** <summary>Keys that play themselves before their end are refused at a depth, rather than filling the memory.</summary> */
    [Fact]
    public void NestingHasALimit()
    {
        bool refused = false;
        _does["p"] = () =>
        {
            if (!_player.Play(Keys("pa"), 1))
            {
                refused = true;
                _player.Stop();
            }
        };

        Type("p");

        Assert.True(refused);
        Assert.False(_player.IsPlaying);
    }

    /** <summary>Keys wait while something is fetched, the played before the typed, and go on when it is done, even when it failed.</summary> */
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeysWaitForWhatIsHeld(bool fails)
    {
        TaskCompletionSource source = new();
        _does["h"] = () => _player.HoldUntil(source.Task);
        _does["p"] = () => _player.Play(Keys("ahb"), 1);

        Type("pyz");

        Assert.Equal("pah", string.Concat(_handled));
        if (fails)
        {
            source.SetException(new IOException("No."));
        }
        else
        {
            source.SetResult();
        }

        _loop.Until(() => _handled.Count == 6);
        Assert.Equal("pahbyz", string.Concat(_handled));
    }

    /** <summary>Only typed keys are recorded, without those of the command that ends the recording, however many it has.</summary> */
    [Fact]
    public void RecordsWhatIsTyped()
    {
        IReadOnlyList<KeyChord> recorded = [];
        _does["r"] = _player.StartRecording;
        _does["p"] = () => _player.Play(Keys("ab"), 1);
        _does["g"] = () => _isInSequence = true;
        _does["q"] = () =>
        {
            _isInSequence = false;
            recorded = _player.StopRecording(byKey: true);
        };

        Type("rxpgq");

        Assert.Equal(Keys("xp"), recorded);
        Assert.False(_player.IsRecording);
    }

    /**
    * <summary>
    * Reads keys.
    * </summary>
    * <param name="keys">The keys, a character each.</param>
    * <returns>The keys.</returns>
    */
    private static List<KeyChord> Keys(string keys)
    {
        return [.. keys.Select(key => KeyChord.Parse(key.ToString()))];
    }

    /**
    * <summary>
    * Types keys, and runs the loop until it has nothing to do.
    * </summary>
    * <param name="keys">The keys, a character each.</param>
    */
    private void Type(string keys)
    {
        _loop.Run(() =>
        {
            foreach (KeyChord key in Keys(keys))
            {
                _player.Type(key);
            }
        });
    }
}
