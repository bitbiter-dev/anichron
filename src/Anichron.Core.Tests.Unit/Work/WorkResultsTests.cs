using Anichron.Core.Domain;
using Anichron.Core.Work;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkResultsTests
{
    [Fact]
    public void ByKind_HasOneResultForEveryKind()
        => WorkResults.ByKind().Keys.Should().BeEquivalentTo(Enum.GetValues<WorkKind>());

    [Fact]
    public void ByKind_EveryResultIsAWorkResult()
        => WorkResults.ByKind().Values.Should().AllSatisfy(type => type.Should().BeAssignableTo<WorkResult>());

    [Fact]
    public void ByKind_TakesTheResultThePayloadNames()
        => WorkResults.ByKind().Should().Contain(WorkKind.Crawl, typeof(CrawlResult))
            .And.Contain(WorkKind.ProxySweep, typeof(ProxySweepResult));

    [Fact]
    public void ByKind_NoResultHasItsOwnKind()
        => WorkResults.ByKind().Values.Should().AllSatisfy(type => type.GetProperty("Kind").Should().BeNull());

    [Fact]
    public void ByKind_KindsHaveDistinctResults()
        => WorkResults.ByKind().Values.Should().OnlyHaveUniqueItems();

    [Fact]
    public void PayloadsIn_Core_FindsEveryConcretePayload()
        => WorkPayloads.In(typeof(IWorkPayload).Assembly).Should().HaveCount(Enum.GetValues<WorkKind>().Length)
            .And.Contain(typeof(CrawlPayload))
            .And.NotContain(typeof(IWorkPayload));

    [Fact]
    public void KindOf_ReadsThePayloadsKind()
        => WorkPayloads.KindOf(typeof(ProxyDeletionPayload)).Should().Be(WorkKind.ProxyDeletion);
}
