# Developer review brief

QUB3 has grown quickly from a voxel dogfighter into a persistent space game. I am looking for engineering feedback on the implementation and practical next steps. A reproducible finding or explained tradeoff is more useful than a feature wishlist.

## Highest-value questions

1. **Server tick cost:** Can fishing routing or world updates monopolize simulation under multiple players? Where would you measure p95/p99 duration and deferred work? Start with `server.js`, `shared.js`, and `tests/integration/fishing-rope-protocol.cjs`.
2. **Networking:** Are prediction, interpolation, reconnect, and transactions consistent under delayed delivery? What failures are missing from the relay tests? Start with `tests/performance/network-review.cjs` and client/server command handling.
3. **Persistence:** Which crash or partial-write cases remain around flushed replacement, previous-save retention, and shutdown? Start with `server.js` and `tests/integration/safety-fixes.test.cjs`; use disposable data.
4. **Code boundaries:** Which single extraction would most improve reasoning and testing? Include its dependencies and behavior to preserve.
5. **Rendering:** Which measurements distinguish CPU preparation, draw-call overhead, shader cost, and frame pacing? Review effects and cockpit without treating capped samples as a hardware benchmark.
6. **Test credibility:** Which checks depend too strongly on debug hooks, seeded state, or implementation details? What small black-box check adds confidence?

## Useful response format

- File/function or subsystem.
- Observation and reproduction, or an explicit hypothesis.
- Why it matters, including load or failure conditions.
- Smallest recommended change/experiment and tradeoffs.
- How to verify improvement while preserving unrelated behavior.

Architectural opinions are welcome; distinguish tradeoffs from demonstrated defects. Reproduce locally with synthetic accounts and data. For sensitive security findings, request a private reporting route with a redacted description rather than posting exploit details or credentials publicly.

## Known limits

- Unassisted first-catch time is unverified; the assisted run is not an onboarding benchmark.
- Controlled delay/jitter is not international routing or kernel packet loss.
- An Ally X High/Turbo result exists for an earlier candidate; it does not certify other devices or later geometry.
- Physical VR is unverified.
- Historical checks cover particular snapshots; rerun relevant suites for proposed changes.

## Scope

Gameplay patches are paused for the rest of December 9 unless a glaring issue appears. Feedback becomes a future task; it does not authorize an immediate patch or deployment. Mecha concepts and broader feature expansion remain deferred.
