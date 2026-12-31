/**
* VimEngine.cs
* Author: Eric Hooks, 2026
* Purpose: Vim mode: the mode the editor is in and how keys change it. It turns itself on and
* off with the setting keys.preset, takes the keys nothing is bound to (counts, registers, the
* characters f, r, and text objects take, and those Normal mode ignores), moves the cursor and Visual
* selections by motions, and keeps the mode true to what the mouse, the menus, and other
* commands do in the editor, and the context keys true to the mode. VimEngine.Changes.cs has what changes the text, and
* VimEngine.Scrolling.cs what scrolls.
*/

using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Keymaps;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* Vim's modes over the workbench's editors. The keys are key bindings of the preset
* <see cref="KeymapPresets.Vim"/> that run <see cref="VimCommands"/>, so they can be changed
* like any other; the engine is what those commands do. It has one mode, for the editor the
* editor area shows, which is Normal again when another editor is shown. Belongs to the
* editor's loop.
* </summary>
*/
public sealed partial class VimEngine : IEditorInput, IDisposable
{
    /** <summary>The workbench whose editors it works in.</summary> */
    private readonly Workbench _workbench;

    /** <summary>Holds the preset, which turns Vim mode on.</summary> */
    private readonly ISettings _settings;

    /** <summary>Tells key bindings the mode.</summary> */
    private readonly IContextKeys _context;

    /** <summary>Records and plays keys.</summary> */
    private readonly KeyPlayer _player;

    /** <summary>The clipboard and the primary selection.</summary> */
    private readonly Clipboards _clipboards;

    /** <summary>Says what went wrong.</summary> */
    private readonly INotificationService _notifications;

    /** <summary>Opens the files of marks and jumps.</summary> */
    private readonly IFileOpener _opener;

    /** <summary>Says how a file's path is shown.</summary> */
    private readonly ConfigurationFiles _files;

    /** <summary>The subscriptions to changes of the settings and the workbench.</summary> */
    private readonly IDisposable[] _subscriptions;

    /** <summary>What the command line runs.</summary> */
    private readonly ExCommandTable _commands;

    /** <summary>What is typed of a command.</summary> */
    private readonly VimInput _input = new();

    /** <summary>The editor the mode is for; null while none is shown.</summary> */
    private Editor? _editor;

    /** <summary>The mode.</summary> */
    private VimMode _mode;

    /** <summary>Where the cursor and the text were after the last command; when they are elsewhere, something else moved them.</summary> */
    private (SelectionSet Selections, ITextSnapshot Text)? _left;

    /** <summary>What f, F, t, or T last looked for, for ; and , to find again; null before the first.</summary> */
    private (VimFind Find, string Character)? _found;

    /** <summary>Whether the engine itself is changing the editor.</summary> */
    private bool _busy;

    /**
    * <summary>
    * Creates the engine, on when the settings say so, and follows them from now on.
    * </summary>
    * <param name="workbench">The workbench.</param>
    * <param name="settings">Holds the preset.</param>
    * <param name="context">Tells key bindings the mode.</param>
    * <param name="events">Where changes of the settings and the workbench are published.</param>
    * <param name="player">Records and plays keys.</param>
    * <param name="clipboards">The clipboard and the primary selection.</param>
    * <param name="notifications">Says what went wrong.</param>
    * <param name="opener">Opens the files of marks and jumps.</param>
    * <param name="files">Says how a file's path is shown.</param>
    * <param name="commands">What the command line runs.</param>
    */
    public VimEngine(
        Workbench workbench,
        ISettings settings,
        IContextKeys context,
        IEventBus events,
        KeyPlayer player,
        Clipboards clipboards,
        INotificationService notifications,
        IFileOpener opener,
        ConfigurationFiles files,
        ExCommandTable commands)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(events);
        _workbench = workbench;
        _settings = settings;
        _context = context;
        _player = player;
        _clipboards = clipboards;
        _notifications = notifications;
        _opener = opener;
        _files = files;
        _commands = commands;
        _commands.Add(GetTextCommands());
        _player.Ended += OnPlayed;
        _subscriptions =
        [
            events.Subscribe<ConfigurationChanged>(changed =>
            {
                if (changed.Keys.Contains(KeymapSettings.Preset.Key))
                {
                    Apply();
                }

                if (IsOn && (changed.Keys.Contains(VimSettings.IgnoreCase.Key) || changed.Keys.Contains(VimSettings.SmartCase.Key) || changed.Keys.Contains(VimSettings.HighlightSearch.Key)))
                {
                    MarkAgain();
                }
            }),
            events.Subscribe<WorkbenchChanged>(_ => Settle()),
        ];
        _context.SetValue(VimContextKeys.IsOn, false);
        Apply();
    }

    /** <summary>Whether Vim mode is on.</summary> */
    public bool IsOn { get; private set; }

    /** <summary>The mode.</summary> */
    public VimMode Mode => _mode;

    /** <inheritdoc/> */
    public EditorInputView View => VimModes.Show(_mode, _input.Text, _returnsTo?.Mode) with
    {
        Note = _recording is { } name ? $"recording @{name}" : string.Empty,
        Line = ShowLine(),
        Message = _message,
        Highlight = _highlight,
    };

    /**
    * <summary>
    * Turns Vim mode on or off as the settings say. Off, the text typed so far stays as one
    * undo step, a Visual selection stays selected, and nothing else of the editor changes.
    * </summary>
    */
    public void Apply()
    {
        bool on = _settings.GetValue(KeymapSettings.Preset) == KeymapPresets.Vim;
        if (on == IsOn)
        {
            return;
        }

        IsOn = on;
        if (on)
        {
            UpdateContext();
            _workbench.EditorInput = this;
            _workbench.SetRegionVisible(WorkbenchRegion.CommandLine, true);
            return;
        }

        EndRecording(byKey: false);
        _player.Stop();
        Leave();
        UpdateContext();
        _workbench.EditorInput = null;
        _workbench.SetRegionVisible(WorkbenchRegion.CommandLine, false);
    }

    /** <inheritdoc/> */
    public bool Press(Editor? editor, KeyChord chord)
    {
        if (_line is not null)
        {
            if (_line.AwaitsRegister)
            {
                TakeCharacter(chord.Text ?? string.Empty);
            }
            else if (chord.Text is { } typed)
            {
                EditLine(field => field.Insert(typed));
            }

            return true;
        }

        if (editor is null)
        {
            return false;
        }

        if (VimModes.IsTyping(_mode) && _input.Awaited is not null)
        {
            TakeRegister(chord);
            return true;
        }

        if (_mode == VimMode.Replace && chord.Text is { } text)
        {
            TypeOver(editor, text);
            return true;
        }

        if (VimModes.IsTyping(_mode))
        {
            return false;
        }

        if (_input.Awaited is not null && chord.Text is { } character)
        {
            TakeCharacter(character);
            return true;
        }

        Act(_ =>
        {
            if (!_input.Take(chord))
            {
                Fail();
                _mode = _mode == VimMode.OperatorPending ? VimMode.Normal : _mode;
            }
        });
        return true;
    }

    /**
    * <summary>
    * Moves the cursor by a motion, extends the Visual selection by it, or gives the operator
    * that waits its text.
    * </summary>
    * <param name="motion">The motion.</param>
    */
    public void Move(VimMotion motion)
    {
        ArgumentNullException.ThrowIfNull(motion);
        Command((editor, count) =>
        {
            if (_input.Operator is { } waiting)
            {
                _mode = VimMode.Normal;
                VimPlace from = PlaceOf(editor);
                Operate(
                    editor,
                    waiting,
                    (at, times) =>
                    {
                        _keepsNumbered = motion.KeepsNumbered;
                        return Between(at, motion, times, waiting);
                    },
                    count);
                if (motion.IsJump)
                {
                    _marks.AddJump(from);
                }

                return;
            }

            int cursor = editor.Selections.Primary.Active;
            if (motion.Find(QueryAt(editor, count, pastEnd: editor.IsVisual)) is not { } target || (motion.MustMove && target.Offset == cursor))
            {
                Fail();
                return;
            }

            if (motion.IsJump)
            {
                _marks.AddJump(PlaceOf(editor));
            }

            Place(editor, target);
            if (target.RunsOut)
            {
                Fail();
            }
        });
    }

    /**
    * <summary>
    * Waits for the character to find in the cursor's line; the motion to it is then the
    * command's.
    * </summary>
    * <param name="find">Which way to look, and where to stop.</param>
    */
    public void Find(VimFind find)
    {
        Await(find.Key.ToString(), character =>
        {
            _found = (find, character);
            Move(find.To(character, again: false));
        });
    }

    /**
    * <summary>
    * Waits for the character that names a text object, and selects it, or gives it to the
    * operator that waits.
    * </summary>
    * <param name="around">True to take what surrounds it too (a), false for its inside (i).</param>
    */
    public void SelectObject(bool around)
    {
        Await(around ? "a" : "i", character => Command((editor, count) =>
        {
            if (VimObjects.Named(character) is not { } named)
            {
                Fail();
                return;
            }

            if (_input.Operator is { } waiting)
            {
                _mode = VimMode.Normal;
                VimPlace from = PlaceOf(editor);
                Operate(editor, waiting, (at, times) => ObjectAt(at, named, times, around, waiting), count);
                if (named.IsJump)
                {
                    _marks.AddJump(from);
                }

                return;
            }

            Selection selection = editor.Selections.Primary;
            if (editor.IsVisual && named.Find(new VimObjectQuery(editor, selection.Active, selection.Anchor, selection.Kind, count ?? 1, around)) is { } match)
            {
                // The character at the end is under the cursor of a Visual selection, so it is always part of it
                int end = match.Kind == VimMotionKind.Exclusive && match.End > match.Start ? TextMotions.PreviousClusterBoundary(editor.Text, match.End) : match.End;
                SelectionKind kind = match.Extends || (named.KeepsBlock && selection.Kind == SelectionKind.Block) ? selection.Kind
                    : match.Kind == VimMotionKind.Linewise ? SelectionKind.Line
                    : SelectionKind.Character;
                editor.SelectVisually(new Selection(match.Start, end, kind));

                Selection now = editor.Selections.Primary;
                if (!named.MustExtend || kind != selection.Kind || (kind == SelectionKind.Line ? LinesOf(editor.Text, now) != LinesOf(editor.Text, selection) : (now.Start, now.End) != (selection.Start, selection.End)))
                {
                    return;
                }
            }

            Fail();
        }));
    }

    /**
    * <summary>
    * The first and the last line a selection is on.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selection">The selection.</param>
    * <returns>The lines.</returns>
    */
    private static (int First, int Last) LinesOf(ITextSnapshot text, Selection selection)
    {
        return (text.GetPosition(selection.Start).Line, text.GetPosition(selection.End).Line);
    }

    /**
    * <summary>
    * Finds the character last found again.
    * </summary>
    * <param name="opposite">True to look the other way.</param>
    */
    public void FindAgain(bool opposite)
    {
        if (_found is { } found)
        {
            Move((found.Find with { Backward = found.Find.Backward != opposite }).To(found.Character, again: true));
            return;
        }

        // Without one the command does nothing, and is done with
        Command((_, _) => Fail());
    }

    /**
    * <summary>
    * Takes the character a command waits for, such as the one to find; Enter's is a line
    * break. As a register's name it was no key's, so that command is dropped.
    * </summary>
    * <param name="character">The character.</param>
    */
    public void TakeCharacter(string character)
    {
        if (_line is { AwaitsRegister: true } line)
        {
            TypeRegister(line, character);
            return;
        }

        if (_input.Awaited is { } awaited)
        {
            awaited.Take(character);
            return;
        }

        CancelCharacter();
    }

    /**
    * <summary>
    * Waits for the character that completes a command.
    * </summary>
    * <param name="key">The command's key.</param>
    * <param name="take">Runs it with the character.</param>
    */
    private void Await(string key, Action<string> take)
    {
        Act(_ =>
        {
            if (!VimModes.IsTyping(_mode))
            {
                _input.Await(new VimAwaited(key, take));
            }
        });
    }

    /**
    * <summary>
    * Drops a command that waits for a character, when a key that is none is pressed; a Visual
    * selection stays.
    * </summary>
    */
    public void CancelCharacter()
    {
        if (_line is { AwaitsRegister: true } line)
        {
            line.AwaitsRegister = false;
            ShowTyped(line);
            return;
        }

        if (_question is not null)
        {
            _stopsGlobal = true;
            Answer("q");
            return;
        }

        if (_input.WaitsForCharacter)
        {
            Act(_ => DropCommand());
        }
    }

    /**
    * <summary>
    * Forgets what is typed of a command.
    * </summary>
    */
    private void DropCommand()
    {
        _input.Clear();
        _mode = _mode == VimMode.OperatorPending ? VimMode.Normal : _mode;
    }

    /**
    * <summary>
    * Starts selecting from the cursor by characters, lines, or a block; in the Visual mode of
    * that kind it goes back to Normal mode, and in another it changes what is selected.
    * </summary>
    * <param name="kind">What to select.</param>
    */
    public void Select(SelectionKind kind)
    {
        Command((editor, _) =>
        {
            Selection selection = editor.Selections.Primary;
            if (editor.IsVisual && selection.Kind == kind)
            {
                editor.SetSelections(SelectionSet.Caret(selection.Active));
                return;
            }

            // After $, a block started here reaches each line's end too
            editor.SelectVisually((editor.IsVisual ? selection : Selection.Caret(selection.Active, selection.DesiredCell)) with { Kind = kind });
        });
    }

    /**
    * <summary>
    * Moves the cursor to the other end of the Visual selection, so motions move that one.
    * </summary>
    * <param name="sameLine">True to stay on the line of a block and go to its other side.</param>
    */
    public void SwapEnds(bool sameLine)
    {
        Command((editor, _) =>
        {
            if (!editor.IsVisual)
            {
                return;
            }

            Selection selection = editor.Selections.Primary;
            if (sameLine && selection.Kind == SelectionKind.Block)
            {
                ITextSnapshot text = editor.Text;
                int tabSize = editor.Options.TabSize;
                int anchorCell = TextMotions.GetCell(text, selection.Anchor, tabSize);
                int activeCell = TextMotions.GetCell(text, selection.Active, tabSize);
                int anchor = TextMotions.MoveVertically(text, selection.Anchor, 0, activeCell, tabSize).Offset;
                int active = TextMotions.MoveVertically(text, selection.Active, 0, anchorCell, tabSize).Offset;
                editor.SelectVisually(new Selection(anchor, active, selection.Kind));
                return;
            }

            editor.SelectVisually(selection with { Anchor = selection.Active, Active = selection.Anchor, DesiredCell = null });
        });
    }

    /**
    * <summary>
    * Goes back to Normal mode: ends typing, a Visual selection, a line being typed in the
    * command line, or a command that is not complete. With nothing to end, the matches of the last search are
    * not marked any more.
    * </summary>
    */
    public void Escape()
    {
        if (_input.WaitsForCharacter || _line is { AwaitsRegister: true })
        {
            CancelCharacter();
            return;
        }

        if (_line is not null)
        {
            CancelLine();
            return;
        }

        Act(editor =>
        {
            EndCompletion();
            _message = null;
            if (_mode == VimMode.Normal && _input.IsEmpty)
            {
                StopMarking();
            }

            _input.Clear();
            if (_typing is not null)
            {
                EndTyping(editor, goesOn: false);
            }
            else if (editor.IsVisual)
            {
                editor.SetSelections(SelectionSet.Caret(editor.Selections.Primary.Active));
            }

            _mode = VimMode.Normal;
        });
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _player.Ended -= OnPlayed;
        foreach (IDisposable subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        Detach();
    }

    /**
    * <summary>
    * Asks a motion from an editor's cursor.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="count">The count; null for none.</param>
    * <param name="pastEnd">Whether the motion may end after a line's last character.</param>
    * <param name="waiting">The operator that waits for it; null for a move.</param>
    * <returns>What to ask.</returns>
    */
    private static VimMotionQuery QueryAt(Editor editor, int? count, bool pastEnd, VimOperator? waiting = null)
    {
        Selection primary = editor.Selections.Primary;
        return new VimMotionQuery(editor, waiting, primary.Active, primary.DesiredCell, count, pastEnd);
    }

    /**
    * <summary>
    * Runs a command of Normal mode, the Visual modes, or one an operator waits for, with the
    * count typed before it. What was typed of the command is done with afterwards; while
    * text is being typed, the command does nothing.
    * </summary>
    * <param name="command">What it does.</param>
    */
    private void Command(Action<Editor, int?> command)
    {
        Act(editor =>
        {
            if (!VimModes.IsTyping(_mode))
            {
                _message = null;
                command(editor, _input.Count);
                _input.Clear();
                if (_mode == VimMode.OperatorPending)
                {
                    _mode = VimMode.Normal;
                }
            }
        });
    }

    /**
    * <summary>
    * Does something in the editor with the focus, as one change of what it shows, and brings
    * the mode, the cursor, and the context keys in line with it.
    * </summary>
    * <param name="action">What to do.</param>
    */
    private void Act(Action<Editor> action)
    {
        if (!IsOn || _busy || _workbench.TypingEditor is not { } editor)
        {
            return;
        }

        Settle();
        EditorInputView before = View;
        _register = _input.Register;
        _keepsNumbered = false;
        _busy = true;
        try
        {
            editor.Update(() =>
            {
                bool isOne = _returnsTo is not null;
                action(editor);
                if (isOne)
                {
                    TypeOn(editor);
                }

                SettleIn(editor);
                RememberSelection(editor);
                if (!_runsLine)
                {
                    _marks.EndJump(PlaceOf(editor));
                }

                editor.IsCursorOnCharacter = !VimModes.IsTyping(_mode);
            });
        }
        finally
        {
            _busy = false;
        }

        _left = (editor.Selections, editor.Text);
        UpdateContext();
        if (View != before)
        {
            _workbench.RefreshEditorInput();
        }
    }

    /**
    * <summary>
    * Follows what happened outside the engine: another editor shown, whose mode is Normal, and
    * the cursor moved, text selected, or the text changed by the mouse, a menu, or another
    * command. Waits while a dialog or the find bar has the keyboard, which works with
    * selections of its own.
    * </summary>
    */
    private void Settle()
    {
        if (!IsOn || _busy)
        {
            return;
        }

        EditorInputView before = View;
        if (_workbench.ActiveEditor != _editor)
        {
            RememberLeaving();
            Leave();
            Attach(_workbench.ActiveEditor);
        }

        if (_editor is { } editor && editor == _workbench.TypingEditor)
        {
            _busy = true;
            try
            {
                editor.Update(() =>
                {
                    if (_left is not { } left || !ReferenceEquals(left.Text, editor.Text) || !left.Selections.Equals(editor.Selections))
                    {
                        // The command being typed was for where the cursor was
                        _input.Clear();
                        DropQuestion();
                        EndCompletion();
                        if (_line is not null)
                        {
                            _line = null;
                            MarkLast();
                        }

                        if (_mode == VimMode.OperatorPending)
                        {
                            _mode = VimMode.Normal;
                        }
                    }

                    SettleIn(editor);
                    RememberSelection(editor);
                    editor.IsCursorOnCharacter = !VimModes.IsTyping(_mode);
                });
            }
            finally
            {
                _busy = false;
            }

            _left = (editor.Selections, editor.Text);
        }

        UpdateContext();
        if (View != before)
        {
            _workbench.RefreshEditorInput();
        }
    }

    /**
    * <summary>
    * Brings the mode and an editor's selections in line, outside Insert and Replace mode:
    * text selected by something else is a Visual selection, the end of a Visual selection
    * is Normal mode, and Normal mode's one cursor is on a character.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void SettleIn(Editor editor)
    {
        if (VimModes.IsTyping(_mode))
        {
            return;
        }

        Selection primary = editor.Selections.Primary;
        if (!editor.IsVisual && (!primary.IsCaret || editor.IsSelecting))
        {
            // Standard editing's selection ends after its last character, where Vim's cursor is on it; the mouse's is on it already
            ITextSnapshot text = editor.Text;
            Selection covering = _workbench.IsDraggingSelection || primary.IsCaret ? primary
                : primary.IsReversed ? new Selection(TextMotions.PreviousClusterBoundary(text, primary.Anchor), primary.Active)
                : new Selection(primary.Anchor, TextMotions.PreviousClusterBoundary(text, primary.Active));
            editor.SelectVisually(covering);
        }

        if (editor.IsVisual)
        {
            _mode = VimModes.For(editor.Selections.Primary.Kind);
            return;
        }

        if (VimModes.IsVisual(_mode))
        {
            _mode = VimMode.Normal;
        }

        int last = VimMotions.LastCharacter(editor.Text, primary.Active);
        if (editor.Selections.Count > 1 || primary.Active > last)
        {
            editor.SetSelections(SelectionSet.Of(Selection.Caret(Math.Min(primary.Active, last), primary.DesiredCell)));
        }
    }

    /**
    * <summary>
    * Starts following an editor, in Normal mode.
    * </summary>
    * <param name="editor">The editor; null for none.</param>
    */
    private void Attach(Editor? editor)
    {
        _editor = editor;
        if (editor is not null)
        {
            editor.Acting += OnActing;
            editor.EditedElsewhere += OnEditedElsewhere;
            editor.Leaving += OnLeaving;
            _marks.Show(editor.Buffer);
            if (_player.IsPlaying || _runsLine)
            {
                BeginPlaying(editor);
            }
        }
    }

    /**
    * <summary>
    * Ends what a macro that was played left open.
    * </summary>
    * <param name="sender">What played it.</param>
    * <param name="args">Nothing.</param>
    */
    private void OnPlayed(object? sender, EventArgs args)
    {
        EndPlaying();
        if (_line is { } line)
        {
            // It left a line to be typed on
            ShowTyped(line);
        }
    }

    /**
    * <summary>
    * Stops following the editor.
    * </summary>
    */
    private void Detach()
    {
        if (_editor is { } editor)
        {
            editor.Acting -= OnActing;
            editor.EditedElsewhere -= OnEditedElsewhere;
            editor.Leaving -= OnLeaving;
            editor.IsCursorOnCharacter = false;
            _editor = null;
        }
    }

    /**
    * <summary>
    * Leaves the editor in Normal mode, as when another is shown or Vim mode is turned off:
    * what was typed is one undo step, and a Visual selection stays selected as standard
    * editing has it.
    * </summary>
    */
    private void Leave()
    {
        CloseLine();
        _message = null;
        _input.Clear();
        DropQuestion();
        _left = null;
        _scrollRows = null;
        _mode = VimMode.Normal;
        _returnsTo = null;
        _completion = null;
        if (_typing is { } typing)
        {
            _typing = null;
            Remember(typing);
            _editor?.Buffer.History.EndGroup();
        }

        EndPlaying();

        if (_editor is { IsVisual: true } editor && _workbench.Editors.Contains(editor))
        {
            _busy = true;
            try
            {
                editor.CoverSelections();
            }
            finally
            {
                _busy = false;
            }
        }

        Detach();
    }

    /**
    * <summary>
    * Tells key bindings the mode.
    * </summary>
    */
    private void UpdateContext()
    {
        bool commands = IsOn && !VimModes.IsTyping(_mode) && !_input.WaitsForCharacter && _line is null;
        _context.SetValue(VimContextKeys.IsOn, IsOn);
        _context.SetValue(VimContextKeys.State, !IsOn ? null : StateName());
        _context.SetValue(VimContextKeys.TakesCommands, commands);
        _context.SetValue(VimContextKeys.IsVisual, commands && VimModes.IsVisual(_mode));
        _context.SetValue(VimContextKeys.HasCount, _input.IsTypingCount);
    }

    /**
    * <summary>
    * Names what the keys do now, for the conditions of key bindings.
    * </summary>
    * <returns>The name.</returns>
    */
    private string StateName()
    {
        return _line switch
        {
            { AwaitsRegister: true } => VimModes.WaitingForCharacter,
            SearchLine => VimModes.TypingSearch,
            not null => VimModes.TypingCommand,
            null => _input.WaitsForCharacter ? VimModes.WaitingForCharacter : VimModes.NameOf(_mode),
        };
    }
}
