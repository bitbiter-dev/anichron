using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;
using System.Text;

namespace Anichron.Tools.Tests.Unit.Stryker.Runs;

public sealed class PhaseLogTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly PhaseLog log;

    public PhaseLogTests() => log = new PhaseLog(timeline.Clock, new PhaseMarkers("build", [("Tests started", "tests"), ("mutants will be tested", "mutants")]));

    public async ValueTask DisposeAsync()
    {
        await log.DisposeAsync();
        await timeline.DisposeAsync();
    }

    private void After(double seconds, string output)
    {
        timeline.Clock.Advance(TimeSpan.FromSeconds(seconds));
        log.Write(output);
    }

    private IReadOnlyList<Phase> EndAfter(double seconds)
    {
        timeline.Clock.Advance(TimeSpan.FromSeconds(seconds));
        return log.End();
    }

    [Fact]
    public void WithoutAMarker_AllTimeIsTheFirstPhase()
    {
        After(2, "Determining projects\n");

        EndAfter(3).Should().Equal(new Phase("build", 5));
    }

    [Fact]
    public void AMarkersLine_EndsThePhaseBeforeIt()
    {
        After(4, "[12:00:04 INF] Tests started.\n");
        After(6, "[12:00:10 INF] 12    total mutants will be tested\nmore\n");

        EndAfter(30).Should().Equal(new Phase("build", 4), new Phase("tests", 6), new Phase("mutants", 30));
    }

    [Fact]
    public void AChunkOfLines_IsReadAsItsCharactersAre()
    {
        timeline.Clock.Advance(TimeSpan.FromSeconds(4));
        log.Write("built\nTests st".AsSpan());
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));
        log.Write("arted\nmutants".AsSpan());
        timeline.Clock.Advance(TimeSpan.FromSeconds(2));
        log.Write(" will be tested\n".AsSpan());

        EndAfter(3).Should().Equal(new Phase("build", 5), new Phase("tests", 2), new Phase("mutants", 3));
    }

    [Fact]
    public void ALineInParts_IsReadOnceItEnds()
    {
        After(1, "Tests st");
        After(2, "arted");
        After(3, "\nTests");

        EndAfter(4).Should().Equal(new Phase("build", 6), new Phase("tests", 4));
    }

    [Fact]
    public void ALineThatEnded_IsNotReadAgain()
    {
        After(1, "mutants will be tested\n");
        After(2, "Tests started\n");

        EndAfter(4).Should().Equal(new Phase("build", 1), new Phase("mutants", 2), new Phase("tests", 4));
    }

    [Fact]
    public void TheWaitForTheLock_IsAPhaseOfItsOwn_AfterWhichTheFirstPhaseGoesOn()
    {
        After(1, $"{HeavyLock.Waits}, behind 2, held by process 7: sleep 1\n");
        After(10, $"{HeavyLock.Waits}, behind 1, held by process 8: sleep 1\n");
        After(20, $"{HeavyLock.Taken}\n");

        EndAfter(5).Should().Equal(new Phase("build", 6), new Phase("lock wait", 30));
    }

    [Fact]
    public void TheTimes_AreInTenthsOfASecond()
        => EndAfter(1.26).Should().Equal(new Phase("build", 1.3));

    [Fact]
    public void ItsEncoding_IsUtf8()
        => log.Encoding.Should().Be(Encoding.UTF8);
}
