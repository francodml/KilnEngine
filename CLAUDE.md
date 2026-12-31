# CLAUDE.md

Guidance for coding agents working in this repository. It holds rules and pointers only. How the
engine works is in the documents below.

Kiln is a general-purpose, code-first C#/.NET game engine built on Silk.NET. It is early: many types
are scaffolds whose shape is set by the specification and whose bodies are still to land. The games
under `Samples/` exist to exercise the engine.

## Commands

```powershell
dotnet build KilnEngine.slnx    # build (net10.0)
dotnet run --project Samples/HelloKiln -- --headless --steps 120   # self-check; exit code is the verdict
./Utils/guard-layering.ps1      # layering guard, run before committing
```

There are no test projects yet (D084), so there is no `dotnet test`.

The guard currently fails for known reasons: it still uses the old project names, and it rejects
legitimate Silk.NET imports in `Kiln.Host`. Do not remove those imports to satisfy it. Keep the script
**ASCII-only**, because Windows PowerShell 5.1 reads it as ANSI.

## Where things are

| Question | Read |
|---|---|
| How a subsystem works | `docs-local/ENGINE_FROM_SCRATCH.md`, by section: §1 time, §2 threads, §3 resources, §4 world, §5 transforms, §6 extraction, §7 views, §8 render backend, §9 input, §10 scripting host, §11 diagnostics, §12 layering |
| What to build next, and what is done | `.claude/context/requirements.md` (`KR-xx`) |
| What was decided | `.claude/context/decisions.md` (`Dxxx`) |
| Why it was decided | `docs-local/DESIGN_SESSION_NOTES.md` |
| Where Kiln differs from other engines on purpose | `docs-local/DESIGN_DEPARTURES.md` |
| What a term means | `docs-local/engine-glossary.md` |
| Render passes and the pass graph | `docs-local/KILN_RENDER_PASSES_SPEC.md` |

Read the relevant spec section before changing a subsystem's shape. Where the code and the spec
disagree, check the register: the code may not have caught up yet. The frame loop is the main case
(KR-34).

## Rules

- **Kiln never references a game**, and carries no concept that belongs to one particular game (D081).
  Name the generic concept and let a game give it meaning.
- **Respect the layering in spec §12.** Graphics-API symbols appear only in `Kiln.Render.<api>`, and
  audio-API symbols only in `Kiln.Audio.<api>`. `Kiln.Logic` and `Kiln.Render` never reference each
  other. Core, Resources, Logic, Render and Audio take no `PackageReference`.
- **Only `Kiln.Host` creates threads** (spec §2).
- **Hold an `EntityId`, never a dense index, across a frame.** Add and remove components through
  `World`, never through `Store<T>`, and call `World.Touch<T>` after an in-place write that extraction
  must see.
- **Missing engine capability?** Add a KR and build that, not a game-specific shortcut. Update its
  status when it lands.
- **Do not settle an `Open` decision by implementing it.** Ask.

## Code style

- File-scoped namespaces. Implicit usings, nullable and unsafe come from `Directory.Build.props`;
  leave the commented-out copies in project files alone.
- XML doc comments explain reasoning and invariants, not the signature, and cite the spec section a
  type implements (`§4`).
- Scaffolds say that they are scaffolds, with a `TODO(§n)` for what is missing.
- Commit messages name the KR and decision IDs they touch.

## Decisions and journals

- **Design docs describe the design as it stands.** Keep status, decision dates and change history out
  of `docs-local/`, the README and XML comments. They belong in the ledger and the journal.
- **Ledger: `.claude/context/decisions.md`.** It holds the current state, one table row per
  decision.
  - Columns: `ID | Decision | Date | Status | Proposed by | Docs`.
  - IDs are `D001` and up, sequential, and never reused.
  - Dates are `YYYY-MM-DD`. The Date column is the date the decision was created.
  - Status is one of `Open`, `Agreed`, `Rejected`, or `Superseded by Dxxx`.
  - Proposed by is `User` or `Claude`.
  - The Decision cell is one self-contained line, so a lookup can usually stop at the row.
  - A status change edits the row in place.
- **What gets a row:** a choice that shapes code or docs beyond the change at hand, whether it is
  proposed or agreed. Routine implementation details do not get a row. A suggestion you make is
  `Open` until the user agrees to it.
- **Journal: `.claude/context/journal/YYYY-MM-DD.md`.** One file per day, append-only.
  - Never edit an earlier line, including lines written by other sessions.
  - Each session appends a `## <topic>` heading before its first entry.
  - Log entries as they happen, in these forms: `- D012 created (Open): <line>` and
    `- D012 Open -> Agreed` (also `Agreed`, `Rejected`, or `Superseded by D015`). Add short
    context lines worth keeping, such as what was rejected and why, or what is blocked.
- **Detailed decision docs** go in `.claude/context/decisions/Dxxx-<slug>.md`. Write one only when
  the user asks. You may suggest one for a large decision. The Docs column is `—` until a detailed
  doc exists, or it points to an existing doc section that already covers the decision.
- **Keep it cheap.**
  - Do not read the whole ledger or any journal at session start. Grep the ledger by ID, keyword
    or status (`| Open |`) when a topic touches a past decision.
  - Read journals only when the user asks about history.
  - Write by appending to the journal and by replacing a single ledger row keyed on its ID. Do not
    rewrite either file.
