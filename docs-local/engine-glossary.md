# Kiln engine glossary

The words the Kiln engine specification (`ENGINE_FROM_SCRATCH.md`) uses with a fixed meaning.
Read this before the specification, or before any design discussion about Kiln. If a document and this glossary disagree, fix one of them; don't
let both meanings live on.

It is generic engine vocabulary and holds for any game built on Kiln.

---


## The four kinds of part

Every part of the engine or of a game is exactly one of these four.

| | Owned by | Lifetime | Runs on | Called by |
|---|---|---|---|---|
| **Module** | the engine | the process | its own schedule | the host, other modules |
| **Extension** | the game | from registration to shutdown | inside the module it extends | that module |
| **Service** | the game | `OnStart` to `OnShutdown` | the simulation thread, or workers it owns | its driver system only |
| **System** | the game (Kiln may ship generic ones) | from registration to shutdown | the simulation thread, inside the frame | the engine, once per update or fixed step |

**Module.** A capability area of the engine, whatever assembly it is packaged in. It exposes APIs
and extension points, and it never knows which game is running. Examples: Runtime (the host,
window, frame loop), Input, Resources, World, Transform, Rendering, Sound, Diagnostics. A future
Networking module would be one too. Modules reach the simulation only through seams: input
frames and intents in, change feeds and extraction out.

**Extension point.** An interface a module defines so a game can plug its own code in. The module
decides when to call it.

**Extension.** Game code registered at an extension point, usually in one of `IGame`'s
`Configure*` methods. The module calls it on the module's terms. Examples:
- a resource provider and its decoders (for example, a game's archive package provider);
- component types;
- render passes and materials;
- a texture composer;
- input bindings.

**Service.** A long-lived object the game owns, outside the entity model. Examples: a scripting
host, a multiplayer session shimmed over sockets, a mod loader.
- It is created in `OnStart` and disposed in `OnShutdown`, and it survives content loading and
  unloading.
- The engine never calls it, and it is not stored in `World`.
- It advances only when its driver system runs it.
- It may use modules, but modules never know it exists.

**System.** A frame participant, called with the time it covers. Update systems run by phase, then
in registration order. A system may iterate component stores, read `Input`,
consume intents, or drive a service. "System" does
not imply "touches components"; entity-iterating systems are the common case, not the
definition.

**Driver system.** A system whose job is to advance one service each update: drain the relevant
intents, observe change feeds, and call into the service. It holds no state of its own beyond a
reference to the service. Example: `ScriptHostSystem`.

**Service → module path.** A capability can start as a service and later become a module. For
example, a game can shim multiplayer as a service today. If Kiln later ships a Networking module,
the game's session logic stays a service or a system built on top of it.

## Composition

**Kiln.** The engine: a set of libraries that no game project is referenced by.

**Game.** An `IGame` implementation: its manifest, extensions, systems, services and definitions.
It references Kiln, and Kiln never references it. The project reference graph enforces this.

**`IGame`.** The contract a game implements: `Manifest`, `ConfigureResources`, `ConfigureWorld`,
`ConfigureSystems`, `OnStart`, `OnShutdown`.

**Host (engine host), `KilnHost`.** The Runtime module's entry point. It owns the window, the
device, the threads and the frame loop, and runs a game: `KilnHost.Run(game)`, or
`RunHeadless(game)` with no device. Don't confuse it with a **scripting host** (spec §10), which is
a game service. In prose, say "engine host" or "scripting host"; never a bare "host" where it
could mean either.

**Composition root.** The one place where a game is built and handed to the host. In Kiln that is
`Tools`' `Main`, and nothing more.

**Manifest.** What a game says about presentation (title, size, vsync, whether it wants a device),
declared as data that the host reads.

## Time

**Frame (simulation frame).** One pass of the simulation loop: any fixed steps that are due, one
update, then publishing to the renderer.

**Update.** The part of a frame where gameplay runs, once per frame, with a variable delta. The
equivalent of Unity's `Update` or Unreal's `Tick`.

**Fixed step.** A slice of exactly `FixedStep` seconds, for physics and anything else that needs a
constant step. A frame runs zero or more. Called with `StepTime`.

**Update phase.** A fixed slot in the update that systems register into: `Ui`, then `Services`, then
`Simulation`. Registration order applies within a phase. Phases exist so input is processed in a
guaranteed order (KR-28).

**Scaled and unscaled delta.** The seconds an update covers, with and without the time scale
(`FrameTime`).

**Time scale.** An engine setting that games use for pause (0) and slow motion. While it is 0, updates
still run, with a scaled delta of 0, and no fixed step runs.

**In-universe clock.** A game's own calendar or time of day. It is game state, advanced from the
delta by the game. The engine has no notion of it.

**Guest tick.** A unit of a scripting guest's own scheduler. It is not a frame or a fixed step.

**Host control.** Suspend, for a debugger break, and shutdown. Applied at a frame boundary, and they
stop every system.

**Catch-up cap.** The longest a frame can be, in fixed steps. After a stall, time beyond it is
dropped. See D035 (KR-26).

## Threads

**Main thread.** Window, device sampling into input frames, wall clock, composition root.

**Simulation thread (logic thread).** Runs frames: all systems, and through their driver systems,
all services.

**Render thread.** Consumes extraction output and drives the render backend. No game code runs
here.

**Owned workers.** Threads a service or module creates and manages itself. A service's workers
never touch the render thread.

## Input

**Input frame (`InputFrame`).** One immutable snapshot of device state per simulation frame: keys, mouse
(buttons, position in window pixels, delta, wheel), gamepads, text input, each with edges
(pressed or released this frame). Built on the main thread, where edges accumulate so a quick press
is neither lost nor delivered twice. Kiln's equivalent of Source's
`CUserCmd`, but raw.

**`Input` (the input accessor).** The static façade game code reads input through:
`Input.Mouse.Pressed(MouseButton.Left)`, `Input.Keyboard.Down(Key.W)`. It is ambient, not
static state. It answers only inside a frame. Outside
one it throws in debug builds and returns an empty frame in release.

**Edge / level.** An edge is a change this frame (pressed, released). A level is state (held,
cursor position). An edge is seen by exactly one update. Fixed steps see levels only.

**Bindings.** The optional layer mapping game-defined actions to physical inputs:
`Input.Binds.Register<CameraAction>(defaults)`, then `Input.Binds.Down(CameraAction.Orbit)`.
Queries return action state, never the key. An action can have several bindings, and rebinding
is data. Bindings are an extension of the input module.

**Consume.** Marking input as used for the rest of the current frame, for example
`Input.Mouse.Consume(MouseButton.Left)`. Later phases and systems see it as not happening. It is
reset every frame and never alters the frame.

**Capture.** An owner taking a button or device across frames until release, for example
`Input.Mouse.Capture(MouseButton.Left, owner)` to drag a slider. Everyone but the owner reads it
as consumed. It is the only consumption that outlives a frame, and it clears on button-up.

**Pre-consumption.** A main-thread overlay (such as the diagnostics overlay) claiming input while
the input frame is built, through its `PreConsumed` mask. The simulation sees that input as consumed
from the start.

**`Input.Raw`.** Reads the frame and ignores consumption and capture. For tools and debugging.

**Input order.** Main-thread pre-consumption, then the `Ui` phase, then `Services`, then
`Simulation`.

## World and data

**World.** The ECS module's state: entities, component stores, groups, and the transform components with their propagation system.

**Entity, `EntityId`.** An identity, `(Index, Generation)`. Destroying an entity bumps its
generation, so a stale id fails deterministically.

**Entity façade (`Entity`).** A convenience view over an id. It holds no data.

**Component.** Plain data of one registered type, attached to an entity. The engine ships common
ones (`Transform`, `Camera`, …), and games register the rest on equal terms.

**Store.** The dense per-type container that holds a component type's data.

**Change feed.** A typed stream of what changed in a store (added, removed, modified). Systems and
services observe changes through it instead of being called.

**Intent.** A request that is not device input, delivered to the simulation through the intent
buffer: UI commands (a pie-menu selection), tool, network or script requests, and the engine's
window-lifecycle events. Payloads are game-defined except window lifecycle. Consumed in the update.

**Intent buffer.** The per-frame list of intents from the main thread into the simulation.

**Definition (entity definition).** What an entity is created from: its components and their
initial data. Built from a game's own data formats.

**Group (`EntityGroup`).** The unit of membership, save and optional streaming. An open-world
game might use one group per region plus a global group.
- **`SetLoaded`** instantiates a group from its save record, or serializes and destroys it.
- **Render detail** (`SetDetail`) is a separate axis that changes how a loaded group is drawn
  (full, or a proxy such as an imposter). It does not change state.

## Rendering

Pipeline, one type per stage:
`Renderable` → extraction → `SceneDelta` → `RenderProxy` → culling → `DrawNode` + `DrawItem` →
passes → render commands → `IRenderBackend`.

**`Renderable`.** The World component an entity carries to be drawn: mesh, one material per mesh
slot, layer, flags. Logic-side; adding it registers the entity with the render scene.

**Extraction.** Building scene deltas from the change feeds of `WorldTransform` and `Renderable` at the
end of each frame. It is the only path from the simulation to rendering.

**`SceneDelta`, `SceneDeltaBatch`.** What changed since the last frame (add, remove, set transform,
set material, set visibility), batched per simulation frame. It crosses from the
logic thread to the render thread. A world at rest sends an empty batch.

**`RenderManager`.** The object the render thread's entry point drives. It owns the render scene,
the VRAM resource manager, the passes and the backend. Each frame it applies batches, runs
resource commands, builds views, culls, runs passes and submits.

**`RenderScene`, `RenderProxy`.** The renderer's persistent mirror of what is drawable, owned by
the `RenderManager`. A proxy is its record for one renderable entity, with its
world transform.

**View, `ViewInfo`.** One camera rendering into one target: view and projection matrices, target
(backbuffer or render target), viewport and kind (`Main`, `ShadowCascade`, `Offscreen`).

**Viewport.** The rectangle of the target a view draws into, in pixels. It defaults to the whole
target; it matters for picture-in-picture, split views, shadow atlases and previews.

**`FrameDrawLists`.** Everything one frame draws: frame index, lights, and
pooled arrays of nodes, items and draw lists. One per frame in flight; steady state allocates
nothing.

**`DrawList`.** One view's list: its `ViewInfo` and the contiguous stretch of the frame's items
that belongs to it.

**`DrawNode`.** What is drawn, identical in every view: mesh, slice index, material, and the
world-space transform. Stored once per visible proxy-slice per frame.

**`DrawItem`.** What one view draws, in order: a per-view sort key and the index of its node.

**Sort key.** 64 bits: layer, depth, material, mesh. Opaque items sort front to back, transparent
items back to front, UI in explicit order. Depth is per view, which is why the key lives on the
item.

**Pass.** Registered, ordered render work that consumes one draw list and records render commands
(depth prepass, shadows, opaque, transparent, UI, and game-registered passes).

**Render commands.** The engine's single vocabulary for GPU work, including all VRAM management
(create, upload, release). Only the render thread records them.

**`IRenderBackend`.** Resolves a command list into one graphics API. One `Kiln.Render.<api>`
project per API, and the only place that API's calls appear.

**VRAM resource manager.** The render-thread owner of GPU resources: maps handles to GPU objects,
tracks residency, budgets uploads, and owns deferred release.

**Deferred release.** Releasing a resource bumps its handle's generation immediately, but its GPU
object is destroyed only after every frame in flight that may use it has completed (fence or sync
object). The same signal returns a frame's pooled arrays.

**Material template / instance.** A template is shared shader and state; an instance holds the
per-object values. The two are hashed together into one handle.

## Requirement labels

**KR-nn.** A Kiln requirement recorded in the KR register (`.claude/context/requirements.md`):
an engine capability still to build, with the track step that delivers it.

**Step, gate.** A step of the Kiln track (D064), and the test inside Kiln that ends it. Both are
in the register's track table.

---

## Sources

- `ENGINE_FROM_SCRATCH.md` §0 (vocabulary), §1 (time), §2 (threads), §4 (world, groups),
  §6–§8 (rendering), §9 (input), §10 (scripting host), §12 (composition).
- The KR register, `.claude/context/requirements.md`.
