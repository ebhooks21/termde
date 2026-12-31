/**
* Workbench.Editors.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's editors: showing a buffer in the editor area (in the editor it
* already has, or a new one, with the keyboard in its text), closing a buffer's editor, which
* editor the editor area shows, publishing a snapshot when that editor changes, and where the
* text cursor shows (or in the find bar); typing and pasting into that editor, telling a
* double click from two clicks, and reporting the mouse selections and middle clicks the
* primary selection follows.
*/

using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The editors part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>The longest time between the presses of a double click, as most desktops have it.</summary> */
    public static readonly TimeSpan DoubleClickTime = TimeSpan.FromMilliseconds(500);

    /** <summary>The editor a mouse drag is selecting in; null when none is.</summary> */
    private Editor? _selecting;

    /** <summary>The last single click in an editor: the editor, the cell, and when; null after a double click.</summary> */
    private (Editor Editor, int Column, int Row, DateTimeOffset Time)? _lastClick;

    /** <summary>Whether editor changes wait for the caller to publish, as while laying out.</summary> */
    private bool _quiet;

    /** <summary>The way of editing in use; null for the editor's own.</summary> */
    private IEditorInput? _editorInput;

    /** <summary>The editor the editor area showed at the last publish.</summary> */
    private Editor? _lastActiveEditor;

    /**
    * <summary>
    * Raised after a snapshot in which the editor area shows a different editor than before,
    * or none: the new one, or null.
    * </summary>
    */
    public event EventHandler<Editor?>? ActiveEditorChanged;

    /**
    * <summary>
    * Raised when the left button is released after it selected text in an editor, by a drag
    * or a double click: the editor, whose primary selection holds the text.
    * </summary>
    */
    public event EventHandler<Editor>? MouseSelectionEnded;

    /**
    * <summary>
    * Raised when the middle button is pressed in an editor's text or gutter, where X11 and
    * Wayland applications paste the primary selection.
    * </summary>
    */
    public event EventHandler<EditorClick>? EditorMiddleClicked;

    /** <summary>The editor the editor area shows: its view on top, when that is an editor; null otherwise.</summary> */
    public Editor? ActiveEditor => _views[WorkbenchRegion.Editor] is [.., EditorOpenView top] ? top.Editor : null;

    /** <summary>Whether what the editor shows is held as <see cref="HoldsEditorView"/> says.</summary> */
    private bool _holdsEditorView;

    /** <summary>Whether something changed in the editor while it was held.</summary> */
    private bool _isEditorViewOld;

    /**
    * <summary>
    * Whether changes in the editor and its mode are shown only once this is false again, as
    * for a command that makes thousands of them one after another: a snapshot of the window
    * for each would take longer than the changes. Anything else is still shown at once.
    * </summary>
    */
    public bool HoldsEditorView
    {
        get => _holdsEditorView;
        set
        {
            _holdsEditorView = value;
            if (!value && _isEditorViewOld)
            {
                _isEditorViewOld = false;
                Publish();
            }
        }
    }

    /** <summary>The way of editing that takes keys before the editor types them, such as Vim's modes; null for typing. Setting it shows its mode.</summary> */
    public IEditorInput? EditorInput
    {
        get => _editorInput;
        set
        {
            _editorInput = value;
            Publish();
        }
    }

    /** <summary>Whether the mouse is extending a selection in an editor right now: it reaches the character under the pointer.</summary> */
    public bool IsDraggingSelection { get; private set; }

    /** <summary>The editors open in the editor area, in the order they were last shown, the one on top last.</summary> */
    public IReadOnlyList<Editor> Editors => [.. _views[WorkbenchRegion.Editor].OfType<EditorOpenView>().Select(view => view.Editor)];

    /**
    * <summary>
    * Shows a buffer in the editor area: puts its editor on top, making one the first time,
    * in a new tab after the others, and gives the editor area the focus.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The buffer's editor.</returns>
    */
    public Editor ShowBuffer(EditorBuffer buffer)
    {
        return ShowBuffer(buffer, EditorPlacement.OwnTab);
    }

    /**
    * <summary>
    * Shows a buffer in the editor area, with the focus there: a buffer with an editor comes
    * to the top in its tab. Otherwise its new editor goes in a new tab after the others, or,
    * for <see cref="EditorPlacement.ActiveTab"/>, in the tab on top in place of the editor it
    * shows, whose buffer stays open without a tab, as Vim's <c>:e</c> keeps it; a tab on top
    * that shows no editor, or none at all, gets a new tab.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <param name="placement">Where a new editor goes.</param>
    * <returns>The buffer's editor.</returns>
    */
    public Editor ShowBuffer(EditorBuffer buffer, EditorPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        int index = views.FindIndex(view => view is EditorOpenView open && open.Editor.Buffer == buffer);
        EditorOpenView shown;
        if (index >= 0)
        {
            shown = (EditorOpenView)views[index];
            views.RemoveAt(index);
            views.Add(shown);
        }
        else
        {
            shown = new EditorOpenView(MakeEditor(buffer));
            if (placement == EditorPlacement.ActiveTab && views is [.., EditorOpenView replaced])
            {
                // The new editor takes the tab's place first, so the editor area is never without one
                _tabs.Insert(_tabs.IndexOf(replaced), shown);
                views.Add(shown);
                Remove(views, views.Count - 2);
            }
            else
            {
                _tabs.Add(shown);
                views.Add(shown);
            }
        }

        _focus = WorkbenchRegion.Editor;
        _find.HasFocus = false;
        Publish();
        return shown.Editor;
    }

    /**
    * <summary>
    * Gives a buffer an editor in a new tab, behind the editor on top, unless it has one.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The buffer's editor.</returns>
    */
    public Editor AddEditor(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (Editors.FirstOrDefault(editor => editor.Buffer == buffer) is { } open)
        {
            return open;
        }

        EditorOpenView added = new(MakeEditor(buffer));
        _tabs.Add(added);
        _views[WorkbenchRegion.Editor].Insert(0, added);
        Publish();
        return added.Editor;
    }

    /**
    * <summary>
    * Makes an editor as large as the editor area.
    * </summary>
    * <param name="buffer">What it edits.</param>
    * <returns>The editor.</returns>
    */
    private Editor MakeEditor(EditorBuffer buffer)
    {
        Editor editor = new(buffer, _settings);
        CellRectangle content = _layout.Editor.Content;
        editor.SetSize(content.Width, EditorRows(content));
        editor.Changed += OnEditorChanged;
        return editor;
    }

    /**
    * <summary>
    * Closes a buffer's editor, if it has one.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>True when it had one.</returns>
    */
    public bool CloseEditor(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        int index = views.FindIndex(view => view is EditorOpenView open && open.Editor.Buffer == buffer);
        if (index < 0)
        {
            return false;
        }

        Remove(views, index);
        Publish();
        return true;
    }

    /**
    * <summary>
    * Stops listening to an editor and disposes it.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void Detach(Editor editor)
    {
        editor.Changed -= OnEditorChanged;
        editor.Dispose();
        if (_selecting == editor)
        {
            _selecting = null;
        }

        if (_lastClick?.Editor == editor)
        {
            _lastClick = null;
        }
    }

    /**
    * <summary>
    * The editor that takes typed and pasted text: the one the editor area shows, while the
    * editor area has the focus, the keyboard is not in the find bar, and no menu or dialog is
    * open (<see cref="EditorTextFocusKey"/>).
    * </summary>
    */
    public Editor? TypingEditor => EditorAreaTakesKeys ? ActiveEditor : null;

    /**
    * <summary>
    * Whether keys go to the editor area, with an editor in it or none: it has the focus, the
    * keyboard is not in the find bar, and no menu or dialog is open.
    * </summary>
    */
    public bool EditorAreaTakesKeys => !IsMenuOpen && !IsDialogOpen && _focus == WorkbenchRegion.Editor && !IsFindFocused;

    /**
    * <summary>
    * Types the text of a key without a binding into the editor that takes it.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void TypeInEditor(string text)
    {
        TypingEditor?.Type(text);
    }

    /**
    * <summary>
    * Inserts pasted text into the editor that takes it, exactly as pasted, as one undo step,
    * where its way of editing puts it.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void PasteInEditor(string text)
    {
        if (EditorAreaTakesKeys && _editorInput?.Paste(ActiveEditor, text) is not true)
        {
            ActiveEditor?.InsertText(text);
        }
    }

    /**
    * <summary>
    * Answers a left press in an editor's text: a second press on the same cell soon after the
    * first selects the word there, and any other places the cursor and starts a drag.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="column">The cell's column, from the editor's left edge.</param>
    * <param name="row">The cell's row, from the editor's top.</param>
    */
    private void PressEditor(Editor editor, int column, int row)
    {
        DateTimeOffset now = _time.GetUtcNow();
        _selecting = editor;
        if (_lastClick is { } last && last.Editor == editor && last.Column == column && last.Row == row && now - last.Time <= DoubleClickTime)
        {
            _lastClick = null;
            editor.SelectWordAt(column, row);
            return;
        }

        _lastClick = (editor, column, row, now);
        editor.Click(column, row);
    }

    /**
    * <summary>
    * Extends the selection in an editor to the cell the mouse was dragged to.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="column">The cell's column, from the editor's left edge.</param>
    * <param name="row">The cell's row, from the editor's top.</param>
    */
    private void DragInEditor(Editor editor, int column, int row)
    {
        IsDraggingSelection = true;
        try
        {
            editor.DragTo(column, row);
        }
        finally
        {
            IsDraggingSelection = false;
        }
    }

    /**
    * <summary>
    * Publishes a snapshot when the editor the editor area shows changes, unless the caller
    * publishes.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnEditorChanged(object? sender, EventArgs e)
    {
        if (!_quiet && sender == ActiveEditor)
        {
            RefreshEditorInput();
        }
    }

    /**
    * <summary>
    * Shows the way of editing's mode as it is now.
    * </summary>
    */
    public void RefreshEditorInput()
    {
        if (_holdsEditorView)
        {
            _isEditorViewOld = true;
            return;
        }

        Publish();
    }

    /**
    * <summary>
    * Raises <see cref="ActiveEditorChanged"/> when the editor the editor area shows is not
    * the one it showed at the last publish.
    * </summary>
    */
    private void RaiseActiveEditorChanged()
    {
        Editor? active = ActiveEditor;
        if (active != _lastActiveEditor)
        {
            _lastActiveEditor = active;
            ActiveEditorChanged?.Invoke(this, active);
        }
    }

    /**
    * <summary>
    * Where the text cursor shows: in the find bar's field, or on its part, while the keyboard
    * is in the bar; in the command line while a line is typed there; otherwise on the primary
    * cursor of the editor the editor area shows, while the cursor is in view. The last two
    * need the editor area to have the focus, and no menu open.
    * </summary>
    * <returns>The cursor, in the window's cells; null to hide it.</returns>
    */
    private CursorView? BuildCursor()
    {
        if (IsFindFocused)
        {
            return _find.Cursor is { } place ? new CursorView(place.Column, place.Row, CursorShape.Bar, Blinking: true) : null;
        }

        if (IsMenuOpen || _focus != WorkbenchRegion.Editor)
        {
            return null;
        }

        if (_commandLineCursor is { } typed)
        {
            return new CursorView(typed, _layout.CommandLine.Bounds.Y, CursorShape.Bar, Blinking: true);
        }

        if (ActiveEditor is not { } editor || editor.GetCursorCell() is not { } cell)
        {
            return null;
        }

        CellRectangle content = _layout.Editor.Content;
        EditorOptions options = editor.Options;
        return new CursorView(content.X + cell.Column, content.Y + cell.Row, _editorInput?.View.CursorShape ?? options.CursorShape, options.CursorBlinking);
    }
}
