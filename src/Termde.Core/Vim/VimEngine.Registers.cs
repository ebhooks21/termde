/**
* VimEngine.Registers.cs
* Author: Eric Hooks, 2026
* Purpose: What Vim mode does with registers: keeps text in the one named, reads and writes
* the clipboard's, and records keys in one with q and plays them with @.
*/

using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Platform.Clipboard;
using Termde.Sdk.Keys;
using Termde.Sdk.Notifications;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that works with registers and macros.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>What messages come from.</summary> */
    private const string MessageSource = "Vim";

    /** <summary>What the registers hold.</summary> */
    private readonly VimRegisters _registers = new();

    /** <summary>The register the command being run uses; null for the unnamed one.</summary> */
    private char? _register;

    /** <summary>Whether the text being deleted goes to the numbered registers however short it is.</summary> */
    private bool _keepsNumbered;

    /** <summary>The register keys are recorded in; null while none are.</summary> */
    private char? _recording;

    /** <summary>The register last played, for @@; null before the first.</summary> */
    private char? _played;

    /** <summary>The file a macro's changes are one undo step in; null while none is played.</summary> */
    private EditorBuffer? _playedIn;

    /** <summary>The writing of the clipboard, which reading it waits for.</summary> */
    private Task _writing = Task.CompletedTask;

    /**
    * <summary>
    * Records the keys typed from now on in the register the next character names, or ends the
    * recording (q).
    * </summary>
    */
    public void Record()
    {
        if (_recording is null)
        {
            Await("q", character => Command((_, _) =>
            {
                // Vim records nothing while it plays
                if (_player.IsPlaying)
                {
                    return;
                }

                if (character is [var name] && (char.IsAsciiLetterOrDigit(name) || name == '"'))
                {
                    _recording = name;
                    _player.StartRecording();
                    return;
                }

                Fail();
            }));
            return;
        }

        Command((_, _) =>
        {
            if (!_player.IsPlaying)
            {
                EndRecording(byKey: true);
            }
        });
    }

    /**
    * <summary>
    * Plays the keys in the register the next character names, as often as the count; @ names
    * the one played last, and : runs the last command line again.
    * </summary>
    */
    public void PlayRegister()
    {
        Await("@", character =>
        {
            char? name = character == "@" ? _played : character is [var typed] && VimRegisters.IsName(typed) ? typed : null;
            WithRegister(name, () => Command((editor, count) =>
            {
                if (name is not { } register || ReadRegister(register) is not { } text)
                {
                    Fail();
                    return;
                }

                _played = register;
                string keys = string.Join('\n', text.Lines) + (text.Kind == SelectionKind.Line ? "\n" : string.Empty);
                Play(editor, VimKeys.Read(register == ':' ? $":{keys}\n" : keys), count ?? 1);
            }));
        });
    }

    /**
    * <summary>
    * Plays keys, whose changes undo takes back together.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="keys">The keys.</param>
    * <param name="times">How often.</param>
    */
    private void Play(Editor editor, IReadOnlyList<KeyChord> keys, int times)
    {
        BeginPlaying(editor);
        if (!_player.Play(keys, times))
        {
            Fail();
            _notifications.Post(NotificationSeverity.Warning, "The macro plays itself too deeply, so it was stopped.", MessageSource);
        }

        if (!_player.IsPlaying)
        {
            EndPlaying();
        }
    }

    /**
    * <summary>
    * Starts the undo step of a macro, one in each file it goes to.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void BeginPlaying(Editor editor)
    {
        if (_playedIn is null)
        {
            editor.Buffer.History.BeginGroup();
            _playedIn = editor.Buffer;
        }
    }

    /**
    * <summary>
    * Ends the undo step of a macro that was played, unless it left Insert mode on, whose
    * typing belongs to it.
    * </summary>
    */
    private void EndPlaying()
    {
        if (_playedIn is { } buffer)
        {
            _playedIn = null;
            if (_typing is null || buffer != _editor?.Buffer)
            {
                buffer.History.EndGroup();
            }
        }
    }

    /**
    * <summary>
    * Ends the recording, and keeps the keys as text.
    * </summary>
    * <param name="byKey">Whether the command being typed ends it, which is not part of it.</param>
    */
    private void EndRecording(bool byKey)
    {
        if (_recording is { } name)
        {
            _recording = null;
            _registers.Set(name, new VimText(SelectionKind.Character, VimKeys.Write(_player.StopRecording(byKey)).Split('\n')));
        }
    }

    /**
    * <summary>
    * Ends a macro being played, as a command that cannot do what it says does in Vim.
    * </summary>
    */
    private void Fail()
    {
        _player.Stop();
    }

    /**
    * <summary>
    * Starts one undo step, unless a macro's is open, which everything it does is part of.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="selections">The selections undo restores; null for those of the first edit.</param>
    */
    private void BeginStep(Editor editor, SelectionSet? selections = null)
    {
        if (_playedIn != editor.Buffer)
        {
            editor.Buffer.History.BeginGroup(selections);
        }
    }

    /**
    * <summary>
    * Ends the undo step, unless it is a macro's.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void EndStep(Editor editor)
    {
        if (_playedIn != editor.Buffer)
        {
            editor.Buffer.History.EndGroup();
        }
    }

    /**
    * <summary>
    * Keeps text an operator copied or deleted, in the register named for it.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="deleted">Whether it was deleted.</param>
    */
    private void Keep(VimText text, bool deleted)
    {
        if (deleted)
        {
            _registers.Delete(_register, text, _keepsNumbered);
        }
        else
        {
            _registers.Yank(_register, text);
        }

        if (VimRegisters.IsShared(_register))
        {
            _writing = WriteSharedAsync(_writing, SharedBy(_register), text);
        }
    }

    /**
    * <summary>
    * What a register holds, or says: the text last typed (.), the last search (/), the last command
    * line (:), or the name
    * of the file (%) or of the one shown before it (#).
    * </summary>
    * <param name="name">Its name; null for the unnamed one.</param>
    * <returns>The text; null for nothing.</returns>
    */
    private VimText? ReadRegister(char? name)
    {
        if (name == '/')
        {
            return _search is { } search ? new VimText(SelectionKind.Character, [search.Pattern]) : null;
        }

        if (name == ':')
        {
            return _lastCommand is { } command ? new VimText(SelectionKind.Character, [command]) : null;
        }

        string? path = name == '%' ? _editor?.Buffer.Path : name == '#' ? _pathBefore : null;
        return name is not ('%' or '#') ? _registers.Get(name)
            : path is null ? null
            : new VimText(SelectionKind.Character, [_files.DisplayInWorkspace(path)]);
    }

    /**
    * <summary>
    * Runs a command that reads a register. For the clipboard's, its text is fetched first,
    * and the keys typed meanwhile wait.
    * </summary>
    * <param name="name">The register; null for the unnamed one.</param>
    * <param name="run">The command.</param>
    */
    private void WithRegister(char? name, Action run)
    {
        if (!VimRegisters.IsShared(name))
        {
            run();
            return;
        }

        _player.HoldUntil(ReadSharedAsync(name!.Value, run));
    }

    /**
    * <summary>
    * Fetches the clipboard's text into its register and runs a command, unless another
    * editor came up meanwhile.
    * </summary>
    * <param name="name">The register.</param>
    * <param name="run">The command.</param>
    * <returns>A task that completes when the command ran.</returns>
    */
    private async Task ReadSharedAsync(char name, Action run)
    {
        Editor? editor = _editor;
        string typed = _input.Text;
        try
        {
            await _writing;
            string text = await SharedBy(name).GetTextAsync(CancellationToken.None);
            _registers.Set(name, VimText.OfShared(text, _registers.Get(name)));
        }
        catch (Exception exception) when (exception is IOException or TimeoutException)
        {
            _notifications.Post(NotificationSeverity.Error, $"Cannot read the clipboard: {exception.Message}", MessageSource);
            Act(_ =>
            {
                Fail();
                DropCommand();
            });
            return;
        }

        // A click may have dropped the command meanwhile
        if (_editor == editor && _input.Text == typed)
        {
            run();
        }
    }

    /**
    * <summary>
    * Puts text on the clipboard, after what was put there before it.
    * </summary>
    * <param name="before">The writing before.</param>
    * <param name="clipboard">The clipboard.</param>
    * <param name="text">The text.</param>
    * <returns>A task that completes when it is there, or could not be put there, which is said.</returns>
    */
    private async Task WriteSharedAsync(Task before, IClipboard clipboard, VimText text)
    {
        await before;
        try
        {
            await clipboard.SetTextAsync(text.ToShared(), CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException)
        {
            _notifications.Post(NotificationSeverity.Error, $"Cannot write the clipboard: {exception.Message}", MessageSource);
        }
    }

    /**
    * <summary>
    * The clipboard a register is.
    * </summary>
    * <param name="name">The register.</param>
    * <returns>The clipboard, or the primary selection.</returns>
    */
    private IClipboard SharedBy(char? name)
    {
        return name == VimRegisters.PrimarySelection ? _clipboards.PrimarySelection : _clipboards.Clipboard;
    }
}
