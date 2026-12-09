# Hands-on checks

What the automated suites cannot check, looked at by hand on a real device against the testbed (`tools/media/README.md`). `scripts/hands-on.sh` walks through them and writes a report; its header says how a run goes.

`checks.json` is the one home of the checks. A change to a feature adds, updates or deletes that feature's checks.

- `devices`: each device id and its name. A check names its devices by id.
- `areas`: in risk order, so a run stopped early has covered what matters most. An area holds its `id`, `name`, `preconditions`, a one-line `tapAround` prompt, its `checks` in order, and an optional `setup` and `reset`.
- A check holds a stable `id`, its one-line `text` (what to do, what to see), its `devices`, whether it is `blocking`, and its `refs` (the PRs or issues behind it).
  - `text` names a testbed feature day by its case id (`cases()` in `tools/media/testbed.py`), never by its date or what it shows: `testbed/CHECKLIST.md` holds those.
  - `command`: one testbed command the maintainer runs at the right moment with `r`.
  - `notCovered`: the reason a check can't be made fast. It is never asked.
- `setup`, `reset` and `command` are `scripts/testbed.sh` argument lists, limited to its time controls and the `delete` scenario, which skips what it already deleted.

`scripts/hands-on.sh check` holds the rules (required fields, unique ids, known devices, allowed commands); CI's `Docs` job runs it.

A report is `testbed/reports/<device>/<started>.json`; `start()` and `record()` in `scripts/hands-on.sh` write its fields.
