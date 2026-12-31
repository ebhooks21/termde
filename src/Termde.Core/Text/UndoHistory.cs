/**
* UndoHistory.cs
* Author: Eric Hooks, 2026
* Purpose: A buffer's undo and redo: every edit of the buffer is recorded, transactions group
* edits into one step (a command, or a whole Vim insert session), consecutive typing can merge
* into one step (even over a cursor that moved as part of the typing), undo and redo put back
* the exact earlier text and give the selections to restore, a save point tells whether the
* text is modified, and a reload's edits and its save point are recorded as one change, so the
* text never seems modified on the way.
*/

using Termde.Sdk.Text;

namespace Termde.Core.Text;

/**
* <summary>
* What an undo or redo did.
* </summary>
* <param name="Changes">The changes it made to the text, as an edit's.</param>
* <param name="Selections">The selections to restore in the editor that asked for it, or null when the step did not record them (the editor keeps its own, which followed the changes).</param>
*/
public sealed record UndoResult(TextChangeSet Changes, SelectionSet? Selections)
{
    /** <summary>The selections from before the step, whether it was undone or redone, in the text before it; null when the step did not record them. Vim puts the cursor back by them both ways.</summary> */
    public SelectionSet? SelectionsBefore { get; init; }
}

/**
* <summary>
* The undo history of one buffer, shared by every editor of it. It records every edit of the
* buffer as it is reported: edits made inside a transaction become one step, and edits made
* outside one are a step each. The history is linear: an edit after an undo drops the steps
* that could have been redone. Like the buffer, it belongs to the thread that edits it.
* </summary>
*/
public sealed class UndoHistory : IDisposable
{
    /** <summary>From how many ranges on a step's newest ones wait to be composed with the others.</summary> */
    private const int ManyRanges = 64;

    /** <summary>How many steps are kept unless asked otherwise, as in Vim.</summary> */
    public const int DefaultLimit = 1000;

    /** <summary>How many recent versions of the text are remembered, so a save of one can be matched to its step.</summary> */
    private const int RememberedVersions = 128;

    /** <summary>The steps that can be undone, the most recent last.</summary> */
    private readonly List<UndoStep> _undo = [];

    /** <summary>The steps that can be redone, the most recently undone last.</summary> */
    private readonly List<UndoStep> _redo = [];

    /** <summary>Recent versions of the text, each with the state of the history it was in.</summary> */
    private readonly Queue<(long Version, long State)> _versions = new();

    /** <summary>The step the open transaction is building, or null when none is open.</summary> */
    private UndoStep? _pending;

    /** <summary>How many transactions are open, one inside another.</summary> */
    private int _depth;

    /** <summary>Whether an undo or redo is putting back text, which is not recorded.</summary> */
    private bool _restoring;

    /** <summary>Whether the next step starts anew instead of merging with the last.</summary> */
    private bool _break;

    /** <summary>The selections undo restores for the open group, instead of those its first step recorded; null for those.</summary> */
    private SelectionSet? _groupSelections;

    /** <summary>Identifies the open group, whose steps become one; null when none is open.</summary> */
    private object? _group;

    /** <summary>The next step's id; each state of the text the history can return to has an id.</summary> */
    private long _nextId = 1;

    /** <summary>The state before the oldest step kept: the loaded text, until old steps are dropped.</summary> */
    private long _baseState;

    /** <summary>The state that was saved, or -1 when no state the history can reach was.</summary> */
    private long _savedState;

    /** <summary>How many steps are kept.</summary> */
    private int _limit;

    /** <summary>Whether the history stopped recording.</summary> */
    private bool _disposed;

    /** <summary>How many changes of the history are running, one inside another; <see cref="Changed"/> waits for the outermost to end.</summary> */
    private int _updating;

    /**
    * <summary>
    * Starts recording a buffer's edits. Its text now counts as saved.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="limit">How many steps to keep; older ones are dropped.</param>
    * <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    */
    public UndoHistory(TextBuffer buffer, int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Buffer = buffer;
        _limit = limit;
        RememberVersion();
        buffer.Changed += OnBufferChanged;
    }

    /** <summary>Raised when <see cref="CanUndo"/>, <see cref="CanRedo"/>, or <see cref="IsModified"/> changes.</summary> */
    public event EventHandler? Changed;

    /** <summary>The buffer.</summary> */
    public TextBuffer Buffer { get; }

    /** <summary>How many steps are kept; lowering it drops the oldest steps.</summary> */
    public int Limit
    {
        get => _limit;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _limit = value;
            Update(Trim);
        }
    }

    /** <summary>Whether there is a step to undo.</summary> */
    public bool CanUndo => _undo.Count > 0;

    /** <summary>Whether there is a step to redo.</summary> */
    public bool CanRedo => _redo.Count > 0;

    /** <summary>How many steps can be undone.</summary> */
    public int UndoCount => _undo.Count;

    /** <summary>How many steps can be redone.</summary> */
    public int RedoCount => _redo.Count;

    /** <summary>Whether a transaction is open.</summary> */
    public bool InTransaction => _depth > 0;

    /** <summary>Whether the text differs from the saved text: it is not at the step that was saved, or an open transaction changed it.</summary> */
    public bool IsModified => CurrentState != _savedState || _pending?.Ranges.Count > 0;

    /** <summary>The id of the state the text is in: after the last step that can be undone.</summary> */
    private long CurrentState => _undo.Count > 0 ? _undo[^1].Id : _baseState;

    /**
    * <summary>
    * Opens a transaction: edits until it ends become one step. A transaction opened inside
    * another joins it. With a merge key, the step merges into the last one when that has the
    * same key and nothing came between them: no other step, undo, redo, save, or
    * <see cref="Break"/>, and the selections did not move (the step's selections before are
    * the last one's after). Typing uses this to make a run of characters one step.
    * </summary>
    * <param name="selections">The editor's selections before the edits, restored by undo; null when there are none to restore.</param>
    * <param name="mergeKey">The kind of edit for merging, such as "type"; null never merges.</param>
    * <returns>The transaction, to complete or dispose of when the edits are done.</returns>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public UndoTransaction Begin(SelectionSet? selections = null, string? mergeKey = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_depth == 0)
        {
            _pending = new UndoStep { SelectionsBefore = _groupSelections ?? selections, MergeKey = mergeKey, Group = _group };
        }
        else if (_pending!.Ranges.Count == 0 && _pending.SelectionsBefore is null)
        {
            _pending.SelectionsBefore = selections;
        }

        _depth++;
        return new UndoTransaction(this);
    }

    /**
    * <summary>
    * Makes the next step start anew, even if it could merge with the last one.
    * </summary>
    */
    public void Break()
    {
        _break = true;
    }

    /**
    * <summary>
    * Opens a group: every step from now until <see cref="EndGroup"/> becomes one, whatever
    * comes between them, as everything typed in one stay in Vim's Insert mode is. Unlike a
    * transaction, which must end before anything else is done with the history, a group may
    * stay open while the user works: the text can be saved, and undone, meanwhile. A step
    * after the text was saved does not join the one that was saved, so undo can return to
    * the saved text, and <see cref="RecordSaved"/> keeps a step of its own. A group already
    * open ends.
    * </summary>
    * <param name="selections">The selections undo restores, when the cursor moves before the first edit; null for those the first step records.</param>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public void BeginGroup(SelectionSet? selections = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _groupSelections = selections;
        _group = new object();
        _break = true;
    }

    /**
    * <summary>
    * Ends the open group, if one is: the next step starts anew.
    * </summary>
    */
    public void EndGroup()
    {
        if (_group is not null)
        {
            // Many edits may have come back to the text they started with
            if (_undo.Count > 0 && _undo[^1] is { } last && last.Group == _group && last.Id != _savedState && last.Ranges.Count == 0)
            {
                Update(() =>
                {
                    _undo.RemoveAt(_undo.Count - 1);
                    RememberVersion();
                });
            }

            _group = null;
            _groupSelections = null;
            _break = true;
        }
    }

    /**
    * <summary>
    * Moves the selections the last step ends with, for cursors that moved without an edit
    * as part of the same typing, such as typing over a closing bracket the editor added: a
    * step after it may still merge into the last one, and redo puts the cursors where they
    * moved to. Nothing changes unless the last step ends with the selections they moved
    * from, and nothing came between.
    * </summary>
    * <param name="from">The selections before the move.</param>
    * <param name="to">The selections after it.</param>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public void MoveSelectionsAfter(SelectionSet from, SelectionSet to)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (_break || _depth > 0 || _undo.Count == 0)
        {
            return;
        }

        UndoStep last = _undo[^1];
        if (last.SelectionsAfter is { } after && after.Equals(from))
        {
            last.SelectionsAfter = to;
        }
    }

    /**
    * <summary>
    * Undoes the last step: puts back the text from before it, sharing that text's tree.
    * </summary>
    * <returns>What the undo did, or null when there was nothing to undo.</returns>
    * <exception cref="InvalidOperationException">A transaction is open.</exception>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public UndoResult? Undo()
    {
        CheckCanRestore();
        if (_undo.Count == 0)
        {
            return null;
        }

        UndoStep step = _undo[^1];
        TextChangeSet changes = Restore(step.Before!, [.. step.Ranges.Select(range => new RestoreRange(range.NewStart, range.NewEnd, range.OldStart, range.OldEnd))], () =>
        {
            _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(step);
        });
        return new UndoResult(changes, step.SelectionsBefore) { SelectionsBefore = step.SelectionsBefore };
    }

    /**
    * <summary>
    * Redoes the last step undone: puts back the text from after it, sharing that text's tree.
    * </summary>
    * <returns>What the redo did, or null when there was nothing to redo.</returns>
    * <exception cref="InvalidOperationException">A transaction is open.</exception>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public UndoResult? Redo()
    {
        CheckCanRestore();
        if (_redo.Count == 0)
        {
            return null;
        }

        UndoStep step = _redo[^1];
        TextChangeSet changes = Restore(step.After!, [.. step.Ranges.Select(range => new RestoreRange(range.OldStart, range.OldEnd, range.NewStart, range.NewEnd))], () =>
        {
            _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(step);
            Trim();
        });
        return new UndoResult(changes, step.SelectionsAfter) { SelectionsBefore = step.SelectionsBefore };
    }

    /**
    * <summary>
    * Records that a version of the text was saved, so the text is not modified while it is
    * at that version's step. The saved snapshot may be older than the current text, for a
    * save that finished while editing went on; a version made inside a transaction, or one
    * too old to be remembered, leaves the text modified until the next save.
    * </summary>
    * <param name="saved">The snapshot that was saved.</param>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public void MarkSaved(ITextSnapshot saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ObjectDisposedException.ThrowIf(_disposed, this);
        Update(() =>
        {
            _savedState = -1;
            foreach ((long version, long state) in _versions)
            {
                if (version == saved.Version)
                {
                    _savedState = state;
                }
            }

            _break = true;
        });
    }

    /**
    * <summary>
    * Records edits as one step whose text is the saved text, as reloading a file does. The
    * edits, the step, and the save point are one change of the history, so
    * <see cref="Changed"/> is raised once at most, and the text never counts as modified on
    * the way. Inside an open transaction the edits join it, and the text stays modified until
    * the next save, as with <see cref="MarkSaved"/>.
    * </summary>
    * <param name="edit">Makes the edits; when it makes none, only the save point moves to the text as it is.</param>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public void RecordSaved(Action edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ObjectDisposedException.ThrowIf(_disposed, this);
        Update(() =>
        {
            using (Begin())
            {
                if (_depth == 1)
                {
                    _pending!.Group = null;
                }

                edit();
            }

            MarkSaved(Buffer.Current);
        });
    }

    /**
    * <summary>
    * Forgets the save point: no step of the history is what the file holds any more, as when
    * the file was deleted or changed on disk and the text was kept. The text is modified,
    * whatever is undone or redone, until the next <see cref="MarkSaved"/>.
    * </summary>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    public void ClearSavePoint()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Update(() =>
        {
            _savedState = -1;
            _break = true;
        });
    }

    /**
    * <summary>
    * Stops recording the buffer's edits.
    * </summary>
    */
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            Buffer.Changed -= OnBufferChanged;
        }
    }

    /**
    * <summary>
    * Ends a transaction: the outermost one's end records its step.
    * </summary>
    * <param name="selections">The editor's selections after the edits, restored by redo; null to keep those given before.</param>
    */
    internal void End(SelectionSet? selections)
    {
        UndoStep pending = _pending!;
        if (selections is not null)
        {
            pending.SelectionsAfter = selections;
        }

        _depth--;
        if (_depth == 0)
        {
            Update(() =>
            {
                _pending = null;
                Push(pending);
            });
        }
    }

    /**
    * <summary>
    * Records an edit of the buffer in the open transaction, or as a step of its own.
    * </summary>
    * <param name="sender">The buffer.</param>
    * <param name="changes">The edit's changes.</param>
    */
    private void OnBufferChanged(object? sender, TextChangeSet changes)
    {
        if (_restoring)
        {
            return;
        }

        Update(() =>
        {
            UndoStep step = _pending ?? new UndoStep { SelectionsBefore = _groupSelections, Group = _group };
            step.Before ??= (TextSnapshot)changes.Before;
            step.After = (TextSnapshot)changes.After;
            step.Ranges = ChangeRanges.Compose(step.Ranges, ChangeRanges.FromChanges(changes));
            if (_pending is null)
            {
                Push(step);
            }
        });
    }

    /**
    * <summary>
    * Adds a finished step: merged into the last one when it may be, dropped when it changed
    * nothing. Any step that could be redone is dropped.
    * </summary>
    * <param name="step">The step.</param>
    */
    private void Push(UndoStep step)
    {
        if (step.Before is not null)
        {
            step.Ranges = ChangeRanges.WithoutUnchanged(step.Ranges, step.Before, step.After!);
        }

        if (step.Ranges.Count > 0)
        {
            _redo.Clear();
            if (CanMerge(step))
            {
                UndoStep last = _undo[^1];
                _undo.RemoveAt(_undo.Count - 1);
                List<ChangeRange> added = step.Ranges;
                step = new UndoStep
                {
                    Before = last.Before,
                    After = step.After,
                    SelectionsBefore = last.SelectionsBefore,
                    SelectionsAfter = step.SelectionsAfter ?? last.SelectionsAfter,
                    MergeKey = last.MergeKey,
                    Group = last.Group,
                };
                step.Follow(last, added);
            }

            // A merged step gets a new id: the text it leads to is not the one the last step led to
            if (step.HasRanges)
            {
                step.Id = _nextId++;
                _undo.Add(step);
                Trim();
            }

            _break = false;
        }

        RememberVersion();
    }

    /**
    * <summary>
    * Whether a step may merge into the last one: both are of one group (see
    * <see cref="BeginGroup"/>), or they are alike (see <see cref="Begin"/>); never into the
    * step that was saved, so undo can return to the saved text.
    * </summary>
    * <param name="step">The step.</param>
    * <returns>True when it may.</returns>
    */
    private bool CanMerge(UndoStep step)
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        UndoStep last = _undo[^1];
        if (step.Group is not null && last.Group == step.Group)
        {
            return last.Id != _savedState;
        }

        if (_break || step.MergeKey is null)
        {
            return false;
        }

        return last.MergeKey == step.MergeKey
            && last.Id != _savedState
            && (last.SelectionsAfter is null || step.SelectionsBefore is null || last.SelectionsAfter.Equals(step.SelectionsBefore));
    }

    /**
    * <summary>
    * Puts back a text through the buffer, without recording it, and moves the step between
    * the lists.
    * </summary>
    * <param name="target">The text to put back.</param>
    * <param name="ranges">Where the current text and the target differ.</param>
    * <param name="move">Moves the step from one list to the other.</param>
    * <returns>The changes the buffer reported.</returns>
    */
    private TextChangeSet Restore(TextSnapshot target, List<RestoreRange> ranges, Action move)
    {
        TextChangeSet changes = null!;
        Update(() =>
        {
            _restoring = true;
            try
            {
                changes = Buffer.Restore(target, ranges);
            }
            finally
            {
                _restoring = false;
            }

            move();
            _break = true;
            RememberVersion();
        });
        return changes;
    }

    /**
    * <summary>
    * Checks that an undo or redo may run.
    * </summary>
    * <exception cref="InvalidOperationException">A transaction is open.</exception>
    * <exception cref="ObjectDisposedException">The history was disposed.</exception>
    */
    private void CheckCanRestore()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_depth > 0)
        {
            throw new InvalidOperationException("Undo and redo cannot run while a transaction is open.");
        }
    }

    /**
    * <summary>
    * Drops the oldest steps beyond the limit; the state before the oldest step kept becomes
    * the one undo stops at.
    * </summary>
    */
    private void Trim()
    {
        int excess = _undo.Count - _limit;
        if (excess > 0)
        {
            _baseState = _undo[excess - 1].Id;
            _undo.RemoveRange(0, excess);
        }
    }

    /**
    * <summary>
    * Remembers the buffer's current version with the state it is in, outside transactions.
    * </summary>
    */
    private void RememberVersion()
    {
        _versions.Enqueue((Buffer.Version, CurrentState));
        if (_versions.Count > RememberedVersions)
        {
            _versions.Dequeue();
        }
    }

    /**
    * <summary>
    * Runs a change of the history and raises <see cref="Changed"/> when what it reports changed.
    * A change made inside another, such as an edit recorded while <see cref="RecordSaved"/>
    * runs, is reported with the outer one, once it has ended.
    * </summary>
    * <param name="change">The change.</param>
    */
    private void Update(Action change)
    {
        (bool CanUndo, bool CanRedo, bool IsModified) before = (CanUndo, CanRedo, IsModified);
        _updating++;
        try
        {
            change();
        }
        finally
        {
            _updating--;
        }

        if (_updating == 0 && before != (CanUndo, CanRedo, IsModified))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /**
    * <summary>
    * One step of the history, or the step an open transaction is building.
    * </summary>
    */
    private sealed class UndoStep
    {
        /** <summary>The step's id, the id of the state it leads to.</summary> */
        public long Id { get; set; }

        /** <summary>The text before the step; null until it records an edit.</summary> */
        public TextSnapshot? Before { get; set; }

        /** <summary>The text after the step.</summary> */
        public TextSnapshot? After { get; set; }

        /** <summary>The ranges, but for those in <see cref="_newest"/>.</summary> */
        private List<ChangeRange> _ranges = [];

        /** <summary>What the newest edits of a step with many ranges changed after that, not yet composed with the others.</summary> */
        private List<ChangeRange> _newest = [];

        /** <summary>Where the texts before and after differ.</summary> */
        public List<ChangeRange> Ranges
        {
            get
            {
                if (_newest.Count > 0)
                {
                    _ranges = ChangeRanges.WithoutUnchanged(ChangeRanges.Compose(_ranges, _newest), Before!, After!);
                    _newest = [];
                }

                return _ranges;
            }

            set => (_ranges, _newest) = (value, []);
        }

        /** <summary>Whether there are ranges, without composing them: many that all turn out to have changed nothing count until they are composed.</summary> */
        public bool HasRanges => _ranges.Count > 0 || _newest.Count > 0;

        /** <summary>The selections to restore on undo.</summary> */
        public SelectionSet? SelectionsBefore { get; set; }

        /** <summary>The selections to restore on redo.</summary> */
        public SelectionSet? SelectionsAfter { get; set; }

        /** <summary>The kind of edit for merging, or null.</summary> */
        public string? MergeKey { get; init; }

        /** <summary>The group the step was made in, or null.</summary> */
        public object? Group { get; set; }

        /**
        * <summary>
        * Takes the ranges of the step this one merges into, and those of the edits added to
        * it. Composing goes through all of them, so with many it waits until enough are new:
        * thousands of edits in one group would otherwise take time with the square of their number.
        * </summary>
        * <param name="last">The step this one goes on from.</param>
        * <param name="added">What the edits after it changed.</param>
        */
        public void Follow(UndoStep last, List<ChangeRange> added)
        {
            _ranges = last._ranges;
            _newest = ChangeRanges.Compose(last._newest, added);
            if (_ranges.Count < ManyRanges || (long)_newest.Count * _newest.Count > _ranges.Count)
            {
                _ = Ranges;
            }
        }
    }
}

/**
* <summary>
* An open undo transaction: the edits made until it ends become one step. Complete it with
* the selections after the edits, or dispose of it to end it without them.
* </summary>
*/
public sealed class UndoTransaction : IDisposable
{
    /** <summary>The history.</summary> */
    private readonly UndoHistory _history;

    /** <summary>Whether the transaction ended.</summary> */
    private bool _ended;

    /**
    * <summary>
    * Creates the handle of an open transaction.
    * </summary>
    * <param name="history">The history it belongs to.</param>
    */
    internal UndoTransaction(UndoHistory history)
    {
        _history = history;
    }

    /**
    * <summary>
    * Ends the transaction, recording the editor's selections after its edits for redo.
    * </summary>
    * <param name="selections">The selections after the edits.</param>
    * <exception cref="InvalidOperationException">The transaction already ended.</exception>
    */
    public void Complete(SelectionSet? selections)
    {
        if (_ended)
        {
            throw new InvalidOperationException("The undo transaction already ended.");
        }

        _ended = true;
        _history.End(selections);
    }

    /**
    * <summary>
    * Ends the transaction if it was not completed.
    * </summary>
    */
    public void Dispose()
    {
        if (!_ended)
        {
            _ended = true;
            _history.End(null);
        }
    }
}
