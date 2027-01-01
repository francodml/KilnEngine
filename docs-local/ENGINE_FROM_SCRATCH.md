# Engine — Specification From Zero

`.claude/context/requirements.md` sets the order of Kiln work: the Kiln track and the Kiln
requirements register (`KR-xx`). Design decisions and their status are in
`.claude/context/decisions.md`; this document describes the design only.

This document specifies the engine as if no code existed: subsystems, contracts, invariants. It
contains no reference to the current codebase and no migration steps.

Two facts shape everything below:

- **The engine is general-purpose.** It names no concept from any one game: each such concept is
  an engine extension point plus a game's use of it. The dependency rule in §12 is the
  enforcement. In particular, a group's detail level is a **render-detail axis on an entity
  group**, separate from whether the group's entities are loaded, so that a game can keep an open
  world simulating while it draws distant parts as proxies.
- **The engine is named, and it owns the host.** The engine is `Kiln.*`. The host owns the window,
  the device and the loop, so a game never writes windowing code to start: it implements `IGame`,
  and `Tools` is one line.

---
---

# Part I — The Engine

## 0. What kind of engine this is

**Two layers, one direction of dependency.** The *engine* owns identity, time, threads,
resources, the world model, transforms, extraction, rendering, input, and diagnostics. A *game*
owns its data formats, its component types, its systems, its rules, and whatever scripting host
it needs. The engine never references a game; a game references the engine. The test is the
project reference graph, not intent.

The games Kiln is built for bring recurring requirements. Each one is expressed as something any
game can use:

| Game requirement | Engine provides (generic) | Game supplies |
|---|---|---|
| A large authored static world with relatively few moving things | `Static` flag on transforms; extraction driven by a dirty set, so cost tracks changes, not world size | which entities are static |
| Regions of the world drawn at reduced detail, in an open world where everything keeps simulating | `EntityGroup` — the unit of membership, save, and (optionally) streaming — with a separate **render detail** axis and a proxy slot | what a group stands for, its proxy, and the camera policy that flips detail |
| Per-placed-object material variation | two-tier materials: template + instance state, hashed into one handle; a texture-composer extension point | the composition recipe itself |
| Gameplay written in a scripting language | an `Entity` façade, typed change feeds, an intent buffer, and the service-plus-driver-system shape for hosts (§10) | the scripting host, its bindings, its scheduler, and the guest's own clock |

**What the world model fixes.** Object/component engines commonly address objects through a
pointer-to-handle map, fix the set of component kinds, allocate each component on its own, and
let every subsystem keep coherent through a message queue of its own. This specification keeps
the object/component shape and fixes those four things:

| Common design | This engine |
|---|---|
| pointer→handle hash map, no stale-handle check | `EntityId(Index, Generation)`: O(1) lookup, stale ids fail deterministically |
| closed enum of component kinds | open registry; the engine ships the components most games need, the game registers the rest on equal terms |
| components as individual heap allocations | dense per-type stores; the object is a façade, not an owner of memory |
| each subsystem invents its own message queue to stay coherent | one typed change feed per store; systems subscribe |

### Vocabulary

Four kinds of part, plus the data that flows between them. Every part of an engine or a game is
exactly one of these.

| Term | Owned by | Lifetime | Runs on | What it is | Examples |
|---|---|---|---|---|---|
| **Module** | the engine | the process | its own schedule: main thread, render thread, sim thread, or its own workers | A capability area of the engine, whatever assembly it is packaged in. It exposes APIs and **extension points**, and it never knows a game exists. | Runtime (host, window, loop), Input, Resources, World (entities, components, change feeds), Transform, Rendering, Sound, Diagnostics; later Networking |
| **Extension** | the game | registered in `IGame.Configure*` | inside the module it extends | Game code plugged into a module's extension point. The module calls it on the module's terms. | a game's archive resource provider and its decoders (Resources), component types (World), render passes and materials (Rendering, KR-18), the texture composer, input bindings |
| **Service** | the game | `OnStart` to `OnShutdown`, across content loads | the sim thread, or workers it owns | A long-lived game-owned object outside the entity model. The engine never calls it. It advances only when its driver system runs it. It may use modules; modules never know it exists. | a scripting host (§10), a multiplayer session shimmed over sockets, a mod loader |
| **System** | the game (Kiln may ship generic ones) | registered in `ConfigureSystems` | the sim thread, inside the frame: per update by phase (`Ui`, `Services`, `Simulation`), or per fixed step (§1) | A frame participant, called with the time it covers. It may iterate component stores, read `Input`, consume intents, or drive a service. "System" does not imply "touches components". | routing, locomotion, animation, a player controller, `ScriptHostSystem` (the script host's driver) |

The data that flows between them:

- **Components** live in World's stores.
- **Input frames** carry raw device state into each update, read through `Input` (§9).
- **Intents** carry non-device requests (UI commands, tools, window lifecycle) into the update (§9).
- **Change feeds** come out of stores to the systems that subscribe.
- **Definitions** are what entities are created from.

Rules that follow:

- A module never references an extension, service or system by type. It only calls extensions
  through its own extension-point interfaces.
- The engine schedules systems. Modules reach the frame only through seams: input frames and
  intents in, change feeds and extraction out.
- A service advances only inside its driver system's call. Anything that must happen between
  frames belongs to a module.
- A capability can start as a service and later become a module. Networking is the model case.
  A game can shim multiplayer as a service today. If Kiln later ships a Networking module, the
  game's session logic stays a service or a system built on top of it.

---

## 1. Time and the frame

The simulation thread (the logic thread) runs one **frame** at a time, in the shape Unity, Unreal
and Godot use. A frame has three parts:

1. **Fixed steps**: zero or more, each covering exactly `FixedStep` seconds. Physics runs here, and
   so does anything else that needs a constant step.
2. **One update**: gameplay, camera, UI and animation, with the time the frame covers.
3. **Publish**: transform propagation (§5), extraction (§6), and the hand-off to the renderer.

```csharp
readonly record struct FrameTime(
    long  Frame,
    float DeltaSeconds,           // scaled; 0 while paused
    float UnscaledDeltaSeconds,   // ignores the time scale
    float FixedAlpha);            // how far the frame is between two fixed steps, 0..1
readonly record struct StepTime(long Tick, float DeltaSeconds);   // DeltaSeconds is always FixedStep

interface IUpdateSystem      { void Update(World world, in FrameTime time); }
interface IFixedUpdateSystem { void FixedUpdate(World world, in StepTime time); }
```

A system implements either interface, or both.

```
// simulation thread, once per frame
real  = min(now - last, MaxDelta);              // MaxDelta = catch-up cap * FixedStep
delta = min(real * timeScale, MaxDelta);        // 0 while paused
accumulator += delta;
while (accumulator >= FixedStep) { FixedUpdate(); accumulator -= FixedStep; }
Update(delta, real, accumulator / FixedStep);
Propagate(); Extract(); Publish();
```

**Which one to use.** Gameplay goes in the update unless it needs a constant step. Code in the
update multiplies rates by `DeltaSeconds`, so that behaviour does not depend on the frame rate.

**Long frames are clamped.** After a stall (a hitch, a breakpoint, a long load), the frame covers at
most `MaxDelta`, and the rest of the real time is dropped. That bounds both the number of fixed
steps in a frame and the delta gameplay sees. The game sets the catch-up cap in its manifest, and an
engine default applies when it does not.

**Time scale and pause are engine features.** A game sets the time scale: 1 is normal, 0.5 is slow
motion, 0 is paused.

- While paused, no fixed step runs. Updates still run, with `DeltaSeconds` at 0.
- Anything that must keep moving while the game is paused (menus, a free camera, build tools) uses
  `UnscaledDeltaSeconds`.
- Suspending the loop for a debugger, and shutdown, are separate host controls. They stop every
  system.

**An in-universe clock is still the game's.** "Tuesday, 3:42 PM" is game state. The engine's delta
says how much time passed, and the game decides what that means for its calendar. A game may also
keep speed settings of its own that affect only part of its simulation.

**Window state is a notification.** When the window is minimised or loses focus, the loop keeps
running and the game receives a lifecycle intent (§9). The game decides whether to pause. While
nothing is visible, the host may skip presenting and limit the frame rate.

**Headless runs choose their own delta.** By default each frame covers exactly `FixedStep`, so it
runs one fixed step and one update.

**Invariants**

- Every update system runs once per frame, including while paused. Every fixed-step system runs
  once per fixed step.
- The fixed step is a constant of the build.
- Game code takes time from what it is passed. It does not read the wall clock.

---

## 2. Threads and ownership

Three threads with exclusive ownership of their own state, plus a worker pool.

| Thread | Owns | Talks to |
|---|---|---|
| **Main** | window, device sampling, wall clock, composition root | sim via input frames, the intent buffer and host control; render via present |
| **Simulation** | world, entity stores, transform propagation, game systems | render via delta batches; workers, by forking jobs |
| **Render** | `RenderManager`: render scene, frame draw lists, render commands, VRAM resources, backend | sim via feedback packets |
| **Workers** | nothing persistent | resource decode results into the upload queue; jobs forked by the simulation |

**The simulation may use the workers to finish a frame sooner.** One thread owns the world, and it
can split work across the pool: a parallel loop inside a system, or propagation and extraction.

- Jobs may read the world, and may write component data that no other job touches.
- Creating or destroying entities, adding or removing components, and `Touch` happen on the owning
  thread, after the jobs have joined.
- All jobs join before the frame publishes.
- Splitting has a cost, so small loops stay serial. Measure before parallelising.

The pool belongs to the host. Library code reaches it through a job interface and never creates a
thread, so a headless run or a test can use an implementation that runs jobs inline.

**The renderer paces the simulation.** One simulation frame produces one delta batch, and one batch
produces one rendered frame. The simulation can be building frame N+1 while the renderer draws
frame N. When it gets further ahead, the bounded channel makes it wait. The render thread keeps
applying batches while the window is hidden, so the simulation never blocks on it.

**Three things cross a boundary**, all immutable once published:

```csharp
// Main → Simulation. Per frame: one InputFrame (raw device snapshot, §9) plus the intent buffer
// (game-defined payloads, §9).
Channel.CreateUnbounded<FrameInput>();    // FrameInput = (InputFrame Frame, Intent[] Intents)

// Simulation → Render. Incremental state. A dropped delta permanently desynchronises the mirror.
Channel.CreateBounded<SceneDeltaBatch>(new BoundedChannelOptions(1) {
    FullMode = BoundedChannelFullMode.Wait          // back-pressure
});

// Render → Simulation. Snapshots: picking hits, visibility answers, completed offscreen renders.
Channel.CreateBounded<RenderFeedback>(new BoundedChannelOptions(1) {
    FullMode = BoundedChannelFullMode.DropOldest    // a dropped one costs a frame of latency
});
```

The payload from simulation to render is a batch of **deltas**. It is never a "scene
description": it does not describe the scene, it describes what changed since the last batch.

Host control (suspend, shutdown) is not a message in the intent buffer. It is a small control block
the simulation thread reads at a frame boundary.

**Invariants**

- No shared mutable state between the three threads, and no locks on the frame path.
- A handle may be *held* by any thread; it may be *dereferenced* only by its owner.
- Pooled buffers are returned by the consumer, never the producer.

---

## 3. Resources

The resource system answers one question: *given an identity, give me something the GPU or the
simulation can use, without blocking.*

### Identity is opaque

```csharp
readonly record struct ResourceId(ulong Hi, ulong Lo);     // 128-bit, opaque to the engine

interface IResourceProvider {
    bool   TryLocate(ResourceId id, out ResourceLocation where);   // where, never what
    Stream Open(in ResourceLocation where);
    IReadOnlyList<ResourceId> Dependencies(ResourceId id);
}
```

The engine never interprets the bits of a `ResourceId`. A game's provider decides what an id
means, how to locate it, what precedence applies between archives, and what its resolution rules
are. (A provider might pack a multi-part key into the id, propagate context between related
ids, fall back to a default group, or apply patch-over-base archive precedence — all inside the
provider.)

A provider's location index may be expensive to build and should persist to disk, validated per
archive, so a mismatch rescans one archive rather than all of them. That is the provider's
concern; the engine only requires that `TryLocate` is non-blocking once warm.

### Handles and residency

Handles are minted at load-request time, not scene-build time, and are **content-keyed** so
deduplication is a property of the API rather than a later optimisation.

```csharp
readonly record struct MeshHandle    (uint Value);   // index:24 | generation:8
readonly record struct MaterialHandle(uint Value);
readonly record struct TextureHandle (uint Value);

interface IResourceSystem {
    // any thread — non-blocking, returns an immediately usable handle
    MeshHandle     Mesh    (ResourceId id);
    TextureHandle  Texture (ResourceId id);
    MaterialHandle Material(in MaterialDescription description);
    MeshHandle     TransientMesh(MeshData data);        // procedural, UI, debug
    TextureHandle  ComposedTexture(in TextureRecipe r); // see §8

    // render thread only (the VRAM resource manager, §8)
    void DrainUploads(TimeSpan budget);   // records upload commands within the budget
    bool IsResident(MeshHandle handle);
    void Release(MeshHandle handle);      // generation bumps now; GPU object destroyed later (§8)
}
```

The generation field makes use-after-release detectable. Without it, a recycled slot silently
renders the wrong asset — a failure with no error and no stack.

### Streaming

Decode happens on worker threads through registered decoders (`IResourceDecoder<T>` — the game
registers one per format it owns). Upload happens on the render thread from a queue drained under
a **time budget** at frame start. A frame is never allowed to stall on residency: a draw node
referencing a non-resident handle is skipped or substituted with a fallback for that frame, and
the frame still presents.

**Invariants**

- Requesting the same id twice returns the same handle and enqueues one decode.
- The resource system has no knowledge of scenes, entities, or gameplay.
- Nothing on the frame path performs file I/O.
- The engine contains no decoder for any game's format.

---

## 4. World: entities and components

The world is the simulation's authoritative model. It is not a rendering structure and it does
not know a renderer exists.

```csharp
readonly record struct EntityId(uint Index, uint Generation);
readonly record struct ComponentTypeId(ushort Value);

sealed class World {
    EntityId Create(EntityGroup group);
    void     Destroy(EntityId id);                            // bumps generation
    bool     IsAlive(EntityId id);

    ComponentTypeId Register<T>(IComponentSerializer<T>? io = null) where T : struct;
    Store<T>        Store<T>() where T : struct;              // dense; Add / Remove / Ref / Has
    IChangeFeed     Changes { get; }                          // typed Added / Removed / Changed per store
}

// A façade. Holds no data. Random-access ergonomics over dense storage.
readonly struct Entity(World w, EntityId id) {
    ref T Get<T>() where T : struct => ref w.Store<T>().Ref(id);
    bool  Has<T>() where T : struct => w.Store<T>().Has(id);
}
```

**Storage is dense, per type.** Each `Store<T>` is a sparse-set: a packed `T[]`, an
`EntityId.Index → slot` map, and a `slot → EntityId` back-reference. Iteration is a linear scan
of one array. Single-entity lookup is one indirection. Removal is swap-with-last, so nothing may
hold a slot index across a frame — only an `EntityId`. Mutating a component in place changes no
membership and the world cannot observe it, so a system that wants extraction to notice the write
calls `World.Touch<T>`.

**The registry is open.** The engine ships component types for the facilities most games use,
such as `Transform` (§5), `Renderable` (§6) and `Camera` (§7, §9). That set grows as engine
facilities land; it is not capped. A type belongs in the engine when the engine itself consumes
it (extraction reads `Renderable`, views read `Camera`) or when most games would otherwise each
write the same one. Everything else is registered by the game. Engine-shipped types get no
privileges: they register through the same API, and a game-registered type is a first class
citizen with the same storage, the same change feed, and the same serializer hook. Per-entity presence is a
bitset sized by the registry, so "what does this entity have" is one word per 64 types.

**Entities are created from definitions.**

```csharp
interface IEntityDefinition { void Instantiate(World w, EntityId id); }
```

A definition is resolved through the resource system and decides which components an entity is
born with. Code never hand-assembles a game object.

### Groups

An `EntityGroup` is a **membership and persistence set**: a named set of entities that are saved
together and whose lifecycle is managed together. Every entity belongs to exactly one group from
creation and may be moved between groups. A group is *not* a spatial partition and *not* a
scene-graph node; entities from every group share the same dense stores, so iteration cost is
unaffected. Spatial questions are answered by systems' own indexes, never by groups.

```csharp
enum GroupDetail { Proxy, Full }

sealed class EntityGroup {
    GroupId      Id;
    bool         Loaded;        // simulation axis: are its entities instantiated in the stores?
    GroupDetail  Detail;        // render axis: drawn as its proxy, or as its entities?
    IGroupProxy? Proxy;         // game-supplied stand-in drawn while Detail == Proxy
    IReadOnlyList<EntityId> Entities { get; }
}

void World.Move(EntityId id, GroupId target);
void World.SetLoaded(GroupId g, bool loaded);        // instantiate / serialize-and-destroy
void World.SetDetail(GroupId g, GroupDetail d);      // emits the render deltas, touches no state
```

Two axes, deliberately orthogonal:

- **`Loaded`** is the streaming axis. Unloading a group serializes its entities through their
  registered serializers into the group's save record and destroys them (generations bump, so any
  held id fails deterministically). Loading reverses it. A game whose world fits in memory never
  unloads anything; a game that streams cells does.
- **`Detail`** is purely a render/extraction concern. Flipping a group to `Proxy` emits `Remove`
  deltas for its *detail-bound* renderables (§6) and one `Add` for the proxy; flipping to `Full`
  reverses it. Simulation state is untouched either way. Entities on a `Proxy` group keep
  simulating, routing, and — if their renderable is not detail-bound — drawing.

Both transitions are explicit operations, ordered, and published on the change feed. The engine
never decides *when* to flip either axis; that is the game's policy.

Reduced simulation fidelity for distant entities is likewise a game concern (a fidelity-tier
component that systems consult), not a property of the group: one group can hold one fully
simulated entity and several background ones.

### Illustration: what a game registers

Not part of the engine. Listed to show the boundary.

| Game component | Holds |
|---|---|
| `Health` | current and maximum health |
| `Inventory` | item slots and what occupies each |
| `Faction` | which side an entity belongs to |
| `AiState` | the current behaviour and its blackboard |
| `Animated` | skeleton instance, clip state |
| `Steering` | movement state |
| `Effect`, `Audio` | per-object emitters |
| `ScriptBinding` | which script drives the entity and its saved script state; data only, with no per-step hook. The scripting host owns scheduling |

**Invariants**

- Component storage is dense and iterable; entity lookup is an array index, never a hash of a
  string.
- Destroying an entity bumps its generation so held ids become detectably stale.
- The world never holds GPU handles for its own use — only to pass through to extraction.
- The engine assembly contains no component type a second game would not also want. This decides
  whether a type is generic enough for the engine, and it does not limit how many types the
  engine ships.

---

## 5. Transforms

Transforms are ordinary components, registered by the engine through the same API a game uses
(§4). The hierarchy is a relation between entities, expressed by a component, and resolved by an
engine-shipped system. It is **not** traversed recursively per frame.

```csharp
readonly record struct Transform(Vector3 Position, Quaternion Rotation, Vector3 Scale); // local; never a matrix
readonly record struct Parent(EntityId Entity);       // absent on a root
readonly record struct WorldTransform(Matrix4x4 Value); // derived; written only by propagation
struct Static;                                         // tag: resolved once, excluded from the sweep
```

Store decomposed `Transform`, not a matrix: blending, per-axis editing, and rotate-in-place
placement all need the components separately. Compose to a matrix once, in propagation.

**Propagation is an engine system.** It runs once per frame, after the update and before
extraction. It keeps its own depth-sorted order of the entities that carry a `Transform`, updated
from the change feeds of `Transform` and `Parent`, and makes **one linear sweep** over it:

```csharp
foreach (var e in depthSorted)                     // parents always before children
    if (dirty.Contains(e))
        world[e] = Compose(local[e]) * (hasParent[e] ? world[parent[e]] : Matrix4x4.Identity);
```

Gameplay reads `WorldTransform` for world positions: attachment, routing, picking, and any
placement the game derives from it. Extraction (§6) reads `WorldTransform`, not `Transform`. A
system that moves an entity sees the new world position from the next frame on; one that needs it
sooner composes it from the parent's `WorldTransform` itself.

`Static` marks the majority of most worlds. Static subtrees resolve once at load and are excluded
from the dirty sweep entirely.

**Invariants**

- `WorldTransform` is written only by propagation. Game code never writes it.
- Depth order is maintained when a `Parent` is added, removed or changed, not recomputed per frame.
- Marking an entity dirty marks its subtree dirty; the sweep does not rediscover this.
- A system that moves entities only in fixed steps, such as physics, keeps its own previous and
  current pose. During the update it writes the pose blended by `FixedAlpha` to `Transform`, so
  motion stays smooth at any frame rate.
- The hierarchy is shallow by construction; a game that needs deep skeletons keeps bones in an
  `Animated` component, not in the hierarchy.

---

## 6. Extraction: the render scene

The renderer keeps its **own** retained model of what is drawable. The simulation does not hand
it the world; it hands it changes.

An entity is drawable because it has a `Renderable`, not because its definition names a model.
Adding the component is the explicit act of registering with the render scene; removing it
deregisters.

```csharp
[Flags] enum RenderFlags : byte {
    None = 0, CastsShadow = 1, ReceivesShadow = 2,
    GroupDetailBound = 4        // hidden by the group's proxy while GroupDetail == Proxy
}

// The World component an entity carries to be drawn (logic thread). Extraction mirrors it
// into a RenderProxy; it is not a render-thread type.
readonly record struct Renderable(
    MeshHandle Mesh, MaterialSet Materials,     // one MaterialHandle per mesh material slot (§8)
    RenderLayer Layer, RenderFlags Flags);

enum SceneDeltaKind : byte { Add, Remove, SetTransform, SetMaterial, SetVisibility }

readonly record struct SceneDelta(
    SceneDeltaKind Kind,
    EntityId       Entity,
    Matrix4x4      Transform,     // Add | SetTransform
    Renderable     Renderable);   // Add | SetMaterial

sealed class SceneDeltaBatch { long Frame; SceneDelta[] Deltas; int Count; }

sealed class RenderScene                      // owned by RenderManager (§7); persists across frames
{
    Dictionary<EntityId, int> _lookup;
    RenderProxy[]             _proxies;       // dense, iteration-friendly

    void Apply(in SceneDeltaBatch batch);
}                                             // culling into draw lists: §7

struct RenderProxy {
    EntityId       Entity;
    MeshHandle     Mesh;
    MaterialSet    Materials;                 // per slot
    int            SliceCount;                // from the mesh
    Matrix4x4      World;
    BoundingSphere WorldBounds;
    RenderLayer    Layer;
    ProxyFlags     Flags;
    long           LastFrame;                 // culling stamp: nodes already built this frame?
    int            FirstNode;                 // this proxy's first node this frame (§7)
}
```

Extraction runs at the end of the simulation frame: it consumes the change feeds of `WorldTransform`
and `Renderable`, emits one delta per change, publishes the batch. A world at rest emits an
**empty batch**, and the renderer still has everything it needs because it owns the mirror.

**Group detail is applied here.** A renderable flagged `GroupDetailBound` is extracted only while
its group's `Detail` is `Full`. When a group flips to `Proxy`, extraction emits `Remove` for every
bound renderable in the group and `Add` for the group's proxy; flipping back reverses it. The
entities never notice — their components, transforms, and simulation continue. Renderables without
the flag (a character, a vehicle) are extracted regardless of their group's detail and are culled by distance
like anything else.

**The renderer draws what it is given.** Each rendered frame corresponds to one simulation frame
(§2), so a proxy holds one world transform and the renderer does not interpolate. Smoothing
between fixed steps happens on the simulation side (§5).

Bounds are computed at extraction, once, from model-space bounds and the world transform. Culling
needs them render-side every frame; deriving them from geometry per frame would defeat the
arrangement.

**Invariants**

- Delta cost is proportional to changes, never to world size.
- A delta batch is immutable once published and carries its frame number.
- The render scene is never read by the simulation.

---

## 7. Views, draw lists, and ordering

A frame is **one scene, many views**. Shadow cascades, mirrors, portraits, thumbnails and the main
camera are all views over the same render scene, culled independently and drawn from one set of
per-frame lists. Building the scene once and culling it per view is the difference between linear
and multiplicative cost as passes are added.

### The render thread's frame

`RenderManager` is the object the render thread's entry point drives. It owns the `RenderScene`
(§6), the VRAM resource manager (§8), the registered passes and the backend. Each frame it:

1. **Applies** the next scene delta batch to the `RenderScene`, waiting for it if necessary.
2. **Executes resource commands** within the upload budget, and retires releases whose frame has
   completed (§8, deferred release).
3. **Builds the views** from the published camera state (main view) and from renderer-derived
   views (shadow cascades fitted to the main frustum, mirrors, offscreen targets).
4. **Culls** the render scene once per view into the frame's draw lists (below).
5. **Runs the passes** in registered order. Passes read the draw lists and record render commands.
6. **Submits** the command list to the backend and presents.

The pipeline end to end, one type per stage:

```
logic thread                           render thread
Renderable (World component) ─extraction─▶ SceneDelta ─▶ RenderProxy (RenderScene, persistent)
                                                            │ culling, per frame
                                                            ▼
                                                      DrawNode (once per frame) + DrawItem (per view)
                                                            │ passes
                                                            ▼
                                                      RenderCommands ─▶ IRenderBackend
```

### Frame draw lists

```csharp
sealed class FrameDrawLists                  // one per frame in flight; arrays rented from a pool
{
    long        FrameIndex;
    LightData[] Lights;  int LightCount;     // frame-level, shared by every view
    DrawNode[]  Nodes;   int NodeCount;      // each visible proxy-slice once, view-independent
    DrawItem[]  Items;   int ItemCount;      // every view's items, one contiguous stretch per view
    DrawList[]  Lists;   int ListCount;      // one per view
}

struct DrawList {
    ViewInfo View;
    int      Start, Count;                   // this view's stretch of Items
}

readonly record struct ViewInfo(
    Matrix4x4          ViewMatrix,
    Matrix4x4          Projection,           // perspective, or orthographic for shadow cascades
    RenderTargetHandle Target,               // default = backbuffer
    Viewport           Viewport,             // x, y, width, height in pixels; default = whole target
    ViewKind           Kind);                // Main | ShadowCascade | Offscreen

struct DrawNode {                            // what is drawn: identical in every view
    MeshHandle     Mesh;
    int            SliceIndex;               // which submesh (§8 MeshSlice)
    MaterialHandle Material;                 // the slice's material
    Matrix4x4      World;                    // world-space transform
}

struct DrawItem {                            // what one view draws, in order
    ulong SortKey;                           // per view: depth is measured from this view's camera
    int   NodeIndex;                         // into FrameDrawLists.Nodes
}
```

- **Nodes are stored once.** A proxy gets its nodes, one per mesh slice, the first time any view
  keeps it in a frame. Later views that also keep it
  only append items pointing at the same nodes. An object seen by the main view and two shadow
  cascades costs one set of nodes and three sets of 16-byte items.
- **The sort key belongs to the item, not the node.** Its depth field is the distance from the
  view's own camera, so the same node sorts differently in each view.
- **A view is a contiguous stretch of `Items`.** No view owns an array. A pass reads
  `Items.AsSpan(list.Start, list.Count)` and reaches each node through `NodeIndex`. Items are
  sorted by material, then mesh, so neighbouring items mostly point at the same or nearby nodes.
- **A pass may draw a node differently per view.** A shadow pass ignores the node's material and
  uses a depth-only program. That is why the node holds only view-independent data.
- **The viewport** is the rectangle of the target a view draws into. It defaults to the whole
  target. It matters for picture-in-picture, split views, shadow atlases, and previews drawn into
  part of a UI texture.

### Culling

```csharp
frameStamp++;
foreach (ref var list in frame.Lists) {
    list.Start = frame.ItemCount;
    foreach (ref var proxy in renderScene.Proxies) {
        if (!list.View.Frustum.Intersects(proxy.WorldBounds)) continue;

        if (proxy.LastFrame != frameStamp) {                 // first view to keep it this frame
            proxy.LastFrame = frameStamp;
            proxy.FirstNode = frame.NodeCount;
            for (int s = 0; s < proxy.SliceCount; s++)
                frame.Nodes[frame.NodeCount++] = new DrawNode(proxy.Mesh, s, proxy.Materials[s], proxy.World);
        }
        for (int s = 0; s < proxy.SliceCount; s++)
            frame.Items[frame.ItemCount++] =
                new DrawItem(SortKey(list.View, proxy, s), proxy.FirstNode + s);
    }
    list.Count = frame.ItemCount - list.Start;
    Array.Sort(frame.Items, list.Start, list.Count, BySortKey);   // sorts 16-byte items
}
```

The node and item arrays are rented from a pool, one pair per frame in flight. They grow to the
high-water mark and are reused, so steady-state frames allocate nothing. The render thread can
build frame N+1 while frame N's arrays are still in use. A frame's arrays return to the pool when
that frame completes, on the same signal as deferred release (§8). Parallel culling (count per
view, reserve ranges, fill in parallel) and shared culling between overlapping cascades fit this
layout later without changing it.

**Where a view's camera comes from.** The render thread does not decide where a camera is. Camera
state lives in engine `Camera` components on the logic thread, moved by the game's controller
(§9). It is published with each delta batch as batch-level data, not as a per-entity `SceneDelta`.
Views derived from it render-side, such as shadow cascades fitted to the main frustum, are the
renderer's job.

### Sort keys

```
[ layer:4 ][ depth:24 ][ material:20 ][ mesh:16 ]
   63-60      59-36        35-16         15-0
```

- **Opaque**: depth front-to-back, so early-Z rejects overdraw.
- **Transparent**: depth bit-inverted, yielding back-to-front from the same sort.
- **UI**: the depth field carries explicit draw order instead.

Within a depth bucket, sorting by material before mesh minimises state changes. Instanced
drawing applies to adjacent items with the same mesh, slice and material. The instancing design
itself is D042.

**Invariants**

- The renderer never dereferences a handle it has not confirmed resident.
- Each visible proxy-slice has exactly one node per frame, however many views keep it.
- A view's items are a contiguous stretch of the frame's item array; no view owns an array.
- Sorting is stable with respect to submission order within an identical key.
- Steady-state frames allocate nothing for draw lists.

---


## 8. Render backend

### The mesh / material split

Geometry and appearance are separate resources with separate handle spaces. A model is geometry
plus a list of slices; each slice names a material slot. Nothing about appearance is stored in
geometry.

```csharp
sealed class MeshData {
    Vector3[] Positions; Vector3[] Normals; Vector2[] Uvs; uint[] Indices;
    MeshSlice[] Slices;
    BoundingBox Bounds;
}
readonly record struct MeshSlice(int IndexStart, int IndexCount, int MaterialSlot);
```

### Material templates and instances

```csharp
// Template: what the artist authored. Shared by every instance of the model.
readonly record struct MaterialTemplate(
    uint ShaderId, TextureSlots Textures, MaterialParams Defaults, RasterState Raster);

// Instance: template + this object's own state. Value type; hashes on ids and numbers only.
readonly record struct MaterialDescription(
    MaterialTemplate Template,
    TextureSlots     TextureOverrides,   // per-slot TextureHandle, incl. composed textures
    MaterialParams   Overrides);         // tint, opacity, any per-instance scalar
```

Everything that varies per instance — including tint and opacity — lives in the description so
it hashes into the handle. Instances that compose to identical state collapse to one
`MaterialHandle`, one set of uniform binds, and one sort bucket, automatically. A per-instance
value that bypasses the description breaks that property and the sort key with it.

### Texture composition is an extension point

```csharp
readonly record struct TextureRecipe(ResourceId Composer, ReadOnlyMemory<byte> Parameters);
interface ITextureComposer { TextureHandle Compose(in TextureRecipe recipe, IResourceSystem rs); }
```

A game registers composers. The engine addresses the result by the content hash of the recipe, so
recomposition is skipped when state is unchanged, and it accepts either a CPU path (bytes,
cacheable to disk) or a GPU path (render target). A pattern-and-colour compositor is one such
composer; the engine has no notion of "pattern".

### Passes, render commands and the backend

A pass consumes one `DrawList` (its `ViewInfo` and its stretch of items) and records render
commands. The minimum set: depth prepass, shadow cascades, opaque, transparent, UI. Passes are
ordered data, registered, not a hardcoded call sequence.

**Render commands** are the engine's single vocabulary for everything the GPU does. A command names
the operation (`UploadVertices`, `CreateTexture`, `CreateProgram`, `SetRenderTarget`,
`SetViewport`, `BindMaterial`, `DrawIndexed`, `ReleaseBuffer`, …), never the API.

- **Only the render thread records commands.** The logic thread never emits them, directly or
  through any API it calls. An immediate-mode or debug API used during a step writes into frame
  data, and the render thread turns that data into commands.
- **All VRAM management is commands too:** creating and destroying programs, buffers and
  textures, uploading mesh and texture data, and releasing them. A backend never sees a resource
  operation that did not come through the command list.
- **Order within a frame:** resource commands (uploads, creations) run first, under the upload
  budget (§3), then the passes' commands. A backend never sees an upload in the middle of a pass.

**`IRenderBackend`** executes a command list against one API: OpenGL, Vulkan, or another. Each
backend lives in its own `Kiln.Render.<api>` project, which is the only place that API's calls
appear. A second backend is one more implementation of `IRenderBackend`, not a rewrite.

- **Presenting is a command.** A frame's list ends with `Present`; nothing outside the command
  list swaps buffers or touches the swap chain.
- **Only the backend knows its API context.** It declares the window context it needs (API,
  default and minimum version), the host creates the window to match, constructs the backend
  with that window, and hands it to `RenderManager`, which owns it on the render thread. The
  backend takes its context there (`GL.GetApi(window)` for OpenGL). The host holds no reference
  to the backend and never calls it.
- **`RenderManager`** (in `Kiln.Render`) builds each frame's command list and passes it to the
  backend. It names no API.

**The VRAM resource manager** (render thread) maps each content-keyed handle (§3) to the backend's
GPU object. It tracks residency, schedules uploads within the budget, and owns deferred release.
Code outside the render thread only ever holds handles, never GPU objects.

### Deferred release

The GPU runs behind the CPU. When a resource is released, frames already submitted may still read
it, so its GPU object cannot be destroyed immediately.

```csharp
// render thread, VRAM resource manager
long frameIndex;                           // frame being built
long completedFrame;                       // highest frame the backend reports finished

void Release(MeshHandle h) {
    slots.BumpGeneration(h);               // immediate: the handle is stale everywhere from now on
    pending.Enqueue((retireAfter: frameIndex, gpuObject: slots.Detach(h)));
}

void RetireCompleted() {                   // step 2 of every frame (§7)
    completedFrame = backend.CompletedFrame();     // one fence or sync object per frame in flight
    while (pending.TryPeek(out var p) && p.retireAfter <= completedFrame)
        commands.Destroy(pending.Dequeue().gpuObject);
}
```

- **The handle dies immediately; the GPU object dies late.** Release bumps the handle's
  generation, so any later use fails deterministically. The GPU object is queued with the index
  of the last frame that could reference it.
- **Destruction waits for the frame to complete.** Each submitted frame carries a completion
  signal: a fence in Vulkan, a sync object in OpenGL. The manager destroys queued objects only
  once their frame has completed.
- **A slot is reused only after destruction,** never while a frame in flight could still read it.
- **The same signal returns pooled frame data.** A frame's draw-list arrays and transient upload
  buffers go back to their pools when that frame completes.
- **The number of frames in flight is a backend property,** typically 2–3. Nothing outside the
  backend and the VRAM manager depends on it.

**Invariants**

- Shader source lives in files, not string literals.
- Raster state is data on the material, not ambient device state that leaks between draws.
- The backend knows meshes, materials, and views; it knows nothing about any game's objects.
- Any object wrapping a device resource is constructed after device creation, never in a field
  initialiser.
- Only the render thread records render commands.
- No GPU object is destroyed while a frame that may reference it is in flight.

---


## 9. Input

Devices are sampled on the main thread. What reaches the logic thread is one immutable
**input frame** per simulation frame: a raw snapshot of device state, read by game code through a
static `Input` accessor that is live only inside a frame. Game code never touches a device, and never
reads input outside a frame.

### The input frame

```csharp
sealed class InputFrame {                     // immutable once published
    long        Frame;                        // the simulation frame it belongs to
    KeyState    Keys;                         // held keys + edges (pressed / released this frame)
    MouseState  Mouse;                        // buttons + edges, position (window px), delta, wheel
    GamepadState[] Pads;                      // buttons + edges, axes
    string      Text;                         // text input / IME commits this frame
    InputMask   PreConsumed;                  // set by main-thread consumers (see Consumption)
}
```

- **Edges accumulate on the main thread** until the next simulation frame takes them:
  - a press and release between two frames still produces one `Pressed` and one `Released`;
  - an edge is delivered to exactly one update, never two;
  - levels (held state, position) are current as of the hand-off;
  - deltas and wheel accumulate.
- **Fixed steps see levels only.** A frame may run no fixed step, or several, so an edge read there
  could be missed or seen twice. During a fixed step, held keys, axes and the cursor position are
  readable, while edges, deltas, wheel, text and intents read as empty. A press that starts a
  fixed-step action (a jump) is read in the update and stored for the next fixed step.
- **Tests supply their own frames.** A headless run is given synthetic input frames through the same
  path a player's input takes.

### The `Input` accessor

```csharp
if (Input.Mouse.Pressed(MouseButton.Left)) { ... }   // edge, this frame
if (Input.Keyboard.Down(Key.W)) { ... }               // level
Vector2 delta = Input.Mouse.Delta;                    // accumulated since the last frame
Vector2 cursor = Input.Mouse.Position;                // window pixels
```

`Input` is the single read path for everything that reaches a frame from outside the simulation:
the device state above, and the frame's intents (§2) through `Input.Intents`. Window lifecycle
changes (focus lost or gained, minimised, restored) arrive as engine-defined intents among the
game's own.

```csharp
foreach (var intent in Input.Intents)                 // this frame's intents, in posted order
    if (intent is WindowLifecycleIntent { Change: WindowLifecycleChange.Minimized }) { ... }
```

`Input` and the frame context live in the logic layer (`Kiln.Logic`), so engine systems read them
as game systems do. Sampling devices into a frame stays in the host.

`Input` is an **ambient façade**, not static state:
- The engine opens a frame context, sets the input and intents, runs the frame, then clears it.
- Inside a frame, `Input.*` answers from any system, any service its driver calls, and any helper.
- Outside a frame (main thread, render thread, a stray task), `Input.*` throws in debug builds and
  returns an empty frame in release.
- It holds nothing between frames.

### Bindings (optional)

Bindings are an optional layer over the frame. They map game-defined actions to physical inputs.

```csharp
Input.Binds.Register<CameraAction>(defaults: new() {
    [CameraAction.Orbit]  = [MouseButton.Middle],
    [CameraAction.ZoomIn] = [Key.PageUp, GamepadButton.RightShoulder] });

if (Input.Binds.Down(CameraAction.Orbit)) { ... }
float zoom = Input.Binds.Axis(CameraAction.Zoom);
```

- A query returns **action state** (down, pressed, released, axis value), never the bound key.
- One action may have several bindings.
- Rebinding is data. The game decides where user bindings are stored, and the bindings layer
  applies them.
- Lookup runs on the simulation thread against the input frame.

Bindings are an extension (§0 vocabulary): the game registers its action sets, and the input
module evaluates them.

### Update phases and processing order

Update systems register into **phases**, which run in a fixed order. Registration order applies within a
phase (§10, §12):

| Phase | Runs | Typical occupants |
|---|---|---|
| `Ui` | first | UI hit-testing and focus; anything that must see input before the world does |
| `Services` | second | driver systems of services (§10) |
| `Simulation` | third | entity systems: player controller, routing, animation, … |

The engine guarantees the phase order, so a game cannot put a world system ahead of its UI by
registration accident. Fixed-step systems run in registration order.

Input therefore flows: **main-thread consumers → `Ui` → `Services` →
`Simulation`**.

### Consumption

Two mechanisms, with different lifetimes:

- **Consume (this frame only).** A consumer marks input as used, and every later reader in the same
  frame sees it as not happening.

  ```csharp
  if (hud.HitTest(Input.Mouse.Position) && Input.Mouse.Pressed(MouseButton.Left)) {
      hud.Click();
      Input.Mouse.Consume(MouseButton.Left);    // later phases read Pressed == false
  }
  ```

  Consumption can target a mouse button, the whole mouse, a key, the keyboard, or a bound action
  (`Input.Binds.Consume(action)` consumes whatever is bound to it). It is an overlay owned by
  the frame context. It is reset every frame, and it never touches the input frame itself.
- **Capture (across frames).** An owner takes a device or button until release, for example to drag
  a slider or carry an item out of an inventory panel.

  ```csharp
  Input.Mouse.Capture(MouseButton.Left, owner: hud);
  ```

  While captured, the button's state, edges and the mouse delta read as consumed for everyone
  except the owner, in every frame. Capture is released automatically on button-up, or explicitly.
  It is the only consumption state that carries from one frame to the next, and it lives in the
  input module.

- **Main-thread consumers.** Engine overlays that live outside the simulation frame (the diagnostics overlay,
  §11) decide while the input frame is being built. If an overlay wants the mouse, it sets the
  `PreConsumed` mask, and the simulation sees that input as consumed from the start.
- **`Input.Raw`** reads the frame and ignores consumption and capture. It is for tools and
  debugging, not gameplay.

### Intents

Intents (§2) remain the channel for everything that is **not** device input: UI commands
(a pie-menu selection), tool requests, network or script requests, and the engine's
window-lifecycle intents. The payloads are game-defined, because "place object" is not an engine
concept.

**Lifecycle intents.** The one engine-defined set is window lifecycle (focus lost or gained,
minimised, restored), which the host enqueues into the buffer. A game that
ignores them keeps running. They follow the same rule as
engine-shipped components: the engine ships what every windowed game needs, and gives it no
privileges.

**The camera is a logic-side system that runs every update.** It reads `Input` (usually through
bindings) like any other system, and it moves *in the world*. It is constrained by terrain, walls,
play-area bounds and the active mode, and it can follow an entity, so it needs the world, which only
the logic thread may read (§2). Because the update runs once per rendered frame, camera motion is as
smooth as the frame rate. A camera that follows something runs after the system that moves it. Its
state is published to the renderer (§7).

A camera that must keep moving while the game is paused uses the unscaled delta (§1).

The split follows the usual engine pattern. The engine ships the `Camera` component (projection,
near/far, target view) and the path that publishes it to the renderer. The game supplies the
behaviour that moves the camera: a controller component and system on a player entity, typically
a "Player" entity carrying a `PlayerController` and a `Camera`. The shape of
that entity is D027, and whether any controller type is general enough to ship with the engine is
D026.

---

## 10. Scripting host (a service)

The engine does not run game logic. It exposes what a host needs and defines how a host must
behave.

**Provided by the engine:** the `World`/`Entity` API; typed change feeds; the intent buffer (§9);
a per-frame hook (a system, ordered by phase, then registration); and the
`Input` accessor (§9).

**A host schedules its own guests.** It decides which guest tasks run in a given frame, and it may
keep a clock of its own for them. By default it advances guests by the scaled delta (§1), so the
engine's pause and time scale apply to guest code like any other gameplay.

**Shape: a service plus a driver system.** A host is not itself a system, an extension
or a module (§0, Vocabulary). It is a *service* (see §12): a long-lived object the game owns, outside
the entity model. It holds whatever the guest needs between frames: loaded code, the guest
scheduler and its task state, the guest clock, and the query services
that answer the guest's synchronous calls. A thin system registered by the game drives it once
per update: drain intents, observe change feeds, advance guest time, run guest work, publish
results. The engine schedules only that system. It knows nothing else about the host.

Two consequences follow:

- **The host exists before any content loads, and it survives content loads.** A guest's front
  end (menus, loading flow) may run before any group is loaded. The driver system therefore runs
  every update whether or not content is loaded, and the host decides what to do.
- **Guest calls into the host are synchronous and happen inside the host's update.** They read
  `World` state as it stands at that point in update order. A host's driver in the `Services` phase
  runs after UI and before entity systems, so it sees the previous frame's results from every
  entity system and this frame's UI consumption. That is the recommended position (§9).

**Required of a host** (invariants any game's host must meet):

- Engine systems never call host code directly; they publish changes the host observes.
- Host code runs on the simulation thread inside the frame, or on workers it owns — never on the
  render thread.
- A host that fails to answer a query returns a defined neutral value into its guest, never an
  exception.

---

## 11. Diagnostics

Diagnostics are engine infrastructure, not debugging leftovers.

- **Logging** — `ILogger` from `Microsoft.Extensions.Logging`, through one factory that the host
  configures, with console, rolling file, and in-memory ring sinks. A logger's category is the full
  name of the type that logs.
- **Profiling** — hierarchical scoped timers per thread, double-buffered so the render thread
  reads last frame's tree without locking.
- **Metrics** — named counters and gauges: draw calls, triangles, resident resources, upload queue
  depth, delta batch size, entities per group.
- **Capture** — dump a frame's commands, a resource's decoded bytes, or a render target to disk, for
  debugging.

The overlay presenting these is a render pass like any other and must be excludable from capture
output.

---

## 12. Layering and the composition root

The engine is a set of libraries. A game is another set that references them. An application
references both and wires them.

The engine is called **Kiln**. The name matters only in that it is not the game's: an assembly
called `Kiln.Core` cannot quietly accumulate one game's knowledge the way an assembly named after
a game would.

```
Tools ──▶ Game.* ──▶ Kiln.Host ──▶ Kiln.Extraction ──┬──▶ Kiln.Logic  ──┐
                        │                            ├──▶ Kiln.Render ──┼──▶ Kiln.Resources ──▶ Kiln.Core
                        │                            └──▶ Kiln.Audio  ──┘
                        └──▶ Kiln.UI   (placement is D005)

Kiln.Render.<api> ──▶ Kiln.Render          Kiln.Audio.<api> ──▶ Kiln.Audio
```

`Kiln.Host` also references Logic, Render and Audio directly, and every `Kiln.Render.<api>` and
`Kiln.Audio.<api>` it ships, so it can pick a backend at startup (D014).

| Project | Owns | Must not have |
|---|---|---|
| `Kiln.Core` | types shared across modules: math, clock types, id primitives. Nothing subsystem-specific | any other Kiln reference |
| `Kiln.Resources` | resource identity, providers, resource types (§3) | |
| `Kiln.Logic` | world, entities, stores, change feed (§4); transforms (§5); systems and the frame; input frame, intents and the `Input` accessor (§9) | a reference to `Kiln.Render` |
| `Kiln.Render` | render scene, views, passes, render commands, `RenderManager`, the `IRenderBackend` contract | a graphics-API call; a reference to `Kiln.Logic` |
| `Kiln.Render.<api>` | one graphics backend. The only place a GL, Vulkan or D3D symbol appears | a reference to anything but `Kiln.Render` |
| `Kiln.Audio` | API-neutral audio, fed from the world by extraction | an audio-API call; a reference to `Kiln.Render` |
| `Kiln.Audio.<api>` | one audio backend. The only place an audio-API symbol appears | a reference to anything but `Kiln.Audio` |
| `Kiln.Extraction` | turns world changes into scene deltas (§6), driven by the host | |
| `Kiln.Host` | window, device creation, backend selection, input capture, threads, the worker pool, the frame loop, `IGame` | a graphics- or audio-API call |

- `Kiln.Core`, `Kiln.Resources` and `Kiln.Logic` take no device, window or imaging dependency and
  target no OS-specific framework.
- General-purpose packages, such as logging, are allowed in any project.
- Only `Kiln.Host` creates threads. The libraries below it run on the thread that calls them, and
  use workers only through the job interface (§2).

**The host owns the window; the game never touches a device.** A game does not create a window,
select a backend, write a frame loop, or reference a windowing library. It implements `IGame` and
is handed to the host. Everything a game may legitimately say about presentation — title, initial
size, vsync, whether it wants a device at all — it declares as *data* in its manifest, which the
host reads and acts on.

```csharp
interface IGame {                                   // members in call order
    GameManifest Manifest { get; }                  // name, window title, initial size, vsync
    void ConfigureResources(IResourceRegistry r);   // provider + decoders
    void ConfigureWorld(World w);                   // component registration
    void OnStart(GameContext ctx);                  // ctx: World, resources, RequestShutdown; create services
    void ConfigureSystems(ISystemRegistry s);       // systems, by phase (§9)
    void OnShutdown();                              // after the last frame; dispose services
}
```

The host calls the hooks once each, in the order listed, and then runs the first frame. `OnStart`
comes before `ConfigureSystems` so that the services a game creates there already exist when it
hands them to the systems that drive them.

**Services** (see the vocabulary in §0). Not everything a game needs belongs in the entity
model or the frame. A *service* is a long-lived object owned by the game, for example a
scripting host, an online session, or a mod loader.

- It is created in `OnStart` and disposed in `OnShutdown`.
- The game hands it to the systems that drive it when it configures them.
- It is not a component, it is not stored in `World`, and the engine has no registry for it.
- If it must act every frame, it does so through a system the game registers. The engine never
  calls a service directly.
- It obeys the same thread rule as systems: the simulation thread, or workers it owns.

`Tools`, in its entirety, is then:

```csharp
static int Main(string[] args) => KilnHost.Run(new MyGame(), args);
```

A tools project that grows past that shape is doing composition the host should be doing.

**Headless is the same composition minus the device.** `KilnHost.RunHeadless(game)` builds
the world, the game's provider, decoders and systems, and runs the simulation without ever
loading a windowing library. Headless CLI commands go through it, so they exercise the same
wiring the windowed path does rather than a parallel one. Frames run on the calling thread. By
default they run back to back with a constant delta (§1), which is what tests and batch tools want.
A caller can opt into real-time pacing, which uses the same loop as a windowed run.

**The rule:** no `Kiln.*` project references any `Game.*` project, and the table above holds.
Enforce it in the build, not in review: `Utils/guard-layering.ps1` is the check, and CI runs it.
