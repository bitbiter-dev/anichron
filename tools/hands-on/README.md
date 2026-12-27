# Hands-on checks

What the automated suites cannot check, looked at by hand on a real device against the testbed (`tools/media/README.md`). `scripts/hands-on.sh` walks through them and writes a report; `Wizard` in `src/Anichron.Tools/HandsOn/` says how a run goes.

To resume a run on another day, run `scripts/testbed.sh` first (a branch run with its `DEVICE_API_IMAGE`), then `scripts/hands-on.sh`. Starting the testbed pulls, so the run may go on with a newer build; the wizard says so, and each result records its own.

The device `ios-floor-simulator` is a simulator on this Mac: `scripts/floor-simulator.sh` opens the running testbed in it, before `scripts/hands-on.sh`.

`checks.json` is the one home of the checks. A change to a feature adds, updates or deletes that feature's checks.

- `devices`: each device id and its name. A check names its devices by id.
- `areas`: in risk order, so a run stopped early has covered what matters most. An area holds its `id`, `name`, a one-line `summary`, `startIn` (the state to be in, and what must exist, before its first check), a one-line `tapAround` prompt asked with "Anything else?", its `checks` in order, and an optional `setup` and `reset`.
- A check holds a stable `id`, its one-line `text` (what to do, what to see), its `devices`, whether it is `blocking`, and its `refs` (the PRs or issues behind it).
  - `text` names a testbed feature day or scenario by its case id in backticks (`scripts/testbed.sh cases`), never by its date or what it shows: `testbed/CHECKLIST.md` holds those, and the wizard prints them with the case's links (`scripts/testbed.sh links`), so a `text` that names its cases doesn't send the reader to the file. Nothing else in a `text` takes backticks.
  - `command`: one testbed command the maintainer runs at the right moment with `r`.
  - `wait`: seconds the wizard's timer counts down (`t`); the `text` says "wait for the timer", never the duration.
  - `notCovered`: the reason a check can't be made fast. It is never asked.
- `setup`, `reset` and `command` are `scripts/testbed.sh` argument lists, limited to the commands `scripts/testbed.sh arities` lists (those marked `check` in its `commands`, and every scenario).
  - A state a check needs comes from one of them, never from a step in `startIn`, so a second run or a second device answers the same. `scripts/testbed.sh --help` says what each does.

An instruction that holds for a whole area goes in its `summary`; one for a single check, in that check's `text`.

`scripts/hands-on.sh check` applies the file's rules, which `Checks` in `src/Anichron.Tools/HandsOn/` holds; CI's `Docs` job runs it.

`scripts/hands-on.sh floor` prints which commits the `ios-floor-simulator`'s blocking checks passed on; `scripts/release-wizard.sh` marks those. `Floor` beside the wizard says which answers count.

A report is `testbed/reports/<device>/<started>.json`; `RunReport` in `src/Anichron.Tools/HandsOn/` writes its fields. Its attachments lie in the folder beside it named for it (`<started>/`). `areasDone` lists the areas whose "Anything else?" ended or that were skipped; a resume asks none of them again. `areas` lists the ids of the areas picked for the run; it is absent when the run covers every area. `abandoned` is `true` on a run ended early from the wizard's menu, its `finished` set then; its unanswered checks have no result. A result may hold these fields, and a reader takes each as optional:

- `shownAt`: when its check (or "Anything else?") was shown, UTC; on every result but an area skip (`reason: "area skipped"`).
- `log`: the runs of the check's `command` and their output, then the testbed's logs from `shownAt` to `answeredAt`; on every shown result whose answer isn't `ok`, and on an `ok` to a check whose `command` ran.
- `images`: the images attached to an issue or note.
- `knobs`, `build`: the testbed's knobs and build when it was answered; `null` when its status could not be read. For a result with no `build` at all, a reader takes the report's own `build`, the one its run started on.

`log` and `images` are paths relative to the folder holding the report (`<started>/<file>`). A reader uses them as given and never builds a file name.

`/hands-on-report <file>` turns a report into a grilling and confirmed issues; a run walked to its end prints the command for its report.
