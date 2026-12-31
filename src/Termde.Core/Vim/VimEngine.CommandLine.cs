/**
* VimEngine.CommandLine.cs
* Author: Eric Hooks, 2026
* Purpose: The command line part of the Vim engine: what a search and a command typed there
* have in common (editing, history, registers, what the line says), and typing a command,
* completing it, and running it.
*/
using Termde.Core.Views;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* An edit of the line typed in the command line.
* </summary>
*/
public enum VimLineEdit
{
    /** <summary>The cursor a character left.</summary> */
    Left,

    /** <summary>The cursor a character right.</summary> */
    Right,

    /** <summary>The cursor to the start.</summary> */
    Start,

    /** <summary>The cursor to the end.</summary> */
    End,

    /** <summary>The character after the cursor deleted.</summary> */
    DeleteRight,

    /** <summary>The word before the cursor deleted.</summary> */
    DeleteWord,

    /** <summary>Everything before the cursor deleted.</summary> */
    DeleteToStart,
}

/**
* <summary>
* The part of the <see cref="VimEngine"/> that works in the command line.
* </summary>
*/
public sealed partial class VimEngine
{
    /**
    * <summary>
    * A line being typed.
    * </summary>
    * <param name="Prompt">What the command line shows before the text.</param>
    * <param name="History">What was entered in such a line before.</param>
    */
    private abstract record VimLine(string Prompt, InputHistory History)
    {
        /** <summary>What is typed.</summary> */
        public TextField Field { get; } = new();

        /** <summary>Whether the next key names a register to insert.</summary> */
        public bool AwaitsRegister { get; set; }
    }

    /**
    * <summary>
    * A command being typed.
    * </summary>
    * <param name="History">The commands run before.</param>
    */
    private sealed record CommandLine(InputHistory History) : VimLine(":", History)
    {
        /** <summary>What the line can become; null while it is not being completed.</summary> */
        public LineCompletion? Completion { get; set; }
    }

    /**
    * <summary>
    * The completion of a command being typed.
    * </summary>
    * <param name="Start">Where the part completed starts.</param>
    * <param name="Typed">What was typed of it.</param>
    * <param name="Choices">What it can become.</param>
    * <param name="Selected">Which of them is in the line; -1 for what was typed.</param>
    */
    private sealed record LineCompletion(int Start, string Typed, IReadOnlyList<ExChoice> Choices, int Selected)
    {
        /** <summary>How they are shown: one list, so what the engine shows is the same as before until it changes.</summary> */
        public IReadOnlyList<string> Titles { get; } = [.. Choices.Select(choice => choice.Title)];
    }

    /** <summary>The commands typed before.</summary> */
    private readonly InputHistory _entered = new();

    /** <summary>The search or command being typed; null for none.</summary> */
    private VimLine? _line;

    /** <summary>The command last typed, which @: runs again; null before the first.</summary> */
    private string? _lastCommand;

    /** <summary>Whether what was typed is being run, whose changes undo takes back together.</summary> */
    private bool _runsLine;

    /** <summary>What the command line says; null for nothing.</summary> */
    private StyledLine? _message;

    /**
    * <summary>
    * Opens the line for a command, also with no editor open. A Visual selection stays until
    * the line is closed, which starts with the lines of it, or with as many as the count.
    * </summary>
    */
    public void OpenCommandLine()
    {
        if (!IsOn || _busy || !_workbench.EditorAreaTakesKeys)
        {
            return;
        }

        Settle();
        if (!VimModes.IsTyping(_mode))
        {
            string range = _editor is { IsVisual: true } ? SelectedLines
                : _input is { Operator: null, Count: { } count } ? (count > 1 ? $".,.+{count - 1}" : ".")
                : string.Empty;
            _message = null;
            _input.Clear();
            _entered.Reset();
            _line = new CommandLine(_entered);
            _line.Field.SetText(range);
            ShowTyped(_line);
        }
    }

    /**
    * <summary>
    * Runs the command typed, or goes to what the search typed finds, and closes the line.
    * </summary>
    * <returns>A task that completes when the command is done.</returns>
    */
    public Task AcceptLineAsync()
    {
        switch (_line)
        {
            case SearchLine search:
                AcceptSearch(search);
                return Task.CompletedTask;
            case CommandLine command:
                string text = command.Field.Text;

                // Vim keeps what a macro runs neither for the history nor for @:
                if (!_player.IsPlaying && text.Length > 0)
                {
                    _entered.Add(text);
                    _lastCommand = text;
                }

                DropLine();
                return RunHeldAsync(text);
            default:
                return Task.CompletedTask;
        }
    }

    /**
    * <summary>
    * Closes the line without doing what is typed. After a search, the cursor and the view go
    * back, a Visual selection stays, and the command it was for is dropped; after a command,
    * the mode is Normal, with the cursor at the selection's start. A macro ends there, as in Vim.
    * </summary>
    */
    public void CancelLine()
    {
        if (_line is not null)
        {
            Fail();
            DropLine();
        }
    }

    /**
    * <summary>
    * Closes the line, and drops the command a search was for, or the Visual selection a
    * command was typed over.
    * </summary>
    */
    private void DropLine()
    {
        if (CloseLine() is not { } line)
        {
            return;
        }

        Command((editor, _) =>
        {
            if (line is CommandLine && editor.IsVisual)
            {
                // Where an operator on the selection would leave the cursor
                editor.SetSelections(SelectionSet.Caret(VimRange.Selected(editor).Origin));
            }
        });

        // Without an editor there was nothing to run it in
        UpdateContext();
        _workbench.RefreshEditorInput();
    }

    /**
    * <summary>
    * Edits the line, and shows what a search finds now.
    * </summary>
    * <param name="edit">The edit.</param>
    */
    public void EditTyped(VimLineEdit edit)
    {
        EditLine(field => edit switch
        {
            VimLineEdit.Left => field.Move(right: false),
            VimLineEdit.Right => field.Move(right: true),
            VimLineEdit.Start => field.MoveToEdge(end: false),
            VimLineEdit.End => field.MoveToEdge(end: true),
            VimLineEdit.DeleteRight => field.Delete(after: true),
            VimLineEdit.DeleteWord => field.DeleteWordBefore(),
            _ => field.DeleteToStart(),
        });
    }

    /**
    * <summary>
    * Deletes the character before the line's cursor; in an empty line, closes it.
    * </summary>
    */
    public void BackInLine()
    {
        if (_line is { Field.Text.Length: 0 })
        {
            CancelLine();
            return;
        }

        EditLine(field => field.Delete(after: false));
    }

    /**
    * <summary>
    * Shows an older or a newer entry that starts as the typed one does.
    * </summary>
    * <param name="older">True for an older one.</param>
    */
    public void StepHistory(bool older)
    {
        if (_line is { } line && line.History.Step(older, line.Field.Text) is { } text)
        {
            line.Field.SetText(text);
            Forget(line);
            ShowTyped(line);
        }
    }

    /**
    * <summary>
    * Completes the command typed, up to the cursor. When it can become several things, the
    * first is put in and all are shown, and again goes through them and back to what was
    * typed. One alone is put in and done with, so the next time completes what follows, such
    * as what is in a folder.
    * </summary>
    * <param name="back">Whether to go through them backward.</param>
    */
    public void CompleteLine(bool back)
    {
        if (_line is not CommandLine line)
        {
            return;
        }

        if (line.Completion is null)
        {
            string typed = line.Field.Text[..line.Field.Cursor];
            ExChoices found = _commands.Complete(typed);
            if (found.Choices.Count == 0)
            {
                return;
            }

            line.Completion = new LineCompletion(found.Start, typed[found.Start..], found.Choices, -1);
        }

        LineCompletion completion = line.Completion;
        int count = completion.Choices.Count;
        int selected = completion.Selected + (back ? -1 : 1);
        selected = selected < -1 ? count - 1 : selected == count ? -1 : selected;
        line.Field.ReplaceBeforeCursor(completion.Start, selected < 0 ? completion.Typed : completion.Choices[selected].Text);
        line.Completion = count == 1 ? null : completion with { Selected = selected };
        line.History.Reset();
        ShowTyped(line);
    }

    /**
    * <summary>
    * Waits for the name of a register to insert in the line.
    * </summary>
    */
    public void AwaitRegisterInLine()
    {
        if (_line is { } line)
        {
            line.AwaitsRegister = true;
            ShowTyped(line);
        }
    }

    /**
    * <summary>
    * Inserts what a register holds in the line; its lines have a blank between them.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="named">What was typed for the register's name.</param>
    */
    private void TypeRegister(VimLine line, string named)
    {
        CancelCharacter();
        if (named is not [char name] || !VimRegisters.IsName(name))
        {
            return;
        }

        WithRegister(name, () =>
        {
            // Reading the clipboard takes a moment, in which a click may have closed the line
            if (_line == line && ReadRegister(name) is { } text)
            {
                EditLine(field => field.Insert(string.Join('\n', text.Lines)));
            }
        });
    }

    /**
    * <summary>
    * Runs what a key of Normal mode stands for in the command line, such as :x for ZZ. After
    * an operator it does nothing.
    * </summary>
    * <param name="line">Writes the line for the count typed; null for none.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    public Task RunLineAsync(Func<int?, string> line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string? command = null;
        Command((_, count) =>
        {
            if (_input.Operator is null)
            {
                command = line(count);
            }
            else
            {
                Fail();
            }
        });
        return command is null ? Task.CompletedTask : RunHeldAsync(command);
    }

    /**
    * <summary>
    * Runs what was typed, one command after another until one cannot be done, and says what
    * they say.
    * </summary>
    * <param name="text">What was typed.</param>
    * <returns>A task that completes when all are done.</returns>
    */
    private async Task RunAsync(string text)
    {
        // Enter on the lines a selection starts the command line with leaves the cursor, as in Vim
        if (text.TrimEnd() == SelectedLines)
        {
            return;
        }

        _runsLine = true;
        if (_editor is { } editor)
        {
            BeginPlaying(editor);
        }

        try
        {
            if (await RunEachAsync(_commands.Read(text)) is not null)
            {
                Fail();
            }
        }
        catch
        {
            // Reported by what ran the command; a macro must not go on after it
            Fail();
            throw;
        }
        finally
        {
            _runsLine = false;
            if (!_player.IsPlaying)
            {
                EndPlaying();
            }

            // All of it is one jump
            Act(shown => _marks.EndJump(PlaceOf(shown)));
        }
    }

    /**
    * <summary>
    * Runs commands, one after another until one cannot be done, and says what they say.
    * </summary>
    * <param name="first">The first command; those after it follow it.</param>
    * <returns>Why one could not be done; null when all were.</returns>
    */
    private async Task<ExMessage?> RunEachAsync(ExLine first)
    {
        for (ExLine? line = first; line is not null; line = line.ReadNext())
        {
            ExMessage? message = line.Error is { } error ? ExMessage.Error(error)
                : line.IsEmpty ? GoTo(line)
                : await _commands.RunAsync(line, Locate);
            if (message is not null && IsOn)
            {
                Say(message.Text, message.IsError ? StyleTokens.Error : StyleTokens.Default);
                if (!_isGlobal)
                {
                    _workbench.RefreshEditorInput();
                }
            }

            if (message is { IsError: true })
            {
                return message;
            }
        }

        return null;
    }

    /**
    * <summary>
    * The line as the workbench shows it.
    * </summary>
    * <returns>The line; null while none is typed.</returns>
    */
    private EditorInputLine? ShowLine()
    {
        if (_line is not { } line)
        {
            return null;
        }

        EditorInputLine shown = new(line.Prompt, line.Field);
        return line is CommandLine { Completion: { } completion }
            ? shown with { Choices = completion.Titles, Selected = completion.Selected }
            : shown;
    }

    /**
    * <summary>
    * Says something in the command line, until the next command.
    * </summary>
    * <param name="text">What to say.</param>
    * <param name="style">Its style.</param>
    */
    private void Say(string text, string style)
    {
        _message = StyledLine.Plain(text, style);
    }

    /**
    * <summary>
    * Edits the line, and shows what a search finds now.
    * </summary>
    * <param name="edit">The edit; it says whether anything changed.</param>
    */
    private void EditLine(Func<TextField, bool> edit)
    {
        if (_line is { } line)
        {
            string before = line.Field.Text;
            edit(line.Field);
            if (line.Field.Text != before)
            {
                line.History.Reset();
                Forget(line);
            }
            else if (line is CommandLine command)
            {
                command.Completion = null;
            }

            ShowTyped(line);
        }
    }

    /**
    * <summary>
    * Forgets which match or completion was shown for the text a line had before.
    * </summary>
    * <param name="line">The line.</param>
    */
    private static void Forget(VimLine line)
    {
        switch (line)
        {
            case SearchLine search:
                search.Further = 0;
                break;
            case CommandLine command:
                command.Completion = null;
                break;
        }
    }

    /**
    * <summary>
    * Shows the line as it is now, and what a search finds. A macro's keys show only what they
    * come to.
    * </summary>
    * <param name="line">The line.</param>
    */
    private void ShowTyped(VimLine line)
    {
        UpdateContext();
        if (_player.IsPlaying)
        {
            return;
        }

        if (line is SearchLine search)
        {
            ShowFound(search);
        }
        else
        {
            _workbench.RefreshEditorInput();
        }
    }

    /**
    * <summary>
    * Closes the line, and puts back what the editor showed before a search.
    * </summary>
    * <returns>The line; null when none was open.</returns>
    */
    private VimLine? CloseLine()
    {
        if (_line is not { } line)
        {
            return null;
        }

        _line = null;
        if (line is SearchLine search)
        {
            MarkLast();
            if (_editor is { } editor && _workbench.Editors.Contains(editor))
            {
                Change(editor, () => PutBack(editor, search));
            }
        }

        return line;
    }
}
