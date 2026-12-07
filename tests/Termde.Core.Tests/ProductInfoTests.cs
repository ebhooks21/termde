/**
* ProductInfoTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests for ProductInfo, which supplies the product name and version.
*/

namespace Termde.Core.Tests;

/**
* <summary>
* Tests for <see cref="ProductInfo"/>.
* </summary>
*/
public sealed class ProductInfoTests
{
    /**
    * <summary>
    * The product name is the lowercase name used for the executable.
    * </summary>
    */
    [Fact]
    public void NameIsTermde()
    {
        Assert.Equal("termde", ProductInfo.Name);
    }

    /**
    * <summary>
    * The version is a semantic version (with an optional prerelease label) and does not
    * include the "+commit" build metadata the SDK adds.
    * </summary>
    */
    [Fact]
    public void VersionIsSemanticVersionWithoutBuildMetadata()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", ProductInfo.Version);
    }
}
