// Executes original browser voxel AO and finish policy; no Unity/Editor/player.
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const root = path.resolve(__dirname, '../../..');
const art = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const visual = fs.readFileSync(path.join(root, 'public/_visuals.js'), 'utf8');
const fx = fs.readFileSync(path.join(root, 'public/_visualfx.js'), 'utf8');
const vox = art.slice(
  art.indexOf('const FACES = [', art.indexOf('function sectorLook(name)')),
  art.indexOf('function geoOf(parts) {', art.indexOf('const FACES = [')),
);
const surfaces = visual.slice(
  visual.indexOf('const VIS_MATS = ['),
  visual.indexOf('function shipFinishMaterials(sg, enhanced) {'),
);
const grouping = art.slice(
  art.indexOf("let group = kk === 'k' ? 2 :"),
  art.indexOf('finish[group].push(v);', art.indexOf("let group = kk === 'k' ? 2 :")) + 'finish[group].push(v);'.length,
);
const envCode = visual.slice(
  visual.indexOf('function visualEnvironment(name) {'),
  visual.indexOf('// The main camera omits this layer.', visual.indexOf('function visualEnvironment(name) {')),
);
if (
  !vox.includes('AO[o / 3]') ||
  !surfaces.includes('envMapIntensity: 1.65') ||
  !grouping.includes('group = 3') ||
  !fx.includes('vVisualPosition.x*235.')
)
  throw Error('original finish source changed');
const faces = [];
class Color {
  constructor(value) {
    this.value = value;
    this.intensity = 1;
  }
  multiplyScalar(n) {
    this.intensity *= n;
    return this;
  }
}
class Material {
  constructor(props) {
    Object.assign(this, props);
  }
  dispose() {}
}
class MeshBasicMaterial extends Material {
  constructor({ color, ...rest }) {
    super({ ...rest, color: new Color(color) });
  }
}
class Scene {
  constructor() {
    this.children = [];
  }
  add(o) {
    this.children.push(o);
  }
}
class PlaneGeometry {
  constructor(w, h) {
    this.w = w;
    this.h = h;
  }
  dispose() {}
}
class Mesh {
  constructor(geometry, material) {
    this.geometry = geometry;
    this.material = material;
    this.position = { set: (...coords) => (this.coords = coords) };
  }
  lookAt() {}
}
const ctx = {
  T: {
    Color,
    MeshPhysicalMaterial: Material,
    MeshStandardMaterial: Material,
    MeshPhongMaterial: Material,
    PlaneGeometry,
    MeshBasicMaterial,
    Mesh,
    Scene,
    DoubleSide: 2,
    PMREMGenerator: class {
      fromScene(scene) {
        faces.push(scene);
        return { texture: scene };
      }
      dispose() {}
    },
  },
  MAT_BODY: {},
  R: {},
  VIS: { envs: new Map() },
  paintMaterials: new Map(),
};
vm.createContext(ctx);
vm.runInContext(
  vox +
    surfaces.replace('const paintMaterials = new Map();', '') +
    envCode +
    '\nthis.api={voxGeo,paintMaterial,VIS_MATS,visualEnvironment};',
  ctx,
);
const out = {
  surfaces: ctx.api.VIS_MATS.map(m => ({
    metalness: m.metalness,
    roughness: m.roughness,
    clearcoat: m.clearcoat || 0,
    coatRough: m.clearcoatRoughness || 0,
    environment: m.envMapIntensity,
  })),
  paint: [],
  groups: [],
  cavity: [],
  environments: {},
};
for (const paint of [
  { finishName: 'metal', surface: 'metal', roughness: 0.32, metalness: 0.59 },
  { finishName: 'matte', surface: 'matte', roughness: 0.55, metalness: 0.13 },
]) {
  const p = ctx.api.paintMaterial(paint, true);
  out.paint.push({
    metalness: p.metalness,
    roughness: p.roughness,
    clearcoat: p.clearcoat,
    coatRough: p.clearcoatRoughness,
    environment: p.envMapIntensity,
  });
}
for (const custom of [false, true])
  for (const trim of [false, true])
    for (const kk of 'pdlmkw') {
      ctx.kk = kk;
      ctx.finish = custom ? [[], [], [], []] : [[], [], []];
      ctx.trimPaint = trim;
      ctx.v = [0];
      vm.runInContext('(function(){' + grouping + '\nthis.group=group;}).call(this);', ctx);
      out.groups.push({ shade: kk, custom, trim, group: ctx.group });
    }
const cells = [
  [0, 0, 0],
  [1, 1, 0],
  [1, 0, 1],
  [1, 1, 1],
  [0, 1, 1],
  [-1, 0, 0],
];
const solid = new Set(cells.map(v => v.join(',')));
const geo = ctx.api.voxGeo([[0, 0, 0, 0.4, 0.5, 0.6]], 1, solid, null, true);
const nFace = geo.AO.length / 6;
for (let face = 0; face < nFace; face++)
  for (let j = 0; j < 6; j++) {
    const at = face * 6 + j,
      nx = geo.N[at * 3],
      ny = geo.N[at * 3 + 1],
      nz = geo.N[at * 3 + 2];
    const u = nx ? [0, 1, 0] : [1, 0, 0],
      w = [ny * u[2] - nz * u[1], nz * u[0] - nx * u[2], nx * u[1] - ny * u[0]];
    const px = geo.P[at * 3] - nx * 0.5,
      py = geo.P[at * 3 + 1] - ny * 0.5,
      pz = geo.P[at * 3 + 2] - nz * 0.5;
    const a = Math.sign(px * u[0] + py * u[1] + pz * u[2]),
      b = Math.sign(px * w[0] + py * w[1] + pz * w[2]);
    out.cavity.push({ nx, ny, nz, ux: u[0], uy: u[1], uz: u[2], wx: w[0], wy: w[1], wz: w[2], a, b, ao: geo.AO[at] });
  }
out.cells = cells;
const catalog = JSON.parse(
  fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/OriginalArt/catalog.json'), 'utf8'),
);
out.actualHulls = [];
for (const hull of ['fighter', 'frigate', 'oracle'])
  for (const stage of [0, 2, 3]) {
    const ship = catalog.ships[hull];
    const removed = new Set(ship.cuts.slice(0, Math.floor(ship.cuts.length * 0.1 * stage)));
    const surviving = ship.vox.filter(v => !removed.has(v.slice(0, 3).join(',')));
    const occupied = new Set(surviving.map(v => v.slice(0, 3).join(',')));
    const selected = surviving
      .filter(v =>
        [
          [1, 0, 0],
          [-1, 0, 0],
          [0, 1, 0],
          [0, -1, 0],
          [0, 0, 1],
          [0, 0, -1],
        ].some(n => !occupied.has([v[0] + n[0], v[1] + n[1], v[2] + n[2]].join(','))),
      )
      .slice(0, 3);
    const generated = ctx.api.voxGeo(
      selected.map(v => [v[0], v[1], v[2], 0.4, 0.5, 0.6]),
      1,
      occupied,
      null,
      true,
    );
    const samples = [];
    for (let f = 0; f < generated.AO.length / 6; f++) {
      const nx = generated.N[f * 18],
        ny = generated.N[f * 18 + 1],
        nz = generated.N[f * 18 + 2];
      const u = nx ? [0, 1, 0] : [1, 0, 0],
        w = [ny * u[2] - nz * u[1], nz * u[0] - nx * u[2], nx * u[1] - ny * u[0]];
      const centroid = [0, 0, 0];
      for (let j = 0; j < 6; j++) for (let k = 0; k < 3; k++) centroid[k] += generated.P[(f * 6 + j) * 3 + k] / 6;
      const cell = [
        Math.round(centroid[0] - nx * 0.5),
        Math.round(centroid[1] - ny * 0.5),
        Math.round(centroid[2] - nz * 0.5),
      ];
      for (let j = 0; j < 6; j++) {
        const at = f * 6 + j,
          delta = [
            generated.P[at * 3] - cell[0] - nx * 0.5,
            generated.P[at * 3 + 1] - cell[1] - ny * 0.5,
            generated.P[at * 3 + 2] - cell[2] - nz * 0.5,
          ];
        const a = Math.sign(delta[0] * u[0] + delta[1] * u[1] + delta[2] * u[2]),
          b = Math.sign(delta[0] * w[0] + delta[1] * w[1] + delta[2] * w[2]);
        samples.push({
          cell,
          nx,
          ny,
          nz,
          ux: u[0],
          uy: u[1],
          uz: u[2],
          wx: w[0],
          wy: w[1],
          wz: w[2],
          a,
          b,
          ao: generated.AO[at],
        });
      }
    }
    out.actualHulls.push({ hull, stage, count: surviving.length, samples });
  }

for (const sector of ['hub', 'haven', 'drift', 'rim', 'arena']) {
  const scene = ctx.api.visualEnvironment(sector);
  out.environments[sector] = {
    background: scene.background.value,
    tintScale: scene.background.intensity,
    panels: scene.children.map(o => ({
      w: o.geometry.w,
      h: o.geometry.h,
      pos: o.coords,
      color: o.material.color.value,
      intensity: o.material.color.intensity,
    })),
  };
}
fs.writeFileSync(path.join(__dirname, 'oracle.json'), JSON.stringify(out, null, 2) + '\n');
console.log(
  `EXEC original voxGeo AO ${out.cavity.length} corners, ${out.groups.length} groups, 3 materials, 2 paints, 5 six-panel sectors`,
);
