using System.Runtime.InteropServices;

namespace Anichron.Tools.Tests.Unit;

public sealed class StopSignalTests
{
    [Fact]
    public void TheFirstSignal_CancelsTheRunAndKeepsTheProcess()
    {
        using var stop = new CancellationTokenSource();
        var context = new PosixSignalContext(PosixSignal.SIGTERM);

        new StopSignal(stop).Handle(context);

        stop.IsCancellationRequested.Should().BeTrue();
        context.Cancel.Should().BeTrue();
    }

    [Fact]
    public void ASecondSignal_EndsTheProcess()
    {
        using var stop = new CancellationTokenSource();
        var signal = new StopSignal(stop);
        signal.Handle(new PosixSignalContext(PosixSignal.SIGTERM));
        var second = new PosixSignalContext(PosixSignal.SIGINT) { Cancel = true };

        signal.Handle(second);

        second.Cancel.Should().BeFalse();
    }

    [Theory]
    [InlineData(PosixSignal.SIGINT, 130)]
    [InlineData(PosixSignal.SIGHUP, 129)]
    [InlineData(PosixSignal.SIGTERM, 143)]
    public void TheFirstSignal_GivesTheExitCodeItWouldEndTheProcessWith(PosixSignal first, int code)
    {
        using var stop = new CancellationTokenSource();
        var signal = new StopSignal(stop);

        signal.Handle(new PosixSignalContext(first));
        signal.Handle(new PosixSignalContext(first == PosixSignal.SIGINT ? PosixSignal.SIGTERM : PosixSignal.SIGINT));

        signal.ExitCode.Should().Be(code);
    }
}
