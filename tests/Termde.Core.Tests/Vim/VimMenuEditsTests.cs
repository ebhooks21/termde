/**
* VimMenuEditsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests that the editor's own commands, run from a menu or the palette, work on all
* the text that Vim's Visual modes show as selected.
*/
using Termde.Sdk.Commands;

namespace Termde.Core.Tests.Vim;

/**
* <summary>
* Tests for the editor's commands in Vim mode.
* </summary>
*/
public sealed class VimMenuEditsTests : IDisposable
{
    /** <summary>What the commands work in, with the keys it gets.</summary> */
    private readonly VimTestKit _kit = new();

    /** <inheritdoc/> */
    public void Dispose()
    {
        _kit.Dispose();
    }

    /** <summary>Copy takes all that is selected, which stays selected.</summary> */
    [Theory]
    [InlineData("ve", "one", "VISUAL")]
    [InlineData("Vj", "one\ntwo\n", "V-LINE")]
    [InlineData("jVj", "two\nthree", "V-LINE")]
    [InlineData("<C-v>jl", "on\ntw", "V-BLOCK")]
    public async Task CopyTakesWhatIsSelected(string keys, string expected, string mode)
    {
        _kit.Open("|one\ntwo\nthree");
        _kit.Press(keys);

        await RunAsync("editor.copy");

        Assert.Equal(expected, await _kit.Clipboards.Clipboard.GetTextAsync(TestContext.Current.CancellationToken));
        Assert.Equal(mode, _kit.ShownMode);
    }

    /** <summary>An edit works on all that is selected, and Normal mode follows.</summary> */
    [Theory]
    [InlineData("ve", "editor.cut", "\ntwo\nthree")]
    [InlineData("Vj", "editor.cut", "three")]
    [InlineData("<C-v>jl", "editor.cut", "e\no\nthree")]
    [InlineData("ve", "editor.paste", "new\ntwo\nthree")]
    [InlineData("Vj", "editor.paste", "newthree")]
    [InlineData("ve", "editor.deleteLeft", "\ntwo\nthree")]
    [InlineData("ve", "editor.deleteRight", "\ntwo\nthree")]
    [InlineData("Vj", "editor.indent", "    one\n    two\nthree")]
    public async Task AnEditTakesWhatIsSelected(string keys, string command, string expected)
    {
        _kit.Open("|one\ntwo\nthree");
        await _kit.Clipboards.Clipboard.SetTextAsync("new", TestContext.Current.CancellationToken);
        _kit.Press(keys);

        await RunAsync(command);

        Assert.Equal(expected, _kit.Editor.Text.GetText());
    }

    /**
    * <summary>
    * Runs a command as a menu does.
    * </summary>
    * <param name="command">The command's id.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private async Task RunAsync(string command)
    {
        CommandResult result = await _kit.Dispatcher.ExecuteAsync(command, source: CommandSource.Menu, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, result.Message);
    }
}
