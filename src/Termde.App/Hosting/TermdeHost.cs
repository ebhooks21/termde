/**
* TermdeHost.cs
* Author: Eric Hooks, 2026
* Purpose: Builds the .NET Generic Host that wires termde together: the service container
* with the platform services and the command system, logging to the log file, and the host
* lifetime that handles termination signals.
*/

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Termde.App.CommandLine;
using Termde.Core.Buffers;
using Termde.Core.Commands;
using Termde.Core.Completion;
using Termde.Core.Configuration;
using Termde.Core.Context;
using Termde.Core.Diagnostics;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Explorer;
using Termde.Core.Extensions;
using Termde.Core.FileTypes;
using Termde.Core.Files;
using Termde.Core.Keymaps;
using Termde.Core.LanguageServers;
using Termde.Core.Languages;
using Termde.Core.Navigation;
using Termde.Core.Notifications;
using Termde.Core.Platform.Clipboard;
using Termde.Core.Platform.Processes;
using Termde.Core.Platform.Trash;
using Termde.Core.Platform;
using Termde.Core.Sessions;
using Termde.Core.Syntax;
using Termde.Core.Themes;
using Termde.Core.Threading;
using Termde.Core.VersionControl;
using Termde.Core.Views;
using Termde.Core.Vim;
using Termde.Core.Workspaces;
using Termde.Core;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.FileFinder;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Lsp;
using Termde.Sdk.Commands;
using Termde.Sdk.Completion;
using Termde.Sdk.Configuration;
using Termde.Sdk.Context;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Events;
using Termde.Sdk.Extensions;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Keymaps;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Navigation;
using Termde.Sdk.Notifications;
using Termde.Sdk.Syntax;
using Termde.Sdk.Themes;
using Termde.Sdk.Threading;
using Termde.Sdk.VersionControl;
using Termde.Sdk.Views;
using Termde.Sdk.Workspaces;
using Termde.Tui.Input;
using Termde.Tui.Rendering;
using Termde.Tui.Terminal.Unix;
using Termde.Tui.Terminal;
using Termde.Tui;
using Termde.Vcs.Git;

namespace Termde.App.Hosting;

/**
* <summary>
* Creates the host. It starts from an empty builder: the default builder would add console
* logging (the terminal belongs to the renderer), read appsettings.json and environment
* variables (termde has its own configuration system), and interpret the command line itself.
* </summary>
*/
internal static class TermdeHost
{
    /**
    * <summary>
    * Builds the host with every termde service registered.
    * </summary>
    * <param name="options">The parsed command line.</param>
    * <param name="baseDirectories">The user's XDG directories, where the trash is.</param>
    * <param name="directories">Where termde keeps its files.</param>
    * <param name="logProvider">Writes the log file, or null to run without one. The caller owns
    * it and disposes it after the host, so shutdown messages are still written.</param>
    * <param name="replaceServices">Changes registrations after the defaults, for tests (for
    * example a fake terminal device); null in the real application.</param>
    * <returns>The host, not yet started.</returns>
    */
    public static IHost Build(
        CommandLineOptions options,
        XdgBaseDirectories baseDirectories,
        IAppDirectories directories,
        ILoggerProvider? logProvider,
        Action<IServiceCollection>? replaceServices = null)
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = ProductInfo.Name,
            ContentRootPath = Environment.CurrentDirectory,
        });

        // Report wiring mistakes when the host is built, not when a service is first used
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        }));

        builder.Logging.SetMinimumLevel(options.LogLevel);
        if (logProvider is not null)
        {
            builder.Logging.AddProvider(logProvider);
        }

        // Startup values and platform services
        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(baseDirectories);
        builder.Services.AddSingleton(directories);
        builder.Services.AddSingleton(TimeProvider.System);
        AddPlatformServices(builder.Services);
        AddCommandSystem(builder.Services);
        AddExtensions(builder.Services);
        AddKeymaps(builder.Services);
        AddConfiguration(builder.Services);
        AddWorkbench(builder.Services);
        AddBuffers(builder.Services);
        AddVersionControl(builder.Services);
        AddDiagnostics(builder.Services);
        AddLanguageServers(builder.Services);
        AddEditors(builder.Services);

        // The terminal frontend
        builder.Services.AddSingleton<ITerminalDevice>(CreateTerminalDevice);
        builder.Services.AddSingleton<TerminalSession>();
        builder.Services.AddSingleton(_ => TerminalColors.Detect());
        builder.Services.AddSingleton<TerminalFrontend>();

        // The host lifetime, also resolvable by its own type so Program can ask which signal ended termde
        builder.Services.AddSingleton<TermdeHostLifetime>();
        builder.Services.AddSingleton<IHostLifetime>(services => services.GetRequiredService<TermdeHostLifetime>());

        replaceServices?.Invoke(builder.Services);
        return builder.Build();
    }

    /**
    * <summary>
    * Registers the platform services other than directories and the terminal device: program
    * lookup and launching, the shells, the clipboard, and the trash.
    * </summary>
    * <param name="services">The service collection.</param>
    */
    private static void AddPlatformServices(IServiceCollection services)
    {
        services.AddSingleton<IExecutableLocator, PathExecutableLocator>();
        services.AddSingleton<ProcessRunner>();
        services.AddSingleton<IProcessRunner>(services => services.GetRequiredService<ProcessRunner>());
        services.AddSingleton<IProcessStarter>(services => services.GetRequiredService<ProcessRunner>());
        services.AddSingleton<IShell>(CreateShell);
        services.AddSingleton(services => CommandClipboard.Detect(
            Environment.GetEnvironmentVariable,
            services.GetRequiredService<IExecutableLocator>(),
            services.GetRequiredService<IProcessRunner>(),
            services.GetRequiredService<IEventBus>(),
            services.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton(services => services.GetRequiredService<Clipboards>().Clipboard);
        services.AddSingleton<ITrash>(CreateTrash);
    }

    /**
    * <summary>
    * Registers the command system: the event bus, context keys, notifications, the command
    * registry and dispatcher, the built-in commands, and their registration at startup.
    * </summary>
    * <param name="services">The service collection.</param>
    */
    private static void AddCommandSystem(IServiceCollection services)
    {
        services.AddSingleton<IEventBus, EventBus>();
        services.AddSingleton<IContextKeys, ContextKeys>();
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<CommandRegistry>();
        services.AddSingleton<ICommandRegistry>(services => services.GetRequiredService<CommandRegistry>());
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();

        // Each feature adds its command source here, and its default key bindings in AddKeymaps
        services.AddSingleton<ApplicationCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<ApplicationCommands>());
        services.AddSingleton<WorkbenchCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<WorkbenchCommands>());
        services.AddSingleton<TreeCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<TreeCommands>());
        services.AddSingleton<LayoutCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<LayoutCommands>());
        services.AddSingleton<IconBarCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<IconBarCommands>());
        services.AddSingleton<KeyBindingsView>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<KeyBindingsView>());
        services.AddSingleton<EditorCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<EditorCommands>());
        services.AddSingleton<EditingCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<EditingCommands>());
        services.AddSingleton<ClipboardCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<ClipboardCommands>());
        services.AddSingleton<TabCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<TabCommands>());
        services.AddSingleton<MenuCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<MenuCommands>());
        services.AddSingleton<DialogCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<DialogCommands>());
        services.AddSingleton<FindCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<FindCommands>());
        services.AddSingleton<FileCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<FileCommands>());
        services.AddSingleton<CommandPalette>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<CommandPalette>());
        services.AddSingleton<ExplorerCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<ExplorerCommands>());
        services.AddSingleton<ExplorerFileCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<ExplorerFileCommands>());
        services.AddSingleton<WorkspaceCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<WorkspaceCommands>());
        services.AddSingleton<SettingsEditor>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<SettingsEditor>());
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<ColorschemePicker>());
        services.AddSingleton<ExFileCommands>();
        services.AddSingleton<IExCommandContributor>(services => services.GetRequiredService<ExFileCommands>());
        services.AddSingleton<IExCommandContributor, ExQuitCommands>();
        services.AddSingleton<IExCommandContributor, ExSettingCommands>();
        services.AddSingleton<ExIdeCommands>();
        services.AddSingleton<ExCommandTable>();
        services.AddSingleton<VimEngine>();
        services.AddSingleton<VimCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<VimCommands>());

        // Registers the contributed commands when the host starts, before the frontend runs
        services.AddHostedService<CommandRegistration>();
    }

    /**
    * <summary>
    * Registers termde's extensions and the host that turns them on and off by their settings:
    * it registers their commands when termde starts, and hands on their settings, key
    * bindings, and menu items with the built-in features'.
    * </summary>
    * <param name="services">The service collection.</param>
    */
    private static void AddExtensions(IServiceCollection services)
    {
        // termde's built-in extensions, registered as extensions only: the host adds what they bring while they are on
        services.AddSingleton<IExtension, FileFinderExtension>();
        services.AddSingleton<IExtension, CppExtension>();
        services.AddSingleton<IExtension, CSharpExtension>();
        services.AddSingleton<IExtension, GoExtension>();
        services.AddSingleton<IExtension, PythonExtension>();
        services.AddSingleton<IExtension, RustExtension>();
        services.AddSingleton<IExtension, TypeScriptExtension>();

        services.AddSingleton<ExtensionHost>();
        services.AddSingleton<ISettingContributor>(services => services.GetRequiredService<ExtensionHost>());

        // Turns the extensions on when the host starts, after CommandRegistration and before KeyBindingRegistration
        services.AddHostedService<ExtensionLoading>();
    }

    /**
    * <summary>
    * Registers the keymap, key input, and the features' default key bindings.
    * </summary>
    * <param name="services">The service collection.</param>
    */
    private static void AddKeymaps(IServiceCollection services)
    {
        services.AddSingleton<Keymap>();
        services.AddSingleton<IKeymap>(services => services.GetRequiredService<Keymap>());
        services.AddSingleton<KeyPlayer>();
        services.AddSingleton<IKeyInput, KeyInput>();

        // Each feature adds its default key bindings here
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<ApplicationCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<WorkbenchCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<TreeCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<ExplorerFileCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<LayoutCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<IconBarCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<KeyBindingsView>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<CommandPalette>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<EditorCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<EditingCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<TabCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<MenuCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<DialogCommands>());

        // After the dialogs', so Enter and Space change the setting selected in the settings list rather than choose it
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<SettingsEditor>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<ColorschemePicker>());

        // After the menus' and the editor's, so the find bar's keys (Alt+W, Escape) come first where they apply
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<FindCommands>());

        // The extensions' last, so one of theirs wins over a built-in binding for the same keys
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<ExtensionHost>());
        services.AddSingleton<DefaultLayer>();

        // Each feature adds its bindings for the presets here; the preset chosen fills the preset layer
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<EditorCommands>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<EditingCommands>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<ClipboardCommands>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<TabCommands>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<TreeCommands>());

        // Before the find bar's, whose Escape in Normal mode closes the bar
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<VimCommands>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<FindCommands>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<FileCommands>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<ExplorerFileCommands>());

        // After Vim's, whose Escape and page keys mean the box of info while it is open, and before the completions', which close first
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<CodeCommands>());

        // After the editing's and Vim's, whose Tab, Enter, and Ctrl+N mean the list while it is open
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<CompletionCommands>());

        // The extensions' last, so the file finder's Ctrl+F wins over the find bar's
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<ExtensionHost>());
        services.AddSingleton<PresetLayer>();

        // Sets the default and preset layers when the host starts, after CommandRegistration has registered the commands
        services.AddHostedService<KeyBindingRegistration>();
    }

    /**
    * <summary>
    * Adds the editor loop, the settings, the file types, the workspace, and the configuration
    * files: the workspace is opened when the host starts, then the user's file and, in a
    * workspace the user trusts, the workspace's are read, and all are watched while termde
    * runs. What the
    * user answered about trusting workspaces, and the workspaces opened lately, are kept in
    * the state folder.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddConfiguration(IServiceCollection services)
    {
        services.AddSingleton<EditorLoop>();
        services.AddSingleton<IEditorLoop>(services => services.GetRequiredService<EditorLoop>());
        services.AddSingleton<Settings>();
        services.AddSingleton<ISettings>(services => services.GetRequiredService<Settings>());
        services.AddSingleton(services => ConfigurationFiles.Locate(
            services.GetRequiredService<CommandLineOptions>().ConfigFile,
            services.GetRequiredService<IAppDirectories>().ConfigDirectory,
            services.GetRequiredService<CommandLineOptions>().Path,
            Environment.CurrentDirectory,
            services.GetRequiredService<XdgBaseDirectories>().Home));
        services.AddSingleton<ConfigurationService>();
        services.AddSingleton<ConfigurationWriter>();
        services.AddSingleton<SettingChanger>();

        // The file types, which the configuration's associations and settings for file types name; each feature adds its own
        services.AddSingleton<IFileTypeContributor, BuiltInFileTypes>();

        // The languages of the bundled packages and the user's, after the built-in types, which stand for theirs
        services.AddSingleton(services => new LanguageRegistry(
            [.. LanguageRegistry.BundledPackages(), .. LanguageRegistry.UserPackages(services.GetRequiredService<IAppDirectories>().ConfigDirectory)],
            services.GetRequiredService<ILogger<LanguageRegistry>>()));
        services.AddSingleton<IFileTypeContributor>(services => services.GetRequiredService<LanguageRegistry>());
        services.AddSingleton<FileTypeRegistry>();
        services.AddSingleton<IFileTypes>(services => services.GetRequiredService<FileTypeRegistry>());
        services.AddSingleton(services => new WorkspaceTrustStore(
            Path.Combine(services.GetRequiredService<IAppDirectories>().StateDirectory, WorkspaceTrustStore.FileName),
            services.GetRequiredService<ILogger<WorkspaceTrustStore>>()));
        services.AddSingleton(services => new RecentWorkspaces(
            Path.Combine(services.GetRequiredService<IAppDirectories>().StateDirectory, RecentWorkspaces.FileName),
            services.GetRequiredService<ILogger<RecentWorkspaces>>()));
        services.AddSingleton<WorkspaceService>();
        services.AddSingleton<IWorkspace>(services => services.GetRequiredService<WorkspaceService>());
        services.AddSingleton<WorkspaceSwitch>();
        services.AddSingleton<IWorkspaceFiles, WorkspaceFiles>();

        // Each feature adds its settings here
        services.AddSingleton<ISettingContributor, KeymapSettings>();
        services.AddSingleton<ISettingContributor, InputSettings>();
        services.AddSingleton<ISettingContributor, FileSettings>();
        services.AddSingleton<ISettingContributor, BufferSettings>();
        services.AddSingleton<ISettingContributor, WorkbenchSettings>();
        services.AddSingleton<ISettingContributor, EditorSettings>();
        services.AddSingleton<ISettingContributor, ExplorerSettings>();
        services.AddSingleton<ISettingContributor, VersionControlSettings>();
        services.AddSingleton<ISettingContributor, VimSettings>();

        // Opens the workspace first, so the configuration is loaded knowing whether the workspace's file applies
        services.AddHostedService<WorkspaceOpening>();
        // Loads the files when the host starts, after KeyBindingRegistration has set the default bindings
        services.AddHostedService<ConfigurationLoading>();
    }

    /**
    * <summary>
    * Registers the workbench: the core's model of the window, which the frontend draws, the
    * theme it is drawn in, made of the tokens each feature defines, the icon bar's entries,
    * the menus' items, and the dialogs, which features ask through IDialogService.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddWorkbench(IServiceCollection services)
    {
        services.AddSingleton<IThemeTokenContributor, WorkbenchThemeTokens>();
        services.AddSingleton<IThemeTokenContributor, ExplorerThemeTokens>();
        services.AddSingleton<IThemeTokenContributor, VersionControlThemeTokens>();
        services.AddSingleton<IThemeTokenContributor, WorkspaceThemeTokens>();
        services.AddSingleton<IThemeTokenContributor, SyntaxThemeTokens>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<IThemeService>(services => services.GetRequiredService<ThemeService>());
        services.AddSingleton(services => new ColorschemeCatalog(
            services.GetRequiredService<IAppDirectories>().ConfigDirectory,
            services.GetRequiredService<ConfigurationFiles>(),
            services.GetRequiredService<IThemeService>()));
        services.AddSingleton(services => new ColorSupport(services.GetRequiredService<TerminalColors>().ShowsColors));
        services.AddSingleton<ColorschemeService>();
        services.AddSingleton<ColorschemePicker>();
        services.AddSingleton<Workbench>();
        services.AddSingleton<IWorkbench>(services => services.GetRequiredService<Workbench>());
        services.AddSingleton<IDialogService>(services => services.GetRequiredService<Workbench>());

        // Each feature adds its icon bar entries here
        services.AddSingleton<IIconBarContributor>(services => services.GetRequiredService<ExplorerCommands>());
        services.AddSingleton<IIconBarContributor>(services => services.GetRequiredService<SourceControlView>());

        // Adds the entries when the host starts, after ConfigurationLoading, so the icons are drawn in the style set
        services.AddHostedService<IconBarRegistration>();

        // Each feature adds its menu items here
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<FileCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<ApplicationCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<EditingCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<ClipboardCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<FindCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<TabCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<CommandPalette>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<LayoutCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<ExplorerCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<ExplorerFileCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<SourceControlView>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<VersionControlCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<KeyBindingsView>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<WorkspaceCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<SettingsEditor>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<ColorschemePicker>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<VimCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<ExtensionHost>());

        // Adds the items when the host starts; they show while their commands are registered
        services.AddHostedService<MenuRegistration>();
    }

    /**
    * <summary>
    * Registers the buffer manager: the open buffers, their files, and the watching of them;
    * and what highlights them.
    * The container disposes it, closing every file, when the host stops.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddBuffers(IServiceCollection services)
    {
        services.AddSingleton<BufferManager>();

        // Highlights the buffers from the start, before any editor follows one
        services.AddSingleton<TextMateGrammars>();
        services.AddSingleton<SyntaxService>();
        services.AddSingleton<SemanticTokensService>();
        services.AddSingleton<ISemanticTokens>(services => services.GetRequiredService<SemanticTokensService>());
        services.AddHostedService<SyntaxHighlighting>();
    }

    /**
    * <summary>
    * Registers version control: git, what follows the repositories, and what shows them. It
    * hears of edits before the editors do, so it comes before them.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddVersionControl(IServiceCollection services)
    {
        services.AddSingleton<GitRunner>();
        services.AddSingleton<IVersionControlProvider, GitProvider>();
        services.AddSingleton(services => new GitAskpass(
            Path.Combine(AppContext.BaseDirectory, "termde-askpass"),
            services.GetRequiredService<IDialogService>(),
            services.GetRequiredService<IEditorLoop>(),
            services.GetRequiredService<ILogger<GitAskpass>>()));
        services.AddSingleton<VersionControlService>();
        services.AddSingleton<LineChangeService>();
        services.AddSingleton<VersionControlView>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<VersionControlView>());
        services.AddSingleton<DiffView>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<DiffView>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<DiffView>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<DiffView>());
        services.AddSingleton<SourceControlView>();
        services.AddSingleton<VersionControlActions>();
        services.AddSingleton<VersionControlCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<VersionControlCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<VersionControlCommands>());
        services.AddHostedService<VersionControlRunning>();
    }

    /**
    * <summary>
    * Registers the problems found in files, and the list of them.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddDiagnostics(IServiceCollection services)
    {
        services.AddSingleton<DiagnosticsService>();
        services.AddSingleton<IDiagnostics>(services => services.GetRequiredService<DiagnosticsService>());
        services.AddSingleton<PlaceHistory>();
        services.AddSingleton<ProblemsList>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<ProblemsList>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<ProblemsList>());
        services.AddSingleton<IPresetKeyBindingContributor>(services => services.GetRequiredService<ProblemsList>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<ProblemsList>());
    }

    /**
    * <summary>
    * Registers the language servers: those known, from the extensions and the configuration,
    * the service that runs them for the open files, their commands, and the completing of what is
    * typed, which asks them.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddLanguageServers(IServiceCollection services)
    {
        services.AddSingleton<ILanguageServerContributor>(services => services.GetRequiredService<ExtensionHost>());
        services.AddSingleton(services => new LanguageServerRegistry(services.GetServices<ILanguageServerContributor>, services.GetRequiredService<IEventBus>()));
        services.AddSingleton<LanguageServerService>();
        services.AddSingleton<ILanguageServers, ShownLanguageServers>();
        services.AddSingleton<LanguageServerCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<LanguageServerCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<LanguageServerCommands>());

        // Before FileOpening opens any file
        services.AddHostedService<LanguageServerRunning>();

        services.AddSingleton<ICompletionProvider>(services => services.GetRequiredService<LanguageServerService>());
        services.AddSingleton<CompletionService>();
        services.AddSingleton<CompletionCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<CompletionCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<CompletionCommands>());

        services.AddSingleton<IWorkspaceEditor, WorkspaceEditor>();
        services.AddSingleton<ICodeNavigator>(services => services.GetRequiredService<LanguageServerService>());
        services.AddSingleton<CodeNavigation>();
        services.AddSingleton<CodeNotes>();
        services.AddSingleton<CodeCommands>();
        services.AddSingleton<ICommandContributor>(services => services.GetRequiredService<CodeCommands>());
        services.AddSingleton<IKeyBindingContributor>(services => services.GetRequiredService<CodeCommands>());
        services.AddSingleton<IMenuContributor>(services => services.GetRequiredService<CodeCommands>());
    }

    /**
    * <summary>
    * Registers the editor service, which shows buffers in the workbench's editors, the file
    * actions, which open, save, and close files and ask the user's questions about them, the
    * Explorer and what its file commands do, the question about files changed on disk while
    * their buffers had unsaved changes, the primary selection, the session, and the opening
    * of the files named on the command line.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddEditors(IServiceCollection services)
    {
        services.AddSingleton<EditorService>();
        services.AddSingleton<FileActions>();
        services.AddSingleton<IFileOpener>(services => services.GetRequiredService<FileActions>());
        services.AddSingleton<IGitIgnoreChecker, GitIgnoreChecker>();
        services.AddSingleton<FileExplorer>();
        services.AddSingleton<ExplorerFileActions>();
        services.AddSingleton<DiskChangeConfirmation>();

        // Watches the buffers from the start, before FileOpening opens any
        services.AddHostedService<DiskChangeWatching>();

        // Follows the mouse for the primary selection from the start
        services.AddSingleton<PrimarySelection>();
        services.AddHostedService<PrimarySelectionWatching>();

        AddSession(services);

        // Opens the files when the host starts, after IconBarRegistration, so a file is on top with the focus
        services.AddHostedService<FileOpening>();
    }

    /**
    * <summary>
    * Registers the session: the features that keep part of it, and its restoring when the
    * host starts in a workspace. Program saves it as termde exits.
    * </summary>
    * <param name="services">The services.</param>
    */
    private static void AddSession(IServiceCollection services)
    {
        // The parts are restored in this order: the workbench's last, as it gives the focus back after the editors took it
        services.AddSingleton<ISessionPart>(services => services.GetRequiredService<CommandPalette>());
        services.AddSingleton<ISessionPart>(services => services.GetRequiredService<FileExplorer>());
        services.AddSingleton<ISessionPart, EditorSession>();
        services.AddSingleton<ISessionPart, WorkbenchSession>();
        services.AddSingleton<SessionService>();

        // Restores it after DiskChangeWatching, so the buffers it opens are watched, and before FileOpening
        services.AddHostedService<SessionRestoring>();
    }

    /**
    * <summary>
    * Creates the shells for the current operating system.
    * </summary>
    * <param name="services">The service container.</param>
    * <returns>The shells.</returns>
    * <exception cref="PlatformNotSupportedException">On Windows, until Phase 15.</exception>
    */
    private static IShell CreateShell(IServiceProvider services)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("termde does not support Windows shells yet (planned for Phase 15).");
        }

        return new UnixShell();
    }

    /**
    * <summary>
    * Creates the trash for the current operating system: the freedesktop.org trash on Linux
    * and other Unix desktops; none yet on macOS (Phase 16) and Windows (Phase 15), whose own
    * trash is what their file managers show.
    * </summary>
    * <param name="services">The service container.</param>
    * <returns>The trash.</returns>
    */
    private static ITrash CreateTrash(IServiceProvider services)
    {
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsWindows())
        {
            return new UnavailableTrash("termde cannot use this system's trash yet.");
        }

        return new FreedesktopTrash(
            services.GetRequiredService<XdgBaseDirectories>(),
            services.GetRequiredService<IExecutableLocator>(),
            services.GetRequiredService<IProcessRunner>(),
            services.GetRequiredService<TimeProvider>(),
            services.GetRequiredService<ILogger<FreedesktopTrash>>());
    }

    /**
    * <summary>
    * Creates the terminal device for the current operating system.
    * </summary>
    * <param name="services">The service container.</param>
    * <returns>The device.</returns>
    * <exception cref="PlatformNotSupportedException">On Windows, until Phase 15.</exception>
    */
    private static ITerminalDevice CreateTerminalDevice(IServiceProvider services)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("termde does not support the Windows console yet (planned for Phase 15).");
        }

        return new UnixTerminalDevice(services.GetRequiredService<ILogger<UnixTerminalDevice>>());
    }
}
