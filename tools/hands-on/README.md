# Hands-on checks

What no automated test can read ("A test or a check"), looked at by hand on a real device against the testbed (`tools/media/README.md`). `scripts/hands-on.sh` walks through them and writes a report; `Wizard` in `src/Anichron.Tools/HandsOn/` says how a run goes.

To resume a run on another day, run `scripts/testbed.sh` first (a branch run with its `DEVICE_API_IMAGE`), then `scripts/hands-on.sh`. Starting the testbed pulls, so the run may go on with a newer build; the wizard says so, and each result records its own.

The device `ios-floor-simulator` is a simulator on this Mac: `scripts/floor-simulator.sh` opens the running testbed in it, before `scripts/hands-on.sh`.

## A test or a check

This is the rule for how UI behaviour is covered; every other doc points here. It says nothing of the API or the Worker.

**Covered** means both:

- Every changed UI behaviour has a test at any level, or a hands-on check when no test can read it.
- Every feature's main path (opening its screen and doing what it is for) also runs against the real API, in an E2E test or a hands-on check.

**A test, never a check,** when it can read the expectation from the page and the device plays no part: a text, a count, a route, what survives a reload. A position, a size or an order counts, once a test measures it.

- An existing test at any level is enough.
- A new one is an E2E test only where the unit tests use a stand-in: the lock and the channel between tabs, real layout, sessions in two browsers. Otherwise it is seam 2 (CLAUDE.md, "The UI", "Tests").

**A check by hand** for what only a device or a person can judge:

- Motion and feel, and finger gestures; a plain tap is none.
- Colour, depth, whether it looks right, and the safe areas around the notch.
- The system's own UI, sound and video playback, and screen readers.
- The installed app, and closing and reopening it.
- How a language reads.
- What depends on the browser's own history or cache. It is asked only on iPhone Safari and Android Chrome: Playwright's WebKit is not Safari (ADR 0027), and a test's back is not Android's.

**A check a test has replaced is deleted,** never kept as non-blocking, and its PR names the test. When that test doesn't assert what the check's `see` says, add the assertion first.

## The checks

`checks.json` is the index and `areas/<id>.json` holds an area; together they are the one home of the checks. A change to a feature adds, updates or deletes that feature's checks, by the rule above.

**The index:**

- `devices`: each device id and its name.
- `groups`: a name for several devices. A `devices` list takes device ids and group names.
- `conditions`: each state of the device some checks need, with its `id`, its `name`, and how to `set` and `unset` it. What holds for every check under it goes in `set`.
- `areas`: the area ids in risk order, so a run stopped early has covered what matters most.

**An area** holds its `id` (its file's name), `name`, a one-line `summary`, `startIn` (the state to be in, and what must exist), a one-line `tapAround` prompt asked with "Anything else?", its `steps` in order, and an optional `setup` and `reset`. Checks of the same logic sit together, in one area.

**A step** is one action, done once:

- `do`: the action, as an instruction.
- `checks`: what to look at after it, each answered on its own.
- `setup`: testbed commands the wizard runs before it shows the step.
- `command`: one testbed command the maintainer runs at the right moment with `r`.
- `wait`: seconds the wizard's timer counts down (`t`); `do` says to press it, never the duration.

**A check** is one expectation:

- `id`: unique across the areas, and stable. A check split in two gets two new ids.
- `see`: what shows when it passes, as a statement in the present tense.
- `needs`: the condition it holds under. A run asks each condition's checks together, after every area. Without a condition, the check holds in the area's own start.
- `notCovered`: the reason a check can't be made fast. It is never asked.

**On an area, a step or a check,** the nearest wins, and repeating what is inherited is an error:

- `devices`: where it is asked.
- `blocking`: whether it must pass before the beta.
- `refs`: the PRs or issues behind it; none by default. An answer counts only while they stay the same ("An outdated answer").

**Rules:**

- `do` and `see` have one form, which `Checks` in `src/Anichron.Tools/HandsOn/` holds. `scripts/hands-on.sh check` applies it and every other rule; CI's `Docs` job runs it.
- Neither names a condition: `needs` does.
- Either names a testbed feature day or scenario by its case id in backticks (`scripts/testbed.sh cases`), never by its date or what it shows. `testbed/CHECKLIST.md` holds those, and the wizard prints them with the case's links.
- `setup`, `reset` and `command` are `scripts/testbed.sh` argument lists, limited to the commands `scripts/testbed.sh arities` lists (those marked `check` in its `commands`, and every scenario). `scripts/testbed.sh --help` says what each does.
- No step relies on what an earlier one left. A state beyond the area's start comes from the step's `setup`, so a resumed run or a second device answers the same.
- An instruction that holds for a whole area goes in its `summary`, and no step or check repeats it.

## An outdated answer

An `ok`, or a dropped answer, no longer counts once what its check looks at has changed since the build it was given on. `History` in `src/Anichron.Tools/HandsOn/` decides it from the check's text, its condition (`needs`) and its `refs`. An answer whose build is unknown, or whose build's checks can't be read, is outdated too. So:

- **A PR that changes what a check looks at adds its issue's number to that check's `refs`**, also when the check's text stays the same. It adds its own number when it has no issue, or when the issue is already there.
- An area's `refs` don't reach a step or a check with its own: add the number to each of those.
- A side effect nobody noticed and a dependency bump expire nothing.

`scripts/hands-on.sh status [<commit>]` prints, for each device, how many blocking checks passed and the ids of the others: an open finding, outdated or unanswered. It holds nothing else of a report, so it may be posted on #503: `scripts/hands-on.sh status | gh issue comment 503 --body-file -`. What it means for a release: `docs/releasing.md`, "Prerequisites". A run since the last report asks the same checks, and the ones that don't block.

## Reports

`scripts/hands-on.sh floor` prints which commits the `ios-floor-simulator`'s blocking checks passed on; `scripts/release-wizard.sh` marks those. `Floor` beside the wizard says which answers count.

A report is `testbed/reports/<device>/<started>.json`; `RunReport` in `src/Anichron.Tools/HandsOn/` writes its fields. Its attachments lie in the folder beside it named for it (`<started>/`). `areasDone` lists the areas whose "Anything else?" ended or that were skipped before their conditions; a resume opens them again only for their checks under a condition. `areas` lists the ids of the areas picked for the run; it is absent when the run covers every area. `checks` lists the ids a run of named checks (`scripts/hands-on.sh ask <check id>...`) was started for. `abandoned` is `true` on a run ended early from the wizard's menu, its `finished` set then; its unanswered checks have no result. A result holds its check's `do` and `see` and its `answer` (`AnswerKinds`), and may hold these fields, which a reader takes as optional:

- `text`: in place of `do` and `see`, on a result from before checks had steps.
- `needs`: the id of the condition it was answered under.
- `shownAt`: when its check (or "Anything else?") was shown, UTC; on every result but an area skip (`reason: "area skipped"`) or a condition's (`"pass skipped"`).
- `log`: the runs of the step's `command` and their output, then the testbed's logs from `shownAt` to `answeredAt`; on every shown result whose answer isn't `ok`, and on an `ok` to a check whose step's `command` ran.
- `finding`, `number`: what is wrong, in one line, and the finding's number in its report. A changed or removed finding leaves the other numbers as they are.
- `sameAs`: in place of both, the `number` of the finding it repeats.
- `reason`: why it was skipped.
- `images`: the images attached to a finding.
- `verifies`: the `answeredAt` of the finding it asks again, in a report that verifies another.
- `issue`: the number of the issue the finding became or joined, carried over to an answer that verifies it, but not to a skip; `dropped`: why nothing is to be done about it, so its check counts as passed. `scripts/hands-on.sh record` writes either, in place of the other, and a run that has the report open keeps it.
- `knobs`, `build`: the testbed's knobs and build when it was answered; `null` when its status could not be read. For a result with no `build` at all, a reader takes the report's own `build`, the one its run started on.

A report with `verifies`, the file name of another in its folder, asks that one's findings again (`scripts/hands-on.sh verify`):

- It has no `scope`. An `ok` says the finding is fixed, a `finding` that it is still there.
- `Finding` in `src/Anichron.Tools/HandsOn/` says what counts as a finding and as its latest state; `FindingSorter` says which are asked.
- A finding whose check is gone is asked as it was recorded.

`log` and `images` are paths relative to the folder holding the report (`<started>/<file>`). A reader uses them as given and never builds a file name.

A finding on a blocking check is a blocking one, whatever it says. What shouldn't block goes under "Anything else?".

`/hands-on-report <file>` turns a report into a grilling and confirmed issues; a run walked to its end prints the command for its report.
