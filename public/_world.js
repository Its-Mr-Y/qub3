// Living-world visuals. Shared collision surfaces and motion remain in shared.js.
const hubMotion = [],
  GARDEN_GEO = new Map(),
  CAPITAL_GEO = new Map();
function gardenGeo(lo) {
  const k = lo.skin + '|' + lo.hull;
  if (GARDEN_GEO.has(k)) return GARDEN_GEO.get(k);
  const d = GARDEN_DATA[lo.skin],
    pal = d.palette.map(p => new T.Color(p[0])),
    solid = new Set(d.vox.map(v => key(...v))),
    body = [],
    glow = [],
    all = [];
  let radius = 0,
    ez = 0;
  for (const v of d.vox) radius = Math.max(radius, Math.hypot(v[0], v[1], v[2]) + 0.87);
  const scale = (HULLS[lo.hull].r * 0.94) / radius;
  for (const [x, y, z, c] of d.vox) {
    const col = pal[c],
      v = [x, y, z, col.r, col.g, col.b];
    (d.palette[c][1] ? glow : body).push(v);
    all.push([(x * scale) / VOX, (y * scale) / VOX, (z * scale) / VOX, col.r, col.g, col.b]);
    if (d.palette[c][1]) ez = Math.max(ez, z);
  }
  const g = {
    body: geoOf([voxGeo(body, scale, solid)]),
    glow: geoOf([voxGeo(glow, scale, solid)]),
    all,
    ez: (ez * scale) / VOX,
  };
  GARDEN_GEO.set(k, g);
  return g;
}
function renderGardenOptions() {
  const e = $('#garden-options');
  if (!e) return;
  const owned = (me.cosmetics || []).filter(k => GARDEN_DATA[k]);
  e.hidden = !owned.length;
  e.innerHTML = owned.length
    ? '<h3>Garden Squadron</h3><p class="note">Reco’s six designs · cosmetic hulls · your ship stats stay the same.</p><div class="opts">' +
      ['', ...owned]
        .map(
          k =>
            `<button class="opt" data-g="skin" data-k="${k}" aria-pressed="${(me.lo.skin || '') === k}"><b>${k ? GARDEN_DATA[k].name : 'Standard hull'}</b></button>`,
        )
        .join('') +
      '</div>'
    : '';
}
const GEAR_MAT = new T.MeshStandardMaterial({ color: 0x8299a6, metalness: 0.65, roughness: 0.4 }),
  GEAR_FOOT = new T.MeshStandardMaterial({ color: 0x263844, metalness: 0.3, roughness: 0.8 }),
  GEAR_BOX = new T.BoxGeometry(1, 1, 1),
  gearPaintMaterials = new Map();
function landingGearMaterials(index) {
  const paint = PAINTS[index];
  if (!paint) return [GEAR_MAT, GEAR_FOOT];
  if (!gearPaintMaterials.has(index)) {
    const finish = S.FINISHES[paint[2]];
    const leg = new T.MeshStandardMaterial({
      color: paint[1],
      metalness: finish?.metalness ?? GEAR_MAT.metalness,
      roughness: finish?.roughness ?? GEAR_MAT.roughness,
    });
    const foot = leg.clone();
    foot.color.multiplyScalar(0.55);
    gearPaintMaterials.set(index, [leg, foot]);
  }
  return gearPaintMaterials.get(index);
}
function addLandingGear(g, lo) {
  const r = HULLS[lo.hull].r,
    geo = g.children[0].geometry;
  geo.computeBoundingBox();
  const [legMaterial, footMaterial] = landingGearMaterials(lo.gearPaint);
  const bb = geo.boundingBox,
    top = clamp(bb.min.y * 0.7, -r * 0.75, r * 0.2),
    bottom = -S.landingHeight(lo) / HULLS[lo.hull].size + r * 0.09,
    span = top - bottom,
    ax = Math.min(r * 0.42, Math.max(Math.abs(bb.min.x), Math.abs(bb.max.x)) * 0.5),
    az = Math.min(r * 0.45, Math.max(Math.abs(bb.min.z), Math.abs(bb.max.z)) * 0.45),
    gear = new T.Group();
  for (const [x, z] of [
    [-ax, az],
    [ax, az],
    [0, -az],
  ]) {
    const leg = new T.Mesh(GEAR_BOX, legMaterial);
    leg.position.set(x, (top + bottom) / 2, z);
    leg.scale.set(0.08 * r, span, 0.08 * r);
    gear.add(leg);
    const foot = new T.Mesh(GEAR_BOX, footMaterial);
    foot.position.set(x, bottom - r * 0.045, z);
    foot.scale.set(0.26 * r, 0.09 * r, 0.34 * r);
    gear.add(foot);
  }
  gear.scale.y = 0.001;
  gear.visible = false;
  g.add(gear);
  g.userData.gear = gear;
}
function buildCapital(kind) {
  let cached = CAPITAL_GEO.get(kind);
  const evil = kind === 'dreadnought';
  if (!cached) {
    const body = [],
      glow = [],
      cols = [
        new T.Color(evil ? 0x383e50 : 0xa9bec7),
        new T.Color(evil ? 0x171d2b : 0x283f50),
        new T.Color(evil ? 0xba544c : 0xdcc38b),
        new T.Color(evil ? 0xff493b : 0x70ffe7),
      ];
    const put = (x, y, z, w, h, d, c = 0) => {
      const g = new T.BoxGeometry(w, h, d).toNonIndexed();
      g.translate(x, y, z);
      const a = { P: [...g.attributes.position.array], N: [...g.attributes.normal.array], C: [] };
      for (let i = 0; i < a.P.length / 3; i++) a.C.push(cols[c].r, cols[c].g, cols[c].b);
      (c === 3 ? glow : body).push(a);
      g.dispose();
    };
    // Layered armored keel, split bow, flight deck and a raised bridge.
    put(0, 0, 0, 72, 48, 320);
    put(0, -20, 10, 88, 12, 270, 1);
    put(0, 28, 35, 58, 16, 180);
    put(0, 45, 85, 44, 22, 70, 1);
    put(0, 60, 80, 65, 12, 34);
    put(0, 60, 62, 57, 5, 2, 3);
    for (const sx of [-1, 1]) {
      put(sx * 52, -4, 5, 30, 30, 270);
      put(sx * 76, -2, 45, 27, 42, 170, 1);
      put(sx * 54, 2, -147, 28, 30, 48);
      put(sx * 82, 18, 48, 32, 5, 130, 2);
      put(sx * 48, -3, -25, 2, 5, 235, 3);
      put(sx * 52, 2, 144, 23, 20, 5, 3);
      for (let z = -118; z <= 130; z += 24) {
        put(sx * 39, 14, z, 8, 30, 6, 2);
        put(sx * 37, 26, z, 12, 6, 9, 1);
        put(sx * 38, 30, z, 10, 2, 5, 3);
      }
      for (const z of [-90, -20, 55]) {
        put(sx * 66, 25, z, 18, 12, 18, 1);
        put(sx * 66, 31, z - 15, 5, 5, 30, 2);
      }
      for (let z = -110; z < 115; z += 15) put(sx * 36, 2, z, 2, 3, 7, 3);
    }
    if (evil) {
      for (const sx of [-1, 1]) {
        put(sx * 78, 12, -75, 24, 65, 12, 1);
        put(sx * 78, 47, -75, 12, 10, 16, 3);
        put(sx * 34, 52, -115, 12, 66, 16, 2);
      }
      put(0, 38, -75, 20, 9, 125, 3);
    }
    put(0, 1, 163, 56, 28, 4, 3);
    put(0, 31, -75, 46, 2, 60, 1);
    for (let z = -95; z < -44; z += 12) put(0, 33, z, 6, 1, 5, 3);
    put(0, 80, 88, 3, 32, 3, 2);
    cached = { body: geoOf(body), glow: geoOf(glow) };
    CAPITAL_GEO.set(kind, cached);
  }
  const g = new T.Group();
  g.add(new T.Mesh(cached.body, MAT_BODY), new T.Mesh(cached.glow, MAT_GLOW));
  const ec = new T.Color(evil ? 0xff493b : 0x70ffe7),
    eng = new T.Sprite(new T.SpriteMaterial({ map: GLOW, color: ec, depthWrite: false, blending: T.AdditiveBlending }));
  eng.position.set(0, 0, 170);
  g.add(eng);
  g.userData = { all: [], eng, visualShip: cached, ecIdle: ec.clone(), ecBoost: ec.clone() };
  return g;
}
function buildLivingHub() {
  const hub = new T.Group();
  hub.name = 'The Commons · 1.5 km spindle';
  havenGroup.add(hub);
  const mats = {
    hull: new T.MeshStandardMaterial({ color: 0x93a9b8, metalness: 0.6, roughness: 0.5 }),
    dark: new T.MeshStandardMaterial({ color: 0x1c3040, metalness: 0.65, roughness: 0.55 }),
    deck: new T.MeshStandardMaterial({ color: 0x314956, metalness: 0.4, roughness: 0.75 }),
    gold: new T.MeshStandardMaterial({ color: 0xcba56e, metalness: 0.7, roughness: 0.35 }),
    light: new T.MeshBasicMaterial({ color: 0x72ecdc }),
    window: new T.MeshBasicMaterial({ color: 0xffd9a0 }),
  };
  hubResources.push(...Object.values(mats));
  mats.light.userData.visualBloom = mats.window.userData.visualBloom = true;
  const mesh = (geo, mat, parent = hub) => {
      const o = new T.Mesh(geo, mat);
      o.userData.visualSurface = !mat.isMeshBasicMaterial;
      parent.add(o);
      return o;
    },
    torus = (r, t, y, mat, parent = hub) => {
      const o = mesh(new T.TorusGeometry(r, t, 6, 128), mat, parent);
      o.rotation.x = Math.PI / 2;
      o.position.y = y;
      return o;
    };
  const spindle = new T.Group();
  hub.add(spindle);
  hubMotion.push({ o: spindle, speed: 0.018 });
  mesh(new T.CylinderGeometry(18, 230, 750, 32), mats.hull, spindle).position.y = 625;
  mesh(new T.CylinderGeometry(230, 18, 750, 32), mats.dark, spindle).position.y = -125;
  torus(231, 8, 250, mats.gold, spindle);
  torus(232, 1.3, 260, mats.light, spindle);
  // Thin ribs, observation windows and lift cars establish the overwhelming scale.
  const box = new T.BoxGeometry(1, 1, 1),
    buckets = {};
  const put = (x, y, z, w, h, d, k, rot = 0, parent = spindle) => {
    const key = k + (parent === hub ? 'static' : 'spin');
    (buckets[key] || (buckets[key] = { mat: mats[k], parent, items: [] })).items.push({
      p: [x, y, z],
      s: [w, h, d],
      rot,
    });
  };
  for (let i = 0; i < 32; i++) {
    const a = (i * Math.PI) / 16;
    for (let y = -430; y < 980; y += 28) {
      const r = 230 - (Math.abs(y - 250) * 212) / 750 + 1;
      put(Math.sin(a) * r, y, Math.cos(a) * r, i % 4 ? 3 : 6, 19, 2, i % 4 ? 'window' : 'gold', a);
    }
    if (i % 4 === 0) {
      const car = mesh(new T.BoxGeometry(9, 18, 9), mats.light, spindle);
      car.userData.angle = a;
      hubMotion.push({ o: car, lift: i });
    }
  }
  const shape = new T.Shape();
  shape.absarc(0, 0, 620, 0, Math.PI * 2, false);
  const hole = new T.Path();
  hole.absarc(0, 0, 460, 0, Math.PI * 2, true);
  shape.holes.push(hole);
  const deck = mesh(new T.ExtrudeGeometry(shape, { depth: 24, bevelEnabled: false, curveSegments: 128 }), mats.deck);
  deck.rotation.x = Math.PI / 2;
  for (const r of [460, 620]) {
    torus(r, 3, 1, mats.gold);
    torus(r, 0.8, 5, mats.light);
  }
  const rotor = new T.Group();
  hub.add(rotor);
  hubMotion.push({ o: rotor, speed: -0.025 });
  torus(330, 6, 550, mats.gold, rotor);
  torus(331, 1, 557, mats.light, rotor);
  for (let i = 0; i < 12; i++) {
    const a = (i * Math.PI) / 6;
    const o = mesh(new T.BoxGeometry(13, 22, 35), mats.dark, rotor);
    o.position.set(Math.sin(a) * 330, 550, Math.cos(a) * 330);
    o.rotation.y = a;
  }
  const lower = new T.Group();
  hub.add(lower);
  hubMotion.push({ o: lower, speed: 0.035 });
  torus(390, 3, -190, mats.gold, lower);
  for (let i = 0; i < 24; i++) {
    const a = (i * Math.PI) / 12,
      o = mesh(new T.BoxGeometry(5, 4, 22), mats.light, lower);
    o.position.set(Math.sin(a) * 390, -190, Math.cos(a) * 390);
    o.rotation.y = a;
  }
  for (let i = 0; i < 128; i++) {
    const a = (i * Math.PI) / 64;
    for (const r of [472, 608]) put(Math.sin(a) * r, 1.3, Math.cos(a) * r, 2, 1, 7, i % 4 ? 'light' : 'gold', a, hub);
    put(Math.sin(a) * 540, -16, Math.cos(a) * 540, 3, 12, 154, 'dark', a, hub);
  }
  const label = (str, x, z) => {
    const c = document.createElement('canvas');
    c.width = 256;
    c.height = 128;
    const x2 = c.getContext('2d');
    x2.fillStyle = '#c8fff1';
    x2.font = '600 62px sans-serif';
    x2.textAlign = 'center';
    x2.fillText(str, 128, 88);
    const tex = new T.CanvasTexture(c),
      mat = new T.MeshBasicMaterial({ map: tex, transparent: true, depthWrite: false, side: T.DoubleSide });
    hubResources.push(tex, mat);
    const o = mesh(new T.PlaneGeometry(27, 13.5), mat);
    o.rotation.x = -Math.PI / 2;
    o.position.set(x, 1.3, z);
  };
  for (const [b, i] of S.HUB_PADS.map((b, i) => [b, i])) {
    const pad = torus(32, 0.5, 1.2, mats.light);
    pad.position.x = b.x;
    pad.position.z = b.z;
    label(String(i + 1).padStart(2, '0'), b.x, b.z);
    const a = (i * Math.PI) / 8;
    put(604 * Math.sin(a), 14, 604 * Math.cos(a), 8, 28, 8, 'gold', 0, hub);
    put(604 * Math.sin(a), 30, 604 * Math.cos(a), 10, 3, 10, 'light', 0, hub);
  }
  const guideMat = new T.MeshBasicMaterial({
    color: 0x9effdf,
    transparent: true,
    opacity: 0.85,
    depthWrite: false,
    toneMapped: false,
  });
  hubResources.push(guideMat);
  const guide = torus(30, 1.1, 2.6, guideMat);
  guide.name = 'docking-guide';
  guide.visible = false;
  for (const { mat, parent, items } of Object.values(buckets)) {
    const im = new T.InstancedMesh(box, mat, items.length),
      obj = new T.Object3D();
    items.forEach((b, i) => {
      obj.position.set(...b.p);
      obj.scale.set(...b.s);
      obj.rotation.y = b.rot;
      obj.updateMatrix();
      im.setMatrixAt(i, obj.matrix);
    });
    im.frustumCulled = false;
    im.userData.visualSurface = !mat.isMeshBasicMaterial;
    parent.add(im);
  }
}
function livingFrame(dt) {
  if (G.sector === 'hub') {
    const t = srvNow() / 1000;
    for (const m of hubMotion) {
      if (m.speed) m.o.rotation.y = t * m.speed;
      else {
        const y = -420 + ((t * 14 + m.lift * 110) % 1320),
          r = 230 - (Math.abs(y - 250) * 212) / 750 + 9;
        m.o.position.set(Math.sin(m.o.userData.angle) * r, y, Math.cos(m.o.userData.angle) * r);
      }
    }
  }
  cockpitClock -= dt;
  if (cockpitClock <= 0) {
    cockpitClock = 0.1;
    cockpitInstruments();
  }
}
