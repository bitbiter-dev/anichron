using Anichron.Core.Domain;
using Anichron.Core.Work;
using NodaTime;
using System.Text.Json;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class WorkJsonTests
{
    private sealed record Timed(Instant At, string Name) : IWorkPayload
    {
        public static WorkKind Kind => WorkKind.TokenCleanup;
    }

    private static readonly Instant Moment = Instant.FromUtc(2026, 10, 18, 9, 30);

    [Fact]
    public void Serialize_WritesCamelCaseAndIsoInstants()
        => WorkJson.Serialize(new Timed(Moment, "sweep"))
            .Should().Be(/*lang=json,strict*/ """{"at":"2026-10-18T09:30:00Z","name":"sweep"}""");

    [Fact]
    public void Deserialize_ReadsWhatSerializeWrote()
        => WorkJson.Deserialize<Timed>(WorkJson.Serialize(new Timed(Moment, "sweep")))
            .Should().Be(new Timed(Moment, "sweep"));

    [Fact]
    public void Deserialize_NullPayload_ThrowsNamingTheKind()
    {
        var act = () => WorkJson.Deserialize<Timed>("null");

        act.Should().Throw<JsonException>().WithMessage("The payload of a TokenCleanup item is null.");
    }

    [Fact]
    public void SerializeResult_WritesTheRuntimeTypesPropertiesWithoutAKind()
        => WorkJson.SerializeResult(new WorkItemRetentionResult(3, Moment, 1))
            .Should().Be(/*lang=json,strict*/ """{"deleted":3,"finishedBefore":"2026-10-18T09:30:00Z","workersForgotten":1}""");

    [Fact]
    public void DeserializeResult_ReadsTheKindsResult()
        => WorkJson.DeserializeResult(WorkKind.WorkItemRetention, WorkJson.SerializeResult(new WorkItemRetentionResult(3, Moment, 1))!)
            .Should().Be(new WorkItemRetentionResult(3, Moment, 1));

    [Fact]
    public void DeserializeResult_NullResult_ThrowsNamingTheKind()
    {
        var act = () => WorkJson.DeserializeResult(WorkKind.Crawl, "null");

        act.Should().Throw<JsonException>().WithMessage("The result of a Crawl item is null.");
    }

    [Fact]
    public void SerializeResult_NoResult_IsNull()
        => WorkJson.SerializeResult(null).Should().BeNull();
}
