"""Narrow source-pin checks; no Unity, player, auth or fixture execution."""
from pathlib import Path
p = Path(__file__).resolve().parents[3]
a=(p/'public/_partA.js').read_text(); b=(p/'public/_partB.js').read_text()
c=(p/'native/Unity/Assets/QUB3/Core/SourceDeathParticlePolicy.cs').read_text()
r=(p/'native/Unity/Assets/QUB3/Runtime/NativeDeathParticles.cs').read_text()
f=(p/'native/Unity/Assets/QUB3/Runtime/NativeFlashPool.cs').read_text()
checks = {
 'source quality thresholds': "'low' ? 30 : me.set.quality === 'medium' ? 60 : 90" in b and 'Quality.Low ? 30 : quality == Quality.Medium ? 60 : 90' in c,
 'source sparks and colors': "me.set.quality === 'low' ? 14 : 40" in b and '0xffd27a, 0xff8a3d, 0xfff4d6' in b and '0xffd27a, 0xff8a3d, 0xfff4d6' in c,
 'source flashes and durations': 'flash(s.pos, s.r * 14, 0xffb060, 0.7)' in b and 'flash(s.pos, s.r * 6, 0xffffff, 0.25)' in b and 'death.Radius * 14' in c and 'death.Radius * 6' in c,
 'source drag and finite pools': 'const PMAX = 1600' in a and 'let i = 0; i < 48' in a and 'ParticleCapacity = 1600, FlashCapacity = 48' in c and 'Math.Exp(-p.Drag*dt)' in c,
 'source colors and special hulls': 'const all = s.mesh.userData.all' in b and 'public static IReadOnlyList<SourceDeathParticlePolicy.Voxel> Snapshot' in r and 'if (capital) return Array.Empty' in r and 'catalog["garden"]?[skin]' in r,
 'accepted only and rebase': 'death.Accepted' in c and 'pose.ScopeSpawn' not in r and 'view.Relative(p.Position)' in r and 'view.Relative(f.Position)' in f,
 'no invented combat hit': 'newProj(' not in r and 'CombatPresentation' not in r,
}
for name, ok in checks.items(): print(('PASS' if ok else 'FAIL')+' '+name)
if not all(checks.values()): raise SystemExit(1)
