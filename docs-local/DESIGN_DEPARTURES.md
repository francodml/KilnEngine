# Where Kiln departs from common practice

These differences from other engines are deliberate. Do not "correct" one to match what Unity,
Unreal, Godot or Bevy does: changing a row is a design decision and goes through the ledger
(`.claude/context/decisions.md`). `§` numbers refer to `ENGINE_FROM_SCRATCH.md`.

| Area | Common practice | Kiln | Cost accepted |
|---|---|---|---|
| Focus loss and minimise | The engine often throttles or pauses (`runInBackground`) | The loop keeps running; a lifecycle intent tells the game (D034) | Each game must handle the intents itself |
| System ordering | Declared dependencies or tick groups with prerequisites (Bevy ordering, Unreal tick groups, DOTS `UpdateBefore`) | Three fixed phases, then registration order (D039) | Implicit coupling to registration order. Revisit if system count makes order fragile |
| Component storage | Archetype/table storage (Unity DOTS, Bevy tables, Flecs) | Sparse set per type | Multi-component queries cost more. Add and remove are cheap, and stores are independent |
