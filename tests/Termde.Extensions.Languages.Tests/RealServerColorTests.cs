/**
* RealServerColorTests.cs
* Author: Eric Hooks, 2026
* Purpose: Has the real language servers that are installed say what the names in small files
* are, and checks the colors those get.
*/

using Termde.Core.Buffers;
using Termde.Core.Syntax;
using Termde.Core.Text;
using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Sdk.Syntax;
using Termde.Sdk.Themes;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* Tests for the semantic tokens of real language servers; those not installed are skipped.
* Python's has none.
* </summary>
*/
public sealed class RealServerColorTests : RealServerProject
{
    /** <summary>The scopes that get a color here.</summary> */
    private static readonly string[] Scopes = ["entity.name.type", "entity.name.function", "constant", "comment"];

    /**
    * <summary>
    * A server's names get the colors of what they are.
    * </summary>
    * <param name="server">The server's id.</param>
    * <param name="project">The file that marks the project, its name on the first line.</param>
    * <param name="shown">The file, its name on the first line, each name that gets a color in brackets with the scope that gives it.</param>
    */
    [Theory]
    [InlineData(CppExtension.ServerId, "compile_flags.txt\n-xc++\n", "a.cpp\n#define [function:MAX] 3\nstruct [type:P] { int first; };\nenum [type:E] { [constant:One] };\n#if 0\n[comment:int gone;]\n#endif\n/* é😀 */ int [function:add](int a, const [type:P]& p) { return a + p.first + [function:MAX] + [constant:One]; }\n")]
    [InlineData(CSharpExtension.ServerId, "a.csproj\n<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n", "A.cs\nrecord [type:R](int X);\nclass [type:A]\n{\n    const int [constant:K] = 1;\n    /* é😀 */ static int [function:Add](int a, [type:R] b) => a + b.X + [constant:K];\n}\n")]
    [InlineData(GoExtension.ServerId, "go.mod\nmodule example.com/a\n\ngo 1.21\n", "main.go\npackage [type:main]\n\ntype [type:p] struct{ first [type:int] }\n\nfunc [function:add](a [type:p]) [type:int] { return a.first }\n")]
    [InlineData(RustExtension.ServerId, "Cargo.toml\n[package]\nname = \"a\"\nversion = \"0.1.0\"\nedition = \"2021\"\n", "src/main.rs\nconst [constant:K]: [type:i32] = 1;\nstruct [type:P] { first: [type:i32] }\n/* é😀 */ fn [function:add](p: &[type:P]) -> [type:i32] { p.first + [constant:K] }\nfn [function:main]() { [function:add](&[type:P] { first: 2 }); }\n")]
    [InlineData(TypeScriptExtension.ServerId, "tsconfig.json\n{}\n", "a.ts\nenum [type:E] { [constant:One] }\nclass [type:Q] { [function:m](p: number) { return p; } }\n/* é😀 */ const x = new [type:Q]().[function:m]([type:E].[constant:One]);\nexport {};\n")]
    public async Task ItsNamesAreColored(string server, string project, string shown)
    {
        await using RealServer running = new(server, Definitions(), ProjectFolder);
        Write(project);
        string expected = shown[(shown.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        string bare = System.Text.RegularExpressions.Regex.Replace(expected, @"\[(type|function|constant|comment):([^\]]*)\]", "$2");
        EditorBuffer buffer = running.Open(Write(shown[..(shown.Length - expected.Length)] + bare));

        string last = "nothing";
        running.Until(() => (last = buffer.Semantics is { } names ? Marked(buffer.Text.Current, names) : last) == expected);
        Assert.Equal(expected, last);
    }

    /**
    * <summary>
    * Writes a text with its names marked.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="names">What the names are.</param>
    * <returns>The text, each name that gets a color in brackets with the scope that gives it.</returns>
    */
    private static string Marked(TextSnapshot text, SemanticHighlight names)
    {
        SyntaxStyles styles = new(new Theme("scopes", Scopes.ToDictionary(scope => "syntax." + scope, _ => new ThemeStyle { Bold = true })));
        return string.Join('\n', text.GetText().Split('\n').Select((line, index) => string.Concat(
            (names.Overlay(index, line.Length, [], styles) is { Count: > 0 } spans ? spans : [new SyntaxSpan(0, line.Length, string.Empty, SyntaxKind.Other)])
                .Select(span => span.Style.Length > 0 ? $"[{span.Style.Split('.')[^1]}:{line.Substring(span.Start, span.Length)}]" : line.Substring(span.Start, span.Length)))));
    }
}
