# Kiln requirements register

The engine capabilities Kiln is building, keyed `KR-xx`, and the track step that delivers each.
This register and the track table set the order of Kiln work (D078). `ENGINE_FROM_SCRATCH.md`
Part I is authoritative for the shape of each capability; this file says what is wanted, when,
and how far along it is. Code and commit messages cite KRs by id.

Rules:

- Anyone who finds that the engine lacks a capability adds a row. Ids are sequential and never
  reused.
- A new KR names the track step it belongs to. A capability that no step covers yet says so and
  goes to the user to place.
- Build the KR, not a game-specific shortcut.
- **Status** is edited in place as work lands. History lives in the journal.

## Kiln track (D064)

Each step ends at a gate tested inside Kiln.

| Step | Delivers | KRs | Gate |
|---|---|---|---|
| 1 | Host and composition: a sample game (`IGame` plus a one-line entry point), `KilnHost`, the §1 clock, `ISystem` and step phases, services, the simulation and render threads and their channels, lifecycle intents | KR-01 to KR-04, KR-25 to KR-28 | a window opens, the simulation thread steps an empty world at the fixed rate, the render thread clears and presents; `RunHeadless` steps the same game with no window |
| 2 | Render abstraction and resource identity: render passes spec K1 and a minimal K3, a first extraction in `Kiln.Extraction` (D061), `ResourceId`, `IResourceProvider`, decoder registration, the worker pool. Handles and residency are stubbed | KR-12, KR-14; first slices of KR-15 to KR-17 | a triangle drawn only through render commands, fed from the world by extraction |
| 3 | World model and transforms: review of the §4 code; `Transform`, `Parent` and `WorldTransform` components with the propagation system (D065); the rest of §4 | KR-06 to KR-11 | the reviewed world steps headless; a parented entity's world transform reaches the render scene |
| 4 | Input: the `Input` accessor and input frames, then bindings | KR-21 | device input reaches the update, and each press and release is seen exactly once |
| 5 | The rest of rendering: render passes spec K2 to K8, handles and residency, picking | KR-05, KR-13, KR-15 to KR-20, KR-23 | the passes spec gates |
| 6 | UI and audio | KR-22, KR-24 | — |

## Register

**In spec** says whether `ENGINE_FROM_SCRATCH.md` Part I (with the design notes) already calls for
the capability. A *no* is a gap the spec has to close before the KR is built.

| KR | Capability | Spec | In spec | Step | Status | Why the engine provides it |
|---|---|---|---|---|---|---|
| KR-00 | Write the design-notes renames back into Part I: `StepTime`, `SetTimeScale` as an app-level host control, intent buffer, host-control block, `IInputSink` withdrawal. The view provider was withdrawn rather than written back. | all | — | — | **done** | Code is built against one text |
| KR-01 | `StepTime` / `RealTime`, fixed-step accumulator, time-scale control in `Simulation` | §1 | yes | 1 | **done** for the fixed step; the per-frame update is KR-34 | Every system reads it |
| KR-02 | Final `ISystem` signature with `StepTime`; system registry in `Kiln.Logic` (D013); order = phase, then registration (D012) | §10, §12 | yes | 1 | **done** | Game logic (scripting hosts, movement, AI) runs as systems in a defined order |
| KR-03 | `KilnHost.Run` / `RunHeadless`; real `IGame` contracts (registries, readable `GameManifest`, `GameContext.World` assigned); one `GameComposer` with device switch | §12 | yes | 1 | **done** | Headless tests and tools compose the same simulation as the windowed game |
| KR-04 | Simulation thread; per-step input channel (input frame + intent buffer with game-defined payloads); host-control block | §2 | yes | 1 | **done**; the input frame itself is KR-21 | The simulation runs off the main thread and receives its input once per step |
| KR-05 | Simulation→render delta channel with back-pressure; render→simulation feedback channel (picking hits, visibility) | §2 | yes | 5 | empty | Picking, and no render-thread reads of simulation state |
| KR-06 | Built-in `Transform`, `Parent` and `WorldTransform` components, the engine propagation system (D065), `Static` flag | §5 | yes | 3 | scaffold (old hierarchy shape) | Every position; attaching one entity to another |
| KR-07 | Change feed safe for a second thread (double-buffered); decision on `Touch` vs dirty flags for hot components | §4, §6 | yes (deferred) | 3 | deferred | Extraction reads changes on the render side |
| KR-08 | More than 64 component types | §4 | yes | 3 | capped at 64 (TODO) | Games with many component types; not blocking until one passes 64 |
| KR-09 | Close `Store<T>.Remove` bypass of presence mask and change feed | §4 | yes | 3 | known drift | Anything reading the change feed depends on it being complete |
| KR-10 | Component serializer hook and a per-group save record **without** `SetLoaded` | §4 | partly (serializer yes, save without unload no) | 3 | not started | Saves must persist entities moved between groups or created at runtime, including in games that never unload a group |
| KR-11 | Entity definitions resolved through the resource system; per-instance overrides | §4 | yes | 3 | interface only; shape is D015 | A game's catalog or prefab data becomes definitions |
| KR-12 | `ResourceId`, `IResourceProvider`, decoder registration and the resource registry, **ahead of** handles and residency | §3 | yes, but ordered after §10 | 2 | placeholders (`IResourceRegistry`) | Asset providers can land before handles and residency. Splits §3 into *identity and provider* (early) and *handles and residency* (late) |
| KR-13 | Content-keyed handles with generations; dedupe; residency; budgeted upload; fallback | §3 | yes | 5 | not started | Deduplicated, budgeted GPU residency instead of per-game decoded-result caches |
| KR-14 | Worker pool and job interface for decode and simulation-forked jobs, with an inline implementation for headless runs (D086) | §2 | yes, no API yet | 2 | placeholder (`TaskWorkerThread`) | Parallel decode and simulation-forked jobs without ad-hoc threading in games |
| KR-15 | Extraction, render scene; `SetDetail` publishing; `IGroupProxy` | §4, §6 | yes | 2 (first slice), 5 | not started | Group detail switching and proxies; moving objects without re-upload |
| KR-16 | Views, frame draw lists (`FrameDrawLists` → `DrawList` → `DrawItem` / `DrawNode`), sort keys, viewports; offscreen views to render targets, each with its own non-main camera; the engine-shipped **`Camera` component** and its publication: main-camera state as batch-level data on the scene delta batch, from which the renderer derives the main view | §4, §7 | yes: the engine ships component types it consumes itself or that most games would each write (D025) | 2 (first slice), 5 | not started | A main camera on a player entity; shadows, mirrors, portraits, thumbnails, picture-in-picture, editor previews |
| KR-17 | Mesh/material split, templates and instances, `ITextureComposer`, render commands (including all VRAM management) resolved by `IRenderBackend`, deferred release across frames in flight, `Kiln.Render.OpenGL` referencing `Kiln.Render`, shaders from files | §8 | yes | 2 (first slice), 5 | not started | Every material a game draws |
| KR-18 | **Game-registered passes, shader programs and material types**, with ordering relative to engine passes | §8 | **no**: the spec lists a minimum pass set and says passes are data, but not that a game adds its own | 5 | not planned | Game-specific effects: water, sky, vegetation wind, terrain blending, planar mirrors, wall cutaway, light probes |
| KR-19 | **Skinned renderables**: per-proxy bone palette (or equivalent) from an `Animated`-style component | §4, §6 | **no**: the spec keeps bones in a game component, with no render path for them | 5 | not planned | Animated characters and objects, skinned on the GPU rather than on the CPU under a simulation lock |
| KR-20 | **Per-proxy dynamic geometry**: CPU-deformed meshes updated per frame without new handles | §3, §6 | **no**: `TransientMesh` exists; per-frame updates of an entity's mesh are unspecified | 5 | not planned | Morph targets, per-frame vertex animation, placement previews |
| KR-21 | **Input frames** (D038): devices sampled on the main thread into one immutable frame per update, with edges accumulated so none is lost or doubled; a static `Input` accessor live only inside a frame; optional bindings (game action sets, several bindings per action, rebinding as data); per-frame consume, cross-frame capture, main-thread pre-consumption; `Input.Raw` for tools | §9 | yes | 4 | `Input.Intents` only (D070); device capture is a placeholder (`InputManager`) | Camera, tools, hotkeys, picking; UI clicks must not reach the world |
| KR-22 | **UI rendering path**: 2D pass, text and fonts, textured quads, clipping, ordered draw | §7, §8 | **partly**: a UI pass and a sort-key rule exist; no 2D API | 6 | not planned | HUDs, menus, in-game editors |
| KR-23 | Diagnostics: logging factory, per-thread profiler, metrics, frame capture for debugging | §11 | yes | 5 | nothing | Logging, profiling and debugging |
| KR-24 | **Audio device ownership in the host** | none | **no**: the spec has no audio section | 6 | not planned | Under §12 a game may not own a device, so the host owns the audio device as it owns the window |
| KR-25 | **Window-lifecycle intents**: the host enqueues focus lost/gained, minimised and restored into the intent buffer and keeps ticking. It may skip presenting while nothing is visible. | §1, §9 | yes | 1 | **done** | Each game decides what focus loss or minimising means, for example pausing (D034) |
| KR-26 | **Catch-up policy**: cap on steps per frame and what happens to the excess (D035) | §1 | yes | 1 | **done**: `GameManifest.CatchUpCap`, engine default 5, excess dropped | After a stall the simulation catches up a bounded amount, so a game clock fed by `StepTime` does not jump and the loop does not spiral |
| KR-27 | **Services** (spec §0 vocabulary): a long-lived game-owned object outside the entity model. Its lifetime runs from `OnStart` to `OnShutdown`, it is handed to its driver systems at `ConfigureSystems`, and the engine never calls it. Driver systems step whether or not content is loaded. | §0, §10, §12 | yes | 1 | **done** | A scripting host or other long-lived game object must exist before any world loads and answer calls inside its driver's step |
| KR-28 | **Step phases**: `ConfigureSystems` registers into `Ui`, `Services` and `Simulation` phases, run in that order; registration order applies within a phase (D039) | §9, §10, §12 | yes | 1 | **done** | Input is consumed in order (UI, then services, then world systems), and a service's driver runs before the entity systems that depend on it |
| KR-34 | **Frame loop**: a variable-rate update per frame with scaled and unscaled delta, fixed steps inside the frame, the `Update` and `FixedUpdate` hooks, and an engine time scale that can be 0 (D087 to D090) | §1, §2 | yes | 2 | not started: the loop runs fixed steps only, and `SetTimeScale` rejects 0 | Gameplay and the camera run at frame rate, physics keeps a constant step, and any game can pause |

## Left to games

Kiln does not plan these; a game builds them on the engine:

- routing, locomotion and physics (game systems, as spec §4's illustration assigns them);
- an in-universe clock, and speed settings that affect only part of a simulation (D088);
- threads or fibers that a scripting host runs for its guest code (spec §10 allows workers the
  host owns);
- terrain and other spatial queries over game data.
