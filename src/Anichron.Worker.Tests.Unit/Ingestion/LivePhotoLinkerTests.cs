using Anichron.Core.Domain;
using Anichron.Worker.Ingestion;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion;

public sealed class LivePhotoLinkerTests
{
    private static LivePhotoLinker MakeLinker(MockFileSystem? fileSystem = null)
        => new(fileSystem ?? new MockFileSystem());

    // ==========================================================================
    // Live Photo pairing
    // ==========================================================================

    [Fact]
    public void Link_HeicWithMatchingMovSibling_ReturnsPair()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/IMG_0001.HEIC", "/data/originals/mira/IMG_0001.MOV"],
            "/data/originals/mira");

        result.Items.Should().ContainSingle()
            .Which.Should().BeOfType<LivePhotoPairItem>();
    }

    [Fact]
    public void Link_HeicWithMatchingMovSibling_PairContainsCorrectPaths()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/IMG_0001.HEIC", "/data/originals/mira/IMG_0001.MOV"],
            "/data/originals/mira");

        var pair = result.Items.Single().Should().BeOfType<LivePhotoPairItem>().Subject;
        pair.AbsolutePath.Should().Be("/data/originals/mira/IMG_0001.HEIC");
        pair.MovAbsolutePath.Should().Be("/data/originals/mira/IMG_0001.MOV");
    }

    [Fact]
    public void Link_HeicWithMatchingMovSibling_RelativePathsAreRelativeToRoot()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/2024/IMG_0001.HEIC", "/data/originals/mira/2024/IMG_0001.MOV"],
            "/data/originals/mira");

        var pair = result.Items.Single().Should().BeOfType<LivePhotoPairItem>().Subject;
        pair.RelativePath.Should().Be("2024/IMG_0001.HEIC");
        pair.MovRelativePath.Should().Be("2024/IMG_0001.MOV");
    }

    [Fact]
    public void Link_HeicWithMatchingMovSibling_BothPathsClaimed()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/IMG_0001.HEIC", "/data/originals/mira/IMG_0001.MOV"],
            "/data/originals/mira");

        result.ClaimedPaths.Should().Contain("/data/originals/mira/IMG_0001.HEIC");
        result.ClaimedPaths.Should().Contain("/data/originals/mira/IMG_0001.MOV");
    }

    [Fact]
    public void Link_HeicWithoutMovSibling_ReturnsSingleImageItem()
    {
        var result = MakeLinker().Link(["/data/originals/mira/photo.HEIC"], "/data/originals/mira");

        result.Items.Should().ContainSingle()
            .Which.Should().BeOfType<SingleFileItem>()
            .Which.MediaType.Should().Be(MediaType.Image);
    }

    [Fact]
    public void Link_HeicWithoutMovSibling_HeicPathStillClaimed()
    {
        var result = MakeLinker().Link(["/data/originals/mira/photo.HEIC"], "/data/originals/mira");

        result.ClaimedPaths.Should().Contain("/data/originals/mira/photo.HEIC");
    }

    [Fact]
    public void Link_MovWithoutHeicSibling_IsNotReturned()
    {
        var result = MakeLinker().Link(["/data/originals/mira/video.MOV"], "/data/originals/mira");

        result.Items.Should().BeEmpty();
    }

    [Fact]
    public void Link_MovWithoutHeicSibling_IsNotClaimed()
    {
        var result = MakeLinker().Link(["/data/originals/mira/video.MOV"], "/data/originals/mira");

        result.ClaimedPaths.Should().NotContain("/data/originals/mira/video.MOV");
    }

    // ==========================================================================
    // Case-insensitive matching
    // ==========================================================================

    [Fact]
    public void Link_LowercaseExtensions_PairsCorrectly()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/IMG_0001.heic", "/data/originals/mira/IMG_0001.mov"],
            "/data/originals/mira");

        result.Items.Should().ContainSingle()
            .Which.Should().BeOfType<LivePhotoPairItem>();
    }

    [Fact]
    public void Link_MixedCaseExtensions_PairsCorrectly()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/IMG_0001.HEIC", "/data/originals/mira/IMG_0001.mov"],
            "/data/originals/mira");

        result.Items.Should().ContainSingle()
            .Which.Should().BeOfType<LivePhotoPairItem>();
    }

    [Theory]
    [InlineData("clip.HEIC", new[] { "clip.mov", "clip.MOV" }, "clip.MOV")]
    [InlineData("clip.HEIC", new[] { "clip.MOV", "clip.mov" }, "clip.MOV")]
    [InlineData("clip.HEIC", new[] { "CLIP.MOV", "clip.mov" }, "clip.mov")]
    [InlineData("clip.HEIC", new[] { "Clip.MOV", "CLIP.MOV" }, "CLIP.MOV")]
    public void Link_VideosThatDifferOnlyInCase_PairsOneByAFixedRuleAndClaimsNoOther(string photo, string[] videos, string paired)
    {
        var result = MakeLinker().Link(["/data/" + photo, .. videos.Select(video => "/data/" + video)], "/data");

        result.Items.Should().ContainSingle().Which.Should().BeOfType<LivePhotoPairItem>().Which.MovAbsolutePath.Should().Be("/data/" + paired);
        result.ClaimedPaths.Should().BeEquivalentTo("/data/" + photo, "/data/" + paired);
    }

    [Theory]
    [InlineData(new[] { "IMG.HEIC", "img.heic" }, new[] { "IMG.MOV" }, new[] { "IMG.MOV", null })]
    [InlineData(new[] { "img.heic", "IMG.HEIC" }, new[] { "IMG.MOV" }, new[] { null, "IMG.MOV" })]
    [InlineData(new[] { "IMG.HEIC", "img.heic" }, new[] { "img.mov" }, new[] { null, "img.mov" })]
    [InlineData(new[] { "IMG.HEIC", "img.heic" }, new[] { "img.mov", "IMG.MOV" }, new[] { "IMG.MOV", "img.mov" })]
    [InlineData(new[] { "IMG.HEIC", "img.heic" }, new[] { "Img.MOV", "img.mov" }, new[] { "Img.MOV", "img.mov" })]
    [InlineData(new[] { "IMG.HEIC", "IMG.heic" }, new[] { "IMG.mov" }, new[] { null, "IMG.mov" })]
    [InlineData(new[] { "IMG.HEIC", "IMG.heic" }, new[] { "IMG.mov", "IMG.MOV" }, new[] { "IMG.MOV", "IMG.mov" })]
    [InlineData(new[] { "IMG.heif", "IMG.heic" }, new[] { "IMG.mov" }, new[] { null, "IMG.mov" })]
    [InlineData(new[] { "IMG.heic", "IMG.HEIF" }, new[] { "IMG.MOV" }, new[] { null, "IMG.MOV" })]
    public void Link_PhotosThatShareAVideosName_GivesItToOneByAFixedRule(string[] photos, string[] videos, string?[] paired)
    {
        var result = MakeLinker().Link([.. photos.Concat(videos).Select(file => "/data/" + file)], "/data");

        result.Items.Select(item => (item.RelativePath, (item as LivePhotoPairItem)?.MovRelativePath)).Should().Equal(photos.Zip(paired));
        result.ClaimedPaths.Should().BeEquivalentTo(photos.Concat(paired.OfType<string>()).Select(file => "/data/" + file));
    }

    // ==========================================================================
    // Empty / non-HEIC files
    // ==========================================================================

    [Fact]
    public void Link_EmptyDirectory_ReturnsEmptyResult()
    {
        var result = MakeLinker().Link([], "/data/originals/mira");

        result.Items.Should().BeEmpty();
        result.ClaimedPaths.Should().BeEmpty();
    }

    [Fact]
    public void Link_OnlyJpgFiles_ReturnsEmptyResultWithNoClaims()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/photo.jpg", "/data/originals/mira/other.mp4"],
            "/data/originals/mira");

        result.Items.Should().BeEmpty();
        result.ClaimedPaths.Should().BeEmpty();
    }

    // ==========================================================================
    // Which formats pair
    // ==========================================================================

    [Fact]
    public void Link_HeifWithMatchingMovSibling_ReturnsPair()
    {
        var result = MakeLinker().Link(
            ["/data/originals/mira/IMG_0001.heif", "/data/originals/mira/IMG_0001.mov"],
            "/data/originals/mira");

        var pair = result.Items.Should().ContainSingle().Which.Should().BeOfType<LivePhotoPairItem>().Subject;
        (pair.AbsolutePath, pair.MovAbsolutePath).Should().Be(("/data/originals/mira/IMG_0001.heif", "/data/originals/mira/IMG_0001.mov"));
    }

    [Theory]
    [InlineData("IMG_0001.avif", "IMG_0001.mov")]
    [InlineData("IMG_0001.jpg", "IMG_0001.mov")]
    [InlineData("IMG_0001.heic", "IMG_0001.mp4")]
    [InlineData("IMG_0001.heic", "IMG_0001.heif")]
    public void Link_PairOfFormatsThatDontMakeALivePhoto_IsNotPaired(string photo, string other)
    {
        var result = MakeLinker().Link(["/data/originals/mira/" + photo, "/data/originals/mira/" + other], "/data/originals/mira");

        result.Items.Should().NotContain(item => item is LivePhotoPairItem);
    }
}
