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
    [InlineData(1, 1, StopOutcome.Removed)]
    [InlineData(1, 0, StopOutcome.Removed)]
    [InlineData(0, 1, StopOutcome.Stopping)]
    [InlineData(0, 0, StopOutcome.Disabled)]
    public void Written_IsRemovedThenStoppingWhileAnItemRunsThenDisabled(int deleted, int stillRunning, StopOutcome expected)
        => StopDecision.Written(deleted, stillRunning).Should().Be(expected);

    [Theory]
    [InlineData(1, 0, UserStopOutcome.Deleted)]
    [InlineData(0, 1, UserStopOutcome.Stopping)]
    [InlineData(0, 2, UserStopOutcome.Stopping)]
    [InlineData(0, 0, UserStopOutcome.NotFound)]
    public void UserWritten_IsDeletedThenStoppingWhileAnItemRunsThenNotFound(int deleted, int stillRunning, UserStopOutcome expected)
        => StopDecision.UserWritten(deleted, stillRunning).Should().Be(expected);

    [Theory]
    [InlineData(StopAction.Remove, true)]
    [InlineData(StopAction.Disable, false)]
    public void Removes_OnlyARemoval(StopAction action, bool expected)
        => StopDecision.Removes(action).Should().Be(expected);

    [Theory]
    [InlineData(false, false, false, EnableOutcome.AlreadyEnabled)]
    [InlineData(false, false, true, EnableOutcome.AlreadyEnabled)]
    [InlineData(true, false, false, null)]
    [InlineData(true, false, true, EnableOutcome.Refused)]
    [InlineData(true, true, false, EnableOutcome.Refused)]
    [InlineData(true, true, true, EnableOutcome.Refused)]
    public void EnableSettled_GoesAheadOnlyForADisabledConfigThatIsNotStopping(
        bool isDisabled, bool isRemoving, bool running, EnableOutcome? expected)
        => StopDecision.EnableSettled(isDisabled, isRemoving, running).Should().Be(expected);
}
