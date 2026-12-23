namespace Anichron.Core.Tests.Unit;

public sealed class StoragePathTests
{
    [Theory]
    [InlineData("/data/originals/mira/photos", "/data/originals/mira/photos")]
    [InlineData("/data/originals/mira/photos/", "/data/originals/mira/photos")]
    [InlineData("  /data/originals/mira/photos  ", "/data/originals/mira/photos")]
    [InlineData("/data/originals/mira//photos/./2024/..", "/data/originals/mira/photos")]
    [InlineData("/", "/")]
    public void Canonicalize_AbsolutePath_ReturnsCanonicalForm(string input, string expected)
        => StoragePath.Canonicalize(input).Should().Be(expected);

    [Theory]
    [InlineData("data/originals/mira")]
    [InlineData("./photos")]
    [InlineData("")]
    [InlineData("   ")]
    public void Canonicalize_NotAbsolute_ReturnsNull(string input)
        => StoragePath.Canonicalize(input).Should().BeNull();

    [Fact]
    public void OriginalsRoot_IsTheSharedContainerMountPoint()
        => StoragePath.OriginalsRoot.Should().Be("/data/originals");

    [Fact]
    public void ProxiesRoot_IsTheSharedContainerMountPoint()
        => StoragePath.ProxiesRoot.Should().Be("/data/proxies");

    [Theory]
    [InlineData("/data/proxies", "/data/proxies/01/thumbnail.jpg")]
    [InlineData("/data/proxies", "/data/proxies/a")]
    public void IsInside_Descendant_ReturnsTrue(string root, string canonicalPath)
        => StoragePath.IsInside(root, canonicalPath).Should().BeTrue();

    [Theory]
    [InlineData("/data/proxies", "/data/proxies")]
    [InlineData("/data/proxies", "/data/proxies2/x.jpg")]
    [InlineData("/data/proxies", "/data/originals/mira/a.jpg")]
    [InlineData("/data/proxies", "/data")]
    [InlineData("/data/proxies", "/data/Proxies/x.jpg")]
    public void IsInside_RootItselfSiblingOrOutside_ReturnsFalse(string root, string canonicalPath)
        => StoragePath.IsInside(root, canonicalPath).Should().BeFalse();

    [Theory]
    [InlineData("01/c1-ab01/thumbnail.jpg", "/data/proxies/01/c1-ab01/thumbnail.jpg")]
    [InlineData("01/./c1-ab01/../c1-ab01", "/data/proxies/01/c1-ab01")]
    public void ResolveProxy_PathInsideTheRoot_ReturnsTheFullPath(string proxyPath, string expected)
        => StoragePath.ResolveProxy(proxyPath).Should().Be(expected);

    [Theory]
    [InlineData("../originals/mira/a.jpg")]
    [InlineData("01/../../proxies2/a.jpg")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    [InlineData("01/..")]
    public void ResolveProxy_PathOutsideTheRoot_ReturnsNull(string proxyPath)
        => StoragePath.ResolveProxy(proxyPath).Should().BeNull();

    [Theory]
    [InlineData("/data/originals/mira")]
    [InlineData("/data/originals/mira/2024")]
    public void IsInsideOriginals_Descendant_ReturnsTrue(string canonicalPath)
        => StoragePath.IsInsideOriginals(canonicalPath).Should().BeTrue();

    [Theory]
    [InlineData("/data/originals")]
    [InlineData("/")]
    [InlineData("/data")]
    [InlineData("/data/originals2")]
    [InlineData("/volume1/homes/Mira/Photos")]
    [InlineData("/data/Originals/mira")]
    public void IsInsideOriginals_RootItselfOrOutside_ReturnsFalse(string canonicalPath)
        => StoragePath.IsInsideOriginals(canonicalPath).Should().BeFalse();

    [Theory]
    [InlineData("/data/originals/mira", "/data/originals/mira")]
    [InlineData("/data/originals", "/data/originals/mira")]
    [InlineData("/data/originals/mira", "/data/originals")]
    [InlineData("/data/originals/mira", "/data/originals/mira/2024")]
    [InlineData("/data/originals/Mira", "/data/originals/mira")]
    [InlineData("/data/originals/MIRA", "/data/originals/mira/2024")]
    [InlineData("/data/originals/mira/2024", "/data/originals/Mira")]
    public void Overlaps_SameOrNestedInAnyCase_ReturnsTrue(string first, string second)
        => StoragePath.Overlaps(first, second).Should().BeTrue();

    [Theory]
    [InlineData("/data/originals/mira", "/data/originals/anna")]
    [InlineData("/data/originals/mira", "/data/originals/mira2")]
    [InlineData("/data/originals/mira2", "/data/originals/mira")]
    [InlineData("/data/originals/Mira2", "/data/originals/mira")]
    public void Overlaps_Disjoint_ReturnsFalse(string first, string second)
        => StoragePath.Overlaps(first, second).Should().BeFalse();

    [Fact]
    public void FindOverlap_NestedRootAmongOthers_ReturnsIt()
        => StoragePath.FindOverlap(["/data/originals/anna", "/data/originals/mira/2024"], "/data/originals/mira")
            .Should().Be("/data/originals/mira/2024");

    [Fact]
    public void FindOverlap_OnlyDisjointRoots_ReturnsNull()
        => StoragePath.FindOverlap(["/data/originals/anna", "/data/originals/mira2"], "/data/originals/mira")
            .Should().BeNull();
}
