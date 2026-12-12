# Full QUB3 native acceptance checklist — NOT COMPLETE

Baseline: fetched reviewed `origin/main` **2b67c77bc6be24b82cf0e39433f7974e25cbb277**, refreshed after the Linux build. This freezes the reviewed source target, not proof that every unknown production behavior was enumerated. Main, live service and player data are unchanged. Native protocol v1.0 exposes Hub flight only; additive v1.1 permits Hub gear/docking/takeoff only; do not remove that guard to make missing features appear functional.

Machine-readable [inventory](live-feature-inventory.json) records 47 directly compared server message names, 15 source HTML screen/panel IDs, shared catalog hashes and 26 shipped art/audio files. It is a **lower-bound source inventory**, not an exhaustive runtime feature detector. Delegated/dynamic handlers, settings, help, administrative/support flows and hidden state transitions need manual review as well. No “all features complete” percentage is inferred from these counts.

Status: **tested** means the evidence named below exists; **partial** is not acceptance; **missing** remains unchecked. Every remaining item requires native implementation, recorded protocol/state coverage, authoritative rejection/security tests where applicable, browser comparison and real-player UI/input acceptance. Use only synthetic data.

| Area | Current native status | Required acceptance still outstanding |
|---|---|---|
| Existing account sign-in/logout | Tested against real local HTTP/cookie APIs | Signup, recovery, tester gating, name change, session expiry/ban/force logout UI; secure platform persistence |
| Same-pilot reconnect | Tested in actual Linux player | Server restart, prolonged loss, transaction-boundary reconnect, multiple concurrent clients, suspend/resume |
| Protocol negotiation | Tested v1.0/v1.1 opt-in and gear capability mask; existing browser preserved | Per-feature capabilities and additive versions before expanding out of Hub; malformed/flood/loss/reorder tests |
| Hub basic flight | Tested C# golden movement + actual Linux keyboard-event path | Mouse aiming, complete browser bindings, skill modifiers and physical input acceptance |
| Prediction/ack rewind/replay | Tested 81,600 flight/docking/reverse-limit steps, 2,720 checkpoints, original recorded wire replay | Complete flight/combat/skills/other-sector cases, 50/100/200ms jitter/loss/stall matrix |
| Controller | Input System mapping exists, partial menu navigation | Physical pad, hotplug, disconnect/replug, text entry, full UI focus, rebind/invert/deadzone/sensitivity |
| Sixteen voxel hulls | Complete default triangle-position comparison; appearance samples | Runtime equip/unlock/fit flows; all damaged hulls in real scene |
| 78 paints / 9 engine colors / 6 Garden skins | Catalog preserved; all source-derived appearance cases checked | Native unlock/equip/purchase flows, actual finish/highlight/material acceptance |
| Hub Commons station | Original mesh/material data + moving spindle/rings/lifts | Mechanic animation, dock terrace interactions, station facilities and exact surface-detail/enhanced rendering |
| Hub traffic/capital ships | Base visuals and replicated interpolation | Cargo/traffic/mount details, trails/gear/exhaust, correct hiding and occlusion policy |
| Whale | Original base mesh + authoritative position/direction | Articulation, phases, portal/cloud/attack VFX, sound, UI/gameplay state |
| Sky/panoramas | Original sector images + rotating star layer in native shader | All-sector transition acceptance, texture compression/seam/quality tests across APIs |
| Floating origin | Double simulation and double presentation smoothing; centimeter test at 1e9 | Real far-sector soak, particles/rope/audio/contact/marker/camera rebasing together |
| Camera | Radius-based live chase formula and boost FOV | Full cockpit geometry/instruments/screens, freecam, death/killcam/spectate and VR policy |
| HUD | Minimal native health/shield/speed/status/labels | Faithful full reticle/radar/cargo/boost/lead/lock/skills/tutorial/route/gate/nameplate/message layout |
| Native menus/settings | Sign-in and basic escape actions only | Full screen inventory, graphics/audio/input/accessibility/settings persistence and controller navigation |
| Tutorial/first outing | Missing native flow | Tutorial combat/training/objectives/routes/quest markers, completion/rewards |
| Hub docking/landing gear/repair | Partial: real Linux docking/takeoff/reconnect; 121 browser cases and 448 source gear transforms; 300s dock soak | Native station-service screens, damaged-ship repair/cargo unload acceptance, mechanic animation, hardware input and latency matrix |
| Haven, Drift, Black Rim | Missing native gameplay; panorama assets alone do not count | Streaming terrain/rocks/clouds/gates/warps, danger/cargo-loss/rejoin/ghost rules |
| Mining/salvage/hauling | Missing | Tools, asteroid depletion, cargo limits, yields, hauling fits, station transfers and server ledger outcomes |
| Crafting/refining/rigs/fit | Missing | Recipes, unlock/license costs, queue/cancel, weapons/shields/equipment/module modifications |
| Exchange/order book/economy | Missing | Buy/sell, orders, cancellation, credit/inventory concurrency, offline save marking and reconnect recovery |
| Fishing/chain/rope | Missing | Server-driven cast/bite/strain/wrapping/reel/catch/keep/tag/mark/release UI, bait and outcomes |
| Creature art/collection | Missing native integration | Every live species/variant/rarity, capture animation, collection/logbook panels |
| Weapons/combat | Missing | All primary/secondary tools/weapons, projectiles/missiles/beam traces, locks, cooldown/heat, hit rewind/results |
| Skills/consumables | Missing | All hull skills, repairs/flares/overcharge/cloak/shields, visible authoritative counters and cooldowns |
| Damage/death/respawn | Damage geometry exists; gameplay incomplete | Hit/shield/VFX/audio, debris, damage UI, deaths, respawn countdown, spectate and score/results |
| Bots/creatures/turrets | Base capital art only | All AI actors/presentation/events, boss/enemy effects, renderer pooling/visibility |
| Matches/practice/ranked/duels | Missing native flows | Lobby/queue/cancel/teams/results/Elo/MMR/leaderboard and reconnect/abandon rules |
| Parties/social/chat | Missing | Invite/join/leave/ready/party queue, chat access/mute/moderation, native text entry |
| Races/achievements/progression | Missing | Live race/quest/milestone/reward states, cosmetics/title/trail unlocks, persistence and notifications |
| Liveries/cosmetics/store | Base catalog/voxel colors only | Livery geometry/decals/studio, cosmetic equip/ownership/purchase/receipt flows and account linking |
| Native audio | Procedural engine placeholder | Faithful native soundtrack/playlist, positional SFX/whale/weapon/UI/rope/ambience, mixer controls and license provenance |
| Enhanced graphics | Source palette/basic lighting, Standard parameter approximation | Selective bloom, finish/clearcoat/env reflection, shadow quality/LOD, surface detail/crevice AO and combat/cloud VFX |
| Pools/GC/streaming | Mesh templates cached and Hub material batches retained | Bounded projectile/missile/flare/particle/rope pools, reset/exhaustion/GC and scene cleanup tests |
| Anti-cheat | Existing server checks retained; no third-party integration | EAC/BattlEye product/SDK/licensing/security/privacy decisions and supported-target tests |
| Performance | Actual short and final shadow-enabled 300s Linux software-renderer captures | Release/hardware GPU CPU/GPU/memory/load/latency distributions, crowded/combat/fishing/ten-reconnect leak scenes |
| Windows | BLOCKED: build module absent | Real native x64 build, D3D11/12, physical input/audio, profiling, signing/installer/updater |
| macOS | BLOCKED: module/hardware not verified | Apple Silicon/Intel/Metal, native session storage, signing/notarization and peripherals |
| Linux production | Development player only | Vulkan/OpenGL hardware, X11/Wayland/audio/distro/dependency/package matrix and release-like acceptance |
| Xbox | BLOCKED | Approval, selected hardware, NDA SDK/Unity module/license, identity/session/crossplay policy, devkit tests, certification |
| PlayStation | BLOCKED | Partner approval, target/SDK/module/license, identity/activities/session policy, devkit tests, certification |
| Nintendo | BLOCKED | Platform approval and explicit Switch/Switch 2 decision, SDK/module/license, identity/suspend/storage tests, certification |

No main merge, service deployment, live save/account migration, Steam upload or console submission is authorized. Desktop engine support is not console compatibility. [Technical requirements](TECHNICAL-REQUIREMENTS.md) retain the modern transport, prediction/lag-compensation, dedicated hosting, backend, anti-cheat, precision and pooling requirements without silently replacing Node authority.
