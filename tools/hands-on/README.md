# Hands-on checks

What the automated suites cannot check, looked at by hand on a real device against the testbed (`tools/media/README.md`). `scripts/hands-on.sh` walks through them and writes a report; `Wizard` in `src/Anichron.Tools/HandsOn/` says how a run goes.

To resume a run on another day, run `scripts/testbed.sh` first (a branch run with its `DEVICE_API_IMAGE`), then `scripts/hands-on.sh`. Starting the testbed pulls, so the run may go on with a newer build; the wizard says so, and each result records its own.

The device `ios-floor-simulator` is a simulator on this Mac: `scripts/floor-simulator.sh` opens the running testbed in it, before `scripts/hands-on.sh`.

## The checks

`checks.json` is the index and `areas/<id>.json` holds an area; together they are the one home of the checks. A change to a feature adds, updates or deletes that feature's checks.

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
- `refs`: the PRs or issues behind it; none by default.

**Rules:**

- `do` and `see` have one form, which `Checks` in `src/Anichron.Tools/HandsOn/` holds. `scripts/hands-on.sh check` applies it and every other rule; CI's `Docs` job runs it.
- Neither names a condition: `needs` does.
- Either names a testbed feature day or scenario by its case id in backticks (`scripts/testbed.sh cases`), never by its date or what it shows. `testbed/CHECKLIST.md` holds those, and the wizard prints them with the case's links.
- `setup`, `reset` and `command` are `scripts/testbed.sh` argument lists, limited to the commands `scripts/testbed.sh arities` lists (those marked `check` in its `commands`, and every scenario). `scripts/testbed.sh --help` says what each does.
- No step relies on what an earlier one left. A state beyond the area's start comes from the step's `setup`, so a resumed run or a second device answers the same.
- An instruction that holds for a whole area goes in its `summary`, and no step or check repeats it.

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
- `issue`: the number of the issue the finding became or joined, carried over to a result that verifies it; `dropped`: why nothing is to be done about it. `scripts/hands-on.sh record` writes either, in place of the other.
- `knobs`, `build`: the testbed's knobs and build when it was answered; `null` when its status could not be read. For a result with no `build` at all, a reader takes the report's own `build`, the one its run started on.

A report with `verifies`, the file name of another in its folder, asks that one's findings again (`scripts/hands-on.sh verify`):

- It has no `scope`. An `ok` says the finding is fixed, a `finding` that it is still there.
- `Finding` in `src/Anichron.Tools/HandsOn/` says what counts as a finding and as its latest state; `FindingSorter` says which are asked.
- A finding whose check is gone is asked as it was recorded.

`log` and `images` are paths relative to the folder holding the report (`<started>/<file>`). A reader uses them as given and never builds a file name.

A finding on a blocking check is a blocking one, whatever it says. What shouldn't block goes under "Anything else?".

`/hands-on-report <file>` turns a report into a grilling and confirmed issues; a run walked to its end prints the command for its report.
