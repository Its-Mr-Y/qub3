# Cockpit, flight HUD, account forms and creature collection — partial parity

Development continuation on `dev/native-cockpit-hud-20261212`, stacked on station code `9ac3bf9` / evidence `69da7d1`. Reviewed browser baseline remains `2b67c77`. These are native Unity meshes, shaders, text, render textures and IMGUI controls, not a browser, JavaScript runtime or Electron wrapper. Node authority and protocol1.2 capability guards remain unchanged. The separate sector implementation is not accepted by this checkpoint.

## Source-derived cockpit

`native/tools/export-cockpit.cjs` executes the checked-out `public/_cockpit.js` constructor **offline only**, using the pinned Three dependency and a blank canvas allocation stub. It exports 124 actual meshes / 1,417 triangles, source colors/material parameters/UVs, five screen IDs and original explicit draw order. `CockpitView` reflects Z and triangle winding for Unity, attaches the closed canopy/tub/console to the existing first-person flight camera, preserves fit scaling, and colors engine/gear lamps from actual flight state. Original source SHA256 is embedded in the resource and verified without rewriting it. Binary/JSON geometry corruption and provenance changes fail validation.

The actual Unity loader is checked against every exported vertex/index/color, 25 source-executed canopy-coverage combinations (FOV60/70/80/100/110 × portrait/square/16:9/21:9/32:9), and three allocation/release cycles. This is geometry/coverage proof, **not pixel-equivalent browser lighting**. The cockpit uses the existing source-parameter lighting approximation; original font, reflections, all material finishes and postprocessing are not accepted.

`CockpitInstruments` draws five native offscreen render textures, width768 and heights351/351/479/351/351. Original panel titles, layout, corners, scanlines and source-derived live readouts are retained. Reserved layer29 cannot appear in the flight camera. Readouts refresh at10Hz and hide with station/menu/sign-out. Unknown weapon/tool mode/ability cooldown/ping/route values explicitly say unavailable; they do not invent readiness, damage, outcomes or authority. Chakra Petch is externally loaded by the browser and is not a local project font: the Unity builtin font remains a documented typography difference. An actual Editor bounds check caught and corrected tenfold-small TextMesh lettering; it is not enough merely to compile this component.

`native/tools/cockpit-readouts.cjs` **verifies by default** a frozen16-case recording made by executing actual `firstOuting`, `cockpitReadouts`, `myRig`, `nmItem` and shared catalog functions. Explicit `--write` regenerates only after review. C# checks compile the actual native Core and pure readout model, not game stubs. They cover negative-half throttle rounding, equipped-rig fishing XP, ore/refining/crafting/owned/fitted rig/project/seen-fish cases and8 absent-state controls. Tool binding is supplied only when known: this checkpoint does not enable native fishing or map the test's synthetic F binding into gameplay.

## Flight overlay

`NativeHUD` replaces the old generic status panel with source-informed shield/hull/boost/speed/throttle, reticle, radar and cargo layout. It reads authoritative health/maxima/profile and predicted flight only; no combat state is fabricated. Unknown maxima/skills/weapon state are unavailable. Readouts/profile clones are cached at10Hz; drawing is Repaint-only. Browser cockpit suppression hides the redundant landing/status cards; an additive heading label is hidden in cockpit to avoid covering the flight projection. Neutral radar contacts do not imply team affiliation. Full safe-Hub HUD, lead/locks, free cursor/mouse aiming, tutorial, route objectives and all responsive/accessibility variants remain incomplete.

## Native accounts

`AccountApi` borrows the Session-owned HTTP client/cookie container. Signup and sign-in verify `/api/account/me` before using **the same jar** for `/ws`. Existing tester gate/carry/ownership/name/password rules remain server-owned. Native sign-in/signup/help/authenticated password-change forms neither import localStorage tokens nor persist credentials/cookies. Immutable .NET strings cannot guarantee memory zeroization. Busy forms and endpoint cannot change while a request is pending. Sign-out freezes local input/presentation, calls the existing logout route even after fatal/disposed transport using the same cookie jar, and reports when remote revocation cannot be confirmed. Malformed account JSON is rejected with sanitized account errors.

There is **no public forgot/reset route** in reviewed `accounts.js`; help preserves the browser's administrator-issued temporary-password guidance. Native does not call admin reset or fabricate email delivery. Existing `named:false` pilots still need the browser naming flow; protocol1.2 does not enable `pname`. Keyboard form text entry is native but physical/controller OS-keyboard/accessibility acceptance is outstanding. Synthetic HTTP tests exercise actual `accounts.js`, including single/ambiguous/already-owned tester pilot carry; these are not production data migrations.

## Original voxel creature art and real Journey preview

All45 source models are converted: **36 collectible species +9 junk, 15,330 voxels and44,826 outward triangles**. An independent decoder compares every source triangle/normal, palette, dimensions, orientation, halo selection and source hash; three corruption controls fail. These remain voxel surfaces from `fishvox.js`, not smooth replacement artwork. `CreatureArt` shares bounded12-template resources and never evicts a live instance. The explicit development `--creature-gallery` inspector needs no account or server; it is not fishing gameplay.

Journey now uses the same selectable button path as other station controls to inspect36 species. Server `flog` alone determines revealed colors versus undiscovered silhouette. Preview rotation, framing, texture and instance cleanup are native; reserved layer28 is excluded from flight and cockpit cameras. Selection, tab exit, takeoff/sign-out and component destruction do not grant any catch or progression. `local-server.cjs --station-fixture --collection-fixture` seeds one **synthetic** logged species offline in that helper's disposable data only. Never use live saves to test it.

Creature geometry/palette/source coverage is checked, but current preview Lambert/halo lighting is not pixel-differential accepted. Catch animations, fishing rope/cast/bite/strain/reel/keep/tag/release and actual collection gains remain missing and must not be inferred from a gallery or preview.

## Repeat source checks

```bash
node native/tools/export-cockpit.cjs --verify
node --test native/tools/cockpit.test.cjs
node native/tools/cockpit-readouts.cjs
node native/tools/export-creatures.cjs . . --verify
node native/tools/test-creatures.cjs . .
node native/tools/test-creature-negatives.cjs . .
node native/tools/account-carry.test.cjs
dotnet run --project native/tests/NativeChecks.csproj -- --hud
dotnet run --project native/tests/NativeChecks.csproj -- --cockpit-readouts native/fixtures/cockpit-readouts.json
dotnet run --project native/tests/AccountChecks.csproj -- node "$PWD"
dotnet run --project native/tests/AccountNegativeChecks.csproj
dotnet run --project native/tests/LogoutAfterDispose.csproj -- node "$PWD"
```

Actual player/build/profile evidence is recorded separately; source-only checks above are never a substitute. Linux software rendering is not Windows, physical GPU/input/audio, or console acceptance. Windows build support remains absent; macOS and console modules/access/hardware/certification remain separately gated. No merge, live deployment, store upload or player-data change is authorized.
