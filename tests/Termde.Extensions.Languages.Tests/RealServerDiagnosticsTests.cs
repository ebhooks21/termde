/**
* RealServerDiagnosticsTests.cs
* Author: Eric Hooks, 2026
* Purpose: Runs each built-in language server that is installed on a file with a mistake: the
* problem must show where the mistake is, and go when it is corrected. The class is apart from
* RealServerTests so the two run at the same time.
*/

using Termde.Core.Buffers;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Text;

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
        Write(project);
        string path = Write(shown);
        string text = shown[(shown.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        TextSpan wrong = TextSpan.FromBounds(text.IndexOf('$', StringComparison.Ordinal), text.LastIndexOf('$') - 1);

        await using RealServer running = new(server, Definitions(), ProjectFolder);
        EditorBuffer buffer = running.Open(path);
        Assert.True(running.Until(() => buffer.Diagnostics.Any(problem => problem.Diagnostic.Severity == DiagnosticSeverity.Error && problem.Span == wrong)), $"It found: {string.Join(", ", buffer.Diagnostics)}");
        running.Loop.Run(() => buffer.Text.Replace(wrong.Offset, wrong.Length, right));
        running.Loop.Run(() => _ = running.Buffers.SaveAsync(buffer));
        Assert.True(running.Until(() => buffer.Diagnostics.All(problem => problem.Diagnostic.Severity != DiagnosticSeverity.Error)), $"It still found: {string.Join(", ", buffer.Diagnostics)}");
    }
}
