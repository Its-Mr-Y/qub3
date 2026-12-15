"""Narrow original/server/native-preservation source pins; no fixture or player."""
from pathlib import Path
p=Path(__file__).resolve().parents[3]
browser=(p/'public/_partB.js').read_text()
server=(p/'server.js').read_text()
protocol=(p/'native-protocol.cjs').read_text()
shared=(p/'shared.js').read_text()
model=(p/'native/Unity/Assets/QUB3/Core/UtilityObjectPresentation.cs').read_text()
view=(p/'native/Unity/Assets/QUB3/Runtime/NativeUtilityObjects.cs').read_text()
checks={
 'source schema and key': "const key = a[0] === 't' ? 't' + a[1] : a[0] + a[1]" in browser and 'type+id.ToString(CultureInfo.InvariantCulture)' in model,
 'source 40x25 wall and opacity': 'WL_W = 40' in shared and 'WL_H = 25' in shared and '0.08 + 0.2 * a[12]' in browser and 'WallWidth = 40, WallHeight = 25' in model,
 'source mine visibility is Node-owned': 'this.objSnap(s.team)' in server and 'o.rev[t] > this.t' in server and 'S.MN_VIS' in server and 'new Dictionary<string,Row>' in model,
 'native snapshot preserves object field': '...snapshot' in protocol and 's: snapshot.s.map' in protocol and 'UtilitySnapshot' not in protocol,
 'source rotation and health': 'm.rotation.y += dt * 2' in browser and 'm.rotation.y += dt * 1.2' in browser and '0.45 + 0.45 * o.a[6]' in browser and 'Mathf.Rad2Deg' in view,
 'no speculative utility authority': 'Physics.' not in view and 'Session.Send' not in model and 'Damage(' not in view,
 'finite lifetime and rebase': 'Capacity = 512' in model and 'view.Relative(row.Position)' in view and 'view.Relative(a)' in view and 'OwnedUnityResources.Release' in view,
}
for name,ok in checks.items(): print(('PASS' if ok else 'FAIL')+' '+name)
if not all(checks.values()): raise SystemExit(1)
