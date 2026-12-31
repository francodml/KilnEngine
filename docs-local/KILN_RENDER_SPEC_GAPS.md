# Kiln Render Specification — Gaps

Companion to `ENGINE_FROM_SCRATCH.md` §2, §3 and §6–§8 and to `KILN_RENDER_PASSES_SPEC.md`. It
lists engine capabilities that a real renderer needs and that the current specification either
leaves unstated or rules out. Each section states:

- the capability, in engine terms;
- what the specification says now;
- why that is not enough;
- the evidence;
- the options;
- which documents, decisions and KR entries it touches.

Nothing here is decided. When a gap is resolved, the outcome goes to the ledger
(`.claude/context/decisions.md`), the specification is edited to match, and its section here is
deleted.

**What counts as a gap.** Every requirement is stated in engine terms, and the evidence is the
common use cases that need it. A gap belongs in Kiln only if most games with that kind of renderer
would need the same capability.

| # | Gap | Spec sections | Decisions and KRs |
|---|---|---|---|
| 1 | Vertex layouts are not declared | §3, §8 (`MeshData`), A8 (`MeshStream`), A9, A10 | KR-20, D052 |
| 2 | Skinned renderables, and objects attached to bones | §5, §6, §7, A5 `Prepare` | KR-19, D065 |
| 3 | Which mesh handles may be mutated | §3, A8 | KR-20, D052 |
| 4 | Identical positions across programs drawing the same geometry | §8 invariants, A4, A10 | D043 |
| 5 | Simulation-to-render requests that must not be dropped | §6, A8 | D050 |
| 6 | Persistent data tables of variable size | A8, A10 | D057 |
| 7 | Background work that spans several frames | §2, §3, A5 `Schedule` | KR-14 |

---

## 1. Vertex layouts are not declared

**Capability.** A mesh carries the vertex streams its materials need, in a layout the engine knows.
Programs are checked against that layout before they draw it.

**Spec now.**
- §8 fixes `MeshData` to positions, normals, one UV set and indices.
- A8's `MeshStream` adds tangents and colours as targets for partial rewrites.
- "Vertex layout" appears only as an argument of `BindPipeline` (A9). Nothing says where a layout
  comes from, what it may contain, or how a program is checked against it.

**Why it is not enough.** Common production meshes need more than four streams:
- skin weights and bone indices;
- a second UV set;
- packed normals and tangents;
- per-vertex colour;
- extra data channels.

`TransientMesh(MeshData)` cannot express any of them, and A10's interface check validates
parameters, texture slots and globals, but not vertex inputs. A missing or mismatched stream
therefore fails at draw time, not at load.

**Evidence.**
- A static world vertex with position, normal, tangent and UV is around 12 floats.
- Particle vertices often carry much more: velocity, age, size, colour and per-particle seeds.
- Skinned meshes carry weights and bone indices. Shell or vertex-colour effects read extra
  per-vertex channels a game defines.

**Options.**
- **(a)** A `VertexLayout` value (stream semantic, format, offset, buffer) on `MeshData` and on mesh
  resources. Programs declare the inputs they read, and A10's interface check rejects a program
  whose inputs a mesh does not supply.
- **(b)** A fixed engine superset layout. This is simpler, but it wastes memory and cannot absorb a
  game-defined channel.

**Touches.**
- `ENGINE_FROM_SCRATCH.md` §3 (`TransientMesh`) and §8 (`MeshData`);
- passes spec A8 (`MeshStream` becomes a layout semantic), A9 (`BindPipeline`), A10 (interface
  check), A16;
- D052; KR-20.

This blocks the first draw of real content, so it should be settled before track step 5 draws a real mesh.

---

## 2. Skinned renderables, and objects attached to bones

**Capability.** Skinned meshes are drawn from per-entity bone palettes. An object attached to a
bone appears exactly where that bone is in the same rendered frame.

**Spec now.**
- A5 names a `Prepare` slot "(skinning)", and the passes spec's frame map lists an engine skinning
  pre-pass.
- KR-19 (skinned renderables) is in the register, but marked as not planned.
- Nothing says how palettes reach the render thread.

**Why it is not enough.** Skinning is a baseline engine facility. There is also
a rule the specification has to state: an attached object's transform and the palette it follows
must come from the same simulation frame. Because one batch produces one rendered frame (§2),
publishing both on the same batch is enough.

**Evidence.**
- Any game with animated characters skins on the GPU.
- Shell, outline and overlay passes are drawn over skinned meshes and must match them exactly.
- Held or attached objects (a weapon in a hand, a hat on a head) follow bones, with their
  transforms written on the simulation side.

**Options.**
- **(a)** Palettes travel on the delta batch, and the simulation writes attached transforms after
  animation has posed the skeleton, in the same frame.
- **(b)** A render-side attachment: a proxy whose world transform is (bone of proxy X) × (local
  offset). It saves the simulation from posing bones it does not otherwise need.

**Touches.**
- `ENGINE_FROM_SCRATCH.md` §5 (D065 transforms, bone parents), §6 (`RenderProxy`, delta kinds);
- passes spec A5 (`Prepare`), A8, A16;
- KR-19, which should move from "not planned" to planned for track step 5.

---

## 3. Which mesh handles may be mutated

**Capability.** A game rewrites part of a mesh at run time (deformation, procedural displacement)
without affecting other users of the same source data.

**Spec now.**
- §3 makes handles content-keyed, so identical content collapses to one handle.
- A8's `IResourceUpdates.UpdateMesh(MeshHandle, MeshRange, data)` rewrites "an existing handle",
  with a ring of versions for frames in flight.

**Why it is not enough.** If the handle is content-keyed and shared, a rewrite meant for one entity
changes every entity that resolved to the same content. The specification needs to say which
handles accept `UpdateMesh`, and how a game obtains a private, mutable copy of shared content.

**Evidence.** Deformable ground (snow, mud, craters) and similar effects displace shared vertices
at run time. Rewriting positions on the CPU is a common way to make every depth consumer see the
same geometry.

**Options.**
- **(a)** Only `TransientMesh` handles are mutable. A game clones shared content into a transient
  mesh (a copy-on-write helper) before it rewrites it.
- **(b)** Each handle carries a mutable flag set at creation, and `UpdateMesh` on an immutable
  handle fails loudly.
- **(c)** Per-proxy vertex override streams layered over a shared base mesh. This is cheaper in
  memory, but it complicates instancing.

**Touches.** `ENGINE_FROM_SCRATCH.md` §3; passes spec A8, A11, A16; D052; KR-20.

---

## 4. Identical positions across programs drawing the same geometry

**Capability.** When one item is drawn by several programs (for example a base pass followed by an
overlay that depth-tests `LESSEQUAL` against it), all of them produce bit-identical clip-space
positions.

**Spec now.**
- A4 lets one material draw in several buckets, each with its own program.
- A10 composes programs from files with includes.
- No rule requires those programs to compute positions identically.

**Why it is not enough.** Depth-equal multi-pass techniques (decals over geometry, fog or lighting
overlays, layered shells) z-fight or drop pixels unless every program forms the position the same
way. The shader language has to be told as well (GLSL `invariant`, HLSL `precise`). This is a
contract between the material system and shader composition, not a per-game workaround.

**Evidence.** Common cases that depend on it:
- a depth pre-pass followed by an equal-depth opaque pass;
- overlay passes drawn over the same geometry (fog, decals, shells, outlines);
- displaced ground seen by shadow, overlay and main passes (gap 3).

**Options.**
- **(a)** A material type that binds more than one bucket names one position include. Kiln compiles
  every program in its pass set with that include and with the language's invariance qualifier, and
  A10's interface check enforces it.
- **(b)** The rule is documented only, and left to authors.

**Touches.** `ENGINE_FROM_SCRATCH.md` §8 invariants; passes spec A4, A10; D043.

---

## 5. Simulation-to-render requests that must not be dropped

**Capability.** The simulation asks the renderer to do something once (capture a probe, render a
thumbnail, refresh a cache), and the renderer is guaranteed to see every such request, in order.

**Spec now.**
- Render globals are latest-wins (A8).
- D050 gives `OffscreenView` an `OnRequest` schedule with completion on the feedback channel, but
  only for offscreen views.

**Why it is not enough.** Requests are events, not state. Render globals describe the current value,
so they cannot say "do this once". A renderer-side schedule that infers requests from state has to
reproduce the simulation's own bookkeeping.

**Evidence.** A lighting system that requests probe bakes, or a game that requests a one-off
capture, must have every request reach the renderer.

**Options.**
- **(a)** An ordered request stream on the delta batch (`batch.Request(RequestId<T>, in T)`). It
  is drained by the extension or
  system that registered the id.
- **(b)** Generalise D050's `OnRequest` from offscreen views to any extension (`ShouldRun` receives
  the pending requests).

In both cases completion returns on the feedback channel (KR-05).

**Touches.** `ENGINE_FROM_SCRATCH.md` §6 (batch contents); passes spec A5 (`ShouldRun`), A7
(D050), A8; D050.

---

## 6. Persistent data tables of variable size

**Capability.** The simulation publishes a table that changes rarely, has a variable number of rows
and is read by many draws. Light rigs, probe tables and per-region parameter tables are examples.

**Spec now.**
- Render globals are fixed-size unmanaged blocks (A8).
- Streams are rebuilt every frame and pooled per frame.
- Instance blocks are at most 64 bytes per proxy (D057).
- The passes spec gives no shape to such a table.

**Why it is not enough.**
- A fixed-size global either caps the table or wastes space.
- A stream re-sends unchanged data every frame.
- Neither supports a partial update of a few rows.

**Evidence.**
- Clustered or per-room lighting publishes light tables whose size changes with the scene.
- Per-region data such as cover or wetness masks for weather surfaces is built off-thread and
  updated a few rows at a time.

**Options.**
- **(a)** A persistent structured-buffer resource: `IResourceSystem.Buffer(in BufferDesc)` plus
  `IResourceUpdates.UpdateBuffer(handle, offset, data)`, bound in set 0 or 1 by name, with the
  same deferred-release and versioning rules as `UpdateMesh`.
- **(b)** Data textures through `UpdateTexture`, which is already in A8. It works on every backend,
  but it is awkward for structured rows.

**Touches.** Passes spec A8, A9 (bind commands), A10 (binding convention), A11, A16; D057.

---

## 7. Background work that spans several frames

**Capability.** A system starts expensive CPU work (building geometry, a spatial query, a table
rebuild), keeps simulating while it runs, and consumes the result on a later frame. The latest
request supersedes older ones.

**Spec now.**
- §2: the simulation "may fork jobs to workers and joins before publishing".
- Long-running work is available only as resource decode (§3), which returns through handles and
  residency.
- Render extensions can `Schedule` an `IRenderJob` (A5), but only on the render side.

**Why it is not enough.** Joining before publishing turns every expensive build into a stall of
that frame. Work that is not a resource decode, such as procedural geometry from world state or a
query over many entities, has no supported asynchronous path on the simulation side. Without one,
games either stall the frame or move the work to the render thread, and the specification forbids
both outcomes elsewhere.

**Evidence.** Several common builds are latest-wins and last several frames:
- procedural geometry (generated buildings, terrain chunks, roads);
- per-region data tables (gap 6);
- visibility or occlusion sets rebuilt when their inputs change.

These depend on simulation state, so under Kiln they belong to the simulation, not the render
side.

**Options.**
- **(a)** Simulation jobs with a frame-boundary hand-off. The job captures immutable inputs, runs on
  the pool, and its result is admitted at the start of a later frame.
- **(b)** Express every such build as a resource with a recipe (like `ITextureComposer`), so it
  reuses §3's residency path.

**Touches.** `ENGINE_FROM_SCRATCH.md` §2 (thread table, "joins before publishing"), §3; passes spec
A5; KR-14.
