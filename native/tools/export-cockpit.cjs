// Offline conversion only: execute the reviewed browser constructor, never JavaScript in the player.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const T = require(root + '/node_modules/three');
T.ColorManagement.enabled = false;
const file = 'public/_cockpit.js';
const source = fs.readFileSync(path.join(root, file), 'utf8');
const hash = b => crypto.createHash('sha256').update(b).digest('hex');
function construct() {
  const camera = new T.PerspectiveCamera(70, 16 / 9, 0.5, 12000);
  const group = new T.Group();
  group.visible = true;
  const context = vm.createContext({
    T,
    cam: camera,
    COCK: group,
    document: { createElement: () => ({ getContext: () => ({ clearRect() {} }) }) },
  });
  vm.runInContext(
    source +
      '\nthis.api={buildLivingCockpit,cockpitLayout,cockpitCoverage,cockpitScreens,cockpitLamps,get deck(){return cockpitDeck;}};',
    context,
  );
  context.api.buildLivingCockpit(group);
  return { ...context.api, camera, group };
}
function exportModel() {
  const api = construct();
  api.group.updateMatrixWorld(true);
  const meshes = [];
  api.group.traverse(o => {
    if (!o.isMesh) return;
    const g = o.geometry,
      m = o.material;
    const normalMatrix = new T.Matrix3().getNormalMatrix(o.matrixWorld);
    const p = [],
      n = [],
      v = new T.Vector3();
    for (let i = 0; i < g.attributes.position.count; i++) {
      v.fromBufferAttribute(g.attributes.position, i).applyMatrix4(o.matrixWorld);
      p.push(v.x, v.y, v.z);
      if (g.attributes.normal) {
        v.fromBufferAttribute(g.attributes.normal, i).applyNormalMatrix(normalMatrix);
        n.push(v.x, v.y, v.z);
      }
    }
    const screen = api.cockpitScreens.find(s => s.mesh === o);
    const lamp = Object.keys(api.cockpitLamps).find(k => api.cockpitLamps[k] === o);
    meshes.push({
      id: screen?.id || lamp || '',
      order: o.renderOrder,
      positions: p,
      normals: n,
      indices: g.index ? Array.from(g.index.array) : Array.from({ length: p.length / 3 }, (_, i) => i),
      uv: g.attributes.uv ? Array.from(g.attributes.uv.array) : [],
      material: {
        color: [m.color.r, m.color.g, m.color.b, m.opacity],
        basic: !!m.isMeshBasicMaterial,
        metalness: m.metalness || 0,
        roughness: m.roughness ?? 1,
        transparent: m.transparent,
        doubleSided: m.side === T.DoubleSide,
        depthTest: m.depthTest,
        depthWrite: m.depthWrite,
      },
    });
  });
  const coverage = [];
  for (const fov of [60, 70, 80, 100, 110])
    for (const aspect of [9 / 16, 1, 16 / 9, 21 / 9, 32 / 9]) {
      api.camera.fov = fov;
      api.camera.aspect = aspect;
      api.camera.updateProjectionMatrix();
      api.cockpitLayout();
      coverage.push({ fov, aspect, fit: api.deck.scale.x, ...api.cockpitCoverage() });
    }
  return {
    format: 'QUB3-COCKPIT-1',
    sourceHashes: { [file]: hash(source) },
    meshes,
    screens: api.cockpitScreens.map(({ id, title, canvas }) => ({
      id,
      title,
      width: canvas.width,
      height: canvas.height,
    })),
    coverage,
  };
}
function verifyExport(bytes) {
  if (bytes !== JSON.stringify(exportModel())) throw Error('Cockpit source/export mismatch');
}
if (require.main === module) {
  const out = path.join(root, 'native/Unity/Assets/Resources/OriginalCockpit');
  const model = exportModel();
  const bytes = JSON.stringify(model);
  if (process.argv.includes('--verify')) {
    verifyExport(fs.readFileSync(path.join(out, 'cockpit.json'), 'utf8'));
  } else {
    fs.mkdirSync(out, { recursive: true });
    fs.writeFileSync(path.join(out, 'cockpit.json'), bytes);
  }
  if (model.coverage.some(c => c.missed)) throw Error('Original cockpit coverage regression');
  console.log(
    JSON.stringify({
      meshes: model.meshes.length,
      triangles: model.meshes.reduce((n, m) => n + m.indices.length / 3, 0),
      screens: model.screens,
      coverageCases: model.coverage.length,
      bytes: Buffer.byteLength(bytes),
      sha256: hash(bytes),
    }),
  );
}
module.exports = { construct, exportModel, verifyExport };
