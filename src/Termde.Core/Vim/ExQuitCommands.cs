/**
* ExQuitCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands of Vim mode's command line that close files and quit: :quit, :wq,
* :xit, :qall, and :wqall, by termde's rule for one open file or several.
*/
using Termde.Core.Buffers;
using Termde.Core.Views;
using Termde.Sdk.Events;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* Contributes the commands that quit. With one file open, or none, all of them quit termde;
* with several, only those with an "a" in their short name do, and the others close the file
* shown. They refuse to lose unsaved changes, unless ! was typed.
* </summary>
* <param name="files">Saves and closes files.</param>
* <param name="buffers">The open files.</param>
* <param name="workbench">Shows them.</param>
* <param name="events">Announces that termde is to quit.</param>
*/
public sealed class ExQuitCommands(ExFileCommands files, BufferManager buffers, Workbench workbench, IEventBus events) : IExCommandContributor
{
    /** <inheritdoc/> */
    public IEnumerable<ExCommand> GetExCommands()
    {
        yield return new ExCommand { Name = "quit", Shortest = 1, TakesBang = true, Argument = ExArgument.None, Run = call => Task.FromResult(Leave(call.HasBang)) };

        ExCommand write = new() { Name = "wq", Shortest = 2, Range = ExRangeKind.File, NeedsFile = false, TakesBang = true, Run = call => WriteAndLeaveAsync(call, onlyChanged: false), Complete = files.CompletePath };
        yield return write;
        yield return write with { Name = "xit", Shortest = 1, Run = call => WriteAndLeaveAsync(call, onlyChanged: true) };
        yield return write with { Name = "exit", Shortest = 3, Run = call => WriteAndLeaveAsync(call, onlyChanged: true) };

        ExCommand all = new() { Name = "qall", Shortest = 2, TakesBang = true, Argument = ExArgument.None, Run = call => Task.FromResult(QuitAll(call.HasBang)) };
        yield return all;
        yield return all with { Name = "quitall", Shortest = 5 };
        yield return all with { Name = "wqall", Shortest = 3, Run = call => WriteAndQuitAllAsync(call.HasBang) };
        yield return all with { Name = "xall", Shortest = 2, Run = call => WriteAndQuitAllAsync(call.HasBang) };
    }

    /**
    * <summary>
    * Closes the file shown, or quits when no other is open. A view on top that shows no file,
    * such as the list of key bindings, closes alone, as Vim's window for help does.
    * </summary>
    * <param name="hasBang">Whether to lose unsaved changes.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? Leave(bool hasBang)
    {
        if (workbench.ActiveEditor is null && workbench.CloseActiveView())
        {
            return null;
        }

        if (buffers.Buffers.Count > 1)
        {
            return files.Close(string.Empty, hasBang);
        }

        return buffers.HasUnsavedChanges && !hasBang ? ExMessage.Error($"No write since last change {ExFileCommands.AddBang}") : Quit();
    }

    /**
    * <summary>
    * Saves the file shown, and then closes it, or quits.
    * </summary>
    * <param name="call">The lines and the path, as :write takes them, and whether ! was typed.</param>
    * <param name="onlyChanged">Whether to save it only when it has unsaved changes.</param>
    * <returns>What to say.</returns>
    */
    private async Task<ExMessage?> WriteAndLeaveAsync(ExCall call, bool onlyChanged)
    {
        ExMessage? said = null;
        if (workbench.ActiveEditor?.Buffer is { } buffer && (!onlyChanged || buffer.IsModified))
        {
            said = await files.WriteAsync(call);

            // A click may have shown another file meanwhile, which is not the one to close
            if (said is { IsError: true } || workbench.ActiveEditor?.Buffer != buffer)
            {
                return said;
            }
        }

        // Written elsewhere, as :wq path does, the file itself still has its changes
        return Leave(call.HasBang) ?? said;
    }

    /**
    * <summary>
    * Quits, whatever is open. When a file has unsaved changes, it is shown instead.
    * </summary>
    * <param name="hasBang">Whether to lose unsaved changes.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? QuitAll(bool hasBang)
    {
        if (hasBang || !buffers.HasUnsavedChanges)
        {
            return Quit();
        }

        // The last one used, which is the one shown when it has changes itself
        EditorBuffer unsaved = buffers.RecentlyUsed.First(buffer => buffer.IsModified);
        workbench.ShowBuffer(unsaved, EditorPlacement.ActiveTab);
        return ExMessage.Error($"No write since last change for buffer {unsaved.Id} {ExFileCommands.AddBang}");
    }

    /**
    * <summary>
    * Saves every file with unsaved changes, and quits once all of them are saved; ! is for
    * saving them, and does not lose what cannot be.
    * </summary>
    * <param name="hasBang">Whether to save over changes on disk, and read-only files.</param>
    * <returns>What to say.</returns>
    */
    private async Task<ExMessage?> WriteAndQuitAllAsync(bool hasBang)
    {
        return await files.WriteAllAsync(hasBang) is { IsError: true } failed ? failed : QuitAll(hasBang: false);
    }

    /**
    * <summary>
    * Quits termde.
    * </summary>
    * <returns>Null: there is nothing to say any more.</returns>
    */
    private ExMessage? Quit()
    {
        events.Publish(new QuitRequested());
        return null;
    }
}
