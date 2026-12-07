# Schedule intervals live in the database

Status: accepted (decided on #758, designed on #763)

## Decision

- **Each periodic kind has one interval for every storage config,** stored in whole hours in `WorkScheduleIntervals`: Crawl, Burst detection, Compact previews, Token cleanup and Work item retention.
- **The migration seeds the rows.** No environment variable sets an interval, and no schedule can be switched off.
- **Bounds:** a check constraint holds every interval within `WorkScheduleInterval.MinHours` and `MaxHours` (1 hour to 30 days 23 hours).
- **Every Worker reads the intervals at each scheduler tick,** so a change applies without a restart. The crawl's failure backoff scales by the stored crawl interval.
- **Only the API writes an interval;** Workers only read them.
- `WorkItemRetentionDays`, the lease and the heartbeat stay Worker settings.

## Why

- **The admin changes an interval in the work queue,** not by editing the compose file and restarting each Worker.
- **The API shows when each schedule runs next.** With the interval in the database, it applies the scheduler's own rule (`ScheduleTiming`) to data it can already read; no Worker has to publish anything.
- **A typed, constrained row per kind** keeps a bad value out of the database instead of failing a tick.

## Rejected

- **Intervals as Worker env settings, published with each presence beat:** the admin could see them but not change them, and two Workers could disagree.
- **A generic key–value settings table:** untyped values with no per-value constraint, string keys copied between hosts, and no second setting asking for it.

## Consequences

- An upgrade from a release with the env settings ignores them; the release note says so.
- Changing the bounds takes a migration.
- A Worker without the rows cannot schedule: the migration that creates the table also seeds it.
