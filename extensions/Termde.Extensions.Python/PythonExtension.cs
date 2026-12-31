/**
* PythonExtension.cs
* Author: Eric Hooks, 2026
* Purpose: Python in termde: the Pyright language server.
*/

using Termde.Sdk.Extensions;
using Termde.Sdk.LanguageServers;

namespace Termde.Extensions.Python;

/**
* <summary>
* The Python extension: its language server.
* </summary>
*/
public sealed class PythonExtension : IExtension, ILanguageServerContributor
{
    /** <summary>The id of its language server.</summary> */
    public const string ServerId = "pyright";

    /** <inheritdoc/> */
    public string Id => "python";

    /** <inheritdoc/> */
    public string Name => "Python";

    /** <inheritdoc/> */
    public string Description => "Python files get the Pyright language server, when it is installed.";

    /** <inheritdoc/> */
    public IEnumerable<LanguageServerDefinition> GetLanguageServers()
    {
        yield return new LanguageServerDefinition
        {
            Id = ServerId,
            Name = "Pyright",
            Languages = ["python"],
            Command = "pyright-langserver",
            Arguments = ["--stdio"],

            // Its own configuration first, then the files a Python project has
            RootMarkers = ["pyrightconfig.json", "pyproject.toml", "setup.py", "setup.cfg", "requirements.txt", "Pipfile", ".git"],
            InstallHint = "npm install --global pyright",
        };
    }
}
