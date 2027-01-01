/**
* TermdeHostTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for TermdeHost and Program's exit code choice: the host builds with every
* service wired, uses termde's own lifetime, logs to the file at the chosen level, opens
* the files named on the command line, and returns the right exit code for each way termde
* ends.
*/

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;
using Termde.App.Hosting;
using Termde.App.Logging;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Configuration;
using Termde.Core.Editors;
using Termde.Core.Explorer;
using Termde.Core.FileTypes;
using Termde.Core.Keymaps;
using Termde.Core.Platform;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Platform.Processes;
using Termde.Core.Platform.Trash;
using Termde.Core.Sessions;
using Termde.Core.Syntax;
using Termde.Core.Themes;
using Termde.Core.Threading;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Core.Workspaces;
using Termde.Sdk.Commands;
using Termde.Sdk.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Events;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Notifications;
using Termde.Sdk.Themes;
using Termde.Sdk.Views;
using Termde.Tui;
using Termde.Tui.Terminal;

namespace Termde.App.Tests;

/**
* <summary>
* Tests for <see cref="TermdeHost"/> and <see cref="Program.ChooseExitCode"/>.
* </summary>
*/
public sealed class TermdeHostTests : IDisposable
{
    /** <summary>A temporary folder for directories and log files, deleted after each test.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-host-tests-").FullName;

    /**
    * <summary>
    * Deletes the temporary folder.
    * </summary>
    */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * Every service resolves (the container also validates the wiring when it is built),
    * termde's lifetime replaces the Generic Host's console lifetime, no buffer is open, and
    * the workbench is drawn in the default theme, which sets every token of the workbench,
    * the Explorer, and the workspace.
    * </summary>
    */
    [Fact]
    public void HostResolvesEveryServiceWithTermdesLifetime()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);

        TermdeHostLifetime lifetime = host.Services.GetRequiredService<TermdeHostLifetime>();
        Assert.Same(lifetime, host.Services.GetRequiredService<IHostLifetime>());
        Assert.NotNull(host.Services.GetRequiredService<TerminalFrontend>());
        Assert.IsType<RecordingTerminalDevice>(host.Services.GetRequiredService<ITerminalDevice>());
        Assert.Same(host.Services.GetRequiredService<TerminalSession>(), host.Services.GetRequiredService<TerminalSession>());
        Assert.Empty(host.Services.GetRequiredService<BufferManager>().Buffers);
        ThemeService themes = host.Services.GetRequiredService<ThemeService>();
        Assert.Same(themes, host.Services.GetRequiredService<IThemeService>());
        Assert.Same(themes.Default, host.Services.GetRequiredService<IWorkbench>().Current.Theme);
        Assert.Equal(new WorkbenchThemeTokens().GetTokens().Concat(new ExplorerThemeTokens().GetTokens()).Concat(new WorkspaceThemeTokens().GetTokens()).Concat(new SyntaxThemeTokens().GetTokens()).Concat(new VersionControlThemeTokens().GetTokens()).Select(token => token.Name).Order(StringComparer.Ordinal), themes.Tokens.Select(token => token.Name));
    }

    /**
    * <summary>
    * The command system resolves as singletons, and starting the host registers the
    * built-in commands: the quit command runs and asks the frontend to quit.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostRegistersTheBuiltInCommands()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        Assert.Same(services.GetRequiredService<IEventBus>(), services.GetRequiredService<IEventBus>());
        Assert.Same(services.GetRequiredService<ICommandRegistry>(), services.GetRequiredService<CommandRegistry>());
        Assert.NotNull(services.GetRequiredService<IContextKeys>());
        Assert.NotNull(services.GetRequiredService<INotificationService>());
        ICommandRegistry registry = services.GetRequiredService<ICommandRegistry>();
        Assert.Empty(registry.Commands);

        // Only the hosted services are started: TermdeHostLifetime would register signal handlers
        foreach (IHostedService hostedService in services.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }

        int quitRequests = 0;
        using IDisposable subscription = services.GetRequiredService<IEventBus>().Subscribe<QuitRequested>(_ => quitRequests++);
        CommandResult result = await services.GetRequiredService<ICommandDispatcher>().ExecuteAsync(
            ApplicationCommands.QuitId,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(registry.Commands, command => command.Id == ApplicationCommands.QuitId);
        Assert.True(result.Succeeded);
        Assert.Equal(1, quitRequests);
    }

    /**
    * <summary>
    * Every command of the running application, and so every item of its menus, can be run
    * from Vim's command line: one that applies is among the completions, and any other is
    * found and says that it does not apply.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task EveryCommandIsOnVimsCommandLine()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        foreach (IHostedService hostedService in services.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }

        ExCommandTable table = services.GetRequiredService<ExCommandTable>();
        IReadOnlyList<CommandDefinition> commands = services.GetRequiredService<ICommandRegistry>().Commands;
        ICommandDispatcher dispatcher = services.GetRequiredService<ICommandDispatcher>();
        Assert.All(
            services.GetServices<IMenuContributor>().SelectMany(contributor => contributor.GetMenuItems()),
            item => Assert.Contains(commands, command => command.Id == item.Command));
        foreach (CommandDefinition command in commands)
        {
            int dot = command.Id.IndexOf('.', StringComparison.Ordinal);
            string group = char.ToUpperInvariant(command.Id[0]) + command.Id[1..dot];
            string name = command.Id[(dot + 1)..];
            if (dispatcher.IsEnabled(command.Id))
            {
                Assert.Contains(table.Complete(group).Choices, choice => choice.Text == group);
                Assert.Contains(table.Complete($"{group} {name}").Choices, choice => choice.Text == name);
                continue;
            }

            // One that needs arguments says so first, when they are missing
            string arguments = string.Concat(command.Parameters.Where(parameter => parameter.IsRequired).Select(_ => " 1"));
            ExMessage? message = await table.RunAsync(table.Read($"{group} {name}{arguments}"), _ => (default, "No file"));
            Assert.Equal($"{command.DisplayName} is not available here.", message?.Text);
        }
    }

    /**
    * <summary>
    * Starting the host puts the default key bindings in the keymap after the commands are
    * registered, and the standard preset's in the preset layer, so Ctrl+Q runs the quit
    * command through the key input, and --list-keys prints them without problems: the
    * application's, the workbench's view, layout, icon bar, tab, menu, dialog, tree, and
    * find commands, the Explorer's file commands, the key bindings view's, the editor's
    * moves and edits, the settings editor's, and the File Finder extension's, whose Ctrl+F
    * comes before find's.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostSetsTheDefaultKeyBindings()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        Assert.Same(services.GetRequiredService<IKeymap>(), services.GetRequiredService<Keymap>());
        Assert.Empty(services.GetRequiredService<IKeymap>().Bindings);

        // Only the hosted services are started: TermdeHostLifetime would register signal handlers
        foreach (IHostedService hostedService in services.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }

        int quitRequests = 0;
        using IDisposable subscription = services.GetRequiredService<IEventBus>().Subscribe<QuitRequested>(_ => quitRequests++);
        services.GetRequiredService<IKeyInput>().Press(Termde.Sdk.Keys.KeyChord.Parse("ctrl+q"));

        Assert.Equal(1, quitRequests);
        Assert.Contains(services.GetRequiredService<IKeymap>().Bindings, binding => binding.CommandId == ApplicationCommands.QuitId && binding.Layer == KeymapLayer.Default);

        using StringWriter output = new();
        Assert.Equal(ExitCodes.Success, Program.ListKeys(services, output));
        Assert.Equal(
            """
            Keys              Command                     Title                                        When                                           Layer
            alt+b             menu.open                   Menu: Open Menu { menu = "build" }                                                          default
            alt+c             find.toggleMatchCase        Find: Toggle Match Case                      findFocus                                      default
            alt+c             menu.open                   Menu: Open Menu { menu = "code" }                                                           default
            alt+e             menu.open                   Menu: Open Menu { menu = "edit" }                                                           default
            alt+f             menu.open                   Menu: Open Menu { menu = "file" }                                                           default
            alt+h             menu.open                   Menu: Open Menu { menu = "help" }                                                           default
            alt+left          editor.cursorWordLeft       Editor: Cursor Word Left                     editorTextFocus                                preset
            alt+r             find.toggleRegex            Find: Toggle Regular Expression              findFocus                                      default
            alt+r             menu.open                   Menu: Open Menu { menu = "run" }                                                            default
            alt+right         editor.cursorWordRight      Editor: Cursor Word Right                    editorTextFocus                                preset
            alt+s             menu.open                   Menu: Open Menu { menu = "vcs" }                                                            default
            alt+shift+left    editor.cursorWordLeft       Editor: Cursor Word Left { select = true }   editorTextFocus                                preset
            alt+shift+right   editor.cursorWordRight      Editor: Cursor Word Right { select = true }  editorTextFocus                                preset
            alt+t             menu.open                   Menu: Open Menu { menu = "tools" }                                                          default
            alt+v             menu.open                   Menu: Open Menu { menu = "view" }                                                           default
            alt+w             find.toggleWholeWord        Find: Toggle Whole Word                      findFocus                                      default
            alt+w             menu.open                   Menu: Open Menu { menu = "workspace" }                                                      default
            backspace         find.deleteLeft             Find: Delete Left                            findFieldFocus                                 default
            backspace         dialog.deleteLeft           Dialog: Delete Left                          dialogHasInput                                 default
            backspace         editor.deleteLeft           Editor: Delete Left                          editorTextFocus                                default
            c                 vcs.commit                  Git: Commit...                               focusedTextView == 'diff'                      default
            c                 vcs.commit                  Git: Commit...                               focusedTree == 'sourceControl'                 default
            ctrl+6            editor.toggleSelectionMode  Editor: Toggle Selection Mode                editorTextFocus                                preset
            ctrl+a            editor.selectAll            Editor: Select All                           editorTextFocus                                preset
            ctrl+b            layout.toggleSidePanel      View: Toggle Side Panel                                                                     default
            ctrl+c            editor.copy                 Editor: Copy                                 editorTextFocus                                preset
            ctrl+down         editor.cursorWordRight      Editor: Cursor Word Right                    editorTextFocus                                preset
            ctrl+end          editor.cursorBottom         Editor: Cursor to Bottom                     editorTextFocus                                default
            ctrl+end          view.scrollToBottom         View: Scroll to Bottom                       textViewFocus                                  default
            ctrl+f            fileFinder.open             File: Go to File...                                                                         preset
            ctrl+f            find.open                   Find: Find                                   editorTextFocus || findFocus                   preset
            ctrl+f12          code.goToImplementation     Code: Go to Implementation                   editorTextFocus                                default
            ctrl+g            editor.goToLine             Editor: Go to Line                           editorTextFocus                                preset
            ctrl+h            find.openReplace            Find: Replace                                editorTextFocus || findFocus                   preset
            ctrl+home         editor.cursorTop            Editor: Cursor to Top                        editorTextFocus                                default
            ctrl+home         view.scrollToTop            View: Scroll to Top                          textViewFocus                                  default
            ctrl+j            layout.toggleBottomPanel    View: Toggle Bottom Panel                                                                   default
            ctrl+k a          code.showActions            Code: Code Actions...                        editorTextFocus                                default
            ctrl+k b          code.goBack                 Code: Go Back                                                                               default
            ctrl+k ctrl+s     keys.showBindings           Help: Show Key Bindings                                                                     default
            ctrl+k ctrl+t     colorscheme.choose          Preferences: Choose Colorscheme                                                             default
            ctrl+k down       layout.shrinkBottomPanel    View: Make Bottom Panel Shorter              bottomPanelVisible                             default
            ctrl+k f          code.format                 Code: Format File or Selection               editorTextFocus                                default
            ctrl+k g          vcs.show                    Git: Show Source Control                                                                    default
            ctrl+k h          code.showInfo               Code: Show Info                              editorTextFocus                                default
            ctrl+k i          problems.showMessage        Problems: Show Whole Message                                                                default
            ctrl+k left       layout.shrinkSidePanel      View: Make Side Panel Narrower               sidePanelVisible                               default
            ctrl+k m          problems.show               Problems: Show Problems                                                                     default
            ctrl+k n          code.goForward              Code: Go Forward                                                                            default
            ctrl+k o          code.showOutline            Code: Outline...                             editorTextFocus                                default
            ctrl+k p          file.copyPath               File: Copy Path                                                                             preset
            ctrl+k right      layout.growSidePanel        View: Make Side Panel Wider                  sidePanelVisible                               default
            ctrl+k s          code.showParameters         Code: Show Parameters, or Next Overload      editorTextFocus                                default
            ctrl+k up         layout.growBottomPanel      View: Make Bottom Panel Taller               bottomPanelVisible                             default
            ctrl+left         tabs.previous               Tabs: Previous Tab                           editorFocus                                    default
            ctrl+n            file.new                    File: New File                                                                              preset
            ctrl+o            file.open                   File: Open File...                                                                          preset
            ctrl+o            settings.openFile           Preferences: Open Settings File              pickList == settings                           default
            ctrl+p            palette.show                View: Command Palette                                                                       default
            ctrl+q            app.quit                    File: Quit                                                                                  default
            ctrl+r            settings.reset              Preferences: Reset Setting to Default        pickList == settings                           default
            ctrl+right        tabs.next                   Tabs: Next Tab                               editorFocus                                    default
            ctrl+s            file.save                   File: Save                                                                                  preset
            ctrl+s            dialog.submit               Dialog: Submit                               dialogHasForm                                  default
            ctrl+shift+down   editor.cursorWordRight      Editor: Cursor Word Right { select = true }  editorTextFocus                                preset
            ctrl+shift+end    editor.cursorBottom         Editor: Cursor to Bottom { select = true }   editorTextFocus                                preset
            ctrl+shift+f      find.open                   Find: Find                                   editorTextFocus || findFocus                   preset
            ctrl+shift+home   editor.cursorTop            Editor: Cursor to Top { select = true }      editorTextFocus                                preset
            ctrl+shift+left   editor.cursorWordLeft       Editor: Cursor Word Left { select = true }   editorTextFocus                                preset
            ctrl+shift+right  editor.cursorWordRight      Editor: Cursor Word Right { select = true }  editorTextFocus                                preset
            ctrl+shift+up     editor.cursorWordLeft       Editor: Cursor Word Left { select = true }   editorTextFocus                                preset
            ctrl+space        completion.show             Completion: Show Completions                 editorTextFocus                                preset
            ctrl+t            fileFinder.openInNewTab     File: Open in New Tab                        pickList == fileFinder                         default
            ctrl+up           editor.cursorWordLeft       Editor: Cursor Word Left                     editorTextFocus                                preset
            ctrl+v            find.paste                  Find: Paste                                  findFieldFocus                                 preset
            ctrl+v            dialog.paste                Dialog: Paste                                dialogHasInput                                 preset
            ctrl+v            editor.paste                Editor: Paste                                editorTextFocus                                preset
            ctrl+w            tabs.close                  Tabs: Close Tab                              editorFocus                                    preset
            ctrl+w            settings.switchScope        Preferences: Switch Settings Scope           pickList == settings && workspaceTrusted       default
            ctrl+x            editor.cut                  Editor: Cut                                  editorTextFocus                                preset
            ctrl+y            editor.redo                 Editor: Redo                                 editorTextFocus                                preset
            ctrl+z            editor.undo                 Editor: Undo                                 editorTextFocus                                preset
            ctrl+\            editor.goToBracket          Editor: Go to Bracket                        editorTextFocus                                preset
            ctrl+^            editor.toggleSelectionMode  Editor: Toggle Selection Mode                editorTextFocus                                preset
            delete            vcs.discard                 Git: Discard Changes...                      focusedTextView == 'diff'                      default
            delete            vcs.discard                 Git: Discard Changes...                      focusedTree == 'sourceControl'                 default
            delete            find.deleteRight            Find: Delete Right                           findFieldFocus                                 default
            delete            dialog.deleteRight          Dialog: Delete Right                         dialogHasInput                                 default
            delete            editor.deleteRight          Editor: Delete Right                         editorTextFocus                                default
            delete            explorer.delete             Explorer: Delete...                          focusedTree == 'explorer' && treeHasSelection  default
            down              completion.next             Completion: Next                             completionOpen                                 preset
            down              dialog.cursorDown           Dialog: Cursor Down                          dialogHasForm                                  default
            down              dialog.selectNext           Dialog: Select Next                          dialogOpen                                     default
            down              menu.selectNext             Menu: Select Next Menu Item                  menuOpen                                       default
            down              editor.cursorDown           Editor: Cursor Down                          editorTextFocus                                default
            down              iconBar.selectNext          View: Select Next Icon                       iconBarFocus                                   default
            down              tree.down                   Tree: Select Next                            treeFocus                                      default
            down              view.scrollDown             View: Scroll Down                            textViewFocus                                  default
            end               find.cursorEnd              Find: Cursor to End                          findFieldFocus                                 default
            end               dialog.cursorEnd            Dialog: Cursor to End                        dialogHasInput                                 default
            end               editor.cursorEnd            Editor: Cursor End                           editorTextFocus                                default
            end               tree.last                   Tree: Select Last                            treeFocus                                      default
            end               view.scrollToBottom         View: Scroll to Bottom                       textViewFocus                                  default
            enter             completion.accept           Completion: Accept                           completionTakesEnter                           preset
            enter             diff.openFile               Diff: Open File                              focusedTextView == 'diff'                      default
            enter             find.replaceAll             Find: Replace All                            findFocus && findPart == replaceAll            default
            enter             find.replace                Find: Replace Match                          findFocus && findPart == replace               default
            enter             find.toggleRegex            Find: Toggle Regular Expression              findFocus && findPart == regex                 default
            enter             find.toggleWholeWord        Find: Toggle Whole Word                      findFocus && findPart == wholeWord             default
            enter             find.toggleMatchCase        Find: Toggle Match Case                      findFocus && findPart == matchCase             default
            enter             find.replace                Find: Replace Match                          findFocus && findPart == replacement           default
            enter             find.next                   Find: Find Next                              findFocus && findPart == query                 default
            enter             settings.change             Preferences: Change Setting                  pickList == settings                           default
            enter             dialog.accept               Dialog: Accept                               dialogOpen                                     default
            enter             menu.activate               Menu: Run Selected Menu Item                 menuOpen                                       default
            enter             editor.newLine              Editor: New Line                             editorTextFocus                                default
            enter             iconBar.activate            View: Activate Icon                          iconBarFocus                                   default
            enter             tree.open                   Tree: Open                                   treeFocus                                      default
            escape            completion.close            Completion: Close                            completionOpen                                 preset
            escape            code.closeInfo              Code: Close Info                             noteOpen                                       preset
            escape            find.close                  Find: Close Find                             editorTextFocus && findOpen                    preset
            escape            editor.cancelSelection      Editor: Cancel Selection                     editorTextFocus                                preset
            escape            find.close                  Find: Close Find                             findFocus                                      default
            escape            dialog.cancel               Dialog: Cancel                               dialogOpen                                     default
            escape            menu.close                  Menu: Close Menu                             menuOpen                                       default
            escape            view.close                  View: Close View                             textViewFocus                                  default
            f10               menu.close                  Menu: Close Menu                             menuOpen                                       default
            f10               menu.open                   Menu: Open Menu                              !menuOpen                                      default
            f12               code.goToDefinition         Code: Go to Definition                       editorTextFocus                                default
            f2                code.rename                 Code: Rename...                              editorTextFocus                                default
            f2                explorer.rename             Explorer: Rename...                          focusedTree == 'explorer' && treeHasSelection  default
            f3                find.next                   Find: Find Next                              editorTextFocus || findFocus                   preset
            f6                layout.focusNextRegion      View: Focus Next Region                                                                     default
            f8                problems.next               Problems: Go to Next Problem                                                                default
            home              find.cursorStart            Find: Cursor to Start                        findFieldFocus                                 default
            home              dialog.cursorStart          Dialog: Cursor to Start                      dialogHasInput                                 default
            home              editor.cursorHome           Editor: Cursor Home                          editorTextFocus                                default
            home              tree.first                  Tree: Select First                           treeFocus                                      default
            home              view.scrollToTop            View: Scroll to Top                          textViewFocus                                  default
            insert            explorer.newFile            Explorer: New File...                        focusedTree == 'explorer'                      default
            left              find.cursorLeft             Find: Cursor Left                            findFieldFocus                                 default
            left              dialog.cursorLeft           Dialog: Cursor Left                          dialogHasInput                                 default
            left              dialog.selectPrevious       Dialog: Select Previous                      dialogHasButtons                               default
            left              menu.previous               Menu: Previous Menu                          menuOpen                                       default
            left              editor.cursorLeft           Editor: Cursor Left                          editorTextFocus                                default
            left              tree.collapse               Tree: Collapse                               treeFocus                                      default
            n                 diff.nextChange             Diff: Go to Next Change                      focusedTextView == 'diff'                      default
            o                 vcs.openFile                Git: Open File                               focusedTree == 'sourceControl'                 default
            p                 diff.previousChange         Diff: Go to Previous Change                  focusedTextView == 'diff'                      default
            pagedown          completion.nextPage         Completion: Page Down                        completionOpen                                 preset
            pagedown          code.infoPageDown           Code: Info: Page Down                        hoverOpen                                      preset
            pagedown          dialog.selectNextPage       Dialog: Select Next Page                     dialogHasList                                  default
            pagedown          editor.cursorPageDown       Editor: Cursor Page Down                     editorTextFocus                                default
            pagedown          tree.pageDown               Tree: Select a Page Down                     treeFocus                                      default
            pagedown          view.pageDown               View: Page Down                              textViewFocus                                  default
            pageup            completion.previousPage     Completion: Page Up                          completionOpen                                 preset
            pageup            code.infoPageUp             Code: Info: Page Up                          hoverOpen                                      preset
            pageup            dialog.selectPreviousPage   Dialog: Select Previous Page                 dialogHasList                                  default
            pageup            editor.cursorPageUp         Editor: Cursor Page Up                       editorTextFocus                                default
            pageup            tree.pageUp                 Tree: Select a Page Up                       treeFocus                                      default
            pageup            view.pageUp                 View: Page Up                                textViewFocus                                  default
            right             find.cursorRight            Find: Cursor Right                           findFieldFocus                                 default
            right             dialog.cursorRight          Dialog: Cursor Right                         dialogHasInput                                 default
            right             dialog.selectNext           Dialog: Select Next                          dialogHasButtons                               default
            right             menu.next                   Menu: Next Menu                              menuOpen                                       default
            right             editor.cursorRight          Editor: Cursor Right                         editorTextFocus                                default
            right             tree.expand                 Tree: Expand                                 treeFocus                                      default
            s                 vcs.stage                   Git: Stage                                   focusedTextView == 'diff'                      default
            s                 vcs.stage                   Git: Stage                                   focusedTree == 'sourceControl'                 default
            shift+delete      explorer.deletePermanently  Explorer: Delete Permanently...              focusedTree == 'explorer' && treeHasSelection  default
            shift+down        editor.cursorDown           Editor: Cursor Down { select = true }        editorTextFocus                                preset
            shift+end         editor.cursorEnd            Editor: Cursor End { select = true }         editorTextFocus                                preset
            shift+f10         menu.openContext            Menu: Open Context Menu                      treeFocus                                      default
            shift+f12         code.findReferences         Code: Find References                        editorTextFocus                                default
            shift+f3          find.previous               Find: Find Previous                          editorTextFocus || findFocus                   preset
            shift+f6          layout.focusPreviousRegion  View: Focus Previous Region                                                                 default
            shift+f8          problems.previous           Problems: Go to Previous Problem                                                            default
            shift+home        editor.cursorHome           Editor: Cursor Home { select = true }        editorTextFocus                                preset
            shift+left        editor.cursorLeft           Editor: Cursor Left { select = true }        editorTextFocus                                preset
            shift+pagedown    editor.cursorPageDown       Editor: Cursor Page Down { select = true }   editorTextFocus                                preset
            shift+pageup      editor.cursorPageUp         Editor: Cursor Page Up { select = true }     editorTextFocus                                preset
            shift+right       editor.cursorRight          Editor: Cursor Right { select = true }       editorTextFocus                                preset
            shift+tab         editor.outdent              Editor: Outdent                              editorTextFocus                                preset
            shift+tab         find.focusPrevious          Find: Focus Previous Part                    findFocus                                      default
            shift+tab         dialog.selectPrevious       Dialog: Select Previous                      dialogOpen                                     default
            shift+up          editor.cursorUp             Editor: Cursor Up { select = true }          editorTextFocus                                preset
            space             find.replaceAll             Find: Replace All                            findFocus && findPart == replaceAll            default
            space             find.replace                Find: Replace Match                          findFocus && findPart == replace               default
            space             find.toggleRegex            Find: Toggle Regular Expression              findFocus && findPart == regex                 default
            space             find.toggleWholeWord        Find: Toggle Whole Word                      findFocus && findPart == wholeWord             default
            space             find.toggleMatchCase        Find: Toggle Match Case                      findFocus && findPart == matchCase             default
            space             settings.change             Preferences: Change Setting                  pickList == settings && !dialogHasText         default
            space             dialog.accept               Dialog: Accept                               dialogHasButtons                               default
            space             menu.activate               Menu: Run Selected Menu Item                 menuOpen                                       default
            space             iconBar.activate            View: Activate Icon                          iconBarFocus                                   default
            space             tree.openKeepingFocus       Tree: Open, Keeping the Focus                treeFocus                                      default
            t                 diff.toggleSideBySide       Diff: Toggle Side by Side                    focusedTextView == 'diff'                      default
            tab               completion.accept           Completion: Accept                           completionOpen                                 preset
            tab               completion.show             Completion: Show Completions                 editorTextFocus && completionAtWord            preset
            tab               editor.indent               Editor: Indent                               editorTextFocus                                preset
            tab               find.focusNext              Find: Focus Next Part                        findFocus                                      default
            tab               dialog.complete             Dialog: Complete                             dialogHasList                                  default
            tab               dialog.selectNext           Dialog: Select Next                          dialogOpen                                     default
            u                 vcs.unstage                 Git: Unstage                                 focusedTextView == 'diff'                      default
            u                 vcs.unstage                 Git: Unstage                                 focusedTree == 'sourceControl'                 default
            up                completion.previous         Completion: Previous                         completionOpen                                 preset
            up                dialog.cursorUp             Dialog: Cursor Up                            dialogHasForm                                  default
            up                dialog.selectPrevious       Dialog: Select Previous                      dialogOpen                                     default
            up                menu.selectPrevious         Menu: Select Previous Menu Item              menuOpen                                       default
            up                editor.cursorUp             Editor: Cursor Up                            editorTextFocus                                default
            up                iconBar.selectPrevious      View: Select Previous Icon                   iconBarFocus                                   default
            up                tree.up                     Tree: Select Previous                        treeFocus                                      default
            up                view.scrollUp               View: Scroll Up                              textViewFocus                                  default

            No problems found.

            """.ReplaceLineEndings(),
            output.ToString());
    }

    /**
    * <summary>
    * Starting the host adds the built-in icon bar entries, Explorer and Source Control, and
    * shows Explorer in the side panel.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostAddsTheIconBarEntries()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        IWorkbench workbench = services.GetRequiredService<IWorkbench>();
        Assert.Empty(workbench.Current.IconBar.Items);

        await StartHostedServicesAsync(services);

        Assert.Equal([FileExplorer.ViewId, SourceControlView.ViewId], workbench.Current.IconBar.Items.Select(item => item.Id));
        Assert.Equal(FileExplorer.ViewId, workbench.Current.SidePanel.ActiveView?.Id);
        Assert.IsType<TreeView>(workbench.Current.SidePanel.ActiveView);
        Assert.Equal(WorkbenchRegion.Editor, workbench.Current.Focus);
    }

    /**
    * <summary>
    * Starting the host adds the built-in menu items: the file commands, the File Finder's Go
    * to File, Close Tab, and Quit in File, the editing, clipboard, and find commands and
    * Settings in Edit, the command palette, the views, the regions, the focus, and the tabs
    * in View, trusting the workspace in Workspace, and Key Bindings in Help, each with its
    * keys, and disabled where it does not apply (all of Edit but Settings, with no editor);
    * the other menus have no items yet.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostAddsTheMenuItems()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        IWorkbench workbench = services.GetRequiredService<IWorkbench>();
        await StartHostedServicesAsync(services);
        workbench.SetWindowSize(100, 30);

        // No tab is open, so the commands on a file, the tab commands, and the editing commands do not apply; the keys are the standard preset's, Ctrl+F the finder's and Ctrl+Shift+F find's
        MenuRowView[] file = MenuRows(workbench, Menus.File);
        Assert.Equal(["New File", "Open File...", "Go to File...", "Open Folder...", "", "Save", "Save As...", "Save All", "", "Revert File", "Reopen with Encoding...", "Save with Encoding...", "Change Line Ending...", "Change File Type...", "", "Close Tab", "", "Quit"], file.Select(row => row.Title));
        Assert.Equal(["ctrl+n", "ctrl+o", "ctrl+f", "", "", "ctrl+s", "", "", "", "", "", "", "", "", "", "ctrl+w", "", "ctrl+q"], file.Select(row => row.Keys));
        Assert.Equal([true, true, true, true, false, false, false, true, false, false, false, false, false, false, false, false, false, true], file.Select(row => row.IsEnabled));

        MenuRowView[] edit = MenuRows(workbench, Menus.Edit);
        Assert.Equal(["Undo", "Redo", "", "Cut", "Copy", "Paste", "", "Select All", "Toggle Selection Mode", "", "Find", "Replace", "Find Next", "Find Previous", "", "Go to Line", "Go to Bracket", "Show Completions", "", "Settings...", "Colorscheme..."], edit.Select(row => row.Title));
        Assert.Equal(["ctrl+z", "ctrl+y", "", "ctrl+x", "ctrl+c", "ctrl+v", "", "ctrl+a", "ctrl+6", "", "ctrl+shift+f", "ctrl+h", "f3", "shift+f3", "", "ctrl+g", "ctrl+\\", "ctrl+space", "", "", "ctrl+k ctrl+t"], edit.Select(row => row.Keys));
        Assert.Equal(["Settings...", "Colorscheme..."], edit.Where(row => row.IsEnabled).Select(row => row.Title));

        MenuRowView[] view = MenuRows(workbench, Menus.View);
        Assert.Equal(
            ["Command Palette...", "", "Explorer", "Source Control", "Problems", "", "Toggle Menu Bar", "Toggle Icon Bar", "Toggle Side Panel", "Toggle Bottom Panel", "Vim Mode", "", "Focus Next Region", "Focus Previous Region", "", "Next Tab", "Previous Tab"],
            view.Select(row => row.Title));
        Assert.Equal(["ctrl+p", "", "", "", "ctrl+k m", "", "", "", "ctrl+b", "ctrl+j", "", "", "f6", "shift+f6", "", "ctrl+right", "ctrl+left"], view.Select(row => row.Keys));

        Assert.Equal(["Language Servers..."], MenuRows(workbench, Menus.Tools).Select(row => row.Title));
        MenuRowView[] help = MenuRows(workbench, Menus.Help);
        Assert.Equal(["Key Bindings"], help.Select(row => row.Title));
        Assert.Equal(["ctrl+k ctrl+s"], help.Select(row => row.Keys));

        // The folder opened is not a workspace, so it can become one, and there is nothing to trust
        MenuRowView[] workspace = MenuRows(workbench, Menus.Workspace);
        Assert.Equal(
            ["Open Recent Workspace...", "", "Initialize Workspace", "Open Workspace File", "", "Trust Workspace", "Stop Trusting Workspace"],
            workspace.Select(row => row.Title));
        Assert.Equal([true, false, true, false, false, false, false], workspace.Select(row => row.IsEnabled));

        foreach (string empty in new[] { Menus.Build, Menus.Run })
        {
            Assert.Equal([Workbench.EmptyMenuText], MenuRows(workbench, empty).Select(row => row.Title));
        }

        Assert.Equal(
            ["Commit...", "Amend Last Commit...", "", "Stage All", "Unstage All", "", "Show Source Control", "Open Changes", "", "Refresh", "Stop Running Operation"],
            MenuRows(workbench, Menus.Vcs).Select(row => row.Title));

        // Running an item runs its command: Explorer, after Command Palette, hides the side panel, which shows it
        Assert.True(workbench.OpenMenu(Menus.View));
        Assert.True(workbench.MoveMenuSelection(1));
        Assert.True(workbench.ActivateMenuItem());
        Assert.False(workbench.IsRegionVisible(WorkbenchRegion.SidePanel));
    }

    /**
    * <summary>
    * Every default and preset binding has no problems, and every command they bind, and
    * every move that selects, can be reached without Alt, Ctrl+Shift, or Super, which window
    * managers and terminals often take (findings/0011): a move that selects through a key of
    * its own, or through selection mode and the move's key. Commands bound with other
    * arguments, such as the menus' Alt+letter keys, may have those keys only as extras.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task TheBuiltInBindingsWorkInEveryTerminal()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        await StartHostedServicesAsync(services);
        IKeymap keymap = services.GetRequiredService<IKeymap>();

        Assert.Empty(keymap.GetDiagnostics());
        KeyBinding[] builtIn = [.. keymap.Bindings.Where(binding => binding.Layer is KeymapLayer.Default or KeymapLayer.Preset)];
        Assert.Contains(builtIn, binding => binding.Layer == KeymapLayer.Preset);
        HashSet<(string Command, bool Selects)> reachable =
        [
            .. builtIn.Where(binding => !binding.Keys.Chords.Any(KeyChordLimits.IsOftenTaken))
                .Select(binding => (binding.CommandId, binding.Arguments.GetBoolean(EditorCommands.SelectParameter) ?? false)),
        ];
        Assert.Contains((EditorCommands.ToggleSelectionModeId, false), reachable);
        foreach ((string command, bool selects) in builtIn.Select(binding => (binding.CommandId, binding.Arguments.GetBoolean(EditorCommands.SelectParameter) ?? false)).Distinct())
        {
            Assert.True(
                reachable.Contains((command, selects)) || (selects && reachable.Contains((command, false))),
                $"{command}{(selects ? " (selecting)" : string.Empty)} is only bound to chords that window managers and terminals often take.");
        }
    }

    /**
    * <summary>
    * --list-keys exits with 1 when a binding has an error.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task ListingKeysFailsWhenABindingHasAnError()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);
        IServiceProvider services = host.Services;
        foreach (IHostedService hostedService in services.GetServices<IHostedService>())
        {
            await hostedService.StartAsync(TestContext.Current.CancellationToken);
        }

        services.GetRequiredService<IKeymap>().SetLayer(KeymapLayer.User, [new KeyBindingDefinition { Keys = "gg", Command = "app.quit" }]);
        using StringWriter output = new();

        Assert.Equal(ExitCodes.Failure, Program.ListKeys(services, output));
        Assert.Contains("error: user: The binding of 'gg' to 'app.quit' was ignored", output.ToString(), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Starting the host registers the settings and loads the user's configuration file after
    * the default bindings, so a key bound in the file runs its command, its settings apply,
    * and --check-config and --list-keys report it.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostLoadsTheConfigurationFiles()
    {
        string configFile = Path.Combine(_folder, "my-config.toml");
        await File.WriteAllTextAsync(
            configFile,
            """
            [keys]
            sequence-timeout = 400

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "app.quit"
            """,
            TestContext.Current.CancellationToken);
        using IHost host = BuildHost(new CommandLineOptions { ConfigFile = configFile, CheckConfig = true }, logProvider: null);
        IServiceProvider services = host.Services;
        Assert.Same(services.GetRequiredService<ISettings>(), services.GetRequiredService<Settings>());
        await StartHostedServicesAsync(services);

        Assert.Equal(["editor.auto-close-brackets", "editor.auto-close-quotes", "editor.auto-complete", "editor.auto-indent", "editor.auto-parameters", "editor.change-marks", "editor.cursor-blink", "editor.cursor-style", "editor.detect-indentation", "editor.enter-completes", "editor.format-on-save", "editor.insert-spaces", "editor.line-numbers", "editor.match-brackets", "editor.primary-selection", "editor.scroll-off", "editor.semantic-colors", "editor.soft-wrap", "editor.tab-completes", "editor.tab-size", "editor.undo-limit", "explorer.auto-reveal", "explorer.hide-git-ignored", "extensions.cpp.enabled", "extensions.csharp.enabled", "extensions.file-finder.enabled", "extensions.go.enabled", "extensions.python.enabled", "extensions.rust.enabled", "extensions.typescript.enabled", "files.editorconfig", "files.encoding", "files.fallback-encoding", "files.insert-final-newline", "files.large-file-size", "files.line-ending", "files.trim-trailing-whitespace", "input.escape-timeout", "input.kitty-keyboard", "input.mouse", "keys.preset", "keys.sequence-timeout", "vcs.diff-layout", "vcs.enabled", "vim.highlight-search", "vim.ignore-case", "vim.smart-case", "workbench.colorscheme", "workbench.icon-style"], services.GetRequiredService<ISettings>().Definitions.Select(setting => setting.Key));
        Assert.Equal(400L, services.GetRequiredService<ISettings>().GetValue(KeymapSettings.SequenceTimeout));
        int quitRequests = 0;
        using IDisposable subscription = services.GetRequiredService<IEventBus>().Subscribe<QuitRequested>(_ => quitRequests++);
        services.GetRequiredService<IKeyInput>().Press(Termde.Sdk.Keys.KeyChord.Parse("ctrl+t"));
        Assert.Equal(1, quitRequests);
        KeyBinding binding = Assert.Single(services.GetRequiredService<IKeymap>().Bindings, binding => binding.Layer == KeymapLayer.User);
        Assert.Equal("~/my-config.toml line 5", binding.Origin);

        using StringWriter check = new();
        Assert.Equal(ExitCodes.Success, Program.CheckConfig(services, check));
        Assert.Equal(
            """
            Configuration files:
              ~/my-config.toml
              ~/.termde/settings.toml (not read: the folder is not a workspace)

            No problems found.

            """.ReplaceLineEndings(),
            check.ToString());

        using StringWriter list = new();
        Assert.Equal(ExitCodes.Success, Program.ListKeys(services, list));
        Assert.Contains(list.ToString().Split(Environment.NewLine), line => line.StartsWith("ctrl+t", StringComparison.Ordinal) && line.EndsWith("user", StringComparison.Ordinal));
    }

    /**
    * <summary>
    * --check-config prints every problem of the files and exits with 1 when one is an error:
    * the workspace's file, .termde/workspace.toml in the folder opened, and, in a workspace
    * the user trusts, its settings file, .termde/settings.toml.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CheckingTheConfigurationReportsItsProblems()
    {
        await WriteWorkspaceAsync();
        using IHost host = BuildHost(new CommandLineOptions { CheckConfig = true }, logProvider: null);
        host.Services.GetRequiredService<WorkspaceTrustStore>().SetTrust(_folder, true);
        await StartHostedServicesAsync(host.Services);

        using StringWriter output = new();
        Assert.Equal(ExitCodes.Failure, Program.CheckConfig(host.Services, output));
        Assert.Equal(
            """
            Workspace Shop:
              ~/.termde/workspace.toml (trusted)

            Configuration files:
              ~/.config/termde/config.toml (does not exist)
              ~/.termde/settings.toml

            warning: ~/.termde/workspace.toml line 4: The folder ~/missing does not exist, so it is left out.
            error: ~/.termde/settings.toml line 2: keys.sequence-timeout must be a whole number, not "slow"; it keeps the value it would have without this line.
            warning: ~/.termde/settings.toml line 3: There is no setting keys.sequence-timout; did you mean keys.sequence-timeout?
            warning: ~/.termde/settings.toml line 6: ctrl+t runs test.missing, which is not a command, so it does nothing.

            1 error, 3 warnings.

            """.ReplaceLineEndings(),
            output.ToString());
    }

    /**
    * <summary>
    * --check-config names the colorscheme's file and reports its problems, and starting puts
    * the scheme in use.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CheckingTheConfigurationChecksTheColorscheme()
    {
        string schemes = Directory.CreateDirectory(Path.Combine(_folder, ".config", "termde", "colorschemes")).FullName;
        await File.WriteAllTextAsync(Path.Combine(_folder, ".config", "termde", "config.toml"), "workbench.colorscheme = \"mine\"\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(schemes, "mine.toml"), "[ui]\neditro = { fg = \"red\" }\n", TestContext.Current.CancellationToken);
        using IHost host = BuildHost(new CommandLineOptions { CheckConfig = true }, logProvider: null, new ColorSupport(true));
        await StartHostedServicesAsync(host.Services);
        Assert.Equal("mine", host.Services.GetRequiredService<IThemeService>().Current.Name);

        using StringWriter output = new();
        Assert.Equal(ExitCodes.Success, Program.CheckConfig(host.Services, output));
        Assert.Equal(
            """
            Configuration files:
              ~/.config/termde/config.toml
              ~/.termde/settings.toml (not read: the folder is not a workspace)

            Colorscheme mine: ~/.config/termde/colorschemes/mine.toml

            warning: ~/.config/termde/colorschemes/mine.toml line 2: There is no theme token editro; did you mean editor?

            1 warning.

            """.ReplaceLineEndings(),
            output.ToString());
    }

    /**
    * <summary>
    * In a workspace the user does not trust, or was not asked about yet, --check-config says
    * so, and the workspace's settings file is not read, so its problems are not reported:
    * nothing in it applies. Only printing, termde neither asks nor remembers the workspace.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task CheckingTheConfigurationLeavesOutAnUntrustedWorkspace()
    {
        await WriteWorkspaceAsync();
        foreach (bool? answer in (bool?[])[null, false])
        {
            using IHost host = BuildHost(new CommandLineOptions { CheckConfig = true }, logProvider: null);
            if (answer is { } trusted)
            {
                host.Services.GetRequiredService<WorkspaceTrustStore>().SetTrust(_folder, trusted);
            }

            await StartHostedServicesAsync(host.Services);
            using StringWriter output = new();
            Assert.Equal(ExitCodes.Success, Program.CheckConfig(host.Services, output));
            Assert.Equal(
                $"""
                Workspace Shop:
                  ~/.termde/workspace.toml ({(answer is null ? "not trusted yet: termde asks when it opens the workspace" : "not trusted")})

                Configuration files:
                  ~/.config/termde/config.toml (does not exist)
                  ~/.termde/settings.toml (not read: the workspace is not trusted)

                warning: ~/.termde/workspace.toml line 4: The folder ~/missing does not exist, so it is left out.

                1 warning.

                """.ReplaceLineEndings(),
                output.ToString());
            Assert.Equal(KeymapSettings.SequenceTimeout.Default, host.Services.GetRequiredService<ISettings>().GetValue(KeymapSettings.SequenceTimeout));
            Assert.Empty(host.Services.GetRequiredService<RecentWorkspaces>().Get());
        }
    }

    /**
    * <summary>
    * Makes the test's folder a workspace named Shop, whose file lists a folder that does
    * not exist, with a settings file that has an error and two warnings.
    * </summary>
    * <returns>A task that completes when the files are written.</returns>
    */
    private async Task WriteWorkspaceAsync()
    {
        Directory.CreateDirectory(Path.Combine(_folder, ".termde"));
        await File.WriteAllTextAsync(
            Path.Combine(_folder, ".termde", "workspace.toml"),
            """
            name = "Shop"

            [[folders]]
            path = "missing"
            """,
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(_folder, ".termde", "settings.toml"),
            """
            [keys]
            sequence-timeout = "slow"
            sequence-timout = 3

            [[keys.bindings]]
            keys = "ctrl+t"
            command = "test.missing"
            """,
            TestContext.Current.CancellationToken);
    }

    /**
    * <summary>
    * The platform services resolve as singletons, with the implementation for the system:
    * the clipboard of the clipboards chosen for the session, and on Linux the freedesktop
    * trash in the user's data directory and the Unix shells.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task PlatformServicesResolve()
    {
        using IHost host = BuildHost(new CommandLineOptions(), logProvider: null);

        Assert.IsType<PathExecutableLocator>(host.Services.GetRequiredService<IExecutableLocator>());
        Assert.Same(host.Services.GetRequiredService<IProcessRunner>(), host.Services.GetRequiredService<IProcessRunner>());
        Assert.Same(host.Services.GetRequiredService<Clipboards>().Clipboard, host.Services.GetRequiredService<IClipboard>());
        ITrash trash = host.Services.GetRequiredService<ITrash>();
        if (OperatingSystem.IsWindows())
        {
            Assert.Throws<PlatformNotSupportedException>(host.Services.GetRequiredService<IShell>);
            await Assert.ThrowsAsync<IOException>(() => trash.MoveToTrashAsync(_folder, TestContext.Current.CancellationToken));
            return;
        }

        Assert.IsType<UnixShell>(host.Services.GetRequiredService<IShell>());
        if (OperatingSystem.IsLinux())
        {
            string file = Path.Combine(_folder, "deleted.txt");
            await File.WriteAllTextAsync(file, "x", TestContext.Current.CancellationToken);

            await trash.MoveToTrashAsync(file, TestContext.Current.CancellationToken);

            Assert.True(File.Exists(Path.Combine(_folder, ".local", "share", "Trash", "files", "deleted.txt")));
        }
    }

    /**
    * <summary>
    * Starting the host opens the files named on the command line in editors, the last one on
    * top with the focus, takes a folder named first as the workspace, and reports a later
    * folder.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostOpensTheFilesNamed()
    {
        string first = Path.Combine(_folder, "first.txt");
        string second = Path.Combine(_folder, "second.txt");
        string folder = Directory.CreateDirectory(Path.Combine(_folder, "sub")).FullName;
        File.WriteAllText(first, "one");
        File.WriteAllText(second, "two");
        using IHost host = BuildHost(new CommandLineOptions { Paths = [_folder, first, folder, second] }, logProvider: null);

        await StartHostedServicesAsync(host.Services);

        Workbench workbench = host.Services.GetRequiredService<Workbench>();
        Assert.Equal(["first.txt", "second.txt"], workbench.Editors.Select(editor => editor.Buffer.Name));
        Assert.Equal("second.txt", workbench.Current.Editor.ActiveView!.Title);
        Assert.Equal(WorkbenchRegion.Editor, workbench.Current.Focus);
        Assert.Equal(2, host.Services.GetRequiredService<BufferManager>().Buffers.Count);
        Notification error = Assert.Single(host.Services.GetRequiredService<INotificationService>().Recent, notification => notification.Severity == NotificationSeverity.Error);
        Assert.StartsWith($"Cannot open {folder}: ", error.Message, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A user's grammar package in the configuration folder adds a file type, and its files are
    * highlighted with its grammar as the host opens them.
    * </summary>
    */
    [Fact]
    public async Task StartingTheHostHighlightsWithAUsersGrammar()
    {
        string package = Path.Combine(_folder, ".config", "termde", "grammars", "notes");
        Directory.CreateDirectory(package);
        File.WriteAllText(
            Path.Combine(package, "package.json"),
            """{ "contributes": { "languages": [{ "id": "notes", "extensions": [".notes"] }], "grammars": [{ "language": "notes", "scopeName": "text.notes", "path": "./notes.json" }] } }""");
        File.WriteAllText(
            Path.Combine(package, "notes.json"),
            """{ "scopeName": "text.notes", "patterns": [{ "name": "keyword.notes", "match": "TODO" }] }""");
        string file = Path.Combine(_folder, "a.notes");
        File.WriteAllText(file, "a TODO\n");
        using IHost host = BuildHost(new CommandLineOptions { Paths = [file] }, logProvider: null);

        await StartHostedServicesAsync(host.Services);

        Editor editor = Assert.Single(host.Services.GetRequiredService<Workbench>().Editors);
        Assert.Equal("notes", editor.Buffer.FileType.Id);

        // The grammar is loaded on another thread, and handed over on the loop
        host.Services.GetRequiredService<EditorLoop>().Attach(new InlineContext());
        Assert.True(SpinWait.SpinUntil(() => editor.Buffer.Highlighter is { IsComplete: true }, TimeSpan.FromSeconds(10)), "The grammar was not loaded.");
        Assert.Contains(editor.Build().Rows[0].Text.Spans, span => span is { Text: "TODO", Style: "syntax.keyword" });
    }

    /**
    * <summary>
    * The file types are one registry, which the configuration's associations go to before
    * the files named open: a file named is detected as its association says, and its editor
    * follows the settings for that file type; an unknown file type is a problem
    * --check-config reports.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostAppliesTheFileTypesConfiguration()
    {
        string configFile = Path.Combine(_folder, "my-config.toml");
        string notes = Path.Combine(_folder, "notes.txt");
        File.WriteAllText(notes, "x = 1\n");
        await File.WriteAllTextAsync(
            configFile,
            """
            [files.associations]
            "notes.txt" = "python"
            "*.tpl" = "pyhton"

            [file-types.python]
            editor.tab-size = 7
            """,
            TestContext.Current.CancellationToken);
        using IHost host = BuildHost(new CommandLineOptions { ConfigFile = configFile, Paths = [notes] }, logProvider: null);
        IServiceProvider services = host.Services;
        FileTypeRegistry fileTypes = services.GetRequiredService<FileTypeRegistry>();
        Assert.Same(fileTypes, services.GetRequiredService<IFileTypes>());
        Assert.Same(fileTypes, services.GetRequiredService<BufferManager>().FileTypes);

        await StartHostedServicesAsync(services);

        Editor editor = Assert.Single(services.GetRequiredService<Workbench>().Editors);
        Assert.Equal(("python", FileTypeSource.Association), (editor.Buffer.FileType.Id, editor.Buffer.FileTypeSource));
        Assert.Equal(7, editor.Options.TabSize);

        using StringWriter check = new();
        Assert.Equal(ExitCodes.Success, Program.CheckConfig(services, check));
        Assert.Contains("~/my-config.toml line 3: There is no file type pyhton; did you mean python?", check.ToString(), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * Starting the host in a workspace restores its session, at the window's size, before the
    * files named on the command line open, so the last of those is on top; saving writes them
    * all back. A plain folder's session file is not read.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostRestoresTheSessionBeforeTheFilesNamed()
    {
        foreach (string name in new[] { "a.txt", "b.txt", "c.txt" })
        {
            File.WriteAllText(Path.Combine(_folder, name), name);
        }

        string state = Directory.CreateDirectory(Path.Combine(_folder, ".termde", "state")).FullName;
        File.WriteAllText(Path.Combine(state, SessionService.FileName), """
            version = 1
            [editors]
            recent = [1, 0]
            [[editors.tabs]]
            path = "a.txt"
            selections = [[0, 1, 0, 2]]
            [[editors.tabs]]
            path = "b.txt"
            [workbench]
            side-panel-width = 41
            focus = "editor"

            """);
        using (IHost plain = BuildHost(new CommandLineOptions(), logProvider: null))
        {
            await StartHostedServicesAsync(plain.Services);
            Assert.Empty(plain.Services.GetRequiredService<Workbench>().Editors);
        }

        File.WriteAllText(Path.Combine(_folder, ".termde", "workspace.toml"), "name = \"Session\"\n");
        using IHost host = BuildHost(new CommandLineOptions { Paths = [_folder, Path.Combine(_folder, "c.txt")] }, logProvider: null);
        await StartHostedServicesAsync(host.Services);

        Workbench workbench = host.Services.GetRequiredService<Workbench>();
        Assert.Equal(80, workbench.Current.Layout.StatusBar.Bounds.Width);
        Assert.Equal(["a.txt", "b.txt", "c.txt"], workbench.Editors.Select(editor => editor.Buffer.Name));
        Assert.Equal("c.txt", workbench.ActiveEditor!.Buffer.Name);
        Assert.Equal(new Termde.Sdk.Text.Selection(1, 2), workbench.Editors[0].Selections.Primary);
        Assert.Equal(41, workbench.GetPanelSize(WorkbenchRegion.SidePanel));

        Assert.True(host.Services.GetRequiredService<SessionService>().Save());
        string saved = File.ReadAllText(Path.Combine(state, SessionService.FileName));
        Assert.Contains("path = \"c.txt\"", saved);
        Assert.Contains("recent = [2, 1, 0]", saved);
    }

    /**
    * <summary>
    * Starting the host makes the workbench the dialog service and starts asking about files
    * changed on disk: a buffer with unsaved changes whose file changed is asked about in a
    * dialog, which has the keys, and Enter keeps the changes.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task StartingTheHostAsksAboutFilesChangedOnDisk()
    {
        string path = Path.Combine(_folder, "a.txt");
        File.WriteAllText(path, "one");
        using IHost host = BuildHost(new CommandLineOptions { Paths = [_folder, path] }, logProvider: null);
        IServiceProvider services = host.Services;
        InlineContext loop = new();
        services.GetRequiredService<EditorLoop>().Attach(loop);
        await StartHostedServicesAsync(services);
        Workbench workbench = services.GetRequiredService<Workbench>();
        Assert.Same(workbench, services.GetRequiredService<IDialogService>());
        workbench.SetWindowSize(80, 24);

        // The rest runs as on the loop's thread, where the answers arrive through its context
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(loop);
        try
        {
            EditorBuffer buffer = Assert.Single(services.GetRequiredService<BufferManager>().Buffers);
            buffer.Text.Insert(3, "!");
            File.WriteAllText(path, "two");
            services.GetRequiredService<BufferManager>().CheckAll();
            Assert.Equal("File Changed on Disk", workbench.Current.Dialog?.Title);

            services.GetRequiredService<IKeyInput>().Press(Termde.Sdk.Keys.KeyChord.Parse("enter"));
            Assert.Null(workbench.Current.Dialog);
            Assert.Equal(DiskState.InSync, buffer.DiskState);
            Assert.Equal("one!", buffer.Text.Current.GetText());
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /**
    * <summary>
    * The parsed command line is available to every service.
    * </summary>
    */
    [Fact]
    public void CommandLineOptionsAreRegistered()
    {
        CommandLineOptions options = new() { Paths = ["src"] };
        using IHost host = BuildHost(options, logProvider: null);

        Assert.Same(options, host.Services.GetRequiredService<CommandLineOptions>());
    }

    /**
    * <summary>
    * Messages at or above --log-level reach the log file; those below it do not.
    * </summary>
    */
    [Fact]
    public void LogFileReceivesMessagesAtTheChosenLevel()
    {
        string logFile = Path.Combine(_folder, "test.log");
        using (FileLoggerProvider provider = new(logFile, TimeProvider.System))
        {
            using IHost host = BuildHost(new CommandLineOptions { LogLevel = LogLevel.Warning }, provider);
            ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Termde.Test");

            logger.Log(LogLevel.Warning, default, "kept", null, (state, _) => state);
            logger.Log(LogLevel.Information, default, "dropped", null, (state, _) => state);
        }

        string log = File.ReadAllText(logFile);
        Assert.Contains("WRN Termde.Test: kept\n", log, StringComparison.Ordinal);
        Assert.DoesNotContain("dropped", log, StringComparison.Ordinal);
    }

    /**
    * <summary>
    * The exit code: 128 plus the signal number after a signal (even if the terminal also
    * closed, as on a hang-up), 1 when the terminal went away, otherwise 0.
    * </summary>
    */
    [Fact]
    public void ExitCodeReflectsHowTermdeEnded()
    {
        Assert.Equal(0, Program.ChooseExitCode(FrontendExitReason.UserQuit, null));
        Assert.Equal(1, Program.ChooseExitCode(FrontendExitReason.TerminalClosed, null));
        Assert.Equal(143, Program.ChooseExitCode(FrontendExitReason.StopRequested, TerminationSignal.Terminate));
        Assert.Equal(129, Program.ChooseExitCode(FrontendExitReason.TerminalClosed, TerminationSignal.Hangup));
    }

    /**
    * <summary>
    * Opens a menu, reads its rows, and closes it.
    * </summary>
    * <param name="workbench">The workbench.</param>
    * <param name="id">The menu's id.</param>
    * <returns>The rows.</returns>
    */
    private static MenuRowView[] MenuRows(IWorkbench workbench, string id)
    {
        Assert.True(workbench.OpenMenu(id));
        MenuRowView[] rows = [.. Assert.IsType<MenuView>(workbench.Current.MenuBar.Menu).Rows];
        workbench.CloseMenu();
        return rows;
    }

    /**
    * <summary>
    * Starts the hosted services only: TermdeHostLifetime would register signal handlers. As
    * Program does, the editor loop's context is on the thread meanwhile, so what they await
    * waits for the loop instead of changing the workbench beside them (findings/0045).
    * </summary>
    * <param name="services">The host's services.</param>
    * <returns>A task that completes when they started.</returns>
    */
    private static async Task StartHostedServicesAsync(IServiceProvider services)
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new EditorLoopSynchronizationContext(services.GetRequiredService<EditorLoop>()));
        try
        {
            // Each starts at once, so nothing here resumes through the loop, which runs only when a test attaches it
            foreach (IHostedService hostedService in services.GetServices<IHostedService>())
            {
                await hostedService.StartAsync(TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    /**
    * <summary>
    * Builds the host with a recording terminal device and directories in the temporary folder.
    * </summary>
    * <param name="options">The command line.</param>
    * <param name="logProvider">The log file provider, or null.</param>
    * <param name="colors">Whether the terminal shows colors; found from the environment when null.</param>
    * <returns>The host.</returns>
    */
    private IHost BuildHost(CommandLineOptions options, ILoggerProvider? logProvider, ColorSupport? colors = null)
    {
        // The workspace is the temporary folder unless the test opens another, never the folder the tests run in
        options = options.Path is null ? options with { Paths = [_folder] } : options;
        XdgBaseDirectories baseDirectories = new(_ => null, _folder);
        return TermdeHost.Build(options, baseDirectories, new XdgAppDirectories(baseDirectories), logProvider, services =>
        {
            services.AddSingleton<ITerminalDevice>(new RecordingTerminalDevice());
            if (colors is not null)
            {
                services.AddSingleton(colors);
            }
        });
    }

    /**
    * <summary>
    * A synchronization context that runs work posted to it at once, on the caller's thread,
    * so the editor loop needs no frontend in the tests.
    * </summary>
    */
    private sealed class InlineContext : SynchronizationContext
    {
        /** <inheritdoc/> */
        public override void Post(SendOrPostCallback d, object? state)
        {
            d(state);
        }
    }
}
