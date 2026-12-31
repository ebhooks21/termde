/**
* ExFileCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands of Vim mode's command line for files and buffers: :edit, :write,
* :saveas, :wall, :buffer, :ls, :bnext, :bprevious, :bdelete, and :checktime.
*/
using System.Globalization;
using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Views;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* Contributes the commands for files and buffers. Where a menu would ask, such as before a file
* is replaced, they refuse and say so, as in Vim, and ! after the name does it all the same.
* </summary>
* <param name="files">Opens files.</param>
* <param name="buffers">The open files.</param>
* <param name="workbench">Shows them.</param>
*/
public sealed class ExFileCommands(FileActions files, BufferManager buffers, Workbench workbench) : IExCommandContributor
{
    /** <summary>The view :ls shows the open files in.</summary> */
    public const string BuffersViewId = "vim.buffers";

    /** <summary>What there is to do when a command refuses.</summary> */
    internal const string AddBang = "(add ! to override)";

    /** <summary>What is said when a command needs a file and none is shown.</summary> */
    private const string NoFileOpen = "No file open";

    /** <inheritdoc/> */
    public IEnumerable<ExCommand> GetExCommands()
    {
        yield return new ExCommand { Name = "edit", Shortest = 1, TakesBang = true, Run = call => Task.FromResult(Edit(call)), Complete = CompletePath };
        yield return new ExCommand { Name = "write", Shortest = 1, Range = ExRangeKind.File, TakesBang = true, Run = WriteAsync, Complete = CompletePath };
        yield return new ExCommand { Name = "saveas", Shortest = 3, TakesBang = true, Argument = ExArgument.Required, Run = call => SaveAsAsync(call.Argument, call.HasBang), Complete = CompletePath };
        yield return new ExCommand { Name = "wall", Shortest = 2, TakesBang = true, Argument = ExArgument.None, Run = call => WriteAllAsync(call.HasBang) };

        ExCommand list = new() { Name = "ls", Shortest = 2, TakesBang = true, Argument = ExArgument.None, Run = _ => Task.FromResult(List()) };
        yield return list;
        yield return list with { Name = "buffers", Shortest = 7 };
        yield return list with { Name = "files", Shortest = 5 };

        // Vim's ! leaves unsaved changes behind, which stay in the open file here anyway
        ExCommand buffer = new() { Name = "buffer", Shortest = 1, Range = ExRangeKind.Number, TakesBang = true, Run = call => Task.FromResult(ShowBuffer(ArgumentOf(call))), Complete = CompleteBuffer };
        yield return buffer;
        yield return buffer with { Name = "bnext", Shortest = 2, Run = call => Task.FromResult(Step(ArgumentOf(call), back: false)), Complete = null };
        yield return buffer with { Name = "bprevious", Shortest = 2, Run = call => Task.FromResult(Step(ArgumentOf(call), back: true)), Complete = null };
        yield return buffer with { Name = "bNext", Shortest = 2, Run = call => Task.FromResult(Step(ArgumentOf(call), back: true)), Complete = null };
        yield return buffer with { Name = "bdelete", Shortest = 2, Run = call => Task.FromResult(Close(ArgumentOf(call), call.HasBang)) };
        yield return new ExCommand
        {
            Name = "checktime",
            Shortest = 6,
            Argument = ExArgument.None,
            Run = _ =>
            {
                buffers.CheckAll();
                return Task.FromResult<ExMessage?>(null);
            },
        };
    }

    /**
    * <summary>
    * What was typed with a command for open files: the number before it, or its argument.
    * </summary>
    * <param name="call">What was typed.</param>
    * <returns>The number or the argument.</returns>
    */
    private static string ArgumentOf(ExCall call)
    {
        return call.Number?.ToString(CultureInfo.InvariantCulture) ?? call.Argument;
    }

    /**
    * <summary>
    * Reads a path that was typed: blanks may have a backslash before them, as Vim wants it, %
    * is the file shown, and # the one shown before it.
    * </summary>
    * <param name="typed">The path.</param>
    * <returns>The full path; or why there is none.</returns>
    */
    private (string Path, string? Error) ReadPath(string typed)
    {
        if (typed is "%" or "#")
        {
            EditorBuffer? named = typed == "%" ? workbench.ActiveEditor?.Buffer : Alternate();
            return named?.Path is { } own ? (own, null) : (string.Empty, typed == "%" ? "No file name" : "No alternate file");
        }

        string path = files.Resolve(typed.Replace("\\ ", " ", StringComparison.Ordinal));
        return (path, Directory.Exists(path) ? $"{files.Display(path)} is a folder" : null);
    }

    /**
    * <summary>
    * The file that was shown before the one shown now.
    * </summary>
    * <returns>The open file; null for none.</returns>
    */
    private EditorBuffer? Alternate()
    {
        EditorBuffer? shown = workbench.ActiveEditor?.Buffer;
        return buffers.RecentlyUsed.FirstOrDefault(buffer => buffer != shown);
    }

    /**
    * <summary>
    * Opens a file in the tab on top, as Vim does in its window; the one it showed stays open.
    * Without a path, the file shown is read again, with ! also when that loses changes.
    * </summary>
    * <param name="call">The path, and whether ! was typed.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? Edit(ExCall call)
    {
        EditorBuffer? shown = workbench.ActiveEditor?.Buffer;
        if (call.Argument.Length == 0)
        {
            return shown is null ? ExMessage.Error(NoFileOpen) : ReadAgain(shown, call.HasBang);
        }

        (string path, string? error) = ReadPath(call.Argument);
        if (error is not null)
        {
            return ExMessage.Error(error);
        }

        if (call.HasBang && shown is not null && buffers.Find(path) == shown)
        {
            return ReadAgain(shown, hasBang: true);
        }

        // Why it did not open is said by a notification, or asked, for a file that looks binary
        return files.Open(path, EditorPlacement.ActiveTab) is null ? ExMessage.Error($"Not opened: {files.Display(path)}") : null;
    }

    /**
    * <summary>
    * Reads an open file again from disk, which undo takes back.
    * </summary>
    * <param name="buffer">The file.</param>
    * <param name="hasBang">Whether to lose its unsaved changes.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? ReadAgain(EditorBuffer buffer, bool hasBang)
    {
        if (buffer.Path is null)
        {
            return ExMessage.Error("No file name");
        }

        if (buffer.IsModified && !hasBang)
        {
            return ExMessage.Error($"No write since last change {AddBang}");
        }

        try
        {
            buffers.Reload(buffer);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return ExMessage.Error($"Cannot read {NameOf(buffer)}: {exception.Message}");
        }
    }

    /**
    * <summary>
    * Saves the file shown, or writes its text, or lines of it, to another file, which leaves
    * the one shown as it is. A new file takes the name typed.
    * </summary>
    * <param name="call">The lines, the path, and whether ! was typed.</param>
    * <returns>What to say.</returns>
    */
    internal async Task<ExMessage?> WriteAsync(ExCall call)
    {
        if (workbench.ActiveEditor?.Buffer is not { } buffer)
        {
            return ExMessage.Error(NoFileOpen);
        }

        ExRange range = call.Range;
        bool isWhole = range.First == 1 && range.Last == range.LineCount;
        if (call.Argument.StartsWith('!') || call.Argument.StartsWith(">>", StringComparison.Ordinal))
        {
            return ExMessage.Error(call.Argument[0] == '!' ? "Writing to a program is not supported" : "Adding to a file is not supported");
        }

        if (call.Argument.Length == 0)
        {
            return isWhole ? await SaveAsync(buffer, call.HasBang)
                : buffer.Path is not { } own ? ExMessage.Error("No file name")
                : call.HasBang ? await WriteLinesAsync(buffer, own, range, hasBang: true)
                : ExMessage.Error("Use ! to write partial buffer");
        }

        (string path, string? error) = ReadPath(call.Argument);
        if (error is not null)
        {
            return ExMessage.Error(error);
        }

        if (buffers.Find(path) is { } open)
        {
            return open != buffer ? ExMessage.Error($"The file is open in buffer {open.Id}")
                : isWhole ? await SaveAsync(buffer, call.HasBang)
                : call.HasBang ? await WriteLinesAsync(buffer, path, range, hasBang: true)
                : ExMessage.Error("Use ! to write partial buffer");
        }

        return buffer.Path is null && isWhole ? await SaveAsAsync(call.Argument, call.HasBang)
            : File.Exists(path) && !call.HasBang ? ExMessage.Error($"File exists {AddBang}")
            : await WriteLinesAsync(buffer, path, range, call.HasBang);
    }

    /**
    * <summary>
    * Saves an open file.
    * </summary>
    * <param name="buffer">The file.</param>
    * <param name="hasBang">Whether to do so over changes on disk, and when it is read-only.</param>
    * <returns>What to say.</returns>
    */
    private Task<ExMessage?> SaveAsync(EditorBuffer buffer, bool hasBang)
    {
        return buffer.Path is null
            ? Task.FromResult<ExMessage?>(ExMessage.Error($"No file name for buffer {buffer.Id}"))
            : SayWrittenAsync(() => NameOf(buffer), () => buffer.Text.Current.LineCount, hasBang, () => buffers.SaveAsync(buffer, overwrite: hasBang, evenReadOnly: hasBang));
    }

    /**
    * <summary>
    * Writes lines to a file.
    * </summary>
    * <param name="buffer">The file they are in.</param>
    * <param name="path">The file to write.</param>
    * <param name="range">The lines.</param>
    * <param name="hasBang">Whether to do so when it is read-only.</param>
    * <returns>What to say.</returns>
    */
    private Task<ExMessage?> WriteLinesAsync(EditorBuffer buffer, string path, ExRange range, bool hasBang)
    {
        return SayWrittenAsync(() => files.Display(path), () => range.Last - range.First + 1, hasBang, () => buffer.File.WriteCopyAsync(path, range.First - 1, range.Last - 1, hasBang));
    }

    /**
    * <summary>
    * Saves the file shown under another path, which it has from then on.
    * </summary>
    * <param name="typed">The path typed.</param>
    * <param name="hasBang">Whether to replace a file that is there.</param>
    * <returns>What to say.</returns>
    */
    private async Task<ExMessage?> SaveAsAsync(string typed, bool hasBang)
    {
        if (workbench.ActiveEditor?.Buffer is not { } buffer)
        {
            return ExMessage.Error(NoFileOpen);
        }

        (string path, string? error) = ReadPath(typed);
        if (error is not null)
        {
            return ExMessage.Error(error);
        }

        EditorBuffer? open = buffers.Find(path);
        return open == buffer ? await SaveAsync(buffer, hasBang)
            : open is not null ? ExMessage.Error($"The file is open in buffer {open.Id}")
            : File.Exists(path) && !hasBang ? ExMessage.Error($"File exists {AddBang}")
            : await SayWrittenAsync(() => NameOf(buffer), () => buffer.Text.Current.LineCount, hasBang, () => buffers.SaveAsAsync(buffer, path));
    }

    /**
    * <summary>
    * Saves every open file with unsaved changes. One that cannot be saved does not keep the
    * others from it.
    * </summary>
    * <param name="hasBang">Whether to do so over changes on disk, and for read-only files.</param>
    * <returns>What to say: why one was not saved, or how many were.</returns>
    */
    internal async Task<ExMessage?> WriteAllAsync(bool hasBang)
    {
        ExMessage? failed = null;
        int saved = 0;
        foreach (EditorBuffer buffer in buffers.GetUnsaved())
        {
            // One may have closed while another was being saved
            if (!buffer.IsClosed && await SaveAsync(buffer, hasBang) is { } said)
            {
                failed = said.IsError ? said : failed;
                saved += said.IsError ? 0 : 1;
            }
        }

        return failed ?? new ExMessage(saved == 1 ? "1 file written" : $"{saved} files written");
    }

    /**
    * <summary>
    * Writes a file, and says that it was, or why not.
    * </summary>
    * <param name="name">Names the file, once it is written.</param>
    * <param name="lines">Counts its lines then.</param>
    * <param name="hasBang">Whether ! was typed, so there is no use in saying to.</param>
    * <param name="write">Writes it.</param>
    * <returns>What to say.</returns>
    */
    private static async Task<ExMessage?> SayWrittenAsync(Func<string> name, Func<int> lines, bool hasBang, Func<Task> write)
    {
        try
        {
            await write();
            return new ExMessage($"\"{name()}\" {lines().ToString(CultureInfo.InvariantCulture)}L written");
        }
        catch (FileChangedOnDiskException)
        {
            return ExMessage.Error($"{name()} changed on disk since it was read {AddBang}");
        }
        catch (UnauthorizedAccessException)
        {
            return ExMessage.Error(hasBang ? $"Cannot write {name()}: permission denied" : $"{name()} is read-only {AddBang}");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            return ExMessage.Error($"Cannot write {name()}: {exception.Message}");
        }
    }

    /**
    * <summary>
    * Lists the open files in the bottom panel, with their numbers and Vim's signs: % for the
    * one shown, # for the one before it, a for active, h for hidden, = for read-only, and +
    * for unsaved changes.
    * </summary>
    * <returns>What to say.</returns>
    */
    private ExMessage? List()
    {
        if (buffers.Buffers.Count == 0)
        {
            return new ExMessage(NoFileOpen);
        }

        EditorBuffer? shown = workbench.ActiveEditor?.Buffer;
        EditorBuffer? alternate = Alternate();
        List<StyledLine> lines = [];
        foreach (EditorBuffer buffer in buffers.Buffers)
        {
            char place = buffer == shown ? '%' : buffer == alternate ? '#' : ' ';
            string text = $"{buffer.Id,3} {place}{(buffer == shown ? 'a' : 'h')}{(buffer.File.IsReadOnly ? '=' : ' ')}{(buffer.IsModified ? '+' : ' ')} \"{NameOf(buffer)}\"";
            lines.Add(StyledLine.Plain(text, buffer == shown ? StyleTokens.Default : StyleTokens.Muted));
        }

        workbench.OpenTextView(WorkbenchRegion.BottomPanel, BuffersViewId, "Buffers", lines);
        workbench.SetRegionVisible(WorkbenchRegion.BottomPanel, true);
        return null;
    }

    /**
    * <summary>
    * Finds an open file by its number, #, its name, or a part of its name that no other has.
    * </summary>
    * <param name="typed">What was typed.</param>
    * <returns>The file; or why there is none.</returns>
    */
    private (EditorBuffer? Buffer, string? Error) FindBuffer(string typed)
    {
        if (typed is "#" or "%")
        {
            return (typed == "#" ? Alternate() : workbench.ActiveEditor?.Buffer) is { } named ? (named, null) : (null, typed == "#" ? "No alternate file" : NoFileOpen);
        }

        if (typed.All(char.IsAsciiDigit))
        {
            return int.TryParse(typed, CultureInfo.InvariantCulture, out int id) && buffers.TryGet(id, out EditorBuffer? numbered) ? (numbered, null) : (null, $"Buffer {typed} does not exist");
        }

        string name = typed.Replace("\\ ", " ", StringComparison.Ordinal);
        if (buffers.Buffers.FirstOrDefault(buffer => NameOf(buffer) == name) is { } exact)
        {
            return (exact, null);
        }

        EditorBuffer[] matching = [.. buffers.Buffers.Where(buffer => NameOf(buffer).Contains(name, StringComparison.Ordinal))];
        return matching.Length == 1 ? (matching[0], null) : (null, matching.Length == 0 ? $"No matching buffer for {name}" : $"More than one match for {name}");
    }

    /**
    * <summary>
    * Shows an open file. Without an argument, the file shown stays.
    * </summary>
    * <param name="argument">Its number or name.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? ShowBuffer(string argument)
    {
        if (argument.Length == 0)
        {
            return null;
        }

        (EditorBuffer? buffer, string? error) = FindBuffer(argument);
        if (buffer is null)
        {
            return ExMessage.Error(error!);
        }

        workbench.ShowBuffer(buffer, EditorPlacement.ActiveTab);
        return null;
    }

    /**
    * <summary>
    * Shows the open file so many on by number, around the last one.
    * </summary>
    * <param name="argument">How many; empty for one.</param>
    * <param name="back">Whether to go back.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? Step(string argument, bool back)
    {
        int count = 1;
        if (argument.Length > 0 && (!int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out count) || count == 0))
        {
            return ExMessage.Error(count == 0 && argument.All(char.IsAsciiDigit) ? "Positive count required" : $"Trailing characters: {argument}");
        }

        IReadOnlyList<EditorBuffer> open = buffers.Buffers;
        if (open.Count == 0)
        {
            return ExMessage.Error(NoFileOpen);
        }

        int shown = Math.Max(0, open.ToList().IndexOf(workbench.ActiveEditor?.Buffer ?? open[0]));
        int steps = count % open.Count;
        workbench.ShowBuffer(open[(shown + (back ? open.Count - steps : steps)) % open.Count], EditorPlacement.ActiveTab);
        return null;
    }

    /**
    * <summary>
    * Closes open files: the ones named, or the one shown, whose place the file shown before
    * it takes. One with unsaved changes stays,
    * unless ! was typed, and so do those named after it.
    * </summary>
    * <param name="argument">Their numbers or names, with blanks between them.</param>
    * <param name="hasBang">Whether to lose unsaved changes.</param>
    * <returns>What to say.</returns>
    */
    internal ExMessage? Close(string argument, bool hasBang)
    {
        string[] names = argument.Length == 0 ? ["%"] : argument.Replace("\\ ", "\0", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // All are found before one closes, which can change what a part of a name means
        List<EditorBuffer> closing = [];
        foreach (string name in names)
        {
            (EditorBuffer? buffer, string? error) = FindBuffer(name.Replace('\0', ' '));
            if (buffer is null)
            {
                return ExMessage.Error(error!);
            }

            closing.Add(buffer);
        }

        foreach (EditorBuffer buffer in closing.Distinct())
        {
            if (buffer.IsModified && !hasBang)
            {
                return ExMessage.Error($"No write since last change for buffer {buffer.Id} {AddBang}");
            }

            // As in Vim, the file before it is shown in its place; with a tab of its own it is shown there
            if (buffer == workbench.ActiveEditor?.Buffer && buffers.RecentlyUsed.FirstOrDefault(other => !closing.Contains(other)) is { } next)
            {
                workbench.ShowBuffer(next, EditorPlacement.ActiveTab);
            }

            try
            {
                buffers.Close(buffer, discardChanges: hasBang);
            }
            catch (InvalidOperationException exception)
            {
                return ExMessage.Error($"Cannot close {NameOf(buffer)}: {exception.Message}");
            }
        }

        return null;
    }

    /**
    * <summary>
    * Completes a path from the workspace folder, "~", or "/".
    * </summary>
    * <param name="argument">What is typed of it.</param>
    * <returns>The files and folders that start so.</returns>
    */
    internal ExChoices CompletePath(string argument)
    {
        // A folder is listed anew each time, so the completion knows files made since
        PickListItems<string> entries = new PathCompletion(files.Resolve).ItemsFor(argument.Replace("\\ ", " ", StringComparison.Ordinal));
        string folder = argument[..(argument.LastIndexOf('/') + 1)];
        return new ExChoices(0, [.. entries.Items.Where(item => item.Title.StartsWith(entries.Filter, StringComparison.Ordinal)).Select(item => new ExChoice(folder + item.Title, item.Title))]);
    }

    /**
    * <summary>
    * Completes the name of an open file from any part of it.
    * </summary>
    * <param name="argument">The part typed.</param>
    * <returns>The names that have it.</returns>
    */
    private ExChoices CompleteBuffer(string argument)
    {
        return ExChoices.Of(0, buffers.Buffers.Select(NameOf).Where(name => name.Contains(argument, StringComparison.Ordinal)));
    }

    /**
    * <summary>
    * How an open file is named: its path from the workspace folder, or Untitled and a number.
    * </summary>
    * <param name="buffer">The file.</param>
    * <returns>The name.</returns>
    */
    private string NameOf(EditorBuffer buffer)
    {
        return buffer.Path is { } path ? files.Display(path) : buffer.Name;
    }
}
