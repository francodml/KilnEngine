# Kiln Render Passes — Review Notes

Companion to `KILN_RENDER_PASSES_SPEC.md`. It details decisions the spec made without a
discussion, D045 to D054 in the ledger (`.claude/context/decisions.md`). For each one: what it
decides, where it came from, what was chosen and why, the alternatives, and what to check. Once a
decision is accepted or changed, the ledger records the outcome, the spec reflects it, and its
section here is deleted.

| Decision | Prompted by | Spec sections |
|---|---|---|
| D045 `Derived` view kind retired; `Auxiliary` added | your question: does a derived view need its own type? (§1 below) | header, §0, A5, A7, C1 K6, C2, KR-31 |
| D046 Shadow view named `ShadowCascade`, as in spec §7 | you found `ViewInfo` in spec §7, which showed that A7 used different names (§2) | A7 |
| D045 `ViewInfo.Reflect` / `ViewInfo.CubeFace` replace `DeriveView` | follows from §1 | A5, A16 |
| D047–D054 (§3–§10 below) | writing A16, the type reference: each type needed a concrete shape, and some shapes forced a choice | A2, A7, A8, A10, A11, A16, C2 |

---

## 1. `Auxiliary` replaces derived views (D045)

**Decides.** How the spec names views that an extension creates while recording: mirror
reflections, the pool reflection and probe cube faces.

**Where it came from.** Your question, "do we need a whole view type for derived views?" Looking
at what actually set them apart, the difference was never the view itself. The only real
difference is that Kiln does not schedule them: the extension culls and draws them. Clip plane
and winding are useful on any view.

**Chosen.**
- One enum value, `ViewKind.Auxiliary` (your name). It is not a separate type.
- Clip plane and winding become plain `ViewInfo` fields.
- Two camera helpers build these views.
- `ViewKindMask` has no `Auxiliary` member, so no pass can be scheduled for one. The rule is
  structural, not a check someone has to remember.

**Alternatives.** Use `Offscreen` for these views. You rejected that: offscreen should mean "a
result used elsewhere", and a mirror draws into the main target.

**Check.** That nothing in A5/A7 still implies auxiliary views are scheduled.

## 2. Shadow view naming (D046)

**Decides.** The shadow view kind is `ShadowCascade`, as in spec §7, even when there is a single
cascade.

**Where it came from.** After you found `ViewInfo` in spec §7, I compared it with A7. A7 used
`Shadow` and `Derived`, neither of which exists in §7.

**Chosen.** Keep §7's name. A single shadow view is the one-cascade case, so it needs no new kind.

**Check.** Whether "cascade" reads oddly for a single shadow view. A rename would be a §7 change.

## 3. `VisibilityMask`, separate from `RenderLayer` (D047)

**Decides.** How a view chooses what it draws. For example, a portrait draws only its preview
subject.

**Where it came from.** A7 said views carry a "layer mask" over render layers. When I wrote the
`RenderLayer` definition, I checked spec §7's sort key: `[layer:4][depth:24]…`. `RenderLayer` is
the 4-bit sort-order field. One field cannot do both jobs:
- a portrait subject would have to change its sort layer to be filtered;
- 16 values are too few for filtering.

**Chosen.** A separate 32-bit `VisibilityMask` on `Renderable` and on `ViewInfo`. Bit 0 is
`World`: Kiln reserves it as the default for every renderable and for every `Main` and
`ShadowCascade` view. Bits 1–31 belong to the game.

**Alternatives.**
- Filter offscreen views by entity group (`EntityGroup`). Preview subjects would then live in
  their own group. That ties rendering to grouping, so I rejected it.
- Give each offscreen view an explicit entity list. That costs a lookup per proxy per view.


## 4. `GlobalsScope` replaces `GlobalsOverride` (D048)

**Decides.** How a view gets different render globals. An item preview or a portrait is often lit
by its own light rig, not the world's.

**Where it came from.** A7 named a `GlobalsOverride` field but nothing defined it. Defining it
raised a question: where do the override values come from? The render thread holds no game
state, so the simulation has to publish them, like every other global.

**Chosen.**
- `batch.SetGlobals(id, value, scope)`.
- An offscreen view names its scope.
- Any block the scope does not set falls back to the frame value.

**Alternatives.**
- Put a whole globals snapshot in the `OffscreenView` component. That is heavier, and it
  duplicates blocks that don't change.

**Check.** Whether scope ids should be allocated by Kiln (an API call) or by the game. The spec
currently says the simulation allocates them, which is vague.

## 6. `OffscreenView` component and its schedule (D050)

**Decides.** The shape of the simulation's request for an offscreen view.

**Where it came from.** A7 named the component but nothing defined it. Portraits and
thumbnails are usually rendered once and kept, while live previews render every frame. So the component needed a schedule, and a way
to know when the render is done. Spec §2 already lists "completed offscreen renders" on the
feedback channel.

**Chosen.**
- `Schedule` is `EveryFrame` or `OnRequest`.
- In `OnRequest` mode, a `Request` counter triggers one render each time it changes, and
  completion is reported on the feedback channel.
- The output is a `TextureHandle` from `IResourceSystem.RenderTexture`.

## 7. Fixed capacities (D051)

**Decides.** Size limits on the value types that make up a material and a renderable.

**Where it came from.** Spec §8 requires material descriptions to be value types that hash on
ids and numbers, so instances with identical state share a handle. `TextureSlots` and
`MaterialParams` therefore cannot be lists, and they need a fixed size. The same reasoning
applies to `MaterialSet` and `InstanceBlock`.

| Limit | Value | Reasoning | Check |
|---|---|---|---|
| Pass bindings per material | 4 | opaque and shadow, plus room for two game passes such as a fog or outline pass | the first material in more than 4 buckets |
| Texture slots per material | 20 | a typical PBR set is 5 to 8 maps; shadow maps and environment cubes live in frame and pass sets, so 20 leaves wide margin | whether 16 would do |
| Material param block | 256 bytes | a round bound for a hashable value | the size of the main material's flags plus parameters |
| Instance block | 64 bytes | a tint, a few light indices, a few animation scalars | D057 (spec C3) |
| **Material slots per mesh (`MaterialSet`)** | **16** | inline array | **see the risk below** |
| `SliceMask` | 64 slices | one `ulong` | same risk |

All values are provisional.

**Risk.** A level chunk or another large static mesh can carry hundreds of submeshes, each with
its own material. A 16-slot `MaterialSet` and a 64-bit `SliceMask` hold only if a game splits
such geometry into many renderables. If it does not, `MaterialSet` has to become variable-length
(an id into a material-set table) and `SliceMask` has to grow. Decide this before K3.

## 8. `IResourceSystem` additions (D052)

**Decides.** Four members added to spec §3's interface: `RenderTexture`, `Texture(in TextureDesc)`,
`UpdateMesh` and `UpdateTexture`.

**Where it came from.**
- `OffscreenView` needed an output handle (§6).
- An environment probe whose irradiance cube is computed on the CPU uploads it rather than
  rendering it. It needs an empty texture the extension owns, plus updates.
- A8 already referred to `IResourceSystem.UpdateMesh`, which spec §3 does not have.
- Spec §8 forbids resource commands during passes. An extension therefore cannot upload in
  `Record`: its upload is queued and applied in the next frame's resource phase. This is why
  `PassRecordContext.Resources` exists.

**Check.** Whether one frame of delay on an extension's texture updates is acceptable.

## 9. Types the base spec uses without defining (D053)

**Decides.** Nothing new. The spec now defines these types, and C2 proposes adding them to
`ENGINE_FROM_SCRATCH.md`.

**Where it came from.** To write the type reference I checked which types spec §6–§8 define.
These are used there but defined nowhere: `RenderTargetHandle`, `Viewport`, `Frustum` (§7's
culling reads `View.Frustum`), `BoundingSphere`, `RenderLayer`, `MaterialSet`, `TextureSlots`,
`MaterialParams` and `RasterState`. They are the same kind of hole you found, but in the base
spec.

**Check.** The definitions against `Kiln.Render` as it stands.

## 10. Smaller choices made while writing A16 (D054)

| Choice | Where it came from | Check |
|---|---|---|
| A program swap in `DrawOverrides` must ignore the material set or match every item's material type | mirrors draw a stencil stamp over mirror-surface items. A swapped program could read the wrong material layout | — |
| A graph resource that a pass reads is bound under its name with `.` replaced by `_` | needed a binding rule for pass inputs (set 1) that requires no extra registration | whether you prefer explicit binding names |
| `ShaderProgramDesc.Keywords` (up to 64), selected by `ShaderVariant` bits | `ShaderVariant` was named in A4 but had no mechanism | — |
| `ColorSpace` on each texture slot | one material mixes sRGB colour maps and linear data maps. Once samplers left texture identity, colour space needed a home | — |
| `Optional` texture slots fall back to a 1×1 neutral texture; a missing required slot fails material creation | a neutral fallback is the usual convention; failing closed on a required slot catches broken content at creation | — |
| `SizeRule.ViewRelative` is relative to the main view's target | the size of a transient target had no reference point | auxiliary targets that want the parent's size |
| `TryTakeQuery` on the record context | an extension that skips a reflection when its plane is occluded needs query results, not only readbacks | — |

## Related decisions in spec C3

Spec C3 has the details:

- D055, opaque sort (front-to-back versus `OrderKey`);
- D057, instance block size;
- D059, the GL capability floor.
