using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class ProxySpaceTests
{
    private static readonly Guid first = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid second = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private long free = 1_100;
    private int measured;

    private ProxySpace Space() => new(() =>
    {
        measured++;
        return new ProxyDiskSpace(free, 100);
    });

    [Fact]
    public void Admit_WhatFitsAboveTheReserve_IsHeld()
    {
        var space = Space();

        space.Admit(first, ProxyPart.Primary, 600);

        FluentActions.Invoking(() => space.Admit(second, ProxyPart.Primary, 400))
            .Should().Throw<WaitingForSpaceException>();
    }

    [Fact]
    public void Admit_WhatFitsBesideTheHeld_IsAdmittedToo()
    {
        var space = Space();
        space.Admit(first, ProxyPart.Primary, 600);

        FluentActions.Invoking(() => space.Admit(second, ProxyPart.Primary, 399)).Should().NotThrow();
    }

    [Fact]
    public void Admit_TheSamePartAgain_HoldsItOnceWithoutMeasuring()
    {
        var space = Space();
        space.Admit(first, ProxyPart.Video, 600);

        space.Admit(first, ProxyPart.Video, 600);

        measured.Should().Be(1);
        space.Admit(second, ProxyPart.Primary, 399);
    }

    [Fact]
    public void Admit_AnotherPartOfTheSameAttempt_AddsToTheHeld()
    {
        var space = Space();
        space.Admit(first, ProxyPart.Primary, 600);

        FluentActions.Invoking(() => space.Admit(first, ProxyPart.Video, 400))
            .Should().Throw<WaitingForSpaceException>();
    }

    [Fact]
    public void Admit_OnAShortDisk_WaitsEvenForNothing()
    {
        free = 100;

        FluentActions.Invoking(() => Space().Admit(first, ProxyPart.Primary, 0))
            .Should().Throw<WaitingForSpaceException>();
    }

    [Fact]
    public void Release_FreesOnlyThatAttemptsHolds()
    {
        var space = Space();
        space.Admit(first, ProxyPart.Primary, 300);
        space.Admit(first, ProxyPart.Video, 300);
        space.Admit(second, ProxyPart.Primary, 300);

        space.Release(first);

        space.Admit(first, ProxyPart.Primary, 699);
        FluentActions.Invoking(() => space.Admit(first, ProxyPart.Video, 1))
            .Should().Throw<WaitingForSpaceException>();
    }

    [Fact]
    public void Latch_MakesEveryLaterAdmitWaitWithoutMeasuring()
    {
        var space = Space();

        space.Latch();

        FluentActions.Invoking(() => space.Admit(first, ProxyPart.Primary, 0))
            .Should().Throw<WaitingForSpaceException>();
        measured.Should().Be(0);
    }

    [Fact]
    public void Latch_LeavesAnAdmittedPartAdmitted()
    {
        var space = Space();
        space.Admit(first, ProxyPart.Video, 600);

        space.Latch();

        FluentActions.Invoking(() => space.Admit(first, ProxyPart.Video, 600)).Should().NotThrow();
    }

    [Fact]
    public void WaitingForSpace_SaysTheProxiesDontFitAboveTheReserve()
        => new WaitingForSpaceException().Message.Should().Be("The proxies don't fit on the proxy disk above the reserve.");

    [Fact]
    public void Admit_Concurrently_NeverHoldsMoreThanFits()
    {
        var space = Space();
        var waited = 0;

        Parallel.For(0, 100, _ =>
        {
            try
            {
                space.Admit(Guid.NewGuid(), ProxyPart.Primary, 100);
            }
            catch (WaitingForSpaceException)
            {
                Interlocked.Increment(ref waited);
            }
        });

        waited.Should().Be(91);
    }
}
