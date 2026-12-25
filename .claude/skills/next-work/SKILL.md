---
name: next-work
description: Next work from the issue tracker, as ranked tables. Ready to implement, needs an agent's design note, needs a grilling session with the maintainer, or ready for the maintainer to do, by release, then the issues without a release and a few ideas. Use when asked what to work on next, which issues are ready, or what needs design or a decision.
---

A read-only report. The skill changes no label, comment or issue: what to do with the lists is the maintainer's call.

## 1. Map the request to flags

`scripts/next-work.sh` classifies, ranks and renders; its rules are `src/Anichron.Tools/NextWork/`. Turn the request into its filters, each repeatable:

| The request names | Flag |
|---|---|
| a release label (`alpha`, `beta`, `v1.0`; what each gates: `docs/agents/triage-labels.md`, "Release labels") | `--release <label>` |
| a milestone or epic | `--milestone '<exact title>'` |
| a kind of work, or what is blocked or mislabelled | `--table <name>`: the names, and what each prints, are `Sections` in `src/Anichron.Tools/NextWork/Report.cs` |

No filter in the request means no flag. Example: "alpha, triage only" is `--release alpha --table grilling`.

## 2. Run and show

```bash
scripts/next-work.sh <flags>
```

Show its output as it is, then name the flags you used. Don't reclassify, reorder or add issues; a row that looks wrong is a script bug or a mislabelled issue, so say which.
