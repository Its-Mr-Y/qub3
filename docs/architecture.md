# Architecture & Source Map

This document describes the current QUB3 architecture: a **native Unity 6000 (C#) client** communicating with an **authoritative 30 Hz Node.js server**.

## Runtime Flow

```mermaid
flowchart LR
  Input["Unity Client<br/>(C# / New Input System)"] -->|WebSocket commands & inputs| Server["server.js<br/>(30 Hz Authoritative Sim)"]
  Server -->|World snapshots & MMO events| Input
  Shared["shared.js<br/>(Physics, Colliders, Catalog)"] --> Server
  Shared -.->|Synced constants & receipts| Input
  Auth["site.js + accounts.js + approvals.js"] --> Server
  Server --> MMO["mmo/* Services"]
  Server --> Store["store.js<br/>(JSON Save + Ledger)"]
  MMO --> WalDB["mmo/db.js<br/>(WAL Database)"]
```

The server advances the authoritative simulation at **30 Hz**. Clients submit movement inputs, weapon fire, docking requests, and MMO actions; the server arbitrates hits, level-scaled enemy damage, loot rolls, catches, economy transactions, and progression. The Unity client predicts local flight and interpolates remote actors, projectiles, and dynamic world bosses.

## Server & MMO Source Map

| Path | Responsibility |
| --- | --- |
| `server.js` | HTTP/WebSocket transport, sector instances (`hub`, 6 PvE gates, `crucible`, `strike`, Ranked arenas), 30 Hz combat/physics loop, and admin endpoints |
| `shared.js` | Shared flight physics, 6-gate sector specs, moving Hub disc kinematics, weapon/hull/gear catalogs, and collision primitives |
| `store.js` | Atomic pilot save persistence (flushed temp-file swap + previous-save retention) and transaction ledger |
| `accounts.js` | Account creation, password hashing, session tokens, pilot ownership, and rate limiting |
| `site.js` / `approvals.js` | Landing page routes, playtest signup queue, magic `/join` onboarding, and `ntfy` signup alerts |
| `monitor.js` | Real-time telemetry & server monitor API (`/monitor`) |
| `native-protocol.cjs` | Native Unity WebSocket protocol schemas, capability negotiation, and sector payload validation |
| `mmo/db.js` | Crash-safe WAL database backing 1-of-1 Server Relics, Player Market listings, Guild Halls, and weekly Raid lockouts |
| `mmo/progression.js` | Pilot Levels `1–60`, XP curves, and activity XP payouts |
| `mmo/loot.js` | Horizontal-capped rarity tiers (`Common` → `Ascended`/`Unique`), RPG stats (`ATK`/`DEF`/`DEX`/`AGI`/`HEAL`), build presets, and 1-of-1 Relics |
| `mmo/meta-events.js` | 6-gate 3-stage GW2-style Meta-Events & player-scaled 3-phase World Bosses |
| `mmo/wvw.js` | *The Crucible* 2-team auto-balanced Warfront (keeps, supply convoys, reward track) |
| `mmo/instances.js` | Instanced 3D Strikes (3–5p), 8–10p Flagship Raid (3 wings + weekly lockouts), and Group Finder (LFG) |
| `mmo/guilds.js` | Guilds, `[TAG]` callsigns, officer ranks, shared vault, and upgradeable Guild Hall facilities |
| `mmo/contracts.js` | Rotating NPC faction contracts, escrowed hauling jobs, and player bounties |
| `mmo/quests.js` | Daily/Weekly quests, Nova Token shop, and timed gameplay boons |
| `mmo/mmo-economy.js` | Rolled-gear Player Market (atomic buy/cancel, 5% fee) and seasonal leaderboards |
| `mmo/social-hub.js` | Atomic docked Direct Trade, Pilot Inspect cards, and multi-channel chat |

## Native Unity Client (`native/Unity/Assets/QUB3/`)

| Folder / Module | Responsibility |
| --- | --- |
| `Core/` | Deterministic client-side flight prediction (`Flight.cs`), collision (`World.cs`), game state (`Game.cs`), networking (`Session.cs`), and combat/fishing/mining logic |
| `Runtime/NativeApp*.cs` | Main Unity bootstrap, lifecycle, input routing, Flight Deck, Account screen, and clean socket teardown |
| `Runtime/NativeHUD.cs` & `NativePartyHud.cs` | Anti-aliased SDF flight HUD, target brackets, lead reticle, minimap, and Party/Healer frames |
| `Runtime/NativeMmoPanel.cs` & `NativeStarMap.cs` | 4-pillar MMO overlay (`G` key: Pilot, Activities, Endgame, Community) and interactive 7-sector Star Map (`M` key) |
| `Runtime/NativeWorldEventHUD.cs` | Live World Boss / Meta-Event / Strike / Warfront HUD cards + 3D off-screen boss waypoints |
| `Runtime/NativeHubMegastructure.cs` & `NativeZoneLandmarks.cs` | Hollow-cube Hub megastructure, 6 orbiting docking discs, floating holograms, and 6 unique PvE zone 3D centerpieces |
| `Runtime/NativeUltraPost.cs` & `Shaders/` | Single-frame HDR bloom, ray-marched SSR, Poisson SSAO, volumetric god rays, ACES tonemapping, and dynamic point lights |
| `Runtime/KnownRopePresentation.cs` | 24-node Verlet physics fishing line chain |
| `Editor/Build.cs` | Automated Windows x64 and Universal macOS player builds & shader inclusion |

## State & Safety Boundaries

- **Authoritative Server**: All damage, level-scaling penalties, inventory changes, loot drops, and economy transfers are validated and committed server-side.
- **Persistence Separation**: Pilot saves (`store.js`) use atomic flushed replacement; relational/shared MMO state (`mmo/db.js`) uses a crash-safe WAL store. Neither is checked into version control.
- **Shared Rules Integrity**: `shared.js` is hash-verified against Unity's `OriginalSectors` export receipts so client prediction and server physics stay in sync.
- **Admin Isolation**: Admin HTTP endpoints bind to localhost only and are never exposed on the public interface.
