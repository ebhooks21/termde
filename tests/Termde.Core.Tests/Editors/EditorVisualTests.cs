/**
* EditorVisualTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for what Vim's modes use of an editor: selections that cover the character
* under the cursor, whole lines, or a block, and what standard editing makes of them; edits
* placed by the caller; typing over text; and the report of what the user does.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.Notifications;
using Termde.Sdk.Configuration;
using Termde.Sdk.Text;
using Termde.Sdk.Threading;

namespace Termde.Core.Tests.Editors;

/**
* <summary>
* Tests for the part of <see cref="Editor"/> that Vim's modes use.
* </summary>
*/
public sealed class EditorVisualTests : IDisposable
{
    /** <summary>The buffers.</summary> */
    private readonly BufferManager _buffers;

    /** <summary>The editor under test, of the text "abcd\nef\nghij".</summary> */
    private readonly Editor _editor;

    /**
    * <summary>
    * Creates the editor.
    * </summary>
    */
    public EditorVisualTests()
    {
        Settings settings = new();
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            settings.Register(setting);
        }

        EventBus events = new(NullLogger<EventBus>.Instance);
        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        _buffers = new BufferManager(settings, notifications, events, new ImmediateLoop(), TimeProvider.System, NullLogger<BufferManager>.Instance);
        EditorBuffer buffer = _buffers.CreateUntitled();
        buffer.Text.Insert(0, "abcd\nef\nghij");
        _editor = new Editor(buffer, settings);
        _editor.SetSize(40, 10);
    }

    /** <inheritdoc/> */
    public void Dispose()
    {
        _editor.Dispose();
        _buffers.Dispose();
    }

    /**
    * <summary>
    * A Visual selection covers its cursor's character, whole lines, or a block's cells on
    * each line, and copies what it covers.
    * </summary>
    * <param name="anchor">Where it starts.</param>
    * <param name="active">Where its cursor is.</param>
    * <param name="kind">What it covers.</param>
    * <param name="text">The text covered.</param>
    */
    [Theory]
    [InlineData(1, 1, SelectionKind.Character, "b")]
    [InlineData(1, 2, SelectionKind.Character, "bc")]
    [InlineData(2, 1, SelectionKind.Character, "bc")]
    [InlineData(1, 5, SelectionKind.Character, "bcd\ne")]
    [InlineData(1, 9, SelectionKind.Block, "b\nf\nh")]
    [InlineData(2, 11, SelectionKind.Block, "cd\n\nij")]
    public void AVisualSelectionCoversItsCursorsCharacter(int anchor, int active, SelectionKind kind, string text)
    {
        _editor.SelectVisually(new Selection(anchor, active, kind));

        Assert.True(_editor.IsVisual);
        Assert.True(_editor.HasSelection);
        Assert.Equal(text, _editor.SelectedText);
    }

    /**
    * <summary>
    * Covering turns it into an ordinary selection of the same text, a block into one on each
    * line that reaches it.
    * </summary>
    */
    [Fact]
    public void CoveringKeepsTheTextSelected()
    {
        _editor.SelectVisually(new Selection(2, 11, SelectionKind.Block));

        _editor.CoverSelections();

        Assert.False(_editor.IsVisual);
        Assert.Equal([(2, 4), (10, 12)], _editor.Selections.Selections.Select(selection => (selection.Start, selection.End)));
        _editor.Type("X");
        Assert.Equal("abX\nef\nghX", _editor.Text.GetText());
    }

    /**
    * <summary>
    * A move extends a Visual selection, and an edit is made on what it covers and ends it.
    * </summary>
    */
    [Fact]
    public void MovesExtendItAndEditsEndIt()
    {
        _editor.SelectVisually(Selection.Caret(1));

        _editor.MoveCursor(CursorMove.Right);

        Assert.Equal("bc", _editor.SelectedText);
        _editor.DeleteLeft();
        Assert.Equal(("ad\nef\nghij", false), (_editor.Text.GetText(), _editor.IsVisual));
    }

    /**
    * <summary>
    * Edits are one undo step, and the selections go where the caller says, from their
    * changes; without edits, they only move.
    * </summary>
    */
    [Fact]
    public void EditsLandWhereTheCallerSays()
    {
        _editor.SetSelections(SelectionSet.Caret(3));

        _editor.Edit([TextEdit.Insert(0, "xx"), TextEdit.Delete(5, 3)], changes => SelectionSet.Caret(changes.MapOffset(8, OffsetBias.After)));

        Assert.Equal(("xxabcd\nghij", 7), (_editor.Text.GetText(), _editor.Selections.Primary.Active));
        Assert.True(_editor.Undo());
        Assert.Equal(("abcd\nef\nghij", 3), (_editor.Text.GetText(), _editor.Selections.Primary.Active));
        _editor.Edit([], _ => SelectionSet.Caret(1));
        Assert.Equal(1, _editor.Selections.Primary.Active);
    }

    /**
    * <summary>
    * Typing over replaces characters until the line's end, where it adds them.
    * </summary>
    */
    [Fact]
    public void TypingOverStopsAtTheLinesEnd()
    {
        _editor.SetSelections(SelectionSet.Caret(6));

        _editor.Overtype("X");
        _editor.Overtype("Y");

        Assert.Equal(("abcd\neXY\nghij", 8), (_editor.Text.GetText(), _editor.Selections.Primary.Active));
    }

    /**
    * <summary>
    * What the user does is reported as it starts, and can be done again elsewhere from the
    * reports, except where the cursor was moved to.
    * </summary>
    */
    [Fact]
    public void WhatIsDoneCanBeDoneAgain()
    {
        List<EditorAction> actions = [];
        _editor.SetSelections(SelectionSet.Caret(0));
        _editor.Acting += (_, action) => actions.Add(action);
        _editor.Type("x");
        _editor.Type("y");
        _editor.DeleteLeft();
        _editor.NewLine();
        _editor.InsertText("z");
        _editor.MoveCursor(CursorMove.DocumentEnd);
        EditorAction[] done = [.. actions];

        Assert.Equal(
            [
                new(EditorActionKind.Type, "x"),
                new(EditorActionKind.Type, "y"),
                new(EditorActionKind.DeleteLeft),
                new(EditorActionKind.NewLine),
                new(EditorActionKind.InsertText, "z"),
                new(EditorActionKind.Move),
            ],
            done);

        foreach (EditorAction action in done)
        {
            _editor.Perform(action);
        }

        Assert.Equal("x\nzabcd\nef\nghijx\nz", _editor.Text.GetText());
    }

    /**
    * <summary>
    * An editor loop that runs work at once.
    * </summary>
    */
    private sealed class ImmediateLoop : IEditorLoop
    {
        /** <inheritdoc/> */
        public void Post(Action work)
        {
            work();
        }
    }
}
