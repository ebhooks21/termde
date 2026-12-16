/**
* WorkspaceStoresTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for the files that remember workspaces: the answers about trusting them and
* the list of recent ones, by root folder with links followed, written whole, read again by
* another instance, and read as empty when broken; and for following the links in a path.
*/

using System.Runtime.Versioning;
using Microsoft.Extensions.Logging.Abstractions;
using Termde.Core.Files;
using Termde.Core.Workspaces;

namespace Termde.Core.Tests.Workspaces;

/**
* <summary>
* Tests for <see cref="WorkspaceTrustStore"/>, <see cref="RecentWorkspaces"/>, and
* <see cref="FilePaths.ResolveLinks"/>, on real folders.
* </summary>
*/
public sealed class WorkspaceStoresTests : IDisposable
{
    /** <summary>A folder for the test, with the state folder (not made yet) and two workspaces.</summary> */
    private readonly string _folder = Directory.CreateTempSubdirectory("termde-stores-").FullName;

    /** <summary>The state folder, made by the first write.</summary> */
    private readonly string _state;

    /** <summary>A workspace's root.</summary> */
    private readonly string _shop;

    /** <summary>Another workspace's root.</summary> */
    private readonly string _blog;

    /**
    * <summary>
    * Makes the workspaces' folders.
    * </summary>
    */
    public WorkspaceStoresTests()
    {
        _state = Path.Combine(_folder, "state", "termde");
        _shop = Directory.CreateDirectory(Path.Combine(_folder, "shop")).FullName;
        _blog = Directory.CreateDirectory(Path.Combine(_folder, "blog")).FullName;
    }

    /** <summary>Deletes the folder.</summary> */
    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /**
    * <summary>
    * An answer is remembered in the state folder, made when needed, replaces the one before,
    * and is seen by another store on the same file, as another termde would.
    * </summary>
    */
    [Fact]
    public void RemembersWhetherAWorkspaceIsTrusted()
    {
        WorkspaceTrustStore store = Trust();
        Assert.Null(store.GetTrust(_shop));
        Assert.False(File.Exists(store.File));

        store.SetTrust(_shop, true);
        store.SetTrust(_blog, false);
        Assert.True(store.GetTrust(_shop));
        Assert.False(store.GetTrust(_blog));

        WorkspaceTrustStore other = Trust();
        other.SetTrust(_shop, false);
        Assert.False(store.GetTrust(_shop));
        Assert.Equal(2, File.ReadAllText(store.File).Split("[[workspaces]]").Length - 1);
        Assert.StartsWith("# The workspaces whose files termde trusts", File.ReadAllText(store.File), StringComparison.Ordinal);

        // A folder with a trailing separator is the same folder
        Assert.False(store.GetTrust(_shop + Path.DirectorySeparatorChar));
    }

    /**
    * <summary>
    * A workspace reached through a symbolic link, to it or to a folder above it, is the
    * workspace it leads to, so trusting it once covers both ways in.
    * </summary>
    */
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void AWorkspaceThroughALinkIsTheSameWorkspace()
    {
        string link = Path.Combine(_folder, "shop-link");
        Directory.CreateSymbolicLink(link, _shop);
        string above = Path.Combine(_folder, "all");
        Directory.CreateSymbolicLink(above, ".");

        WorkspaceTrustStore store = Trust();
        store.SetTrust(link, true);
        Assert.True(store.GetTrust(_shop));
        Assert.True(store.GetTrust(Path.Combine(above, "shop")));
        Assert.Contains($"path = \"{_shop}\"", File.ReadAllText(store.File), StringComparison.Ordinal);

        Assert.Equal(_shop, FilePaths.ResolveLinks(Path.Combine(above, "all", "shop-link")));
        Assert.Equal(Path.Combine(_shop, "not-yet"), FilePaths.ResolveLinks(Path.Combine(link, "not-yet")));
        Assert.Equal("/", FilePaths.ResolveLinks("/"));

        // A loop of links ends, keeping the rest as written
        string loop = Path.Combine(_folder, "loop");
        File.CreateSymbolicLink(loop, loop);
        Assert.EndsWith("loop", FilePaths.ResolveLinks(loop), StringComparison.Ordinal);
    }

    /**
    * <summary>
    * A file broken by hand counts as no answers, so the user is asked again, and the next
    * answer writes it anew; paths with quotes and line breaks are written so they read back.
    * </summary>
    */
    [Fact]
    public void ABrokenFileIsReadAsEmptyAndWrittenAnew()
    {
        WorkspaceTrustStore store = Trust();
        Directory.CreateDirectory(_state);
        File.WriteAllText(store.File, "[[workspaces]\npath = ");
        Assert.Null(store.GetTrust(_shop));

        string odd = Directory.CreateDirectory(Path.Combine(_folder, "a \"quoted\"\nname\\")).FullName;
        store.SetTrust(odd, true);
        Assert.True(store.GetTrust(odd));
        Assert.Null(store.GetTrust(_shop));

        // Tables without a path, or with the wrong values, are passed over
        File.WriteAllText(store.File, "workspaces = 3\n");
        Assert.Null(store.GetTrust(odd));
        File.WriteAllText(store.File, $"[[workspaces]]\nname = \"x\"\n\n[[workspaces]]\npath = \"{_shop}\"\ntrusted = \"yes\"\n");
        Assert.Null(store.GetTrust(_shop));
    }

    /**
    * <summary>
    * The recent workspaces come most recent first, each once, with its name from when it was
    * opened; the oldest go past the limit, and one can be forgotten.
    * </summary>
    */
    [Fact]
    public void RemembersTheRecentWorkspaces()
    {
        RecentWorkspaces recent = Recent();
        Assert.Empty(recent.Get());

        recent.Add(_shop, "Shop");
        recent.Add(_blog, "blog");
        recent.Add(_shop + Path.DirectorySeparatorChar, "The Shop");
        Assert.Equal([new RecentWorkspace(_shop, "The Shop"), new RecentWorkspace(_blog, "blog")], recent.Get());
        Assert.Equal(recent.Get(), Recent().Get());

        recent.Remove(_shop);
        recent.Remove(Path.Combine(_folder, "never-opened"));
        Assert.Equal([new RecentWorkspace(_blog, "blog")], recent.Get());

        for (int index = 0; index < RecentWorkspaces.Limit + 5; index++)
        {
            recent.Add(Path.Combine(_folder, $"w{index}"), $"w{index}");
        }

        IReadOnlyList<RecentWorkspace> all = recent.Get();
        Assert.Equal(RecentWorkspaces.Limit, all.Count);
        Assert.Equal($"w{RecentWorkspaces.Limit + 4}", all[0].Name);
        Assert.DoesNotContain(all, workspace => workspace.Path == _blog);
    }

    /**
    * <summary>
    * A recent workspace written without a name is named by its folder.
    * </summary>
    */
    [Fact]
    public void ARecentWorkspaceWithoutANameHasItsFoldersName()
    {
        RecentWorkspaces recent = Recent();
        Directory.CreateDirectory(_state);
        File.WriteAllText(recent.File, $"[[workspaces]]\npath = \"{_shop}\"\n\n[[workspaces]]\npath = \"{_blog}\"\nname = \"\"\n");
        Assert.Equal([new RecentWorkspace(_shop, "shop"), new RecentWorkspace(_blog, "blog")], recent.Get());
    }

    /**
    * <summary>
    * Makes a trust store on the test's state folder.
    * </summary>
    * <returns>The store.</returns>
    */
    private WorkspaceTrustStore Trust()
    {
        return new WorkspaceTrustStore(Path.Combine(_state, WorkspaceTrustStore.FileName), NullLogger<WorkspaceTrustStore>.Instance);
    }

    /**
    * <summary>
    * Makes a recent list on the test's state folder.
    * </summary>
    * <returns>The list.</returns>
    */
    private RecentWorkspaces Recent()
    {
        return new RecentWorkspaces(Path.Combine(_state, RecentWorkspaces.FileName), NullLogger<RecentWorkspaces>.Instance);
    }
}
