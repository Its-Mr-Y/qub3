# QUB3

A voxel space MMO combining 6-DOF flight and combat with persistent mining, space fishing, tiered RPG gear, dynamic world bosses, instanced strikes/raids, and a 2-faction orbital warfront.

Built with a **native Unity 6000 (C#) client** for Windows x64 and Universal macOS (`arm64` + `x86_64`), backed by an **authoritative 30 Hz Node.js server** and self-updating desktop launchers.

---

## Architecture at a Glance

```mermaid
flowchart LR
  Client["Unity 6000 Client (C# / HLSL)<br/>Windows x64 & Universal macOS"] <-->|WebSocket 30 Hz + HTTPS| Server["Authoritative Server<br/>Node.js + ws (server.js)"]
  Launcher["Self-Updating Launchers<br/>WinForms (.NET) & macOS (.app)"] -->|OTA manifests + SHA-256 zips| Server
  Server --> MMO["Modular MMO Services (mmo/)<br/>Progression, Loot, Bosses, Guilds,<br/>Crucible Warfront, Strikes/Raid, Market"]
  Server --> Shared["Shared Physics & Catalog<br/>(shared.js)"]
  Server --> Store["Persistence Layer<br/>JSON Save/Ledger + WAL DB"]
```

| Layer | Stack |
| --- | --- |
| **Native Client** | Unity `6000.0.62f1` (C#, Built-in Render Pipeline, New Input System, custom HLSL shaders & procedural DSP audio) |
| **Authoritative Server** | Node.js 24, HTTP + `ws` WebSockets, 30 Hz simulation loop |
| **Shared Simulation Rules** | `shared.js` — physics constants, ship/weapon catalogs, sector definitions, and Hub collision geometry |
| **MMO Backend (`mmo/`)** | Modular services for Progression (Lv 1–60), Tiered/God-Roll Loot & 1-of-1 Relics, Meta-Events & World Bosses, Guilds & Guild Halls, Crucible Warfront, Instanced Strikes/Raid, Contracts/Bounties, and Player Market |
| **Persistence** | `store.js` (atomic flushed JSON save + transaction ledger) & `mmo/db.js` (crash-safe WAL database) |
| **Desktop Launchers** | Zero-dependency Windows (`.NET 4.8` WinForms) & macOS (`.app` / `.dmg`) self-updating launchers |

---

## Key Features

- **The Hub & 6 Level-Scaled PvE Gates**: A hollow-cube megastructure with 6 orbiting docking discs and 6 level-banded open-world sectors (*Haven* Lv 1–10 → *Velvet Abyss* Lv 10–20 → *The Drift* Lv 20–30 → *The Foundry* Lv 30–40 → *Shattered Reach* Lv 40–50 → *Black Rim* Lv 50–60), each with unique 3D landmarks, ambient weather, and scaled enemies.
- **Dynamic World Events & 3D World Bosses**: Multi-stage GW2-style sector meta-events culminating in physically shootable 3D World Bosses with phase shields, enrage states, 3D waypoints, and Bronze/Silver/Gold payouts.
- **Combat, Builds & 8 Weapon Families**: Pulse Laser, Kinetic Autocannon, Homing Rockets, Railgun, Scatter Flak, Plasma Mortar, Arc Emitter, Rotary Gatling, plus a dedicated **Repair Medbeam** & Healing skill tree. RPG gear stats (`ATK`, `DEF`, `DEX`, `AGI`, `HEAL`), Mk I–V weapon tiers, build presets, and 1-of-1 Server Relics.
- **Endgame PvE & PvP**: Physically flyable 3D **Strikes** (3–5p) and **Flagship Raid** (8–10p, 3 wings), **The Crucible** 2-team auto-balanced orbital Warfront (separate from Guilds), and normalized **Ranked PvP** arenas.
- **Space Fishing, Mining & Economy**: 24-node Verlet physics fishing chain, 36 voxel cloud creatures + salvage hacking, asteroid mining, crafting, Daily/Weekly Quests & Nova Token Shop, Guilds & upgradeable Guild Halls, and a Player Market.
- **Customizable Graphics & UI**: Quality presets from Low to **Cinematic / Ultra+** (ray-marched SSR, SSAO, volumetric god rays, SSAA up to 150%, dynamic point lights), 9 HUD color themes + custom RGB, and `75%–150%` UI scaling.

---

## Project Structure

```text
qub3/
├── server.js               # Authoritative 30 Hz game server, HTTP API & WebSocket router
├── shared.js               # Shared flight/collision physics, sector specs & gear/weapon catalog
├── store.js                # Atomic pilot save persistence & transaction ledger
├── accounts.js             # Account auth, sessions, passwords & pilot ownership
├── site.js / approvals.js  # Playtest landing site, signup queue & magic /join flow
├── monitor.js              # Live telemetry & server monitor API
├── mmo/                    # Modular MMO backend services + isolated test suites
│   ├── db.js               # Crash-safe WAL database (relics, market, raid lockouts, guilds)
│   ├── progression.js      # Pilot Level 1–60 XP curves & unlocks
│   ├── loot.js             # Tiered/god-roll gear, RPG stats, perks & 1-of-1 Server Relics
│   ├── meta-events.js      # 6-gate dynamic meta-events & 3-phase World Bosses
│   ├── wvw.js              # The Crucible 2-team orbital Warfront
│   ├── instances.js        # Flyable 3D Strikes, 8–10p Flagship Raid & Group Finder (LFG)
│   ├── guilds.js           # Guilds, ranks, shared vault & Guild Hall buffs
│   ├── contracts.js        # NPC faction contracts, hauling jobs & player bounties
│   ├── quests.js           # Daily/Weekly quests, Nova Token shop & timed boons
│   ├── mmo-economy.js      # Player gear marketplace & seasonal leaderboards
│   └── social-hub.js       # Docked direct trading, pilot inspect & multi-channel chat
├── native/
│   ├── Unity/              # Unity 6000.0.62f1 project (C# runtime, core sim, HLSL shaders)
│   ├── Launcher/           # Self-updating Windows (.NET) & macOS launcher sources
│   └── tools/              # Disposable local fixture server & art/audio/metadata validators
├── docs/                   # Architecture, development setup, deployment & review docs
├── tests/ & test-support/  # Unit, protocol, save-safety & integration test suites
└── tools/                  # Build checks, asset utilities & release tooling
```

---

## Local Development & Testing

Requires **Node.js 24+** (or 20.19+) and **pnpm 11.25.0**.

```sh
pnpm install --frozen-lockfile

# Run unit & save-safety tests
node test-support/run.cjs --unit

# Run all MMO backend & E2E suites
pnpm test:mmo

# Start a disposable local fixture server for Unity development
node native/tools/local-server.cjs
```

For Unity client builds, launcher builds, and full server setup, see:
- [Architecture & Source Map](docs/architecture.md)
- [Native Unity Client & Launcher Guide](native/README.md)
- [Developer Setup](docs/development.md)
- [Contributing](CONTRIBUTING.md)
