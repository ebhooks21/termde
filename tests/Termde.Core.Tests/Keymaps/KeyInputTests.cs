/**
* KeyInputTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for turning key presses into commands: single chords, sequences, sequences
* that cannot continue, the timeout, conditions, priorities, and the events reported.
*/

using Termde.Core.Keymaps;
using Termde.Core.Tests.Commands;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;

namespace Termde.Core.Tests.Keymaps;

/**
* <summary>
* Tests for <see cref="KeyInput"/>.
* </summary>
*/
public sealed class KeyInputTests : IDisposable
{
    /** <summary>The services under test.</summary> */
    private readonly KeymapTestKit _kit = new("app.quit", "file.save", "file.saveAll", "test.g", "test.gg", "test.j", "test.escape", "test.ab", "test.abcd");

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /**
    * <summary>
    * A bound chord runs its command at once, as a key binding, with the binding's arguments.
    * </summary>
    */
    [Fact]
    public void ABoundChordRunsItsCommand()
    {
        _kit.AddCommand("editor.goToLine", null, new CommandParameter("line", CommandParameterKind.WholeNumber, "the line"));
        _kit.Keymap.SetLayer(KeymapLayer.Default,
        [
            new KeyBindingDefinition { Keys = "ctrl+q", Command = "app.quit" },
            new KeyBindingDefinition { Keys = "ctrl+g", Command = "editor.goToLine", Arguments = CommandArguments.Empty.With("line", "42") },
        ]);

        _kit.Press("ctrl+q ctrl+g");

        Assert.Equal(["run: app.quit", "run: editor.goToLine (line=42)"], _kit.Log);
        Assert.All(_kit.Commands.Executed, executed => Assert.Equal(CommandSource.KeyBinding, executed.Source));
        Assert.Empty(_kit.PendingChanges);
        Assert.Equal(KeySequence.Empty, _kit.Input.Pending);
    }

    /**
    * <summary>
    * A chord without a binding is reported, so the editor can type it.
    * </summary>
    */
    [Fact]
    public void AnUnboundChordIsReported()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+q", "app.quit"));

        _kit.Press("x ctrl+e");

        Assert.Equal(["not bound: x", "not bound: ctrl+e"], _kit.Log);
    }

    /**
    * <summary>
    * A key replayed after a command is resolved in the state the command left: with a mapping
    * that waits for a second key, a command that leaves a mode takes its bindings with it
    * (findings/0052).
    * </summary>
    */
    [Fact]
    public void AReplayedKeyIsResolvedAfterTheCommandBeforeIt()
    {
        _kit.Commands.Context.SetValue("mode", "command");
        using IDisposable insert = _kit.Commands.Registry.Register(CommandTestKit.Command("test.insert", CommandDefinition.Run(_ => _kit.Commands.Context.SetValue("mode", "insert"))));
        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "i", Command = "test.insert", When = "mode == command" },
            new KeyBindingDefinition { Keys = "i j", Command = "test.j", When = "mode == command" },
            new KeyBindingDefinition { Keys = "g", Command = "test.g", When = "mode == command" },
        ]);

        _kit.Press("i g");

        Assert.Equal(["not bound: g"], _kit.Log);
    }

    /**
    * <summary>
    * A sequence waits for its next key, announcing the keys so far, then runs.
    * </summary>
    */
    [Fact]
    public void ASequenceWaitsThenRuns()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+k ctrl+s", "file.saveAll"), ("ctrl+s", "file.save"));

        _kit.Press("ctrl+k");
        Assert.Empty(_kit.Log);
        Assert.Equal("ctrl+k", _kit.Input.Pending.ToString());

        _kit.Press("ctrl+s");
        Assert.Equal(["run: file.saveAll"], _kit.Log);
        Assert.Equal(["ctrl+k", string.Empty], _kit.PendingChanges);
        Assert.Equal(0, _kit.Input.Pending.Count);
    }

    /**
    * <summary>
    * A sequence that starts with Ctrl and cannot continue is dropped as a whole, with the key
    * that ended it, as in VS Code.
    * </summary>
    */
    [Fact]
    public void ACtrlSequenceThatCannotContinueIsDroppedAsAWhole()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+k ctrl+s", "file.saveAll"));

        _kit.Press("ctrl+k x y");

        Assert.Equal(["not bound: ctrl+k x", "not bound: y"], _kit.Log);
        Assert.Equal(["ctrl+k", string.Empty], _kit.PendingChanges);
    }

    /**
    * <summary>
    * A sequence that starts with a plain key and cannot continue reports its first key and
    * handles the rest again, so Vim's insert-mode "j k" still lets "j x" be typed, and "j j k"
    * types one "j" and runs the binding.
    * </summary>
    */
    [Fact]
    public void APlainSequenceThatCannotContinueReplaysItsKeys()
    {
        _kit.Bind(KeymapLayer.Default, ("j k", "test.escape"));

        _kit.Press("j x");
        Assert.Equal(["not bound: j", "not bound: x"], _kit.Log);

        _kit.Log.Clear();
        _kit.Press("j j k");
        Assert.Equal(["not bound: j", "run: test.escape"], _kit.Log);
    }

    /**
    * <summary>
    * Keys bound alone and as the start of a longer sequence wait; when the next key does not
    * continue the sequence, the shorter binding runs and the key is handled on its own.
    * </summary>
    */
    [Fact]
    public void AShorterBindingRunsWhenTheSequenceCannotContinue()
    {
        _kit.Bind(KeymapLayer.Default, ("g", "test.g"), ("g g", "test.gg"), ("j", "test.j"));

        _kit.Press("g g");
        Assert.Equal(["run: test.gg"], _kit.Log);

        _kit.Log.Clear();
        _kit.Press("g j");
        Assert.Equal(["run: test.g", "run: test.j"], _kit.Log);

        _kit.Log.Clear();
        _kit.Press("g x");
        Assert.Equal(["run: test.g", "not bound: x"], _kit.Log);
    }

    /**
    * <summary>
    * The longest bound beginning of a broken sequence runs, and the keys after it are handled
    * again.
    * </summary>
    */
    [Fact]
    public void TheLongestBoundBeginningRuns()
    {
        _kit.Bind(KeymapLayer.Default, ("a b", "test.ab"), ("a b c d", "test.abcd"));

        _kit.Press("a b c x");

        Assert.Equal(["run: test.ab", "not bound: c", "not bound: x"], _kit.Log);
        Assert.Equal(0, _kit.Input.Pending.Count);
    }

    /**
    * <summary>
    * Ending a sequence after the timeout runs its bound beginning, or drops or reports its
    * keys, as if a key had not continued it; with nothing waiting it does nothing.
    * </summary>
    */
    [Fact]
    public void EndingAPendingSequenceResolvesIt()
    {
        _kit.Bind(KeymapLayer.Default, ("g", "test.g"), ("g g", "test.gg"), ("ctrl+k ctrl+s", "file.saveAll"), ("j k", "test.escape"));

        _kit.Input.EndPending();
        Assert.Empty(_kit.Log);

        _kit.Press("g");
        _kit.Input.EndPending();
        _kit.Press("ctrl+k");
        _kit.Input.EndPending();
        _kit.Press("j");
        _kit.Input.EndPending();

        Assert.Equal(["run: test.g", "not bound: ctrl+k", "not bound: j"], _kit.Log);
        Assert.Equal(["g", string.Empty, "ctrl+k", string.Empty, "j", string.Empty], _kit.PendingChanges);
    }

    /**
    * <summary>
    * A replayed key can start a new sequence, which is announced as in progress.
    * </summary>
    */
    [Fact]
    public void AReplayedKeyCanStartANewSequence()
    {
        _kit.Bind(KeymapLayer.Default, ("j k", "test.escape"));

        _kit.Press("j j");

        Assert.Equal(["not bound: j"], _kit.Log);
        Assert.Equal("j", _kit.Input.Pending.ToString());
    }

    /**
    * <summary>
    * A binding whose condition does not hold is skipped, so a lower one with the same keys
    * runs; conditions are read when the key is pressed.
    * </summary>
    */
    [Fact]
    public void ConditionsChooseTheBinding()
    {
        _kit.Keymap.SetLayer(KeymapLayer.Default, [new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.save" }]);
        _kit.Keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.saveAll", When = "editorFocus && !vimMode" }]);

        _kit.Press("ctrl+s");
        _kit.Commands.Context.SetValue("editorFocus", true);
        _kit.Press("ctrl+s");
        _kit.Commands.Context.SetValue("vimMode", true);
        _kit.Press("ctrl+s");

        Assert.Equal(["run: file.save", "run: file.saveAll", "run: file.save"], _kit.Log);
    }

    /**
    * <summary>
    * A sequence waits only for bindings that apply: with the longer binding's condition false,
    * the shorter binding runs at once.
    * </summary>
    */
    [Fact]
    public void OnlyApplicableSequencesWait()
    {
        _kit.Keymap.SetLayer(KeymapLayer.Default,
        [
            new KeyBindingDefinition { Keys = "g", Command = "test.g" },
            new KeyBindingDefinition { Keys = "g g", Command = "test.gg", When = "vimMode" },
        ]);

        _kit.Press("g");

        Assert.Equal(["run: test.g"], _kit.Log);
        Assert.Empty(_kit.PendingChanges);
    }

    /**
    * <summary>
    * A binding to a command that is disabled or missing is skipped, so a lower binding runs.
    * </summary>
    */
    [Fact]
    public void DisabledAndMissingCommandsAreSkipped()
    {
        using IDisposable disabled = _kit.AddCommand("test.disabled", "false");
        _kit.Bind(KeymapLayer.Default, ("ctrl+s", "file.save"));
        _kit.Bind(KeymapLayer.Preset, ("ctrl+s", "test.missing"));
        _kit.Bind(KeymapLayer.User, ("ctrl+s", "test.disabled"));

        _kit.Press("ctrl+s");

        Assert.Equal(["run: file.save"], _kit.Log);
    }

    /**
    * <summary>
    * The higher layer wins, and within a layer the later binding.
    * </summary>
    */
    [Fact]
    public void HigherLayersAndLaterBindingsWin()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+s", "file.save"));
        _kit.Bind(KeymapLayer.Workspace, ("ctrl+s", "test.j"));
        _kit.Bind(KeymapLayer.User, ("ctrl+s", "test.g"), ("ctrl+s", "test.gg"));

        _kit.Press("ctrl+s");
        _kit.Keymap.SetLayer(KeymapLayer.Workspace, []);
        _kit.Press("ctrl+s");

        Assert.Equal(["run: test.j", "run: test.gg"], _kit.Log);
    }

    /**
    * <summary>
    * A failing command does not stop key input: the dispatcher reports it.
    * </summary>
    */
    [Fact]
    public void AFailingCommandDoesNotStopKeyInput()
    {
        using IDisposable failing = _kit.Commands.Registry.Register(Termde.Core.Tests.Commands.CommandTestKit.Command(
            "test.fail",
            CommandDefinition.Run(_ => throw new InvalidOperationException("broken"))));
        _kit.Bind(KeymapLayer.Default, ("f", "test.fail"), ("ctrl+q", "app.quit"));

        _kit.Press("f ctrl+q");

        Assert.Equal(["run: app.quit"], _kit.Log);
        Assert.Equal(CommandOutcome.Failed, _kit.Commands.Executed[0].Outcome);
    }

    /**
    * <summary>
    * The sequence timeout comes from the setting keys.sequence-timeout: a second unless a
    * configuration layer sets it, and none (wait for the next key) at 0.
    * </summary>
    */
    [Fact]
    public void TheSequenceTimeoutComesFromTheSettings()
    {
        Assert.Equal(TimeSpan.FromSeconds(1), _kit.Input.SequenceTimeout);

        _kit.Settings.SetLayer(ConfigurationLayer.User, new Dictionary<string, object> { ["keys.sequence-timeout"] = 300L });
        Assert.Equal(TimeSpan.FromMilliseconds(300), _kit.Input.SequenceTimeout);

        _kit.Settings.SetLayer(ConfigurationLayer.Workspace, new Dictionary<string, object> { ["keys.sequence-timeout"] = 0L });
        Assert.Null(_kit.Input.SequenceTimeout);
    }

    /**
    * <summary>
    * Typing text, with nothing bound, reports each key on its own and never waits.
    * </summary>
    */
    [Fact]
    public void TextWithoutBindingsIsReportedKeyByKey()
    {
        _kit.Press("H i space !");

        Assert.Equal(["not bound: H", "not bound: i", "not bound: space", "not bound: !"], _kit.Log);
        Assert.Empty(_kit.PendingChanges);
    }
}
