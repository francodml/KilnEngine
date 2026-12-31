# Kiln Render Passes — Implementation Spec

This spec is a proposal (D043). It does not change `ENGINE_FROM_SCRATCH.md` or
the KR register by itself: C2 lists the edits it needs in both. Until those edits land,
the spec and the register win where they disagree with this document. Decisions it raises are in the
ledger (`.claude/context/decisions.md`), D042 to D059; `KILN_RENDER_PASSES_REVIEW.md` details
D045 to D054.

**Scope.**

- Part A specifies the `Kiln.Render` surface that Kiln track step 5 needs. That surface covers:
  - registered buckets, material types and passes;
  - the pass graph;
  - views, render globals and instance data;
  - instancing;
  - the render command vocabulary;
  - the VRAM manager;
  - shaders;
  - `IRenderBackend`;
  - the `Kiln.Render.OpenGL` backend.
- Part C gives the build order, the spec and register edits, and the inputs to the decisions
  this spec raises.

**Readers.** Kiln contributors and agents working on track step 5, KR-13 and KR-15 to KR-23.

**Sources.**

- Kiln target: `ENGINE_FROM_SCRATCH.md` §3, §6, §7 and §8. Vocabulary is in §0 and
  `engine-glossary.md`.
- Requirements: the KR register, `.claude/context/requirements.md`.

**Rules this spec keeps.**

- No game-specific concept appears in Part A. Water, ghosts, puddles and mirrors are things a
  game registers through it.
- Every capability a game needs from the engine is an engine feature with a KR entry. The game
  never builds a stand-in.
- Spec §8 invariants:
  - shaders live in files;
  - raster state is data;
  - only the render thread records commands;
  - no GPU object dies while a frame that may use it is in flight.

---

## 0. Summary

A Kiln frame:

```
apply batches ─▶ resource phase ─▶ build views ─▶ cull into (view, bucket) lists
   (§6)         (uploads, composers,   (main, shadow      │ sort per bucket
                 deferred release)      cascades,         ▼
                                        offscreen)   compiled pass graph ─▶ render commands ─▶ IRenderBackend
                                                     (slots + constraints     (one list per frame)
                                                      + resource uses,
                                                      culled per frame;
                                                      extensions add and cull
                                                      auxiliary views)
```

Part A uses types from spec §3–§8 as they are defined there (`ViewInfo`, `DrawNode`, `DrawItem`,
`FrameDrawLists`, handles, `MeshData`, `MaterialDescription`). Every type this spec introduces or
changes is defined in §A16.

What this spec decides:

1. **Buckets.** A bucket is a named, sorted category of draw items. Examples: `Opaque`,
   `Transparent`, `ShadowCaster`, and game buckets such as `game.water`.
   - Culling emits one item per (view, bucket) that the item's material participates in.
   - This refines spec §7's one `DrawList` per view into one stretch per (view, bucket).
2. **Material types.** A material type is a game registration. It says which buckets a material
   draws in, and with which program and raster state.
   - Membership is decided once, when a material handle is minted. It is never decided per frame.
3. **Passes are data plus an optional extension.** Each pass has:
   - a slot;
   - ordering constraints;
   - declared reads and writes of graph resources;
   - a body. The body is one of draw a bucket, full-screen, copy, or a game extension.

   Kiln compiles the pass list once at startup, then skips passes per frame when they have no
   work.
4. **Graph resources.** Scene-colour and depth copies, environment cubes and reflection targets
   are graph resources. Each is transient (per frame, pooled) or persistent (owned by its pass).
5. **Data from the simulation.** Game state the render thread needs arrives on the scene delta
   batch, as data. It comes in three shapes:
   - **render globals:** per-frame typed blocks such as the time-of-day environment;
   - **instance data:** per-proxy typed blocks such as room light rigs or wind phase;
   - **frame streams:** particles and lines.
6. **Instancing.** Adjacent items in one (view, bucket) list with the same mesh, slice, material
   and program merge into one instanced draw. Each instance reads its world matrix and instance
   data from a per-frame instance buffer.
7. **Render commands** gain the operations Part A needs:
   - copy and resolve, stencil state and clip planes;
   - compute dispatch, readback and queries;
   - cube and array textures, and multisample targets.

---

# Part A — Kiln.Render

## A1. Assemblies and ownership

| Assembly | Owns | Never contains |
|---|---|---|
| `Kiln.Render` | `RenderManager`; `RenderScene`; culling; `FrameDrawLists`; bucket, material-type and pass registries; pass-graph compiler; render command lists; VRAM resource manager; shader loader; `IRenderBackend` | any graphics API call, any game concept |
| `Kiln.Render.OpenGL` | `GlRenderBackend : IRenderBackend`; GL object tables; GL state cache; fences | anything above the command list (no scene, no culling, no passes) |
| a game's rendering assembly | registrations (buckets, material types, passes, globals, instance layouts, shaders as files); pass extensions; the material classifier; `IGroupProxy` for imposters | GL calls, render-scene mutation, handles to GPU objects |

`Kiln.Render.OpenGL` references `Kiln.Render` (KR-17).

## A2. Registration

Registration happens once, in a new `IGame.ConfigureRendering(IRenderRegistry r)`. It is called at
composition step 5 (render scene and extraction), after resources and before systems. In a
headless composition the registrations are still made and validated, but no backend is created and
nothing compiles.

```csharp
public interface IRenderRegistry
{
    BucketId          Bucket(string name, BucketSort sort);
    ShaderProgramId   Program(in ShaderProgramDesc desc);
    MaterialTypeId    MaterialType(in MaterialTypeDesc desc);
    GraphResourceId   Resource(in GraphResourceDesc desc);
    void              Pass(in PassDesc desc);
    ViewTag           Tag(string name);                                        // A7
    void              Shadows(int cascades = 1, int resolution = 2048);       // A7; cascades fitted to the main frustum
    GlobalsId<T>      Globals<T>(string shaderBlock) where T : unmanaged;      // A8
    InstanceLayoutId  InstanceData<T>(string shaderBlock) where T : unmanaged; // A8
    StreamId<T>       Stream<T>(string name) where T : unmanaged;              // A8
}
```

- **Names.** Every registered name is namespaced: Kiln's own names start with `kiln.`, and a
  game's with its own prefix, such as `game.`. Duplicate names fail registration.
- **Ids.** Names are resolved to dense integer ids at registration. Nothing on the frame path
  compares strings.
- **Engine registrations.** The engine registers its own entries first:
  - Buckets: `kiln.opaque`, `kiln.transparent`, `kiln.shadowCaster`, `kiln.ui`.
  - Graph resources: `kiln.sceneColor`, `kiln.sceneDepth` (depth and stencil), `kiln.shadowMap`,
    `kiln.backbuffer`.
  - Passes: `kiln.shadowDepth`, `kiln.opaque`, `kiln.transparent`, `kiln.ui`, `kiln.present`,
    `kiln.debugUi`.

  A game can add entries alongside them, but cannot replace them.

## A3. Buckets, culling and sort keys

```csharp
public enum BucketSort : byte
{
    FrontToBack,   // [layer:4][depth:24][material:20][mesh:16]   (spec §7 opaque)
    BackToFront,   // same layout, depth bit-inverted             (spec §7 transparent)
    OrderKey,      // [layer:4][order:32][material:16][mesh:12]   submission order, game-supplied
    StateOnly,     // [layer:4][program:12][material:24][mesh:24] no depth; minimum state change
}
```

**Item emission.** This replaces the spec §7 culling loop body:

```csharp
// for each view, for each proxy that passes the view's frustum and filters (A7):
//   ensure the proxy's DrawNodes exist this frame (unchanged from spec §7)
//   for each slice s:
//     MaterialPassSet set = materials[s].Passes;          // minted with the handle (A4)
//     foreach (var binding in set)                        // at most 4 entries
//       if (view.Requests(binding.Bucket))                // which buckets this view's passes read
//         Append(view, binding.Bucket, new DrawItem(Key(view, binding.Bucket, proxy, s), node));
```

**Changes to spec §7's draw list:**

- A `DrawList` is one (view, bucket) stretch of `Items`. A view owns several contiguous stretches,
  one per bucket it requests.
- Nodes are still stored once per proxy-slice per frame. An item still costs 16 bytes per bucket
  it appears in.
- A view requests the buckets read by the passes that run for it. That set is computed once from
  the compiled graph, per view kind.

**`OrderKey`** comes from a new `Renderable.Order` field. It is a game-defined `uint`, opaque to
Kiln, and only buckets with `BucketSort.OrderKey` read it. Sorting stays stable (spec §7
invariant), so equal keys keep the order culling emitted them in.

## A4. Material types

The spec §8 material template names a `ShaderId` and a `RasterState`. Here it names a material
type instead. The template keeps its textures and parameters; the type supplies the program and
raster state for each bucket.

```csharp
public sealed record MaterialTypeDesc(
    string                Name,
    ParamBlockLayout      Params,      // shader block name + byte size; template defaults fill it
    TextureSlotLayout     Textures,    // slot names, dimension (2D/array/cube), sampler description
    IMaterialClassifier   Classifier); // extension, see below

public readonly record struct MaterialPassBinding(
    BucketId Bucket, ShaderProgramId Program, RasterState Raster, ShaderVariant Variant = default);

public interface IMaterialClassifier      // extension; called by the Resources module
{
    // Pure, deterministic, any thread. Called once when a MaterialHandle is minted.
    void Classify(in MaterialDescription material, ref MaterialPassSet passes);
}

readonly record struct MaterialTemplate(           // spec §8, revised
    MaterialTypeId Type, TextureSlots Textures, MaterialParams Defaults);
```

- **`MaterialPassSet`** holds up to four bindings and is stored with the material handle.
- **Same item, several buckets.** One material can draw an item in more than one bucket. A terrain
  material is drawn in `kiln.opaque`, in `game.terrainFog` and in `kiln.shadowCaster`.
- **Determinism.** The classifier sees only the material description, so equal descriptions get
  equal pass sets. This keeps spec §8's rule that instances composing to identical state collapse
  to one handle.
  - Texture presence counts only as authored in the description, known when the handle is
    minted. Streaming residency never changes a material's pass set (D058).
- **`RasterState`** is a value type: blend, depth test and write, stencil, cull, winding,
  alpha-to-coverage, colour mask and depth bias. It never leaks between draws (spec §8 invariant).
- **`ShaderVariant`** is a small set of defines that selects a permutation of the program (A10).

## A5. Passes

```csharp
public enum PassSlot : byte
{
    Prepare,            // compute before any drawing (skinning)
    Shadows,
    Offscreen,          // views that render into their own targets (previews, reflections)
    Environment,        // sky, probes; main target, before opaque
    Opaque,
    AfterOpaque,        // tails and fixups that read or modify the opaque result
    Transparent,
    Overlay,            // world overlays drawn after the transparent scene
    Ui,
    Present,            // post-process into the backbuffer
    Debug,
}

public sealed record PassDesc(
    string                     Name,
    PassSlot                   Slot,
    PassBody                   Body,
    ViewSelector               Views,       // view kinds (and optional game view tags) it runs for
    IReadOnlyList<ResourceUse> Uses,
    IReadOnlyList<string>?     After  = null,
    IReadOnlyList<string>?     Before = null,
    PassFlags                  Flags  = PassFlags.None);

[Flags] public enum PassFlags { None = 0, SkipWhenBucketsEmpty = 1 }

public readonly record struct ResourceUse(
    GraphResourceId Resource, Access Access, LoadOp Load = LoadOp.Load, ClearValue Clear = default);

public abstract record PassBody;
public sealed record DrawBucketBody(BucketId Bucket, GraphResourceId? ColorTarget = null,
    GraphResourceId? DepthTarget = null) : PassBody;          // each item's own binding for Bucket
public sealed record FullScreenBody(ShaderProgramId Program, RasterState Raster) : PassBody;
public sealed record CopyBody(GraphResourceId Source, GraphResourceId Destination) : PassBody; // resolves MSAA
public sealed record ExtensionBody(IRenderPassExtension Extension) : PassBody;
```

**Compilation.** This runs once at startup and again whenever the registrations or backend
capabilities change.

1. Group passes by `Slot`, in enum order.
2. Within a slot, sort topologically by `After`/`Before` and by resource hazards: a pass that
   reads X follows every same-slot pass that writes X and was registered before it. Ties are
   broken by registration order. This keeps spec §8's "passes are ordered data, registered" and
   the result is deterministic.
3. Reject a cycle, a read with no producer, a write to `kiln.backbuffer` outside `Present` or
   `Debug`, or an `After` that names a pass in a later slot. No pass can select `Auxiliary`
   views: `ViewKindMask` has no member for them (§A16).
4. Record which buckets each view kind requests. This feeds A3.

**Per-frame culling.** These steps run on the render thread, before recording. They are cheap
because they only flip flags.

- A pass flagged `SkipWhenBucketsEmpty` is skipped when every bucket it draws is empty in every
  view it runs for.
- An extension is skipped when `ShouldRun` returns false.
- A pass whose writes are read only by skipped passes is skipped too. Copies are the usual case.
- Skipped passes are counted in diagnostics (A15) and never replaced by a substitute.

### Extensions

An extension is game code that runs on the render thread under the module's terms (spec §0
vocabulary). It receives a restricted context. It has no `World`, no services and no access to
other passes' state.

```csharp
public interface IRenderPassExtension
{
    void Setup(PassSetupContext setup);               // once: persistent targets, programs, meshes
    bool ShouldRun(in PassFrameContext frame);        // e.g. a refresh schedule
    void Record(ref PassRecordContext ctx);           // record commands for this frame
    void Teardown(PassSetupContext setup);
}

public ref struct PassRecordContext
{
    public PassFrameContext Frame { get; }            // frame index, time, globals, bucket emptiness
    public ReadOnlySpan<ViewInfo> Views { get; }      // the scheduled views this pass runs for
    public ref readonly T Globals<T>(GlobalsId<T> id, in ViewInfo view) where T : unmanaged; // A8, view scope
    public ReadOnlySpan<T> Stream<T>(StreamId<T> id) where T : unmanaged;       // A8
    public DrawListView Items(in ViewInfo view, BucketId bucket);               // a scheduled view's list
    public DrawListView Cull(in ViewInfo view, BucketId bucket);                // an auxiliary view's list
    public RenderTargetHandle Target(GraphResourceId resource);
    public TextureHandle Texture(GraphResourceId resource);                     // sampled view of a graph resource
    public CommandRecorder Commands { get; }          // A9
    public void DrawItems(DrawListView list, in DrawOverrides overrides = default); // bindings + overrides
    public IResourceUpdates Resources { get; }        // queued UpdateTexture / UpdateMesh (next resource phase)
    public JobHandle Schedule(IRenderJob job);        // CPU work off the render thread (KR-14)
    public bool TryTakeReadback(ReadbackToken token, out ReadOnlySpan<byte> bytes); // A9
    public bool TryTakeQuery(QueryToken token, out ulong value);                 // A9
}
```

**`DrawOverrides`** change how items are drawn without changing their materials: a program swap
(a stencil stamp or depth-only program), a raster override (stencil test, depth write, colour
mask), a scissor rectangle and a stencil reference. Targets are not overridden: the extension
opens its own pass with `Commands.BeginPass`. Clip plane and winding come from the view.

A reflection redraws the scene by drawing the same buckets for a reflected `Auxiliary` view. It
never builds a second scene.

**Auxiliary views.** An extension builds a `ViewInfo` with `Kind = ViewKind.Auxiliary`, usually
with `ViewInfo.Reflect` or `ViewInfo.CubeFace` (§A16), and calls `Cull` once per bucket it draws.

- `Cull` culls that view against the render scene at that point in the frame. It reuses the
  frame's nodes and appends items to `FrameDrawLists` like any other view, so spec §7's
  invariants hold.
- A second `Cull` of the same view and bucket in one frame returns the same list.
- Kiln never schedules an auxiliary view, and no pass's `ViewSelector` can select one.

## A6. Graph resources

```csharp
public sealed record GraphResourceDesc(
    string Name, GraphResourceKind Kind,        // Color, Depth, DepthStencil, ColorCube, DepthArray
    SizeRule Size,                              // ViewRelative(scale) | Fixed(w, h)
    PixelFormat Format, int Samples = 1, int Mips = 1, int Layers = 1,
    Lifetime Lifetime = Lifetime.Transient);    // Transient | Persistent
```

- **Transient.** Allocated per frame from a pool keyed by description. Two transients whose
  lifetimes in the compiled order do not overlap may share memory. A transient never holds data
  across frames.
- **Persistent.** Owned by its writing pass, created at first use, and kept across frames. It is
  released through deferred release (spec §8) when its pass is torn down or when its size rule
  changes. Static shadow caches, environment cubes and probe cubes are persistent.
- **Sampling from outside the pass graph.** A graph resource that a material, the UI or a
  readback samples is exposed as a `TextureHandle` (offscreen views, A7).
- **Hazards.** Barriers and layout transitions for every resource use are the backend's job (A12),
  derived from the declared uses. OpenGL needs none beyond `glMemoryBarrier` after compute.

## A7. Views

`ViewKind` keeps spec §7's three values and adds `Auxiliary`:

| Kind | Created by | Scheduled by Kiln | Camera | Example |
|---|---|---|---|---|
| `Main` | the published `Camera` (spec §7, KR-16) | yes | the batch's camera | the game view |
| `ShadowCascade` | the renderer, fitted to the main frustum (spec §7); count and resolution from `IRenderRegistry.Shadows` | yes | light view and projection | the sun shadow |
| `Offscreen` | the simulation: an entity with a `Camera` and an `OffscreenView` component (§A16) | yes | that entity's camera | portraits, thumbnails, catalog preview |
| `Auxiliary` | an extension, while recording (A5) | **no**: the extension culls and draws it | built by the extension, usually with `ViewInfo.Reflect` or `ViewInfo.CubeFace` | mirrors, a pool reflection, probe cube faces |

`Offscreen` means a view whose result is a texture used elsewhere. `Auxiliary` means a view that
exists only to feed the pass that made it, whatever its target. A mirror's auxiliary view draws
into the main target through the stencil.

**Additions to `ViewInfo`.** The full definition is in §A16.

- `Tag`: a registered `ViewTag`, for example `game.portrait`. Passes select offscreen views by tag.
- `Visibility`: the `VisibilityMask` this view draws. It is matched against
  `Renderable.Visibility`. A portrait draws only its preview subject.
- `ClipPlane` and `FlipWinding`: for reflections, on any view kind.
- `Globals`: a `GlobalsScope`. Globals published in that scope replace the frame's values for
  this view. A catalog preview uses its own default sun instead of the world's light.

**Culling filters.** These are in addition to the frustum test:

- group detail (spec §6);
- the visibility mask;
- per-slice visibility (`Renderable.SliceMask`, A8);
- an optional per-slice **visible half-space**. A slice with a plane is culled when the view's
  camera is on the plane's back side.

**Offscreen results** become `TextureHandle`s that materials and the UI can sample. Completion is
reported on the render→sim feedback channel (spec §2, "completed offscreen renders").

## A8. Data from the simulation: globals, instance data, streams, dynamic geometry

All three shapes below travel on the `SceneDeltaBatch` and are immutable once published (spec §2).

```csharp
// Render globals: per-frame typed blocks, bound to programs as the named shader block (set 0,
// A10). The newest value is used. A non-default scope publishes per-view overrides (A7).
batch.SetGlobals(GlobalsId<T> id, in T value, GlobalsScope scope = default);

// Renderable (spec §6, revised; full definition in §A16): Order, Visibility, SliceMask and
// Instance are new. Instance carries a per-proxy typed block, delivered as a SceneDelta.

// Frame streams: pooled arrays of game structs for one frame (particles, lines). The consumer
// returns them to the pool when the frame completes (spec §2 invariant).
batch.Stream(StreamId<T> id).Append(in T item);
```

- **Instance data versus material parameters.**
  - Instance data is for values that vary per object and change often, such as light rig
    indices, a wind phase or a fade timer.
  - Values that define a distinct appearance stay in the material description (spec §8).
  - Instance data never takes part in material hashing or bucket membership.
- **Dynamic geometry (KR-20).** `IResourceSystem.UpdateMesh(MeshHandle, MeshRange, ReadOnlySpan<byte>)`
  queues a partial vertex rewrite for an existing handle. The rewrite applies in the resource phase
  of the next frame. A ring of versions keeps frames in flight valid.
- **Dynamic textures.** `IResourceSystem.UpdateTexture(TextureHandle, …)` works the same way. It
  serves video frames and small data textures.
- **Residency-gated swaps.** When a `SetMaterial` or mesh change names handles that are not yet
  resident, `RenderScene.Apply` keeps drawing the proxy's previous mesh and materials. It switches
  when every new handle is resident. A proxy is never drawn half-built.

## A9. Render commands

Render commands are recorded into a `RenderCommandList`. The list is a pooled arena of fixed-size,
blittable 64-byte records (op plus payload), with a side arena for constant bytes. Steady state
allocates nothing. The full vocabulary:

| Group | Commands |
|---|---|
| Resources (resource phase only) | `CreateBuffer`, `UploadBuffer`, `CreateTexture` (2D, array, cube; mips; samples), `UploadTexture`, `GenerateMips`, `CreateSampler`, `CreateProgram`, `CreateRenderTarget`, `UpdateBufferRange`, `Destroy*` |
| Passes | `BeginPass(target set, load/store ops, clears)`, `EndPass`, `SetViewport`, `SetScissor`, `SetStencilReference`, `SetClipPlane` |
| State | `BindPipeline(program, raster state, vertex layout, target formats)`, `BindConstants(set, arena range)`, `BindTextures(set, handles + samplers)`, `BindVertexBuffers`, `BindIndexBuffer` |
| Draw | `DrawIndexed(indexCount, firstIndex, baseVertex, instanceCount, firstInstance)`, `DrawIndexedIndirect(buffer, offset, count, stride)`, `Draw` |
| Compute | `BindComputePipeline`, `Dispatch(x, y, z)`, `Barrier(kind)` |
| Transfer | `CopyTexture(src, dst, region)` (colour or depth), `ResolveTexture`, `BlitScaled`, `Readback(src, token)` |
| Queries | `Timestamp(label)`, `BeginOcclusionQuery(id)`, `EndOcclusionQuery(id)` |
| Debug | `PushMarker(name)`, `PopMarker` |

- **Order within a frame:** resource commands, then pass commands (spec §8). A backend never sees
  a resource creation inside a pass.
- **Handles, not GPU objects.** Commands name `MeshHandle`, `TextureHandle`, `RenderTargetHandle`,
  `ShaderProgramId` and the VRAM manager's buffer ids. The backend maps them to native objects.
- **Readbacks complete later.** A readback is delivered after its frame's completion signal.
  `TryTakeReadback` returns it then. The render thread never waits for the GPU.

## A10. Shaders

- **Files.** Programs are files in the game's or engine's asset tree, loaded through
  `IResourceProvider` (spec §3). They are never strings in code.

  ```csharp
  public sealed record ShaderProgramDesc(string Name, ResourceId? Vertex, ResourceId? Fragment,
      ResourceId? Compute = null, IReadOnlyDictionary<string, string>? Defines = null,
      IReadOnlyList<string>? Keywords = null);  // up to 64; ShaderVariant bits select them
  ```

  A graphics program names a vertex and a fragment file. A compute program names only a compute
  file.
- **Includes.** `#include "path"` is resolved by Kiln's shader loader before compilation. The
  composed source plus defines is the program's identity, hashed with SHA-256. Insertion anchors
  generated from C# are not allowed.
- **Variants.** A `ShaderVariant` (A4) adds defines and is compiled on first use. It can be
  prewarmed from a manifest the game ships.
- **Binding convention.** Fixed by frequency of change, identical on every backend:

  | Set | Frequency | Contents |
  |---|---|---|
  | 0 | frame / view | `kiln.View` (matrices, camera, viewport, clip plane), all registered globals blocks |
  | 1 | pass | pass constants, pass-declared graph inputs (scene-colour copy, shadow map, cubes) |
  | 2 | material | the material type's param block, its texture slots |
  | 3 | draw | instance buffer access (world matrix, instance block) |

  On GL, sets map to uniform-block binding ranges and texture-unit ranges. The ranges are computed
  per program from the reflected interface.
- **Interface check.** At compile time, Kiln reflects each program and checks it against the
  material type's param layout, texture slots and the globals blocks it names. A mismatch fails
  loudly at startup.
- **Caches.** GL keeps a program-binary cache keyed by composed-source hash and driver identity.
  A Vulkan backend would keep a SPIR-V pack and a pipeline cache keyed the same way.

## A11. VRAM resource manager and uploads

These rules restate spec §3 and §8, plus what Part A needs:

- **Content-keyed handles.** Textures are keyed by content, not by sampler: samplers belong to the
  material type's texture slot. GL uses sampler objects, so one texture serves any sampler state.
  A slot's `ColorSpace` (§A16) selects a linear or sRGB view of the same content. On a backend
  that cannot alias the two views, the VRAM manager keeps one image per colour space.
- **Budgeted uploads.** `DrainUploads(budget)` runs in the resource phase. Large meshes upload in
  slices across frames, and a handle becomes resident only when its last slice is done.
- **Staging.** Each backend keeps a persistently mapped upload ring per frame in flight.
- **Composers (spec §8, `ITextureComposer`).** A composer runs in the resource phase. Its GPU
  path records into a `CommandRecorder` restricted to transfer, draw-to-target and compute.
- **Deferred release (spec §8).** `Release` bumps the generation now. The GPU object is destroyed
  after the frame index it was retired at has completed. Transient graph resources and frame
  arenas return to their pools on the same signal.

## A12. `IRenderBackend`

```csharp
public interface IRenderBackend : IDisposable
{
    RenderBackendCaps Caps { get; }        // limits, features (bindless, base instance, a2c, compute)
    int  FramesInFlight { get; }
    long CompletedFrame();                 // polls fences; never blocks
    void Execute(RenderCommandList commands, in FrameSubmitInfo frame); // resource phase + passes
    void Present();
    bool TryReadback(ReadbackToken token, out ReadOnlySpan<byte> bytes);
}
```

- The backend owns native object tables indexed by the VRAM manager's ids, a state cache that
  elides redundant binds, and the frame's completion objects.
- The backend derives barriers from `BeginPass` load/store ops and from transfer and compute
  commands.
- The backend knows nothing about buckets, passes or views (spec §8 invariant).

## A13. `Kiln.Render.OpenGL`

Kiln's host opens a GL 4.5 context, so the backend can rely on these:

| Concern | GL mechanism |
|---|---|
| Resource creation | direct state access (`glCreate*`, `glNamedBufferStorage`, `glTextureStorage*`) |
| Staging and constants | persistent, coherent mapped ring per frame in flight (`GL_MAP_PERSISTENT_BIT`); `BindConstants` → `glBindBufferRange` |
| Frame completion | one `glFenceSync` per frame; `CompletedFrame` polls with `glClientWaitSync(0)` |
| Passes | framebuffer objects cached by attachment set; clears via `glClearNamedFramebuffer*`; `LoadOp.DontCare` → `glInvalidateNamedFramebufferData` |
| Copy and resolve | `glBlitNamedFramebuffer` (resolve, scaled), `glCopyImageSubData` (same size) |
| Instancing | `glDrawElementsInstancedBaseVertexBaseInstance`; instance buffer read through per-instance attributes (divisor 1) offset by base instance |
| Indirect | `glMultiDrawElementsIndirect` when `Caps.Indirect` |
| Bindless | optional, behind `Caps.Bindless` (`GL_ARB_bindless_texture`); never required |
| Readback | pixel buffer object plus that frame's fence |
| Queries | `glQueryCounter` (timestamps), `GL_ANY_SAMPLES_PASSED` (occlusion) |
| Clip planes | `gl_ClipDistance[0]` plus `glEnable(GL_CLIP_DISTANCE0)` |
| Debug | `GL_KHR_debug` markers and an error callback in debug builds |

The GL backend is single-threaded on the render thread. Command lists may be built in parallel
per pass, but they execute serially.

## A14. Instancing

- **Merge rule.** After sorting, the executor merges a run of adjacent items in one (view, bucket)
  list into one `DrawIndexed` with `instanceCount > 1` when all of these are equal:
  - mesh;
  - slice;
  - material;
  - pass binding;
  - instance layout.
- **Instance buffer.** Each merged item writes its world matrix and instance block
  into the frame's instance buffer. The sort key already puts material before mesh, so runs form
  without extra work. Items with `BucketSort.OrderKey` merge only when they are adjacent in order.
- **Precision.** World matrices are written camera-relative: the camera position is subtracted on
  the CPU before writing. This keeps float precision across a large world without a global
  normalization.
- **Indirect form.** With `Caps.Indirect`, runs within a bucket can become one
  `DrawIndexedIndirect`. This is an optimization behind the same contract.

## A15. Diagnostics (KR-23)

- Every executed pass is wrapped in a debug marker and a timestamp pair automatically. CPU record
  time and GPU time are reported per pass name.
- Skips are counted per pass and per reason.
- Frame capture records the command list and the backbuffer. It can also target any graph
  resource by name.

## A16. Type reference

Every type this spec introduces or revises. It also defines the types that spec §6–§8 use without
defining: `RenderTargetHandle`, `Viewport`, `BoundingSphere`, `Frustum`, `RenderLayer`,
`MaterialSet`, `TextureSlots`, `MaterialParams` and `RasterState`. Types that spec §1–§8 define and this spec
uses unchanged are not repeated: `MeshHandle`, `MaterialHandle`, `TextureHandle`, `ResourceId`,
`MeshData`, `MeshSlice`, `MaterialDescription`, `DrawNode`, `DrawItem`, `FrameDrawLists`,
`SceneDeltaBatch`, `RenderFlags` and `RealTime`. `Vector3`, `Vector4`, `Matrix4x4` and `Plane`
are `System.Numerics`.

### Ids and handles

```csharp
// Dense registration ids (A2). Value 0 is "none" wherever an id is optional.
public readonly record struct BucketId(ushort Value);
public readonly record struct ShaderProgramId(ushort Value);
public readonly record struct MaterialTypeId(ushort Value);
public readonly record struct GraphResourceId(ushort Value);
public readonly record struct InstanceLayoutId(ushort Value);
public readonly record struct ViewTag(ushort Value);                 // 0 = untagged
public readonly record struct GlobalsId<T>(ushort Value) where T : unmanaged;
public readonly record struct StreamId<T>(ushort Value) where T : unmanaged;

// Render target handle, used by spec §7's ViewInfo but not defined there. Same encoding as the
// spec §3 handles (index:24 | generation:8). Default = the backbuffer.
public readonly record struct RenderTargetHandle(uint Value);

// Per-frame tokens for results that arrive after a frame completes (A9).
public readonly record struct ReadbackToken(ulong Value);
public readonly record struct QueryToken(ulong Value);

// A scope for render globals (A8). 0 = the frame; other values are allocated by the simulation,
// one per offscreen view that overrides globals.
public readonly record struct GlobalsScope(ushort Value);
```

### Views

```csharp
public enum ViewKind : byte { Main, ShadowCascade, Offscreen, Auxiliary }

[Flags] public enum ViewKindMask : byte                // no member for Auxiliary (A5, A7)
{ Main = 1, ShadowCascade = 2, Offscreen = 4 }

[Flags] public enum VisibilityMask : uint { None = 0, World = 1, All = uint.MaxValue }
// Bits 1–31 are game-defined. Kiln reserves only bit 0 (World), the default for every
// Renderable and every Main and ShadowCascade view.

public readonly record struct Viewport(int X, int Y, int Width, int Height); // 0×0 = whole target

// Spec §7's ViewInfo, revised. The first five fields are spec §7's.
public readonly record struct ViewInfo(
    Matrix4x4          ViewMatrix,
    Matrix4x4          Projection,
    RenderTargetHandle Target,
    Viewport           Viewport,
    ViewKind           Kind,
    ViewTag            Tag         = default,
    VisibilityMask     Visibility  = VisibilityMask.World,
    Plane?             ClipPlane   = null,     // world space; fragments behind it are clipped
    bool               FlipWinding = false,    // reflections reverse triangle winding
    GlobalsScope       Globals     = default)
{
    // Derived once when the view is built; culling and sort keys read these. Spec §7's culling
    // loop already reads View.Frustum.
    public Vector3 CameraPosition { get; }
    public Frustum Frustum { get; }

    // Mirror the parent's camera through a world-space plane. Sets ClipPlane to the plane,
    // inverts FlipWinding and sets Kind = Auxiliary. Target, viewport, tag, visibility and
    // globals scope are the parent's; change them with `with`.
    public static ViewInfo Reflect(in ViewInfo parent, Plane plane);

    // One face of a cube capture at origin: 90° field of view, square viewport of the given size.
    // Kind = Auxiliary.
    public static ViewInfo CubeFace(Vector3 origin, CubeFace face, float near, float far,
        RenderTargetHandle target, int size);
}

public enum CubeFace : byte { PositiveX, NegativeX, PositiveY, NegativeY, PositiveZ, NegativeZ }

// Spec §6 uses BoundingSphere for RenderProxy.WorldBounds without defining it.
public readonly record struct BoundingSphere(Vector3 Center, float Radius);

// Six inward-facing world-space planes, extracted from ViewMatrix × Projection.
public readonly struct Frustum
{
    public Plane Left { get; } public Plane Right { get; } public Plane Bottom { get; }
    public Plane Top { get; }  public Plane Near { get; }  public Plane Far { get; }
    public bool Intersects(in BoundingSphere sphere);
}

// Which scheduled views a pass runs for (A5). Tag = default selects any tag.
public readonly record struct ViewSelector(ViewKindMask Kinds, ViewTag Tag = default);

// Engine component (logic side) that turns an entity with a Camera into an Offscreen view.
public readonly record struct OffscreenView(
    TextureHandle  Output,       // minted by IResourceSystem.RenderTexture(width, height, format)
    int            Samples,      // resolved into Output after the view's passes
    ViewTag        Tag,
    VisibilityMask Visibility,
    GlobalsScope   Globals,
    OffscreenSchedule Schedule,  // EveryFrame | OnRequest
    uint           Request);     // OnRequest: render once each time this value changes;
                                 // completion is reported on the feedback channel (spec §2)
public enum OffscreenSchedule : byte { EveryFrame, OnRequest }
```

### Draw lists

```csharp
// A read-only (view, bucket) stretch of FrameDrawLists. Valid only inside the Record call that
// obtained it.
public readonly ref struct DrawListView
{
    public ViewInfo View { get; }
    public BucketId Bucket { get; }
    public ReadOnlySpan<DrawItem> Items { get; }       // sorted by the bucket's BucketSort
    public ref readonly DrawNode Node(in DrawItem item);
    public bool IsEmpty => Items.IsEmpty;
}

public readonly record struct DrawOverrides(
    ShaderProgramId Program  = default,   // 0 = each item's own program for the list's bucket
    RasterOverride  Raster   = default,
    Rect?           Scissor  = null,
    byte?           StencilReference = null);
// A replacement program must either ignore set 2 (material) or match the interface of every
// item's material type. Kiln checks this when the override is first used.

public readonly record struct Rect(int X, int Y, int Width, int Height);
```

### Raster state

```csharp
public readonly record struct RasterState(
    BlendState     Blend,
    DepthState     Depth,
    StencilState   Stencil         = default,       // disabled
    CullMode       Cull            = CullMode.Back,
    FrontFace      FrontFace       = FrontFace.CounterClockwise,
    ColorWriteMask ColorWrite      = ColorWriteMask.All,
    bool           AlphaToCoverage = false,
    DepthBias      Bias            = default);

public readonly record struct BlendState(bool Enabled,
    BlendFactor SrcColor = BlendFactor.One, BlendFactor DstColor = BlendFactor.Zero, BlendOp ColorOp = BlendOp.Add,
    BlendFactor SrcAlpha = BlendFactor.One, BlendFactor DstAlpha = BlendFactor.Zero, BlendOp AlphaOp = BlendOp.Add);
public readonly record struct DepthState(bool Test, bool Write, CompareOp Compare = CompareOp.Less);
public readonly record struct StencilState(bool Enabled, CompareOp Compare = CompareOp.Always,
    StencilOp Pass = StencilOp.Keep, StencilOp Fail = StencilOp.Keep, StencilOp DepthFail = StencilOp.Keep,
    byte ReadMask = 0xFF, byte WriteMask = 0xFF);   // the reference value is dynamic (A9)
public readonly record struct DepthBias(float Constant, float Slope);

// Overrides only the fields named in Fields; everything else comes from the item's RasterState.
public readonly record struct RasterOverride(RasterFields Fields,
    DepthState Depth = default, StencilState Stencil = default, ColorWriteMask ColorWrite = default,
    CullMode Cull = default);
[Flags] public enum RasterFields : byte { None = 0, Depth = 1, Stencil = 2, ColorWrite = 4, Cull = 8 }

public enum BlendFactor : byte { Zero, One, SrcColor, OneMinusSrcColor, DstColor, OneMinusDstColor,
    SrcAlpha, OneMinusSrcAlpha, DstAlpha, OneMinusDstAlpha, ConstantColor, OneMinusConstantColor }
public enum BlendOp : byte { Add, Subtract, ReverseSubtract, Min, Max }
public enum CompareOp : byte { Never, Less, Equal, LessOrEqual, Greater, NotEqual, GreaterOrEqual, Always }
public enum StencilOp : byte { Keep, Zero, Replace, IncrementClamp, DecrementClamp, Invert, IncrementWrap, DecrementWrap }
public enum CullMode : byte { None, Front, Back }
public enum FrontFace : byte { CounterClockwise, Clockwise }
[Flags] public enum ColorWriteMask : byte { None = 0, R = 1, G = 2, B = 4, A = 8, All = 15 }
```

### Materials

```csharp
public readonly record struct ShaderVariant(ulong Bits);   // bit i = the program's Keywords[i]

// Fixed capacity 4. Add throws on a fifth binding or a second binding for the same bucket.
public struct MaterialPassSet
{
    public int Count { get; }
    public MaterialPassBinding this[int index] { get; }
    public void Add(in MaterialPassBinding binding);
}

public sealed record ParamBlockLayout(string ShaderBlock, int Size,    // Size ≤ 256 bytes
    IReadOnlyList<ParamField> Fields);
public readonly record struct ParamField(string Name, ParamType Type, int Offset);
public enum ParamType : byte { Float, Float2, Float3, Float4, Int, Int2, Int3, Int4, UInt, Float4x4 }

public sealed record TextureSlotLayout(IReadOnlyList<TextureSlotDesc> Slots); // ≤ 20 slots, ≤ Caps
public readonly record struct TextureSlotDesc(
    string Name, TextureDimension Dimension, SamplerDesc Sampler,
    ColorSpace ColorSpace = ColorSpace.Linear,
    bool Optional = false);      // optional + unbound → Kiln's 1×1 neutral texture;
                                 // required + unbound → material minting fails
public enum TextureDimension : byte { Texture2D, Texture2DArray, Cube }
public enum ColorSpace : byte { Linear, Srgb }

public readonly record struct SamplerDesc(
    Filter Min = Filter.Linear, Filter Mag = Filter.Linear, MipFilter Mip = MipFilter.Linear,
    AddressMode U = AddressMode.Repeat, AddressMode V = AddressMode.Repeat, AddressMode W = AddressMode.Repeat,
    float MaxAnisotropy = 1, float MinLod = 0, float MaxLod = 1000, CompareOp? Compare = null);
public enum Filter : byte { Nearest, Linear }
public enum MipFilter : byte { None, Nearest, Linear }
public enum AddressMode : byte { Repeat, MirroredRepeat, ClampToEdge, ClampToBorder }

// Spec §8 names these without defining them. Both are inline value types, so a
// MaterialDescription hashes on its bytes and handles only.
[InlineArray(20)] public struct TextureSlots   { private TextureHandle _slot; }  // by slot index
[InlineArray(64)] public struct MaterialParams { private uint _word; }           // 256 bytes, the param block
```

### Passes and graph resources

```csharp
[Flags] public enum Access : byte { Read = 1, Write = 2, ReadWrite = 3 }
public enum LoadOp : byte { Load, Clear, DontCare }
public readonly record struct ClearValue(Vector4 Color, float Depth = 1, byte Stencil = 0);
// A resource a pass reads is bound at set 1 under its registered name with '.' replaced by '_'
// (game.waterSceneColor → game_waterSceneColor). A resource a pass writes is an attachment.

public enum GraphResourceKind : byte { Color, Depth, DepthStencil, ColorCube, ColorArray, DepthArray }
public enum Lifetime : byte { Transient, Persistent }

public readonly record struct SizeRule(SizeMode Mode, float Scale = 1, int Width = 0, int Height = 0)
{
    public static SizeRule ViewRelative(float scale = 1);   // relative to the main view's target
    public static SizeRule Fixed(int width, int height);
}
public enum SizeMode : byte { ViewRelative, Fixed }

// Backend-neutral formats. A backend lists the ones it supports in RenderBackendCaps.Formats.
public enum PixelFormat : byte { Rgba8, Rgba8Srgb, Bgra8Srgb, Rgba16F, Rgba32F, R11G11B10F,
    R8, R16F, R32F, Rg16F, D24S8, D32F, D32FS8 }

public sealed class PassSetupContext
{
    public RenderBackendCaps Caps { get; }
    public IResourceSystem Resources { get; }          // persistent meshes/textures the pass owns
    public RenderTargetHandle Target(GraphResourceId persistent);
}

public readonly ref struct PassFrameContext
{
    public long FrameIndex { get; }
    public RealTime Time { get; }
    public ReadOnlySpan<ViewInfo> Views { get; }       // the scheduled views this pass runs for
    public ref readonly T Globals<T>(GlobalsId<T> id) where T : unmanaged;   // frame scope
    public bool IsEmpty(BucketId bucket);              // empty in every view this pass runs for
}

// Pass-phase commands (A9). Resource commands are not available here; uploads go through
// PassRecordContext.Resources and apply in the next frame's resource phase.
public ref struct CommandRecorder
{
    public void BeginPass(in PassTargets targets, LoadOp color, LoadOp depth, in ClearValue clear = default);
    public void EndPass();
    public void SetViewport(in Viewport viewport);
    public void SetScissor(in Rect? scissor);
    public void SetStencilReference(byte reference);
    public void BindProgram(ShaderProgramId program, in RasterState raster, ShaderVariant variant = default);
    public void SetPassConstants<T>(in T constants) where T : unmanaged;      // set 1
    public void BindPassTexture(string name, TextureHandle texture, in SamplerDesc sampler); // set 1
    public void DrawMesh(MeshHandle mesh, int slice, in Matrix4x4 world, int instances = 1);
    public void DrawFullScreen();                      // one triangle; uses the bound program
    public void Copy(GraphResourceId source, GraphResourceId destination); // resolves MSAA
    public void GenerateMips(GraphResourceId resource);
    public ReadbackToken Readback(GraphResourceId source, int mip = 0, int layer = 0);
    public void Dispatch(ShaderProgramId compute, int x, int y, int z);
    public QueryToken BeginOcclusionQuery();
    public void EndOcclusionQuery(QueryToken token);
}

public readonly record struct PassTargets(
    RenderTargetHandle Color, RenderTargetHandle Depth = default,
    int Layer = -1,              // a cube face or array layer; -1 = all / not layered
    int Mip = 0);
```

### Data from the simulation

```csharp
// Spec §6's Renderable, revised. The first four fields are spec §6's.
public readonly record struct Renderable(
    MeshHandle     Mesh,
    MaterialSet    Materials,                   // one MaterialHandle per mesh slot (spec §8)
    RenderLayer    Layer,                       // spec §7 sort-key layer, 0–15
    RenderFlags    Flags,
    uint           Order      = 0,              // A3 OrderKey
    VisibilityMask Visibility = VisibilityMask.World,
    ulong          SliceMask  = ulong.MaxValue, // bit s = slice s drawn; slices ≥ 64 always drawn
    InstanceBlock  Instance   = default);

// Spec §6 and §7 use these without defining them.
public readonly record struct RenderLayer(byte Value);   // 0–15: the sort key's 4-bit layer field
[InlineArray(16)] public struct MaterialSet { private MaterialHandle _slot; }  // by mesh material slot

// Per-proxy instance data: a registered layout and up to 64 bytes.
public readonly struct InstanceBlock
{
    public InstanceLayoutId Layout { get; }
    public static InstanceBlock From<T>(InstanceLayoutId layout, in T value) where T : unmanaged; // sizeof(T) ≤ 64
}

// KR-20: a partial rewrite of one vertex stream of an existing mesh.
public readonly record struct MeshRange(MeshStream Stream, int FirstVertex, int VertexCount);
public enum MeshStream : byte { Positions, Normals, Uvs, Tangents, Colors }

public interface IResourceUpdates                      // queued; applied in the next resource phase
{
    void UpdateMesh(MeshHandle mesh, in MeshRange range, ReadOnlySpan<byte> data);
    void UpdateTexture(TextureHandle texture, int mip, int layer, ReadOnlySpan<byte> data);
}

// Additions to spec §3's IResourceSystem. It implements IResourceUpdates for any thread; updates
// are queued and applied in the next resource phase (A8).
public interface IResourceSystem : IResourceUpdates
{
    // ...spec §3 members unchanged...
    TextureHandle RenderTexture(int width, int height, PixelFormat format);   // an OffscreenView output
    TextureHandle Texture(in TextureDesc desc);                               // empty, content set by UpdateTexture
}
public readonly record struct TextureDesc(TextureDimension Dimension, int Width, int Height,
    PixelFormat Format, int Mips = 1, int Layers = 1);
```

`RenderCommandList` is Kiln-internal. A9 describes its contract: fixed 64-byte records plus a
constant arena, pooled per frame in flight. Its record layout is not part of the API.
`IGroupProxy` belongs to KR-15 and is not specified here.

```csharp
// CPU work an extension hands to a worker. Execute must not touch render-thread state; results
// go into the job's own fields and are read after JobHandle.IsCompleted.
public interface IRenderJob { void Execute(); }
public readonly struct JobHandle { public bool IsCompleted { get; } }
```

### Backend

```csharp
public readonly record struct FrameSubmitInfo(long FrameIndex, RealTime Time, bool Present);

public sealed record RenderBackendCaps(
    int MaxTextureSize, int MaxSamples, int MaxFragmentSamplers, int MaxUniformBlockSize,
    int MaxClipDistances, IReadOnlySet<PixelFormat> Formats,
    bool BaseInstance, bool Indirect, bool Bindless, bool AlphaToCoverage, bool Compute,
    bool TimestampQueries, bool OcclusionQueries);
```

---

# Part C — Order of work, spec edits, decision inputs

## C1. Build order

Each step has a gate tested inside Kiln with a synthetic scene.

| Step | Delivers | Gate |
|---|---|---|
| K1 | `RenderCommandList`, `IRenderBackend`, `GlRenderBackend` (resources, passes, draws, fences); `Kiln.Render.OpenGL` → `Kiln.Render` reference | a triangle and a textured mesh drawn only through commands; zero GL calls outside `Kiln.Render.OpenGL` |
| K2 | VRAM manager: handles, generations, budgeted uploads, deferred release, residency-gated swaps | release-while-in-flight test; upload budget held under a synthetic burst |
| K3 | `RenderScene`, culling, buckets and sort modes, `FrameDrawLists` with (view, bucket) stretches | allocation-free steady state; stable `OrderKey` ordering test |
| K4 | registries, material types and classifier, pass compiler, engine passes (`shadowDepth`, `opaque`, `transparent`, `present`), shader loader with includes and reflection | compile errors for cycles and missing producers; a shadowed scene renders |
| K5 | globals, instance data, streams, instancing merge | instanced draw count equals unique (mesh, material) runs |
| K6 | extensions, graph resources (transient and persistent), copy and resolve, auxiliary views (`Cull`, `Reflect`, `CubeFace`), clip planes and raster overrides | a reflection extension and a scene-copy consumer in the sample |
| K7 | offscreen views (`OffscreenView`, tags, visibility mask, globals scopes), readback, compute, occlusion and timestamp queries | an offscreen view sampled by a material; readback after fence |
| K8 | per-pass diagnostics, frame capture by resource name (KR-23) | per-pass timing report; any graph resource can be dumped by name |

## C2. Proposed edits to the spec and the register

Each is made in its own reviewed change, not by this document.

**`ENGINE_FROM_SCRATCH.md`:**

- §3: add `RenderTexture`, `Texture(in TextureDesc)` and the `IResourceUpdates` members
  (`UpdateMesh`, `UpdateTexture`) to `IResourceSystem` (§A16).
- §6: add `Order`, `Visibility`, `SliceMask` and `Instance` to `Renderable`; define
  `RenderLayer`, `MaterialSet` and `BoundingSphere`; add residency-gated application of mesh and
  material changes.
- §7:
  - change `DrawList` to a (view, bucket) stretch;
  - add `BucketSort`;
  - add `ViewInfo` fields `Tag`, `Visibility`, `ClipPlane`, `FlipWinding`, `Globals` (§A16), and define `RenderTargetHandle`, `Viewport` and `Frustum`;
  - add `IRenderRegistry.Shadows` (cascade count and resolution; cascades stay fitted);
  - add the `Auxiliary` view kind, `ViewInfo.Reflect` and `ViewInfo.CubeFace`;
  - add per-slice half-space culling;
  - settle the instancing design (D042) with A14.
- §8:
  - templates name a material type;
  - add pass slots, bodies, resource uses and the compiler;
  - add graph resources;
  - extend the command vocabulary (A9);
  - add the binding convention (A10).
- §2 / glossary: "No game code runs here" (render thread) becomes "no game systems or services run
  here; render extensions registered through `ConfigureRendering` do, under the module's terms".
  This matches spec §0's vocabulary, which already lists render passes and materials as Rendering
  extensions.

**KR register, new entries:**

| KR | Capability | Step |
|---|---|---|
| KR-29 | Render globals, per-proxy instance data and frame streams on the scene delta batch (A8) | K5 |
| KR-30 | Graph resources (transient and persistent), copy and resolve passes, pass culling (A5, A6) | K6 |
| KR-31 | Render extensions on the render thread with `PassRecordContext`, auxiliary views, lazy culling (A5) | K6 |
| KR-32 | Per-view LOD selection from a mesh LOD table | — |
| KR-33 | Residency-gated mesh and material swaps (A8) | K2 |

**KR-18** is answered by A2–A6. **KR-17's** command list is extended by A9.

## C3. Decision inputs

Render extensions run on the render thread with a restricted context (D044, A5). The §2/glossary
wording edit in C2 follows from it.

| Decision | Options | Inputs |
|---|---|---|
| D055 Opaque sort | `FrontToBack` with layer bits for ordered coplanar classes, or `OrderKey` everywhere | measure both on the K3 sample scene; keep the faster one that draws correctly |
| D057 Instance block size | 64 bytes inline, or a separate per-proxy buffer | a tint, a few light indices and a few animation scalars fit in 64 bytes. Decide at K5 against the sample's instance data |
| D058 Whether classification depends on texture availability | authored presence, or current residency | authored presence, known at mint; residency never changes classification (A4) |
| D059 GL capability floor | 4.5 core (`KilnHost` today), with optional bindless and indirect | base instance and DSA require 4.5; nothing in Part A needs more |

## C4. Non-goals

- `Kiln.Render.Vulkan`.
- Picking, the 2D UI API (KR-22) and audio.
