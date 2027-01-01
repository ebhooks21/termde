/**
* Workbench.Forms.cs
* Author: Eric Hooks, 2026
* Purpose: The dialogs with several fields, such as a commit's title and message: which field or
* button has the keyboard, the keys that move between them, and where each goes in the window.
*/

using Termde.Sdk.Input;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/** <summary>The part of the workbench that asks with forms.</summary> */
public sealed partial class Workbench
{
    /** <summary>Context key: true while the open dialog is a form, whose text can be given with Ctrl+S from any field.</summary> */
    public const string DialogHasFormKey = "dialogHasForm";

    /** <summary>The widest a form gets, border included: a field shows the 72 columns a commit message's lines may have.</summary> */
    public const int MaxFormWidth = 80;

    /** <summary>The most rows a form's text of several lines shows at once.</summary> */
    private const int MaxAreaRows = 12;

    /** <summary>The rows a form's text of several lines has before the form says what it is for, in a low window.</summary> */
    private const int MinAreaRows = 3;

    /** <summary>The button that closes a form without an answer.</summary> */
    private const string FormCancelTitle = "Cancel";

    /** <inheritdoc/> */
    public Task<IReadOnlyList<string>?> FillAsync(Form form, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (form.Fields is not { Count: > 0 })
        {
            throw new ArgumentException("A form needs at least one field.", nameof(form));
        }

        return AskAsync<IReadOnlyList<string>?>(new FormDialog(form), cancellationToken);
    }

    /** <inheritdoc/> */
    public bool SubmitDialog()
    {
        if (_dialog is not FormDialog form)
        {
            return false;
        }

        string[] values = form.Values;
        form.Error = form.Form.Validate?.Invoke(values) is { Length: > 0 } error ? error : null;
        if (form.Error is null)
        {
            Answer(values);
        }
        else
        {
            Publish();
        }

        return true;
    }

    /** <inheritdoc/> */
    public bool MoveDialogCursor(int rows)
    {
        if (_dialog is not FormDialog form)
        {
            return false;
        }

        // Past its first or last row, the cursor leaves the field for the one beside it
        if (form.Focused?.Area?.MoveRows(rows) is true)
        {
            Publish();
            return true;
        }

        int target = form.Focus >= form.Fields.Count && rows < 0 ? form.Fields.Count - 1 : form.Focus + rows;
        if (form.Focus >= form.Fields.Count && rows > 0)
        {
            return true;
        }

        return FocusInForm(form, Math.Clamp(target, 0, form.Fields.Count));
    }

    /**
    * <summary>Does what Enter does in a form: a button does its work, a line goes on to the next field, and a text of several lines gets another.</summary>
    * <param name="form">The form.</param>
    * <returns>Whether it did anything.</returns>
    */
    private bool AcceptForm(FormDialog form)
    {
        if (form.Focused is not { } field)
        {
            return form.Focus == form.Fields.Count ? SubmitDialog() : CancelDialog();
        }

        if (field.Area is null)
        {
            return FocusInForm(form, form.Focus + 1);
        }

        TypeInDialog("\n");
        return true;
    }

    /**
    * <summary>Gives a field or a button of a form the keyboard.</summary>
    * <param name="form">The form.</param>
    * <param name="index">Its index: the fields, then the button that answers, then Cancel.</param>
    * <returns>True.</returns>
    */
    private bool FocusInForm(FormDialog form, int index)
    {
        if (form.Focus != index)
        {
            form.Focus = index;
            Publish();
        }

        return true;
    }

    /**
    * <summary>Handles a press of the left button in a form: a button does its work, and a field gets the keyboard, with the cursor there.</summary>
    * <param name="form">The form.</param>
    * <param name="view">It, as it is shown.</param>
    * <param name="mouse">The press.</param>
    */
    private void PressForm(FormDialog form, DialogView view, MouseEvent mouse)
    {
        int button = view.Buttons.ToList().FindIndex(button => button.Row == mouse.Row && mouse.Column >= button.Column && mouse.Column < button.Right);
        if (button >= 0)
        {
            form.Focus = form.Fields.Count + button;
            AcceptForm(form);
            return;
        }

        int index = form.Fields.FindIndex(field => mouse.Row >= field.Row && mouse.Row < field.Row + field.Rows);
        if (index >= 0)
        {
            FormEntry field = form.Fields[index];
            int cell = Math.Max(0, mouse.Column - view.ContentColumn - Measure(FieldMark));
            form.Focus = index;
            field.Line?.MoveToCell(cell);
            field.Area?.MoveToCell(mouse.Row - field.Row, cell);
            Publish();
        }
    }

    /**
    * <summary>Lays a form out: what it says, each field under its label, what is wrong, and the buttons.</summary>
    * <param name="form">The form.</param>
    * <returns>The dialog, and the text cursor, which a button has not.</returns>
    */
    private (DialogView View, CursorView? Cursor) BuildForm(FormDialog form)
    {
        int content = Math.Max(0, Math.Min(MaxFormWidth, _windowColumns) - 4);
        int textWidth = content - Measure(FieldMark);
        int areas = form.Fields.Count(field => field.Area is not null);

        // The borders, what is wrong, the buttons, a label for each field, and a row for each line
        int fixedRows = 4 + form.Fields.Count + (form.Fields.Count - areas);
        List<string> message = form.Form.Message is { } said ? Wrap(said, content) : [];
        if (fixedRows + (areas * MinAreaRows) + message.Count > _windowRows)
        {
            message = [];
        }

        // A row stays free above and below it while that leaves the text enough
        int free = _windowRows - fixedRows - message.Count;
        int areaRows = areas == 0 ? 0 : Math.Clamp(Math.Max(Math.Min(free, areas * MinAreaRows), free - 2) / areas, 1, MaxAreaRows);
        CellRectangle bounds = Center(content + 4, fixedRows + message.Count + (areas * areaRows));
        List<DialogLineView> lines = [.. message.Select((line, index) => new DialogLineView(bounds.Y + 1 + index, StyledLine.Plain(line)))];
        CursorView? cursor = null;
        int row = bounds.Y + 1 + message.Count;
        foreach (FormEntry field in form.Fields)
        {
            bool isFocused = field == form.Focused;
            lines.Add(new DialogLineView(row++, StyledLine.Plain(Cut(Printable(field.Field.Label), content), isFocused ? StyleTokens.Default : StyleTokens.Muted)));
            IReadOnlyList<string> rows;
            int cursorRow = 0;
            int cursorCell;
            if (field.Area is { } area)
            {
                (rows, cursorRow, cursorCell) = area.Show(textWidth, areaRows);
            }
            else
            {
                (string text, cursorCell) = field.Line!.Show(Math.Max(0, textWidth));
                rows = [text];
            }

            field.Row = row;
            field.Rows = field.Area is null ? 1 : areaRows;
            bool isPlaceholder = field.Input.Text.Length == 0 && field.Field.Placeholder is { Length: > 0 };
            for (int index = 0; index < field.Rows; index++)
            {
                string text = index > 0 || !isPlaceholder ? rows.ElementAtOrDefault(index) ?? string.Empty : Cut(Printable(field.Field.Placeholder!), textWidth);
                string mark = index == 0 ? FieldMark : new string(' ', FieldMark.Length);
                lines.Add(new DialogLineView(row + index, new StyledLine([new StyledSpan(mark, StyleTokens.DialogBorder), new StyledSpan(text, isPlaceholder ? StyleTokens.Muted : StyleTokens.Default)])));
            }

            // In a window too low for the field, its cursor has nowhere to be
            if (isFocused && row + cursorRow < bounds.Bottom - 2)
            {
                cursor = new CursorView(bounds.X + 2 + Measure(FieldMark) + cursorCell, row + cursorRow, CursorShape.Bar, Blinking: true);
            }

            row += field.Rows;
        }

        int last = bounds.Bottom - 2;
        lines.RemoveAll(line => line.Row >= last);
        if (form.Error is { } error)
        {
            lines.RemoveAll(line => line.Row == last - 1);
            lines.Add(new DialogLineView(last - 1, StyledLine.Plain(Cut(Printable(error), content), StyleTokens.Error)));
        }

        List<DialogButtonView> buttons = [];
        string[] titles = [$"[ {Printable(form.Form.AcceptTitle)} ]", $"[ {FormCancelTitle} ]"];
        int column = bounds.X + 2 + Math.Max(0, (content - titles.Sum(Measure) - ButtonGap) / 2);
        for (int index = 0; index < titles.Length; index++)
        {
            int width = Measure(titles[index]);
            buttons.Add(new DialogButtonView(index == 0 ? "accept" : "cancel", titles[index], column, last, width, form.Focus == form.Fields.Count + index));
            column += width + ButtonGap;
        }

        return (new DialogView(DialogKind.Form, bounds, DialogTitle(form.Title, bounds.Width), lines, null, [], buttons, []), cursor);
    }

    /**
    * <summary>A field of an open form, with the text typed in it.</summary>
    * <param name="field">What was asked for.</param>
    */
    private sealed class FormEntry(FormField field)
    {
        /** <summary>What was asked for.</summary> */
        public FormField Field { get; } = field;

        /** <summary>The text, when it is one line.</summary> */
        public TextField? Line { get; } = field.IsMultiline ? null : new TextField(field.Text);

        /** <summary>The text, when it can have several lines.</summary> */
        public TextArea? Area { get; } = field.IsMultiline ? new TextArea(field.Text) : null;

        /** <summary>The text, whichever it is.</summary> */
        public IDialogInput Input => Line ?? (IDialogInput)Area!;

        /** <summary>The row of the window its text starts at, as last shown.</summary> */
        public int Row { get; set; }

        /** <summary>How many rows its text has room for, as last shown.</summary> */
        public int Rows { get; set; }
    }

    /**
    * <summary>A form.</summary>
    * <param name="form">What was asked.</param>
    */
    private sealed class FormDialog(Form form) : OpenDialog(form.Title)
    {
        /** <summary>What was asked.</summary> */
        public Form Form { get; } = form;

        /** <summary>The fields.</summary> */
        public List<FormEntry> Fields { get; } = [.. form.Fields.Select(field => new FormEntry(field))];

        /** <summary>What has the keyboard: a field by its index, then the button that answers, then Cancel.</summary> */
        public int Focus { get; set; }

        /** <summary>The field with the keyboard; null while a button has it.</summary> */
        public FormEntry? Focused => Focus < Fields.Count ? Fields[Focus] : null;

        /** <summary>What was wrong when it was given; null for nothing, or once something was typed.</summary> */
        public string? Error { get; set; }

        /** <summary>The texts, in the order of the fields.</summary> */
        public string[] Values => [.. Fields.Select(entry => entry.Input.Text)];
    }
}
