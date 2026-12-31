# Kiln Design Notes

Code sketches and the reasoning behind Kiln design decisions. Each section names the decisions it
details by their ledger id (`.claude/context/decisions.md`). The ledger says which are agreed and
which are pending; this document does not.

Companion to `ENGINE_FROM_SCRATCH.md`, which remains authoritative. Where a section here differs
from the spec, the ledger entry it cites is the proposed spec change.

`[§N]` marks text quoted from `ENGINE_FROM_SCRATCH.md`, not invented here.

---

## 1. World partial-class split (D011)

`World` is now `sealed partial` across three files. State stays in `World.cs`.

| File | Holds |
|---|---|
| `World.cs` | type doc, **all fields**, properties, Groups section, Internals |
| `World.Entities.cs` | `CreateEntity` ×2, `DestroyEntity`, `IsAlive`, `GroupOf`, `Entity(id)` |
| `World.Components.cs` | `RegisterComponent`, `IsRegistered`, `Store<T>`, `HasComponent`, `AddComponent`, `RemoveComponent`, `Touch` |

**Why fields did not follow their methods:** `_presence` is written from both partials,
`EnsureEntityCapacity` resizes four arrays as a unit, and `DestroyEntity` reads `_presence` to
know which stores to clear. Keeping state in one file makes the "one type enforces the invariant"
property visible — that invariant being that presence mask, stores, and change feed never
disagree.

**Why not real classes:** splitting into classes (`World.Entities.Create`, `World.Components.Add`) where
each owns state. Would produce bidirectional coupling — `Components.Add` calling
`Entities.IsAlive`, `Entities.Destroy` calling `Components.RemoveAll` — over a shared mutable
array. Also collides with existing names: `EntityGroup.Entities` is `IReadOnlyList<EntityId>`,
and `World.Entity(id)` is the façade.

---

## 2. Systems (D012, D039)

**Interface, not base class.** A system implements `IUpdateSystem`, `IFixedUpdateSystem`,
or both (spec §1, D090).

Reasoning:

- Systems are game types [§0: "a game owns ... its systems"]. C# gives one inheritance slot;
  the engine shouldn't spend it. Same argument as the open component registry.
- **There is no shared implementation to inherit** — the test that actually settles base-vs-
  interface. A base class would hold `protected World World;` and nothing else.
- Cross-cutting concerns (§11 per-system timing) belong to the **runner**, which wraps each
  call. That can't be defeated by a system forgetting to call its base.

`World` passed per call rather than via constructor, because `ConfigureSystems(ISystemRegistry)`
doesn't receive the world — constructor injection would force that signature to change. Systems
still hold persistent indexes as fields; only the world reference arrives per call.

**Do not add `int Order { get; }`.** Update order is the phase (`Ui`, `Services`, `Simulation`,
D039), then registration order within it . Keeping it in the registry means the order reads in one place instead of being
scattered across game types.

**Escape hatch if shared behaviour ever appears:** ship `public abstract class SystemBase`
as an *optional* convenience. The contract stays the interface.

---

## 3. Hosting and composition (D013, D014)

### Folder split by audience

- **`Kiln.Runtime/Hosting/`** — the contract a game implements plus the entry point:
  `IGame`, `GameManifest`, `GameContext`, `KilnHost`. Everything a game author reads.
- **`Kiln.Runtime/Composition/`** — the machinery that consumes it. A game author never opens this.

`IGame` and `KilnHost` are mutually referential (`KilnHost.Run(new MyGame(), args)` is all of
`Tools`), so splitting them across folders fragments the front door.

The name `Composition` is slightly a trap: §12's own revision note records that the composition
root *moved out of* `Tools` into the host. What's left in that folder is wiring, not contract.

### The contract [§12]

```csharp
interface IGame {
    GameManifest Manifest { get; }                  // name, window title, initial size, vsync
    void ConfigureResources(IResourceRegistry r);   // provider + decoders
    void ConfigureWorld(World w);                   // component registration
    void ConfigureSystems(ISystemRegistry s);       // step participants, in order
    void OnStart(GameContext ctx);                  // ctx: World, resources, input, time
    void OnShutdown();
}
```

Interface, not `BaseGame`, for the same reason as systems. Members a game leaves empty are
covered by default interface members without spending its inheritance slot.

### What Composition actually contains

```csharp
sealed class GameComposer
{
    public ComposedEngine Compose(IGame game, CompositionOptions options);
}
```

Composition owns exactly two responsibilities: **construction order** and **implementation
choice**. The order is not arbitrary:

1. Diagnostics first (§11) — log factory/profiler/metrics must exist before anything that logs
   during construction.
2. Resource system, then `game.ConfigureResources(r)` — components name resources by id.
3. `World`, then `game.ConfigureWorld(w)` — component registration completes before any system
   resolves a `Store<T>`.
4. Build `GameContext`, call `game.OnStart(ctx)` — the game creates its services here, so they
   exist when systems are configured.
5. `Simulation`, then `game.ConfigureSystems(s)` — driver systems receive the services `OnStart`
   created. The registry is frozen when this returns.

The device comes **after** composition, and only if wanted: the host creates the window and the
backend once the game is composed, so no window exists until `OnStart` has returned, and a
failing hook never opens one. §8's invariant holds: "any object wrapping a device resource is
constructed after device creation, never in a field initialiser." A headless run stops at step 5.

Teardown walks this in reverse.

Other types:

- **`ComposedEngine`** — the assembled graph as a value: `World`, `Simulation`, `IResourceSystem`,
  `RenderScene`, nullable `IRenderDevice`, diagnostics handles.
- **`CompositionOptions`** — chiefly whether a device is wanted, plus backend override from argv.
- **`IRenderDeviceFactory`** + backend selection — §8's "a second backend is an implementation of
  one interface" only pays off if exactly one place chooses.

**One composer with a device-optional switch, never a `HeadlessComposer` alongside a
`WindowedComposer`** — §12: "headless is the same composition minus the device ... so they
exercise the same wiring the windowed path does rather than a parallel one." Writing the second
type means the invariant is already broken.

### What does NOT go in Composition

- `ISystemRegistry` / `IResourceRegistry` **and their implementations** → `Kiln.Core`. A headless
  test must be able to compose a simulation without referencing `Kiln.Runtime`, or `RunHeadless`
  stops being "the same wiring minus the device" and becomes a second path.
- Channels and threads → `Threading/`.
- Window and input capture → `Hosting/` and `Input/`.
- `IGame`, `GameManifest`, `GameContext` → `Hosting/`. Composition *constructs* `GameContext`;
  it doesn't define it.

### Backend acquisition (D014)

§12 says the game never selects a backend, so the host must. Two ways:

- **The host references every backend project.** Legal under the guard: rule 1 permits
  `Kiln.*` → `Kiln.*`, and rule 3 only bars the host from a graphics-API *package* like
  `Silk.NET.OpenGL`. The cost is a reference per backend that ever ships.
- **`Tools` registers the factory.** This puts selection back in the entry point §12 wants to be
  one line.

The hard requirement is a headless composition with no backend loaded, for tests and tools;
beyond that, backend choice is free. The same answer applies to audio backends (D003).

---

## 4. IEntityDefinition (D015, D016)

### Engine side, in full

```csharp
public EntityId CreateEntity(GroupId group, IEntityDefinition definition)
{
    var id = CreateEntity(group);       // engine owns identity, group, transform
    definition.Instantiate(this, id);   // game decides what it's made of
    return id;
}
```

By the time `Instantiate` runs the entity is fully live — slot allocated, generation resolved,
`_alive` set, group membership recorded, transform attached. The definition's only authority is
**composition**: which components, with what initial values.

### Resource ≠ definition

The distinction that makes it click:

| | The resource | The definition |
|---|---|---|
| What | bytes on disk — a game's object record, or a prefab listing components + init data | a live C# object |
| Made | once per **kind**, by the game's `IResourceDecoder<T>` | at decode time, holds the decoded result |
| Used | never directly at runtime | once per **entity**, via `Instantiate` |

This is why `Instantiate` only needs `World`: handles were minted at decode time, once per kind
[§3: "requesting the same id twice returns the same handle and enqueues one decode"].

**Implied constraint not stated in the interface:** one definition instance instantiates many
entities, so definitions must be immutable and stateless. Per-instance data belongs in the
components they add. Worth writing into the doc comment.

### Game side (illustrative; these types don't exist)

```csharp
sealed class ObjectDefinition : IEntityDefinition        // one per catalog entry, built by the decoder
{
    readonly MeshHandle _mesh;                            // minted at decode, shared by every instance
    readonly int _maxHealth, _slotCount;

    public void Instantiate(World w, EntityId id)
    {
        w.AddComponent(id, new Renderable(_mesh));
        w.AddComponent(id, new Health(_maxHealth));
        w.AddComponent(id, new Inventory(_slotCount));
    }
}
```

Caller — a level loader that populates a group:

```csharp
foreach (var placed in level.Objects)
{
    var def = _definitions.Get(placed.ObjectId);                      // cached per kind
    var id  = world.CreateEntity(levelGroup, def);
    world.AddComponent(id, new Transform(placed.Position, placed.Rotation));  // per-placement
}
```

**The division:** the definition supplies what's true of the *kind*; the call site supplies what's
true of this *placement*. Every crate shares a mesh and an inventory size; only this crate is at (14, 9).

### The prefab question (D015)

A data-driven prefab is just one implementation:

```csharp
sealed class ComponentListDefinition(IReadOnlyList<(ComponentTypeId Type, byte[] Data)> parts)
    : IEntityDefinition
{
    public void Instantiate(World w, EntityId id)
    {
        // loop, deserialize via the registered IComponentSerializer<T>
    }
}
```

The serializer hook already exists on `RegisterComponent`. So the interface only earns itself if
some kind's construction needs *code* rather than data.

Checking §4's illustration table: `Health`, `Inventory`, `Faction` are plain data. `ScriptBinding`
looks like it needs code, but §10 says the host observes changes rather than being called — so the
scripting host watches the change feed for `Added` and starts the script itself, with no definition
involvement.

**If that holds for every kind, collapse `IEntityDefinition` to a concrete `EntityPrefab`.**
Nothing implements the interface, so the choice is free until games depend on it. A game
typically needs definitions resolved through the resource system from its data (catalog entries),
with per-instance overrides such as a material, a colour preset or an outfit. Either shape works
if both hold.

### What it is not

- **Not the reload path.** `SetLoaded` restores from a group's save record — mutated state. A character
  played for ten hours cannot be reconstructed from its definition.
- **Not a prefab tree.** No nesting or inheritance in the contract.

### Definition authority (D016)

`Instantiate` receives the whole `World`, not the `Entity` façade, so an implementation can create
*additional* entities — presumably how slot children work (§5 attachment). That grants more
authority than "decides which components an entity is born with" implies. If definitions should
be confined to single-entity composition, `Entity` is the tighter parameter. A game whose
definitions create attached children (slotted parts, accessories) needs `World` or an
equivalent.

---

## 5. Camera and views (D024, D026, D027, D087)

### The camera is a logic-side system

It updates every frame, on the game side, like `LateUpdate` cameras in Unity or a camera manager in
Unreal (spec §9). It moves *in the world*: constrained by terrain, walls, play-area bounds and the
active mode, and able to follow an entity. It is not a client-side controller feeding the renderer an
arbitrary position.

- Camera *behaviour* is game code, a system that runs after whatever it follows.
- The engine provides input and the path that publishes the camera to the renderer.
- The camera travels to the renderer as **batch-level** data on `SceneDeltaBatch`, not as a
  per-entity `SceneDelta`: a camera is not a drawable.
- While the game is paused, a camera that should still move uses the unscaled delta (spec §1).

### What lives where

- **`CameraData`** (view and projection matrices, frustum, near/far) lives in `Kiln.Render/Views/`,
  as §7's `View(CameraData Camera, RenderTargetHandle Target, ViewKind Kind, ...)` has it. It is
  pure data with no behaviour, derived render-side from the published camera state.
  Its shape is not fixed yet.
- **Camera *intent*** ("follow this entity", "locked to this group") is a game-registered
  component. The camera system reads it.
- **Following an entity** reads the world directly, because the camera system runs on the simulation thread.
- **Render-derived views** such as shadow cascades are the renderer's own job.

### Camera as an entity

The camera lives on a **"Player" entity** carrying a `PlayerController` component and a `Camera`
component, much like Unity or Unreal. The entity has a `Transform`, so hierarchy attachment
(bolting the camera to a vehicle or a head) comes for free.

- **`Camera` is engine-shipped.** It is a facility most games use, and the engine consumes it
  (views read it, extraction publishes it).
- **The controller is game behaviour.** Whether `PlayerController`, or a generic base for one,
  ships with the engine is D026.
- **The rest of the Player entity's shape** is D027: one entity or several, whether it holds
  selection state, and whether the camera attaches to the hierarchy for follow-cam.

`Camera` follows the open component registry (D025): the engine ships component types for the
facilities most games use, and registers them through the same API as game types, with no
privileges. See spec §4.

---

## 6. Time model (D029, D034, D087, D088)

Spec §1 is the full model: a per-frame update with a variable delta, fixed steps for physics, and an
engine time scale that games use to pause. This section keeps two points that are easy to get wrong.

**An in-universe clock is not engine time.** The engine says how many seconds a frame covers. A
calendar, a day length, or "three-times speed" for one part of the simulation is game state that the
game advances from that delta. Pausing the engine stops such a clock only because its delta is 0.

**Window state is game input (D034).** When the window is minimised or loses focus, the loop keeps
running and the game gets a lifecycle intent. Whether that pauses the game is the game's choice.

**`StepTime`, not `SimTime`** (D029). "Sim time" reads as an in-universe clock.

---

## 7. Input and the player (D017, D018, D030, D038)

Spec §9 is the full input model. This section keeps the reasoning behind it and the player model.

### What reaches the simulation

Two things: the **input frame** (raw device state, which the camera, tools and UI read), and the
**intent buffer** (non-device requests such as "place object X at (14, 9)" or "move the selected
units to Y"). Keeping them apart means a system reading the mouse never has to wonder whether a UI
command is mixed in.

### Four concepts, one job each

1. **Input frame** (sampled on the main thread, one per simulation frame) — held keys, pointer position,
   axes and accumulated edges, read through the `Input` accessor. Immutable once
   published.
2. **Bindings** (optional, data) — game actions → physical inputs. Rebindable, serialized.
   Genuinely engine (Unity, Unreal, Godot all ship it). Systems see `CameraAction.Orbit`, not key
   codes.
3. **Intent buffer** — a per-frame list of game-defined intent structs for everything that is not
   device input. The engine owns the transport and the delivery guarantee. The game owns the
   payload types, because "place object" is not an engine concept.
4. **Host control** (not input) — suspend (debugger break) and shutdown. It shares no machinery with
   intents; a small control block read at a frame boundary suffices. Window lifecycle (focus,
   minimise, restore) is *not* host control: it is the one engine-defined family of intents.

Consumption is a per-frame overlay ordered by update phases (`Ui` → `Services` → `Simulation`,
D039), plus capture across frames. Spec §9 has the detail.

### Placement

| | Where | Why |
|---|---|---|
| Device sampling, bindings | `Kiln.Runtime/Input/` | platform-facing, main thread |
| Input frame, intent buffer | the logic layer (`Kiln.Logic/Simulation/`) | the sim consumes them, and a headless test must feed them |
| Host control | with the frame loop | governs the loop, not the world |

Input frames and intents live in the logic layer so that a headless test can feed them through the same
path a player's input takes.

### Picking (D030)

Picking uses the render→sim feedback channel (KR-05):

```
click → pick request → render thread rays against RenderScene
      → RenderFeedback { EntityId hit } → simulation
      → game system turns it into a selection or an order
```

It is pixel-exact against what was drawn, at one frame of latency. Terrain raycasts for placement
are separate: they become a game-side query on terrain data, not a renderer call.

**The camera is how the player points, not what the player is.** It supplies the ray; that's the
whole relationship.

### How the player exists in the world

The engine has no player *concept*: it ships the `Camera` component (§5), and a game composes its
player from components. The player is three separable things, and games bind them differently —
an FPS fuses all three onto one entity; an RTS has no avatar at all:

1. **A command source** — intent entering the simulation
2. **Zero or more entities** — a body, a cursor, a set of owned units
3. **A viewpoint** — where the camera is

"Which entity does the player control?" is a game-registered component:

```csharp
world.RegisterComponent<PlayerControlled>();   // avatar games
world.RegisterComponent<PlayerOwned>();        // RTS, management games — owned units
```

The engine ships neither. For an avatar game that store has one entry; for an RTS it
holds every unit the player owns.

Device input is read where it is used, through `Input`. Non-device requests arrive as intents,
and their consumer is an ordinary game system — it needs no special engine support:

```csharp
sealed class PlayerIntentSystem : IUpdateSystem       // game assembly
{
    public void Update(World world, in FrameTime time)
    {
        while (_intents.TryRead(out var intent))
            switch (intent)
            {
                case MoveOrder m:
                    foreach (var unit in _selection.Units)
                        if (world.IsAlive(unit))
                            world.Get<Orders>(unit).Push(new MoveTo(m.Destination));
                    break;
            }
    }
}
```

**An RTS example:** the player is a command source, a `PlayerOwned` tag on the units the player
controls, a selection (simulation-side, since it gates which commands are legal, mirrored to render
as a material change for the highlight), and a "Player" entity with a `PlayerController` and a
`Camera` that is not attached to any unit (§5). Orders go onto each unit's queue, and the unit's AI
carries them out. Whether it acts *this tick* is the game's decision (§6).

---

## 8. Project layout (D001–D006)

### Projects

| Project | Takes over | Owns |
|---|---|---|
| `Kiln.Core` | the shared part of today's `Kiln.Core` | types and logic shared across modules: math, the §1 clock types, id primitives. Nothing subsystem-specific |
| `Kiln.Resources` | `Kiln.Core/Resources` | §3 resource identity, providers, resource types (`AudioResource` included) |
| `Kiln.Logic` | `Kiln.Core/Entities`, `Transforms`, `Simulation` | §4 world and entities, §5 transforms, systems and the step |
| `Kiln.Render` | unchanged | retained render scene, extraction, views, passes, `IRenderDevice` |
| `Kiln.Render.<api>` | unchanged (`OpenGL`, `Vulkan`) | one project per graphics backend |
| `Kiln.Audio` | new | audio facilities, API-neutral |
| `Kiln.Audio.<api>` | new (`OpenAL`) | one project per audio backend. The only place an audio-API symbol appears |
| `Kiln.UI` | new | UI host. The project is created when it has content |
| `Kiln.Host` | `Kiln.Runtime` | window, device creation, backend selection, input capture, threads, channels, frame loop, `IGame` |

The solution becomes **`KilnEngine.slnx`**. Keep the `.slnx` format, not `.sln`.

### Dependency graph

Spec §12 has the graph and what each project may reference.

### Why these names

- **`Kiln.Core` is kept, but shrunk.** `Logic` and `Resources` both need math, time and id
  primitives. Without a shared bottom layer, one of them would have to host math it does not own.
  The "no device, window or imaging dependency; no OS-specific TFM" rule now applies to `Core`,
  `Resources` and `Logic` alike.
- **`Logic` rather than `Simulation` or `World`.** Both alternatives collide with a type of the
  same name (`Simulation`, `World`), and a C# type named like its namespace is a standing nuisance.
  "Logic side" is already the term used for the camera and the simulation thread.
- **`Host` rather than `Runtime`.** The project's centre is `KilnHost` and `IGame`. "Runtime"
  also reads as "the .NET runtime".
- **`Audio` splits like `Render`.** A single `Kiln.Audio` that references OpenAL would be a second
  home for a device API, and the guard's rule 3 would need an exception for it.

### Rules carried over

- **Threading.** Only `Host` creates threads. The other projects run on the thread that calls them,
  and use the host's worker pool (KR-14) through a job interface (spec §2). `Resources` exposes
  synchronous load and decode steps that the pool calls. If audio mixing needs a dedicated thread,
  `Host` owns that thread too.
- **No game-specific concept** in any of the new projects (D081).

### Consequences

- **`Utils/guard-layering.ps1`** hard-codes `Kiln.Core` (rule 4) and `Kiln.Runtime` (rule 3).
  - Rule 3 becomes: device, window and imaging packages may appear only in `Kiln.Host`,
    `Kiln.Render.*` and `Kiln.Audio.*`.
  - Rule 4 becomes: `Kiln.Core`, `Kiln.Resources` and `Kiln.Logic` target no OS-specific
    framework.
  - The file must stay ASCII-only.
- **Namespaces.** Every `Kiln.Core.*` namespace outside the shared types moves to
  `Kiln.Logic.*` or `Kiln.Resources.*`. `Kiln.Runtime.*` becomes `Kiln.Host.*`. The codebase is
  small, so now is the cheapest time.
- **Backend acquisition (D014)** covers audio backends as well as render backends.

### UI placement, decoders, Core contents

- **Where `Kiln.UI` sits (D005).** It needs input and draws through `Render`. It could sit between
  `Host` and `Render`, or beside `Host` with `Host` composing it.
- **Decoders (D006).** Image and mesh decoding needs an imaging library, which the carried-over rule
  forbids below `Host`. The options are decoders in game assemblies, decoders in `Resources`, or a `Kiln.Resources.<format>`
  project per decoder family.
- **What lives in the shrunk `Kiln.Core` (D002).** The principle is "shared across modules, owned by
  none", applied type by type during the move. `EntityId` stays in `Logic` unless `Render` or
  `Audio` needs it without the world, which they don't, since both depend on `Logic`.

---

## 9. Known gaps in the spec

- **Requirements Part I does not specify.** The register marks them *no* or *partly* under
  "In spec": KR-10, KR-18, KR-19, KR-20, KR-22, KR-24.

## 10. Repo issues noted in passing

Cross-referenced to the KR register (`.claude/context/requirements.md`).

- `Kiln.Render.OpenGL.csproj` — missing the layering comment header the other projects carry.
- `Kiln.Core/Simulation/Simulation.cs` — `world` field unused, non-nullable, never assigned
  (CS8618 + CS0169). Lands with KR-01/KR-02.
- `Store<T>.Remove` is `public`, so it bypasses the presence mask and the change feed (KR-09).
