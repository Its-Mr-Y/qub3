# Architecture and source map

This maps the existing December 9 implementation, not a proposed rewrite.

## Runtime flow

```mermaid
flowchart LR
  Input[Browser input] -->|WebSocket commands| Server[server.js]
  Server -->|Snapshots and events| Client[Client rendering and UI]
  Rules[shared.js rules and geometry] --> Server
  Rules --> Client
  Auth[site.js and accounts.js] --> Server
  Server --> Store[store.js] --> Save[JSON save and transaction ledger]
```

The server advances authoritative simulation at a nominal 30 Hz. Clients send controls and requests; the server decides hits, catches, inventory transactions, and progression. The browser predicts/interpolates movement and renders the result. Shared geometry/rules reduce divergence but couple client and server releases.

## Source map

| File | Responsibility / review entry point |
| --- | --- |
| `server.js` | HTTP, WebSocket commands, sectors/matches, simulation scheduling and admin API |
| `store.js` | Persistence: loading and validating the save, safe writes, change tracking, the transaction ledger |
| `shared.js` | Constants, geometry, collision, flight and fishing rules; search `rope` for line routing |
| `accounts.js` | Account creation, sessions, passwords, pilot ownership and request limits |
| `site.js` | Tester gate, cookies, website routes and access/session tracking |
| `testers.js` | Registry management CLI; set an explicit local `QUB3_DATA` |
| `monitor.js` | Suggestions and tester-monitor access |
| `progression.js`, `racing.js` | Ship projects/rewards and racing rules |
| `guidance.js`, `public/_guidance.js` | Docking rules and browser presentation |
| `public/_partA.js` | Renderer/scene setup, geometry and world rendering |
| `public/_partB.js` | Client state, networking, UI and game presentation |
| `public/_partC.js` | Input, controller bindings, settings, frame loop and experimental XR |
| `public/_cockpit.js` | Cockpit geometry, instrument projections and readouts |
| `public/_visuals.js`, `public/_visualfx.js` | Optional enhanced effects |
| `fishvox.js`, `public/_fishart.js` | Creature geometry and collection/catch artwork |
| `public/_head.html` | HTML structure and styling |
| `build.cjs` | Ordered client assembly and source-derived build identifier |
| `tests/` | Unit, integration, browser, protocol, performance and fixture source groups |
| `test-support/run.cjs` | Fixture isolation, suite selection and source-integrity checks |
| `test-support/stage-tests.cjs` | Collision-checked test staging and source-to-fixture map |
| `tools/` | Asset preparation and offline review utilities |

## Assembly and state boundaries

The assembler concatenates `fishvox.js`, `guidance.js`, Garden Squadron data, and browser fragments into one shared scope in a fixed order. It combines that with `_head.html` and a versioned Three.js bootstrap. `public/_client.js` and `public/index.html` are generated. Introducing module boundaries is therefore a behavioral change, not just moving files.

The build identifier includes client source, HTML, shared rules, and bootstrap. It is **not** a hash of every server, asset, or configuration file; complete manifests are needed for release identity.

- Tester access and game accounts are separate layers. Review HTTP and WebSocket paths together.
- Main-save writes use flushed temporary files and replacement, retaining a previous save. Invalid saves are refused unless an explicit recovery override is enabled.
- `store.js` owns the save. Game code changes `store.data` in place and calls `save(tok)`; pass the pilot token when the pilot may not be in play (match results, admin edits, offline pilots). Pilots in play are re-serialized on every write; everyone else is reused from a cache, and a full sweep (every minute and at shutdown) catches and logs any change that was not marked.
- The ledger records transactions; do not assume it is a complete event-sourced recovery system.
- The admin HTTP interface binds to localhost on a separate port. That binding is part of its deployment assumptions.
- Tests may use fixture authentication and debug hooks. Production uses real modules and a production build.

## Pressure points

Large server/shared modules and shared browser scope widen the effect of edits. Fishing detours share the server tick budget; the current budget limits starting searches rather than preempting one search. Rendering, input state, and UI are intertwined. A useful review identifies a narrow extraction or measurement that improves one boundary without requiring a rewrite.
