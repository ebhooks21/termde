/**
* RealServerDiagnosticsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Runs each built-in language server that is installed on a file with a mistake: the
* problem must show where the mistake is, and go when it is corrected. The class is apart from
* RealServerTests so the two run at the same time.
*/

using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Buffers;
using Termde.Core.Configuration;
using Termde.Core.Diagnostics;
using Termde.Core.Editors;
using Termde.Core.Events;
using Termde.Core.Files;
using Termde.Core.LanguageServers;
using Termde.Core.Notifications;
using Termde.Core.Platform.Processes;
using Termde.Core.Tests;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Lsp;
using Termde.Sdk.Configuration;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.LanguageServers;
using Termde.Sdk.Text;
using Termde.Sdk.Workspaces;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* Tests for the problems real language servers find; those not installed are skipped.
* </summary>
*/
public sealed class RealServerDiagnosticsTests : RealServerProject
{
    /**
    * <summary>
    * The problem a server finds in a file shows where it is, and goes once an edit takes it
    * away. This is what tells whether a server that must be asked is: Roslyn's says nothing by
    * itself.
    * </summary>
    * <param name="server">The server's id.</param>
    * <param name="project">The file that marks the project, its name on the first line.</param>
    * <param name="shown">The file with the problem, its name on the first line; the wrong text is between the $ signs.</param>
    * <param name="right">What to write in place of the wrong text.</param>
    */
    [Theory]
    [InlineData(CppExtension.ServerId, "compile_flags.txt\n-Wall\n", "main.c\nint main(void) { /* é😀 */ return $wrong$; }\n", "0")]
    [InlineData(CSharpExtension.ServerId, "a.csproj\n<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n", "Use.cs\nclass Use { int M() { /* é😀 */ return $\"a\"$; } }\n", "0")]
    [InlineData(GoExtension.ServerId, "go.mod\nmodule example.com/a\n\ngo 1.21\n", "main.go\npackage main\n\nfunc main() { /* é😀 */ $wrong$ }\n", "println()")]
    [InlineData(PythonExtension.ServerId, "pyproject.toml\n[project]\nname = \"a\"\nversion = \"1\"\n", "main.py\nx = \"é😀\"; $wrong$\n", "0")]
    [InlineData(RustExtension.ServerId, "Cargo.toml\n[package]\nname = \"a\"\nversion = \"0.1.0\"\nedition = \"2021\"\n", "src/main.rs\nfn main() { /* é😀 */ let _x: i32 = $\"a\"$; }\n", "0")]
    [InlineData(TypeScriptExtension.ServerId, "tsconfig.json\n{}\n", "main.ts\n/* é😀 */ export const x: number = $wrong$;\n", "0")]
    public async Task AServerFindsAProblem(string server, string project, string shown, string right)
    {
        LanguageServerDefinition definition = Definitions().Single(definition => definition.Id == server);
        PathExecutableLocator locator = new();
        ProcessRunner runner = new(locator, NullLogger<ProcessRunner>.Instance);
        Assert.SkipWhen(locator.Find(definition.Command) is null, $"{definition.Command} is not installed.");
        Write(project);
        string path = Write(shown);
        string text = shown[(shown.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        TextSpan wrong = TextSpan.FromBounds(text.IndexOf('$', StringComparison.Ordinal), text.LastIndexOf('$') - 1);

        TestEditorLoop loop = new();
        EventBus events = new(NullLogger<EventBus>.Instance);
        Settings settings = new();
        foreach (SettingDefinition setting in new FileSettings().GetSettings().Concat(new BufferSettings().GetSettings()).Concat(new EditorSettings().GetSettings()))
        {
            settings.Register(setting);
        }

        NotificationService notifications = new(events, TimeProvider.System, NullLogger<NotificationService>.Instance);
        using BufferManager buffers = new(settings, notifications, events, loop, TimeProvider.System, NullLogger<BufferManager>.Instance);
        using DiagnosticsService diagnostics = new(buffers, loop);
        using LanguageServerRegistry registry = new(() => [new Only(definition)], events);
        await using LanguageServerService service = new(registry, buffers, new Workspace(ProjectFolder), locator, runner, diagnostics, notifications, events, loop, TimeProvider.System, NullLogger<LanguageServerService>.Instance);
        service.Start();
        EditorBuffer? buffer = null;
        loop.Run(() => buffer = buffers.Open(path));

        bool Until(Func<bool> condition)
        {
            for (DateTime end = DateTime.UtcNow + Limit; !condition() && DateTime.UtcNow < end; Thread.Sleep(20))
            {
                loop.Run(() => { });
                Assert.SkipWhen(service.Servers is [{ State: LanguageServerState.Failed, Problem: { } problem }] && problem.Contains("Unknown binary", StringComparison.Ordinal), $"{definition.Command} is only rustup's stand-in for it.");
            }

            return condition();
        }

        Assert.True(Until(() => buffer!.Diagnostics.Any(problem => problem.Diagnostic.Severity == DiagnosticSeverity.Error && problem.Span == wrong)), $"It found: {string.Join(", ", buffer!.Diagnostics)}");
        loop.Run(() => buffer!.Text.Replace(wrong.Offset, wrong.Length, right));
        loop.Run(() => _ = buffers.SaveAsync(buffer!));
        Assert.True(Until(() => buffer!.Diagnostics.All(problem => problem.Diagnostic.Severity != DiagnosticSeverity.Error)), $"It still found: {string.Join(", ", buffer!.Diagnostics)}");
    }

    /**
    * <summary>
    * Has one server.
    * </summary>
    * <param name="definition">What describes it.</param>
    */
    private sealed class Only(LanguageServerDefinition definition) : ILanguageServerContributor
    {
        /** <inheritdoc/> */
        public IEnumerable<LanguageServerDefinition> GetLanguageServers()
        {
            return [definition];
        }
    }

    /**
    * <summary>
    * A plain folder.
    * </summary>
    * <param name="folder">The folder.</param>
    */
    private sealed class Workspace(string folder) : IWorkspace
    {
        /** <inheritdoc/> */
        public string Folder { get; } = folder;

        /** <inheritdoc/> */
        public bool IsWorkspace => false;

        /** <inheritdoc/> */
        public string Name => "test";

        /** <inheritdoc/> */
        public IReadOnlyList<WorkspaceFolder> Folders => [new(Folder, Name)];

        /** <inheritdoc/> */
        public bool IsTrusted => false;
    }
}
