# Scoped source notice sounds

`original-oracle.cjs` executes the original `_partB.js` SFX functions with inert voice/noise recorder. It records 10 sounds and 16 voice/noise parts (original oscillator/filter/envelope/delay/send metadata) in `oracle.json`. `race-oracle.cjs` executes original `raceMsg` go/gate/end/off audio calls in `race-oracle.json`. Compile/run the exact Core candidate and compare both:

```sh
node native/tests/BacklogNoticeAudio/original-oracle.cjs
node native/tests/BacklogNoticeAudio/race-oracle.cjs
python3 '<lead-output>/run-limited.py' "$DOTNET" run --project native/tests/BacklogNoticeAudio/BacklogNoticeAudio.csproj -c Release -p:UseSharedCompilation=false -p:MaxCpuCount=1 -- native/tests/BacklogNoticeAudio/oracle.json native/tests/BacklogNoticeAudio/race-oracle.json
```

`RendererCompile.csproj` checks *only* new runtime/Core with genuine Unity 6000.0.62f1 managed audio refs, not a Unity Editor/player build. The pooled renderer accepts only typed caller cues from current exact generation/world/match/spawn, respects bus mute and 35ms per sound / 550ms lock-warning debounce, and retires old voices on scope or lifecycle changes. The host patch in output is intentionally unapplied. Current `SourceRace.AcceptRace` returns **null** for an accepted gate, so `RaceMessageAccepted` cannot be used for Gate `ui` without a separately reviewed accepted-gate event. Beacon capture, local projectile weak/hit, own health loss, ready transition and target lock similarly need carefully scoped hooks; no raw packets/predicted damage may be relabeled accepted. No physical audible/WebAudio bit-identity claim, real backend, live data, player, fixture or network.
