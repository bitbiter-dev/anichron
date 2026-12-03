# Reviewing a design note

You are the other session that approves a design note (`.claude/docs/design-process.md`, "Approving"). Read that file, then the issue with `gh issue view <n> --json title,body,comments`, then the note. Check it against the code, not just against itself: open the files it names, and the ones it should have named.

Check each of these:

1. **Options are real:** each is something a competent engineer could pick, with a cost that holds up in the code. A straw man doesn't count.
2. **The pattern was weighed:** when the note extends an existing pattern, one option changes the pattern instead.
3. **The first caller exercises the interface:** the caller named would call every part of what is built. A part no caller uses is a building block without a caller.
4. **Constraints match the code:** every claim about the current system is true on the current checkout.
5. **Hard to reverse is honest:** what the recommendation commits us to is listed, and each item cites a maintainer decision on the issue.
6. **Nothing inferred is a requirement:** scope, edge cases and priorities come from the issue body or its `## Decision` comments.

When the brief names a pending `actions.md`, the comments in it count as posted.

Reply with exactly one of:

- `agree`, with one line on why it holds;
- numbered objections, each naming the check, the evidence (file and line, or the issue text) and what would settle it.

Object only where the evidence is there. Taste is not an objection. In a later round, check whether each earlier objection is settled by the revision or the rebuttal, and raise new ones only if the revision introduced them.
