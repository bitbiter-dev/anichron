# Tooling that outgrows bash is C#, mutated weekly

Status: accepted (decided and designed on #1084; the weekly mutation decided on #1573)

## Decision

- **Language:** helper tooling whose logic outgrows bash moves to C#, in `src/Anichron.Tools`, one namespace per tool and the tool's name its first argument. A script stays the entry point every caller and doc names.
- **Gate:** its unit tests, analyzers, format check and architecture rules gate every PR that touches it. Its mutation tests do not: the project is weekly-only (`IsMutatedWeeklyOnly` in its csproj), so only the weekly full run and a sweep someone asks for mutate it.
  - There it is a target like any other: whole, at 100%, its only excluded files the wiring and real-terminal adapters ADR 0005 lists under "Files". A survivor fails the weekly run and gets a test, or a proof that it is equivalent.
  - Only a project that does not ship may be weekly-only (`scripts/mutation-guard.sh`).
- **Seams:** the clock is a `TimeProvider`, and GitHub, git and processes are interfaces typed for what the tool needs, so its logic is tested without spawning anything. Only the process runner starts a process (`tools-start-processes-only-in-runner`), and the project references no other Anichron project (`tools-stand-alone`).
  - Each tool's ports and their adapters live in its namespace. `GitCli` and `GhCli` stay tool-agnostic, and no root type but `ToolCommand`, nor a shared namespace's type, reaches a tool (`tools-shared-code-knows-no-tool`).
- **Running:** a script runs a build kept outside every worktree, named by the hash of all it was built from and shared by the worktrees (`scripts/tools-build.sh`). It builds only when no such build is there, and a build stays while a process runs it, so a tool may remove its own worktree.

## Why

- A polling state machine, a Markdown parser and a watchdog in bash are tested only through fake binaries on `PATH` and argument strings; in C# they are tested on plain values and typed fakes.
- The backend's test infrastructure, analyzers and mutation setup apply unchanged.
- The tooling never ships, but its mutation runs took more of the machine than those of all the product's backend projects together, and the product's runs waited for them.
- A build named by its inputs is never an older one, whatever the timestamps say, and an unchanged tool starts without a build or its lock.

## Rejected

- **Keeping bash and fixing only its tests:** the parser and state machine stay untestable on plain values.
- **File-based apps (`dotnet run file.cs`):** Stryker.NET cannot mutate them.
- **A local `dotnet tool`:** a pack and version bump on every change, and a branch's change does not run until the bump.
- **`dotnet run` from the worktree:** the build output is deleted while a tool that removes its worktree still runs.
- **A build per run:** every run compiles, and waits for the other sessions' builds.
- **Compiling a kept build through the worktree's `obj/`:** another build writes there without the lock, so its older output could be kept under the new key.
- **A kept build per worktree:** it needs the same key, use marks and sweep, and every worktree still builds what another has built.
- **Mutating it on every PR:** its cost falls on the product's runs too.
- **No mutation testing of it at all:** it holds the gates that judge the product, and one that wrongly passes lets product bugs through.
- **A lower threshold or a whole-project exclusion:** survivors hide in the slack (`docs/mutation-testing.md`, "Why there is no slack").

## Consequences

- A weak test in the tooling can go unnoticed until the next weekly run.
- A build restores and compiles cold, in a directory of its own.
- A file the build starts to read outside the project's folder joins `inputs` in `scripts/tools-build.sh`; otherwise its change is answered with an older build.
- The assembly names no commit (`Anichron.Tools.csproj`): every commit would be another build.
- A script that ports its logic deletes its bash tests with it; the C# tests replace them.
- The `light`, `heavy` and `land` locks are the tools' (`Anichron.Tools.Processes.LockQueue`). `with-lock.sh` stays bash for the one lock taken before the tools are built, `tools-build`.
- `merge-review.sh` and the other scripts stay bash until their logic outgrows it.
