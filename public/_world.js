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
// A lift inside each ring support opens at deck level. One local mechanic services the pilot.
let dockMechanic;
function buildDockMechanic(hub, mats, put) {
  const ports = [];
  for (const part of S.HUB_PARTS) {
    if (part.style !== 'gold') continue;
    const [x, , z] = part.p;
    ports.push(new T.Vector3(x, 0, z));
    put(x, 0.05, z, 3.6, 0.1, 3.6, 'gold', 0, hub);
    put(x, 0.12, z, 3.25, 0.06, 3.25, 'dark', 0, hub);
  }

  const bot = new T.Group(),
    head = new T.Group(),
    arm = new T.Group();
  bot.name = 'Dock mechanic';
  bot.visible = false;
  hub.add(bot);
  bot.add(head, arm);
  const cube = new T.BoxGeometry(1, 1, 1);
  const lids = new T.InstancedMesh(cube, mats.hull, ports.length * 2);
  const lid = new T.Object3D();
  lid.scale.set(1.52, 0.07, 3.05);
  function slideHatch(index, open) {
    for (const [half, side] of [
      [0, -1],
      [1, 1],
    ]) {
      lid.position.copy(ports[index]);
      lid.position.x += side * (0.8 + open * 1.45);
      lid.position.y = 0.19;
      lid.updateMatrix();
      lids.setMatrixAt(index * 2 + half, lid.matrix);
    }
    lids.instanceMatrix.needsUpdate = true;
  }
  for (let i = 0; i < ports.length; i++) slideHatch(i, 0);
  hub.add(lids);
  function block(parent, mat, x, y, z, w, h, d) {
    const o = new T.Mesh(cube, mat);
    o.position.set(x, y, z);
    o.scale.set(w, h, d);
    parent.add(o);
    return o;
  }
  block(bot, mats.gold, 0, 0.68, 0, 1.12, 0.78, 1);
  block(bot, mats.dark, 0, 0.65, -0.53, 0.74, 0.35, 0.12);
  for (const x of [-0.57, 0.57]) {
    for (const z of [-0.22, 0, 0.22]) block(bot, mats.dark, x, 0.83, z, 0.05, 0.16, 0.07);
  }
  block(bot, mats.dark, 0, 1.13, 0.04, 0.36, 0.22, 0.32);
  block(bot, mats.dark, -0.37, 1.23, -0.33, 0.08, 0.67, 0.08);
  block(bot, mats.window, -0.37, 1.58, -0.33, 0.14, 0.12, 0.14);
  head.position.set(0, 1.16, 0.04);
  block(head, mats.hull, 0, 0.24, 0, 1.15, 0.54, 0.58);
  block(head, mats.dark, 0, 0.24, 0.3, 1.04, 0.4, 0.1);
  for (const side of [-1, 1]) block(head, mats.light, side * 0.29, 0.24, 0.37, 0.24, 0.19, 0.08);
  const wheels = [];
  const tire = new T.CylinderGeometry(0.31, 0.31, 0.24, 10);
  for (const x of [-0.59, 0.59]) {
    for (const z of [-0.38, 0.38]) {
      const wheel = new T.Mesh(tire, mats.dark);
      wheel.position.set(x, 0.31, z);
      wheel.rotation.order = 'ZXY';
      wheel.rotation.z = Math.PI / 2;
      block(wheel, mats.gold, 0.1, -Math.sign(x) * 0.13, 0, 0.13, 0.06, 0.28);
      bot.add(wheel);
      wheels.push(wheel);
    }
  }
  arm.position.set(0.44, 0.83, 0.37);
  const tool = block(arm, mats.hull, 0, 0, 0.34, 0.16, 0.16, 0.68);
  block(arm, mats.dark, 0, 0, 0.19, 0.29, 0.28, 0.45);
  const nozzle = block(arm, mats.gold, 0, 0, 0.59, 0.24, 0.24, 0.26);
  const arc = block(arm, mats.light, 0, 0, 0.72, 0.16, 0.16, 0.16);
  arc.name = 'Welding arc';
  const tip = new T.Vector3(),
    stand = new T.Vector3(),
    localTip = new T.Vector3();
  const approach = new T.Vector3(),
    offset = new T.Vector3(),
    point = new T.Vector3();
  let port,
    hatchIndex,
    lastOpen = 0,
    shipMesh,
    progress = 0,
    duration = 1,
    returning = false,
    sparkTime = 0;

  function pickContact() {
    shipMesh = P.mesh;
    // Pick an exposed voxel facing the hatch, low enough for the tool to reach.
    let best = Infinity;
    const scale = VOX * shipMesh.scale.x,
      settledY = S.landingHeight(P.lo);
    for (const voxel of shipMesh.userData.all) {
      point.fromArray(voxel).multiplyScalar(scale).applyQuaternion(P.q);
      const lateral = point.x * approach.z - point.z * approach.x;
      const height = point.y + settledY - 1.3;
      const score = lateral * lateral + height * height - 3 * point.dot(approach);
      if (score < best) {
        best = score;
        localTip.fromArray(voxel).multiplyScalar(scale);
      }
    }
  }
  const cameraBasis = new T.Matrix4();
  function frameCamera() {
    // Follow the hatch above deck level, then frame the mechanic and its contact point together.
    const nearHull = clamp(1 - bot.position.distanceTo(stand) / 5, 0, 1);
    const focus = point.copy(bot.position);
    focus.y = Math.max(0.16, focus.y) + 0.95;
    focus.lerp(tip, nearHull * 0.42);
    const span = Math.max(2.7, nearHull * stand.distanceTo(tip) * 0.75);
    const distance = span / (Math.tan((cam.fov * Math.PI) / 360) * Math.min(1, cam.aspect));
    cam.position.set(0.76, 0.46, -0.5).applyQuaternion(bot.quaternion).multiplyScalar(distance).add(focus);
    // xrPose copies this world-space orientation to the rig before WebXR adds head motion.
    cam.quaternion.setFromRotationMatrix(cameraBasis.lookAt(cam.position, focus, cam.up));
  }
  function tick(dt) {
    const docked = dockedAtHub();
    if (docked && (!bot.visible || returning)) {
      const candidates = ports.filter(p => Math.hypot(p.x - P.pos.x, p.z - P.pos.z) > P.r + 3);
      if (!candidates.length) {
        bot.visible = false;
        return; // Current moving docks have no legacy mechanic hatches.
      }
      const next = candidates.reduce((a, b) => (a.distanceToSquared(P.pos) < b.distanceToSquared(P.pos) ? a : b));
      if (port !== next || !bot.visible) {
        if (lastOpen) slideHatch(hatchIndex, 0);
        progress = 0;
        lastOpen = 0;
      }
      port = next;
      hatchIndex = ports.indexOf(port);
      approach.subVectors(port, P.pos).setY(0).normalize();
      pickContact();
      duration = Math.max(0.9, port.distanceTo(P.pos) / 38);
      returning = false;
      bot.visible = true;
    }
    if (!bot.visible) return;
    if (docked) {
      if (P.mesh !== shipMesh) pickContact();
      tip
        .copy(localTip)
        .applyQuaternion(P.q)
        .add(P.pos)
        .addScaledVector(approach, VOX * shipMesh.scale.x * 0.5);
      stand.copy(tip).addScaledVector(approach, 1.8).setY(0.16);
    } else returning = true;
    progress = clamp(progress + ((returning ? -1 : 1) * dt) / (duration + 0.45), 0, 1);
    const elapsed = progress * (duration + 0.45);
    const travel = clamp((elapsed - 0.45) / duration, 0, 1);
    const open = clamp(elapsed / 0.18, 0, 1) * (1 - clamp((travel * port.distanceTo(stand)) / 3 - 1, 0, 1));
    if (open !== lastOpen) {
      slideHatch(hatchIndex, open);
      lastOpen = open;
    }
    bot.position.lerpVectors(port, stand, travel);
    bot.position.y = lerp(-2, 0.18, clamp((elapsed - 0.12) / 0.33, 0, 1));
    bot.rotation.y = Math.atan2(-approach.x, -approach.z);
    for (const wheel of wheels) wheel.rotation.y = (travel * port.distanceTo(stand)) / 0.31;
    const working = docked && progress === 1 && Math.abs(P.pos.y - S.landingHeight(P.lo)) < 0.4;
    arc.visible = working;
    head.rotation.z = working ? 0.12 * Math.sin(G.t * 2.4) : 0.07;
    if (working) {
      arm.getWorldPosition(offset);
      const length = offset.distanceTo(tip);
      arm.lookAt(tip);
      tool.scale.z = length;
      tool.position.z = length / 2;
      nozzle.position.z = Math.max(0.2, length - 0.18);
      arc.position.z = length;
      arc.scale.setScalar(0.15 + 0.13 * Math.abs(Math.sin(G.t * 19)));
      sparkTime -= dt;
      if (sparkTime <= 0) {
        sparkTime = 0.16;
        for (let i = 0; i < 3; i++) {
          offset.copy(approach).multiplyScalar(rnd(1, 3));
          offset.x += rnd(-1.6, 1.6);
          offset.z += rnd(-1.6, 1.6);
          offset.y = rnd(1, 3);
          spawnP(tip, offset, 0.34, 0.12, i ? 0xffb750 : 0xffebad);
        }
      }
    } else {
      arm.rotation.set(-0.6, 0, 0);
      nozzle.position.z = 0.59;
      tool.scale.z = 0.68;
      tool.position.z = 0.34;
    }
    if (returning && progress === 0) {
      bot.visible = false;
      shipMesh = null;
    }
  }
  return { bot, tick, frameCamera };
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
  const put = (x, y, z, w, h, d, k, rot = 0, parent = spindle, shape = '') => {
    const key = k + (parent === hub ? 'static' : 'spin') + shape;
    const bucket = buckets[key] || (buckets[key] = { mat: mats[k], parent, items: [] });
    const index = bucket.items.length;
    bucket.items.push({
      p: [x, y, z],
      s: [w, h, d],
      rot,
    });
    return { bucket, index };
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
  shape.absarc(0, 0, S.HUB_DOCK.outer, 0, Math.PI * 2, false);
  // A solid landing disc has no inner contour; Earcut rejects a zero-radius hole.
  if (S.HUB_DOCK.inner > 0) {
    const hole = new T.Path();
    hole.absarc(0, 0, S.HUB_DOCK.inner, 0, Math.PI * 2, true);
    shape.holes.push(hole);
  }
  const deck = mesh(new T.ExtrudeGeometry(shape, { depth: 24, bevelEnabled: false, curveSegments: 128 }), mats.deck);
  deck.rotation.x = Math.PI / 2;
  for (const r of [S.HUB_DOCK.inner, S.HUB_DOCK.outer].filter(r => r > 0)) {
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
  dockMechanic = buildDockMechanic(hub, mats, put);
  const partMaterials = { cube: 'hull', disc: 'deck', spire: 'gold', pylon: 'dark' };
  const discPartBase = S.HUB_PARTS.length - S.HUB_DISCS.length * 3;
  const movingDiscParts = [];
  S.HUB_PARTS.forEach((part, partIndex) => {
    const placed = put(
      ...part.p,
      ...part.size,
      partMaterials[part.style] || part.style,
      0,
      hub,
      part.style === 'pylon' ? 'pylon' : '',
    );
    if (partIndex < discPartBase) return;
    const discIndex = Math.floor((partIndex - discPartBase) / 3);
    movingDiscParts.push({
      ...placed,
      discIndex,
      yOffset: part.p[1] - S.HUB_DISCS[discIndex].y,
      size: part.size,
    });
  });
  for (const [key, bucket] of Object.entries(buckets)) {
    const { mat, parent, items } = bucket;
    const im = new T.InstancedMesh(hubPartGeometry(key, box), mat, items.length),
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
    bucket.mesh = im;
  }
  const discMotion = { discs: movingDiscParts, transform: new T.Object3D() };
  hubMotion.push(discMotion);
  updateHubDiscInstances(discMotion.discs, srvNow() / 1000, discMotion.transform);
}
function hubPartGeometry(key, box) {
  // Moving decks and pylons use the same circular cross sections as server ship collision.
  return key === 'deckstatic' || key === 'darkstaticpylon' ? new T.CylinderGeometry(0.5, 0.5, 1, 48) : box;
}
function updateHubDiscInstances(parts, serverSeconds, transform) {
  const positions = S.HUB_DISCS.map((_, i) => S.hubDiscPos(i, serverSeconds));
  const touched = new Set();
  for (const part of parts) {
    const disc = positions[part.discIndex];
    transform.position.set(disc.x, disc.y + part.yOffset, disc.z);
    transform.scale.set(...part.size);
    transform.rotation.y = 0;
    transform.updateMatrix();
    part.bucket.mesh.setMatrixAt(part.index, transform.matrix);
    touched.add(part.bucket.mesh);
  }
  for (const mesh of touched) mesh.instanceMatrix.needsUpdate = true;
}
function livingFrame(dt) {
  if (G.sector === 'hub') {
    dockMechanic?.tick(dt);
    const t = srvNow() / 1000;
    for (const m of hubMotion) {
      if (m.discs) {
        updateHubDiscInstances(m.discs, t, m.transform);
        continue;
      }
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
