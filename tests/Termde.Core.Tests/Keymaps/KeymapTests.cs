/**
* KeymapTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the keymap: layer order, removals, bad bindings, the problems reported,
* the terminal limits of chords and what terminals send instead, the report, and the default
* bindings.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Commands;
using Termde.Core.Events;
using Termde.Core.Keymaps;
using Termde.Sdk.Commands;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Views;

namespace Termde.Core.Tests.Keymaps;

/**
* <summary>
* Tests for <see cref="Keymap"/>, <see cref="KeyChordLimits"/>, and <see cref="KeymapReport"/>.
* </summary>
*/
public sealed class KeymapTests : IDisposable
{
    /** <summary>The services under test.</summary> */
    private readonly KeymapTestKit _kit = new("app.quit", "file.save", "file.saveAll", "test.g", "test.gg");

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /**
    * <summary>
    * Bindings are listed highest priority first: by layer, then the later binding first.
    * </summary>
    */
    [Fact]
    public void BindingsAreListedByPriority()
    {
        _kit.Bind(KeymapLayer.User, ("ctrl+s", "file.save"), ("ctrl+t", "test.g"));
        _kit.Bind(KeymapLayer.Default, ("ctrl+q", "app.quit"));
        _kit.Bind(KeymapLayer.Workspace, ("ctrl+s", "file.saveAll"));

        Assert.Equal(
            ["ctrl+s file.saveAll Workspace", "ctrl+t test.g User", "ctrl+s file.save User", "ctrl+q app.quit Default"],
            _kit.Keymap.Bindings.Select(binding => $"{binding.Keys} {binding.CommandId} {binding.Layer}"));
        Assert.Equal([KeymapLayer.User, KeymapLayer.Default, KeymapLayer.Workspace], _kit.LayersChanged);
    }

    /**
    * <summary>
    * Setting a layer again replaces its bindings and keeps the other layers.
    * </summary>
    */
    [Fact]
    public void SettingALayerReplacesIt()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+q", "app.quit"));
        _kit.Bind(KeymapLayer.User, ("ctrl+s", "file.save"));
        _kit.Bind(KeymapLayer.User, ("ctrl+t", "test.g"));

        Assert.Equal(["ctrl+t", "ctrl+q"], _kit.Keymap.Bindings.Select(binding => binding.Keys.ToString()));
    }

    /**
    * <summary>
    * A removal takes away the bindings of its keys to its command that come before it, in
    * lower layers and earlier in its own; with a condition, only those with that condition.
    * </summary>
    */
    [Fact]
    public void RemovalsTakeAwayEarlierBindings()
    {
        _kit.Keymap.SetLayer(KeymapLayer.Default,
        [
            new KeyBindingDefinition { Keys = "ctrl+q", Command = "app.quit" },
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.save" },
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.save", When = "editorFocus" },
        ]);
        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "Ctrl+Q", Command = "-app.quit" },
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "-file.save", When = "editorFocus" },
            new KeyBindingDefinition { Keys = "ctrl+q", Command = "file.saveAll" },
        ]);

        Assert.Equal(
            ["ctrl+q file.saveAll", "ctrl+s file.save"],
            _kit.Keymap.Bindings.Select(binding => $"{binding.Keys} {binding.CommandId}{(binding.When.Length > 0 ? " " + binding.When : string.Empty)}"));
        Assert.Empty(_kit.Keymap.GetDiagnostics());
    }

    /**
    * <summary>
    * A removal that matches nothing is reported, since it is probably misspelled.
    * </summary>
    */
    [Fact]
    public void ARemovalThatRemovesNothingIsReported()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+q", "app.quit"));
        _kit.Keymap.SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "ctrl+w", Command = "-app.quit", Origin = "config.toml line 4" }]);

        KeymapDiagnostic diagnostic = Assert.Single(_kit.Keymap.GetDiagnostics());

        Assert.Equal(NotificationSeverity.Warning, diagnostic.Severity);
        Assert.Equal("warning: user (config.toml line 4): -app.quit on ctrl+w removes nothing: no binding of ctrl+w to app.quit comes before it.", diagnostic.ToString());
        Assert.Single(_kit.Keymap.Bindings);
    }

    /**
    * <summary>
    * Bindings that cannot be read are skipped and reported as errors with where they were
    * written; the valid ones around them still apply, and nothing throws.
    * </summary>
    */
    [Fact]
    public void BadBindingsAreSkippedAndReported()
    {
        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.save" },
            new KeyBindingDefinition { Keys = "gg", Command = "test.gg", Origin = "line 2" },
            new KeyBindingDefinition { Keys = "ctrl+q", Command = "quit", Origin = "line 3" },
            new KeyBindingDefinition { Keys = "ctrl+w", Command = "app.quit", When = "editorFocus & vimMode", Origin = "line 4" },
            null!,
            new KeyBindingDefinition { Keys = "", Command = "", Origin = "line 6" },
            new KeyBindingDefinition { Keys = "ctrl+t", Command = "test.g" },
        ]);

        Assert.Equal(["ctrl+t", "ctrl+s"], _kit.Keymap.Bindings.Select(binding => binding.Keys.ToString()));
        string[] messages = [.. _kit.Keymap.GetDiagnostics().Select(diagnostic => diagnostic.ToString())];
        Assert.Equal(5, messages.Length);
        Assert.Equal("error: user (line 2): The binding of 'gg' to 'test.gg' was ignored: Unknown key 'gg': separate the keys of a sequence with spaces, such as 'g g'.", messages[0]);
        Assert.Equal("error: user (line 3): The binding of 'ctrl+q' to 'quit' was ignored: 'quit' is not a command id, such as app.quit (or -app.quit, to remove a binding).", messages[1]);
        Assert.StartsWith("error: user (line 4): The binding of 'ctrl+w' to 'app.quit' was ignored: The condition is not valid: ", messages[2], StringComparison.Ordinal);
        Assert.Equal("error: user: A key binding is missing (null).", messages[3]);
        Assert.Equal("error: user (line 6): The binding of '' to '' was ignored: The keys are empty. '' is not a command id, such as app.quit (or -app.quit, to remove a binding).", messages[4]);
    }

    /**
    * <summary>
    * Bindings to commands that do not exist are reported as warnings: a plugin may be missing.
    * Arguments the command does not accept are errors.
    * </summary>
    */
    [Fact]
    public void CommandsAndArgumentsAreChecked()
    {
        using IDisposable goToLine = _kit.AddCommand("editor.goToLine", null, new CommandParameter("line", CommandParameterKind.WholeNumber, "the line to go to", IsRequired: true));
        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+e", Command = "plugin.missing" },
            new KeyBindingDefinition { Keys = "ctrl+g", Command = "editor.goToLine" },
            new KeyBindingDefinition { Keys = "ctrl+l", Command = "editor.goToLine", Arguments = CommandArguments.Empty.With("line", "ten") },
            new KeyBindingDefinition { Keys = "ctrl+h", Command = "editor.goToLine", Arguments = CommandArguments.Empty.With("line", 1) },
        ]);

        Assert.Equal(
            [
                "warning: user: ctrl+e runs plugin.missing, which is not a command, so it does nothing.",
                "error: user: ctrl+g runs editor.goToLine (Test: Title of editor.goToLine) with arguments it does not accept: The argument 'line' is required (the line to go to).",
                "error: user: ctrl+l runs editor.goToLine (Test: Title of editor.goToLine) with arguments it does not accept: The argument 'line' must be a whole number, not 'ten'.",
            ],
            _kit.Keymap.GetDiagnostics().Select(diagnostic => diagnostic.ToString()));
    }

    /**
    * <summary>
    * The same keys bound twice in one layer with the same condition is reported, because the
    * earlier binding never runs; overriding a lower layer is not.
    * </summary>
    */
    [Fact]
    public void DuplicatesWithinALayerAreReported()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+s", "file.save"));
        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.saveAll" },
            new KeyBindingDefinition { Keys = "ctrl+t", Command = "test.g", When = "editorFocus" },
            new KeyBindingDefinition { Keys = "ctrl+t", Command = "test.gg", When = "!editorFocus" },
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "app.quit" },
        ]);

        KeymapDiagnostic diagnostic = Assert.Single(_kit.Keymap.GetDiagnostics());
        Assert.Equal("warning: user: ctrl+s is bound twice in this layer: the later binding to app.quit replaces the one to file.saveAll.", diagnostic.ToString());
    }

    /**
    * <summary>
    * Keys bound alone and as the start of a longer sequence are noted once, because they wait
    * for the next key.
    * </summary>
    */
    [Fact]
    public void KeysThatWaitForASequenceAreNoted()
    {
        _kit.Bind(KeymapLayer.Default, ("g", "test.g"), ("g g", "test.gg"), ("ctrl+k ctrl+s", "file.saveAll"));
        _kit.Bind(KeymapLayer.User, ("g", "file.save"));

        KeymapDiagnostic diagnostic = Assert.Single(_kit.Keymap.GetDiagnostics());

        Assert.Equal(NotificationSeverity.Information, diagnostic.Severity);
        Assert.Equal(KeymapLayer.User, diagnostic.Layer);
        Assert.StartsWith("g (file.save) waits for the next key, because g g (test.gg) is also bound", diagnostic.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Chords that terminals send as other chords are noted, and chords that can never arrive
    * are warned about.
    * </summary>
    */
    [Fact]
    public void ChordsTerminalsCannotSendAreReported()
    {
        _kit.Bind(KeymapLayer.User, ("ctrl+shift+s", "file.save"), ("shift+1", "test.g"), ("ctrl+k ctrl+i", "test.gg"));

        IReadOnlyList<KeymapDiagnostic> diagnostics = _kit.Keymap.GetDiagnostics();

        Assert.Equal(
            [
                "info: user: ctrl+shift+s (file.save) may not work: Most terminals send ctrl+shift+s as ctrl+s, unless they use the kitty keyboard protocol.",
                "warning: user: shift+1 (test.g) can never be pressed: Terminals send the character a shifted key types instead (such as '!' for shift+1): bind that character.",
                "info: user: ctrl+k ctrl+i (test.gg) may not work: Most terminals send ctrl+i as tab, unless they use the kitty keyboard protocol.",
            ],
            diagnostics.Select(diagnostic => diagnostic.ToString()));
    }

    /**
    * <summary>
    * The terminal limits of individual chords.
    * </summary>
    * <param name="chord">The chord.</param>
    * <param name="limited">Whether it is limited.</param>
    * <param name="neverArrives">Whether it can never arrive.</param>
    * <param name="oftenTaken">Whether window managers or terminals often take it.</param>
    */
    [Theory]
    [InlineData("ctrl+s", false, false, false)]
    [InlineData("ctrl+q", false, false, false)]
    [InlineData("G", false, false, false)]
    [InlineData("!", false, false, false)]
    [InlineData("f10", false, false, false)]
    [InlineData("shift+tab", false, false, false)]
    [InlineData("ctrl+space", false, false, false)]
    [InlineData("ctrl+up", false, false, false)]
    [InlineData("shift+up", false, false, false)]
    [InlineData("ctrl+h", false, false, false)]
    [InlineData("alt+x", false, false, true)]
    [InlineData("ctrl+shift+up", false, false, true)]
    [InlineData("ctrl+shift+p", true, false, true)]
    [InlineData("super+s", true, false, true)]
    [InlineData("ctrl+i", true, false, false)]
    [InlineData("ctrl+m", true, false, false)]
    [InlineData("ctrl+[", true, false, false)]
    [InlineData("ctrl+backspace", true, false, false)]
    [InlineData("ctrl+enter", true, false, false)]
    [InlineData("shift+enter", true, false, false)]
    [InlineData("shift+space", true, false, false)]
    [InlineData("ctrl+1", true, false, false)]
    [InlineData("shift+1", true, true, false)]
    [InlineData("shift+/", true, true, false)]
    public void KnowsTheTerminalLimitsOfChords(string chord, bool limited, bool neverArrives, bool oftenTaken)
    {
        KeyChord parsed = KeyChord.Parse(chord);

        Assert.Equal(limited, KeyChordLimits.DescribeTerminalLimit(parsed, out bool never) is not null);
        Assert.Equal(neverArrives, never);
        Assert.Equal(oftenTaken, KeyChordLimits.IsOftenTaken(parsed));
    }

    /**
    * <summary>
    * Chords the legacy encoding cannot express arrive as other chords, which are known.
    * </summary>
    * <param name="chord">The chord.</param>
    * <param name="sent">The chord sent instead; null when it arrives as itself or as no key of its own.</param>
    */
    [Theory]
    [InlineData("ctrl+6", "ctrl+^")]
    [InlineData("ctrl+2", "ctrl+space")]
    [InlineData("ctrl+3", "escape")]
    [InlineData("ctrl+8", "backspace")]
    [InlineData("ctrl+i", "tab")]
    [InlineData("ctrl+backspace", "ctrl+h")]
    [InlineData("ctrl+shift+p", "ctrl+p")]
    [InlineData("shift+space", "space")]
    [InlineData("ctrl+1", null)]
    [InlineData("ctrl+s", null)]
    [InlineData("ctrl+^", null)]
    [InlineData("ctrl+shift+up", null)]
    public void KnowsWhatTerminalsSendInstead(string chord, string? sent)
    {
        Assert.Equal(sent, KeyChordLimits.SentInstead(KeyChord.Parse(chord))?.ToString());
    }

    /**
    * <summary>
    * A chord that may not arrive as itself needs no note when the same layer binds the same
    * command, condition, and arguments to the chord sent instead; another command, another
    * condition, or another layer does not count.
    * </summary>
    */
    [Fact]
    public void AChordBoundWithWhatTerminalsSendInsteadNeedsNoNote()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+6", "file.save"), ("ctrl+^", "file.save"), ("ctrl+k ctrl+i", "test.g"), ("ctrl+k tab", "test.g"));
        Assert.Empty(_kit.Keymap.GetDiagnostics());

        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+2", Command = "file.save" },
            new KeyBindingDefinition { Keys = "ctrl+space", Command = "file.saveAll" },
            new KeyBindingDefinition { Keys = "ctrl+3", Command = "test.gg", When = "editorFocus" },
            new KeyBindingDefinition { Keys = "escape", Command = "test.gg" },
        ]);
        Assert.Equal(["ctrl+2", "ctrl+3"], _kit.Keymap.GetDiagnostics().Select(diagnostic => diagnostic.Message.Split(' ')[0]));
        Assert.All(_kit.Keymap.GetDiagnostics(), diagnostic => Assert.Equal(NotificationSeverity.Information, diagnostic.Severity));
    }

    /**
    * <summary>
    * The bindings of a command can be looked up, highest priority first.
    * </summary>
    */
    [Fact]
    public void FindsTheBindingsOfACommand()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+s", "file.save"), ("ctrl+q", "app.quit"));
        _kit.Bind(KeymapLayer.User, ("f2", "file.save"));

        Assert.Equal(["f2", "ctrl+s"], _kit.Keymap.GetBindingsFor("file.save").Select(binding => binding.Keys.ToString()));
        Assert.Empty(_kit.Keymap.GetBindingsFor("file.saveAll"));
    }

    /**
    * <summary>
    * The report lists the bindings sorted by keys, marks overridden ones, and lists the
    * problems.
    * </summary>
    */
    [Fact]
    public void TheReportListsBindingsAndProblems()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+s", "file.save"), ("ctrl+q", "app.quit"));
        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.saveAll" },
            new KeyBindingDefinition { Keys = "ctrl+e", Command = "plugin.missing", When = "editorFocus" },
        ]);

        string report = KeymapReport.Format(_kit.Keymap, _kit.Commands.Registry);

        Assert.Equal(
            """
            Keys    Command         Title                        When         Layer
            ctrl+e  plugin.missing  (not a command)              editorFocus  user
            ctrl+q  app.quit        Test: Title of app.quit                   default
            ctrl+s  file.saveAll    Test: Title of file.saveAll               user
            ctrl+s  file.save       Test: Title of file.save                  default, overridden

            Problems (0 errors, 1 warning, 0 notes):
              warning: user: ctrl+e runs plugin.missing, which is not a command, so it does nothing.

            """.ReplaceLineEndings(),
            report);
    }

    /**
    * <summary>
    * The report writes a binding's arguments after its command's title, as the configuration
    * file's <c>args</c> are written, so bindings of one command can be told apart.
    * </summary>
    */
    [Fact]
    public void TheReportShowsArguments()
    {
        _kit.AddCommand(
            "test.open",
            parameters: [new CommandParameter("menu", CommandParameterKind.Text, "The menu."), new CommandParameter("count", CommandParameterKind.WholeNumber, "How many."), new CommandParameter("all", CommandParameterKind.Boolean, "Whether all.")]);
        _kit.Keymap.SetLayer(KeymapLayer.Default,
        [
            new KeyBindingDefinition { Keys = "f2", Command = "test.open", Arguments = CommandArguments.Empty.With("menu", "say \"hi\"") },
            new KeyBindingDefinition { Keys = "f3", Command = "test.open", Arguments = CommandArguments.Empty.With("count", 2L).With("all", true) },
        ]);

        string report = KeymapReport.Format(_kit.Keymap, _kit.Commands.Registry);

        Assert.Contains("f2    test.open  Test: Title of test.open { menu = \"say \\\"hi\\\"\" }", report, StringComparison.Ordinal);
        Assert.Contains("f3    test.open  Test: Title of test.open { count = 2, all = true }", report, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The report's lines carry styles: headings, overridden bindings muted, and problems by
    * severity; their text is the plain report.
    * </summary>
    */
    [Fact]
    public void TheReportLinesCarryStyles()
    {
        _kit.Bind(KeymapLayer.Default, ("ctrl+s", "file.save"));
        _kit.Keymap.SetLayer(KeymapLayer.User,
        [
            new KeyBindingDefinition { Keys = "ctrl+s", Command = "file.saveAll" },
            new KeyBindingDefinition { Keys = "ctrl+e", Command = "plugin.missing" },
            new KeyBindingDefinition { Keys = "gg", Command = "file.save" },
        ]);

        IReadOnlyList<StyledLine> lines = KeymapReport.FormatLines(_kit.Keymap, _kit.Commands.Registry);

        Assert.Equal(
            [
                (StyleTokens.Heading, "Keys"),
                (StyleTokens.Default, "ctrl+e"),
                (StyleTokens.Default, "ctrl+s  file.saveAll"),
                (StyleTokens.Muted, "ctrl+s  file.save "),
                (StyleTokens.Default, string.Empty),
                (StyleTokens.Heading, "Problems (1 error, 1 warning, 0 notes):"),
                (StyleTokens.Error, "  error: user:"),
                (StyleTokens.Warning, "  warning: user:"),
            ],
            lines.Select(line => (line.Spans.Count == 0 ? StyleTokens.Default : Assert.Single(line.Spans).Style, Prefix(line.Text))));
        Assert.Equal(KeymapReport.Format(_kit.Keymap, _kit.Commands.Registry), string.Concat(lines.Select(line => line.Text + Environment.NewLine)));

        static string Prefix(string text)
        {
            string[] known = ["Keys", "ctrl+e", "ctrl+s  file.saveAll", "ctrl+s  file.save ", "Problems (1 error, 1 warning, 0 notes):", "  error: user:", "  warning: user:"];
            return known.FirstOrDefault(prefix => text.StartsWith(prefix, StringComparison.Ordinal)) ?? text;
        }
    }

    /**
    * <summary>
    * The report of an empty keymap says so.
    * </summary>
    */
    [Fact]
    public void TheReportOfAnEmptyKeymapSaysSo()
    {
        Assert.Equal($"No key bindings.{Environment.NewLine}{Environment.NewLine}No problems found.{Environment.NewLine}", KeymapReport.Format(_kit.Keymap, _kit.Commands.Registry));
    }

    /**
    * <summary>
    * termde's default bindings have no problems, and every command they bind can be reached
    * without Alt, Ctrl+Shift, or Super (findings/0011).
    * </summary>
    */
    [Fact]
    public void TheDefaultBindingsWorkInEveryTerminal()
    {
        EventBus events = new(NullLogger<EventBus>.Instance);
        ApplicationCommands application = new(events);
        ICommandContributor[] commandContributors = [application];
        IKeyBindingContributor[] bindingContributors = [application];
        CommandRegistry registry = new();
        foreach (CommandDefinition command in commandContributors.SelectMany(contributor => contributor.GetCommands()))
        {
            registry.Register(command);
        }

        Keymap keymap = new(registry, events, NullLogger<Keymap>.Instance);
        keymap.SetLayer(KeymapLayer.Default, bindingContributors.SelectMany(contributor => contributor.GetKeyBindings()));

        Assert.Empty(keymap.GetDiagnostics());
        Assert.Contains(keymap.Bindings, binding => binding.Keys.ToString() == "ctrl+q" && binding.CommandId == ApplicationCommands.QuitId);
        foreach (IGrouping<string, KeyBinding> command in keymap.Bindings.GroupBy(binding => binding.CommandId))
        {
            Assert.True(
                command.Any(binding => !binding.Keys.Chords.Any(KeyChordLimits.IsOftenTaken)),
                $"{command.Key} is only bound to chords that window managers and terminals often take.");
        }
    }
}
