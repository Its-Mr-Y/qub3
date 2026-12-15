#!/usr/bin/env python3
"""Focused offline source-transform and renderer-lifecycle checks; not a Unity player test."""
from pathlib import Path
import math
import re
import sys

root = Path(__file__).resolve().parents[3]
original = (root / 'public/_world.js').read_text()
shared = (root / 'shared.js').read_text()
mechanic = (root / 'native/Unity/Assets/QUB3/Runtime/NativeHubDockMechanic.cs').read_text()
world = (root / 'native/Unity/Assets/QUB3/Runtime/WorldView.cs').read_text()
assert '604 * Math.sin(a)' in shared and '604 * Math.cos(a)' in shared
assert 'part.style !== \'gold\'' in original
assert '604 * Mathf.Sin(a)' in mechanic and '-604 * Mathf.Cos(a)' in mechanic
assert 'i * Mathf.PI / 8' in mechanic and 'PortCount = 16, SparkCount = 12' in mechanic
assert 'SourceDeathParticlePolicy.VoxelSize * size' in mechanic
assert 'NativeDeathParticles.Snapshot(actor.Loadout, stage' in mechanic
assert 'shipRotation * local' in mechanic and 'rotated.x * approach.z - rotated.z * approach.x' in mechanic
assert 'float height = rotated.y + (float)state.LandingHeight - 1.3f' in mechanic
assert '3 * Vector3.Dot(rotated, approach)' in mechanic
assert 'game.IsAdmittedOwnActor(actor)' in mechanic and 'game.WorldPresentationCurrent' in mechanic
assert 'game.World.' not in mechanic and 'Heal(' not in mechanic and 'game.Send' not in mechanic
assert 'hubDockMechanic?.Dispose();' in world
assert world.index('hubDockMechanic?.Dispose();') < world.index('OwnedUnityResources.Release(root);')
assert 'hubDockMechanic = new NativeHubDockMechanic(root.transform)' in world
assert 'hubDockMechanic.Tick(game, dockActor' in world
# Source x,y,z is reflected to native x,y,-z; the contact scoring is invariant.
for index in range(16):
    angle = index * math.pi / 8
    sx, sz = 604 * math.sin(angle), 604 * math.cos(angle)
    native_x, native_z = 604 * math.sin(angle), -604 * math.cos(angle)
    assert abs(sx - native_x) < 1e-12 and abs(sz + native_z) < 1e-12
for source_point in ((2.1, -0.8, -1.2), (-2.1, 0.3, 4.1)):
    px, py, pz = source_point
    ax, az = 0.8, 0.6
    original_score = (px * az - pz * ax) ** 2 + (py + 2.7 - 1.3) ** 2 - 3 * (px * ax + pz * az)
    native_point = px, py, -pz
    native_approach = ax, -az
    nx, ny, nz = native_point
    nax, naz = native_approach
    reflected_score = (nx * naz - nz * nax) ** 2 + (ny + 2.7 - 1.3) ** 2 - 3 * (nx * nax + nz * naz)
    assert abs(original_score - reflected_score) < 1e-10
print('PASS 16 reflected Hub hatches; 2 contact-score transforms; voxel-scale/mesh/lifecycle/source guards')
