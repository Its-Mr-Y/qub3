// Camera-space cockpit. The five projections use live game state, not sampled DOM text.
let cockpitClock = 0;
const cockpitScreens = [],
  cockpitLamps = {};
let cockpitDeck;
function buildLivingCockpit(group) {
  cockpitDeck = new T.Group();
  group.add(cockpitDeck);
  const dark = new T.MeshStandardMaterial({ color: 0x13232d, metalness: 0.6, roughness: 0.65, depthTest: false }),
    metal = new T.MeshStandardMaterial({ color: 0x47616b, metalness: 0.7, roughness: 0.45, depthTest: false });
  const glow = color => new T.MeshBasicMaterial({ color, depthTest: false, depthWrite: false });
  const cyan = glow(0x67e9d6),
    amber = glow(0xf6c381);
  // With depth testing disabled, explicit insertion order keeps the console's details
  // above its base on both renderers, independent of their material sorting.
  const box = (w, h, d, x, y, z, mat = dark) => {
    const m = new T.Mesh(new T.BoxGeometry(w, h, d), mat);
    m.position.set(x, y, z);
    m.renderOrder = 100 + cockpitDeck.children.length * 0.001;
    cockpitDeck.add(m);
    return m;
  };
  buildCockpitShell(dark, metal);
  // A low physical console leaves the horizon open. Projectors have no monitor casing.
  box(4.8, 0.18, 0.62, 0, -1.65, -2.5);
  box(4.65, 0.025, 0.025, 0, -1.55, -2.2, metal);
  for (const s of [-1, 1]) {
    box(0.48, 0.25, 1, s * 2.2, -1.58, -1.9);
    for (let j = 0; j < 4; j++) {
      box(0.065, 0.035, 0.095, s * (2.03 + j * 0.09), -1.43, -1.75, metal);
      box(0.018, 0.06, 0.018, s * (2.03 + j * 0.09), -1.39, -1.75, j === 0 ? amber : cyan).rotation.x =
        j % 2 ? 0.4 : -0.4;
    }
  }
  // Etched traces and nodes on the sloping dashboard; no animation or flashing.
  for (let i = 0; i < 15; i++) {
    const x = -2.1 + i * 0.3,
      z = -2.3 + (i % 3) * 0.065;
    box(0.16, 0.008, 0.012, x, -1.548, z, metal);
    box(0.012, 0.008, 0.11, x + 0.08, -1.548, z - 0.05, metal);
    box(0.025, 0.012, 0.025, x + 0.08, -1.54, z - 0.11, i % 4 === 0 ? amber : cyan);
  }
  cockpitLamps.engine = box(0.1, 0.02, 0.05, -0.24, -1.54, -2.12, cyan.clone());
  cockpitLamps.gear = box(0.1, 0.02, 0.05, 0.24, -1.54, -2.12, amber.clone());
  const specs = [
    { id: 'quest', title: '01 / CURRENT OBJECTIVE', x: -1.53, y: -0.57, w: 1.4, h: 0.64, ry: 0.1 },
    { id: 'nav', title: '02 / NAVIGATION', x: -1.53, y: -1.26, w: 1.4, h: 0.64 },
    { id: 'flight', title: '03 / FLIGHT SYSTEMS', x: 0, y: -1.14, w: 1.38, h: 0.86 },
    { id: 'cargo', title: '04 / CARGO + TOOLS', x: 1.53, y: -1.26, w: 1.4, h: 0.64 },
    { id: 'abilities', title: '05 / SHIP ABILITIES', x: 1.53, y: -0.57, w: 1.4, h: 0.64, ry: -0.1 },
  ];
  for (const spec of specs) {
    const canvas = document.createElement('canvas');
    canvas.width = 768;
    canvas.height = Math.round((768 * spec.h) / spec.w);
    // Allocate a transparent backing image before WebGPU's initial texture upload.
    canvas.getContext('2d').clearRect(0, 0, canvas.width, canvas.height);
    const tex = new T.CanvasTexture(canvas);
    tex.minFilter = T.LinearFilter;
    tex.magFilter = T.LinearFilter;
    tex.generateMipmaps = false;
    const mat = new T.MeshBasicMaterial({
      map: tex,
      transparent: true,
      depthWrite: false,
      depthTest: false,
      toneMapped: false,
      side: T.DoubleSide,
    });
    const mesh = new T.Mesh(new T.PlaneGeometry(spec.w, spec.h), mat);
    mesh.position.set(spec.x, spec.y, -2.58);
    mesh.rotation.y = spec.ry || 0;
    mesh.renderOrder = 102;
    cockpitDeck.add(mesh);
    const base = box(spec.w * 0.64, 0.045, 0.14, spec.x, -1.53, -2.57, metal);
    box(spec.w * 0.52, 0.014, 0.07, spec.x, -1.502, -2.55, cyan);
    // Faint triangular light volume rises from each emitter, without a solid face.
    const beam = new T.BufferGeometry();
    beam.setAttribute(
      'position',
      new T.Float32BufferAttribute(
        [
          spec.x - spec.w * 0.25,
          -1.5,
          -2.55,
          spec.x + spec.w * 0.25,
          -1.5,
          -2.55,
          spec.x + spec.w * 0.46,
          spec.y + spec.h * 0.48,
          -2.59,
          spec.x - spec.w * 0.46,
          spec.y + spec.h * 0.48,
          -2.59,
        ],
        3,
      ),
    );
    beam.setIndex([0, 1, 2, 0, 2, 3]);
    const cone = new T.Mesh(
      beam,
      new T.MeshBasicMaterial({
        color: 0x3ee8d2,
        opacity: 0.035,
        transparent: true,
        depthWrite: false,
        depthTest: false,
        side: T.DoubleSide,
      }),
    );
    cone.renderOrder = 101;
    cockpitDeck.add(cone);
    cockpitScreens.push({ ...spec, canvas, tex, mesh, base });
  }
}
// Closed canopy and hull tub around the camera, so no forward view direction at any FOV
// (60-100 degrees plus the boost widening, ultrawide, portrait, or a VR eye) reaches open
// space except through glass. Three arched bows (windscreen frame, mid hoop and one behind
// the pilot) carry glass between them; below the sill a nose deck, dash face and side walls
// close the tub. All of it sits inside cockpitDeck, so the fit scaling keeps it closed.
function buildCockpitShell(dark, metal) {
  const hull = new T.MeshStandardMaterial({ color: 0x0c171d, metalness: 0.45, roughness: 0.8, depthTest: false });
  const glass = new T.MeshBasicMaterial({
    color: 0x9fdcff,
    opacity: 0.035,
    transparent: true,
    depthWrite: false,
    depthTest: false,
    side: T.DoubleSide,
    toneMapped: false,
  });
  const add = (m, order) => {
    m.renderOrder = order;
    cockpitDeck.add(m);
    return m;
  };
  // Half arches from sill to apex at three depths; the front one keeps the old A-pillar line.
  const half = [
    [
      -2.7,
      [
        [3.03, -1.71],
        [2.65, 0.15],
        [2.27, 2.01],
        [1.4, 2.32],
        [0, 2.45],
      ],
    ],
    [
      -0.9,
      [
        [3.25, -1.66],
        [3.25, 0.6],
        [2.9, 2.6],
        [1.7, 3.15],
        [0, 3.3],
      ],
    ],
    [
      1.2,
      [
        [3.4, -1.6],
        [3.4, 0.8],
        [3.1, 2.8],
        [1.8, 3.35],
        [0, 3.5],
      ],
    ],
  ];
  const bows = half.map(([z, p]) => [
    ...p.map(([x, y]) => [-x, y, z]),
    ...p
      .slice(0, -1)
      .reverse()
      .map(([x, y]) => [x, y, z]),
  ]);
  // Glass first, so the frame and console draw over it.
  const pos = [],
    quad = (a, b, c, d) => pos.push(...a, ...b, ...c, ...a, ...c, ...d);
  const front = bows[0],
    mid = [0, 1.2, -2.72];
  for (let i = 0; i < front.length; i++) pos.push(...mid, ...front[i], ...front[(i + 1) % front.length]);
  for (let k = 0; k < bows.length - 1; k++)
    for (let i = 0; i < bows[k].length - 1; i++) quad(bows[k][i], bows[k][i + 1], bows[k + 1][i + 1], bows[k + 1][i]);
  const gg = new T.BufferGeometry();
  gg.setAttribute('position', new T.Float32BufferAttribute(pos, 3));
  add(new T.Mesh(gg, glass), 99);
  // Hull tub below the sill: nose deck under the windscreen, dash face, slightly splayed side walls.
  const slab = (w, h, d, x, y, z) => {
    const m = new T.Mesh(new T.BoxGeometry(w, h, d), hull);
    m.position.set(x, y, z);
    return add(m, 99.5);
  };
  slab(6.4, 0.06, 1.2, 0, -1.64, -2.8);
  slab(6.4, 10.4, 0.08, 0, -6.8, -2.2);
  for (const s of [-1, 1]) slab(0.08, 10.4, 4.6, s * 3.2, -6.85, -1.1).rotation.y = s * 0.045;
  // Frame: every bow, plus sill rails and two roof rails running back along the canopy.
  const q = new T.Quaternion(),
    Z = new T.Vector3(0, 0, 1);
  const bar = (a, b, t, mat) => {
    const A = new T.Vector3(...a),
      B = new T.Vector3(...b),
      d = B.clone().sub(A),
      m = new T.Mesh(new T.BoxGeometry(t, t, d.length() + t), mat);
    m.position.copy(A).add(B).multiplyScalar(0.5);
    m.quaternion.copy(q.setFromUnitVectors(Z, d.normalize()));
    return add(m, 99.8);
  };
  bows.forEach((bow, k) => {
    for (let i = 0; i < bow.length - 1; i++) bar(bow[i], bow[i + 1], k ? 0.09 : 0.06, metal);
  });
  for (const i of [0, 2, 6, 8])
    for (let k = 0; k < bows.length - 1; k++)
      bar(bows[k][i], bows[k + 1][i], i % 8 ? 0.05 : 0.08, i % 8 ? metal : dark);
}
// Test helper (exported only in debug builds): view rays along the screen edges and the
// lower band that miss every cockpit mesh. Zero misses means the view is enclosed.
function cockpitCoverage(cols = 48) {
  if (!cockpitDeck || !COCK.visible) return null;
  COCK.updateMatrixWorld(true);
  const ray = new T.Raycaster(),
    meshes = [];
  cockpitDeck.traverse(o => {
    if (o.isMesh) meshes.push(o);
  });
  const sides = meshes.map(m => [m, m.material.side]);
  for (const m of meshes) m.material.side = T.DoubleSide;
  const miss = [];
  let n = 0;
  const probe = (x, y) => {
    n++;
    ray.setFromCamera(new T.Vector2(x, y), cam);
    if (!ray.intersectObjects(meshes, false).length) miss.push([+x.toFixed(2), +y.toFixed(2)]);
  };
  try {
    for (let i = 0; i <= cols; i++) {
      const x = -1 + (2 * i) / cols;
      probe(x, 0.999);
      for (let j = 0; j < 6; j++) probe(x, -0.999 + j * 0.08);
    }
    for (let j = 0; j <= cols / 2; j++) {
      const y = -1 + (4 * j) / cols;
      probe(-0.999, y);
      probe(0.999, y);
    }
  } finally {
    for (const [m, s] of sides) m.material.side = s;
  }
  return { rays: n, missed: miss.length, sample: miss.slice(0, 6) };
}
function cockpitLayout() {
  if (!cockpitDeck) return;
  const half = Math.tan((cam.fov * Math.PI) / 360) * 2.55;
  const fit = Math.min(1, half / 1.78, (half * cam.aspect) / 2.55);
  cockpitDeck.scale.set(fit, fit, 1);
}
function cockpitReadouts() {
  if (!P) return null;
  const j = { ...firstOuting() },
    cargo = me.cargo || {},
    keys = S.VAULT_KEYS.filter(k => cargo[k] > 0),
    used = keys.reduce((n, k) => n + cargo[k], 0);
  j.text = j.text.replace('Open Your first ship license below.', 'Press Esc and open Your first ship license.');
  const activeSkill = myRig() ? 'fishing' : 'mining',
    xp = (me.skills || {})[activeSkill] || 0,
    level = S.levelOf(xp),
    progress =
      level < S.SKILL_MAX ? Math.floor(((xp - S.XP_AT[level]) / (S.XP_AT[level + 1] - S.XP_AT[level])) * 100) : 100;
  const key = a => (PAD.active ? padName(BP[a]) : keyName(BK[a]));
  return {
    quest: j,
    dock: dockingGuidance(),
    route: havenGuidance(),
    hubBoost: G.sector === 'hub',
    sector: G.sector ? S.SECTORS[G.sector].name : String(G.mode || 'Flight'),
    speed: Math.round(P.vel.length()),
    throttle: Math.round(P.thr * 100),
    hull: Math.max(0, P.hp / P.st.hp),
    shield: Math.max(0, P.sh / P.st.sh),
    boost: P.boostE,
    boostCooldown: P.boostCooldown || 0,
    engineOff: !!G.engineOff,
    gearDown: !!G.gearDown,
    park: P.park,
    used,
    cap: G.cap || S.cargoCap(P.lo.hull, (me.skills || {}).hauling, me.fit),
    cargo: keys.slice(0, 3).map(k => nmItem(k) + ' ' + cargo[k]),
    orderGoal: G.pinnedOrder ? orderGoalText(dockedAtHub()) : '',
    skill: (activeSkill === 'fishing' ? 'Fishing' : 'Mining') + ' ' + level + ' / ' + progress + '%',
    tool: G.tool ? (myRig() ? 'FISHING RIG' : 'MINING LASER') : 'WEAPONS',
    fish: G.fish,
    abilities: SKB.map(([action], i) => {
      const id = S.skillKey(P, i),
        d = SKILLS[id],
        remaining = P.cd[i] || 0,
        active = S.skillAct(P, id) > 0;
      return {
        name: d.name,
        key: key(action),
        remaining,
        total: d.cd,
        state: active ? 'ACTIVE' : remaining > 0 ? 'COOLDOWN' : 'READY',
      };
    }),
    keys: { gear: key('gear'), engine: key('engine'), mode: key('mode'), view: key('pov'), brake: key('brake') },
    landing: $('#landinghint').textContent,
    weapon: WEAPONS[P.lo.wep].name,
    secondary: WEAPONS[P.lo.wep2].name,
    ping: N.ping || 0,
  };
}
function cockpitInstruments() {
  if (!P || !cockpitOn()) return;
  const d = cockpitReadouts(),
    cyan = '#9cfce8',
    white = '#e3fff8',
    dim = '#b3d9d4',
    amber = '#ffd49a';
  cockpitLamps.engine.material.color.set(d.engineOff ? 0x855e34 : 0x67e9d6);
  cockpitLamps.gear.material.color.set(d.gearDown ? 0xf6c381 : 0x355657);
  for (const s of cockpitScreens) {
    const c = s.canvas.getContext('2d'),
      w = s.canvas.width,
      h = s.canvas.height;
    c.clearRect(0, 0, w, h);
    // Mostly transparent glass, bright interrupted corners, and subtle static scan lines.
    const bg = c.createLinearGradient(0, 0, 0, h);
    const contrast = me.set.cockpitContrast !== false;
    bg.addColorStop(0, contrast ? 'rgba(4,16,22,.94)' : 'rgba(5,25,31,.76)');
    bg.addColorStop(1, contrast ? 'rgba(4,16,22,.90)' : 'rgba(5,25,31,.55)');
    c.fillStyle = bg;
    c.fillRect(0, 0, w, h);
    c.strokeStyle = 'rgba(99,238,215,.12)';
    c.lineWidth = 1;
    for (let y = 8; y < h; y += 12) {
      c.beginPath();
      c.moveTo(0, y);
      c.lineTo(w, y);
      c.stroke();
    }
    c.strokeStyle = 'rgba(112,255,224,.85)';
    c.lineWidth = 3;
    for (const [x, y, sx, sy] of [
      [2, 2, 1, 1],
      [w - 2, 2, -1, 1],
      [2, h - 2, 1, -1],
      [w - 2, h - 2, -1, -1],
    ]) {
      c.beginPath();
      c.moveTo(x, y + sy * 27);
      c.lineTo(x, y);
      c.lineTo(x + sx * 44, y);
      c.stroke();
    }
    const text = (v, x, y, size = 29, color = white) => {
      c.font = `500 ${size}px "Chakra Petch",sans-serif`;
      c.fillStyle = color;
      c.shadowColor = 'rgba(0,0,0,.9)';
      c.shadowBlur = 2;
      c.fillText(String(v), x, y);
      c.shadowBlur = 0;
    };
    const wrap = (value, y, size = 32, color = white, width = w - 64, max = 10) => {
      c.font = `500 ${size}px "Chakra Petch",sans-serif`;
      let line = '',
        n = 0;
      for (const word of String(value).split(/\s+/)) {
        const next = line ? line + ' ' + word : word;
        if (c.measureText(next).width > width && line) {
          text(line, 32, y + n * size * 1.35, size, color);
          line = word;
          if (++n >= max) return y + n * size * 1.35;
        } else line = next;
      }
      if (line) text(line, 32, y + n++ * size * 1.35, size, color);
      return y + n * size * 1.35;
    };
    const bar = (label, value, y, color = cyan, display = null) => {
      text(label, 32, y, 30, dim);
      text(display || Math.round(value * 100) + '%', w - 128, y, 30, color);
      c.fillStyle = 'rgba(119,211,199,.14)';
      c.fillRect(32, y + 15, w - 64, 9);
      c.fillStyle = color;
      c.fillRect(32, y + 15, (w - 64) * clamp(value, 0, 1), 9);
    };
    text(s.title, 32, 44, 26, cyan);
    c.fillStyle = 'rgba(140,240,220,.26)';
    c.fillRect(32, 62, w - 64, 1);
    if (s.id === 'quest') {
      let y = wrap(d.quest.title, 104, 34, white, w - 64, 2) + 8;
      let size = 29;
      for (; size > 20; size--) {
        c.font = `500 ${size}px "Chakra Petch",sans-serif`;
        let line = '',
          lines = 1;
        for (const word of d.quest.text.split(/\s+/)) {
          const next = line ? line + ' ' + word : word;
          if (c.measureText(next).width > w - 64 && line) {
            lines++;
            line = word;
          } else line = next;
        }
        if (y + (lines - 1) * size * 1.35 < h - 52) break;
      }
      wrap(d.quest.text, y, size, cyan, w - 64, 20);
      text('ESC  /  STATION + JOURNAL', 32, h - 22, 22, dim);
    } else if (s.id === 'abilities') {
      d.abilities.forEach((a, i) => {
        const y = 78 + i * 82,
          col = a.state === 'READY' ? cyan : a.state === 'ACTIVE' ? white : amber;
        c.fillStyle = 'rgba(50,130,120,.13)';
        c.fillRect(24, y, w - 48, 74);
        c.strokeStyle = 'rgba(130,240,215,.25)';
        c.strokeRect(24, y, w - 48, 74);
        c.font = '500 40px "Chakra Petch",sans-serif';
        text(a.key, 44, y + 43, Math.min(40, (100 / Math.max(1, c.measureText(a.key).width)) * 40), col);
        text(a.name, 150, y + 29, 35, white);
        text(a.remaining > 0 ? Math.ceil(a.remaining) + 's · ' + a.state : a.state, 150, y + 54, 24, col);
        c.fillStyle = 'rgba(140,240,220,.15)';
        c.fillRect(44, y + 63, w - 88, 5);
        c.fillStyle = col;
        c.fillRect(44, y + 63, (w - 88) * (a.remaining > 0 ? 1 - clamp(a.remaining / a.total, 0, 1) : 1), 5);
      });
      text('KEYS / CONTROLLER BINDINGS', 32, h - 16, 22, dim);
    } else if (s.id === 'flight') {
      text(d.speed, 32, 145, 76);
      text('m/s', 215, 145, 34, dim);
      text('THR ' + d.throttle + '%', w - 278, 137, 35, cyan);
      bar('HULL', d.hull, 211, d.hull < 0.3 ? amber : cyan);
      bar('SHIELD', d.shield, 276);
      bar(
        d.hubBoost ? 'BOOST / HUB' : d.boostCooldown > 0 ? 'BOOST / RECOVER' : 'BOOST',
        d.boost,
        341,
        cyan,
        d.hubBoost ? '∞' : d.boostCooldown > 0 ? d.boostCooldown.toFixed(1) + 's' : null,
      );
      text(d.keys.engine + '  ENGINE ' + (d.engineOff ? 'OFF' : 'ON'), 32, 398, 28, d.engineOff ? amber : cyan);
      text(d.keys.gear + '  GEAR ' + (d.gearDown ? 'DOWN' : 'UP'), w - 310, 398, 28, d.gearDown ? amber : dim);
      wrap(
        d.park ? 'HUB RING / DOCKED' : d.landing || d.keys.brake + ' BRAKE  ·  ' + d.keys.view + ' CHANGE VIEW',
        h - 44,
        23,
        dim,
        w - 64,
        2,
      );
    } else if (s.id === 'nav') {
      text(d.sector.toUpperCase(), 32, 119, 46, white);
      text(d.tool + ' / ALT ' + Math.round(P.pos.y) + ' m', 32, 163, 29, cyan);
      const gates = G.sector ? S.SECTORS[G.sector].gates : [];
      let y = 211;
      if (d.dock) {
        text('HUB RING / ' + d.dock.distance + ' m', 32, 211, 30, cyan);
        wrap(d.dock.hint, 254, 27, white, w - 64, 2);
      } else if (d.route) {
        text('HAVEN ROUTE ' + d.route.step + '/3 / ' + d.route.distance + ' m', 32, 211, 30, cyan);
        wrap(d.route.label, 254, 29, white, w - 64, 2);
      }
      for (const g of d.route || d.dock ? [] : gates.slice(0, 3)) {
        const dist = P.pos.distanceTo(gateMarker(g, new T.Vector3()));
        text(S.SECTORS[g.to].name + '  ' + Math.round(dist) + ' m', 32, y, 30, g.to === 'rim' ? amber : cyan);
        y += 37;
      }
      text('LINK ' + d.ping + ' ms  /  ESC MENU', 32, h - 24, 25, dim);
    } else if (s.id === 'cargo') {
      text(d.used + ' / ' + d.cap, 32, 135, 62);
      text('HOLD', w - 188, 135, 30, dim);
      let y = 182;
      if (d.orderGoal) y = wrap(d.orderGoal, y, 30, amber, w - 64, 1) + 3;
      for (const item of d.cargo.slice(0, d.orderGoal ? 1 : 2)) {
        y = wrap(item, y, 30, cyan, w - 64, 1) + 3;
      }
      if (!d.cargo.length) text('CARGO HOLD EMPTY', 32, y, 30, dim);
      if (d.fish) {
        text('LINE / ' + d.fish.ph.toUpperCase(), 32, h - 92, 30, amber);
        text(
          d.fish.gas ? (d.fish.drag ? 'TOWING THROUGH GAS' : 'LINE SLACK / REVERSE OR STRAFE') : 'FIND GAS CLOUD',
          32,
          h - 53,
          26,
          cyan,
        );
      } else wrap(d.tool === 'WEAPONS' ? d.weapon + ' / ' + d.secondary : d.tool, h - 85, 29, white, w - 64, 2);
      text(d.keys.mode + ' TOOLS / ' + d.skill, 32, h - 22, 25, dim);
    }
    s.tex.needsUpdate = true;
  }
  const accessible = $('#cockpitreadouts');
  if (accessible) {
    accessible.textContent =
      d.quest.title +
      '. ' +
      d.quest.text +
      '. ' +
      d.abilities
        .map(a => a.key + ' ' + a.name + ' ' + (a.remaining > 0 ? Math.ceil(a.remaining) + ' seconds' : a.state))
        .join('. ');
  }
}
