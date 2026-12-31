/**
* RealServerProject.cs
* Author: Eric Hooks, 2026
* Purpose: What the tests of the real language servers share: a folder for a project, and the
* servers' definitions.
*/

using Termde.Extensions.Cpp;
using Termde.Extensions.CSharp;
using Termde.Extensions.Go;
using Termde.Extensions.Python;
using Termde.Extensions.Rust;
using Termde.Extensions.TypeScript;
using Termde.Sdk.LanguageServers;

namespace Termde.Extensions.Languages.Tests;

/**
* <summary>
* A test with a project in a folder of its own.
* </summary>
*/
public abstract class RealServerProject : IDisposable
{
    /** <summary>How long a server may take to know its project.</summary> */
    protected static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /** <summary>The project's folder.</summary> */
    protected string ProjectFolder { get; } = Directory.CreateTempSubdirectory("termde-lang-").FullName;

    /** <inheritdoc/> */
    public void Dispose()
    {
        GC.SuppressFinalize(this);
        Directory.Delete(ProjectFolder, recursive: true);
    }

    /**
    * <summary>
    * Lists the servers of the extensions.
    * </summary>
    * <returns>The definitions.</returns>
    */
    protected static IEnumerable<LanguageServerDefinition> Definitions()
    {
        ILanguageServerContributor[] extensions = [new CppExtension(null!, null!), new CSharpExtension(), new GoExtension(), new PythonExtension(), new RustExtension(null!, null!), new TypeScriptExtension()];
        return extensions.SelectMany(extension => extension.GetLanguageServers());
    }

    /**
    * <summary>
    * Writes a file of the project, without the mark for the edit.
    * </summary>
    * <param name="file">Its path in the project, a line break, and its text.</param>
    * <returns>Its full path.</returns>
    */
    protected string Write(string file)
    {
        int end = file.IndexOf('\n', StringComparison.Ordinal);
        string path = Path.Combine(ProjectFolder, file[..end]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, file[(end + 1)..].Replace("$", string.Empty, StringComparison.Ordinal));
        return path;
    }
}
