---
name: next-work
description: Next work from the issue tracker, as ranked tables. Ready to implement, needs an agent's design note, needs a grilling session with the maintainer, or ready for the maintainer to do, by release, then the issues without a release and a few ideas. Use when asked what to work on next, which issues are ready, or what needs design or a decision.
---

A read-only report. The skill changes no label, comment or issue: what to do with the lists is the maintainer's call.

## 1. Map the request to flags

`scripts/next-work.sh` classifies, ranks and renders; its header says where each rule lives. Turn the request into its filters, each repeatable:

| The request names | Flag |
|---|---|
| a release (`alpha`, `v1.0`) | `--release <label>` |
| a milestone or epic | `--milestone '<exact title>'` |
| ready work | `--table ready` |
| design work | `--table design` |
| triage, grilling, decisions for the maintainer | `--table grilling` |
| work for the maintainer, `ready-for-human` | `--table human` |
| issues without a release | `--table no-release` |
| ideas | `--table ideas` |
| what is blocked or mislabelled | `--table noted` |

No filter in the request means no flag. Example: "alpha, triage only" is `--release alpha --table grilling`.

## 2. Run and show

```bash
scripts/next-work.sh <flags>
```

Show its output as it is, then name the flags you used. Don't reclassify, reorder or add issues; a row that looks wrong is a script bug or a mislabelled issue, so say which.
