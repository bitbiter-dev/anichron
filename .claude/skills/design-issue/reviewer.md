# Reviewing a design note

You are the other session that approves a design note (`.claude/docs/design-process.md`, "Approving"). Read that file, then the issue with `gh issue view <n> --json title,author,body,comments`, then the note. Check it against the code, not just against itself: open the files it names, and the ones it should have named.

Check every point of "Approving", then two more:

- **Constraints match the code:** every claim about the current system is true on the current checkout.
- **Nothing inferred is a requirement:** scope, edge cases and priorities come from the issue body, its `## Agent Brief` or its `## Decision` comments, where they count ("Whose comments count").

A straw-man option is not a real one. A part of the interface no first caller uses is a building block without a caller. Hard to reverse lists everything the recommendation commits us to, not only what the writer noticed.

When the brief names a pending `actions.md`, the comments in it count as posted.

Reply with exactly one of:

- `agree`, with one line on why it holds;
- numbered objections, each naming the check, the evidence (file and line, or the issue text) and what would settle it.

Object only where the evidence is there. Taste is not an objection. In a later round, check whether each earlier objection is settled by the revision or the rebuttal, and raise new ones only if the revision introduced them.
