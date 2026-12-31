/**
* ILanguageServers.cs
* Author: Eric Hooks, 2026
* Purpose: Finds the running server of the file shown, for commands that ask one server
* something of its own.
*/

using Termde.Sdk.Commands;

namespace Termde.Sdk.LanguageServers;

/**
* <summary>
* The file in the editor on top, and a language server it is open in.
* </summary>
* <param name="Server">The server; one still starting answers once it has.</param>
* <param name="Path">The file's full path.</param>
* <param name="Uri">The file's address, as the server knows it.</param>
*/
public sealed record LanguageServerFile(ILanguageServer Server, string Path, string Uri);

/**
* <summary>
* The running language servers. Used on the editor's loop, as commands are.
* </summary>
*/
public interface ILanguageServers
{
    /**
    * <summary>
    * Finds a server for the file in the editor on top.
    * </summary>
    * <param name="id">The server's id (<see cref="LanguageServerDefinition.Id"/>).</param>
    * <returns>The file and the server.</returns>
    * <exception cref="CommandException">No such server runs for the file, or no file is shown; the message tells the user which.</exception>
    */
    LanguageServerFile GetShownFile(string id);

    /**
    * <summary>
    * The path of a file a server named.
    * </summary>
    * <param name="uri">The file's address, such as "file:///home/me/a%20b.c".</param>
    * <returns>The full path; null when it is no file's address.</returns>
    */
    string? GetPath(string uri);
}
