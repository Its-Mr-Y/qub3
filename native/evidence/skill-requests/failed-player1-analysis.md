Real build1 succeeded, but first native skills player FAILED before any requests:
worker asserted an invented default interceptor/dash; actual disposable station
fixture preserves original default hull rather than guaranteeing interceptor.
Retained JSON/runner1 and all479source hashes unchanged. Fix only test expectation:
read accepted own hull and source hull->skill mapping, assert actual card matches,
then require same original hull/skill after reconnect. No loadout/gameplay/HP/
server/private outcome change; no weak permission/death/world/scope guard.
