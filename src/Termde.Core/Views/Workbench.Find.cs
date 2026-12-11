/**
* Workbench.Find.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's find bar: opening it on the editor the editor area shows, with what
* to find taken from the selection or the word at the cursor, and closing it; typing, pasting,
* and editing in its fields, finding as the query changes; its toggles, finding the next and
* previous match, and replacing; the keyboard moving through its parts; the mouse on it; its
* context keys; and its place in the snapshot, across the editor area's last rows.
*/

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The find bar part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>Context key: the find bar is open and the editor area shows an editor under it.</summary> */
    public const string FindOpenKey = "findOpen";

    /** <summary>Context key: the keyboard is in the find bar (the editor area has the focus, and no menu or dialog is open).</summary> */
    public const string FindFocusKey = "findFocus";

    /** <summary>Context key: the part of the find bar the keyboard is on, such as <c>query</c> or <c>matchCase</c> (<see cref="FindBar.PartIds"/>); empty while it is not in the bar.</summary> */
    public const string FindPartKey = "findPart";

    /** <summary>Context key: the keyboard is in one of the find bar's text fields.</summary> */
    public const string FindFieldFocusKey = "findFieldFocus";

    /** <summary>The find bar.</summary> */
    private readonly FindBar _find = new();

    /** <summary>The find bar's state, which the commands and tests read.</summary> */
    public FindBar FindBar => _find;

    /** <summary>Whether the find bar shows: it is open and the editor area shows an editor.</summary> */
    private bool IsFindShown => _find.IsOpen && ActiveEditor is not null;

    /** <summary>Whether the keyboard is in the find bar: it shows and has it, the editor area has the focus, and no menu or dialog is open.</summary> */
    private bool IsFindFocused => IsFindShown && _find.HasFocus && _focus == WorkbenchRegion.Editor && !IsMenuOpen && !IsDialogOpen;

    /**
    * <summary>
    * Opens the find bar on the editor the editor area shows, with the keyboard in it, and
    * selects the match nearest the cursor. Unless the keyboard was in the bar already, what
    * to find comes from the selection, when it is within a line, or from the word at the
    * cursor (escaped for a regular expression), as VS Code seeds it; otherwise the last query
    * stays. The query is selected, so typing replaces it.
    * </summary>
    * <param name="replace">True to show the replacement's row too, with the keyboard in it when there is something to find.</param>
    * <returns>True when the editor area shows an editor to find in.</returns>
    */
    public bool OpenFind(bool replace)
    {
        if (ActiveEditor is not { } editor)
        {
            return false;
        }

        if (!IsFindFocused && Seed(editor) is { } seed)
        {
            _find.Query.SetText(_find.IsRegex ? Regex.Escape(seed) : seed);
        }

        int rows = _find.Rows;
        FindBarPart part = replace && _find.Query.Text.Length > 0 ? FindBarPart.Replacement : FindBarPart.Query;
        _find.Open(replace, part);
        _find.Query.SelectAll();
        if (part == FindBarPart.Replacement)
        {
            _find.Replacement.SelectAll();
        }

        _focus = WorkbenchRegion.Editor;
        Quietly(() =>
        {
            if (rows != _find.Rows)
            {
                ResizeEditors();
            }

            _find.UpdateSearch();
            editor.FindNearest(_find.Search);
        });
        return true;
    }

    /**
    * <summary>
    * Closes the find bar, giving the keyboard back to the editor's text; the matches stop
    * showing, and the editors let go of what finding kept. The query, replacement, and
    * toggles stay for the next time.
    * </summary>
    * <returns>True when the bar was open.</returns>
    */
    public bool CloseFind()
    {
        if (!_find.IsOpen)
        {
            return false;
        }

        _find.Close();
        Quietly(() =>
        {
            ResizeEditors();
            foreach (Editor editor in Editors)
            {
                editor.EndFind();
            }
        });
        return true;
    }

    /**
    * <summary>
    * Selects the next or the previous match in the editor the editor area shows, going around
    * at the text's ends, as F3 and Enter in the find field do. With the bar closed, it opens
    * without taking the keyboard, finding what the selection or the word at the cursor
    * holds when there is no query yet; with nothing to find, it opens with the keyboard in
    * it instead.
    * </summary>
    * <param name="backward">True for the previous match.</param>
    * <returns>True when a match was selected.</returns>
    */
    public bool FindNextMatch(bool backward = false)
    {
        if (ActiveEditor is not { } editor)
        {
            return false;
        }

        if (!_find.IsOpen && _find.Query.Text.Length == 0 && Seed(editor) is { } seed)
        {
            _find.Query.SetText(_find.IsRegex ? Regex.Escape(seed) : seed);
        }

        if (_find.Query.Text.Length == 0)
        {
            OpenFind(_find.IsOpen && _find.ShowsReplace);
            return false;
        }

        bool found = false;
        Quietly(() =>
        {
            if (!_find.IsOpen)
            {
                _find.Open(replace: false, FindBarPart.Query);
                _find.HasFocus = false;
                ResizeEditors();
            }

            _find.UpdateSearch();
            found = backward ? editor.FindPrevious(_find.Search) : editor.FindNext(_find.Search);
        });
        return found;
    }

    /**
    * <summary>
    * Turns a toggle of the find bar on or off, and finds again from the selection.
    * </summary>
    * <param name="toggle">The toggle: <see cref="FindBarPart.MatchCase"/>, <see cref="FindBarPart.WholeWord"/>, or <see cref="FindBarPart.Regex"/>.</param>
    * <returns>True when the bar shows, so the toggle could change.</returns>
    */
    public bool ToggleFind(FindBarPart toggle)
    {
        if (!IsFindShown)
        {
            return false;
        }

        Quietly(() =>
        {
            _find.Toggle(toggle);
            ActiveEditor?.FindNearest(_find.Search);
        });
        return true;
    }

    /**
    * <summary>
    * Moves the keyboard to the next or previous part of the find bar, going around.
    * </summary>
    * <param name="delta">1 for the next, -1 for the one before.</param>
    * <returns>True when the keyboard was in the bar.</returns>
    */
    public bool MoveFindFocus(int delta)
    {
        if (!IsFindFocused)
        {
            return false;
        }

        _find.MoveFocus(delta);
        Publish();
        return true;
    }

    /**
    * <summary>
    * Edits the find bar's field the keyboard is in, finding again when the query changes.
    * </summary>
    * <param name="edit">The edit.</param>
    * <returns>True when the field changed.</returns>
    */
    public bool EditFindText(TextFieldEdit edit)
    {
        if (!IsFindFocused || _find.FocusedField is not { } field)
        {
            return false;
        }

        bool changed = edit switch
        {
            TextFieldEdit.CursorLeft => field.Move(right: false),
            TextFieldEdit.CursorRight => field.Move(right: true),
            TextFieldEdit.CursorStart => field.MoveToEdge(end: false),
            TextFieldEdit.CursorEnd => field.MoveToEdge(end: true),
            TextFieldEdit.DeleteLeft => field.Delete(after: false),
            TextFieldEdit.DeleteRight => field.Delete(after: true),
            _ => false,
        };
        if (changed)
        {
            AfterFindEdit();
        }

        return changed;
    }

    /**
    * <summary>
    * Puts text in the find bar's field the keyboard is in, as a paste: without the line break
    * it ends with, and with the others made spaces.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>True when the keyboard is in one of the bar's fields.</returns>
    */
    public bool PasteIntoFind(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!IsFindFocused || _find.FocusedField is not { } field)
        {
            return false;
        }

        if (field.Insert(text.TrimEnd('\r', '\n')))
        {
            AfterFindEdit();
        }

        return true;
    }

    /**
    * <summary>
    * Replaces the selected match with the replacement and selects the next match, or, when
    * the selection is not a match, selects the next one.
    * </summary>
    * <returns>True when a match was replaced.</returns>
    */
    public bool ReplaceMatch()
    {
        if (!IsFindShown || ActiveEditor is not { } editor)
        {
            return false;
        }

        bool replaced = false;
        Quietly(() =>
        {
            _find.UpdateSearch();
            replaced = editor.Replace(_find.Search, _find.Replacement.Text);
        });
        return replaced;
    }

    /**
    * <summary>
    * Replaces every match in the editor the editor area shows, as one undo step.
    * </summary>
    * <returns>How many matches were replaced.</returns>
    */
    public int ReplaceAllMatches()
    {
        if (!IsFindShown || ActiveEditor is not { } editor)
        {
            return 0;
        }

        int count = 0;
        Quietly(() =>
        {
            _find.UpdateSearch();
            count = editor.ReplaceAll(_find.Search, _find.Replacement.Text);
        });
        return count;
    }

    /**
    * <summary>
    * Types text into the find bar's field the keyboard is in.
    * </summary>
    * <param name="text">The text.</param>
    */
    private void TypeInFind(string text)
    {
        if (_find.FocusedField is { } field && field.Insert(text))
        {
            AfterFindEdit();
        }
    }

    /**
    * <summary>
    * Follows an edit of a find bar field: when the query changed, finds again from the
    * selection, so the match grows with the query; then publishes.
    * </summary>
    */
    private void AfterFindEdit()
    {
        Quietly(() =>
        {
            if (_find.UpdateSearch())
            {
                ActiveEditor?.FindNearest(_find.Search);
            }
        });
    }

    /**
    * <summary>
    * Answers a left press on the find bar: in a field, the keyboard goes there with its
    * cursor at the cell; a toggle flips; a button presses, the close button closing the bar;
    * the keyboard stays in the bar, in the query's field after a toggle or a button.
    * </summary>
    * <param name="bar">The bar as last drawn.</param>
    * <param name="column">The column pressed.</param>
    * <param name="row">The row pressed.</param>
    */
    private void PressFind(FindBarView bar, int column, int row)
    {
        _find.HasFocus = true;
        if (bar.Fields.FirstOrDefault(field => field.Row == row && column >= field.Column && column < field.Column + field.Width) is { } pressed)
        {
            FindBarPart part = pressed.Id == FindBar.PartIds[FindBarPart.Query] ? FindBarPart.Query : FindBarPart.Replacement;
            _find.Focus(part);
            (part == FindBarPart.Query ? _find.Query : _find.Replacement).MoveToCell(column - pressed.Column);
            Publish();
            return;
        }

        if (bar.Buttons.FirstOrDefault(button => button.Row == row && column >= button.Column && column < button.Right) is not { } clicked)
        {
            Publish();
            return;
        }

        if (clicked.Id == FindBar.CloseId)
        {
            CloseFind();
            return;
        }

        FindBarPart target = FindBar.PartIds.First(pair => pair.Value == clicked.Id).Key;
        switch (target)
        {
            case FindBarPart.Replace:
                _find.Focus(FindBarPart.Replacement);
                ReplaceMatch();
                break;
            case FindBarPart.ReplaceAll:
                _find.Focus(FindBarPart.Replacement);
                ReplaceAllMatches();
                break;
            default:
                _find.Focus(FindBarPart.Query);
                ToggleFind(target);
                break;
        }
    }

    /**
    * <summary>
    * The find bar as last drawn, when a cell is on it.
    * </summary>
    * <param name="column">The cell's column.</param>
    * <param name="row">The cell's row.</param>
    * <returns>The bar; null when the cell is not on it, or it is not shown.</returns>
    */
    private FindBarView? OnFindBar(int column, int row)
    {
        return _current.Editor.Find is { } bar && bar.Bounds.Contains(column, row) ? bar : null;
    }

    /**
    * <summary>
    * Lays the find bar out across the editor area's last rows, over an editor, with its line
    * saying which match is selected and how many there are.
    * </summary>
    * <param name="editor">The editor it finds in.</param>
    * <returns>The bar's snapshot.</returns>
    */
    private FindBarView BuildFindBar(Editor editor)
    {
        CellRectangle content = _layout.Editor.Content;
        int rows = Math.Min(_find.Rows, content.Height);
        CellRectangle bounds = new(content.X, content.Bottom - rows, content.Width, rows);
        return _find.Build(bounds, FindStatus(editor), CloseTabIcon.Get(CurrentIconStyle()));
    }

    /**
    * <summary>
    * What the find bar's line says: the match selected and how many there are, as "3 of 12"
    * ("? of 12" when the selection is not a match, "20000+" past the limit counted); "No
    * results"; what is wrong with a regular expression; or nothing while the query is empty.
    * </summary>
    * <param name="editor">The editor it finds in.</param>
    * <returns>The line's text, with a space either side.</returns>
    */
    private StyledLine FindStatus(Editor editor)
    {
        TextSearch search = _find.Search;
        if (search.Error is { } error)
        {
            return StyledLine.Plain($" {error} ", StyleTokens.Error);
        }

        if (!search.CanMatch)
        {
            return new StyledLine([]);
        }

        FindMatches matches = editor.FindAll(search);
        if (matches.Spans.Count == 0)
        {
            return StyledLine.Plain(" No results ", StyleTokens.Warning);
        }

        string current = editor.CurrentMatch(search) is int index ? (index + 1).ToString(CultureInfo.InvariantCulture) : "?";
        string count = matches.Spans.Count.ToString(CultureInfo.InvariantCulture) + (matches.More ? "+" : string.Empty);
        return StyledLine.Plain($" {current} of {count} ");
    }

    /**
    * <summary>
    * What to find, from an editor: the primary selection, when it is not empty and within a
    * line, or else the word at the cursor, when the cursor is on or right after a word.
    * </summary>
    * <param name="editor">The editor.</param>
    * <returns>The text; null when there is none.</returns>
    */
    private static string? Seed(Editor editor)
    {
        ITextSnapshot text = editor.Text;
        Selection primary = editor.Selections.Primary;
        if (!primary.IsCaret)
        {
            string selected = text.GetText(primary.Start, primary.End - primary.Start);
            return selected.Contains('\n', StringComparison.Ordinal) ? null : selected;
        }

        (int start, int end) = WordMotions.WordAt(text, primary.Active);
        if (end == start || !Rune.TryGetRuneAt(text.GetText(start, end - start), 0, out Rune first) || !WordMotions.IsWordCharacter(first))
        {
            return null;
        }

        return text.GetText(start, end - start);
    }

    /**
    * <summary>
    * Sizes every editor to the editor area less the find bar's rows.
    * </summary>
    */
    private void ResizeEditors()
    {
        CellRectangle content = _layout.Editor.Content;
        foreach (Editor editor in Editors)
        {
            editor.SetSize(content.Width, EditorRows(content));
        }
    }

    /**
    * <summary>
    * The rows an editor gets in the editor area: those under the tab strip, less the find
    * bar's while it is open.
    * </summary>
    * <param name="content">The editor area's content, under the tab strip.</param>
    * <returns>The rows.</returns>
    */
    private int EditorRows(CellRectangle content)
    {
        return Math.Max(0, content.Height - _find.Rows);
    }

    /**
    * <summary>
    * Runs a change that may change editors without each change publishing a snapshot, then
    * publishes one.
    * </summary>
    * <param name="change">The change.</param>
    */
    private void Quietly(Action change)
    {
        bool quiet = _quiet;
        _quiet = true;
        try
        {
            change();
        }
        finally
        {
            _quiet = quiet;
        }

        if (!quiet)
        {
            Publish();
        }
    }
}
