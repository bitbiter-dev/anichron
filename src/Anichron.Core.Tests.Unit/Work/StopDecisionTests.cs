using Anichron.Core.Work;

namespace Anichron.Core.Tests.Unit.Work;

public sealed class StopDecisionTests
{
    [Theory]
    [InlineData(StopAction.Disable, false, false, false, null)]
    [InlineData(StopAction.Disable, false, false, true, null)]
    [InlineData(StopAction.Disable, true, false, false, StopOutcome.Disabled)]
    [InlineData(StopAction.Disable, true, false, true, StopOutcome.Refused)]
    [InlineData(StopAction.Disable, true, true, false, StopOutcome.Refused)]
    [InlineData(StopAction.Disable, true, true, true, StopOutcome.Refused)]
    [InlineData(StopAction.Remove, false, false, false, null)]
    [InlineData(StopAction.Remove, false, false, true, null)]
    [InlineData(StopAction.Remove, true, false, false, null)]
    [InlineData(StopAction.Remove, true, false, true, StopOutcome.Refused)]
    [InlineData(StopAction.Remove, true, true, false, null)]
    [InlineData(StopAction.Remove, true, true, true, StopOutcome.Stopping)]
    public void Settled_EndsWithoutWritingOnlyWhenNothingWouldChange(
        StopAction action, bool isDisabled, bool isRemoving, bool running, StopOutcome? expected)
        => StopDecision.Settled(action, isDisabled, isRemoving, running).Should().Be(expected);

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, true)]
    public void IsStopping_IsBeingRemovedOrDisabledWhileAnItemRuns(bool isDisabled, bool isRemoving, bool running, bool expected)
        => StopDecision.IsStopping(isDisabled, isRemoving, running).Should().Be(expected);

    [Theory]
    [InlineData(true, false, StopOutcome.Removed)]
    [InlineData(false, true, StopOutcome.Stopping)]
    [InlineData(false, false, StopOutcome.Disabled)]
    public void Written_IsRemovedThenStoppingWhileAnItemRunsThenDisabled(bool removed, bool stillRunning, StopOutcome expected)
        => StopDecision.Written(removed, stillRunning).Should().Be(expected);
}
