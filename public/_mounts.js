// Fixed sector fittings. Model parts share geometry and materials across ships and damage stages.
const mountCube = new T.BoxGeometry(1, 1, 1);
const mountMetal = new T.MeshLambertMaterial({ color: 0x586574 });
const mountBand = new T.MeshLambertMaterial({ color: 0xa6b7c1 });
const mountStripe = new T.MeshBasicMaterial({ color: 0xe49c4e });
const mountOrigin = new T.Vector3();
const mountOrientation = new T.Quaternion();

function mountBlock(group, material, x, y, z, width, height, length) {
  const part = new T.Mesh(mountCube, material);
  part.position.set(x, y, z);
  part.scale.set(width, height, length);
  group.add(part);
}

function updateHullMounts(ship) {
  const mesh = ship.mesh;
  if (!mesh || ship.capital) return;
  const layout = ship.mount;
  const key = layout ? layout.hold + '/' + layout.winch : '';
  if (mesh.userData.mountKey === key) return;
  mesh.userData.mountKey = key;
  const old = mesh.userData.mountParts;
  if (old) mesh.remove(old);
  mesh.userData.mountParts = null;
  if (!layout || (layout.hold === 'center' && layout.winch === 'center')) return;

  const parts = new T.Group();
  parts.name = 'Hull mounts';
  if (layout.hold === 'racks') {
    const geometry = mesh.userData.visualShip.body;
    if (!geometry.boundingBox) geometry.computeBoundingBox();
    const bounds = geometry.boundingBox;
    const span = Math.max(Math.abs(bounds.min.x), Math.abs(bounds.max.x));
    const length = (bounds.max.z - bounds.min.z) * 0.43;
    for (const side of [-1, 1]) {
      const x = side * span * 0.84;
      const y = -0.35;
      mountBlock(parts, mountBand, x * 0.55, y, 0, Math.abs(x), 0.22, 0.48);
      mountBlock(parts, mountMetal, x, y - 0.28, 0, 0.82, 0.86, length);
      for (const z of [-length * 0.32, length * 0.32]) {
        mountBlock(parts, mountStripe, x, y - 0.28, z, 0.86, 0.9, 0.18);
      }
    }
  }
  if (layout.winch !== 'center') {
    const socket = S.fishAnchor(ship, mountOrigin, mountOrientation).divideScalar(mesh.scale.x);
    mountBlock(parts, mountBand, socket.x * 0.5, socket.y + 0.26, socket.z, Math.abs(socket.x) + 0.32, 0.22, 0.42);
    mountBlock(parts, mountMetal, socket.x, socket.y + 0.1, socket.z, 0.57, 0.32, 0.55);
  }
  mesh.add(parts);
  mesh.userData.mountParts = parts;
}

function renderMountControls() {
  const hull = (P?.lo || me.lo).hull;
  const layout = S.mountLayout(me.mounts?.[hull]);
  const capacity = S.cargoCap(hull, me.skills?.hauling, me.fit, layout);
  const handling = S.mountHandling(hull, layout, capacity);
  $('#ship-mounts').disabled = G.sector !== 'hub';
  $('#hold-mount').value = layout.hold;
  $('#winch-mount').value = layout.winch;
  $('#mount-readout').textContent =
    HULLS[hull].name +
    ' · ' +
    capacity +
    ' cargo · ' +
    Math.round(handling.turn * 100) +
    '% turning and ' +
    Math.round(handling.brake * 100) +
    '% braking force at full load';
  const hold =
    layout.hold === 'racks'
      ? 'Wing racks add capacity and free the center for a fitted shield booster.'
      : 'The center hold keeps cargo close to the turning axis.';
  const winch =
    layout.winch === 'center'
      ? 'The centerline winch pulls straight.'
      : 'A tight line on this side can swing your bow.';
  $('#mount-effect').textContent = hold + ' ' + winch;
}

$('#ship-mounts').addEventListener('change', () => {
  if (G.sector !== 'hub' || !P) return;
  const hold = $('#hold-mount').value;
  const winch = $('#winch-mount').value;
  send({ t: 'mount', hull: P.lo.hull, hold, winch });
  // The active hull and controls reflect the server's accepted fitting.
  renderMountControls();
});
