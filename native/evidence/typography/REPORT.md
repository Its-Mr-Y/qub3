# Actual Linux native typography/UI checkpoint — full parity NOT complete

**Source:** `b5e1c5ab5898a23e7259e0c9f4a0af8f1d449d48`, `dev/native-typography-20261212`, [stacked draft PR32](https://github.com/Its-Mr-Y/qub3/pull/32) on cockpit PR31/27dc728b. Required precommit hook passed. Reviewed source target remains main `2b67c77bc6be24b82cf0e39433f7974e25cbb277`. No main merge, deployment, live-service/save/account changes or store upload. Separate sector1.3 code and isolated settings/audio proposals are **not** integrated in this checkpoint.

## Actual implementation and tested build

Five imported original-family/weight fonts replace native default text in account/flight/station/HUD/projected cockpit: Chakra400/500/600 and Oxanium600/800, actual Unity families/glyph metrics/fallback/material-style cache checked. Both original OFL licenses are present in actual packaged `StreamingAssets/FontLicenses`, with exact SHA256 readback. See [bounded contract](../../parity/TYPOGRAPHY-CONTRACT.md) and source-pinned manifest. This is not browser font-binary/outline/pixel identity; browser Google CSS can serve different variable/subset bytes. No runtime font download or JS/browser game runtime.

Native account label spacing/scrolling, native station search/quantity/price fonts, shared cockpit word-wrap/fit, measured scroll viewport, selected collection-preview reveal, shared controller/test focus scroll and tab-ID invalidation are implemented. Original voxel art, custom flight, Node authority and native1.2 remain unchanged. Best-effort builtin fallback is not universal Unicode coverage. The default native IMGUI UI is still not exact browser layout; some form label spacing remains tight, keyboard-only account text entry and full controller/accessibility/UI parity remain incomplete.

- Actual Unity6000.0.62f1 Linux Mono Development build3 with original audio, required original/cockpit/creature shader error gates: **PASS**. Build1 emitted a Unity build-pipeline trace-parser exception after its successful build; later build2/build3 did not. This is retained in output, not hidden as a flawless first run.
- Actual graphical Editor projection check: all5 imported-font title bounds **33.80 world/canvas units at size26**; existing `characterSize=size/10` preserved. Actual font import checks5/5 and distribution license bytes2/2 PASS. Bounds are not measured browser ink/baseline/kerning identity.
- Actual Linux native forms render signin/signup/help, reject invalid username through real accounts HTTP400, clear password/tester secrets, create no account: **PASS**. Final screenshot helper captures synchronously after EndOfFrame; earlier deferred `CaptureScreenshot` incorrectly showed the next form under the prior filename. The mismatch was caught visually and fixed, not counted as accepted screenshots.
- Actual collection+station player: **36 checks**, server-log-known colors vs unlogged silhouette, original voxel preview visibly inside scroll viewport, rotation semantic path, one live art lease/cache≤12, tab-exit teardown, authoritative economy actions, dock/takeoff/**same-pilot reconnect**,393.9655m/31.3002s/0 rendering errors: **PASS**. Full silhouette capture now holds Journey through deferred capture instead of closing it the same frame. Raw receipts/captures alongside report.
- Actual five-minute cockpit flight→idle→forced reconnect: **PASS**,309.9622s automation,731.5439m,171.8500m/s peak, same pilot,124 original cockpit meshes and5 bound/nonblank native RTs,0 rendering errors. This is a limited Hub cockpit soak, not combat/fishing/all-sectors or a ten-reconnect leak run.
- Actual virtual InputSystem gamepad: all6 default mapping checks **PASS**,670.6383m,171.8679m/s peak,same-pilot reconnect,0 errors. **Not physical peripheral acceptance.**
- All **361** source/assets/settings/package files froze unchanged through all final players **and** the extracted archive gamepad run. Afterwards11 metadata files had only empty-value trailing YAML whitespace normalized (recorded separately); no executable/game/import semantic changes. Source snapshots/readbacks and normalization record are retained.

![Native signup](account-ui/account-Signup.png)
![Actual server validation and cleared secrets](account-ui/account-signup-error.png)
![Server-known original voxel creature visible in native Journey](collection/station-collection-known.png)
![Unlogged native silhouette stays unrevealed](collection/station-collection-silhouette.png)
![Original native cockpit with font-enabled native readouts](cockpit-soak/native-cockpit.png)

These are real1280×720 native Linux frames at different live snapshot times, **not pixel-aligned browser comparisons**. They do not accept missing tool/ability/combat/navigation data merely because the native panel honestly displays unavailable.

## Actual native profile

Raw `cockpit-soak.csv.gz`, full reducer JSON and player receipts included.10290frames,1280×720,VSync1,OpenGLCore,Ubuntu24.04/Linux6.18,i9-13900F,**llvmpipeLLVM20.1.2 software GPU**. Independent worker compilation and package/archive disk/CPU work overlapped parts of this run; this is **not uncontended, controlled A/B, release-hardware, GPU or console profiling**. Do not attribute differences against prior builds to fonts alone.

| Measurement | p50 | p95 | p99 | maximum / availability |
|---|---:|---:|---:|---|
| Frame ms |27.3360|46.0133|54.0224|2719.401 startup-inclusive|
| CPU-frame ms |27.3343|46.0127|54.0211|970.3642|
| Main-thread ms (includes waiting) |27.3346|46.0103|54.0186|970.3624|
| GPU / render-thread ms |N/A|N/A|N/A|Unavailable; not invented|
| Software input-sample→LateUpdate ms,322 samples |0.4288|22.1689|29.3903|114.3444; **not input-to-photon**|

Unity allocated peak **107461647B**; process working-set peak **752345088B**. Instrumentation-relative login3.1818s/world3.6171s/reconnected-world312.6803s. These are Unity timing-origin events, not externally measured cold-start-to-first-present or reconnect duration from a user action. Physical input/display/audio latency, hardware GPU time, crowds/combat/fishing scenes and shipping builds remain unmeasured. Engine exit allocator-label diagnostics are not a claim of application-owned zero leaks; specific preview/mesh/RT ownership checks have their separate scoped evidence.

## Protocol / movement / source checks

`node tools/check.cjs`; isolated unit+creature/physics/world-route suites; focused native-protocol suite: **PASS**. Original movement81600steps/2720checkpoints, original recorded102-frame/60-input wire replay,266 source adversarial,28station,16 executed-browser readout cases+8 unknown-state controls and actual C# live240commands→forced reconnect (0 caller SynchronizationContext posts) **PASS**. Unchanged Node/physics/account sources stay authoritative. Offline font verifier7/7;2tests include modified-font/omitted-license/rewritten-pin negative controls. Independent source audit findings and applied fixes documented; compile/source tests are not substituted for player checks. Existing broad audio/all45creature-gallery acceptance belongs to the prior cockpit checkpoint, not newly rerun here.

## Runnable internal owner-development package

Output directory `C:/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/native-typography-20261212/`:

- `QUB3-Native-Linux-typography-b5e1c5a.tar.gz`, **106493780B**, SHA256 **3241312b518c417171fc89fda69677a6e84377ba3bb8b16ae763b6f68f3dea72**.
-197runtime files; only `*_s.debug` symbol sidecars omitted. Exact manifest, independent extraction and original-build hash readback PASS, including2 bundled font licenses.
- Extracted actual player virtual-gamepad run **PASS**,683.0844m,171.8743m/s, all6 checks,same-pilot reconnect,0errors. See receipts. No binary relinking after testing.
- `runnable-linux/QUB3-Native`, `RUN-LINUX.md`, source/package manifests and raw output evidence. This is an internal development client, **not a repository release/store artifact**; development debugging is enabled and game-wide redistribution/security policy is unresolved.

Initial display startup failed because extracted Xvfb lacked its hardcoded system xkbcompiler; private compiler-prefix retry worked. No game auth/authority workaround. First archive foreground operation timed out; incomplete tar preserved as `.partial`, final archive independently rebuilt/extracted/hashed. All owned players/Editor/fixture173504/display171242/Pulse sink26 stopped; unrelated18080 service and other actors preserved.

## Blockers / remaining work

Source CI runs48943095188/48943095199 **failed before any job steps**; saved job annotations establish GitHub account billing/spending restriction, not green tests. No bypass/merge authorized. See JSON receipts.

Full game/visual parity remains **NOT COMPLETE**: sector traversal is undergoing separate real-player acceptance; mining/salvage/fishing/rope, combat/weapons/skills/damage/death/respawn, matches/ranked/parties/social/races, tutorial/routes, complete menus/settings/controller/text entry, positional effects/audio and enhanced VFX remain outstanding as tracked in [feature checklist](../../parity/FEATURE-CHECKLIST.md). This font checkpoint must not be advertised as all-game parity.

Windows build support is absent; macOS module/hardware unverified. Xbox/PlayStation/Nintendo approvals, selected target hardware, NDA SDKs, Unity modules/licenses, identity/crossplay/storage/suspend integration, devkit/hardware tests and certification are explicitly **not accepted**. A Linux desktop build proves none of those. No live service/data/store actions were performed.

Shared journal **2026-12-12-native-typography-01** saved/readback verified2026-12-12T06:46:20.780Z, SHA2567b3dafffc6589346d69bd5f33d64d6588dd1250b12c5c22a8d37725126e192e2. Receipt included.
