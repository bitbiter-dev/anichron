# A Worker exits rather than run beside a handler it cannot stop

Status: accepted (decided and designed on #857)

## Decision

- **A cancelled attempt has a cancel grace** (`WorkerSettings.WorkCancelGraceSeconds`) to stop, timed on the Worker's clock from its first trigger: a heartbeat that saw a cancel request, the attempt stopping itself, or a heartbeat that found it lost. A later trigger does not restart it. An attempt without a trigger is never given up.
- **Past the grace, the Worker gives the attempt up and exits.** Its heartbeat stops extending the lease, nothing more is written about the item, a `Critical` log names it, and the process exits non-zero (`WorkerStop.ExitCode`). The container's restart policy brings the Worker back.
- **Lease recovery settles the item** by its existing rules: `Cancelled` with a request, otherwise requeued with a stall or failed at the stall limit.
- **The grace is bounded by the lease** (`WorkerSettings.Validate`, `GiveUpMargin()`). Giving up arms an exit deadline half that margin later (`WorkerStop.GiveUp`), which ends the process through `Environment.Exit` if the host's graceful stop has not, whatever its services' stops wait for. So the process is gone before the item's lease can be recovered.
- **The admin sees why:** when its beat loop ends for the give-up, the Worker snapshots the item's kind and owner on its `WorkerPresences` row (`WorkerPresenceBeat`), and the Workers card says to restart it. Its next beat clears them.

## Why

- **A .NET task cannot be killed;** only the process exiting ends a handler stuck in a blocking read on a stalled mount or a native call that ignores its token.
- **Never two attempts on one config's files:** once the lease is recovered, another Worker may start on the same config, so the old handler must be gone first.
- **No new state or endpoint:** the existing cancel paths (an admin's cancel, a storage config's stop) complete on their own once the item ends.

## Rejected

- **An admin's "force end":** a new endpoint and item state, and a second attempt could start beside the one still running.
- **Staying up and refusing to claim:** a new Worker state that still needs an operator.
- **A parallel executor that keeps claiming:** breaks one attempt per config.
- **Each handler in a child process, killed at the grace:** the handler's services, progress and cancel across a process boundary, for one rare case.
- **Waiting out the host's shutdown timeout, or deriving it from the margin:** `Host.StopAsync` still waits for a stop that ignores its token, and nothing bounds the disposal after it. It would also shorten every normal stop.
- **A deadline on the presence stop alone:** the scheduler's tick, an in-flight beat and the disposal still run unbounded around it.
- **`FailFast` at the deadline:** it loses the log and the reason, and exits with the abort status instead of `WorkerStop.ExitCode`.

## Consequences

- A native call that would end just past the grace restarts the Worker.
- A Worker run without a restart policy stays offline until an operator starts it; the Workers card says so.
- A read in uninterruptible sleep on a hard NFS mount can keep the process from exiting even under `SIGKILL`. A soft mount or an operator closes that; nothing here can.
- A database that is unreachable or slow at the stop (the usual reason for stopping itself) leaves no reason on the card; the `Critical` log remains.
- A give-up whose stop outlasts the deadline skips disposal: connections drop, and log lines queued after the `Critical` one may be lost.
