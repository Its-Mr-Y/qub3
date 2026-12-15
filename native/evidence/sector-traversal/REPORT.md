# Native original-sector traversal checkpoint — PARTIAL, not full parity

Source `969b967738b23acb310bae5756cbcc90030432b3`, development branch `dev/native-sector-traversal-20261212`, stacked [draft PR34](https://github.com/Its-Mr-Y/qub3/pull/34) on PR33/settings-audio. Reviewed `origin/main` remains `2b67c77bc6be24b82cf0e39433f7974e25cbb277` after a fresh fetch. Required source commit hook passed. No merge to main, deployment, live account/save modification or store upload occurred.

## What runs

Unity6000.0.62f1 Linux Mono Development build6 retains native accounts/cookie sign-in/signup/logout, Hub flight/docking/station economy, original voxel ships/cockpit/collection/fonts, settings and audio. Opt-in protocol1.3 streams the original Hub/Haven/Drift/Black Rim worlds, clouds and voxel gates, validates bounded world/source identity and MID/epoch, predicts source-derived flight/collision, and gates controls on actual presentation readiness. The default client remains1.2; `--native-sectors` explicitly requests1.3. Existing browser and native1.0–1.2 capability restrictions remain. Mining edits are receive-only; mining/fishing/weapon authority is not enabled.

**Accepted actual combined build6 runs:**

- Haven: normal Hub→Haven→Hub roundtrip first, then a separately labeled Haven disconnect→Hub probe; PASS179.207936842s automation,17,954.2370868m, two ordinary gate arrivals/two ordinary recovery checks plus the separate probe, same pilot/exact scoped profile, clean runner exit0, zero rendering errors.
- Drift: normal Hub→Drift→Hub with three recoveries; PASS66.381044521s automation,4,112.77473093m, same pilot/exact scoped profile, immediate accepted-match position policy≤.06m, clean runner exit0, zero rendering errors.
- Six serial fresh-fixture Hub regressions: native account forms/actual HTTP400 and secret clearing;236 settings checks;13 real audio-callback checks with independent soundtrack playback;6 virtual-controller default checks;36 collection/station checks plus docking/takeoff/reconnect; short original124-mesh cockpit with five bound/nonblank native projected textures and same-pilot reconnect. These are virtual devices/null audio, not physical acceptance. Latest cockpit run is short, not a new300s soak.
- All436 Unity Assets/ProjectSettings/Packages inputs were frozen before final runs and read back unchanged after Haven, Drift, six Hub players and the strict Rim attempt. Afterwards10 metadata files had only empty YAML-value trailing whitespace normalized; explicit empty TagManager layers were preserved. Exact hashes/readbacks are attached.

**Black Rim is NOT accepted as a completed preservation roundtrip.** Latest final8 trial passed warning-decline→exit/reapproach→explicit accept, arrived in the original Rim, and reclaimed the same still-alive original ship2/spawn1/MID4 on generation3 with finite authoritative state and unchanged scoped profile. Original NPCs then killed the ship at80.984336911s while returning; the strict authoritative death guard failed the run (runner exit1,0 rendering errors). No invulnerability, AI suppression, damage change or preservation/death threshold relaxation was used. This is not a cargo-loss gameplay acceptance test. Earlier original NPC deaths and all protocol/test-harness failures remain recorded in `PRIOR-ATTEMPTS.json`. Support's separate older-client Rim pass does not certify this combined build.

## Fixes found by real runs

- Native ghost reclaim reset `inLast` but retained old ACK, deadlocking the new sequence0 client under its correct future-ACK guard. Reset ACK only for native; source-executed positive/old-ACK/browser controls and actual wire checks retain strict rejection.
- Original human factory has no AI skill; original Black Rim ghost handoff skips ordinary skill initialization but then runs unchanged botThink/fly. With targets this produces NaN vectors serialized as null. Native-only finite-skill initialization uses the existing `S.skillOf(rating)` rule on that exact transition, preserving existing finite skills, original ghost motion/double fly/duration/damage/data and browser behavior. The browser's preexisting bug remains explicitly disclosed, not called parity success. Source tests execute actual newShip/spawnAt/fly/botThink/fly; no null-to-zero coercion or frozen ghost.
- Dead native clients kept predicting inputs that Node correctly ignores, filling the pending queue and causing an unwanted reconnect. Server-derived LocalAlive now gates prediction/host controls and clears outbound batches; authoritative respawn remains unchanged.18 actual Core alive tests cover dead pending behavior and alive flag with HP0.
- Error breadcrumbs themselves cast malformed non-string message types and could throw a second exception. Safely bound diagnostics preserve fail-closed teardown;270 adversarial assertions include actual malformed type controls. No JSON/auth payload is retained in the diagnostic string.
- Initial sector meshes used one body per rendered frame. Same geometry/readiness now uses up to8 jobs and a3ms **soft** scheduling budget; one indivisible mesh can exceed it. Real Editor tests verify bounded progress, source cells and no early Ready. This is not a hard frame budget or isolated performance improvement claim.

## Tests and reproducibility

Actual Linux build6 passed original audio import validation, font/art/cockpit checks, all eight sector Editor validators (including16 owned view lifecycle cycles and bounded17-body scheduling) and required shader errors gate. Independent actual Unity Roslyn C#9/.NETStandard2.1 reference compilation passed55runtime/172references,55/218 Editor context,18Editor/254references with unchanged inputs; this compilation is separate from the real Unity build.

Node check, isolated146unit tests plus creature/physics/world-route groups, native-protocol suite and19 source contract/ghost tests passed. Current actual Core checks passed81,600 golden movement steps/2,720 checkpoints (flight error≤7.46e-13; docking/reverse0), original102-frame/60-input recorded replay,270 adversarial,28 station plus90 recorded station frames,16 cockpit readout browser cases+8 unknown controls, engine/settings tests, and actual accounts.js disposed-session logout revocation. Sector checks passed34 executed-browser cases/1,794 movement steps,369 collision cases/18 actual occupancy edit checks,152 malformed-world/admission assertions.24 segment/point hitsWorld cases remain source-only; the large per-world allocation adversarial option was not requested. No native sweep/damage or full combat acceptance is inferred.

See `native/README.md`, `native/PROTOCOL.md`, portable projects in `native/tests/{SectorMovementChecks,SectorCollisionChecks,SectorWorldAdversarialChecks}`, and `native/tools/verify-sector-{parity,mesh-reference,actor-reference,build}.cjs`. Golden fixture regeneration is explicit, not an adaptive baseline. Source and final evidence are development backups only.

## Actual real-player profile (software renderer)

Ubuntu24.04/Linux6.18, i9-13900F,1280×720/VSync1/OpenGLCore, **llvmpipe LLVM20.1.2 software GPU**. Background worker/peer CPU activity overlapped; capture is instrumented Development/Mono, not release-like, uncontended, controlled A/B or a hardware performance-budget pass. CPU/main timings include waits/scheduling. GPU and render-thread timing are unavailable, not zero.

| Capture | Frames | Frame p50/p95/p99 ms | CPU p50/p95/p99 ms | Main p50/p95/p99 ms | Peak Unity allocated / process working set B |
|---|---:|---|---|---|---|
| Haven final8 |9367|18.0800 /29.7336 /41.8730|18.0773 /29.7068 /41.7893|18.0758 /29.7049 /41.7870|123726387 /951009280|
| Drift final8 |5014|15.4559 /25.1572 /35.4239|15.4540 /25.1483 /35.4149|15.4535 /25.1464 /35.4134|130495039 /1094201344|

Startup-inclusive maximum frame intervals3255.234ms/2802.609ms; CPU maximum1678.0616/1275.9668ms. No leak-free claim follows from process memory or Unity allocator shutdown labels. A long ten-reconnect/crowded/combat/streaming memory acceptance remains.

Loading instrumentation is process-relative: Haven login4.0925063s, first `world_ready_s` marker4.9308421s; Drift3.2916377s/3.8641282s. **Despite its historical label, `NativeMetrics.MarkWorld` runs after complete world receipt and `view.Build` schedules meshes, BEFORE all incremental sector meshes/visual controls-ready.** These numbers are not full visual loading, external cold-first-present, or reconnect-duration measurements. The separate richer `--profile-native-sectors` hooks were not enabled for these accepted captures; no all-epoch mesh-ready timing dataset is claimed.

Latest virtual-pad capture358 software input sample→LateUpdate samples: p50/.95/.99=.4191/1.3587/2.7053ms, max9.4512ms. This is software sampling to a Unity callback, **not physical input-to-photon**, simulation acceptance, present or network latency. Raw CSVs and reducer output attached; no GPU timings invented.

## Visual review and missing fidelity

Actual Haven/Drift screenshots show original voxel ships/asteroids/source panoramas/cloud presentation with no observed pink-shader failure. They are different snapshot times and not pixel-aligned browser comparisons. Remaining visible defects include lower-right weapon/shield versus skills panel overlap, placeholder tools/skills, incomplete HUD/nameplate color/visibility policy and missing combat/VFX/audio/finishes. Image quality and all original camera/HUD interactions are not accepted as faithful full parity.

## Platform/CI boundaries

CI source runs48954020285/48954020318 failed before execution: every actual job has0steps and annotations explicitly state account payment/spending-limit blockage. Local tests are not a green CI substitution; no bypass/merge. Exact jobs/annotations attached.

Windows support module is absent; no Windows build exists here. macOS module/hardware unverified. Xbox, PlayStation and Nintendo remain separately gated by partner approval, NDA SDK/Unity target access/licenses, devkits, identity/session/storage/suspend testing, performance and certification. A Linux desktop build proves none of these. Anti-cheat vendor integration, ranked/backend/platform hosting and full device/release security work remain tracked, not silently replaced.

Full feature parity remains INCOMPLETE: combat/weapons/skills/damage/death/respawn, mining/salvage, fishing/rope, tutorials/matches/ranked/parties/chat/races/liveries/cosmetics, full input/settings/UI, effects/audio/graphics, pooling/stress/loss/jitter and hardware/platform acceptance. Active isolated workers prepare input and combat candidates, not accepted features. No main merge/deploy/live data/store action authorized.

## Runnable owner-development package

`QUB3-Native-Linux-sectors-969b967.tar.gz`: **149167230B**, SHA256 **`e70906002c039788418b44e7cf098e6b88dce6c550c2e7f477d15165d371dba1`**,197runtimefiles. Only `*_s.debug` sidecars omitted. All original/copied/independently extracted runtime hashes match; both OFL licenses included. Runnable binary is `output/native-sector-traversal-20261212/runnable-linux/QUB3-Native`; independent archive extraction is `extracted-package-check/QUB3-Native-Linux/QUB3-Native`. Development debugging is enabled: not a hardened shipping/release/store artifact. See `RUN-LINUX.md` alongside the archive.

Actual independently extracted package virtual-pad test PASS:6 default checks, 578.312614861m, peak137.848602528m/s, same-pilot reconnect,0rendering errors/exit0. Latest actual C# HTTP/WebSocket smoke on a fresh real-auth fixture passed240commands/178.655205869m,8ships/37bodies/same-pilot forced reconnect and0caller SynchronizationContext posts (separate transport test, not graphical acceptance).

Shared journal `2026-12-12-native-sector-traversal-01` saved/readback verified2026-12-12T08:50:56.266Z, SHA256 `42459eae0cb3c4373e1ef92965a3c6089ecf2c9c4e3e694d3a495ac8fd5dbad9`. Earlier provisional checkpoint remains immutable. All current final players/fixtures exited; private owned display/audio tooling is retained idle for the next input phase, not a game deployment.
