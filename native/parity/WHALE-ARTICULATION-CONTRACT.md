# Source-derived Hub whale articulation (bounded native renderer)

**Development implementation, not Unity Editor/player or pixel acceptance.** This
lane does not change `Game`, Node, protocol, browser, flight, authority, input,
combat, HUD or audio. The authoritative Node `hub-whale.js` `whaleSnapshot`
supplies `id`, `phase`, `age`, `p`, `dir`, optional `cloud`, optional `portal`.
Current `Game.Whale` already carries only a received `match`/`s` whale packet;
`WorldView` uses it only in the admitted, connected Hub world. Missing,
non-numeric/non-finite or unknown phase/age/position/direction hides the view.
Missing `cloud`/`portal` stays unknown, never a world-origin cue. A null
snapshot, changed id, exited world/session, or destruction hides and releases
owned effects immediately. No whale damage, swallow, portal interaction,
collision, mining, hit, achievement, cargo or player outcome is inferred.

The original flat `whale.bytes` (2,379,572 bytes, SHA-256
`0fc600537ddddb45a5165cbaac6ef0aab4a9910e601ec5a99fd6693457b9ae0c`)
is **unchanged**. Offline `native/tools/export-original-art.cjs` executes the
original `public/_whale.js` `whaleModel` a second time to export its source
trunk (eyes/socket/iris/pupils), jaw, tail, and both mirror-scale fins as five
pivot-local `QUB3-ART-2` resources. Original mesh vertices, material colors,
normals and triangle topology are preserved; source pivot positions and two
glint anchors come from the model, not guessed node names. The original
17 seeded mist puff positions/sizes/tints execute the actual browser builder
and are stored in `OriginalArt/manifest.json`. All new binary resources have
independent Unity `.meta` GUIDs. Existing cached art ownership is unchanged.

`native/tools/export-whale-vfx.cjs --write` ran the **actual** original browser
Canvas2D `whalePortalTexture` and `radTex` in isolated headless Chromium for
512px spiral and 64px GLOW PNG resources; the default command verifies exact
bytes (no pixel fixture refresh). Browser/Node JS does not run in the Unity
client. The native `WhaleView` keeps one fixed owned geometry quad, one
64x8 source-shaped torus mesh, 17 fixed cloud billboards and two eye glints;
no per-frame GameObjects, Texture2D or materials. Resource textures and source
voxel templates are borrowed; per-view materials and VFX meshes are owned and
released after hiding the view. No scene-wide clipping, fog, lighting, camera,
layer or audio settings are changed. The per-whale shader applies the source
skin emissive, original eye color/alpha, cloud fade, portal visibility/scale,
spiral turn, lip pulse and phase-dependent one-sided portal clipping. Browser
WebGL canvas/lighting/alpha/order and Unity shader *pixel* equality remain
unaccepted until lead Editor/player review.

Source local `+Z` is original forward; native mesh vertices are reflected to
`-Z` **once** by the established `OriginalArt` loader. The native body aligns
its `-Z` with the reflected authoritative `dir`; rotations about `X` invert
once under this reflection, rotations about `Z` do not. `p`, cloud, and portal
positions are rebased using the current `WorldView.Relative` and assigned as
world-space transforms (no double origin shift). Body position/quaternion
follow original 19/s or chase 28/s smoothing. The actual `WorldView` whale caller
applies public `_partC.js` RAF `Math.min(.05, raw/1000) || .016` to whale-only
`Time.unscaledDeltaTime` in **double** precision (80ms -> .05s; zero -> .016s),
not the uncapped ship/flight/remote clocks. Source tail, fins, jaw, mist,
fade and aperture use the accepted snapshot age plus at most 0.25 seconds
since receipt. The host captures `now` *before* Pump, so negative receipt
deltas are explicitly clamped to zero rather than inventing past whale age.
The source whistle/alarm sounds remain **unimplemented**; no audio success
claim. Server-defined phase transitions and paths remain server-owned.

Tests:

```
node native/tools/verify-original-art.cjs
node native/tools/export-whale-vfx.cjs               # verify, never --write
node tests/WhaleChecks/whale-geometry.cjs
node tests/WhaleChecks/whale-source-oracle.cjs
node tests/WhaleChecks/whale-lifecycle.cjs
node tests/WhaleChecks/whale-caller-clock.cjs
$DOTNET run --project tests/WhaleChecks/WhaleChecks.csproj -- tests/WhaleChecks/recorded.json tests/WhaleChecks/whale-clock-recorded.json
```

The 13-case JSON recording is generated from executed original `whaleFrame`,
not a C# rewrite; default verifies, `--write` was used only for the reviewed
initial commit. Numeric variants intentionally wrong in chase/fade/mist must
diverge. The real Unity reference compile uses the installed Unity 6 Linux
player and Editor `.rsp`/netstandard2.1/actual packages and includes all new
runtime C# files; **it is not a Unity import, shader compilation, renderer,
GC, audio or player test.** Lead alone must import/build/test visuals, clip
orientation, occlusion/pixel similarity, reload/leak and acceptance.

Integration: shipfx tested commit
`7f72ec3201c45845037bd373e01119973a9873db` changes WorldView field,
Clear, Build, rebase and actor-loop drawing. Cherry-pick shipfx first and
whale second; whale replaces the old whale field and end-of-Draw whale block.
Its `Clear` teardown now runs before `root` destruction, next to shipfx's
`shipFx.Dispose` insertion: if Git reports a small overlap, retain **both**
`shipFx?.Dispose(); shipFx = null;` and `whaleView?.Dispose(); whaleView = null;`
before `fixedBodies.Clear()` and parent destruction. Preserve shipfx
BeginFrame/Hide/Draw and prior-frame audio/render ordering. The existing `SectorLifecycleChecks.cs`
editor fixture previously injected only `p`/`dir`; the followup now supplies
source-shaped `id`/`phase`/`age`/`p`/`dir`/`target`/`cloud`/`portal` and
checks that missing age/direction removes the owned whale. This fixture change
is synthetic original-shape validation, not a claim of an actual Editor run.
Lead must rerun Editor/player checks; current strict parser is unchanged. No full whale, portal, sound or game parity claim.
