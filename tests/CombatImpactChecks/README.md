# Source-defined received impact sounds (bounded)

Run from the repository root with Node 24 and the exported .NET 8 host:

```
node tests/CombatImpactChecks/source-oracle.cjs
"$DOTNET" run --project tests/CombatImpactChecks/CombatImpactChecks.csproj
```

The oracle executes the pinned **original** `public/_partB.js` SFX/pop/boom/kill,
its `onEvent` projectile burst and credited-kill routes and `killLocal` swallowed,
uncredited and credited variants. Default invocation verifies immutable committed
fixture; `--write` is only for explicitly reviewed source changes. Random boom
stutter uses original `Math.random` sampled at a fixed `.5` _in this test_;
Unity's fixed midpoint is an approximation, not a source RNG replacement.

The .NET test compiles **all installed native Core**, checks 10 source parameters,
72 independent ideal-oscillator samples at four rates and 12 finite dry renders,
strict malformed/unknown/Hidden/dead/unknown-spawn/stale-gen/world/MID and
same-spawn duplicate negatives, typed later-spawn recovery, then actual
`Game.Pump` delivery on explicit offline seeded playing/current-world and feature
scaffolding. No socket/auth/Unity playback is claimed. Source-derived placements
still need lead-only fresh Unity player/device and actual callback verification.
