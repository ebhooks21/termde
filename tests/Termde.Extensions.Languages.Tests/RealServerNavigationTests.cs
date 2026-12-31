/**
* RealServerNavigationTests.cs
* Author: Eric Hooks, 2026
* Purpose: Asks the real language servers that are installed about the code of small projects,
* and has them rename, format, and fix it.
*/

using Termde.Core.Buffers;
using Termde.Core.Text;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Sdk.Navigation;
using Termde.Sdk.Text;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* Tests for finding a way around code with real language servers; those not installed are
* skipped.
* </summary>
*/
public sealed class RealServerNavigationTests : RealServerProject
{
    /**
    * <summary>
    * A server knows a function's meaning, parameters, definition, and uses, renames it, lists
    * it, lays the file out, and offers an action that does what it says.
    * </summary>
    * <param name="server">The server's id.</param>
    * <param name="project">The file that marks the project, its name on the first line.</param>
    * <param name="shown">The file, its name on the first line: it defines a function add on line 1 or later and calls it as add(1, 2) after that; an action is asked for at the $.</param>
    * <param name="formats">Whether it lays files out.</param>
    * <param name="action">An action it offers there; empty for none.</param>
    * <param name="fixed">What the file has in it after that action.</param>
    */
    [Theory]
    [InlineData(CppExtension.ServerId, "compile_flags.txt\n-xc++\n", "a.cpp\n/// Adds.\nint add(int a,  int b) { return a + b; }\nint main() { /* é😀 */ int x = add(1, 2); $retrn x; }\n", true, "change 'retrn' to 'return'", "return x;")]
    [InlineData(CSharpExtension.ServerId, "a.csproj\n<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n", "A.cs\nclass A\n{\n    /// <summary>Adds.</summary>\n    static int add(int a,  int b) => a + b;\n    static void Main() { /* é😀 */ int x = $add(1, 2); }\n}\n", true, "Unwrap", "")]
    [InlineData(GoExtension.ServerId, "go.mod\nmodule example.com/a\n\ngo 1.21\n", "main.go\npackage main\n\n// add adds.\nfunc add(a int,  b int) int { return a + b }\n\nfunc main() {\n\t/* é😀 */ x := add(1, 2)\n\t$_ = x\n}\n", true, "", "")]
    [InlineData(PythonExtension.ServerId, "pyproject.toml\n[project]\nname = \"a\"\nversion = \"1\"\n", "a.py\ndef add(a: int, b: int) -> int:\n    \"\"\"Adds.\"\"\"\n    return a + b\ns = \"é😀\"; x = $add(1, 2)\n", false, "", "")]
    [InlineData(RustExtension.ServerId, "Cargo.toml\n[package]\nname = \"a\"\nversion = \"0.1.0\"\nedition = \"2021\"\n", "src/main.rs\n/// Adds.\nfn add(a: i32,  b: i32) -> i32 { a + b }\nfn main() { /* é😀 */ let x = add(1, 2); let m = $HashMap::<i32, i32>::new(); }\n", true, "Import `std::collections::HashMap`", "use std::collections::HashMap;")]
    [InlineData(TypeScriptExtension.ServerId, "tsconfig.json\n{}\n", "a.ts\n/** Adds. */\nfunction add(a: number,  b: number) { return a + b; }\n/* é😀 */ const x = add(1, 2);\n$missing(x);\nexport {};\n", true, "Add missing function declaration 'missing'", "function missing(")]
    public async Task AServerKnowsItsWay(string server, string project, string shown, bool formats, string action, string @fixed)
    {
        await using RealServer running = new(server, Definitions(), ProjectFolder);
        Write(project);
        int marked = shown.IndexOf('$', StringComparison.Ordinal);
        string path = Write(shown.Remove(marked, 1));
        EditorBuffer buffer = running.Open(path);
        TextSnapshot text = buffer.Text.Current;
        string written = text.GetText();
        int definition = written.IndexOf("add(", StringComparison.Ordinal);
        int use = written.IndexOf("add(1", StringComparison.Ordinal);
        CodePlace place = new(path, text, use + 1);
        TextRange defined = new(text.GetPosition(definition), text.GetPosition(definition + 3));
        TextRange used = new(text.GetPosition(use), text.GetPosition(use + 3));

        IReadOnlyList<CodeNote> notes = Find(running, () => running.Service.HoverAsync(place, default), notes => notes.Count > 0 && notes[0].Text.Contains("Adds", StringComparison.OrdinalIgnoreCase));
        Assert.True(notes[0].IsMarkdown);
        Assert.Equal(defined, Assert.Single(Find(running, () => running.Service.FindAsync(CodeFeature.Definition, place, default), places => places.Count > 0)).Range);
        Assert.Equal([defined, used], Find(running, () => running.Service.FindAsync(CodeFeature.References, place, default), places => places.Count > 1).Select(found => found.Range));

        CodeSignatures signatures = Find(running, () => running.Service.GetSignaturesAsync(place with { Offset = use + 7 }, default), signatures => signatures is not null)!;
        CodeSignature signature = signatures.Signatures[signatures.Active];
        Assert.Contains("b", signature.Label.Substring(signature.Parameter!.Value.Offset, signature.Parameter.Value.Length), StringComparison.Ordinal);
        Assert.Contains(Find(running, () => running.Service.GetSymbolsAsync(place, default), symbols => symbols.Count > 0), symbol => symbol.Name.StartsWith("add", StringComparison.Ordinal) && symbol.Range == defined);

        Assert.Equal(new CodeName(new TextSpan(use, 3), "add"), Find(running, () => running.Service.GetNameAsync(place, default), name => name is not null));
        FileEdits renamed = Assert.Single(Find(running, () => running.Service.RenameAsync(place, "plus", default), files => files.Count > 0));
        Assert.Equal([new TextEdit(definition, 3, "plus"), new TextEdit(use, 3, "plus")], renamed.GetEdits(text).OrderBy(edit => edit.Offset));

        Assert.Equal(formats, running.Service.Supports(CodeFeature.Format, path));
        if (formats)
        {
            FileEdits formatted = Find(running, () => running.Service.FormatAsync(new FormatRequest(path, text, null, 4, InsertSpaces: true), default), file => file is not null)!;
            TextBuffer copy = TextBuffer.FromText(written);
            copy.Edit([.. formatted.GetEdits(text)]);
            Assert.DoesNotContain(",  ", copy.Current.GetText(), StringComparison.Ordinal);
        }

        if (action.Length > 0)
        {
            int at = marked - shown.IndexOf('\n', StringComparison.Ordinal) - 1;
            CodeAction found = Find(
                running,
                () => running.Service.GetActionsAsync(new CodeActionRequest(path, text, new TextSpan(at, 0), [.. buffer.Diagnostics.Where(problem => problem.Span.Offset <= at && problem.Span.End >= at).Select(problem => problem.Diagnostic)]), default),
                actions => actions.Any(one => one.Title.StartsWith(action, StringComparison.Ordinal))).First(one => one.Title.StartsWith(action, StringComparison.Ordinal));
            Task? done = null;
            running.Loop.Run(() => done = running.Service.RunActionAsync(found, default));
            Assert.True(running.Until(() => done!.IsCompleted));
            await done!;
            Assert.NotEqual(written, buffer.Text.Current.GetText());
            Assert.Contains(@fixed, buffer.Text.Current.GetText(), StringComparison.Ordinal);
        }
    }

    /**
    * <summary>
    * Asks until the answer is as wanted: a server may answer before it knows the project.
    * </summary>
    * <typeparam name="T">The type of the answer.</typeparam>
    * <param name="running">The server.</param>
    * <param name="ask">Asks.</param>
    * <param name="wanted">Whether an answer is as wanted.</param>
    * <returns>The answer.</returns>
    */
    private static T Find<T>(RealServer running, Func<Task<T>> ask, Func<T, bool> wanted)
    {
        Task<T>? asked = null;
        string last = "nothing";
        DateTime next = default;
        T? found = default;
        bool isFound = false;
        running.Until(() =>
        {
            if (asked is { IsCompleted: true })
            {
                last = asked.IsCompletedSuccessfully ? asked.Result is System.Collections.IEnumerable many ? string.Join(", ", many.Cast<object>()) : $"{asked.Result}" : $"{asked.Exception}";
                if (asked.IsCompletedSuccessfully && wanted(asked.Result))
                {
                    found = asked.Result;
                    isFound = true;
                }

                asked = null;
                next = DateTime.UtcNow.AddMilliseconds(200);
            }
            else if (asked is null && !isFound && DateTime.UtcNow > next)
            {
                asked = ask();
            }

            return isFound;
        });
        Assert.True(isFound, $"The last answer was {last}.");
        return found!;
    }
}
