/**
* RealServerCompletionTests.cs
* Author: Eric Hooks, 2026
* Purpose: Asks each built-in language server that is installed for completions: of a member,
* and of a name from elsewhere with the import it needs.
*/

using Termde.Core.Buffers;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Sdk.Completion;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* Tests for the completions of real language servers; those not installed are skipped.
* </summary>
*/
public sealed class RealServerCompletionTests : RealServerProject
{
    /**
    * <summary>
    * A server completes a member after a dot, and a name with the import it needs.
    * </summary>
    * <param name="server">The server's id.</param>
    * <param name="project">The file that marks the project, its name on the first line.</param>
    * <param name="other">Another file of it, its name on the first line; empty for none.</param>
    * <param name="shown">The file completed in, its name on the first line; the cursor is at each $.</param>
    * <param name="member">The member to find at the first.</param>
    * <param name="name">The name to find at the second.</param>
    * <param name="import">What it adds elsewhere.</param>
    */
    [Theory]
    [InlineData(CppExtension.ServerId, "compile_flags.txt\n-Wall\n", "", "main.c\nstruct p { int first; };\nvoid f(struct p x) {\n/* é😀 */ x.fi$;\nprin$;\n}\n", "first", "printf", "#include <stdio.h>")]
    [InlineData(CSharpExtension.ServerId, "a.csproj\n<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n", "", "Use.cs\nclass Use { void M(string s) {\n/* é😀 */ s.Len$;\nStringBui$\n} }\n", "Length", "StringBuilder", "using System.Text;")]
    [InlineData(GoExtension.ServerId, "go.mod\nmodule example.com/a\n\ngo 1.21\n", "", "main.go\npackage main\n\ntype p struct{ first int }\n\nfunc main() {\n\tx := p{}\n\t/* é😀 */ x.fi$\n\tstrings.Buil$\n}\n", "first", "Builder", "\"strings\"")]
    [InlineData(PythonExtension.ServerId, "pyproject.toml\n[project]\nname = \"a\"\nversion = \"1\"\n", "", "main.py\nx = \"é😀\"; x.joi$\nOrderedDi$\n", "join", "OrderedDict", "import OrderedDict")]
    [InlineData(RustExtension.ServerId, "Cargo.toml\n[package]\nname = \"a\"\nversion = \"0.1.0\"\nedition = \"2021\"\n", "", "src/main.rs\nstruct P { first: i32 }\nfn f(x: P) {\n/* é😀 */ x.fi$;\nHashMa$\n}\nfn main() {}\n", "first", "HashMap", "use std::collections::HashMap;")]
    [InlineData(TypeScriptExtension.ServerId, "tsconfig.json\n{}\n", "lib.ts\n/** Helps. */\nexport function helper(a: number) { return a; }\n", "main.ts\nconst s = \"\";\n/* é😀 */ s.len$;\nhelpe$\nexport {};\n", "length", "helper", "import { helper } from \"./lib\"")]
    public async Task AServerCompletes(string server, string project, string other, string shown, string member, string name, string import)
    {
        await using RealServer running = new(server, Definitions(), ProjectFolder);
        Write(project);
        if (other.Length > 0)
        {
            Write(other);
        }

        EditorBuffer buffer = running.Open(Write(shown));
        string text = shown[(shown.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        int first = text.IndexOf('$', StringComparison.Ordinal);
        int second = text.LastIndexOf('$') - 1;

        CompletionItem found = Find(running, buffer, first, item => item.Label == member);
        Assert.Equal(member, Put(buffer, found, first).Split('.')[^1]);

        found = Find(running, buffer, second, item => (item.FilterText ?? item.Label) == name && (item.OtherEdits.Count > 0 ? item.OtherEdits.Any(edit => edit.Text.Contains(import, StringComparison.Ordinal)) : item.HasMore));
        Assert.Equal(name, Put(buffer, found, second));
        if (found.HasMore)
        {
            Task<CompletionItem>? told = null;
            running.Loop.Run(() => told = running.Service.ResolveAsync(found, TestContext.Current.CancellationToken));
            found = await told!;
        }

        Assert.Contains(import, string.Concat(found.OtherEdits.Select(edit => edit.Text)), StringComparison.Ordinal);
        Assert.False(found.HasMore);
    }

    /**
    * <summary>
    * Asks for completions until one is there: a server may answer before it knows the project.
    * </summary>
    * <param name="running">The server.</param>
    * <param name="buffer">The file.</param>
    * <param name="offset">Where the cursor is.</param>
    * <param name="wanted">Which is wanted.</param>
    * <returns>The completion.</returns>
    */
    private static CompletionItem Find(RealServer running, EditorBuffer buffer, int offset, Func<CompletionItem, bool> wanted)
    {
        CompletionItem? found = null;
        Task<CompletionAnswer>? asked = null;
        string last = "nothing";
        DateTime next = default;
        bool isFound = running.Until(() =>
        {
            if (asked is { IsCompleted: true })
            {
                found = asked.IsCompletedSuccessfully ? asked.Result.Items.FirstOrDefault(wanted) : null;
                last = asked.IsCompletedSuccessfully ? string.Join(", ", asked.Result.Items.Take(20).Select(item => item.Label)) : asked.Exception?.ToString() ?? "canceled";
                asked = null;
                next = DateTime.UtcNow.AddMilliseconds(200);
            }
            else if (asked is null && DateTime.UtcNow > next && running.Service.GetTriggers(buffer.Path!) is not null)
            {
                asked = running.Service.CompleteAsync(new CompletionRequest(buffer.Path!, buffer.Text.Current, offset, null), CancellationToken.None);
            }

            return found is not null;
        });
        Assert.True(isFound, $"The last answer was {last}.");
        return found!;
    }

    /**
    * <summary>
    * Gives what a completion makes of the text up to the cursor that it takes the place of.
    * </summary>
    * <param name="buffer">The file.</param>
    * <param name="item">The completion.</param>
    * <param name="offset">Where the cursor is.</param>
    * <returns>The text it puts in.</returns>
    */
    private static string Put(EditorBuffer buffer, CompletionItem item, int offset)
    {
        if (item.Replaced is { } replaced)
        {
            Assert.Equal(offset, replaced.End);
            Assert.StartsWith(buffer.Text.Current.GetText(replaced.Offset, replaced.Length), item.NewText ?? item.Label, StringComparison.Ordinal);
        }

        return item.NewText ?? item.Label;
    }
}
