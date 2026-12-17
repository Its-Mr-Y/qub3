// ---------- audio: small synth with a shared reverb, one voice per sound layer
let AC = null,
  BUS = null,
  FXB = null,
  ENGB = null,
  REV = null,
  NB = null,
  ENG = null;
const lastS = {};
// Docking temporarily interrupts the flight playlist without consuming its shuffle queue.
const MUSIC_TRACKS = S.MUSIC_TRACKS.filter(track => !track.docked);
const dockMusic = S.MUSIC_TRACKS.find(track => track.docked);
let flightMusicPosition = 0;
let shuffleQueue = null;
function nextMusicIndex() {
  if (!me.set.shuffleMusic) return (musicIndex + 1) % MUSIC_TRACKS.length;
  if (!shuffleQueue?.length) {
    const firstCycle = shuffleQueue === null;
    shuffleQueue = MUSIC_TRACKS.map((_, i) => i);
    if (firstCycle && shuffleQueue.length > 1) shuffleQueue.splice(musicIndex, 1);
    for (let i = shuffleQueue.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [shuffleQueue[i], shuffleQueue[j]] = [shuffleQueue[j], shuffleQueue[i]];
    }
    if (shuffleQueue.length > 1 && shuffleQueue.at(-1) === musicIndex)
      [shuffleQueue[0], shuffleQueue[shuffleQueue.length - 1]] = [musicIndex, shuffleQueue[0]];
  }
  return shuffleQueue.pop();
}
let menuMusic = null,
  musicIndex = 0,
  musicPending = null,
  musicBlocked = false;
// A berth change fades through silence on the same player, preserving the flight queue and playhead.
const MUSIC_FADE_MS = 1200;
let musicGain = 1,
  lastMusicSync = performance.now();
function updateMusicReadout() {
  const title = $('#music-track');
  const name = (menuMusic?.loop ? dockMusic : MUSIC_TRACKS[musicIndex]).title,
    playing = menuMusic && !menuMusic.paused;
  if (title) {
    title.textContent = name;
    $('#next-track').disabled = !!menuMusic?.loop;
    $('#music-state').textContent = playing ? 'Now playing' : 'Selected track';
  }
  $('#hud-song').textContent = name;
  $('#hud-music-mode').textContent = !menuMusic?.loop && me.set.shuffleMusic ? 'Shuffle' : 'Loop';
  $('#hud-music').hidden = !playing;
}
function nextMusicTrack() {
  if (menuMusic?.loop || dockedAtHub()) return;
  musicIndex = nextMusicIndex();
  musicPending = null;
  if (menuMusic) menuMusic.src = MUSIC_TRACKS[musicIndex].src;
  musicOn();
  updateMusicReadout();
}
function syncMusic() {
  if (!menuMusic) return;
  const docked = dockedAtHub();
  const muted = me.set.bgMute && (document.hidden || !document.hasFocus());
  const level = muted ? 0 : clamp(me.set.master * me.set.music, 0, 1);
  const now = performance.now();
  const step = (now - lastMusicSync) / MUSIC_FADE_MS;
  lastMusicSync = now;
  if (docked !== menuMusic.loop) {
    musicGain = level && !menuMusic.paused ? Math.max(0, musicGain - step) : 0;
    if (!musicGain) {
      if (docked) flightMusicPosition = menuMusic.currentTime;
      menuMusic.volume = 0;
      menuMusic.loop = docked;
      menuMusic.src = (docked ? dockMusic : MUSIC_TRACKS[musicIndex]).src;
      menuMusic.currentTime = docked ? 0 : flightMusicPosition;
      musicPending = null;
      musicBlocked = false;
      updateMusicReadout();
    }
  } else if (level && !menuMusic.paused && menuMusic.readyState >= 2) {
    musicGain = Math.min(1, musicGain + step);
  }
  menuMusic.volume = level * musicGain;
  if (!level) {
    if (!menuMusic.paused) menuMusic.pause();
    return;
  }
  if (menuMusic.paused && !musicPending && !musicBlocked) {
    const request = menuMusic.play();
    musicPending = request;
    request
      .catch(error => {
        if (musicPending === request && error.name !== 'AbortError') musicBlocked = true;
      })
      .finally(() => {
        if (musicPending === request) musicPending = null;
      });
  }
}
function musicOn() {
  if (!menuMusic) {
    menuMusic = new Audio(MUSIC_TRACKS[musicIndex].src);
    menuMusic.preload = 'none';
    menuMusic.addEventListener('ended', nextMusicTrack);
    menuMusic.addEventListener('play', updateMusicReadout);
    menuMusic.addEventListener('pause', updateMusicReadout);
  }
  musicBlocked = false;
  syncMusic();
}
addEventListener('pointerdown', musicOn);
addEventListener('keydown', musicOn);
function audioOn() {
  if (!AC) {
    try {
      AC = new (window.AudioContext || window.webkitAudioContext)();
      const comp = AC.createDynamicsCompressor();
      comp.threshold.value = -14;
      comp.ratio.value = 4;
      BUS = AC.createGain();
      BUS.connect(comp);
      comp.connect(AC.destination);
      FXB = AC.createGain();
      FXB.connect(BUS);
      ENGB = AC.createGain();
      ENGB.connect(BUS);
      NB = AC.createBuffer(1, AC.sampleRate * 2, AC.sampleRate);
      const d = NB.getChannelData(0);
      for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
      const len = Math.floor(AC.sampleRate * 1.8),
        ir = AC.createBuffer(2, len, AC.sampleRate);
      for (let c = 0; c < 2; c++) {
        const x = ir.getChannelData(c);
        for (let i = 0; i < len; i++) x[i] = (Math.random() * 2 - 1) * (1 - i / len) ** 3;
      }
      const conv = AC.createConvolver();
      conv.buffer = ir;
      REV = AC.createGain();
      REV.gain.value = 0.35;
      REV.connect(conv);
      conv.connect(FXB);
    } catch (e) {
      AC = null;
    }
  }
  musicOn();
  if (AC) {
    applyAudio();
    if (AC.state === 'suspended') AC.resume().catch(() => {});
  }
}
function applyAudio() {
  syncMusic();
  if (!AC) return;
  const muted = me.set.bgMute && (document.hidden || !document.hasFocus());
  BUS.gain.value = muted ? 0 : me.set.master;
  FXB.gain.value = me.set.sfx;
  ENGB.gain.value = me.set.eng;
}
function env(g, t, vol, dur) {
  g.gain.setValueAtTime(0.0001, t);
  g.gain.exponentialRampToValueAtTime(Math.max(0.0002, vol), t + 0.004);
  g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
}
function route(node, rev) {
  node.connect(FXB);
  if (rev) {
    const s = AC.createGain();
    s.gain.value = rev;
    node.connect(s);
    s.connect(REV);
  }
}
function voice(type, f0, f1, dur, vol, o = {}) {
  const t = AC.currentTime + (o.at || 0),
    osc = AC.createOscillator(),
    g = AC.createGain();
  osc.type = type;
  osc.frequency.setValueAtTime(f0, t);
  osc.frequency.exponentialRampToValueAtTime(Math.max(20, f1), t + dur);
  env(g, t, vol, dur);
  let n = osc;
  if (o.ff) {
    const f = AC.createBiquadFilter();
    f.type = 'lowpass';
    f.frequency.value = o.ff;
    osc.connect(f);
    n = f;
  }
  n.connect(g);
  route(g, o.rev === undefined ? 0.25 : o.rev);
  osc.start(t);
  osc.stop(t + dur + 0.05);
}
function noise(dur, vol, ft, f0, f1, o = {}) {
  const t = AC.currentTime + (o.at || 0),
    src = AC.createBufferSource(),
    f = AC.createBiquadFilter(),
    g = AC.createGain();
  src.buffer = NB;
  f.type = ft;
  f.Q.value = o.q || 0.8;
  f.frequency.setValueAtTime(f0, t);
  f.frequency.exponentialRampToValueAtTime(Math.max(30, f1), t + dur);
  env(g, t, vol, dur);
  src.connect(f);
  f.connect(g);
  route(g, o.rev === undefined ? 0.3 : o.rev);
  src.start(t, Math.random() * 1.2);
  src.stop(t + dur + 0.05);
}
const SFX = {
  mine: v => {
    noise(0.07, 0.16 * v, 'bandpass', 1400, 700, { q: 4 });
    voice('triangle', 520, 380, 0.07, 0.03 * v);
  },
  cast: v => {
    noise(0.3, 0.12 * v, 'bandpass', 900, 2600, { q: 2 });
    voice('sine', 500, 1100, 0.2, 0.03 * v);
  },
  bite: v => {
    voice('sine', 1320, 1320, 0.06, 0.07 * v);
    voice('sine', 1760, 1760, 0.09, 0.07 * v, { at: 0.09 });
  },
  snap: v => {
    noise(0.12, 0.3 * v, 'highpass', 2500, 6000);
    voice('triangle', 900, 200, 0.2, 0.05 * v);
  },
  splash: v => {
    noise(0.35, 0.2 * v, 'bandpass', 700, 250, { q: 1.2 });
  },
  mineL: v => {
    noise(0.07, 0.16 * v, 'bandpass', 1800, 900, { q: 4 });
    voice('sine', 880, 1320, 0.12, 0.05 * v);
  },
  flare: v => {
    noise(0.55, 0.22 * v, 'highpass', 3200, 900);
    voice('triangle', 900, 260, 0.32, 0.05 * v);
  },
  repair: v => {
    voice('sine', 520, 880, 0.35, 0.06 * v);
    voice('sine', 780, 1320, 0.35, 0.035 * v, { at: 0.08 });
  },
  dash: v => {
    noise(0.35, 0.3 * v, 'bandpass', 300, 1800, { q: 1.5 });
    voice('sawtooth', 90, 240, 0.3, 0.07 * v, { ff: 1200 });
  },
  oc: v => {
    voice('square', 220, 660, 0.25, 0.045 * v, { ff: 2500 });
    voice('square', 330, 990, 0.2, 0.03 * v, { at: 0.06, ff: 2500 });
  },
  bulwark: v => {
    voice('sine', 160, 90, 0.6, 0.14 * v);
    voice('triangle', 320, 180, 0.5, 0.05 * v);
  },
  cloak: v => {
    noise(0.6, 0.16 * v, 'bandpass', 2400, 300, { q: 3 });
    voice('sine', 700, 180, 0.55, 0.05 * v);
  },
  siege: v => {
    voice('sawtooth', 70, 55, 0.5, 0.09 * v, { ff: 600 });
    noise(0.25, 0.2 * v, 'lowpass', 500, 120);
    voice('square', 140, 140, 0.12, 0.04 * v, { at: 0.35, ff: 900 });
  },
  deploy: v => {
    voice('triangle', 260, 520, 0.2, 0.07 * v);
    voice('triangle', 390, 780, 0.2, 0.05 * v, { at: 0.12 });
    noise(0.15, 0.12 * v, 'highpass', 2000, 2000);
  },
  lockw: v => {
    voice('square', 1150, 1150, 0.07, 0.04 * v, { ff: 4000 });
  },
  missile: v => {
    voice('square', 1700, 1700, 0.05, 0.055 * v, { ff: 5000 });
  },
  locked: v => {
    voice('sine', 1400, 1400, 0.09, 0.045 * v);
    voice('sine', 1870, 1870, 0.09, 0.04 * v, { at: 0.09 });
  },
  ready: v => {
    voice('sine', 880, 1320, 0.08, 0.025 * v);
  },
  laser: v => {
    voice('sawtooth', 1900, 260, 0.13, 0.05 * v, { ff: 5000 });
    voice('sine', 3800, 1200, 0.08, 0.03 * v);
  },
  kinetic: v => {
    noise(0.1, 0.32 * v, 'lowpass', 2600, 300);
    voice('sine', 150, 45, 0.14, 0.22 * v, { rev: 0.15 });
  },
  rocket: v => {
    noise(0.45, 0.2 * v, 'bandpass', 500, 2200, { q: 2 });
    voice('sine', 110, 40, 0.2, 0.22 * v);
  },
  mag: v => {
    voice('square', 90, 40, 0.28, 0.11 * v, { ff: 900 });
    voice('sawtooth', 5200, 700, 0.16, 0.05 * v);
    noise(0.05, 0.22 * v, 'highpass', 4000, 2000);
  },
  boom: v => {
    noise(1.4, 0.55 * v, 'lowpass', 1400, 60, { rev: 0.5 });
    voice('sine', 75, 22, 1.1, 0.42 * v);
    for (let i = 0; i < 4; i++)
      noise(0.05, 0.15 * v, 'highpass', 3000, 1500, { at: 0.1 + i * 0.09 + Math.random() * 0.05 });
  },
  pop: v => {
    noise(0.5, 0.32 * v, 'lowpass', 1800, 120);
    voice('sine', 100, 35, 0.4, 0.22 * v);
  },
  hit: () => voice('triangle', 1500, 1900, 0.05, 0.05, { rev: 0 }),
  weak: () => voice('triangle', 600, 480, 0.06, 0.04, { rev: 0 }),
  kill: () => {
    voice('triangle', 660, 660, 0.1, 0.1, { rev: 0.2 });
    voice('triangle', 990, 990, 0.14, 0.1, { at: 0.08, rev: 0.2 });
  },
  cap: () => [523, 659, 784].forEach((f, i) => voice('sine', f, f, 0.6, 0.07, { at: i * 0.07, rev: 0.5 })),
  lost: () => [392, 330, 262].forEach((f, i) => voice('sine', f, f, 0.5, 0.06, { at: i * 0.08, rev: 0.5 })),
  oh: () => voice('square', 300, 120, 0.3, 0.05),
  hurt: () => noise(0.15, 0.2, 'lowpass', 800, 200, { rev: 0 }),
  ui: () => voice('sine', 900, 900, 0.03, 0.03, { rev: 0 }),
  step: () => {
    voice('sine', 700, 700, 0.08, 0.06);
    voice('sine', 1050, 1050, 0.12, 0.06, { at: 0.07 });
  },
};
function sfx(k, pos, range = 700) {
  if (!AC || !SFX[k]) return;
  let v = 1;
  if (pos) {
    v = clamp(1 - pos.distanceTo(cam.position) / range, 0, 1);
    if (v <= 0.02) return;
  }
  const now = AC.currentTime;
  if (now - (lastS[k] || 0) < 0.035) return;
  lastS[k] = now;
  SFX[k](v);
}
const nearbyEngines = new Map();
function stopNearbyEngine(id) {
  const a = nearbyEngines.get(id);
  if (!a) return;
  a.g.gain.setTargetAtTime(0, AC.currentTime, 0.025);
  a.o.stop(AC.currentTime + 0.12);
  a.o.onended = () => {
    a.o.disconnect();
    a.f.disconnect();
    a.g.disconnect();
    a.pan.disconnect();
  };
  nearbyEngines.delete(id);
}
function nearbyEngineUpd() {
  if (!AC || !P || !ENGB) return;
  const heard = G.ships
      .filter(s => s !== P && s.alive && !s.hid && !s.engineOff && !(s.ckT > 0) && s.pos.distanceTo(P.pos) < 220)
      .sort((a, b) => a.pos.distanceToSquared(P.pos) - b.pos.distanceToSquared(P.pos))
      .slice(0, 8),
    keep = new Set(heard.map(s => s.id));
  for (const id of nearbyEngines.keys()) if (!keep.has(id)) stopNearbyEngine(id);
  for (const s of heard) {
    let a = nearbyEngines.get(s.id);
    if (!a) {
      const o = AC.createOscillator(),
        f = AC.createBiquadFilter(),
        g = AC.createGain(),
        pan = AC.createStereoPanner();
      o.type = 'sawtooth';
      f.type = 'lowpass';
      g.gain.value = 0;
      o.connect(f);
      f.connect(g);
      g.connect(pan);
      pan.connect(ENGB);
      o.start();
      a = { o, f, g, pan };
      nearbyEngines.set(s.id, a);
    }
    const dist = s.pos.distanceTo(P.pos),
      v = _v.subVectors(s.pos, P.pos).applyQuaternion(_qa.copy(P.q).invert()),
      t = AC.currentTime;
    a.o.frequency.setTargetAtTime(42 + s.vel.length() * 0.28 + (s.boosting ? 30 : 0), t, 0.1);
    a.f.frequency.setTargetAtTime(200 + (s.boosting ? 500 : 100), t, 0.1);
    a.g.gain.setTargetAtTime(0.028 * (1 - dist / 220) ** 2, t, 0.08);
    a.pan.pan.setTargetAtTime(clamp(v.x / Math.max(1, dist), -1, 1), t, 0.1);
  }
}
function engineOn() {
  if (!AC || ENG) return;
  const g = AC.createGain(),
    f = AC.createBiquadFilter(),
    a = AC.createOscillator(),
    b = AC.createOscillator();
  a.type = b.type = 'sawtooth';
  a.frequency.value = 48;
  b.frequency.value = 48.7;
  f.type = 'lowpass';
  f.frequency.value = 300;
  g.gain.value = 0;
  a.connect(f);
  b.connect(f);
  f.connect(g);
  g.connect(ENGB);
  a.start();
  b.start();
  ENG = { g, f, a, b };
}
function engineOff() {
  for (const id of nearbyEngines.keys()) stopNearbyEngine(id);
  if (!ENG) return;
  try {
    ENG.a.stop();
    ENG.b.stop();
  } catch (e) {}
  ENG.g.disconnect();
  ENG = null;
}
function engineUpd() {
  nearbyEngineUpd();
  if (!ENG && AC && P) engineOn();
  if (!ENG || !P) return;
  const sp = P.alive ? P.vel.length() : 0,
    t = AC.currentTime,
    b = P.boosting ? 25 : 0;
  ENG.a.frequency.setTargetAtTime(40 + sp * 0.35 + b, t, 0.1);
  ENG.b.frequency.setTargetAtTime(40.7 + sp * 0.35 + b, t, 0.1);
  ENG.f.frequency.setTargetAtTime(220 + sp * 5 + b * 20, t, 0.1);
  ENG.g.gain.setTargetAtTime(P.alive && !P.engineOff && G.state === 'match' ? 0.045 : 0, t, 0.15);
}

// ---------- match state
const G = {
  skLatch: 0,
  skPrev: {},
  lockedBy: [],
  lockSet: new Set(),
  missile: false,
  lwT: 0,
  state: 'menu',
  t: 0,
  score: [0, 0],
  time: 360,
  cd: 0,
  goal: 15,
  mode: 'tdm',
  practice: false,
  cur: { x: 0, y: 0 },
  m0: false,
  m2: false,
  locked: false,
  released: false,
  shake: 0,
  hitT: 0,
  hitWeak: false,
  hurtT: 0,
  ships: [],
  byId: new Map(),
  myId: 0,
  myTeam: 0,
  over: null,
  bc: [],
  bcMesh: [],
  dn: [],
  deathT: 0,
  specI: 0,
  tut: null,
};
let P = null;
const K = {};
const _v = new T.Vector3(),
  _d = new T.Vector3(),
  _f = new T.Vector3(),
  _a = new T.Vector3(),
  _t = new T.Vector3(),
  _n = new T.Vector3(),
  _l = new T.Vector3(),
  _s = new T.Vector3(),
  _c = new T.Vector3(),
  _qa = new T.Quaternion(),
  _qb = new T.Quaternion(),
  _qi = new T.Quaternion();
const fwdOf = S.fwdOf,
  UPV = new T.Vector3(0, 1, 0),
  ORIGIN = new T.Vector3(),
  _o3 = new T.Vector3(),
  _e3 = new T.Vector3(),
  _o2 = new T.Vector3(),
  _v2 = new T.Vector3(),
  _col = new T.Color();
const TYPECOL = { Laser: '#9ff4ff', Kinetic: '#ffd27a', Explosive: '#ff8a3d', Mixed: '#c9a2ff' };
const wsfx = w => (w.rocket ? 'rocket' : w === WEAPONS.mag ? 'mag' : w === WEAPONS.kinetic ? 'kinetic' : 'laser');
function updateTrailColors(s) {
  const colors = s.trail.l.geometry.attributes.color;
  const recipe = S.TRAILS[s.lo.trail];
  const core = new T.Color(recipe?.core ?? teamCol(s));
  const edge = recipe ? new T.Color(recipe.edge) : core;
  const sample = new T.Color();
  for (let i = 0; i < colors.count; i++) {
    const age = i / colors.count;
    sample
      .copy(core)
      .lerp(edge, Math.min(1, age * 3))
      .multiplyScalar((1 - age) ** 1.5 * 0.7);
    colors.setXYZ(i, sample.r, sample.g, sample.b);
  }
  colors.needsUpdate = true;
}
// Local and observed ships share the same effect, anchored to the hull's exhaust socket.
const plumeTransform = new T.Object3D(),
  plumeColor = new T.Color();
function buildAchievementPlume(def) {
  const group = new T.Group(),
    shape = def.shape;
  const count = { cinder: 24, shoal: 21, bits: 39, rings: 8, stitch: 4, aurora: 16 }[shape];
  const geometry =
    shape === 'rings'
      ? new T.TorusGeometry(1, 0.055, 4, 24)
      : shape === 'shoal' || shape === 'aurora'
        ? new T.OctahedronGeometry(1)
        : new T.BoxGeometry(1, 1, 1);
  const material = new T.MeshBasicMaterial({
    transparent: true,
    opacity: 0.88,
    blending: T.AdditiveBlending,
    depthWrite: false,
    toneMapped: false,
  });
  const particles = new T.InstancedMesh(geometry, material, count);
  particles.instanceMatrix.setUsage(T.DynamicDrawUsage);
  particles.frustumCulled = false;
  group.add(particles);
  const core = new T.Color(def.core),
    edge = new T.Color(def.edge);
  const ribbons = [];
  if (shape === 'stitch' || shape === 'aurora') {
    const n = 32,
      lanes = shape === 'stitch' ? 2 : 3;
    for (let lane = 0; lane < lanes; lane++) {
      const strip = new T.BufferGeometry(),
        colors = [],
        indices = [];
      const positions = new T.BufferAttribute(new Float32Array(6 * (n + 1)), 3).setUsage(T.DynamicDrawUsage);
      for (let i = 0; i <= n; i++) {
        const u = i / n;
        plumeColor
          .copy(core)
          .lerp(edge, shape === 'stitch' ? Math.min(1, u * 8) : (lane + u) / lanes)
          .multiplyScalar(1 - u);
        for (let side = 0; side < 2; side++) colors.push(plumeColor.r, plumeColor.g, plumeColor.b);
        if (i < n) {
          const a = 2 * i;
          indices.push(a, a + 1, a + 2, a + 1, a + 3, a + 2);
        }
      }
      strip.setAttribute('position', positions);
      strip.setAttribute('color', new T.Float32BufferAttribute(colors, 3));
      strip.setIndex(indices);
      const mesh = new T.Mesh(
        strip,
        new T.MeshBasicMaterial({
          vertexColors: true,
          side: T.DoubleSide,
          transparent: true,
          opacity: shape === 'stitch' ? 0.87 : 0.56,
          depthWrite: false,
          blending: T.AdditiveBlending,
          toneMapped: false,
        }),
      );
      mesh.frustumCulled = false;
      group.add(mesh);
      ribbons.push(positions);
    }
  }
  group.userData = { particles, ribbons, core, edge, shape };
  return group;
}
function updateAchievementPlume(s, engine) {
  const def = S.TRAILS[s.lo.trail];
  if (!def?.shape) return;
  let plume = s.mesh.userData.achievementPlume;
  if (!plume) {
    plume = s.mesh.userData.achievementPlume = buildAchievementPlume(def);
    plume.position.copy(engine.position);
    s.mesh.add(plume);
  }
  plume.visible = engine.visible && s.mesh.visible;
  if (!plume.visible) return;
  const { particles, ribbons, core, edge, shape } = plume.userData;
  const t = s.trail.time.value,
    power = s.boosting ? 1.8 : 0.62 + 0.38 * Math.max(0, s.thr);
  const length = 5.4 * power,
    width = 0.73 * Math.sqrt(power),
    transform = plumeTransform;
  for (let lane = 0; lane < ribbons.length; lane++) {
    const positions = ribbons[lane],
      n = positions.count / 2 - 1;
    for (let i = 0; i <= n; i++) {
      const u = i / n,
        phase = u * 13 - t * 3;
      const x =
        shape === 'stitch'
          ? (lane ? 1 : -1) * Math.sin(phase) * width * (0.25 + u)
          : Math.sin(u * 10 - t * 2 + lane * 0.55) * width * (0.25 + u);
      const y =
        shape === 'stitch' ? (lane ? 1 : -1) * Math.cos(phase) * width * 0.11 : (lane - 1) * width * (0.12 + u * 0.4);
      const w = width * (shape === 'stitch' ? 0.1 : 0.27) * (1 - 0.7 * u);
      positions.setXYZ(i * 2, x, y - w, length * u);
      positions.setXYZ(i * 2 + 1, x + 0.5 * w, y + w, length * u);
    }
    positions.needsUpdate = true;
  }
  for (let i = 0; i < particles.count; i++) {
    let u = (t * 0.48 + i / particles.count) % 1,
      x = 0,
      y = 0,
      z = 0,
      size = 0.1;
    transform.rotation.set(0, 0, 0);
    if (shape === 'rings') {
      size = width * (0.24 + 1.25 * u);
      transform.scale.setScalar(size);
    } else if (shape === 'cinder') {
      u = (t * (0.42 + 0.08 * Math.sin(i)) + i * 0.618) % 1;
      x = Math.cos(i * 2.4) * width * 2 * u;
      y = Math.sin(i * 2.4) * width * 1.7 * u - u * u * 0.65;
      transform.rotation.set(i + t, i * 2 + t * 1.9, i * 3);
      transform.scale.setScalar((0.1 + 0.055 * (i % 3)) * (1 - u * 0.8));
    } else if (shape === 'shoal') {
      const school = Math.floor(i / 3),
        member = (i % 3) - 1;
      u = (t * 0.37 + school / 7) % 1;
      x = Math.sin(u * 7 + school) * width * (0.16 + u) * 1.5 + member * width * 0.2;
      y = Math.cos(u * 7 + school) * width * u * 0.6 + member * 0.1;
      z = member * 0.16;
      size = 0.105 * (1 - u * 0.75);
      transform.scale.set(size * 1.2, size, size * 1.9);
    } else if (shape === 'bits') {
      const lane = (i % 3) - 1,
        step = Math.floor(i / 3);
      u = (t * 0.46 + (step + (lane + 1) * 0.32) / 13) % 1;
      x = lane * width * (0.28 + 0.7 * u);
      y = lane * width * 0.18;
      transform.scale.set(0.1, 0.072, (step + i) % 5 === 0 ? 0.001 : length * 0.045);
    } else if (shape === 'stitch') {
      u = (((t * 3) % (Math.PI * 2)) + i * Math.PI * 2) / 13;
      transform.rotation.z = 0.65;
      size = u < 1 ? (1 - u) * 0.15 : 0;
      transform.scale.set(size * 1.5, size, size);
    } else {
      u = (t * 0.27 + i * 0.618) % 1;
      x = Math.sin(u * 10 - t * 2 + i * 0.7) * width * (0.25 + u) * 1.4;
      y = Math.cos(i * 2.4) * width * (0.22 + u);
      size = (1 - u) * 0.09;
      transform.scale.set(size, size * 1.45, size);
    }
    transform.position.set(x, y, u * length + z);
    transform.updateMatrix();
    particles.setMatrixAt(i, transform.matrix);
    plumeColor
      .copy(core)
      .lerp(edge, shape === 'stitch' || shape === 'aurora' ? 0 : i % 3 ? 0.86 : 0.18)
      .multiplyScalar(Math.max(0, 1 - u));
    particles.setColorAt(i, plumeColor);
  }
  particles.instanceMatrix.needsUpdate = true;
  particles.instanceColor.needsUpdate = true;
}
function makeTrail() {
  const n = 28,
    pos = new Float32Array(n * 3),
    col = new Float32Array(n * 3),
    g = new T.BufferGeometry();
  g.setAttribute('position', new T.BufferAttribute(pos, 3));
  g.setAttribute('color', new T.BufferAttribute(col, 3));
  const l = new T.Line(
    g,
    new T.LineBasicMaterial({ vertexColors: true, transparent: true, blending: T.AdditiveBlending, depthWrite: false }),
  );
  const time = { value: Math.random() };
  // Send a pulse down the existing wake without changing its history length or palette.
  l.material.onBeforeCompile = shader => {
    shader.uniforms.exhaustTime = time;
    shader.vertexShader =
      'uniform float exhaustTime;\n' +
      shader.vertexShader.replace(
        '#include <color_vertex>',
        '#include <color_vertex>\nvColor.rgb *= 0.86 + 0.14 * cos(float(gl_VertexID) * 0.7 - exhaustTime * 7.0);',
      );
  };
  l.frustumCulled = false;
  scene.add(l);
  return { l, pos, n, t: 0, time };
}
function resetTrail(s) {
  for (let k = 0; k < s.trail.n; k++) s.trail.pos.set([s.pos.x, s.pos.y, s.pos.z], k * 3);
  s.trail.l.geometry.attributes.position.needsUpdate = true;
}
const teamCol = s => (s.team === G.myTeam ? ALLYC : ENEMYC);
function disposeMesh(m) {
  scene.remove(m);
  const e = m.userData && m.userData.eng;
  if (e) e.material.dispose();
  const plume = m.userData?.achievementPlume;
  if (plume)
    for (const child of plume.children) {
      if (child.isInstancedMesh) child.dispose();
      child.geometry.dispose();
      child.material.dispose();
    }
} // geometry is cached and shared
function addShip(info) {
  const s = S.newShip({
    id: info.id,
    name: info.name,
    team: info.team,
    lo: info.lo,
    up: info.up || {},
    human: info.human,
    livery: info.livery || '',
    rating: info.rating,
    buf: [],
  });
  s.vpos = new T.Vector3();
  s.vprev = new T.Vector3();
  s.vq = new T.Quaternion();
  s.vqprev = new T.Quaternion();
  s.corr = new T.Vector3();
  s.mount = info.mount ? S.mountLayout(info.mount) : null;
  s.cargoUnits = info.cargoUnits || 0;
  s.npcKind = info.npc || null;
  S.worldStats(s);
  if (info.st) Object.assign(s.st, info.st);
  s.hub = G.sector === 'hub';
  s.engineOff = !!info.eo;
  s.gravityCarry = !!info.gravityCarry;
  s.gearDown = !!info.gd;
  s.park = info.park || 0;
  s.kills = info.k || 0;
  s.assists = info.a || 0;
  s.deaths = info.d || 0;
  s.caps = info.c || 0;
  s.spawnN = info.sp || 0;
  s.pos.set(...info.p);
  s.q.set(...info.q);
  if (Number.isFinite(info.thr)) s.thr = info.thr;
  if (info.v) s.vel.fromArray(info.v);
  s.alive = !!info.alive;
  s.hp = s.st.hp;
  s.sh = s.st.sh;
  s.stage = 0;
  s.prot = info.prot || 0;
  s.protLeft = s.protSpan = s.prot;
  s.mesh = s.capital ? buildCapital(s.npcKind) : buildShip(s.lo, teamCol(s), 0, s.livery);
  updateHullMounts(s);
  s.mesh.visible = s.alive;
  scene.add(s.mesh);
  s.trail = makeTrail();
  updateTrailColors(s);
  s.trail.l.visible = s.alive;
  resetTrail(s);
  s.shimmer = new T.Sprite(
    new T.SpriteMaterial({
      map: GLOW,
      color: 0x5ff7ff,
      transparent: true,
      opacity: 0,
      depthWrite: false,
      blending: T.AdditiveBlending,
    }),
  );
  s.shimmer.visible = false;
  scene.add(s.shimmer);
  G.ships.push(s);
  G.byId.set(s.id, s);
  return s;
}
function remesh(s, stage) {
  const old = s.mesh,
    prev = s.stage || 0;
  s.mesh = s.capital ? buildCapital(s.npcKind) : buildShip(s.lo, teamCol(s), stage, s.livery);
  s.mesh.position.copy(s.pos);
  s.mesh.quaternion.copy(s.q);
  updateHullMounts(s);
  s.mesh.visible = old.visible;
  scene.add(s.mesh);
  disposeMesh(old);
  if (stage > prev) {
    const gone = cutSet(s.lo.hull, stage),
      had = cutSet(s.lo.hull, prev);
    s.mesh.updateMatrixWorld();
    const pc = new T.Color(PAINTS[s.lo.paint][1]);
    for (const k of gone)
      if (!had.has(k)) {
        const [x, y, z] = k.split(',').map(Number);
        _v.set(x * VOX, y * VOX, z * VOX).applyMatrix4(s.mesh.matrixWorld);
        _d.subVectors(_v, s.pos).normalize().multiplyScalar(rnd(8, 22)).add(_t.copy(s.vel).multiplyScalar(0.6));
        spawnP(_v, _d, rnd(1.2, 2.2), VOX, Math.random() < 0.5 ? pc : new T.Color(0x2c3139), 0.3);
      }
    for (let i = 0; i < 8; i++)
      spawnP(
        s.pos,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(10, 30)),
        0.4,
        0.5,
        0xffc070,
        1.5,
      );
  }
  s.stage = stage;
}
function removeShip(s) {
  if (s.fl) fishLine(s, null);
  scene.remove(s.shimmer);
  s.shimmer.material.dispose();
  disposeMesh(s.mesh);
  scene.remove(s.trail.l);
  s.trail.l.geometry.dispose();
  s.trail.l.material.dispose();
  G.ships.splice(G.ships.indexOf(s), 1);
  G.byId.delete(s.id);
  for (const o of G.ships) if (o.tgt === s) o.tgt = null;
}
function buildBeacons() {
  for (const b of BEACONS) {
    const g = new T.Group();
    g.position.set(...b.p);
    const zone = new T.Mesh(
      new T.SphereGeometry(BEACON_R, 32, 16),
      new T.MeshBasicMaterial({
        color: 0x8899aa,
        transparent: true,
        opacity: 0.05,
        depthWrite: false,
        side: T.DoubleSide,
      }),
    );
    const ring = new T.Mesh(
      new T.TorusGeometry(BEACON_R, 0.8, 6, 64),
      new T.MeshBasicMaterial({ color: 0x8899aa, transparent: true, opacity: 0.5 }),
    );
    ring.rotation.x = Math.PI / 2;
    const core = new T.Mesh(new T.BoxGeometry(4, 4, 4), new T.MeshBasicMaterial({ color: 0x8899aa }));
    const glow = new T.Sprite(
      new T.SpriteMaterial({ map: GLOW, color: 0x8899aa, depthWrite: false, blending: T.AdditiveBlending }),
    );
    glow.scale.setScalar(40);
    g.add(zone, ring, core, glow);
    scene.add(g);
    G.bcMesh.push({ g, zone, ring, core, glow });
  }
}
function beaconCol(own) {
  return own < 0 ? 0x8899aa : own === G.myTeam ? 0x3ee8d2 : 0xff5a4c;
}
const bcCss = own => (own < 0 ? '#8899aa' : own === G.myTeam ? ALLYC : ENEMYC),
  CAPY = '#ffd23d';
// a beacon being captured shows yellow; a contested one (both wings inside) breathes
const bcLook = b => (b && b[2] === 1 ? CAPY : bcCss(b ? b[0] : -1));
function turRem(id, boom) {
  const u = G.tur && G.tur.get(id);
  if (!u) return;
  scene.remove(u.m);
  u.m.traverse(o => {
    if (o.geometry) o.geometry.dispose();
  });
  for (const x of u.m.userData.mats) x.dispose();
  if (boom) {
    flash(u.m.position, 14, 0xffb060, 0.45);
    for (let i = 0; i < 14; i++)
      spawnP(
        u.m.position,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(8, 30)),
        rnd(0.3, 0.7),
        rnd(0.4, 0.9),
        pick([0xffd27a, 0x8f949c]),
        1.2,
      );
    sfx('boom', u.m.position);
  }
  G.tur.delete(id);
}
function turAdd(id, own, p) {
  const o = G.byId.get(own);
  if (!o || (G.tur && G.tur.has(id))) return;
  const m = turretMesh(teamCol(o), o.team === G.myTeam);
  m.position.set(...p);
  scene.add(m);
  (G.tur || (G.tur = new Map())).set(id, { m, own: o, team: o.team, t: S.TUR_T, hp: 1 });
}
// world objects from the newer hulls (server snapshot 'ob'): Aegis walls, Sapper mines, Anchor beacons, Harpoon tethers
const OBGEO = { m: new T.OctahedronGeometry(1.6, 0), b: new T.OctahedronGeometry(2.4, 0) },
  RINGS = [],
  SPH = new T.SphereGeometry(1, 24, 12);
const obCol = team => new T.Color(team === G.myTeam ? ALLYC : ENEMYC);
function obNew(a) {
  const k = a[0];
  let m = null;
  if (k === 'w') {
    const g = new T.PlaneGeometry(S.WL_W, S.WL_H, 8, 5),
      c = obCol(a[11]);
    m = new T.Group();
    const f = new T.Mesh(
      g,
      new T.MeshBasicMaterial({
        color: c,
        transparent: true,
        opacity: 0.2,
        side: T.DoubleSide,
        blending: T.AdditiveBlending,
        depthWrite: false,
      }),
    );
    const wg = new T.WireframeGeometry(g),
      w = new T.LineSegments(
        wg,
        new T.LineBasicMaterial({
          color: c,
          transparent: true,
          opacity: 0.55,
          blending: T.AdditiveBlending,
          depthWrite: false,
        }),
      );
    m.add(f, w);
    m.userData.mats = [f.material, w.material];
    m.userData.geos = [g, wg];
  } else if (k === 'm' || k === 'b') {
    const mat = new T.MeshBasicMaterial({
      color: k === 'm' && a[5] !== G.myTeam ? 0xff3b2e : obCol(a[5]),
      transparent: true,
      opacity: 0.9,
    });
    m = new T.Mesh(OBGEO[k], mat);
    m.userData.mats = [mat];
    m.userData.geos = [];
  } else if (k === 't') {
    const g = new T.BufferGeometry().setFromPoints([new T.Vector3(), new T.Vector3()]),
      mat = new T.LineBasicMaterial({ color: 0xffd23d, transparent: true, opacity: 0.9 });
    m = new T.Line(g, mat);
    m.frustumCulled = false;
    m.userData.mats = [mat];
    m.userData.geos = [g];
  }
  if (!m) return null;
  scene.add(m);
  return { k, m, a };
}
function obUpd(o, a) {
  o.a = a;
  const m = o.m;
  if (o.k === 'w') {
    m.position.set(a[2], a[3], a[4]);
    m.up.set(a[8], a[9], a[10]);
    m.lookAt(_t.set(a[2] + a[5], a[3] + a[6], a[4] + a[7]));
    m.userData.mats[0].opacity = 0.08 + 0.2 * a[12];
  } else if (o.k === 'm' || o.k === 'b') m.position.set(a[2], a[3], a[4]);
  else if (o.k === 't') {
    o.from = G.byId.get(a[1]);
    o.to = G.byId.get(a[2]);
  }
}
function obFrame(dt) {
  if (G.obj)
    for (const o of G.obj.values()) {
      if (o.k === 't') {
        const A = o.from,
          B = o.to;
        if (!A || !B || !A.alive || !B.alive) {
          o.m.visible = false;
          continue;
        }
        o.m.visible = true;
        const p = o.m.geometry.attributes.position,
          pa = A === P ? P.vpos : A.pos,
          pb = B === P ? P.vpos : B.pos;
        p.setXYZ(0, pa.x, pa.y, pa.z);
        p.setXYZ(1, pb.x, pb.y, pb.z);
        p.needsUpdate = true;
      } else if (o.k === 'm') {
        o.m.rotation.y += dt * 2;
        o.m.userData.mats[0].opacity = o.a[6] ? 0.55 + 0.45 * Math.sin(G.t * 8) : 0.3;
      } else if (o.k === 'b') {
        o.m.rotation.y += dt * 1.2;
        o.m.userData.mats[0].opacity = 0.45 + 0.45 * o.a[6];
      }
    }
  for (let i = RINGS.length - 1; i >= 0; i--) {
    const r = RINGS[i];
    r.t += dt;
    const f = r.t / r.life;
    if (f >= 1) {
      scene.remove(r.m);
      r.m.material.dispose();
      RINGS.splice(i, 1);
      continue;
    }
    r.m.scale.setScalar(Math.max(0.01, r.r * Math.sqrt(f)));
    r.m.material.opacity = 0.35 * (1 - f);
  }
}
function ring(p, r, col, life) {
  if (me.set.quality === 'low' && RINGS.length > 3) return;
  const m = new T.Mesh(
    SPH,
    new T.MeshBasicMaterial({
      color: col,
      transparent: true,
      opacity: 0.35,
      blending: T.AdditiveBlending,
      depthWrite: false,
      wireframe: true,
    }),
  );
  m.position.copy(p);
  m.scale.setScalar(0.01);
  scene.add(m);
  RINGS.push({ m, r, life, t: 0 });
}
function obDel(o) {
  scene.remove(o.m);
  for (const x of o.m.userData.mats) x.dispose();
  for (const g of o.m.userData.geos) g.dispose();
}
function onObj(ob) {
  const L = G.obj || (G.obj = new Map()),
    seen = new Set();
  for (const a of ob || []) {
    const key = a[0] === 't' ? 't' + a[1] : a[0] + a[1];
    seen.add(key);
    let o = L.get(key);
    if (!o) {
      o = obNew(a);
      if (!o) continue;
      L.set(key, o);
      if (a[0] === 'w' || a[0] === 'b') flash(_o2.set(a[2], a[3], a[4]), 8, a[0] === 'w' ? 0x7fd8ff : 0x6dffa0, 0.3);
    }
    obUpd(o, a);
  }
  for (const [k, o] of L)
    if (!seen.has(k)) {
      obDel(o);
      L.delete(k);
    }
}
function obClear() {
  if (G.obj) {
    for (const o of G.obj.values()) obDel(o);
    G.obj.clear();
  }
  for (const r of RINGS) {
    scene.remove(r.m);
    r.m.material.dispose();
  }
  RINGS.length = 0;
  if (G.ghIds) G.ghIds.clear();
}
function cleanup() {
  peachFieldClear();
  stopFreecam(false);
  const b = $('#forfeit');
  G.mid = 0;
  G.unstuckPending = false;
  $('#pause-unstuck-status').textContent = '';
  setConfirmedDock(0);
  G.postBook = null;
  G.postRead = 0;
  G.leaveArm = 0;
  b.classList.remove('armed');
  delete b.dataset.label;
  b.disabled = false;
  b.classList.remove('tutread');
  b.style.removeProperty('--read');
  beam.visible = false;
  G.fish = null;
  G.fcardT = 0;
  $('#fishcard').classList.remove('on');
  obClear();
  if (G.tur) for (const id of [...G.tur.keys()]) turRem(id, false);
  for (const s of G.ships.slice()) removeShip(s);
  for (const f of FL) {
    f.life = 0;
    f.s.visible = false;
  }
  for (const b of G.bcMesh) {
    scene.remove(b.g);
    b.g.traverse(o => {
      o.geometry && o.geometry.dispose();
      o.material && o.material.dispose();
    });
  }
  G.lockedBy = [];
  G.lockSet = new Set();
  G.noteUntil = 0;
  $('#bignote').textContent = '';
  $('#lockframe').classList.remove('on');
  G.bcMesh = [];
  G.bc = [];
  G.dn = [];
  G.tut = null;
  if (G.tutMark) {
    scene.remove(G.tutMark);
    G.tutMark = null;
  }
  P = null;
  while (projs.length) PFREE.push(projs.pop());
  pN = 0;
  $('#feed').innerHTML = '';
  el.sb.classList.remove('on');
  $('#tutp').style.display = 'none';
  $('#loadout').classList.remove('on');
  engineOff();
}

// ---------- network
const N = {
  ws: null,
  ok: false,
  tok: store.get('qub3_tok', null),
  pid: null,
  queued: false,
  lobby: null,
  retry: 0,
  off: null,
  online: 0,
  ping: 0,
  seq: 0,
  pend: [],
  out: [],
  acc: 0,
  inT: 0,
  lastC: null,
  err: { sum: 0, n: 0, max: 0 },
};
function send(o) {
  if (N.ws && N.ws.readyState === 1) N.ws.send(JSON.stringify(o));
}
function connect() {
  let ws;
  try {
    ws = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + '/ws');
  } catch (e) {
    return later();
  }
  N.ws = ws;
  ws.onopen = async () => {
    N.ok = true;
    N.retry = 0;
    netStatus();
    const h = { t: 'hello', workshopSeq: true, token: N.tok, callsign: me.callsign };
    if (typeof S.greenhouseOrbit === 'function') h.capabilities = ['greenhouse-orbit'];
    // in the desktop app, sign in with Steam: a fresh ticket per connection, checked by the server with Valve
    if (NATIVE && NATIVE.steam) {
      try {
        const inf = await NATIVE.steam.info();
        N.steamInfo = inf;
        if (inf && inf.ok) {
          const tk = await NATIVE.steam.ticket();
          if (tk) h.steam = { ticket: tk, name: inf.name };
        }
      } catch (e) {}
    }
    if (ws.readyState === 1) ws.send(JSON.stringify(h));
  };
  ws.onmessage = e => {
    let m;
    try {
      m = JSON.parse(e.data);
    } catch (x) {
      return;
    }
    try {
      onMsg(m);
    } catch (x) {
      console.error(x);
    }
  };
  ws.onclose = () => {
    const was = N.ok;
    N.ok = false;
    N.ws = null;
    N.queued = false;
    N.lobby = null;
    N.duel = null;
    N.hubPilots = [];
    renderDuels();
    if (G.state === 'match') {
      // No live sector remains on a closed socket. Do not stack the in-flight
      // menu over a disconnected world (or carry its orbit clock into reconnect).
      G.state = 'menu';
      toMenu();
      notice(
        G.practice
          ? 'Connection to the server dropped.'
          : 'Connection to the server dropped, so that match counts as a loss.',
      );
    } else show('menu');
    netStatus();
    if (!N.noRetry && (was || N.retry < 20)) later();
  };
}
function later() {
  setTimeout(connect, Math.min(10000, 800 * 2 ** N.retry++));
}
setInterval(() => {
  if (N.ok) send({ t: 'ping', c: performance.now() });
}, 2000);
function onMsg(m) {
  switch (m.t) {
    case 'refused':
      if (m.kind === 'signin') {
        N.noRetry = true;
        location.replace('/login');
        return;
      }
      N.refused = m.msg || 'The server refused this connection.';
      N.noRetry = true;
      show('menu');
      notice(N.refused);
      netStatus();
      break;
    case 'hubpilots':
      N.hubPilots = m.pilots;
      renderDuels();
      break;
    case 'dueloffer':
      N.duel = m.offer;
      renderDuels();
      if (m.offer && m.offer.incoming) {
        $('#duelmenu').open = true;
        centerMsg('Duel challenge', m.offer.from + ' · Esc → Hub duels to respond', 4);
      }
      if (m.msg) notice(m.msg);
      break;
    case 'bio_state':
      galleyPanel.update(m);
      break;
    case 'dockMarket':
      dockMarket.reply(m);
      break;
    case 'orderBook':
      if (!dockedAtHub() || (m.orderId || null) !== (exchangeView === 'pinned' ? G.pinnedOrder?.id : null)) break;
      G.postBook = m;
      if (m.orderId) saveOrderGoal(m.rows[0] || { ...G.pinnedOrder, left: 0 });
      renderPostRows();
      break;
    case 'cg':
      for (const k of ['finishes', 'bait', 'tradeSeq', 'wreckTrip']) if (m[k] !== undefined) me[k] = m[k];
      if (m.project) {
        me.project = m.project;
        renderProjects();
      }
      me.vault = m.vault;
      me.cargo = m.cargo;
      if (m.receipt) {
        G.dockReceipt = m.receipt;
        G.dockReceipt.canister = Object.keys(m.receipt.items).find(k => S.PAINT_CASES[k]);
        $('#receipt-items').textContent =
          'Moved to your vault · ' +
          Object.entries(m.receipt.items)
            .map(([k, n]) => n.toLocaleString() + ' × ' + postName(k))
            .join(', ');
        $('#receipt-xp').textContent = '+' + m.receipt.xp.toLocaleString() + ' Hauling XP';
      }
      renderDockReceipt();
      if (m.flog) me.flog = m.flog;
      if (typeof m.credits === 'number') me.credits = m.credits;
      applySkills(m.skills);
      if ($('#station').classList.contains('on') && me.fit && m.fit) {
        const changed = S.FIT_SLOTS.find(sl => (me.fit[sl] || null) !== (m.fit[sl] || null));
        if (changed) {
          const item = m.fit[changed];
          G.stationNote = item
            ? 'Equipped ' +
              S.CRAFT[item].name +
              '.' +
              (me.fit[changed] ? ' Previous equipment returned to your vault.' : '')
            : 'Equipment returned to your vault.';
        }
      }
      me.fit = m.fit;
      if (m.mounts) me.mounts = m.mounts;
      G.cap = m.cap;
      if (P && G.sector && m.mounts) {
        P.mount = S.mountLayout(m.mounts[P.lo.hull]);
        P.cargoUnits = m.used || 0;
        updateHullMounts(P);
      }
      if (P && m.st && G.sector) P.st = Object.assign({}, P.st, m.st);
      if ($('#station').classList.contains('on')) renderStation();
      if ($('#skills').classList.contains('on')) renderSkills();
      if ($('#menu.on')) {
        renderJourney();
        renderManifest();
      }
      break;
    case 'hk':
      openHack(m);
      break;
    case 'fs':
      fishMsg(m);
      break;
    case 'fcatch':
      fishCatch(m);
      break;
    case 'peachTrail':
      peachTrailStart(m);
      break;
    case 'peachPocket':
      peachPocket(m);
      break;
    case 'peachMark':
      peachMark(m);
      break;
    case 'hkr':
      hackResult(m);
      break;
    case 'rimwarn': {
      const nm = k => S.NAMES2[k] || (S.CRAFT[k] && S.CRAFT[k].name) || k,
        cg = Object.entries(m.cargo || {}).map(([k, n]) => `${n} ${nm(k)}`);
      const was = G.rimWarn;
      G.rimWarn = {
        to: m.to,
        ok: !!(was && was.ok && was.to === m.to && performance.now() - was.okAt < 1500),
        okAt: was && was.okAt,
        lines: [
          cg.length ? `Cargo: ${cg.join(', ')}` : 'Cargo: empty',
          `If destroyed, you drop the entire hold (about ${m.v || 0} cr).`,
          'You return to the Hub with your fitted modules. Your vault is safe.',
        ],
      };
      break;
    }
    case 'chat':
      chatAdd(m.from, m.msg, m.bot);
      break;
    case 'race':
      raceMsg(m);
      break;
    case 'rboard':
      if (m.c === G.sector) G.rboard = m;
      break;
    case 'pinv':
      G.inv = { code: m.code, from: m.from, until: performance.now() + 20000 };
      chatAdd('', `${m.from} invited you to their party. Press ${keyName(BK.accept)} within 20 s to join.`);
      break;
    case 'testerLiveries': {
      if (!N.acct) break;
      N.acct.testerLiveries = m.owned;
      if (G.htab === 'cosmetics' && $('#hangar').classList.contains('on')) renderCosmetics();
      const msg = 'Tester livery earned: ' + m.added.join(', ');
      if (G.state === 'match') centerMsg('', msg, 4);
      else notice(msg);
      break;
    }
    case 'liveryEquipped':
      me.equippedLivery = m.id;
      G.liveryPending = false;
      $('#livery-status').textContent =
        m.error || (m.id ? 'Livery equipped across your fleet.' : 'Saved hull finish restored.');
      if (G.htab === 'cosmetics' && $('#hangar').classList.contains('on')) renderCosmetics();
      if (G.state === 'menu') rebuildPreview();
      break;
    case 'note':
      if (m.unstuck) {
        G.unstuckPending = false;
        notice(m.msg);
        $('#pause-unstuck-status').textContent = m.msg;
        refreshUnstuckButtons();
      }
      if (m.loss) {
        me.lastRimLoss = m.loss;
        renderRimReceipt();
        show('menu');
        break;
      }
      if (bigNote(m.msg)) break;
      if ($('#station').classList.contains('on')) {
        G.stationNote = m.msg;
        $('#stnote').textContent = m.msg;
      } else if (G.state === 'match') centerMsg('', m.msg, 3.2);
      else notice(m.msg);
      break;
    case 'party':
      N.party = m.code ? m : null;
      renderParty();
      netStatus();
      break;
    case 'welcome':
      G.chatDisabled = !!m.chatDisabled;
      chatClose(false);
      $('#chat').style.display = G.chatDisabled ? 'none' : '';
      $('#chatlog').textContent = '';
      renderTodo(m.todo);
      N.steam = m.steam || null;
      if (m.b && m.b !== BUILD) {
        let tried = null;
        try {
          tried = sessionStorage.getItem('q3b');
        } catch (e) {}
        if (tried !== m.b) {
          N.stale = m.b;
          if (G.state !== 'match') {
            try {
              sessionStorage.setItem('q3b', m.b);
            } catch (e) {}
            location.reload();
            return;
          }
        }
      }
      N.tok = m.token;
      N.pid = m.pid;
      G.pinnedOrder = store.get('qub3_order_goal_' + N.pid, null);
      N.online = m.online;
      N.acct = m.acct || null;
      N.liveryCatalog = m.liveryCatalog || [];
      G.previewLivery = null;
      G.liveryPending = false;
      if (m.token || !m.acct) store.set('qub3_tok', m.token);
      applyProf(m.prof, true);
      netStatus();
      $('#signout').hidden = !N.acct;
      if (!pilotNamed()) {
        refreshScreen();
        askPilotName();
        break;
      } // all pilots choose their name before flying
      if (G.state === 'menu') {
        if (!me.picked) show('starter');
        else {
          refreshScreen();
          goHub();
        }
      }
      break;
    case 'pname':
      if (m.ok) {
        N.acct = m.acct;
        applyProf(m.prof);
        $('#pname').classList.remove('on');
        if (G.state === 'menu') {
          refreshScreen();
          goHub();
        }
      } else {
        $('#pnerr').textContent = m.err || 'Try another name.';
        $('#pnin').focus();
      }
      break;
    case 'tutdone':
      if (m.ok) {
        applyProf(m.prof);
        send({ t: 'leave' });
        toMenu();
      } else {
        if (G.tut) G.tut.finishing = false;
        centerMsg('', m.msg || 'Finish the tutorial first.', 3.2);
      }
      break;
    case 'prof':
      applyProf(m.prof);
      refreshScreen();
      break;
    case 'todo':
      renderTodo(m.todo);
      break;
    case 'm':
      reconcile(m);
      break;
    case 'pong':
      N.ping = Math.round(performance.now() - m.c);
      break;
    case 'lobby':
      N.queued = !m.cancel && m.n > 0;
      N.lobby = m;
      if (m.online) N.online = m.online;
      netStatus();
      break;
    case 'match':
      startMatch(m);
      break;
    case 'gateOrbit':
      observeGateOrbit(m);
      break;
    case 's':
      onSnap(m);
      break;
    case 'e':
      for (const e of m.e) onEvent(e);
      break;
    case 'end':
      onEnd(m);
      break;
    case 'left':
      applyProf(m.prof);
      if (G.state === 'match') toMenu();
      if (m.error) notice('The match hit a server error and was closed.');
      break;
  }
}
// pilot-name prompt on first sign-in, and account sign out
function pilotNamed() {
  return !!me.named && (!N.acct || N.acct.named);
}
function askPilotName() {
  const d = $('#pname'),
    i = $('#pnin');
  i.value = me.callsign || '';
  $('#pnerr').textContent = '';
  d.classList.add('on');
  setTimeout(() => {
    i.focus();
    i.select();
  }, 50);
}
$('#pnform').addEventListener('submit', e => {
  e.preventDefault();
  const v = $('#pnin')
    .value.replace(/[^\w .\-]/g, '')
    .trim()
    .slice(0, 16);
  if (!v) {
    $('#pnerr').textContent = 'Letters, numbers, spaces, . or - only.';
    return;
  }
  send({ t: 'pname', callsign: v });
});
$('#signout').addEventListener('click', async () => {
  N.noRetry = true;
  try {
    await fetch('/api/account/logout', { method: 'POST', headers: { 'content-type': 'application/json' }, body: '{}' });
  } catch (e) {}
  location.replace('/login');
});
function netStatus() {
  const n = $('#net'),
    st =
      N.steam && N.steam.ok
        ? ` · Steam: ${N.steam.name || 'signed in'}`
        : N.steam && N.steam.err
          ? ' · Steam sign-in failed, flying as a guest'
          : N.steamInfo && !N.steamInfo.ok
            ? ' · Steam not running, flying as a guest'
            : '';
  n.textContent = N.refused
    ? N.refused
    : N.ok
      ? `Online · ${N.online} pilot${N.online === 1 ? '' : 's'} connected${st}${N.acct ? ' · signed in as ' + N.acct.user : ''}`
      : 'Server unreachable, retrying…';
  n.style.setProperty('--c', N.ok ? ALLYC : ENEMYC);
  refreshUnstuckButtons();
  const follower = N.party && !N.party.lead && N.party.members.length > 1;
  $('#haven').textContent = inSector() ? 'Resume flying (Esc)' : 'Fly to the Hub';
  const drift = G.state === 'match' && !!G.sector && S.SECTORS[G.sector].pve,
    block = !pilotNamed() ? 'Choose a pilot name first.' : '';
  for (const id of ['#play', '#practice', '#tutorial', '#haven']) {
    const b = $(id),
      locked = id === '#tutorial' ? !pilotNamed() : !!block;
    b.disabled =
      !N.ok ||
      !R ||
      locked ||
      (follower && (id === '#play' || id === '#practice')) ||
      (drift && id !== '#haven' && id !== '#play');
    b.title = locked ? block : '';
  }
  $('#tutorial').classList.toggle('pri', !me.tutDone && !inSector());
  $('#haven').classList.toggle('pri', !!me.tutDone || inSector());
  $('#tutgate').textContent =
    block ||
    (!me.tutDone ? 'Optional · five short steps in a safe practice area.' : 'Replay the flight lesson any time.');
  renderJourney();
  $('#soloqueue').disabled = !N.ok || !R || !pilotNamed() || !!(N.party && N.party.members.length > 1);
  renderProjects();
  renderDuels();
  lobbyStatus();
}
// party panel: create / join by code / members and their status
function renderParty() {
  if (G.state === 'menu') rebuildPreview();
  const pt = N.party,
    box = $('#pmembers');
  if (pt) $('#partymenu').open = true;
  $('#pnone').hidden = !!pt;
  $('#pleave').hidden = !pt;
  $('#pcode').textContent = pt
    ? 'Party code. Share it with a friend:'
    : 'Fly with friends: same team in ranked and practice';
  $('#pcodebox').hidden = !pt;
  if (pt) $('#pcodeval').textContent = pt.code;
  box.innerHTML = '';
  if (pt)
    for (const m of pt.members) {
      const d = document.createElement('div');
      d.className = 'pm';
      const b = document.createElement('b');
      b.textContent = (m.leader ? '★ ' : '') + m.name;
      const sp = document.createElement('span');
      sp.textContent = `${HULLS[m.hull] ? HULLS[m.hull].name : m.hull} · ${m.rating}${m.busy ? ' · ' + m.busy : ''}`;
      d.append(b, sp);
      box.append(d);
    }
  netStatus();
}
function lobbyStatus() {
  const solo = N.queued && N.lobby && N.lobby.mode === 'solo',
    team = N.queued && !solo,
    wait = solo
      ? 'Waiting for a human opponent · no bots or countdown'
      : team
        ? N.lobby.n + ' pilots · launching in ' + N.lobby.in + ' s'
        : '';
  $('#qline').textContent = N.queued && G.sector ? wait + ' · cancel from the Esc menu' : '';
  $('#soloqueue').textContent = solo ? 'Cancel 1v1 search' : 'Find human opponent';
  $('#solostatus').textContent = solo ? wait : '';
  const sr = me.solo || { rating: 1000, w: 0, l: 0, d: 0 };
  $('#solorank').textContent =
    sr.rating + ' 1v1 rating · ' + sr.w + 'W ' + sr.l + 'L ' + sr.d + 'D · separate from team rating';
  $('#play').textContent = team ? 'Cancel search' : 'Find arena match';
  $('#lobbymsg').textContent = team ? wait + '. Rating needs 2 humans per team; otherwise an unranked skirmish.' : '';
  if (solo) $('#solomenu').open = true;
  if (team) $('#arenamenu').open = true;
}

function notice(t) {
  $('#msgnote').textContent = t;
}
const UNSTUCK_SECTORS = new Set([
  'hub',
  'greenhouse',
  'gravlab',
  'haven',
  'quarry',
  'abyss',
  'drift',
  'foundry',
  'reach',
]);
function unstuckAvailable() {
  return (
    N.ok &&
    N.ws?.readyState === 1 &&
    G.state === 'match' &&
    UNSTUCK_SECTORS.has(G.sector) &&
    !N.queued &&
    !!P?.alive &&
    Number.isSafeInteger(G.mid) &&
    G.mid > 0
  );
}
function refreshUnstuckButtons() {
  const available = unstuckAvailable();
  for (const id of ['#unstuck-menu', '#unstuck-pause']) {
    const button = $(id);
    button.disabled = !available || !!G.unstuckPending;
    button.title = available
      ? 'Move to a safe entry point when flight is blocked'
      : 'Available while flying in a free-flight sector';
  }
}
function requestUnstuck() {
  if (!unstuckAvailable() || G.unstuckPending) return;
  G.unstuckPending = true;
  const requestAt = (G.unstuckRequestAt = performance.now());
  notice('Checking a safe recovery point…');
  $('#pause-unstuck-status').textContent = 'Checking a safe recovery point…';
  refreshUnstuckButtons();
  send({ t: 'unstuck', mid: G.mid });
  setTimeout(() => {
    if (!G.unstuckPending || G.unstuckRequestAt !== requestAt) return;
    G.unstuckPending = false;
    notice('No response from the server. Please try again.');
    $('#pause-unstuck-status').textContent = 'No response from the server. Please try again.';
    refreshUnstuckButtons();
  }, 10000);
}

// ---------- match flow
function startMatch(m) {
  presence(
    m.mode === 'hub'
      ? 'Hanging out at the Hub'
      : m.mode === 'haven'
        ? 'Mining in Haven'
        : m.mode === 'drift'
          ? 'Hunting pirates in the Drift'
          : m.mode === 'rim'
            ? 'Risking it all in Black Rim'
            : m.mode === 'tut'
              ? 'Tutorial'
              : `${m.practice ? 'Practice' : 'Ranked'} · ${(MODES[m.mode] || { name: 'Match' }).name}`,
  );
  const tb = performance.now();
  audioOn();
  cleanup();
  if (!S.SECTORS[m.mode]) {
    N.queued = false;
    N.lobby = null;
  }
  lobbyStatus();
  preview.visible = false;
  G.engineOff = false;
  G.gearDown = false;
  G.havenRouteStep = 0;
  G.havenRouteSide = null;
  G.mode = m.mode;
  G.mid = m.mid;
  G.trial = m.trial || null;
  G.practice = m.practice;
  G.skirmish = !!m.skirmish;
  G.goal = m.goal;
  N.pend = [];
  N.out = [];
  N.acc = 0;
  N.lastC = null;
  G.myId = m.you;
  const mine = m.ships.find(s => s.id === m.you);
  G.myTeam = mine.team;
  G.sector = S.SECTORS[m.mode] ? m.mode : null;
  const SC = G.sector && S.SECTORS[G.sector];
  G.tool = G.sector === 'haven';
  if (G.sector && G.sector !== 'hub' && S.SECTOR_TEXT[G.sector]) {
    const sc = G.sector;
    setTimeout(() => {
      if (G.sector === sc) centerMsg(S.SECTORS[sc].name, S.SECTOR_TEXT[sc].arrival.replace(/^[^.]*\.\s*/, ''), 3.5);
    }, 700);
  }
  if (G.sector === 'hub')
    setTimeout(() => {
      if (G.sector === 'hub')
        centerMsg(
          'The Hub',
          `Esc for menu · ${keyName(BK.engine)} engines · ${keyName(BK.gear)} gear · ${keyName(BK.chat)} chat · land on the lit terrace`,
          4,
        );
    }, 700);
  P_hack_reset();
  G.bound = SC ? SC.size : ARENA;
  if (G.sector) {
    buildHaven(G.sector, m.mined, m.wrecks);
    observeGateOrbit(m.gateOrbit, tb);
    updateGateOrbit();
  } else {
    dropHaven();
    buildRocks(m.seed, m.mode === 'tut');
  }
  $('#hud').classList.toggle('tutorial', m.mode === 'tut');
  $('#hud').classList.toggle('sector', !!G.sector);
  $('#hud').classList.toggle('safe', !!SC && !SC.pve);
  $('#hud').classList.toggle('pvp', !!SC && !!SC.pvp);
  G.rimWarn = null;
  $('#leavenote').textContent = SC
    ? ''
    : m.mode === 'tut'
      ? 'You can replay the lesson any time.'
      : m.trial
        ? 'Return to the Hub when you finish your trial.'
        : m.mode === 'duel'
          ? 'Leaving concedes the duel.'
          : m.practice
            ? 'Practice does not affect your rating.'
            : 'Leaving now counts as a loss.';
  $('#forfeit').textContent = !SC
    ? m.mode === 'tut'
      ? 'Leave tutorial'
      : m.trial
        ? 'End ship trial'
        : m.mode === 'duel'
          ? 'Concede duel'
          : m.practice
            ? 'Leave practice'
            : 'Leave match'
    : SC.pvp
      ? 'Log off in Black Rim (your ship stays in space for 60 s)'
      : SC.pve && !SC.gravityLab
        ? 'Leave the Drift'
        : `Leave ${SC.name} (your cargo is kept)`;
  if (G.mode === 'dom') buildBeacons();
  G.bc = m.bc || [];
  for (const i of m.ships) addShip(i);
  P = G.byId.get(m.you);
  if (G.mode === 'tut') {
    P.thr = 0;
    P.vel.set(0, 0, 0);
  }
  P.vpos.copy(P.pos);
  P.vprev.copy(P.pos);
  P.vq.copy(P.q);
  P.vqprev.copy(P.q);
  for (const s of G.ships) for (let st = 1; st < 4; st++) shipGeo(s.lo, teamCol(s), st); // damage stages built now, not mid-fight
  peachFieldStart(m);
  for (const a of m.lines || []) {
    const s = G.byId.get(a[0]);
    if (s) fishLine(s, new T.Vector3(a[1], a[2], a[3]), a[4], true);
  }
  G.camQ = P.q.clone();
  G.specQ = P.q.clone();
  G.score = m.sc;
  G.time = m.time;
  G.cd = m.cd;
  G.t = 0;
  G.over = null;
  G.cur.x = G.cur.y = 0;
  G.deathPos = P.pos.clone();
  G.deathT = 0;
  G.killer = null;
  N.off = null;
  $$('.screen').forEach(s => s.classList.remove('on'));
  $('#results').classList.remove('on');
  $('#hud').classList.add('on');
  G.state = 'match';
  cam.fov = me.set.fov;
  cam.updateProjectionMatrix();
  $('#goal').textContent =
    (G.trial ? 'SHIP TRIAL · ' : G.mode === 'solo' ? 'RANKED 1v1 · ' : G.mode === 'duel' ? 'HUB DUEL · ' : '') +
    (G.practice && G.mode !== 'tut' ? (G.skirmish ? 'unranked skirmish · ' : 'practice · ') : '') +
    (G.mode === 'dom' ? `first to ${G.goal}` : G.mode === 'tut' ? 'tutorial' : `first to ${G.goal}`);
  G.locked = document.pointerLockElement === cv;
  $('#pause').classList.remove('on');
  G.released = !!topOverlay();
  engineOn();
  prewarm();
  PROF.build = performance.now() - tb;
  renderDuels();
  if (G.mode === 'tut') startTutorial();
  else if (G.cd > COUNTDOWN) renderLoadout();
  if (!P.alive && G.cd <= COUNTDOWN) centerMsg('Joining in progress', '', 3);
}
// compile every shader this scene uses now, during the loadout screen, instead of mid-fight
async function prewarm() {
  if (!R) return;
  for (const f of FL) f.s.visible = true;
  parts.count = 1;
  bolts.count = 1;
  try {
    if (R.isWebGPURenderer) await R.compileAsync(scene, cam);
    else R.compile(scene, cam);
  } catch (e) {
    console.warn('QUB3 shader warmup:', e);
  }
  for (const f of FL) f.s.visible = f.life > 0;
  parts.count = 0;
  bolts.count = 0;
}
const _aimC = new T.Vector3(),
  _moC = new T.Vector3(),
  _mvC = new T.Vector3();
function applyCmd(s, c, replay) {
  syncLocalHubRocks();
  if (c[8] & 28)
    for (let i = 0; i < 3; i++)
      if (c[8] & (4 << i)) {
        const k = S.useSkill(s, i);
        if (k && !replay) skillFx(s, k);
      }
  s.thr = c[6];
  S.fly(
    s,
    STEP,
    {
      yaw: c[1],
      pitch: c[2],
      roll: c[3],
      strafe: c[4],
      lift: c[5],
      boost: c[7],
      brake: !!(c[8] & 64),
      engineOff: !!(c[8] & 128),
      gearDown: !!(c[8] & 256),
      throttleStop: !!(c[8] & S.THROTTLE_STOP_FLAG),
    },
    { sector: G.sector, rocks, mined: G.mined, hubSeconds: G.hubSeconds },
  );
  S.collide(
    s,
    rocks,
    () => {
      if (replay) return;
      G.shake = Math.min(1, G.shake + 0.4);
      for (let i = 0; i < 6; i++)
        spawnP(s.pos, _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).multiplyScalar(15), 0.5, 0.4, 0xffe0a0, 1);
    },
    G.bound || ARENA,
    G.sector ? G.mined : null,
  );
  S.gunCool(s, STEP);
  S.skillTick(s, STEP);
  const gm = !G.sector ? 3 : (S.SECTORS[G.sector].pve || S.SECTORS[G.sector].gravity) && !(c[8] & 32) ? 3 : 0;
  if (c[8] & gm && s.alive)
    for (const sl of [0, 1])
      if (c[8] & (1 << sl) & gm) {
        const w = S.gunFire(s, S.cmdAim(s, c, 10 + sl * 3, _aimC), sl, S.shotRand(c[0], sl), _moC, _mvC);
        if (!replay) {
          if (w) shotFx(s, w, sl, _moC, _mvC, _aimC);
          else beamHold(s, sl, _aimC);
        }
      }
}
// authoritative state from the server: rewind to it, replay the inputs it hasn't processed yet, and blend away any visible jump
function reconcile(m) {
  if (!P || !P.alive || m.sp !== P.spawnN || G.state !== 'match') return;
  _s.copy(P.pos);
  P.winchLoad = m.winchLoad || null;
  if (m.cargoUnits !== undefined) P.cargoUnits = m.cargoUnits;
  P.pos.set(...m.p);
  P.q.set(...m.q);
  P.vel.set(...m.v);
  P.av.set(...m.av);
  P.boostE = m.be;
  P.boostCooldown = m.bcd || 0;
  P.thr = m.thr;
  P.engineOff = !!m.eo;
  P.gravityCarry = !!m.gravityCarry;
  P.gearDown = !!m.gd;
  P.park = m.park || 0;
  if (G.confirmedDock !== P.park) {
    setConfirmedDock(P.park);
    refreshDockServices();
    renderJourney();
  }
  if (m.w) {
    const w = m.w;
    P.heat = w[0];
    P.heat2 = w[1];
    P.oh = !!(w[2] & 1);
    P.oh2 = !!(w[2] & 2);
    P.fireT = w[3];
    P.fireT2 = w[4];
    P.side = w[5];
    P.side2 = w[6];
  }
  S.setSkillState(P, m.sk);
  P.thBy = P.thById ? G.byId.get(P.thById) || null : null;
  G.lockedBy = m.lk || [];
  G.lockSet = new Set(G.lockedBy);
  let lastA = null;
  while (N.pend.length && N.pend[0][0] <= m.ack) lastA = N.pend.shift();
  if (m.w && lastA && lastA[0] === m.ack && lastA.h !== undefined)
    N.err.heat = Math.max(N.err.heat || 0, Math.abs(lastA.h - m.w[0]));
  for (const c of N.pend) applyCmd(P, c, true);
  _s.sub(P.pos);
  const e = _s.length();
  N.err.sum += e;
  N.err.n++;
  N.err.max = Math.max(N.err.max, e);
  if (e < 25) {
    P.corr.add(_s);
    P.vprev.sub(_s);
  } else {
    P.corr.set(0, 0, 0);
    P.vprev.copy(P.pos);
    P.vqprev.copy(P.q);
  }
}
function toMenu() {
  if (N.stale) {
    try {
      sessionStorage.setItem('q3b', N.stale);
    } catch (e) {}
    location.reload();
    return;
  }
  unlockPointer();
  $('#pause').classList.remove('on');
  $('#hud').classList.remove('on');
  show('menu');
  goHub();
}
// Enter the Hub automatically; the optional tutorial never blocks flight.
function goHub() {
  if (!R || !N.ok || !me.picked || !pilotNamed() || G.state === 'match') return;
  send({ t: 'sector', s: 'hub' });
}
function launchTutorial() {
  if (!pilotNamed()) return;
  if (me.tutOffer) {
    me.tutOffer = false;
    send({ t: 'tutoffer' });
  }
  audioOn();
  if (N.queued) send({ t: 'cancel' });
  send({ t: 'tutorial' });
}
// ---------- sector chat and party invites (the Hub is where pilots meet)
// bot: a pirate or hunter radio line (shown in the enemy colour, in italics)
function chatAdd(from, msg, bot) {
  if (G.chatDisabled) return;
  const L = $('#chatlog');
  if (!L) return;
  const d = document.createElement('div');
  if (bot) d.className = 'bot';
  if (from) {
    const b = document.createElement('b');
    b.textContent = from + ': ';
    d.append(b);
  }
  if (bot) {
    const t = document.createElement('span');
    t.textContent = msg;
    d.append(t);
  } else d.append(document.createTextNode(msg));
  L.append(d);
  while (L.children.length > 8) L.firstChild.remove();
  setTimeout(() => d.classList.add('old'), 14000);
  setTimeout(() => d.remove(), 15000);
}
function chatOpen() {
  const i = $('#chatin');
  if (!i || G.chatDisabled || !inSector()) return false;
  i.classList.add('on');
  i.value = '';
  for (const k in K) K[k] = false;
  i.focus();
  for (const d of $('#chatlog').children) d.classList.remove('old');
  return true;
}
function chatClose(sendIt) {
  const i = $('#chatin');
  if (!i) return;
  const v = i.value.trim();
  i.classList.remove('on');
  i.blur();
  i.value = '';
  if (sendIt && v && !G.chatDisabled) send({ t: 'chat', msg: v.slice(0, 140) });
}
// invite the pilot nearest your crosshair (within 15 degrees and 600 m), or failing that the nearest pilot within 120 m
function invitePilot() {
  if (!P || !inSector()) return;
  const f = S.fwdOf(P, new T.Vector3());
  let best = null,
    bs = 1e9;
  for (const s of G.ships) {
    if (s === P || !s.human || !s.alive) continue;
    const v = s.pos.clone().sub(P.vpos),
      d = v.length();
    if (d < 1) continue;
    const a = Math.acos(clamp(v.dot(f) / d, -1, 1));
    const sc = a < 0.26 && d < 600 ? a * 1000 + d * 0.1 : d < 120 ? 1000 + d : 1e9;
    if (sc < bs) {
      bs = sc;
      best = s;
    }
  }
  if (!best) {
    centerMsg('', 'Aim at a pilot to invite them to your party', 2.2);
    return;
  }
  send({ t: 'pinvite', id: best.id });
}
function acceptInvite() {
  const v = G.inv;
  if (!v || performance.now() > v.until) {
    G.inv = null;
    return;
  }
  send({ t: 'pjoin', code: v.code });
  chatAdd('', `Joined ${v.from}'s party.`);
  G.inv = null;
}
function srvNow() {
  return Date.now() + (N.off || 0);
}
function onTur(tu) {
  const seen = new Set();
  if (P) P.turT = 0;
  for (const a of tu || []) {
    seen.add(a[0]);
    if (!G.tur || !G.tur.has(a[0])) turAdd(a[0], a[7], [a[1], a[2], a[3]]);
    const u = G.tur && G.tur.get(a[0]);
    if (!u) continue;
    u.m.position.set(a[1], a[2], a[3]);
    u.hp = a[5];
    u.t = a[6];
    if (P && a[7] === P.id) P.turT = a[6];
  }
  if (G.tur) for (const id of [...G.tur.keys()]) if (!seen.has(id)) turRem(id, false);
}
function onSnap(m) {
  const off = m.ts - Date.now();
  onTur(m.tu);
  onObj(m.ob);
  if (N.off === null || off > N.off) N.off = off;
  else N.off += (off - N.off) * 0.02;
  const wasLoadout = G.cd > COUNTDOWN;
  G.score = m.sc;
  G.time = m.tm;
  G.cd = m.cd;
  if (m.bc) updBeacons(m.bc);
  if (wasLoadout && G.cd <= COUNTDOWN) {
    $('#loadout').classList.remove('on');
    G.released = !!topOverlay();
  }
  for (const a of m.s) {
    const s = G.byId.get(a[0]);
    if (!s) continue;
    const fl = a[13];
    s.hp = a[11];
    s.sh = a[12];
    if (s === P) {
      const tot = a[11] + a[12];
      if (G.tool && G.sector === 'drift' && P.hpTot !== undefined && tot < P.hpTot - 1 && P.alive) {
        G.tool = false;
        centerMsg('Under fire', 'Weapons online. T switches back to tools.', 2.2);
      }
      P.hpTot = tot;
    }
    s.kills = a[16];
    s.assists = a[17];
    s.deaths = a[18];
    s.caps = a[20] || 0;
    s.carryV = a[21] || 0;
    if (s === P) {
      if (P.alive && P.sh + P.hp < (P.lastHS || 1e9) - 1) {
        const dmg = (P.lastHS || 0) - P.hp - P.sh;
        G.hurtT = 0.35;
        G.shake = Math.min(1, G.shake + dmg / 250);
        sfx('hurt');
        rumble(clamp(dmg / 300, 0.15, 0.8), 0.3, 120);
      }
      P.lastHS = P.hp + P.sh;
      P.srvProt = !!(fl & 4);
      P.respawnT = a[15];
      if (!(fl & 1) && P.alive && G.t - (P.spawnAt || 0) > 1) killLocal(P, null, 0);
      continue;
    }
    const ck = !!(fl & 128);
    if (ck && s.team !== G.myTeam) {
      s.ckT = 1;
      s.hid = true;
      if (s === P.tgt) P.tgt = null;
      continue;
    }
    if (s.hid) {
      s.hid = false;
      s.buf.length = 0;
    }
    s.buf.push({ ts: m.ts, p: [a[1], a[2], a[3]], q: [a[4], a[5], a[6], a[7]], v: [a[8], a[9], a[10]] });
    if (s.buf.length > 40) s.buf.shift();
    s.ckT = ck ? 1 : 0;
    s.sgT = fl & 256 ? 1 : 0;
    s.boosting = !!(fl & 2);
    s.prot = fl & 4 ? 1 : 0;
    s.flareT = fl & 8 ? 1 : 0;
    s.bwT = fl & 16 ? 1 : 0;
    s.ocT = fl & 32 ? 1 : 0;
    s.repT = fl & 64 ? 1 : 0;
    s.scM = fl & 512 ? 1 : 0;
    s.rmT = fl & 1024 ? 1 : 0;
    s.thT = fl & 2048 ? 1 : 0;
    s.engineOff = !!(fl & 4096);
    if (s.engineOff) {
      if (P.tgt === s) P.tgt = null;
      if (P.lk === s || P.lkTo === s) {
        P.lk = P.lkTo = null;
        P.lkT = 0;
      }
    }
    s.gearDown = !!(fl & 8192);
    s.thr = a[14];
    if (!(fl & 1) && s.alive) killLocal(s, null, 0);
  }
}
function updBeacons(bc) {
  bc.forEach((b, i) => {
    const m = G.bcMesh[i],
      o0 = G.bc[i];
    if (m && (!o0 || o0[0] !== b[0] || (o0[2] === 1) !== (b[2] === 1))) {
      const c = b[2] === 1 ? 0xffd23d : beaconCol(b[0]);
      for (const o of [m.zone, m.ring, m.core, m.glow]) o.material.color.setHex(c);
    }
  });
  G.bc = bc;
}
function onEvent(e) {
  const k = e[0],
    s = G.byId.get(e[1]);
  if (k === 'dc') {
    for (const id of e[1]) (G.ghIds || (G.ghIds = new Set())).add(id);
    return;
  }
  if (k === 'gx') {
    _o2.set(e[2], e[3], e[4]);
    flash(_o2, 9, 0x9fd8ff, 0.35);
    for (let i = 0; i < 14; i++)
      spawnP(
        _o2,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(6, 22)),
        rnd(0.3, 0.6),
        rnd(0.4, 0.8),
        0x9fd8ff,
        1.2,
      );
    sfx('pop', _o2);
    return;
  }
  if (k === 'tp') {
    const o = G.byId.get(e[1]);
    if (!o) return;
    flash((o === P ? P.vpos : o.pos).clone(), 10, 0x6dffa0, 0.35);
    o.pos.set(e[2], e[3], e[4]);
    o.q.set(e[5], e[6], e[7], e[8]);
    if (o === P) {
      P.corr.set(0, 0, 0);
      P.vpos.copy(P.pos);
      P.vprev.copy(P.pos);
      P.vq.copy(P.q);
      P.vqprev.copy(P.q);
      G.camQ = P.q.clone();
    } else o.buf = [{ ts: srvNow() - 200, p: [e[2], e[3], e[4]], q: [e[5], e[6], e[7], e[8]], v: [0, 0, 0] }];
    resetTrail(o);
    flash(o.pos, 10, 0x6dffa0, 0.35);
    sfx('dash', o === P ? null : o.pos);
    return;
  }
  if (k === 'rm') {
    const o = G.byId.get(e[2]);
    if (o) {
      const p = o === P ? P.vpos : o.pos;
      flash(p, 14, 0xffb060, 0.4);
      sfx('boom', o === P ? null : p);
    }
    return;
  }
  if (k === 'emp') {
    const o = G.byId.get(e[1]);
    if (o) ring(o === P ? P.vpos : o.pos, S.EMP_R, 0x8fb8ff, 0.6);
    return;
  }
  if (k === 'sc') {
    const o = G.byId.get(e[1]);
    if (o) ring(o === P ? P.vpos : o.pos, S.SC_R, 0x7fe0d4, 1.1);
    return;
  }
  if (k === 'vt') {
    const o = G.byId.get(e[1]);
    if (o) {
      const p = o === P ? P.vpos : o.pos;
      ring(p, S.VT_R, 0xff8a3d, 0.45);
      flash(p, 8 + 16 * Math.min(1, e[2]), 0xff8a3d, 0.4);
      sfx('boom', o === P ? null : p);
    }
    return;
  }
  if (k === 'th' || k === 'thx') return;
  if (k === 'tu') {
    turAdd(e[1], e[2], [e[3], e[4], e[5]]);
    const o = G.byId.get(e[2]);
    if (o) skillFx(o, 'deploy');
    return;
  }
  if (k === 'tf') {
    const u = G.tur && G.tur.get(e[1]);
    if (!u) return;
    const o = _o2.set(...e[2]);
    newProj(o, _v2.set(...e[3]), WEAPONS.laser, u.team, false, 0, null);
    sfx('laser', o);
    _v2.set(...e[3]);
    u.m.userData.head.lookAt(_t.copy(o).add(_v2));
    return;
  }
  if (k === 'tx') {
    turRem(e[1], !!e[2]);
    return;
  }
  if (k === 'f') {
    if (!s || s === P) return;
    const w = S.wepOf(s.lo, e[4]),
      o = _o2.set(...e[2]);
    for (const v of e[3]) {
      const pb = newProj(o, _v2.set(...v), w, s.team, false, e[4], null);
      if (e[5]) pb.hm = G.byId.get(e[5]) || null;
    }
    sfx(wsfx(w), o);
    if (Math.random() < 0.3) flash(o, w.size * 5, w.col, 0.08);
  } else if (k === 'bz') {
    if (!s || s === P || !s.alive) return;
    const w = S.wepOf(s.lo, e[2]);
    if (!w || !w.beam) return;
    const be = beamSet(s, e[2], _v2.set(e[3], e[4], e[5]), e[6], e[7]);
    beamFx(be, w);
    sfx('laser', s.pos);
    return;
  } else if (k === 'sp') {
    if (!s) return;
    s.pos.set(e[2], e[3], e[4]);
    s.q.set(e[5], e[6], e[7], e[8]);
    s.spawnN = e[9];
    s.prot = e[10] === undefined ? 2.5 : e[10];
    s.protLeft = s.protSpan = s.prot;
    s.srvProt = s.prot > 0;
    s.alive = true;
    s.mesh.visible = true;
    s.trail.l.visible = true;
    s.hp = s.st.hp;
    s.sh = s.st.sh;
    if (s.stage) remesh(s, 0);
    if (s === P) {
      N.pend = [];
      N.out = [];
      N.acc = 0;
      P.corr.set(0, 0, 0);
      P.vpos.copy(P.pos);
      P.vprev.copy(P.pos);
      P.vq.copy(P.q);
      P.vqprev.copy(P.q);
      P.vel
        .set(0, 0, -1)
        .applyQuaternion(P.q)
        .multiplyScalar(P.st.spd * 0.6);
      if (e.length >= 15) P.vel.set(e[12], e[13], e[14]);
      P.av.set(0, 0, 0);
      P.heat = P.heat2 = 0;
      P.oh = P.oh2 = false;
      P.fireT = P.fireT2 = 0;
      P.side = P.side2 = 1;
      S.skillReset(P);
      G.lockedBy = [];
      G.lockSet = new Set();
      P.engineOff = false;
      P.gearDown = false;
      P.park = 0;
      setConfirmedDock(0);
      G.engineOff = false;
      G.gearDown = false;
      P.boostE = 1;
      P.boostCooldown = 0;
      P.free = 0;
      P.thr = Number.isFinite(e[11]) ? e[11] : 0.8;
      P.tgt = null;
      P.spawnAt = G.t;
      P.lastHS = P.hp + P.sh;
      G.camQ = P.q.clone();
      G.killer = null;
      $('#spec').textContent = '';
    } else {
      s.buf = [{ ts: srvNow() - 200, p: [e[2], e[3], e[4]], q: [e[5], e[6], e[7], e[8]], v: [0, 0, 0] }];
      s.vel.set(0, 0, 0);
    }
    resetTrail(s);
  } else if (k === 'k') {
    const v = G.byId.get(e[2]);
    if (!v) return;
    if (v !== P) v.pos.set(e[3], e[4], e[5]);
    v.vel.set(e[6], e[7], e[8]);
    killLocal(v, s || null, e[9] || 0, e[10]);
  } else if (k === 'bm') {
    const p = new T.Vector3(e[1], e[2], e[3]),
      me = e[5] === G.myId || e[6] === G.myId,
      big = e[4] > 25;
    for (let i = 0; i < (big ? 14 : 6); i++)
      spawnP(
        p,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(8, 30)),
        rnd(0.25, 0.6),
        rnd(0.4, 0.9),
        pick([0xffe0a0, 0xffffff]),
        1,
      );
    if (me) {
      G.shake = Math.min(1, G.shake + (big ? 0.6 : 0.25));
      sfx('pop', p);
    }
  } else if (k === 'b') {
    const p = new T.Vector3(e[2], e[3], e[4]);
    flash(p, e[5] * 2.4, 0xffb060, 0.5);
    for (let i = 0; i < 18; i++)
      spawnP(
        p,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(10, 45)),
        rnd(0.3, 0.8),
        rnd(0.4, 1),
        pick([0xffd27a, 0xff8a3d]),
        1.5,
      );
    sfx('pop', p);
  } else if (k === 'vx') {
    if (!G.mined) return;
    const a = G.field[e[1]];
    if (!a) return;
    let g = G.mined.get(a.id);
    if (!g) G.mined.set(a.id, (g = new Set()));
    g.add(e[2]);
    S.gravityEdit(a, e[2], true, G.sector);
    S.astRadius(a, g);
    astTouch(a, e[2]);
    const i = e[2] * 4,
      lum = a.vox[i + 3];
    _v2
      .set(a.vox[i], a.vox[i + 1], a.vox[i + 2])
      .multiplyScalar(S.AST_V)
      .add(a.c);
    for (let j = 0; j < (me.set.quality === 'low' ? 3 : 7); j++)
      spawnP(
        _v2,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).multiplyScalar(9),
        rnd(0.5, 1),
        rnd(0.5, 0.9),
        ORE_HEX[lum] || 0x5ff7e6,
        1.5,
      );
    if (e[3] === G.myId) sfx(lum ? 'mineL' : 'mine');
  } else if (k === 'wk') {
    if (G.wrecks) wreckAdd(e[1], e[2], e[3], e[4], e[5], e[6], e[7]);
  } else if (k === 'wr') {
    wreckRem(e[1]);
  } else if (k === 'vr') {
    if (!G.mined) return;
    const a = G.field[e[1]],
      g = G.mined.get(e[1]);
    if (!a || !g) return;
    g.delete(e[2]);
    S.gravityEdit(a, e[2], false, G.sector);
    S.astRadius(a, g);
    astTouch(a, e[2]);
  } else if (k === 'fl') {
    if (!s) return;
    fishLine(s, e.length > 2 ? new T.Vector3(e[2], e[3], e[4]) : null, e[5]);
  } else if (k === 'fb') {
    if (!s || !s.fl) return;
    const b = s.fl.b;
    for (let i = 0; i < (e[2] ? 12 : 6); i++)
      spawnP(
        b,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).multiplyScalar(e[2] ? 12 : 5),
        rnd(0.3, 0.7),
        rnd(0.3, 0.6),
        0xbff6ff,
        1.5,
      );
    sfx('splash', s === P ? null : b);
  } else if (k === 'fc') {
    const f = S.FISH[e[2]];
    if (!f) return;
    const b = new T.Vector3(e[3], e[4], e[5]),
      cols = f.c.map(c => parseInt(c.slice(1), 16));
    for (let i = 0; i < 18; i++)
      spawnP(
        b,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(6, 20)),
        rnd(0.4, 1),
        rnd(0.4, 1),
        pick(cols),
        1.2,
      );
    if (s && s !== P) fishLine(s, null);
  } else if (k === 'lvl') {
    if (s === P) {
      centerMsg(`${e[2][0].toUpperCase() + e[2].slice(1)} level ${e[3]}`, '', 2.5);
      sfx('locked');
    }
  } else if (k === 'sk') {
    if (s && s !== P && s.alive) skillFx(s, e[2]);
  } else if (k === 'dm') {
    if (e[1] !== G.myId) return;
    const t = G.byId.get(e[2]);
    if (!t || e[3] <= 0) return;
    const w = S.wepOf(P.lo, e[4]),
      weak = S.through(e[4] ? P.lo.wep2 : P.lo.wep, t.lo.shd) < 0.5 && t.sh > 0;
    const ex = G.dn.find(d => d.id === t.id && d.slot === e[4] && d.t < 0.3);
    if (ex) {
      ex.n += e[3];
      ex.t = 0;
      ex.p.copy(t.pos);
    } else
      G.dn.push({
        id: t.id,
        slot: e[4],
        n: e[3],
        t: 0,
        p: t.pos.clone().add(_v.set(rnd(-3, 3), t.r + 2, rnd(-3, 3))),
        col: weak ? '#93a1ad' : TYPECOL[w.type],
      });
  } else if (k === 'livery') {
    if (s && s.livery !== e[2]) {
      s.livery = e[2];
      remesh(s, s.stage);
    }
  } else if (k === 'lo') {
    if (!s) return;
    s.up = e[3] || {};
    s.mount = G.sector && e[4] ? S.mountLayout(e[4]) : null;
    S.setLoadout(s, e[2]);
    updateTrailColors(s);
    if (e[5]) Object.assign(s.st, e[5]);
    s.hp = s.st.hp;
    s.sh = s.st.sh;
    remesh(s, 0);
    for (let st = 1; st < 4; st++) shipGeo(s.lo, teamCol(s), st);
    if (G.cd > COUNTDOWN) renderLoadout();
  } else if (k === 'cap') {
    const mine = e[2] === G.myTeam;
    centerMsg(`Beacon ${BEACONS[e[1]].n} ${mine ? 'captured' : 'lost'}`, '', 1.6);
    sfx(mine ? 'cap' : 'lost');
  } else if (k === 'neu') {
    centerMsg(`Beacon ${BEACONS[e[1]].n} neutralized`, '', 1.2);
  } else if (k === 'rem') {
    if (s) removeShip(s);
    if (G.cd > COUNTDOWN) renderLoadout();
  } else if (k === 'add') {
    if (!G.byId.has(e[1].id)) {
      addShip(e[1]);
      const n = G.byId.get(e[1].id);
      if (n.human && n !== P && !G.ships.some(o => o !== n && o.name === n.name))
        feedText(n, G.sector ? ` arrived in ${S.SECTORS[G.sector].name}` : ' joined the match');
      if (G.cd > COUNTDOWN) renderLoadout();
    }
  } else if (k === 'gh') {
    if (!s) return;
    s.ghost = !!e[2];
    feedText(s, e[2] ? ' logged off: their ship stays in space for 60 s' : ' is back in their ship');
  } else if (k === 'bot') {
    if (!s) return;
    feedText(s, ' left; an AI pilot took over');
    s.human = false;
    S.setLoadout(s, s.lo);
    s.name = e[2];
  } else if (k === 'over') {
    const r = G.myTeam ? 1 - e[1] : e[1];
    centerMsg(r === 1 ? 'Victory' : r === 0 ? 'Defeat' : 'Draw', 'Match over', 3);
    G.over = r;
  }
}
function killLocal(v, killer, slot, cause) {
  if (!v.alive) return;
  if (v === P && G.peach) {
    peachTrailClear();
    G.peach.offer = null;
    G.peach.pocket = null;
  }
  v.alive = false;
  if (v === P && G.confirmedDock) {
    setConfirmedDock(0);
    refreshDockServices();
  }
  explode(v);
  v.mesh.visible = false;
  v.shimmer.visible = false;
  v.trail.l.visible = false;
  for (const o of G.ships) if (o.tgt === v) o.tgt = null;
  if (cause === 'overload') feedText(v, ' lost their ship to an engine overload');
  else addFeed(killer, v);
  if (killer === P) {
    centerMsg('Kill', v.name, 1.2);
    sfx('kill');
    rumble(0.2, 0.5, 150);
  }
  if (v === P) {
    if (cause === 'overload') centerMsg('Engine overload', 'Boost and air brake held together', 3);
    rumble(1, 1, 500);
    G.deathPos = P.pos.clone();
    G.deathBy = killer;
    G.killer = killer;
    G.killSlot = slot;
    G.deathT = 0;
    G.specI = 0;
    if (killer) G.specQ = killer.q.clone();
  }
}
function onEnd(m) {
  applyProf(m.prof);
  G.state = 'results';
  unlockPointer();
  engineOff();
  $('#hud').classList.remove('on');
  $('#pause').classList.remove('on');
  $('#loadout').classList.remove('on');
  el.sb.classList.remove('on');
  showResults(m);
}
function showResults(m) {
  const res = m.res,
    d = m.d,
    rating = m.mode === 'solo' ? me.solo.rating : me.rating,
    old = rating - d,
    t0 = tier(old),
    t1 = tier(rating),
    title = res === 1 ? 'Victory' : res === 0 ? 'Defeat' : 'Draw',
    dom = m.mode === 'dom';
  const myT = G.myTeam,
    rows = t =>
      m.rows
        .filter(s => s.team === t)
        .sort((a, b) => b.k - a.k)
        .map(
          s =>
            `<tr${s.id === G.myId ? ' class="me"' : ''}><td>${esc(s.name)}<span class="tag">${s.human ? 'Pilot' : 'AI'}</span></td><td class="n">${s.k}</td><td class="n">${s.a}</td><td class="n">${s.d}</td>${dom ? `<td class="n">${s.c || 0}</td>` : ''}<td class="n hide-s">${Math.round(s.dmg / 100) / 10}k</td></tr>`,
        )
        .join('');
  const tbl = t =>
    `<div><h3 style="color:${t === myT ? ALLYC : ENEMYC}">${t === myT ? 'Your wing' : 'Enemy wing'} · ${m.sc[t]}</h3><table><thead><tr><th>Pilot</th><th class="n">K</th><th class="n">A</th><th class="n">D</th>${dom ? '<th class="n">Caps</th>' : ''}<th class="n hide-s">Dmg</th></tr></thead><tbody>${rows(t)}</tbody></table></div>`;
  const rate = m.practice
    ? `<span>${m.trial ? 'Ship trial' : m.mode === 'duel' ? 'Hub duel' : m.skirmish ? 'Unranked skirmish' : 'Practice'}: no rating change</span>`
    : `<b>${rating}${m.mode === 'solo' ? ' · 1v1' : ''}</b><span class="num" style="color:${d >= 0 ? ALLYC : ENEMYC};font-size:22px">${d >= 0 ? '+' : ''}${d}</span><span>${t1[0] !== t0[0] ? (rating > old ? 'Promoted to ' : 'Dropped to ') + t1[1] : t1[1]}</span>`;
  $('#resp').innerHTML =
    `<p class="big" style="color:${res === 1 ? ALLYC : res === 0 ? ENEMYC : '#e9eff1'}">${title}${m.forfeit ? ' · Forfeit' : ''}</p>
 <div class="delta">${rate}<span class="cr" style="font-size:20px">+${m.cr} credits</span><span>${me.credits} total</span></div>
 <div class="teams">${tbl(myT)}${tbl(1 - myT)}</div>
 <div class="row" style="grid-template-columns:repeat(2,minmax(0,1fr))"><button class="btn pri" id="again">${m.mode === 'duel' ? 'Return to Hub' : m.trial ? 'Try again' : m.practice && !m.skirmish ? 'Practice again' : 'Queue again'}</button><button class="btn" data-go="menu">Menu</button></div>`;
  G.againMode = m.mode;
  G.againTrial = m.trial || null;
  G.againPractice = m.practice && !m.skirmish ? m.mode : null;
  $('#results').classList.add('on');
}
function lockPointer() {
  if (tutorialComplete() || document.pointerLockElement === cv || G.lockPending || XR.on) return;
  try {
    const r = cv.requestPointerLock && cv.requestPointerLock();
    if (r && r.then) {
      G.lockPending = true;
      r.then(
        () => {
          G.lockPending = false;
        },
        () => {
          G.lockPending = false;
        },
      );
    }
  } catch (e) {
    G.lockPending = false;
  }
}
function flightCapture() {
  if (G.state === 'match' && !G.released && !topOverlay() && !overlayOn() && G.cd <= COUNTDOWN && !G.locked)
    lockPointer();
}
function unlockPointer() {
  try {
    if (document.pointerLockElement) document.exitPointerLock();
  } catch (e) {}
}
function release() {
  if (G.freecam) {
    stopFreecam();
    return;
  }
  if (G.state !== 'match') return;
  if (G.sector) {
    G.released = true;
    for (const k in K) K[k] = false;
    unlockPointer();
    if (!overlayOn() && !G.hack) show('menu');
    return;
  }
  if (G.released) return;
  G.released = true;
  for (const k in K) K[k] = false;
  unlockPointer();
  $('#pause').classList.add('on');
  refreshUnstuckButtons();
}
function toggleGear() {
  if (!P || !P.alive || G.state !== 'match' || G.cd > 0) return;
  G.gearDown = !G.gearDown;
  P.gearDown = G.gearDown;
  if (!G.gearDown) {
    setConfirmedDock(0);
    refreshDockServices();
  }
  centerMsg(
    G.gearDown ? 'Landing gear down' : 'Landing gear up',
    (PAD.active ? padName(BP.gear) : keyName(BK.gear)) + ' · landing gear',
    2,
  );
}
function toggleEngine() {
  if (!P || !P.alive || G.state !== 'match' || G.cd > 0) return;
  G.engineOff = !G.engineOff;
  P.engineOff = G.engineOff;
  P.thr = 0;
  audioOn();
  centerMsg(
    G.engineOff ? 'Engines off' : 'Engines online',
    !G.engineOff
      ? 'Throttle up to fly'
      : G.sector === 'gravlab'
        ? 'Coasting · gravity bends your path · ' +
          (PAD.active ? padName(BP.engine) : keyName(BK.engine)) +
          ' to restart'
        : 'Untargetable · coasting · ' + (PAD.active ? padName(BP.gear) : keyName(BK.gear)) + ' gear down to land',
    2.5,
  );
}
function takeStick(captureMouse = true) {
  stopFreecam(false);
  if (tutorialComplete()) return;
  dockMarket.leave();
  audioOn();
  $('#pause').classList.remove('on');
  if (inSector()) $$('.screen').forEach(s => s.classList.remove('on', 'ov'));
  G.released = false;
  G.cur.x = G.cur.y = 0;
  if (captureMouse) lockPointer();
  if (el.center.textContent.startsWith('Click')) el.center.textContent = '';
}

// ---------- pre-match loadout screen: inspect both wings
function renderLoadout() {
  const o = $('#loadout');
  if (!P || G.cd <= COUNTDOWN) {
    o.classList.remove('on');
    return;
  }
  const wing = t =>
    G.ships
      .filter(s => s.team === t)
      .map(
        s =>
          `<tr${s === P ? ' class="me"' : ''}><td>${esc(s.name)}${s.human ? '' : '<span class="tag">AI</span>'}</td><td>${HULLS[s.lo.hull].name.split(' ').pop()}</td><td><span style="color:${TYPECOL[WEAPONS[s.lo.wep].type]}">${WEAPONS[s.lo.wep].type}</span> + <span style="color:${TYPECOL[WEAPONS[s.lo.wep2].type]}">${WEAPONS[s.lo.wep2].type}</span></td><td>${SHIELDS[s.lo.shd].type}</td></tr>`,
      )
      .join('');
  const tb = t =>
    `<div><h3 style="color:${t === G.myTeam ? ALLYC : ENEMYC}">${t === G.myTeam ? 'Your wing' : 'Enemy wing'}</h3><table><thead><tr><th>Pilot</th><th>Ship</th><th>Weapons</th><th>Shield</th></tr></thead><tbody>${wing(t)}</tbody></table></div>`;
  const mix = { l: 0, k: 0, x: 0 };
  for (const s of G.ships)
    if (s.team !== G.myTeam)
      for (const w of [WEAPONS[s.lo.wep], WEAPONS[s.lo.wep2]]) for (const d of DT) mix[d] += (w.mix[d] * w.dmg) / w.rof;
  const tot = mix.l + mix.k + mix.x || 1;
  o.querySelector('#lopp').innerHTML =
    `<div class="bhead"><h2>${G.trial ? 'Ship trial · ' + HULLS[G.trial].name : (MODES[G.mode] || MODES.tdm).name}${G.practice && !G.trial && G.mode !== 'duel' ? ' · Practice' : ''}</h2><span class="num" id="lotm" style="font-size:22px"></span></div>
 <div class="lteams">${tb(G.myTeam)}${tb(1 - G.myTeam)}</div>
 <p class="note">Enemy firepower: ${DT.map(d => `<span style="color:${TYPECOL[DTNAME[d]]}">${DTNAME[d]} ${Math.round((mix[d] / tot) * 100)}%</span>`).join(' · ')}. Best counter: <b>${SHIELDS[S.bestShield(mix)].name}</b>${me.owned.shd.includes(S.bestShield(mix)) ? '' : ' (locked)'}.</p>
 <p class="note">Dock at the Hub to change your hull and weapons in the Hangar.</p>`;
  o.classList.add('on');
}

// ---------- tutorial: a guided practice run with markers and training drones
const tutKey = a => esc(PAD.active ? padName(BP[a]) : keyName(BK[a]));
const TUT_STEPS = [
  {
    t: 'Take your first flight',
    p: () =>
      `You start at rest. Hold ${tutKey('thrUp')} to accelerate. Move the mouse gently to steer through the glowing ring. You cannot take damage here.`,
    mark: f => f.multiplyScalar(160),
  },
  {
    t: 'Stop where you want',
    p: () => `Hold ${tutKey('brake')} to come to a complete stop. Throttle stays at zero until you accelerate again.`,
    brake: true,
  },
  {
    t: 'Take down a drone',
    p: () =>
      `Aim at a training drone and hold ${tutKey('fire1')}. Aim at the small diamond to lead your shots. Release fire if the heat ring turns red. Destroy one drone.`,
    kills: 1,
  },
  {
    t: 'Use your ship skill',
    p: () =>
      `Press ${tutKey('skill')} for ${SKILLS[SHIPSKILL[P ? P.lo.hull : 'fighter']].name}. ${SKILLS[SHIPSKILL[P ? P.lo.hull : 'fighter']].blurb}`,
    use: 2,
  },
  {
    t: 'Ready for your first outing',
    p: 'The Hub is your home. Follow the first-outing objective to mine in safe Haven and make your first fishing rig. Or open the menu and try an arena match.',
    done: true,
  },
];
function startTutorial() {
  G.tut = { i: -1, k0: 0 };
  nextTut();
}
function tutReady() {
  return !!G.tut;
}
function tutorialComplete() {
  return !!(G.tut && TUT_STEPS[G.tut.i]?.done);
}
function finishTut() {
  const tu = G.tut;
  if (!tu || !TUT_STEPS[tu.i].done || tu.finishing) return;
  tu.finishing = true;
  send({ t: 'tutdone' });
}
function nextTut() {
  const tu = G.tut;
  if (!tu || (tu.i >= 0 && !TUT_STEPS[tu.i].enter && !tu.acted)) return;
  tu.i++;
  const st = TUT_STEPS[tu.i];
  if (!st) return;
  if (tu.i > 0) sfx('step');
  tu.acted = false;
  if (G.tutMark) {
    scene.remove(G.tutMark);
    G.tutMark.traverse(o => {
      if (o.geometry) o.geometry.dispose();
      if (o.material) o.material.dispose();
    });
    G.tutMark = null;
  }
  tu.mark = null;
  if (st.mark && P) {
    tu.mark = st.mark(fwdOf(P, new T.Vector3())).add(P.pos);
    const m = new T.Group();
    m.add(new T.Mesh(new T.TorusGeometry(18, 1.4, 8, 48), new T.MeshBasicMaterial({ color: 0x3ee8d2 })));
    m.position.copy(tu.mark);
    scene.add(m);
    G.tutMark = m;
  }
  if (st.kills) tu.k0 = P ? P.kills : 0;
  if (st.use !== undefined) tu.c0 = P ? P.cd[st.use] : 0;
  const body = typeof st.p === 'function' ? st.p() : st.p;
  $('#tutp').innerHTML =
    `<span class="eyebrow">SAFE FLIGHT LESSON · ${tu.i + 1} / ${TUT_STEPS.length}</span><b>${st.t}</b><p>${body}</p>${st.done ? '<button class="btn pri" id="tutdone">Fly to the Hub</button>' : ''}<button class="btn sm" id="tutskip">Leave lesson</button>`;
  $('#tutp').style.display = 'block';
  $('#forfeit').disabled = false;
  $('#forfeit').textContent = st.done ? 'Finish lesson' : 'Leave lesson';
  $('#forfeit').classList.remove('tutread');
  // Release before exiting pointer lock so its change event cannot open Pause.
  // The completion panel owns input until the pilot chooses Hub or Leave lesson.
  if (st.done) {
    G.released = true;
    G.cur.x = G.cur.y = 0;
    G.skLatch = 0;
    for (const k in K) K[k] = false;
    if (P) P.thr = 0;
    $('#pause').classList.remove('on');
    unlockPointer();
    $('#tutdone').focus({ preventScroll: true });
  }
}
function tutUpdate() {
  const tu = G.tut;
  if (!tu || !P || G.cd > 0 || tu.i < 0) return;
  const st = TUT_STEPS[tu.i];
  if (!st) return;
  if (G.tutMark) {
    G.tutMark.lookAt(cam.position);
    if (P.alive && P.pos.distanceTo(tu.mark) < 35) tu.acted = true;
  } else if (st.brake && act('brake') && P.vel.length() < 2) tu.acted = true;
  else if (st.kills && P.kills - tu.k0 >= st.kills) tu.acted = true;
  else if (st.use !== undefined) {
    if (P.cd[st.use] > tu.c0 + 0.5) tu.acted = true;
    else tu.c0 = Math.min(tu.c0, P.cd[st.use]);
  }
  if (tu.acted) nextTut();
}

// ---------- own ship
function cursorR() {
  return Math.min(W, H) * 0.3;
}
const THROTTLE_STOP_HOLD_MS = 250;
function setFlightThrottle(s, dt) {
  const pressed = K.throttleUpPress || K.throttleDownPress;
  const input = clamp(
    Number(!!(act('thrUp') || K.throttleUpPress)) - Number(!!(act('thrDown') || K.throttleDownPress)) - PAD.ly,
    -1,
    1,
  );
  K.throttleUpPress = K.throttleDownPress = false;
  const direction = Math.sign(input);
  if (pressed || direction !== s.throttleStopDir) s.throttleStopDir = 0;
  if (G.engineOff || act('brake')) {
    s.thr = 0;
    s.throttleStopDir = 0;
    return false;
  }
  if (!direction) return false;
  const now = performance.now();
  const next = clamp(s.thr + input * dt * 1.3, S.THR_MIN, 1);
  if (!s.throttleStopDir) {
    const speed = s.vel.dot(fwdOf(s, _f));
    const opposesThrottle = s.thr * direction < 0;
    const crossesNeutral = opposesThrottle && next * direction >= 0;
    const opposesMotion = speed * direction < -1e-8;
    if (
      crossesNeutral ||
      (Math.abs(speed) < S.THROTTLE_STOP_SPEED && (opposesThrottle || (opposesMotion && (pressed || !s.thr))))
    ) {
      s.throttleStopDir = direction;
      s.throttleStopUntil = now + THROTTLE_STOP_HOLD_MS;
    }
  }
  if (s.throttleStopDir && now < s.throttleStopUntil) {
    s.thr = 0;
    return true;
  }
  s.thr = next;
  return false;
}
function playerCtl(s, dt) {
  const c = {
      yaw: 0,
      pitch: 0,
      roll: 0,
      strafe: 0,
      lift: 0,
      boost: false,
      fire: false,
      fire2: false,
      aim: null,
      aim2: null,
    },
    Rm = cursorR();
  let nx = G.cur.x / Rm,
    ny = G.cur.y / Rm;
  const m = Math.hypot(nx, ny);
  if (m < 0.05) {
    nx = ny = 0;
  } else {
    const k = Math.min(1, (m - 0.05) / 0.95) / m;
    nx *= k;
    ny *= k;
  }
  c.yaw = -nx;
  c.pitch = -ny * (me.set.inv ? -1 : 1);
  c.roll = (act('rollL') ? 1 : 0) - (act('rollR') ? 1 : 0);
  c.strafe = clamp((act('strafeR') ? 1 : 0) - (act('strafeL') ? 1 : 0) + PAD.lx, -1, 1);
  c.lift = (act('up') ? 1 : 0) - (act('down') ? 1 : 0);
  c.throttleStop = setFlightThrottle(s, dt);
  c.boost = act('boost');
  c.brake = act('brake');
  if (c.brake) s.thr = 0;
  pickTarget(s);
  fwdOf(s, _f);
  c.aim = _f.clone();
  c.aim2 = _f.clone();
  if (s.tgt) {
    const lk = s.lk === s.tgt,
      cone = Math.cos(lk ? 0.16 : 0.045);
    for (const slot of [0, 1]) {
      S.leadPt(s, s.tgt, S.pspd(s, slot), _l);
      _a.subVectors(_l, s.pos).normalize();
      if (_f.dot(_a) > cone) (slot ? c.aim2 : c.aim).copy(_a);
    }
    // lock assist: while locked, the nose is pulled gently onto the lead point (it's part of your inputs, so the server sees it like any turn)
    if (lk) {
      S.leadPt(s, s.tgt, S.pspd(s, 0), _l);
      _t.subVectors(_l, s.pos).normalize().applyQuaternion(_qa.copy(s.q).invert());
      if (_t.z < 0 && Math.hypot(_t.x, _t.y) < 0.34) {
        c.yaw = clamp(c.yaw - clamp(_t.x * 2.2, -0.35, 0.35), -1, 1);
        c.pitch = clamp(c.pitch + clamp(_t.y * 2.2, -0.35, 0.35), -1, 1);
      }
    }
  }
  c.fire = act('fire1');
  c.fire2 = act('fire2');
  G.aimDir = c.aim;
  G.aimDir2 = c.aim2;
  c.sk = G.skLatch;
  G.skLatch = 0;
  for (const [a, bit] of SKB) {
    const on = act(a);
    if (on && !G.skPrev[a]) c.sk |= bit;
    G.skPrev[a] = on;
  }
  return c;
}
function pickTarget(s) {
  if (G.mode === 'tut' && G.tut && G.tut.i < 2) {
    s.tgt = null;
    return;
  }
  fwdOf(s, _f);
  let best = null,
    bs = 1e9,
    cur = 1e9;
  const prev = s.tgt;
  for (const e of G.ships) {
    if (!S.targetable(e) || e.team === s.team || e.hid) continue;
    _d.subVectors(e.pos, s.pos);
    const dist = _d.length(),
      ang = Math.acos(clamp(_f.dot(_d.divideScalar(dist || 1)), -1, 1));
    if (ang > 0.55) continue;
    const sc = ang * 3 + dist / 900;
    if (e === prev) cur = sc;
    if (sc < bs) {
      bs = sc;
      best = e;
    }
  }
  const nt = prev && prev.alive && cur < 1e9 && bs > cur * 0.65 ? prev : best;
  if (nt !== prev) s.tgt = nt;
}
const SKB = [
  ['flare', 4],
  ['repair', 8],
  ['skill', 16],
];
// skill presses are latched when they happen, so a tap shorter than a frame still counts
function latchSkill(code, pad) {
  if (P?.alive && !G.freecam && !G.hack && G.cd <= 0) {
    if (pad ? code === 'thrUp' : code === BK.thrUp) K.throttleUpPress = true;
    if (pad ? code === 'thrDown' : code === BK.thrDown) K.throttleDownPress = true;
  }

  for (const [a, bit] of SKB) if (pad ? a === code : BK[a] === code) G.skLatch |= bit;
  if (pad ? code === 'mode' : BK.mode === code) toggleMode();
  if (pad ? code === 'pov' : BK.pov === code) togglePov();
  if (pad ? code === 'hack' : BK.hack === code) tryHack();
}
function skillFx(s, k) {
  const pos = s === P ? P.vpos : s.pos,
    at = s === P ? null : pos,
    lq = me.set.quality === 'low';
  if (k === 'flare') {
    for (let i = 0; i < (lq ? 10 : 24); i++) {
      _d.set(rnd(-1, 1), rnd(-0.6, 1), rnd(0.2, 1))
        .normalize()
        .applyQuaternion(s.q)
        .multiplyScalar(rnd(22, 60))
        .add(_t.copy(s.vel).multiplyScalar(0.35));
      spawnP(pos, _d, rnd(1.2, 2.4), rnd(0.6, 1.2), pick([0xffffff, 0xfff0b0, 0xffb060]), 0.5);
    }
    flash(pos, s.r * 9, 0xfff0c0, 0.35);
    sfx('flare', at);
  } else if (k === 'repair') {
    flash(pos, s.r * 5, 0x6dffa0, 0.35);
    sfx('repair', at);
  } else if (k === 'dash') {
    flash(pos, s.r * 6, 0xffe0b0, 0.25);
    for (let i = 0; i < (lq ? 6 : 14); i++)
      spawnP(
        pos,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(1, 3)).applyQuaternion(s.q).multiplyScalar(14),
        0.5,
        rnd(0.5, 0.9),
        0xffd9a0,
        1.5,
      );
    sfx('dash', at);
  } else if (k === 'overcharge') {
    flash(pos, s.r * 5, 0xc9a2ff, 0.35);
    sfx('oc', at);
  } else if (k === 'cloak') {
    for (let i = 0; i < (lq ? 10 : 28); i++)
      spawnP(
        pos,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(4, 14)),
        rnd(0.4, 0.9),
        rnd(0.4, 0.8),
        0x9fd8ff,
        1.2,
      );
    flash(pos, s.r * 4, 0x9fd8ff, 0.3);
    sfx('cloak', at);
  } else if (k === 'siege') {
    flash(pos, s.r * 6, 0xff9a3d, 0.4);
    for (let i = 0; i < (lq ? 8 : 20); i++)
      spawnP(
        pos,
        _d.set(rnd(-1, 1), rnd(-0.3, 0.3), rnd(-1, 1)).normalize().multiplyScalar(rnd(20, 40)),
        0.5,
        rnd(0.4, 0.8),
        0xff9a3d,
        1.6,
      );
    sfx('siege', at);
  } else if (k === 'deploy') {
    flash(pos, s.r * 4, 0x6dffa0, 0.3);
    sfx('deploy', at);
  } else if (k === 'tether') {
    flash(pos, s.r * 3, 0xffd23d, 0.3);
    sfx('missile', at);
  } else if (k === 'phantom') {
    flash(pos, s.r * 5, 0x9fd8ff, 0.35);
    sfx('cloak', at);
  } else if (k === 'wall') {
    flash(pos, s.r * 4, 0x7fd8ff, 0.3);
    sfx('bulwark', at);
  } else if (k === 'shift') {
    flash(pos, s.r * 4, 0xc9a2ff, 0.35);
    for (let i = 0; i < (lq ? 6 : 16); i++)
      spawnP(
        pos,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(6, 16)),
        rnd(0.3, 0.6),
        rnd(0.3, 0.6),
        pick([0x9ff4ff, 0xffd27a, 0xff8a3d]),
        1.2,
      );
    sfx('oc', at);
  } else if (k === 'mines') {
    sfx('deploy', at);
  } else if (k === 'emp') {
    flash(pos, s.r * 7, 0x8fb8ff, 0.45);
    sfx('siege', at);
  } else if (k === 'ram') {
    flash(pos, s.r * 4, 0xffb060, 0.3);
    sfx('dash', at);
  } else if (k === 'recall') {
    flash(pos, s.r * 3, 0x6dffa0, 0.3);
    sfx('ready', at);
  } else if (k === 'scan') {
    flash(pos, s.r * 5, 0x7fe0d4, 0.4);
    sfx('lockw', at);
  } else if (k === 'vent') {
  } else if (k === 'bulwark') {
    flash(pos, s.r * 12, 0x5fb4ff, 0.5);
    for (let i = 0; i < (lq ? 12 : 30); i++)
      spawnP(
        pos,
        _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(40, 70)),
        0.6,
        rnd(0.5, 0.9),
        0x5fb4ff,
        2.5,
      );
    sfx('bulwark', at);
  }
}
function shotFx(s, w, slot, o, v, aim) {
  if (w.beam) {
    const h = beamTrace(s, slot, o, aim),
      be = beamSet(s, slot, aim, h.t, h.s ? h.s.id : 0);
    beamFx(be, w);
    if (slot ? s.oh2 && s.heat2 >= 1 : s.oh && s.heat >= 1) sfx('oh');
    sfx('laser');
    return;
  }
  const pb = newProj(o, v, w, s.team, true, slot, slot ? s.lo.wep2 : s.lo.wep);
  if (w.rocket && S.targetable(s.lk)) pb.hm = s.lk;
  if (slot ? s.oh2 && s.heat2 >= 1 : s.oh && s.heat >= 1) sfx('oh');
  sfx(wsfx(w));
  flash(o, w.size * 5, w.col, 0.08);
}
function explode(s) {
  const all = s.mesh.userData.all;
  s.mesh.position.copy(s.pos);
  s.mesh.quaternion.copy(s.q);
  s.mesh.updateMatrixWorld();
  const qd = me.set.quality === 'low' ? 30 : me.set.quality === 'medium' ? 60 : 90;
  for (let i = 0; i < all.length; i += Math.max(1, Math.floor(all.length / qd))) {
    const v = all[i];
    _v.set(v[0] * VOX, v[1] * VOX, v[2] * VOX).applyMatrix4(s.mesh.matrixWorld);
    _d.subVectors(_v, s.pos).normalize().multiplyScalar(rnd(6, 32)).add(_t.copy(s.vel).multiplyScalar(0.5));
    spawnP(_v, _d, rnd(1.8, 3.4), VOX * 1.6, _col.setRGB(v[3], v[4], v[5]), 0.25);
  }
  for (let i = 0, n = me.set.quality === 'low' ? 14 : 40; i < n; i++)
    spawnP(
      s.pos,
      _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).normalize().multiplyScalar(rnd(10, 60)),
      rnd(0.3, 0.9),
      rnd(0.5, 1.4),
      pick([0xffd27a, 0xff8a3d, 0xfff4d6]),
      1.5,
    );
  flash(s.pos, s.r * 14, 0xffb060, 0.7);
  flash(s.pos, s.r * 6, 0xffffff, 0.25);
  sfx('boom', s.pos);
}
function addFeed(k, s) {
  const n = document.createElement('div');
  if (k && k !== s) n.append(nameSpan(k), ' destroyed ', nameSpan(s));
  else n.append(nameSpan(s), ' crashed');
  pushFeed(n);
}
function feedText(s, txt) {
  const n = document.createElement('div');
  n.append(nameSpan(s), txt);
  pushFeed(n);
}
function nameSpan(x) {
  const e = document.createElement('span');
  e.textContent = x.name;
  e.style.color = x.team === G.myTeam ? ALLYC : ENEMYC;
  if (x === P) e.style.fontWeight = '600';
  return e;
}
function pushFeed(n) {
  const f = $('#feed');
  f.prepend(n);
  while (f.children.length > 5) f.lastChild.remove();
  setTimeout(() => n.remove(), 7000);
}
// ---------- time trials (server keeps the clock; this shows it). G.race: {t0, next, n, split, splitT}
const fmtRace = t => {
  if (!(t >= 0)) return '--:--.---';
  const ms = Math.round(t * 1000);
  return `${Math.floor(ms / 60000)}:${String(Math.floor(ms / 1000) % 60).padStart(2, '0')}.${String(ms % 1000).padStart(3, '0')}`;
};
const RACE_RISK = {
  haven: 'Haven is safe: nobody can shoot you here.',
  drift: "Pirates don't stop for racers, but a crash here only sends you back to the Hub.",
  rim: 'Hunters and other pilots can still shoot you. Your cargo drops on death. Fitted modules are safe.',
};
function raceMsg(m) {
  const R = S.RACES[G.sector];
  if (!R || G.state !== 'match') return;
  const now = performance.now(),
    lag = (N.ping || 0) / 2;
  if (m.k === 'go') {
    G.race = { t0: now - lag, next: m.next, n: m.n, split: null, splitT: 0 };
    sfx('step');
    centerMsg('Go!', `${R.name} · ${m.n - 1} gates, then back through the start ring`, 2.2);
  } else if (m.k === 'gate' && G.race) {
    G.race.next = m.next;
    G.race.t0 = now - lag - m.at * 1000;
    G.race.split = m.at;
    G.race.splitT = now;
    sfx('ui');
  } else if (m.k === 'end') {
    G.race = null;
    sfx('cap');
    const md =
      m.medal >= 0
        ? S.RACE_MEDALS[m.medal][0].toUpperCase() + S.RACE_MEDALS[m.medal].slice(1) + ' medal'
        : `No medal (bronze is ${fmtRace(R.par[2])})`;
    centerMsg(
      fmtRace(m.time),
      `${R.name} · ${md}${m.pb ? ' · personal best' : ` · best ${fmtRace(m.best)}`}${m.cr ? ` · +${m.cr} cr` : ''}${m.rank ? ` · #${m.rank} on the board` : ''}`,
      6,
    );
  } else if (m.k === 'off') {
    G.race = null;
    sfx('lost');
    centerMsg('', m.why, 3.5);
  }
}
function raceHud(mark) {
  const tr = G.track,
    R = S.RACES[G.sector],
    rc = G.race,
    now = performance.now(),
    nx = rc ? rc.next : 0;
  for (let i = 0; i < tr.length; i++) {
    const m = G.rings[i];
    if (!m) continue;
    const on = i === nx;
    m.material.color.set(i === 0 ? '#ffd25a' : on ? '#5ff7e6' : '#3a5c6a');
    m.material.opacity = on ? 0.95 : i === 0 ? 0.7 : 0.4;
    m.scale.setScalar(on ? 1 + 0.05 * Math.sin(now / 140) : 1);
  }
  ctx.save();
  ctx.textAlign = 'center';
  if (rc) {
    const g = tr[nx];
    _v.set(...g.c);
    mark(
      _v,
      nx === 0 ? '#ffd25a' : '#5ff7e6',
      `${nx === 0 ? 'Finish' : `Gate ${nx}/${tr.length - 1}`} · ${Math.round(P.vpos.distanceTo(_v))} m`,
      true,
    );
    ctx.font = '600 28px "Chakra Petch",sans-serif';
    ctx.fillStyle = '#fff';
    ctx.fillText(fmtRace((now - rc.t0) / 1000), W / 2, 150);
    ctx.font = '12px "Chakra Petch",sans-serif';
    ctx.fillStyle = 'rgba(255,255,255,.72)';
    const pb = G.rboard && G.rboard.pb;
    ctx.fillText(`${R.name} · ${pb != null ? `best ${fmtRace(pb)} · ` : ''}gold ${fmtRace(R.par[0])}`, W / 2, 170);
    if (rc.split != null && now - rc.splitT < 1800) {
      ctx.fillStyle = '#5ff7e6';
      ctx.fillText(`Split ${fmtRace(rc.split)}`, W / 2, 188);
    }
  } else {
    const g = tr[0];
    _v.set(...g.c);
    const d = P.vpos.distanceTo(_v);
    mark(_v, '#ffd25a', `Time trial · ${R.name} · ${Math.round(d)} m`, true);
    // the course card near the start ring: medal times, your best, the board and what can still kill you
    if (d < 180 && G.rboard && !G.fish && (firstOuting().done || G.race)) {
      const b = G.rboard,
        x = 24,
        w = 360,
        rows = [
          `Fly through the gold ring to start. ${tr.length - 1} gates, then back through it.`,
          R.tag || '',
          RACE_RISK[G.sector],
          `Gold ${fmtRace(R.par[0])} · Silver ${fmtRace(R.par[1])} · Bronze ${fmtRace(R.par[2])}`,
          b.pb != null
            ? `Your best ${fmtRace(b.pb)}${b.medal >= 0 ? ` · ${S.RACE_MEDALS[b.medal]}` : ''}`
            : 'No time set yet',
        ],
        top = b.top.length
          ? b.top.map((e, i) => `${i + 1}. ${e[0]} · ${(HULLS[e[1]] || { name: e[1] }).name} · ${fmtRace(e[2])}`)
          : ['No times on the board yet.'],
        y0 = H * 0.3,
        h = 40 + rows.length * 17 + 12 + top.length * 16;
      ctx.textAlign = 'left';
      ctx.fillStyle = 'rgba(6,12,18,.78)';
      ctx.fillRect(x, y0, w, h);
      ctx.strokeStyle = '#ffd25a';
      ctx.lineWidth = 1;
      ctx.strokeRect(x, y0, w, h);
      ctx.font = '600 14px "Chakra Petch",sans-serif';
      ctx.fillStyle = '#ffd25a';
      ctx.fillText(`${R.name.toUpperCase()} · TIME TRIAL`, x + 12, y0 + 22);
      ctx.font = '11px "Chakra Petch",sans-serif';
      rows.forEach((t, i) => {
        ctx.fillStyle = i === 2 && G.sector !== 'haven' ? '#ff8a7a' : i === 1 ? '#ffd25a' : 'rgba(255,255,255,.85)';
        ctx.fillText(t, x + 12, y0 + 44 + i * 17, w - 24);
      });
      top.forEach((t, i) => {
        ctx.fillStyle = i === 0 ? '#ffd25a' : 'rgba(255,255,255,.7)';
        ctx.fillText(t, x + 12, y0 + 52 + rows.length * 17 + i * 16, w - 24);
      });
    }
  }
  ctx.restore();
}
let cmT = 0;
function centerMsg(big, small, dur) {
  const c = el.center;
  c._d = null;
  c.textContent = big;
  if (small) {
    const e = document.createElement('small');
    e.textContent = small;
    c.append(e);
  }
  cmT = dur;
}
function bigNote(msg) {
  if (G.state !== 'match' || !/(?:cargo(?: hold)?|hold) full|needs Mining level \d+/i.test(msg || '')) return false;
  $('#bignote').textContent = msg;
  G.noteUntil = performance.now() + 2500;
  return true;
}

// ---------- per-frame simulation (own ship local, everyone else interpolated)
const ZERO = { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false, fire: false, fire2: false };
function interp(s, rt) {
  const b = s.buf;
  if (!b.length) return;
  const L = b[b.length - 1];
  if (rt >= L.ts) {
    const dt = Math.min(0.25, (rt - L.ts) / 1000);
    s.vel.set(...L.v);
    s.pos.set(...L.p).addScaledVector(s.vel, dt);
    s.q.set(...L.q);
    return;
  }
  let i = b.length - 1;
  while (i > 0 && b[i - 1].ts > rt) i--;
  if (i === 0) {
    s.pos.set(...b[0].p);
    s.q.set(...b[0].q);
    s.vel.set(...b[0].v);
    return;
  }
  const a = b[i - 1],
    c = b[i],
    k = clamp((rt - a.ts) / Math.max(1, c.ts - a.ts), 0, 1);
  s.pos.set(lerp(a.p[0], c.p[0], k), lerp(a.p[1], c.p[1], k), lerp(a.p[2], c.p[2], k));
  _qa.set(...a.q);
  _qb.set(...c.q);
  s.q.copy(_qa).slerp(_qb, k);
  s.vel.set(lerp(a.v[0], c.v[0], k), lerp(a.v[1], c.v[1], k), lerp(a.v[2], c.v[2], k));
}
function update(dt) {
  G.t += dt;
  syncLocalHubRocks();
  livingFrame(dt);
  obFrame(dt);
  if (G.cd > COUNTDOWN) {
    const e = $('#lotm');
    if (e) e.textContent = `Launching in ${Math.ceil(G.cd - COUNTDOWN)} s`;
  } else if (G.cd > 0) centerMsg(String(Math.ceil(G.cd)), 'Launching', 0.2);
  const rt = srvNow() - 130;
  for (const s of G.ships) {
    if (s === P) continue;
    if (s.alive) interp(s, rt);
  }
  if (P.alive) {
    let c = N.lastC || ZERO;
    // fixed 60 Hz steps: each step becomes an input command, applied here at once (prediction) and sent to the server
    if (G.cd <= 0) {
      N.acc = Math.min(N.acc + dt, 0.25);
      while (N.acc >= STEP) {
        N.acc -= STEP;
        c = G.freecam ? { ...ZERO, brake: true } : G.released ? ZERO : playerCtl(P, STEP);
        if (G.freecam) P.thr = 0;
        const q3 = x => Math.round(x * 1000) / 1000;
        if (G.hack) P.thr = 0; // hacking holds the ship still
        const cmd = [++N.seq, q3(c.yaw), q3(c.pitch), q3(c.roll), q3(c.strafe), q3(c.lift), q3(P.thr), !!c.boost],
          fb =
            (c.fire ? 1 : 0) |
            (c.fire2 ? 2 : 0) |
            (c.sk || 0) |
            (G.sector && G.tool && (c.fire || c.fire2) ? 32 : 0) |
            (c.brake ? 64 : 0) |
            (G.engineOff ? 128 : 0) |
            (G.gearDown ? 256 : 0) |
            (c.throttleStop ? S.THROTTLE_STOP_FLAG : 0);
        if (fb) {
          const q4 = x => Math.round(x * 1e4) / 1e4,
            a = c.aim || fwdOf(P, _f),
            b = c.aim2 || a;
          cmd.push(fb, Math.round(rt), q4(a.x), q4(a.y), q4(a.z), q4(b.x), q4(b.y), q4(b.z));
        }
        N.pend.push(cmd);
        N.out.push(cmd);
        P.vprev.copy(P.pos);
        P.vqprev.copy(P.q);
        applyCmd(P, cmd, false);
        cmd.h = P.heat;
      }
      N.lastC = c;
      N.inT -= dt;
      if (N.inT <= 0 && N.out.length) {
        N.inT = 1 / 30;
        send({ t: 'in', sp: P.spawnN, c: N.out, tg: P.tgt ? P.tgt.id : 0 });
        N.out = [];
      }
    } else {
      c = ZERO;
      P.vprev.copy(P.pos);
      P.vqprev.copy(P.q);
    }
    const al = G.cd <= 0 ? N.acc / STEP : 1;
    P.vpos.lerpVectors(P.vprev, P.pos, al).add(P.corr);
    P.vq.copy(P.vqprev).slerp(P.q, al);
    P.corr.multiplyScalar(Math.exp(-dt * 10));

    P.prot -= dt;
    P.free -= dt;
    const wasLk = P.lk;
    S.lockStep(P, dt);
    if (P.lk && P.lk !== wasLk) sfx('locked');
  }
  // Haven: rebuild mined asteroids, find what the nose points at, draw the mining beam while fire is held
  if (G.sector && G.field) {
    rockTick();
    fishLines(dt);
    peachFieldTick();
    for (const w of G.wrecks.values()) {
      w.m.rotation.x += dt * 0.6;
      w.m.rotation.y += dt * 0.9;
    }
    if (P && P.alive) {
      const dir = G.aimDir || fwdOf(P, _f);
      const rg = myRig();
      G.mineHit = G.tool ? S.rayVoxel(G.field, G.mined, P.pos, dir, rg ? rg.range : S.MINE_RANGE) : null;
      if (!G.released && G.tool && !rg && (act('fire1') || act('fire2'))) {
        fwdOf(P, _f);
        const st = _o3.copy(P.vpos).addScaledVector(_f, 4),
          range = G.mineHit ? Math.max(5, G.mineHit.t) : S.MINE_RANGE + 4,
          en = _e3.copy(P.vpos).addScaledVector(dir, range);
        beam.position.addVectors(st, en).multiplyScalar(0.5);
        beam.scale.set(1, st.distanceTo(en), 1);
        beam.quaternion.setFromUnitVectors(UPV, _t.subVectors(en, st).normalize());
        beam.material.opacity = 0.5 + Math.random() * 0.4;
        beam.visible = true;
        if (G.mineHit && Math.random() < dt * 30)
          spawnP(
            en,
            _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).multiplyScalar(6),
            0.3,
            rnd(0.3, 0.6),
            G.mineHit.ore ? 0x5ff7e6 : 0xffd9a0,
            2,
          );
      } else beam.visible = false;
    } else beam.visible = false;
  } else G.deathT += dt;
  for (const s of G.ships) {
    if (!s.alive) continue;
    const f = s.hp / s.st.hp,
      stage = f < 0.25 ? 3 : f < 0.5 ? 2 : f < 0.75 ? 1 : 0;
    if (stage !== (s.stage || 0)) remesh(s, stage);
    if (s === P) {
      s.mesh.position.copy(P.vpos);
      s.mesh.quaternion.copy(P.vq);
    } else {
      s.mesh.position.copy(s.pos);
      s.mesh.quaternion.copy(s.q);
    }
    const prot = s === P ? P.prot > 0 || P.srvProt : s.prot > 0;
    s.mesh.visible = !s.hid;
    if (s === P && cockpitOn()) s.mesh.visible = false;
    s.protLeft = Math.max(0, (s.protLeft || 0) - dt);
    s.shimmer.visible = prot && s.mesh.visible && s.protLeft > 0;
    s.shimmer.position.copy(s.mesh.position);
    s.shimmer.scale.setScalar(s.r * (4 + 0.25 * Math.sin(G.t * 9)));
    s.shimmer.material.opacity =
      clamp(s.protLeft / Math.max(0.01, s.protSpan), 0, 1) * (0.3 + 0.12 * Math.sin(G.t * 13));
    {
      const ck = s.ckT > 0 || !!(G.ghIds && G.ghIds.has(s.id)),
        want = ck ? MAT_CLOAK : s.mesh.userData.visualMaterial || MAT_BODY;
      const ch = s.mesh.children;
      if (s.mesh.userData.mountParts) s.mesh.userData.mountParts.visible = !ck;
      if (ch[0].material !== want) {
        ch[0].material = want;
        ch[1].material = ck ? MAT_CLOAK : MAT_GLOW;
        s.mesh.userData.eng.visible = !ck;
      }
    }
    if (s.sgT > 0 && Math.random() < dt * 10) {
      _v.set(rnd(-1, 1), rnd(-0.4, 0.4), rnd(-1, 1))
        .normalize()
        .multiplyScalar(s.r * 1.2)
        .add(s === P ? P.vpos : s.pos);
      spawnP(_v, _d.set(rnd(-3, 3), rnd(-3, 3), rnd(-3, 3)), 0.4, 0.4, 0xff9a3d, 1);
    }
    if (s.stage >= 2 && Math.random() < dt * (s.stage === 3 ? 28 : 12) * (me.set.quality === 'low' ? 0.4 : 1)) {
      _v.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1))
        .multiplyScalar(s.r * 0.5)
        .add(s.pos);
      spawnP(
        _v,
        _d
          .copy(s.vel)
          .multiplyScalar(0.2)
          .add(_t.set(rnd(-2, 2), rnd(1, 4), rnd(-2, 2))),
        rnd(0.8, 1.5),
        rnd(0.5, 0.9),
        s.stage === 3 && Math.random() < 0.4 ? 0xff8a3d : 0x55595f,
        0.8,
      );
    }
    if ((s.repT > 0 || s.bwT > 0) && Math.random() < dt * (me.set.quality === 'low' ? 6 : 16)) {
      _v.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1))
        .normalize()
        .multiplyScalar(s.r * 1.3)
        .add(s === P ? P.vpos : s.pos);
      spawnP(_v, _d.copy(s.vel).multiplyScalar(0.95), 0.5, 0.35, s.bwT > 0 ? 0x5fb4ff : 0x6dffa0, 1);
    }
    const gear = s.mesh.userData.gear;
    if (gear) {
      gear.scale.y = lerp(gear.scale.y, s.gearDown ? 1 : 0.001, 1 - Math.exp(-dt * 5));
      gear.visible = gear.scale.y > 0.01;
    }
    const e = s.mesh.userData.eng,
      tr = s.trail;
    tr.time.value += dt * (s.boosting ? 2 : 1);
    e.visible = !s.engineOff && !(s.ckT > 0) && !(G.ghIds && G.ghIds.has(s.id));
    e.scale.setScalar(
      (me.set.quality === 'low' ? 0.7 : 1) *
        s.def.r *
        (0.5 + Math.max(0, s.thr) * 0.5 + (s.boosting ? 0.9 : 0)) *
        (1 + 0.1 * Math.sin(tr.time.value * 22)),
    );
    updateAchievementPlume(s, e);
    e.material.color.copy(s.boosting ? s.mesh.userData.ecBoost : s.mesh.userData.ecIdle);
    tr.l.visible = !s.engineOff && me.set.quality !== 'low' && !s.hid && !(s.ckT > 0);
    tr.t -= dt;
    _v.set(0, 0, s.r)
      .applyQuaternion(s === P ? P.vq : s.q)
      .add(s === P ? P.vpos : s.pos);
    if (tr.t <= 0) {
      tr.t = 0.03;
      tr.pos.copyWithin(3, 0, (tr.n - 1) * 3);
    }
    tr.pos.set([_v.x, _v.y, _v.z], 0);
    tr.l.geometry.attributes.position.needsUpdate = true;
  }
  G.missile = false;
  for (let i = projs.length - 1; i >= 0; i--) {
    const b = projs[i];
    if (b.hm) {
      b.hA += dt;
      if (!S.targetable(b.hm) || b.hm.flareT > 0) b.hm = null;
      else {
        if (b.hA > S.HOME_DELAY && !S.homeStep(b, b.hm === P ? P.vpos : b.hm.pos, dt)) b.hm = null;
        else if (b.hm === P && !b.mine && b.p.distanceTo(P.pos) < 450) G.missile = true;
      }
    }
    b.q.copy(b.p);
    S.gravityKick(b.p, b.v, dt, { sector: G.sector, rocks, mined: G.mined });
    b.p.addScaledVector(b.v, dt);
    b.life -= dt;
    let hit = null;
    if (b.rocket) {
      b.sm -= dt;
      if (b.sm <= 0) {
        b.sm = 0.025;
        spawnP(b.p, _d.set(rnd(-2, 2), rnd(-2, 2), rnd(-2, 2)), 0.7, 0.45, 0x8f949c, 1);
      }
    }
    for (const s of G.ships) {
      if (!s.alive || s.team === b.team || s.hid) continue;
      if (S.segDist(b.q, b.p, s.pos) < s.r + (b.prox || 0)) {
        hit = s;
        break;
      }
    }
    const world = !hit && S.hitsWorld(b.p, rocks, G.mined, b.q);
    if (hit || world) {
      if (hit && hit.sh > 0) visualImpact(hit, b.p);
      for (let k = 0; k < 4; k++)
        spawnP(b.p, _d.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).multiplyScalar(18), 0.35, 0.3, b.col, 2);
      if (b.mine) {
        if (hit && hit !== P) {
          G.hitT = 0.15;
          G.hitWeak = hit.sh > 0 && S.through(b.wep, hit.lo.shd) < 0.5;
          sfx(G.hitWeak ? 'weak' : 'hit');
        }
        if (b.splash) flash(b.p, b.splash * 1.6, b.col.getHex(), 0.25);
      } else if (b.rocket) flash(b.p, 20, 0xffb060, 0.3);
    }
    if (hit || world || b.life <= 0) {
      projs[i] = projs[projs.length - 1];
      projs.pop();
      PFREE.push(b);
    }
  }
  G.bcMesh.forEach((b, i) => {
    b.ring.rotation.z += dt * 0.3;
    b.core.rotation.y += dt;
    b.core.rotation.x += dt * 0.6;
    const ct = G.bc[i] && G.bc[i][2] === 2,
      w = ct ? 0.5 + 0.5 * Math.sin(G.t * 5) : 0;
    b.zone.material.opacity = 0.05 + w * 0.1;
    b.ring.material.opacity = 0.5 + w * 0.45;
    b.glow.scale.setScalar((b.glow.userData.s || (b.glow.userData.s = b.glow.scale.x)) * (1 + w * 0.25));
  });
  for (let i = G.dn.length - 1; i >= 0; i--) {
    G.dn[i].t += dt;
    if (G.dn[i].t > 1.2) G.dn.splice(i, 1);
  }
  tutUpdate();
  engineUpd();
}
function updFx(dt) {
  let n = 0;
  for (let i = pN - 1; i >= 0; i--) {
    const p = PP[i];
    p.life -= dt;
    if (p.life <= 0) {
      pN--;
      PP[i] = PP[pN];
      PP[pN] = p;
      continue;
    }
    p.v.multiplyScalar(Math.exp(-p.drag * dt));
    p.p.addScaledVector(p.v, dt);
  }
  for (let i = 0; i < pN; i++) {
    const p = PP[i];
    const k = p.life / p.max,
      age = p.max - p.life;
    dummy.position.copy(p.p);
    dummy.rotation.set(age * p.ax, age * p.ay, 0);
    dummy.scale.setScalar(p.s * Math.min(1, k * 1.6));
    dummy.updateMatrix();
    parts.setMatrixAt(n, dummy.matrix);
    parts.setColorAt(n, p.c);
    n++;
  }
  parts.count = n;
  parts.instanceMatrix.needsUpdate = true;
  if (parts.instanceColor) parts.instanceColor.needsUpdate = true;
  n = 0;
  for (const b of projs) {
    if (n >= BMAX) break;
    dummy.position.copy(b.p);
    dummy.lookAt(_t.copy(b.p).add(b.v));
    dummy.scale.set(b.size, b.size, b.len);
    dummy.updateMatrix();
    bolts.setMatrixAt(n, dummy.matrix);
    bolts.setColorAt(n, b.col);
    n++;
  }
  n = beamDraw(dt, n);
  bolts.count = n;
  bolts.instanceMatrix.needsUpdate = true;
  if (bolts.instanceColor) bolts.instanceColor.needsUpdate = true;
  for (const f of FL) {
    if (f.life <= 0) continue;
    f.life -= dt;
    if (f.life <= 0) {
      f.s.visible = false;
      continue;
    }
    const k = f.life / f.max;
    f.s.material.opacity = k;
    f.s.scale.setScalar(f.size * (1.3 - k * 0.3));
  }
}

// ---------- camera: chase cam, kill cam, then spectate teammates
const preview = new T.Group();
scene.add(preview);
const PREV = new T.Vector3(0, 380, 1250);
let prevShips = [],
  prevKey = '';
// a callsign floating over a party mate's ship in the lobby
function nameTag(text) {
  const c = document.createElement('canvas'),
    x = c.getContext('2d');
  c.width = 512;
  c.height = 96;
  x.font = '600 44px "Chakra Petch",sans-serif';
  x.textAlign = 'center';
  x.textBaseline = 'middle';
  x.fillStyle = 'rgba(6,10,16,.7)';
  const w = Math.min(500, x.measureText(text).width + 48);
  x.fillRect(256 - w / 2, 14, w, 68);
  x.fillStyle = '#3ee8d2';
  x.fillRect(256 - w / 2, 78, w, 4);
  x.fillStyle = '#e9eff1';
  x.fillText(text, 256, 49);
  const t = new T.CanvasTexture(c);
  const s = new T.Sprite(new T.SpriteMaterial({ map: t, depthTest: false, transparent: true }));
  s.scale.set(8, 1.5, 1);
  s.renderOrder = 5;
  return s;
}
// the lobby line-up: your ship in the middle, party mates beside it (each with its own paint and weapons)
function rebuildPreview() {
  const crew = [
    { lo: me.lo, livery: me.equippedLivery ?? N.acct?.equippedLivery, mount: me.mounts?.[me.lo.hull], name: '' },
  ];
  if (N.party)
    for (const m of N.party.members)
      if (m.pid !== N.pid && m.lo) crew.push({ lo: S.cleanLo(m.lo), livery: m.livery, name: m.name });
  const key = JSON.stringify(crew);
  if (key === prevKey && prevShips.length) return;
  prevKey = key;
  for (const m of prevShips) {
    preview.remove(m);
    m.userData.eng.material.dispose();
    if (m.userData.tag) {
      m.userData.tag.material.map.dispose();
      m.userData.tag.material.dispose();
    }
  }
  prevShips = [];
  const radius = c => HULLS[c.lo.hull].r * HULLS[c.lo.hull].size,
    gap = Math.max(...crew.map(radius)) * 2.9 + 4;
  // you stand in the middle of the row, mates fill in left and right; the row is centred on the preview spot
  const n = crew.length,
    row = [];
  {
    const left = [],
      right = [];
    for (let i = 1; i < n; i++) (i % 2 ? left : right).push(i);
    row.push(...left.reverse(), 0, ...right);
  }
  row.forEach((ci, k) => {
    const c = crew[ci],
      m = buildShip(c.lo, ALLYC, 0, c.livery),
      r = radius(c),
      x = (k - (n - 1) / 2) * gap,
      z = ci ? -3 : 0;
    if (c.mount) updateHullMounts({ mesh: m, lo: c.lo, mount: c.mount });
    m.userData.eng.scale.setScalar(HULLS[c.lo.hull].r * 1.1);
    m.position.set(x, 0, z);
    m.rotation.y = ci * 0.9;
    if (c.name) {
      const t = nameTag(c.name);
      t.position.set(x, r + 2, z);
      preview.add(t);
      m.userData.tag = t;
    }
    preview.add(m);
    prevShips.push(m);
  });
  preview.position.copy(PREV);
  G.prevSpan = (n - 1) * gap + Math.max(...crew.map(radius)) * 3;
}
// ---------- cockpit view (v23): first-person camera inside your own ship; V (or right stick press) switches with the chase cam
// The canopy frame is built in camera space (the camera looks down -Z) and follows the camera each frame.
const COCK = new T.Group();
COCK.visible = false;
scene.add(COCK);
buildLivingCockpit(COCK);
const flightScreen = cockpitScreens.find(screen => screen.id === 'flight');
const hudMusic = $('#hud-music');
const repairCameraOn = () => !!(dockMechanic?.bot.visible && dockedAtHub() && !G.freecam);
const cockpitOn = () =>
  !!(!G.freecam && G.state === 'match' && P?.alive && (XR.on || me.set.cockpit) && !repairCameraOn());
function togglePov() {
  if (G.state !== 'match' || !P) return;
  if (typeof XR !== 'undefined' && XR.on) {
    centerMsg('', 'VR follows the mechanic while docked and uses the cockpit in flight.', 1.6);
    return;
  }
  me.set.cockpit = !me.set.cockpit;
  saveMe();
  G.camQ = P.vq.clone();
  sfx('step');
  centerMsg('', me.set.cockpit ? 'Cockpit view · V switches back' : 'Chase view · V for cockpit', 1.6);
}
function chase(s, q, dt) {
  q.slerp(s.q, 1 - Math.exp(-dt * 6));
  _v.set(0, s.r + 1.7, s.r * 3.1 + 7.5)
    .applyQuaternion(q)
    .add(s.pos);
  cam.position.lerp(_v, 1 - Math.exp(-dt * 8));
  cam.quaternion.copy(q);
}
function specTarget() {
  if (G.killer && G.killer.alive && G.deathT < 4.5) return G.killer;
  const mates = G.ships.filter(s => s !== P && s.alive && s.team === G.myTeam);
  return mates.length ? mates[G.specI % mates.length] : null;
}
function camUpdate(dt) {
  COCK.visible = false;
  if (G.freecam && freecamUpdate(dt)) return;
  if (G.state === 'menu' || !P) {
    const h = HULLS[me.lo.hull],
      r = h.r * h.size,
      D = r * 4.2 + 7,
      tv = Math.tan((cam.fov * Math.PI) / 360),
      narrow = W <= 760;
    const free = narrow ? 0.9 : Math.max(0.35, (W - 500) / W) * 0.72,
      D2 = Math.max(D, (G.prevSpan || 0) / (free * 2 * tv * cam.aspect));
    preview.visible = true;
    for (const m of prevShips) {
      m.rotation.y += dt * 0.35;
      m.rotation.x = Math.sin(G.t * 0.4) * 0.06;
    }
    G.t += dt;
    cam.position.set(PREV.x, PREV.y + D2 * 0.28, PREV.z + D2);
    cam.lookAt(
      PREV.x - (narrow ? 0 : D2 * 0.4 * tv * cam.aspect),
      PREV.y + D2 * 0.2 + (narrow ? -D2 * 0.45 * tv : 0),
      PREV.z,
    );
    return;
  }
  const sp = $('#spec');
  if (P.alive) {
    if (repairCameraOn()) {
      G.camQ.copy(P.vq);
      dockMechanic.frameCamera();
    } else if (cockpitOn()) {
      G.camQ.copy(P.vq);
      _v.set(0, P.r * 0.22, -P.r * 0.15)
        .applyQuaternion(P.vq)
        .add(P.vpos);
      cam.position.copy(_v);
      cam.quaternion.copy(P.vq);
      COCK.position.copy(_v);
      COCK.quaternion.copy(P.vq);
      COCK.visible = true;
      cockpitLayout();
    } else {
      const k = 1 - Math.exp(-dt * 9);
      G.camQ.slerp(P.vq, k);
      _v.set(0, P.r * 1.0 + 1.7, P.r * 3.1 + 7.5)
        .applyQuaternion(G.camQ)
        .add(P.vpos);
      cam.position.copy(_v);
      cam.quaternion.copy(G.camQ);
    }
    const f = me.set.fov + (P.boosting ? 10 : 0);
    if (Math.abs(cam.fov - f) > 0.1) {
      cam.fov = lerp(cam.fov, f, 1 - Math.exp(-dt * 4));
      cam.updateProjectionMatrix();
    }
  } else if (G.deathT < 1.2 || !specTarget()) {
    const a = G.t * 0.3;
    cam.position.set(G.deathPos.x + Math.cos(a) * 45, G.deathPos.y + 16, G.deathPos.z + Math.sin(a) * 45);
    cam.lookAt(G.deathPos);
    if (G.killer && G.deathT < 4.5)
      sp.textContent = `Killed by ${G.killer.name} · ${HULLS[G.killer.lo.hull].name} · ${S.wepOf(G.killer.lo, G.killSlot).name}`;
    else sp.textContent = '';
  } else {
    const t = specTarget();
    chase(t, G.specQ, dt);
    sp.textContent =
      t === G.killer
        ? `Killed by ${t.name} · ${HULLS[t.lo.hull].name} · ${S.wepOf(t.lo, G.killSlot).name}`
        : `Spectating ${t.name} · click to switch`;
  }
  if (G.shake > 0) {
    const sk = COCK.visible ? 0.2 : 0.6;
    cam.position.x += rnd(-1, 1) * G.shake * sk;
    cam.position.y += rnd(-1, 1) * G.shake * sk;
    G.shake = Math.max(0, G.shake - dt * 2.5);
  }
}

// ---------- HUD
const SP = { x: 0, y: 0 };
function toScreen(p) {
  _s.copy(p).project(cam);
  SP.x = (_s.x * 0.5 + 0.5) * W;
  SP.y = (-_s.y * 0.5 + 0.5) * H;
  return SP;
}
function bracket(x, y, s, col, thick) {
  ctx.strokeStyle = col;
  ctx.lineWidth = thick ? 2.4 : 1.4;
  const k = s * 0.38;
  ctx.beginPath();
  for (const [sx, sy] of [
    [-1, -1],
    [1, -1],
    [1, 1],
    [-1, 1],
  ]) {
    ctx.moveTo(x + sx * s, y + sy * (s - k));
    ctx.lineTo(x + sx * s, y + sy * s);
    ctx.lineTo(x + sx * (s - k), y + sy * s);
  }
  ctx.stroke();
}
// HUD labels drawn this frame; a new label moves down until it no longer overlaps one already drawn.
const HUDL = [];
function labelSlot(x, y, w) {
  for (let i = 0; i < 8; i++) {
    if (!HUDL.some(r => Math.abs(r.x - x) < (r.w + w) / 2 + 6 && Math.abs(r.y - y) < 17)) break;
    y += 18;
  }
  HUDL.push({ x, y, w });
  return y;
}
function edgeArrow(c, col, alpha, label) {
  const dx = c.x,
    dy = -c.y,
    ang = Math.abs(dx) + Math.abs(dy) < 0.001 ? Math.PI : Math.atan2(dy, dx),
    ux = Math.cos(ang),
    uy = Math.sin(ang),
    rx = Math.max(1, W / 2 - 28),
    ry = Math.max(1, H / 2 - 28),
    r = Math.min(rx / Math.max(0.0001, Math.abs(ux)), ry / Math.max(0.0001, Math.abs(uy))),
    x = W / 2 + ux * r,
    y = H / 2 + uy * r;
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(ang);
  ctx.fillStyle = col;
  ctx.globalAlpha = clamp(alpha, 0, 1);
  ctx.beginPath();
  ctx.moveTo(10, 0);
  ctx.lineTo(-6, -7);
  ctx.lineTo(-6, 7);
  ctx.fill();
  ctx.restore();
  if (label) {
    ctx.save();
    ctx.font = 'bold 12px "Chakra Petch",sans-serif';
    const w = Math.min(ctx.measureText(label).width, W - 64),
      tx = clamp(x - ux * 22, w / 2 + 12, W - w / 2 - 12),
      ty = labelSlot(tx, clamp(y - uy * 24, 18, H - 12), w);
    ctx.fillStyle = 'rgba(6,9,15,.85)';
    ctx.fillRect(tx - w / 2 - 4, ty - 13, w + 8, 18);
    ctx.fillStyle = col;
    ctx.textAlign = 'center';
    ctx.fillText(label, tx, ty, W - 64);
    ctx.restore();
  }
  ctx.globalAlpha = 1;
}
function navOn(pos, col, label) {
  _c.copy(pos).applyMatrix4(cam.matrixWorldInverse);
  toScreen(pos);
  if (_c.z < -1 && SP.x > 28 && SP.x < W - 28 && SP.y > 40 && SP.y < H - 28) return true;
  edgeArrow(_c, col, 1, label);
  return false;
}
// The first outing follows a clear outer approach instead of pointing through the spindle.
function havenGuidance() {
  if (!P || !P.alive || G.sector !== 'hub' || firstOuting().destination !== 'haven') return null;
  if (G.havenRouteSide === null) G.havenRouteSide = P.pos.x < 0 ? -1 : 1;
  const side = G.havenRouteSide || 1,
    points = [[side * 850, 180, 650], [side * 850, 180, -900], S.SECTORS.hub.gates.find(g => g.to === 'haven').p];
  if (P.pos.z < -900) G.havenRouteStep = 2;
  else if (G.havenRouteStep === 0 && P.pos.z < 450 && Math.abs(P.pos.x) > 650) G.havenRouteStep = 1;
  let i = G.havenRouteStep || 0;
  while (i < 2 && P.pos.distanceTo(new T.Vector3(...points[i])) < 140) i++;
  G.havenRouteStep = i;
  const p = new T.Vector3(...points[i]);
  return {
    p,
    step: i + 1,
    distance: Math.round(P.pos.distanceTo(p)),
    label: [
      'Clear the station ' + (side > 0 ? 'right' : 'left'),
      'Follow the outer approach',
      'Fly through the Haven gate',
    ][i],
  };
}
// radar: ship-relative disc seen from above and behind; stems show height above or below you
function radar() {
  // Compact status and controls occupy the bottom of the chase HUD, with full-width rows in safe sectors.
  const R0 = Math.min(78, W * 0.09);
  let chaseY = H - R0 * 0.62 - 22;
  if (W < 740) {
    const stackedControls = W <= 600 && G.sector && !S.SECTORS[G.sector].pve;
    chaseY = H - R0 * 0.62 - Math.min(stackedControls ? 340 : 180, H * 0.55);
    // On short screens the space between the aiming reticle and controls cannot fit both the disc and caption.
    if (chaseY - R0 * 0.6 - 28 < H / 2 + 8) chaseY = Math.min(chaseY, H / 2 - R0 * 0.6 - 12);
  }
  const cx = W / 2,
    cy = cockpitOn() ? H * 0.62 : chaseY,
    range = 800,
    ref = P.alive ? P : null;
  if (!hudMusic.hidden) {
    let x = cx,
      y = cy - R0 * 0.6 - 5;
    if (COCK.visible) {
      // Follow the lower edge of Flight Systems as the cockpit fits the viewport and FOV.
      flightScreen.mesh.localToWorld(_v.set(0, -flightScreen.h / 2, 0));
      toScreen(_v);
      x = SP.x;
      y = SP.y + 5;
    }
    hudMusic.style.left = Math.round(x) + 'px';
    hudMusic.style.setProperty('--music-anchor-y', Math.round(y) + 'px');
  }
  ctx.save();
  ctx.fillStyle = 'rgba(6,9,15,.55)';
  ctx.strokeStyle = 'rgba(255,255,255,.22)';
  ctx.lineWidth = 1;
  ctx.beginPath();
  ctx.ellipse(cx, cy, R0, R0 * 0.6, 0, 0, Math.PI * 2);
  ctx.fill();
  ctx.stroke();
  ctx.beginPath();
  ctx.ellipse(cx, cy, R0 * 0.5, R0 * 0.3, 0, 0, Math.PI * 2);
  ctx.moveTo(cx - R0, cy);
  ctx.lineTo(cx + R0, cy);
  ctx.moveTo(cx, cy - R0 * 0.6);
  ctx.lineTo(cx, cy + R0 * 0.6);
  ctx.stroke();
  const qi = _qi.copy(ref ? ref.q : cam.quaternion).invert(),
    org = ref ? ref.pos : cam.position;
  const plot = (p, col, size, label) => {
    _v.subVectors(p, org).applyQuaternion(qi);
    let x = _v.x / range,
      z = _v.z / range,
      y = _v.y / range;
    const L = Math.hypot(x, z);
    if (L > 1) {
      x /= L;
      z /= L;
      y = clamp(y, -1, 1) * 0.4;
    }
    const bx = cx + x * R0,
      by = cy + z * R0 * 0.6,
      ty = by - y * R0 * 0.8;
    ctx.strokeStyle = col;
    ctx.globalAlpha = 0.7;
    ctx.beginPath();
    ctx.moveTo(bx, by);
    ctx.lineTo(bx, ty);
    ctx.stroke();
    ctx.globalAlpha = 1;
    ctx.fillStyle = col;
    if (label) {
      ctx.font = 'bold 11px Oxanium,sans-serif';
      ctx.fillText(label, bx, ty + 4);
    } else ctx.fillRect(bx - size / 2, ty - size / 2, size, size);
  };
  G.bc.forEach((b, i) => plot(_c.set(...BEACONS[i].p), bcLook(b), 0, BEACONS[i].n));
  for (const s of G.ships) {
    if (s === P || !s.alive || s.hid || (s.engineOff && s.team !== G.myTeam)) continue;
    plot(s.pos, s.team === G.myTeam ? ALLYC : ENEMYC, s === P.tgt ? 6 : 4);
  }
  if (G.tur) for (const u of G.tur.values()) plot(u.m.position, u.team === G.myTeam ? ALLYC : ENEMYC, 3);
  if (gardenGateMesh && G.sector === 'hub') plot(gardenMarker, '#98ff9b', 0, 'G');
  if (G.tutMark) plot(G.tut.mark, '#ffffff', 6);
  ctx.fillStyle = '#fff';
  ctx.beginPath();
  ctx.moveTo(cx, cy - 5);
  ctx.lineTo(cx + 4, cy + 3);
  ctx.lineTo(cx - 4, cy + 3);
  ctx.fill();
  ctx.restore();
}
// turret markers: a small square with its health and seconds left
function drawTurrets() {
  if (!G.tur) return;
  for (const u of G.tur.values()) {
    const p = u.m.position;
    _c.copy(p).applyMatrix4(cam.matrixWorldInverse);
    if (_c.z > -1) continue;
    toScreen(p);
    if (SP.x < 0 || SP.x > W || SP.y < 0 || SP.y > H) continue;
    const col = u.team === G.myTeam ? ALLYC : ENEMYC,
      d = p.distanceTo(cam.position),
      sz = clamp((3 * 700) / d, 6, 22);
    ctx.strokeStyle = col;
    ctx.lineWidth = 1.4;
    ctx.strokeRect(SP.x - sz / 2, SP.y - sz / 2, sz, sz);
    ctx.fillStyle = col;
    ctx.fillRect(SP.x - sz / 2, SP.y + sz / 2 + 3, sz * clamp(u.hp, 0, 1), 2);
    if (d < 700) {
      ctx.font = '10px "Chakra Petch",sans-serif';
      ctx.fillText(`TURRET ${Math.ceil(u.t)}s`, SP.x, SP.y - sz / 2 - 4);
      ctx.font = '12px "Chakra Petch",sans-serif';
    }
  }
}
function drawHUD() {
  ctx.setTransform(HDPR, 0, 0, HDPR, 0, 0);
  ctx.clearRect(0, 0, W, H);
  HUDL.length = 0;
  if (G.freecam || !P || G.state !== 'match' || (overlayOn() && !S.SECTORS[G.sector].pve)) return;
  cam.updateMatrixWorld();
  ctx.font = '12px "Chakra Petch",sans-serif';
  ctx.textAlign = 'center';
  drawTurrets();
  for (const s of G.ships) {
    if (
      s === P ||
      !s.alive ||
      s.hid ||
      (s.engineOff && s.team !== P.team) ||
      (G.mode === 'tut' && G.tut && G.tut.i < 2)
    )
      continue;
    const en = s.team !== P.team,
      col = en ? (s.scM ? '#ffd23d' : ENEMYC) : ALLYC;
    _c.copy(s.pos).applyMatrix4(cam.matrixWorldInverse);
    const behind = _c.z > -1;
    toScreen(s.pos);
    const on = !behind && SP.x > 16 && SP.x < W - 16 && SP.y > 16 && SP.y < H - 16,
      dist = s.pos.distanceTo(cam.position);
    const lkr = G.lockSet.has(s.id);
    if (on) {
      const sz = clamp((s.r * 700) / dist, 9, 44);
      bracket(SP.x, SP.y, sz, col, s === P.tgt);
      if (s.carryV > 0 && (s === P.tgt || s.carryV >= 150)) {
        ctx.fillStyle = '#ffd27a';
        ctx.font = '11px "Chakra Petch",sans-serif';
        ctx.fillText(`carrying ${s.carryV} cr`, SP.x, SP.y + sz + 28);
        ctx.font = '12px "Chakra Petch",sans-serif';
      }
      if (lkr) {
        ctx.strokeStyle = LOCKC;
        ctx.lineWidth = 2;
        ctx.globalAlpha = 0.55 + 0.45 * Math.sin(G.t * 14);
        ctx.beginPath();
        ctx.arc(SP.x, SP.y, sz * 1.5 + 4, 0, Math.PI * 2);
        ctx.stroke();
        ctx.globalAlpha = 1;
      }
      if (s === P.tgt && P.lkTo === s) {
        const k = P.lk === s ? 1 : clamp(P.lkT / S.LOCK_T, 0, 1),
          rr = lerp(sz * 2.4 + 16, sz * 1.15 + 6, k);
        ctx.strokeStyle = P.lk === s ? LOCKC : 'rgba(255,255,255,.75)';
        ctx.lineWidth = P.lk === s ? 2.2 : 1.4;
        ctx.beginPath();
        ctx.moveTo(SP.x, SP.y - rr);
        ctx.lineTo(SP.x + rr, SP.y);
        ctx.lineTo(SP.x, SP.y + rr);
        ctx.lineTo(SP.x - rr, SP.y);
        ctx.closePath();
        ctx.stroke();
        if (P.lk === s) {
          ctx.fillStyle = LOCKC;
          ctx.font = 'bold 12px Oxanium,sans-serif';
          ctx.fillText('LOCKED', SP.x, SP.y - rr - 6);
          ctx.font = '12px "Chakra Petch",sans-serif';
        }
      }
      if (en) {
        const w = Math.max(34, sz * 2);
        ctx.fillStyle = 'rgba(0,0,0,.55)';
        ctx.fillRect(SP.x - w / 2, SP.y - sz - 12, w, 6);
        ctx.fillStyle = '#5fb4ff';
        ctx.fillRect(SP.x - w / 2, SP.y - sz - 12, w * clamp(s.sh / s.st.sh, 0, 1), 2.5);
        ctx.fillStyle = col;
        ctx.fillRect(SP.x - w / 2, SP.y - sz - 8.5, w * clamp(s.hp / s.st.hp, 0, 1), 2.5);
        if (s === P.tgt) {
          ctx.fillStyle = col;
          ctx.fillText(
            `${s.name}${s.human ? ' ◆' : ''}  ${Math.round(dist)}m${en && s.lo && S.SHIELDS[s.lo.shd] && ((P.lo.hull === 'prism' && P.lk === s) || s.scM) ? ' · ' + S.SHIELDS[s.lo.shd].name.replace(' Shield', '') : ''}`,
            SP.x,
            SP.y + sz + 14,
          );
        }
      } else if (s.human && dist < 450) {
        ctx.fillStyle = col;
        ctx.globalAlpha = 0.8;
        ctx.fillText(s.name + (s.human ? ' ◆' : ''), SP.x, SP.y + sz + 13);
        ctx.globalAlpha = 1;
      }
    } else if (en) edgeArrow(_c, lkr ? LOCKC : col, lkr ? 1.25 : s === P.tgt ? 1 : 0.75);
  }
  G.bc.forEach((b, i) => {
    const p = _v.set(...BEACONS[i].p),
      col = bcLook(b);
    if (!navOn(p, col, `Beacon ${BEACONS[i].n}`)) return;
    const pulse = b[2] === 2 ? 0.55 + 0.45 * Math.sin(G.t * 5) : 1;
    ctx.globalAlpha = pulse;
    ctx.font = 'bold 16px Oxanium,sans-serif';
    ctx.fillStyle = col;
    ctx.fillText(BEACONS[i].n, SP.x, SP.y - 30);
    ctx.font = '12px "Chakra Petch",sans-serif';
    ctx.fillText(`${Math.round(p.distanceTo(cam.position))}m`, SP.x, SP.y - 16);
    ctx.globalAlpha = 1;
  });
  if (G.tutMark && navOn(G.tut.mark, '#ffffff', 'Tutorial target')) {
    ctx.fillStyle = '#fff';
    ctx.fillText(`Tutorial · ${Math.round(G.tut.mark.distanceTo(cam.position))}m`, SP.x, SP.y - 30);
  }
  ctx.font = 'bold 15px Oxanium,sans-serif';
  for (const d of G.dn) {
    _c.copy(d.p).applyMatrix4(cam.matrixWorldInverse);
    if (_c.z > -1) continue;
    toScreen(d.p);
    ctx.globalAlpha = clamp(1.4 - d.t, 0, 1);
    ctx.fillStyle = d.col;
    ctx.fillText(String(Math.round(d.n)), SP.x, SP.y - d.t * 40);
    ctx.globalAlpha = 1;
  }
  ctx.font = '12px "Chakra Petch",sans-serif';
  radar();
  if (!P.alive) return;
  if (P.tgt && P.tgt.alive) {
    S.leadPt(P, P.tgt, S.pspd(P, 0), _l);
    _c.copy(_l).applyMatrix4(cam.matrixWorldInverse);
    if (_c.z < 0) {
      toScreen(_l);
      ctx.strokeStyle = ENEMYC;
      ctx.lineWidth = 1.6;
      ctx.beginPath();
      ctx.moveTo(SP.x, SP.y - 7);
      ctx.lineTo(SP.x + 7, SP.y);
      ctx.lineTo(SP.x, SP.y + 7);
      ctx.lineTo(SP.x - 7, SP.y);
      ctx.closePath();
      ctx.stroke();
    }
  }
  fwdOf(P, _f);
  toScreen(_v.copy(P.vpos).addScaledVector(_f, 400));
  const rx = SP.x,
    ry = SP.y;
  ctx.strokeStyle = 'rgba(255,255,255,.9)';
  ctx.lineWidth = 1.5;
  ctx.beginPath();
  ctx.arc(rx, ry, 15, 0, Math.PI * 2);
  ctx.stroke();
  ctx.beginPath();
  for (const [a, b] of [
    [1, 0],
    [-1, 0],
    [0, 1],
    [0, -1],
  ]) {
    ctx.moveTo(rx + a * 20, ry + b * 20);
    ctx.lineTo(rx + a * 27, ry + b * 27);
  }
  ctx.stroke();
  const arc = (h, oh, a0) => {
    h = clamp(h, 0, 1);
    ctx.save();
    ctx.globalAlpha = oh ? 0.3 + 0.7 * (0.5 + 0.5 * Math.sin(G.t * 18)) : 1;
    ctx.lineWidth = 4;
    ctx.strokeStyle = 'rgba(159,244,255,.18)';
    ctx.beginPath();
    ctx.arc(rx, ry, 34, a0, a0 + Math.PI * 0.8);
    ctx.stroke();
    ctx.strokeStyle = oh || h > 0.85 ? '#ff3838' : h > 0.6 ? '#ff9c3e' : '#5ff7e6';
    ctx.beginPath();
    ctx.arc(rx, ry, 34, a0, a0 + h * Math.PI * 0.8);
    ctx.stroke();
    ctx.restore();
  };
  arc(P.heat, P.oh, Math.PI * 0.6);
  arc(P.heat2, P.oh2, Math.PI * 1.6);
  if (P.oh || P.oh2) {
    ctx.save();
    ctx.font = '800 30px Oxanium,sans-serif';
    ctx.fillStyle = '#ff4848';
    ctx.shadowColor = '#000';
    ctx.shadowBlur = 8;
    ctx.fillText('OVERHEATED', rx, ry + 82);
    ctx.restore();
  }
  if (G.sector) {
    ctx.font = '12px "Chakra Petch",sans-serif';
    const h = G.mineHit;
    const rg = G.tool && myRig();
    if (rg || G.fish) fishHUD(rx, ry, h, rg);
    else if (h) {
      const need = S.ORE_LVL[h.ore],
        lv = S.levelOf((me.skills || {}).mining || 0),
        nm = S.ORES[h.ore];
      ctx.fillStyle = lv < need ? '#ffb35c' : h.ore === 3 ? '#c58bff' : h.ore ? '#5ff7e6' : 'rgba(255,255,255,.85)';
      ctx.fillText(
        `${nm[0].toUpperCase() + nm.slice(1)} · ${Math.round(h.t)} m${lv < need ? ' · needs Mining ' + need : ''}`,
        rx,
        ry + 46,
      );
    }
    const SC = S.SECTORS[G.sector],
      mark = (pos, col, label, arrow) => {
        _c.copy(pos).applyMatrix4(cam.matrixWorldInverse);
        toScreen(pos);
        if (_c.z < -1 && SP.x > 28 && SP.x < W - 28 && SP.y > 40 && SP.y < H - 28) {
          ctx.strokeStyle = col;
          ctx.lineWidth = 1.5;
          ctx.beginPath();
          ctx.moveTo(SP.x, SP.y - 9);
          ctx.lineTo(SP.x + 9, SP.y);
          ctx.lineTo(SP.x, SP.y + 9);
          ctx.lineTo(SP.x - 9, SP.y);
          ctx.closePath();
          ctx.stroke();
          const width = Math.min(ctx.measureText(label).width, W - 64),
            tx = clamp(SP.x, width / 2 + 12, W - width / 2 - 12),
            ty = labelSlot(tx, SP.y - 16, width);
          ctx.fillStyle = 'rgba(4,16,22,.86)';
          ctx.fillRect(tx - width / 2 - 5, ty - 14, width + 10, 20);
          ctx.fillStyle = col;
          ctx.fillText(label, tx, ty, W - 64);
        } else if (arrow) edgeArrow(_c, col, 0.9, label);
      };
    peachFieldMarkers(mark, rg);
    const dock = dockingGuidance();
    if (dock) {
      _v.fromArray(dock.p);
      mark(_v, dock.phase === 'brake' ? '#ffd49a' : ALLYC, `HUB RING · ${dock.distance} m · ${dock.action}`, true);
    }
    for (const capital of G.ships)
      if (capital.capital && capital.alive)
        mark(
          capital.pos,
          capital.npcKind === 'dreadnought' ? ENEMYC : ALLYC,
          capital.name + ' · ' + Math.round(P.pos.distanceTo(capital.pos)) + ' m',
          true,
        );
    const route = havenGuidance();
    if (route) {
      ctx.save();
      ctx.font = '600 16px "Chakra Petch",sans-serif';
      mark(route.p, '#7fffe2', `HAVEN ROUTE ${route.step}/3 · ${route.label} · ${route.distance} m`, true);
      ctx.restore();
    }
    for (const gt of SC.gates) {
      if (route && gt.to === 'haven') continue;
      gateMarker(gt, _v);
      const red = S.SECTORS[gt.to].pvp,
        garden = gt.to === 'greenhouse';
      mark(
        _v,
        red ? '#ff5a4a' : garden ? '#98ff9b' : '#9fd8ff',
        `Gate to ${S.SECTORS[gt.to].name}${red ? ' · cargo at risk' : garden ? ' · native client' : ''} · ${Math.round(P.vpos.distanceTo(_v))} m`,
        true,
      );
    }
    if (rg && G.sector !== 'hub') {
      const c = (G.clouds || []).reduce(
        (a, b) => (!a || P.vpos.distanceToSquared(b.c) < P.vpos.distanceToSquared(a.c) ? b : a),
        null,
      );
      if (c) mark(c.c, '#9bd4cb', `Gas cloud · ${Math.round(P.vpos.distanceTo(c.c))} m`, true);
    }
    // the Black Rim gate warning: what you carry, what it's worth, and how to confirm
    const rw = G.rimWarn;
    if (rw) {
      const gt = SC.gates.find(g => g.to === rw.to);
      if (!gt || P.vpos.distanceTo(_v.set(...gt.p)) > S.GATE_R + 25 || !P.alive) G.rimWarn = null;
      else if (!rw.ok) {
        ctx.save();
        ctx.textAlign = 'center';
        ctx.fillStyle = 'rgba(20,4,4,.82)';
        ctx.fillRect(W / 2 - 300, H * 0.2 - 34, 600, rw.lines.length * 20 + 76);
        ctx.strokeStyle = '#ff5a4a';
        ctx.lineWidth = 1.5;
        ctx.strokeRect(W / 2 - 300, H * 0.2 - 34, 600, rw.lines.length * 20 + 76);
        ctx.fillStyle = '#ff5a4a';
        ctx.font = '600 18px "Chakra Petch",sans-serif';
        ctx.fillText('BLACK RIM · OPEN PVP · ANY PILOT CAN SHOOT YOU', W / 2, H * 0.2 - 8);
        ctx.font = '13px "Chakra Petch",sans-serif';
        ctx.fillStyle = '#ffd9d4';
        rw.lines.forEach((t, i) => ctx.fillText(t, W / 2, H * 0.2 + 18 + i * 20));
        ctx.fillStyle = '#fff';
        ctx.fillText(
          'Press Enter to start the jump · fly out of the gate to cancel',
          W / 2,
          H * 0.2 + 24 + rw.lines.length * 20,
        );
        ctx.restore();
      }
    }
    for (const w of G.wrecks.values()) {
      const d = P.vpos.distanceTo(w.p);
      if (d < 600) mark(w.p, '#ffb35c', `Wreck · ${w.n} item${w.n === 1 ? '' : 's'} · ${Math.round(d)} m`, false);
    }
    if (G.track) raceHud(mark);
  }
  if (G.hitT > 0) {
    ctx.strokeStyle = G.hitWeak ? `rgba(147,161,173,${G.hitT / 0.15})` : `rgba(255,255,255,${G.hitT / 0.15})`;
    ctx.lineWidth = 2;
    ctx.beginPath();
    for (const [a, b] of [
      [1, 1],
      [-1, 1],
      [1, -1],
      [-1, -1],
    ]) {
      ctx.moveTo(rx + a * 7, ry + b * 7);
      ctx.lineTo(rx + a * 13, ry + b * 13);
    }
    ctx.stroke();
  }
  const cx = W / 2 + G.cur.x,
    cy = H / 2 + G.cur.y;
  ctx.strokeStyle = 'rgba(255,255,255,.18)';
  ctx.lineWidth = 1;
  ctx.beginPath();
  ctx.arc(W / 2, H / 2, cursorR(), 0, Math.PI * 2);
  ctx.stroke();
  ctx.strokeStyle = ALLYC;
  ctx.lineWidth = 1.6;
  ctx.beginPath();
  ctx.arc(cx, cy, 6, 0, Math.PI * 2);
  ctx.stroke();
  ctx.beginPath();
  ctx.moveTo(W / 2, H / 2);
  ctx.lineTo(cx, cy);
  ctx.globalAlpha = 0.25;
  ctx.stroke();
  ctx.globalAlpha = 1;
  if (G.hurtT > 0) {
    const g = ctx.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.35, W / 2, H / 2, Math.max(W, H) * 0.7);
    g.addColorStop(0, 'rgba(255,60,40,0)');
    g.addColorStop(1, `rgba(255,60,40,${G.hurtT * 0.5})`);
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, W, H);
  }
}
const el = {};
[
  'sa',
  'se',
  'tm',
  'bsh',
  'vsh',
  'bhp',
  'vhp',
  'bbo',
  'vbo',
  'vsp',
  'vth',
  'lwep',
  'twep',
  'lshd',
  'tshd',
  'warn',
  'center',
  'sb',
  'sbp',
  'bcs',
  'ping',
  'lockw',
  'ask0',
  'ask1',
  'ask2',
  'cargotxt',
  'cargobar',
  'cargoore',
  'goal-progress',
  'minetxt',
].forEach(i => (el[i] = document.getElementById(i)));
function hudDOM(dt) {
  if (!P || G.state !== 'match') return;
  $('#hud').classList.toggle('browsing', overlayOn() && !S.SECTORS[G.sector].pve);
  $('#hud').classList.toggle('cockpit', cockpitOn());
  hudMode();
  xpHUD();
  fishCardTick();
  controlsHUD();
  journeyHUD();
  targetHUD();
  if (performance.now() >= (G.noteUntil || 0)) $('#bignote').textContent = '';
  if (G.hack && !G.hack.sent) hackTick();
  G.hitT -= dt;
  G.hurtT -= dt;
  cmT -= dt;
  if (cmT <= 0 && el.center.textContent) {
    el.center.textContent = '';
    el.center._d = null;
  }
  const my = G.myTeam,
    t = Math.max(0, G.time | 0);
  setT(el.sa, G.score[my]);
  setT(el.se, G.score[1 - my]);
  setT(el.tm, `${Math.floor(t / 60)}:${String(t % 60).padStart(2, '0')}`);
  setT(el.ping, N.ping ? `ping ${N.ping} ms` : '');
  if (G.sector) {
    const cg = me.cargo || {},
      used = S.VAULT_KEYS.reduce((n, k) => n + (cg[k] || 0), 0),
      cap = G.cap || S.cargoCap(P.lo.hull, (me.skills || {}).hauling, me.fit, P.mount);
    setT(el.cargotxt, `Cargo ${used}/${cap}${used >= cap ? ' · full, head to the station' : ''}`);
    setW(el.cargobar, (used / cap) * 100);
    setT(el['goal-progress'], G.pinnedOrder ? orderGoalText(dockedAtHub()) : '');
    setT(
      el.cargoore,
      S.VAULT_KEYS.filter(k => cg[k])
        .map(k => `${nmItem(k)} ${cg[k]}`)
        .join(' · ') || (myRig() ? 'Hold empty · fishing rig fitted' : 'Hold empty'),
    );
    const activeSkill = myRig() ? 'fishing' : 'mining',
      mx = (me.skills || {})[activeSkill] || 0,
      lv = S.levelOf(mx),
      a0 = S.XP_AT[lv],
      b0 = S.XP_AT[Math.min(S.SKILL_MAX, lv + 1)];
    setT(
      el.minetxt,
      `${activeSkill === 'fishing' ? 'Fishing' : 'Mining'} ${lv}${lv < S.SKILL_MAX ? ` · ${Math.floor(((mx - a0) / (b0 - a0)) * 100)}% to ${lv + 1}` : ''} · Salvage ${S.levelOf((me.skills || {}).salvage || 0)} · Hauling ${S.levelOf((me.skills || {}).hauling || 0)}`,
    );
  }
  const bsig = G.bc.map(x => x[0] + ':' + Math.round(x[1] * 50) + ':' + (x[2] || 0)).join(',');
  if (el.bcs._s !== bsig) {
    el.bcs._s = bsig;
    el.bcs.innerHTML = G.bc
      .map((b, i) => {
        const c = bcLook(b),
          pc = b[1] > 0 ? (my === 0 ? ALLYC : ENEMYC) : my === 1 ? ALLYC : ENEMYC;
        return `<div class="bc${b[2] === 2 ? ' contested' : ''}" style="color:${c}">${BEACONS[i].n}<i style="--c:${pc};width:${Math.abs(b[1]) * 100}%"></i></div>`;
      })
      .join('');
  }
  setW(el.bsh, clamp((P.sh / P.st.sh) * 100, 0, 100));
  setT(el.vsh, Math.round(P.sh));
  setW(el.bhp, clamp((P.hp / P.st.hp) * 100, 0, 100));
  setT(el.vhp, Math.max(0, Math.round(P.hp)));
  const hb = P.hp / P.st.hp < 0.3 ? ENEMYC : '#e9eff1';
  if (el.bhp._b !== hb) {
    el.bhp._b = hb;
    el.bhp.style.background = hb;
  }
  setW(el.bbo, P.boostE * 100);
  setT(
    el.vbo,
    G.sector === 'hub'
      ? '∞'
      : P.boostCooldown > 0
        ? P.boostCooldown.toFixed(1) + 's'
        : Math.round(P.boostE * 100) + '%',
  );
  el.vbo.title =
    G.sector === 'hub' ? 'Unlimited boost in the Hub' : P.boostCooldown > 0 ? 'Boost recovering' : 'Boost energy';
  setT(el.vsp, Math.round(P.vel.length()));
  setT(el.vth, `throttle ${Math.round(P.thr * 100)}%`);
  const W0 = WEAPONS[P.lo.wep],
    W1 = WEAPONS[P.lo.wep2],
    S0 = SHIELDS[P.lo.shd];
  setT(el.lwep, W0.name + (P.oh ? ' · hot' : ''));
  setT(el.twep, 'RMB ' + W1.name + (P.oh2 ? ' · hot' : ''));
  setT(el.lshd, S0.name);
  setT(el.tshd, DT.map(t => DTNAME[t][0] + ' ' + Math.round(S0.res[t] * 100) + '%').join(' · '));
  const nl = G.mode === 'tut' ? 0 : G.lockedBy.length,
    lw =
      !P.alive || G.mode === 'tut'
        ? ''
        : G.missile
          ? 'MISSILE INCOMING'
          : nl
            ? nl > 1
              ? `LOCKED ON ×${nl}`
              : 'LOCKED ON'
            : '';
  setT(el.lockw, lw);
  $('#lockframe').classList.toggle('on', P.alive && G.mode !== 'tut' && G.missile);
  el.ask0.classList.toggle('danger', P.alive && nl > 0 && (P.cd[0] || 0) <= 0);
  const lcls = G.missile ? 'm' : nl ? 'l' : '';
  if (el.lockw._c !== lcls) {
    el.lockw._c = lcls;
    el.lockw.className = lcls;
  }
  G.lwT -= dt;
  if (lw && G.lwT <= 0) {
    G.lwT = G.missile ? 0.16 : 0.55;
    sfx(G.missile ? 'missile' : 'lockw');
  }
  for (let i = 0; i < 3; i++) {
    const k = S.skillKey(P, i),
      d = SKILLS[k],
      e = el['ask' + i],
      cdv = P.cd[i] || 0,
      act2 = S.skillAct(P, k);
    const a = SKB[i][0],
      key = PAD.active ? padName(BP[a]) : keyName(BK[a]),
      sig = k + '|' + key + '|' + Math.ceil(cdv);
    if (e._s !== sig) {
      e._s = sig;
      e.querySelector('b').textContent = cdv > 0 ? `${key} · ${Math.ceil(cdv)}s` : key;
      e.querySelector('span').textContent = d.name;
      e.title = d.blurb;
    }
    setH(e.querySelector('.cd'), cdv > 0 ? (cdv / d.cd) * 100 : 0);
    const st = act2 > 0 ? 'on' : cdv > 0 ? 'cd' : 'rdy';
    if (e._st !== st) {
      if (e._st === 'cd' && st === 'rdy') sfx('ready');
      e._st = st;
      e.dataset.st = st;
    }
  }
  let w = '';
  if (P.alive) {
    if (P.oh && P.oh2) w = 'Weapons overheated';
    else if (P.pos.length() > (G.bound || ARENA) - 60) w = G.sector ? 'Edge of the sector' : 'Leaving the combat zone';
  }
  setT(el.warn, w);
  if (!P.alive && G.over === null) {
    const sm = `${G.deathBy ? 'by ' + G.deathBy.name + ' · ' : ''}respawn in ${Math.max(0, Math.ceil(P.respawnT || 0))}`;
    if (el.center._d !== sm) {
      el.center._d = sm;
      el.center.textContent = 'Destroyed';
      const e = document.createElement('small');
      e.textContent = sm;
      el.center.append(e);
    }
    cmT = 0.2;
  } else el.center._d = null;
  const sbOn = act('board');
  if (el.sb._on !== sbOn) {
    el.sb._on = sbOn;
    el.sb.classList.toggle('on', sbOn);
  }
  G.sbT = (G.sbT || 0) - dt;
  if (sbOn && G.sbT <= 0) {
    G.sbT = 0.25;
    renderSB();
  }
}
const setH = (e, v) => {
  v = Math.round(v);
  if (e._h !== v) {
    e._h = v;
    e.style.height = v + '%';
  }
};
const setT = (e, v) => {
    v = String(v);
    if (e._t !== v) {
      e._t = v;
      e.textContent = v;
    }
  },
  setW = (e, v) => {
    v = Math.round(v * 2) / 2;
    if (e._w !== v) {
      e._w = v;
      e.style.width = v + '%';
    }
  };

function renderSB() {
  const my = G.myTeam,
    dom = G.mode === 'dom',
    ffa = !!(G.sector && S.SECTORS[G.sector].pvp),
    rows = t =>
      G.ships
        .filter(
          (s, i, a) =>
            (ffa || s.team === t) &&
            !(G.ghIds && G.ghIds.has(s.id)) &&
            a.findIndex(o => (ffa || o.team === t) && o.name === s.name) === i,
        )
        .sort((a, b) => b.kills - a.kills)
        .map(
          s =>
            `<tr${s === P ? ' class="me"' : ''}><td>${esc(s.name)}<span class="tag">${s.human ? 'Pilot' : 'AI'}</span>${s.alive ? '' : ' <span class="tag">down</span>'}</td><td>${HULLS[s.lo.hull].name.split(' ').pop()} · ${WEAPONS[s.lo.wep].type}/${WEAPONS[s.lo.wep2].type} · ${SHIELDS[s.lo.shd].type} shield</td><td class="n">${s.kills}</td><td class="n">${s.assists}</td><td class="n">${s.deaths}</td>${dom ? `<td class="n">${s.caps || 0}</td>` : ''}</tr>`,
        )
        .join('');
  if (ffa) {
    el.sbp.innerHTML = `<h3 style="color:${ENEMYC}">Black Rim · every pilot for themselves</h3><table><thead><tr><th>Pilot</th><th>Loadout</th><th class="n">K</th><th class="n">A</th><th class="n">D</th></tr></thead><tbody>${rows(0)}</tbody></table>`;
    return;
  }
  el.sbp.innerHTML = [my, 1 - my]
    .map(
      (t, i) =>
        `<h3 style="color:${t === my ? ALLYC : ENEMYC};margin-top:${i ? 16 : 0}px">${t === my ? 'Your wing' : 'Enemy wing'} · ${G.score[t]}</h3><table><thead><tr><th>Pilot</th><th>Loadout</th><th class="n">K</th><th class="n">A</th><th class="n">D</th>${dom ? '<th class="n">Caps</th>' : ''}</tr></thead><tbody>${rows(t)}</tbody></table>`,
    )
    .join('');
}

// ---------- menus
function presence(t) {
  if (NATIVE && NATIVE.steam) NATIVE.steam.presence(t).catch(() => {});
}
// the game starts in the Hub: with a sector running, menu screens open over it (Esc) and the flight keeps going
function inSector() {
  return G.state === 'match' && !!G.sector;
}
function overlayOn() {
  return inSector() && $$('.screen').some(s => s.classList.contains('on'));
}
function dockedAtHub() {
  return !!(N.ok && inSector() && G.sector === 'hub' && P?.alive && G.confirmedDock && G.gearDown);
}
function setConfirmedDock(docked) {
  if (docked && !G.confirmedDock && G.freecam) stopFreecam(false);
  G.confirmedDock = docked;
  if (!docked) {
    G.dockReceipt = null;
    dockMarket.leave();
    galleyPanel.reset();
  }
}
function renderDockReceipt() {
  const receipt = G.dockReceipt;
  $('#dock-receipt').hidden = !receipt || !dockedAtHub();
  if (!receipt) return;
  const item = receipt.canister;
  $('#receipt-action').textContent = me.vault?.[item]
    ? 'Identify ' + S.PAINT_CASES[item][0] + ' canister'
    : 'View storage';
}
$('#receipt-action').onclick = () => {
  if (!dockedAtHub() || !G.dockReceipt) return;
  const item = G.dockReceipt.canister;
  G.stab = 'vault';
  show('station');
  if (item && me.vault?.[item]) {
    G.dockReceipt.canister = null;
    workshopAction('workshopItem', { action: 'identify', item });
  }
};
function refreshDockServices() {
  renderOrderGoal();
  renderDockReceipt();
  const docked = dockedAtHub();
  for (const button of $$('#menu [data-go="station"],#menu [data-go="hangar"]')) button.disabled = !docked;
  $('#dock-services-hint').hidden = docked;
  if (!docked) {
    G.postBook = null;
    G.postRead = 0;
    if ($('#station.on') || $('#hangar.on')) show('menu');
  }
}
function show(id) {
  if (id !== 'station') dockMarket.leave();
  if ((id === 'station' || id === 'hangar') && !dockedAtHub()) return;
  G.previewLivery = null;
  $('#livery-status').textContent = '';
  if (id) stopFreecam(false);
  if (inSector() && id) {
    if (!G.released) release();
    $$('.screen').forEach(s => {
      s.classList.toggle('on', s.id === id);
      s.classList.toggle('ov', s.id === id);
    });
    $('#pause').classList.remove('on');
    if (id === 'station') renderStation(true);
    if (id === 'menu') renderMenu();
    if (id === 'hangar') renderHangar();
    if (id === 'board') renderBoard();
    if (id === 'skills') renderSkills();
    return;
  }
  $$('.screen').forEach(s => s.classList.remove('ov'));
  if (id === 'menu') presence('In the hangar');
  $$('.screen').forEach(s => s.classList.toggle('on', s.id === id));
  $('#results').classList.remove('on');
  if (id) {
    G.state = 'menu';
    cleanup();
    preview.visible = true;
    rebuildPreview();
    cam.fov = 50;
    cam.updateProjectionMatrix();
  }
  if (id === 'menu' && havenGroup) {
    dropHaven();
    buildRocks((Math.random() * 2 ** 31) | 0);
  }
  if (id === 'station') renderStation(true);
  if (id === 'menu') renderMenu();
  if (id === 'hangar') renderHangar();
  if (id === 'board') renderBoard();
  if (id === 'starter') renderStarter();
  if (id === 'skills') renderSkills();
}
// ---------- skills: level, progress to the next level, and what each one unlocks
const SKINFO = {
  mining: {
    n: 'Mining',
    how: 'Cut cubes from asteroids with the mining beam.',
    perks: [
      [1, 'Mine Ferrite'],
      [10, 'Mine Lumen'],
      [20, 'Mine Pyrene'],
      [35, 'Mine Qubite (Black Rim only)'],
      [55, 'Sometimes find Prismatic Qubite when cutting Qubite in Black Rim'],
    ],
  },
  salvage: {
    n: 'Salvage',
    how: 'Earned for the salvage you pull out of wrecks and containers by hacking them.',
    perks: [
      [1, 'Scrap, Circuitry and Pirate cores'],
      [55, 'Recover Hunter command cores from some hunter wrecks'],
    ],
  },
  engineering: {
    n: 'Engineering',
    how: 'Refine ore and Nitrogen, then craft modules from vault stock.',
    perks: [
      [1, 'Refine Ferrite plates, Focusing lenses, Shaped charges and Liquid Nitrogen'],
      [5, 'Craft Mining Laser Mk II, Cargo Pod I, Weapon Tuning Kit I and Mk I weapons'],
      [10, 'Craft Armor Plating I and Shield Booster I'],
      [15, 'Craft Tier II modules and Mk II weapons'],
      [30, 'Craft Tier III modules and Mk III weapons'],
      [35, 'Craft Qubite lattice'],
      [45, 'Craft Tier IV modules and Mk IV weapons'],
      [60, 'Craft Tier V modules and Mk V weapons'],
    ],
  },
  hacking: {
    n: 'Hacking',
    how: 'Hack pirate wrecks and loot containers in the Drift: route power to the data nodes before time runs out.',
    perks: [
      [1, 'Wrecks: a 5×5 grid. Containers: 6×6, more scrambled'],
      [0, 'Every level scrambles fewer tiles and adds a little time'],
    ],
  },
  hauling: {
    n: 'Hauling',
    how: 'Fly with cargo: distance times items carried earns 1.3 XP per item-km, paid on unloading at the Hub station.',
    perks: [
      [10, '+15% cargo hold'],
      [25, '+30% cargo hold'],
      [40, '+50% cargo hold'],
    ],
  },
  fishing: {
    n: 'Fishing',
    how: 'Fit a Fishing Rig in the tool slot at the Hub station, then cast anywhere outside the Hub in tool mode. Tow the hook through gas clouds for bites. Hook a bite, then reel while keeping the line out of the red.',
    perks: [
      [1, 'Haven creatures (the cozy ones)'],
      [10, 'Creatures of the Drift'],
      [25, 'Porchback, the Haven legendary'],
      [30, 'Black Rim creatures'],
      [45, 'Keelwander, the Drift legendary'],
      [60, 'Farwake, the Black Rim legendary'],
    ],
  },
  piloting: {
    n: 'Piloting',
    how: 'Shoot down pirates in the Drift and hunters in Black Rim.',
    perks: [
      [20, 'Gate spool 17% shorter'],
      [40, 'Gate spool 33% shorter'],
    ],
  },
};
// Each map is centred in a 16x16 pixel canvas; SVG rectangles stay crisp at HUD scale.
const SKPIX = {
  mining: [
    '..ssssssss..',
    '.ssshhhsssss',
    'ss...hh...ss',
    '.....hh.....',
    '.....hh.....',
    '....hh......',
    '...hh.......',
    '..hh........',
    '.hh.........',
    'hh..........',
    'h...........',
    '............',
  ],
  salvage: [
    '..oo....oo..',
    '.ohh....hho.',
    '.ohh....hho.',
    '.ohh....hho.',
    '.oooo..oooo.',
    '.oooo..oooo.',
    '.oooo..oooo.',
    '..oooooooo..',
    '...oooooo...',
    '....oooo....',
    '............',
    '............',
  ],
  engineering: [
    '.ss....ss...',
    '.sss..sss...',
    '..ssssss....',
    '...ssss.....',
    '....ss......',
    '....ss......',
    '....ss......',
    '....ss......',
    '...ssss.....',
    '..ss..ss....',
    '..ssssss....',
    '...ssss.....',
  ],
  hacking: [
    '...g.g.g....',
    '..sssssss...',
    '.gsdddddsg..',
    '..sdgggds...',
    '.gsdg.gdsg..',
    '..sdgggds...',
    '.gsdddddsg..',
    '..sssssss...',
    '...g.g.g....',
    '............',
    '............',
    '............',
  ],
  hauling: [
    '.hhhhhhhhhh.',
    'hyyyyyyyyyyh',
    'hyhyyyyyyhyh',
    'hyyhyyyyhyyh',
    'hyyyhyyhyyyh',
    'hyyyyhhyyyyh',
    'hyyyyhhyyyyh',
    'hyyyhyyhyyyh',
    'hyyhyyyyhyyh',
    'hyhyyyyyyhyh',
    'hyyyyyyyyyyh',
    '.hhhhhhhhhh.',
  ],
  fishing: [
    '.........s..',
    '........s.s.',
    '.......s...s',
    '......s....s',
    '.....s.....s',
    '....s......s',
    '...s.......y',
    '..s........y',
    '.s.....cc..y',
    's.....cccc.w',
    '.....ccwcc..',
    '......cc....',
  ],
  piloting: [
    '.....cc.....',
    '.....cc.....',
    '....cccc....',
    '....cwwc....',
    '...ccwwcc...',
    '..cccwwccc..',
    '.ccccwwcccc.',
    'cccccwwccccc',
    '....cwwc....',
    '....cccc....',
    '...cc..cc...',
    '............',
  ],
};
const SKPAL = {
    s: '#c9e6ef',
    h: '#718d98',
    o: '#8bd6c8',
    g: '#69ed9b',
    d: '#1e3843',
    y: '#d6e8df',
    c: '#5fd5ff',
    w: '#fff',
  },
  SKSVG = {};
function skillIcon(k) {
  if (!SKSVG[k])
    SKSVG[k] =
      `<svg class="skicon" viewBox="0 0 16 16" shape-rendering="crispEdges" aria-hidden="true">${SKPIX[k].map((r, y) => [...r].map((c, x) => (SKPAL[c] ? `<rect x="${x + 2}" y="${y + 2}" width="1" height="1" fill="${SKPAL[c]}"/>` : '')).join('')).join('')}</svg>`;
  return SKSVG[k];
}
function skillProgress(k) {
  const xp = (me.skills || {})[k] || 0,
    lv = S.levelOf(xp),
    a = S.XP_AT[lv] || 0,
    b = lv < S.SKILL_MAX ? S.XP_AT[lv + 1] : a;
  return { xp, lv, next: Math.max(0, b - xp), pct: b > a ? clamp(((xp - a) / (b - a)) * 100, 0, 100) : 100 };
}
function applySkills(sk, quiet) {
  if (!sk) return;
  const old = me.skills || {};
  if (quiet) G.xpGains = {};
  else if (G.state === 'match')
    for (const k of Object.keys(SKINFO))
      if ((sk[k] || 0) > (old[k] || 0)) (G.xpGains || (G.xpGains = {}))[k] = performance.now();
  me.skills = sk;
}
function xpHUD() {
  const e = $('#xpbar'),
    now = performance.now(),
    keys = Object.keys(G.xpGains || {}).filter(k => now - G.xpGains[k] < 4000);
  const visible = keys.length > 0 && !G.released && !topOverlay() && !overlayOn();
  e.classList.toggle('on', !!visible);
  if (!visible) return;
  const k = keys[Math.floor(now / 1200) % keys.length],
    p = skillProgress(k),
    sig = k + ':' + p.xp;
  if (e._s === sig) return;
  e._s = sig;
  e.innerHTML = `<div class="xphead">${skillIcon(k)}<span>${SKINFO[k].n} · Level ${p.lv} · ${p.lv < S.SKILL_MAX ? `${Math.floor(p.pct)}% · ${Math.ceil(p.next)} XP to next` : 'Max level'}</span></div><div class="bar"><i style="width:${p.pct}%"></i></div>`;
}
function renderSkills(inStation = false) {
  if (inStation) return;
  const list = $('#sklist'),
    detail = $('#skdetail'),
    k = SKINFO[G.skillDetail] ? G.skillDetail : 'mining',
    p = skillProgress(k),
    focused = list.contains(document.activeElement) ? document.activeElement.dataset.skill : null,
    entries = Object.entries(SKINFO),
    total = entries.reduce((n, [id]) => n + skillProgress(id).lv, 0),
    xp = entries.reduce((n, [id]) => n + skillProgress(id).xp, 0);
  list.innerHTML =
    entries
      .map(([id, o]) => {
        const s = skillProgress(id);
        return `<button class="sktile" data-skill="${id}" aria-pressed="${id === k}" aria-controls="${detail.id}" aria-label="${o.n}, level ${s.lv} of ${S.SKILL_MAX}" title="${o.n}: ${Math.floor(s.xp).toLocaleString()} XP${s.lv < S.SKILL_MAX ? ' · ' + Math.ceil(s.next).toLocaleString() + ' XP to next level' : ''}">${skillIcon(id)}<span class="sklevels"><b>${s.lv}</b><i aria-hidden="true"></i><small>${S.SKILL_MAX}</small></span><span class="skname">${o.n}</span></button>`;
      })
      .join('') +
    `<div class="sktotal"><span>Total level</span><b>${total}<small> / ${entries.length * S.SKILL_MAX}</small></b><span>${Math.floor(xp).toLocaleString()} total XP</span></div>`;
  const o = SKINFO[k],
    perks = o.perks.slice();
  if (k === 'hacking') {
    const w = S.hackSpec(0, p.lv),
      c = S.hackSpec(1, p.lv);
    perks.push([
      0,
      `At your level: about ${Math.round(w.frac * 25)} scrambled tiles and ${Math.round(w.time)} s on a wreck, ${Math.round(c.frac * 36)} and ${Math.round(c.time)} s on a container`,
    ]);
  }
  detail.innerHTML =
    `<div class="skc"><span class="lv">${p.lv}</span><b>${o.n}</b><span class="xp">${Math.floor(p.xp).toLocaleString()} total XP · ${p.lv < S.SKILL_MAX ? `${Math.ceil(p.next).toLocaleString()} XP to level ${p.lv + 1}` : 'Max level'}</span><div class="bar" role="progressbar" aria-label="${o.n} progress to next level" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${Math.floor(p.pct)}"><i style="width:${p.pct}%"></i></div><ul><li class="how">${o.how}</li>${perks.map(([L, t]) => `<li class="${L && p.lv >= L ? 'on' : ''}">${L ? `Level ${L}: ` : ''}${t}</li>`).join('')}</ul></div>` +
    (k === 'fishing' ? fishLog() : '');
  if (focused) list.querySelector('[data-skill="' + focused + '"]').focus();
}
// Flight prompts follow the active device, saved bindings and stick configuration.
const CTLMAP = [
  ['Steer', 'steer'],
  ['Throttle', 'thrUp', 'thrDown'],
  ['Boost', 'boost'],
  ['Strafe', 'strafeL', 'strafeR'],
  ['Roll', 'rollL', 'rollR'],
  ['Up/down', 'up', 'down'],
  ['Fire', 'fire1', 'fire2'],
  ['Flares', 'flare'],
  ['Repair', 'repair'],
  ['Ship skill', 'skill'],
  ['Air brake', 'brake'],
  ['Tool', 'mode'],
  ['View', 'pov'],
  ['Engines', 'engine'],
  ['Landing gear', 'gear'],
];
function controlsHUD() {
  engineHUD();
  const e = $('#controls'),
    on = !!(me.set.showControls && P.alive && !G.released && !topOverlay() && !overlayOn());
  e.classList.toggle('on', on);
  $('#hud').classList.toggle('controls', on);
  if (!on) return;
  const visible = G.tut
    ? [['Throttle'], ['Air brake'], ['Fire'], ['Ship skill'], []][G.tut.i] || []
    : G.sector
      ? ['Throttle', 'Air brake', 'Fire', 'Tool', 'Boost', 'View', 'Engines', 'Landing gear']
      : ['Throttle', 'Air brake', 'Fire', 'Boost', 'Flares', 'Repair'];
  const controls = CTLMAP.filter(
    x => visible.includes(x[0]) || (PAD.active && ['Steer', 'Strafe', 'Roll', 'Up/down'].includes(x[0])),
  );
  const name = a =>
    PAD.active
      ? padActionName(a, true)
      : {
          'Mouse0': 'LMB',
          'Mouse2': 'RMB',
          'ShiftLeft': 'Shift',
          'ShiftRight': 'Shift',
          'ControlLeft': 'Ctrl',
          'ControlRight': 'Ctrl',
        }[BK[a]] || keyName(BK[a]);
  const device = PAD.active ? 'controller' : 'keyboard',
    sig = device + '|' + controls.map(([label, ...a]) => label + ':' + a.map(name).join(',')).join('|');
  if (e._s !== sig) {
    e._s = sig;
    e.dataset.device = device;
    e.setAttribute('aria-label', PAD.active ? 'Controller flight controls' : 'Keyboard and mouse flight controls');
    e.innerHTML = controls
      .map(
        ([label, ...a]) =>
          `<div>${a.map(k => `<kbd data-held="${k}" title="${esc(PAD.active ? padActionName(k) : keyName(BK[k]))}">${esc(name(k))}</kbd>`).join('/')} ${label}</div>`,
      )
      .join('');
  }
  for (const k of e.querySelectorAll('[data-held]')) k.classList.toggle('on', controlHeld(k.dataset.held));
}
function engineHUD() {
  const h = $('#landinghint'),
    d = dockingGuidance();
  h.textContent = d
    ? `HUB RING · ${d.speed} m/s · ${d.hint}`
    : P?.alive && G.engineOff && !P.park
      ? 'Untargetable · ' + (PAD.active ? padName(BP.engine) : keyName(BK.engine)) + ' to restart'
      : '';
}
// ---------- the station: vault, refinery, crafting, sector fit
// Small, decorative equipment drawings share the station's technical line style.
function stationGlyph(kind) {
  const shapes = {
    rig: '<path d="M12 34 33 13m-18 9 11 11M30 16h7v17a6 6 0 0 1-12 0v-3"/><circle cx="17" cy="31" r="6"/><path d="m10 38 4-4"/>',
    tool: '<path d="m10 29 13-13 10 10-13 13zM26 13l6-6 9 9-6 6M10 29l-3 9 9-3M32 16l8-8M22 23l4 4"/>',
    gun: '<path d="M7 19h23l7-5 5 5v8H21l-5 12H9l4-12H7zM30 19v8M17 19v8M21 14h9M37 19h5"/>',
    util: '<path d="m9 15 15-8 15 8v19l-15 8-15-8zM9 15l15 9 15-9M24 24v18M17 11l15 9v9"/>',
    mod: '<path d="m24 6 15 6v12c0 9-15 18-15 18S9 33 9 24V12zM24 15v17M17 23h14"/>',
    part: '<path d="M15 15h18v18H15zM20 5v10M28 5v10M20 33v10M28 33v10M5 20h10M5 28h10M33 20h10M33 28h10"/><path d="M21 21h6v6h-6z"/>',
  };
  return (
    '<svg viewBox="0 0 48 48" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' +
    (shapes[kind] || shapes.mod) +
    '</svg>'
  );
}
const STATION_ART = {
  rig: 'fishing-rig-v2.png',
  mlaser: 'mining-laser-v2.png',
  plaser: 'pulse-laser-v1.png',
  acan: 'autocannon-v1.png',
  rpod: 'rocket-pods-v1.png',
  mdrv: 'mag-driver-v1.png',
  cargo: 'cargo-pod-v1.png',
  armor: 'armor-plating-v1.png',
  wtune: 'weapon-tuning-kit-v1.png',
  sboost: 'shield-booster-v1.png',
  lattice: 'qubite-lattice-v1.png',
};
function stationArt(it, key) {
  const file = STATION_ART[it?.fam || key];
  return file ? '<img src="/assets/workshop/' + file + '" alt="" decoding="async" aria-hidden="true">' : '';
}
function renderStation(opening = false) {
  const v = me.vault || {},
    sk = me.skills || {},
    fit = me.fit || {},
    L = k => S.levelOf(sk[k] || 0),
    nm = k => S.NAMES2[k] || (S.CRAFT[k] && S.CRAFT[k].name) || k,
    esc = t => String(t).replace(/[<>&"]/g, c => ({ '<': '&lt;', '>': '&gt;', '&': '&amp;', '"': '&quot;' })[c]);
  $('#stskills').innerHTML =
    `<span><b>${Number(me.credits || 0).toLocaleString()}</b> credits</span><span>Engineering <b>${L('engineering')}</b></span><span class="vaultsource">Materials from your vault</span>`;
  $('#stnote').textContent = G.stationNote || '';
  $('#stationfly').hidden = G.state !== 'match';
  renderMountControls();
  renderPostInventory();
  $('#stvault').innerHTML =
    S.VAULT_KEYS.filter(k => v[k])
      .map(
        k =>
          `<div${S.FLAVOR[k] ? ` title="${esc(S.FLAVOR[k].f + ' ' + S.FLAVOR[k].x)}"` : S.FISH[k] ? ` title="${esc(S.FISH[k].f)}"` : ''}><b>${v[k]}</b><span>${S.FINISHES[k] || k === 'hunterGlow' ? itemCaption(k) : esc(nm(k))}</span></div>`,
      )
      .join('') ||
    '<span class="note">Empty. Mine in Haven or salvage pirate wrecks in the Drift, then bring it to the Hub station.</span>';
  $('#strefine').innerHTML = Object.entries(S.REFINE)
    .map(([k, r]) => {
      const can = Math.min(10000, Math.floor((v[r.from] || 0) / r.n)),
        choices = [1, ...(can >= 10 ? [10] : []), ...(can > 1 && can !== 10 ? [can] : [])],
        selected = choices.includes(G.refineQty?.[k]) ? G.refineQty[k] : Math.max(1, can);
      return `<div class="rrow"><div><b>${esc(nm(k))}</b><small>${r.n} ${esc(nm(r.from))} → 1 · ${v[r.from] || 0} in vault · ${selected * r.n} needed · +${selected * r.xp} XP · ${esc(S.MATERIAL_ORIGIN[r.from])}</small></div><label>Quantity<select data-refine-qty="${k}" aria-label="${esc(nm(k))} quantity"${can < 1 ? ' disabled' : ''}>${choices.map(n => `<option value="${n}"${n === selected ? ' selected' : ''}>${n === can && n > 1 ? 'All · ' : ''}${n}</option>`).join('')}</select></label><button class="btn" data-refine="${k}" data-n="${selected}"${can < 1 ? ' disabled' : ''}>Refine</button></div>`;
    })
    .join('');
  // v23: one card per module family with tier tabs (I to V), plus components. Each tab shows what you have against what it needs.
  const G2 = G.ctier || (G.ctier = {}),
    cost = it =>
      Object.entries(it.cost)
        .map(
          ([c, n]) =>
            `<div class="material${(v[c] || 0) < n ? ' short' : ''}"><span>${esc(nm(c))}${(v[c] || 0) < n ? `<small> · missing ${n - (v[c] || 0)} · ${esc(S.MATERIAL_ORIGIN[c])}</small>` : ''}</span><b>${v[c] || 0} / ${n}</b></div>`,
        )
        .join('');
  const craftableOnly = $('#craftable-only').checked;
  const meetsRequirements = it =>
    L('engineering') >= it.eng && Object.entries(it.cost).every(([key, needed]) => (v[key] || 0) >= needed);
  const showRecipe = it => !craftableOnly || (dockedAtHub() && meetsRequirements(it));
  const card = (k, it, tabs) => {
    const ok = meetsRequirements(it),
      fitted = Object.values(fit).includes(k),
      fl = S.FLAVOR[k] || (it.fam && (S.FLAVOR[it.fam + '1'] || S.FLAVOR[it.fam + '2']));
    const slots = S.FIT_SLOTS.filter(sl => S.fitsSlot(it, sl)),
      missing = Object.entries(it.cost).filter(([c, n]) => (v[c] || 0) < n),
      status = fitted
        ? 'Fitted to ship'
        : v[k]
          ? it.part
            ? 'In vault'
            : 'Ready to equip'
          : ok
            ? 'Ready to craft'
            : L('engineering') < it.eng
              ? `Requires Engineering ${it.eng}`
              : 'Materials needed',
      canRefine = missing.some(([c]) => S.REFINE[c] && (v[S.REFINE[c].from] || 0) >= S.REFINE[c].n);
    const equip =
      v[k] && slots.length
        ? `<div class="quickfit">${slots.length > 1 ? `<select data-equip-slot="${k}" aria-label="Equip ${esc(it.name)} to"><option value="gun1">Primary gun</option><option value="gun2">Secondary gun</option></select>` : ''}<button class="btn pri" data-equip="${k}" data-slot="${slots[0]}">Equip${slots.length === 1 ? ' ' + { tool: 'tool', util: 'utility', mod: 'module' }[slots[0]] : ''}</button></div>`
        : '';
    return `<article data-kind="${it.part ? 'part' : it.slot}" class="opt craftcard${fitted ? ' isfitted' : ''}"><div class="craftheading${stationArt(it, k) ? ' hasart' : ''}"><div class="equipmentart" aria-hidden="true">${stationArt(it, k)}</div><div class="itemdrawing">${stationGlyph(it.fam === 'rig' ? 'rig' : it.part ? 'part' : it.slot)}</div><span class="itemstate${ok || fitted || v[k] ? ' available' : ''}">${it.part ? (ok ? 'Ready to craft' : status) : status}</span><b>${esc(it.name)}</b></div><div class="craftactions">${equip}<button class="btn ${equip || fitted ? '' : 'pri'}" data-craft="${k}"${ok ? '' : ' disabled'}>${ok ? (v[k] || fitted ? 'Craft another' : 'Craft') : L('engineering') < it.eng ? `Needs Engineering ${it.eng}` : 'Missing materials'}</button>${fitted && !equip ? '<span class="fittedmark">✓ Equipped</span>' : ''}</div>${tabs || ''}<p class="itemblurb">${it.blurb}</p><div class="recipecost"><span class="recipelabel">IN VAULT / NEEDED</span>${cost(it)}<small>Makes ${it.yield || 1} · +${it.xp || 0} Engineering XP</small></div><div class="recipefoot"><span class="${L('engineering') < it.eng ? 'short' : ''}">Engineering ${it.eng}${v[k] ? ` · ${v[k]} in vault` : ''}</span>${canRefine ? '<button class="textbtn" data-station-nav="refine">Refine materials →</button>' : ''}</div>${fl ? `<details class="itemlore"><summary>Item notes</summary><p>${esc(fl.f)} ${esc(fl.x)}</p></details>` : ''}</article>`;
  };
  const fams = [
    ...new Set(
      Object.values(S.CRAFT)
        .filter(it => it.fam)
        .map(it => it.fam),
    ),
  ].sort((a, b) => (a === 'rig' ? -1 : b === 'rig' ? 1 : 0));
  const cf = G.cfilter || 'tools';
  for (const b of $$('[data-cfilter]')) b.setAttribute('aria-pressed', String(b.dataset.cfilter === cf));
  $('#stcraft').innerHTML =
    fams
      .filter(f => {
        const it = Object.values(S.CRAFT).find(x => x.fam === f);
        return cf === (it.slot === 'tool' ? 'tools' : it.slot === 'gun' ? 'weapons' : 'modules');
      })
      .map(f => {
        const list = Object.entries(S.CRAFT)
          .filter(([, it]) => it.fam === f && showRecipe(it))
          .sort((x, y) => x[1].tier - y[1].tier);
        if (!list.length) return '';
        let t = G2[f];
        if (!t)
          t = (list.find(([key]) => Object.values(fit).includes(key)) ||
            [...list].reverse().find(([key]) => v[key]) ||
            list[0])[1].tier;
        const [k, it] = list.find(([, x]) => x.tier === t) || list[0];
        const tabs = `<label class="tierselect">Version<select data-ctier="${f}" aria-label="${esc(it.name)} version">${list.map(([k2, x]) => `<option value="${x.tier}"${x.tier === it.tier ? ' selected' : ''}>${esc(x.name)}${v[k2] || Object.values(fit).includes(k2) ? ' · Owned' : ''} · Eng ${x.eng}</option>`).join('')}</select></label>`;
        return card(k, it, tabs);
      })
      .join('') +
    Object.entries(S.CRAFT)
      .filter(([, it]) => it.part && cf === (it.category || 'components') && showRecipe(it))
      .map(([k, it]) =>
        card(
          k,
          it,
          '<span class="tiers"><span class="note">' +
            (it.yield ? 'Batch of ' + it.yield : it.category === 'finishes' ? 'Collectible finish' : 'Component') +
            '</span></span>',
        ),
      )
      .join('');
  if (cf === 'trails') {
    $('#stcraft').innerHTML = Object.entries(S.TRAIL_RECIPES)
      .filter(([id, it]) => !craftableOnly || (!me.owned?.trails?.includes(id) && showRecipe(it)))
      .map(([id, it]) => {
        const owned = me.owned?.trails?.includes(id);
        const label = owned
          ? 'Unlocked'
          : L('engineering') < it.eng
            ? `Needs Engineering ${it.eng}`
            : meetsRequirements(it)
              ? 'Craft'
              : 'Missing materials';
        return `<article class="opt craftcard"><h3>${it.name}</h3><p>Permanent thruster trail · Engineering ${it.eng}</p><div class="recipecost">${cost(it)}<small>Makes ${it.yield || 1} · +${it.xp || 0} Engineering XP</small></div><button class="btn pri" data-craft="${id}"${owned || !meetsRequirements(it) ? ' disabled' : ''}>${label}</button></article>`;
      })
      .join('');
  }
  $('#craft-empty').hidden = !craftableOnly || $('#stcraft').childElementCount > 0;
  $('#stfit').innerHTML = S.FIT_SLOTS.map(sl => {
    const own = Object.entries(S.CRAFT).filter(([k, it]) => S.fitsSlot(it, sl) && (v[k] || fit[sl] === k));
    const base =
        sl === 'tool'
          ? 'Standard mining laser'
          : sl.startsWith('gun')
            ? `Hangar gun · ${WEAPONS[(me.lo || {})[sl === 'gun1' ? 'wep' : 'wep2']]?.name || 'Pulse Laser'}`
            : 'No module fitted',
      category = sl === 'tool' ? 'tools' : sl.startsWith('gun') ? 'weapons' : 'modules';
    return `<div class="fitcard" data-kind="${sl.startsWith('gun') ? 'gun' : sl}"><div class="slotdrawing${stationArt(S.CRAFT[fit[sl]]) ? ' hasart' : ''}">${stationArt(S.CRAFT[fit[sl]]) || stationGlyph(sl === 'tool' && S.CRAFT[fit[sl]]?.fam === 'rig' ? 'rig' : sl.startsWith('gun') ? 'gun' : sl)}</div><label class="f"><span class="eyebrow">${{ tool: 'Tool', util: 'Utility', mod: 'Module', gun1: 'Primary gun', gun2: 'Secondary gun' }[sl]}</span><b>${esc(fit[sl] ? nm(fit[sl]) : base)}</b><select data-fit="${sl}" aria-label="${{ tool: 'Tool', util: 'Utility', mod: 'Module', gun1: 'Primary gun', gun2: 'Secondary gun' }[sl]}"><option value="">${base}${fit[sl] ? ' · Unequip' : ''}</option>${own.map(([k, it]) => `<option value="${k}"${fit[sl] === k ? ' selected' : ''}>${esc(it.name)}</option>`).join('')}</select></label><small>${fit[sl] ? 'Changing equipment returns the old item to your vault.' : sl === 'tool' ? 'Mine with the standard laser, or fit a fishing rig.' : 'Craft an upgrade to fit this slot.'}</small><button class="textbtn" data-browse-craft="${category}">Browse ${category} →</button></div>`;
  }).join('');
  stationTab(G.stab || 'craft', opening);
  if (!dockedAtHub())
    for (const b of $$('#station [data-craft],#station [data-refine],#station [data-fit],#station [data-equip]'))
      b.disabled = true;
}
function refreshScreen() {
  if (G.state === 'match') {
    if (G.cd > COUNTDOWN) renderLoadout();
    if (overlayOn()) {
      if ($('#skills').classList.contains('on')) renderSkills();
      else if ($('#hangar').classList.contains('on')) renderHangar();
      else if ($('#station').classList.contains('on')) renderStation();
      else if ($('#menu').classList.contains('on')) renderMenu();
    }
    return;
  }
  if ($('#hangar').classList.contains('on')) {
    rebuildPreview();
    renderHangar();
  } else if ($('#menu').classList.contains('on')) renderMenu();
  else if ($('#starter').classList.contains('on') && me.picked) show('menu');
}
function badge(r) {
  const t = tier(r);
  return `<svg viewBox="0 0 64 64" aria-hidden="true"><path d="M32 3 57 17.5v29L32 61 7 46.5v-29Z" fill="${t[2]}" opacity=".18"/><path d="M32 3 57 17.5v29L32 61 7 46.5v-29Z" fill="none" stroke="${t[2]}" stroke-width="2.5"/><path d="M32 15 47 24v16l-15 9-15-9V24Z" fill="${t[2]}"/><text x="32" y="38" text-anchor="middle" font-family="Oxanium" font-weight="800" font-size="13" fill="#0a0e16">${t[1][0]}</text></svg>`;
}
function renderManifest() {
  const panel = $('#ship-manifest');
  panel.hidden = !inSector() || !P?.alive;
  if (panel.hidden) return;
  const lo = P.lo,
    fit = me.fit || {},
    cargo = me.cargo || {};
  $('#manifest-hull').textContent = HULLS[lo.hull].name;
  const equipment = [
    S.CRAFT[fit.gun1]?.name || WEAPONS[lo.wep].name,
    S.CRAFT[fit.gun2]?.name || WEAPONS[lo.wep2].name,
    SHIELDS[lo.shd].name,
    S.CRAFT[fit.tool]?.name || 'Standard mining laser',
    S.CRAFT[fit.util]?.name,
    S.CRAFT[fit.mod]?.name,
    me.bait?.n ? nmItem(me.bait.item) + ' × ' + me.bait.n : '',
  ];
  $('#manifest-fit').textContent = equipment.filter(Boolean).join(' · ');
  $('#manifest-cargo').textContent =
    S.VAULT_KEYS.filter(k => cargo[k])
      .map(k => nmItem(k) + ' × ' + cargo[k])
      .join(' · ') || 'Empty';
  $('#plot-wreck').hidden = !me.vault?.wreckLead || !!me.wreckTrip;
}
function renderRimReceipt() {
  const loss = me.lastRimLoss;
  $('#rim-loss').hidden = !loss || G.sector !== 'hub';
  if (!loss) return;
  const list = items =>
    Object.entries(items)
      .map(([key, n]) => `${n} × ${postName(key)}`)
      .join(', ') || 'None';
  $('#rim-dropped').textContent = list(loss.dropped);
  $('#rim-kept').textContent = list(loss.kept);
}
function renderMenu() {
  renderRimReceipt();
  renderManifest();
  refreshDockServices();
  const t = tier(me.rating),
    nx = TIERS.find(x => x[0] > me.rating);
  const pct = nx ? ((me.rating - t[0]) / (nx[0] - t[0])) * 100 : 100;
  $('#rankcard').innerHTML =
    `${badge(me.rating)}<div><div class="t" style="color:${t[2]}">${t[1]}</div><div class="r"><span class="num">${me.rating}</span> rating · ${me.w}W ${me.l}L${me.d ? ' ' + me.d + 'D' : ''} · <span class="cr">${me.credits} cr</span></div><div class="prog" style="--c:${t[2]}"><i style="width:${pct}%"></i></div><div class="r" style="margin-top:4px">${nx ? `${nx[0] - me.rating} to ${nx[1]}` : 'Top tier'}</div></div>`;
  if (document.activeElement !== $('#cs')) $('#cs').value = me.callsign;
  const l = me.lo;
  $('#loadtag').innerHTML =
    `<b>${HULLS[l.hull].name}</b><span>${WEAPONS[l.wep].name} + ${WEAPONS[l.wep2].name} · ${SHIELDS[l.shd].name}</span>`;
  $$('[data-mode]').forEach(b => b.setAttribute('aria-pressed', String(b.dataset.mode === me.set.mode)));
  {
    const sk = me.skills || {},
      v = me.vault || {},
      lm = S.levelOf(sk.mining || 0),
      lh = S.levelOf(sk.hauling || 0);
    $('#pilotsk').textContent =
      `Mining ${lm} · Hauling ${lh} · Vault: ${S.ORES.map(k => `${v[k] || 0} ${k[0].toUpperCase() + k.slice(1)}`).join(', ')}`;
  }
  const ex = $('#extra');
  if (NATIVE) {
    ex.textContent = 'Quit to desktop';
    ex.hidden = false;
  } else {
    ex.textContent = 'Get the desktop app';
    ex.hidden = !DL;
  }
  if (!R) notice('3D graphics require WebGL 2. Enable hardware acceleration or try a browser that supports it.');
  netStatus();
  renderProjects();
  {
    const pj = me.project,
      started = pj && (pj.done || pj.selected || Object.values(pj.count || {}).some(n => n > 0)),
      seen = S.FISH_KEYS.some(k => (me.flog || {})[k] > 0);
    $('#projectmenu').hidden = !(seen || started);
  }
  renderDuels();
  rebuildPreview();
}
function renderProjects() {
  const p = me.project;
  if (!p) return;
  const box = $('#projectpanel'),
    labels = {
      fish: 'Fish brought home',
      crafted: 'Tool crafted',
      fitted: 'Tool fitted',
      hacks: 'Drift hacks looted',
      salvage: 'Salvage brought home',
      arena: 'Active matches finished',
    };
  if (p.done) {
    box.innerHTML =
      '<p class="note">' +
      (p.claim
        ? 'License earned: ' + esc(HULLS[p.claim].name) + '. Select it in the Hangar.'
        : 'You already own both license ships.') +
      '</p>';
    return;
  }
  box.innerHTML = Object.entries(S.PROJECTS)
    .map(
      ([k, d]) =>
        '<section class="projectcard"><b>' +
        esc(d.name) +
        '</b><p class="note">' +
        esc(d.where) +
        ' · ' +
        esc(d.risk) +
        '</p><p>' +
        esc(d.text) +
        '</p><p class="note">' +
        Object.entries(d.needs)
          .map(([n, max]) => labels[n] + ': ' + Math.min(max, p.count[n] || 0) + '/' + max)
          .join(' · ') +
        '</p><button class="btn" data-project="' +
        k +
        '" aria-pressed="' +
        (p.selected === k) +
        '">' +
        (p.complete.includes(k) ? 'Completed' : p.selected === k ? 'Unpin project' : 'Pin project') +
        '</button></section>',
    )
    .join('');
  if (p.complete.length)
    box.innerHTML +=
      '<p>Choose your one permanent ship license:</p><div class="row">' +
      ['interceptor', 'frigate']
        .filter(h => !owns('hull', h))
        .map(
          h =>
            '<button class="btn pri" data-license="' +
            h +
            '" ' +
            (me.projectRewards === false ? 'disabled' : '') +
            '>Choose ' +
            HULLS[h].name +
            '</button>',
        )
        .join('') +
      '</div>' +
      (me.projectRewards === false
        ? '<p class="note">Rewards temporarily unavailable. Your progress is saved.</p>'
        : '');
}
function renderDuels() {
  const offer = N.duel,
    hub = G.sector === 'hub' && G.state === 'match';
  $('#dueltoast').hidden = !offer || !offer.incoming || !hub;
  $('#dueltoast').textContent = offer ? offer.from + ' challenges you · Esc → Hub duels' : '';
  $('#dueloffer').innerHTML = offer
    ? '<p>' +
      esc(offer.incoming ? offer.from + ' challenges you to a duel.' : 'Challenge sent to ' + offer.to + '.') +
      ' Expires in ' +
      Math.max(0, Math.ceil((offer.expires - Date.now()) / 1000)) +
      ' s.</p><div class="row">' +
      (offer.incoming ? '<button class="btn pri" id="duelaccept">Accept duel</button>' : '') +
      '<button class="btn" id="duelcancel">' +
      (offer.incoming ? 'Decline' : 'Cancel challenge') +
      '</button></div>'
    : '';
  const rows = hub ? N.hubPilots || [] : [];
  $('#hubpilots').innerHTML = !hub
    ? '<p class="note">Fly to the Hub to challenge another pilot.</p>'
    : !rows.length
      ? '<p class="note">No other pilots in the Hub yet.</p>'
      : rows
          .map(
            p =>
              '<div class="duelpilot"><span>' +
              esc(p.name) +
              '</span><button class="btn" data-duel="' +
              p.id +
              '" ' +
              (!p.available || offer || N.queued ? 'disabled' : '') +
              '>' +
              (p.available ? 'Challenge' : 'Busy') +
              '</button></div>',
          )
          .join('');
}
const owns = (cat, k) => me.owned[cat].includes(k);
function opt(group, cat, k, o, extra) {
  const sel = me.lo[group] === k;
  const lt = o.lore ? ` title="${o.lore}"` : '';
  if (owns(cat, k))
    return `<button class="opt" data-g="${group}" data-k="${k}" aria-pressed="${sel}"${lt}><b>${o.name}</b><span>${o.blurb}${extra ? ' ' + extra : ''}</span>${sel ? '<em class="eqtag">Equipped</em>' : ''}</button>`;
  const price = PRICES[cat][k];
  return `<div class="opt locked"${lt}><b>${o.name}</b><span>${o.blurb}${extra ? ' ' + extra : ''}</span><button class="buy" data-buy="${cat}:${k}" ${me.credits < price ? 'disabled' : ''}>Unlock · ${price} cr</button>${cat === 'hull' && ['interceptor', 'frigate'].includes(k) && me.project && !me.project.done ? '<span class="licnote">Or earn it free: Your first ship license, on the Flight deck.</span>' : ''}</div>`;
}
function renderStarter() {
  const B0 = [
      ['interceptor', 'Fast', 'Light armor, top speed, tight turns.'],
      ['fighter', 'Balanced', 'Middle of the road in armor and speed.'],
      ['frigate', 'Heavy', 'Lots of armor, slow, repairs nearby allies.'],
    ],
    B = B0.filter(x => S.STARTERS.includes(x[0]));
  $('#starters').innerHTML = B.map(([k, tag, txt]) => {
    const h = HULLS[k],
      speed = S.stats({ ...S.DEFLO, hull: k }, {}).spd,
      bar = (n, v, m, t) =>
        `<div class="st"><span>${n}</span><div class="bar"><i style="width:${clamp((v / m) * 100, 3, 100)}%"></i></div><span class="v">${t}</span></div>`;
    return `<button class="starter" data-start="${k}"${h.lore ? ` title="${h.lore}"` : ''}><em>${tag}</em><b>${h.name}</b><p>${txt}</p><p class="skl">Skill · <b>${SKILLS[SHIPSKILL[k]].name}</b>: ${SKILLS[SHIPSKILL[k]].blurb}</p><div class="stats">${bar('Armor', h.hp + h.sh, 1900, h.hp + h.sh)}${bar('Speed', speed, 105, speed.toFixed(1) + ' m/s')}${bar('Agility', h.turn, 2.6, h.turn.toFixed(1))}</div></button>`;
  }).join('');
}
function renderHangar() {
  const l = me.lo,
    wx = o =>
      `${o.type} · ${Math.round(o.dmg / o.rof)} dps · ${Math.round(o.beam ? o.range : o.spd * o.life)} m${o.beam ? ' beam' : ''}`,
    tab = G.htab || 'ship';
  $('#hcr').textContent = `${me.credits} credits`;
  $$('[data-htab]').forEach(b => b.setAttribute('aria-selected', String(b.dataset.htab === tab)));
  $$('[data-hpane]').forEach(p => (p.hidden = p.dataset.hpane !== tab));
  if (tab === 'cosmetics') {
    renderGardenOptions();
    renderCosmetics();
  }
  $('#hsum').innerHTML =
    `<b>${HULLS[l.hull].name}</b>${WEAPONS[l.wep].name} + ${WEAPONS[l.wep2].name} · ${SHIELDS[l.shd].name} · ${SKILLS[SHIPSKILL[l.hull]].name}`;
  const sw = (g, list, cur, start = 0) =>
    list
      .map(([n, c, item], i) =>
        item && !me.finishes?.includes(item)
          ? ''
          : `<button class="sw${item ? ' finishsw' : ''}" style="--c:${c};--rarity:${item ? S.PAINT_TIERS[S.FINISHES[item]?.tier ?? 3][2] : c}" data-g="${g}" data-k="${start + i}" aria-pressed="${cur === start + i}" aria-label="${n}"${item ? '' : ` title="${n}"`}>${item ? `<span role="tooltip">${n} · ${S.PAINT_TIERS[S.FINISHES[item]?.tier ?? 3].slice(0, 2).join(' · ')}</span>` : ''}</button>`,
      )
      .join('');
  $('#o-trim').innerHTML = sw('trim', PAINTS, l.trim);
  $('#o-gear-paint').innerHTML =
    sw('gearPaint', [['Factory steel', '#8299a6']], l.gearPaint, -1) + sw('gearPaint', PAINTS, l.gearPaint);
  $('#o-eng').innerHTML = sw('eng', S.ENGINES, l.eng);
  $('#o-trail').innerHTML = [
    ['', 'Default exhaust'],
    ...Object.entries(S.TRAILS)
      .filter(([id]) => me.owned?.trails?.includes(id))
      .map(([id, it]) => [id, it.name]),
  ]
    .map(
      ([id, name]) =>
        `<button class="opt" data-g="trail" data-k="${id}" aria-pressed="${(l.trail || '') === id}">${name}</button>`,
    )
    .join('');
  $('#o-hull').innerHTML = Object.entries(HULLS)
    .map(([k, o]) => opt('hull', 'hull', k, o, 'Skill: ' + SKILLS[SHIPSKILL[k]].name + '.'))
    .join('');
  $('#o-wep').innerHTML = Object.entries(WEAPONS)
    .map(([k, o]) => opt('wep', 'wep', k, o, wx(o)))
    .join('');
  $('#o-wep2').innerHTML = Object.entries(WEAPONS)
    .map(([k, o]) => opt('wep2', 'wep', k, o, wx(o)))
    .join('');
  $('#o-shd').innerHTML = Object.entries(SHIELDS)
    .map(([k, o]) => opt('shd', 'shd', k, o))
    .join('');
  $('#o-paint').innerHTML = sw('paint', PAINTS, l.paint);
  $('#o-up').innerHTML = Object.entries(UPGRADES)
    .map(([k, u]) => {
      const lv = me.up[k] || 0,
        cost = S.upCost(lv);
      return `<div class="up"><b>${u.name}</b>${lv < UP_MAX ? `<button class="buy" data-upg="${k}" ${me.credits < cost ? 'disabled' : ''}>Upgrade · ${cost} cr</button>` : '<span class="note" style="grid-row:span 2">Maxed</span>'}<span>${u.blurb} <span class="pips">${[0, 1, 2].map(i => `<i class="${i < lv ? 'on' : ''}"></i>`).join('')}</span></span></div>`;
    })
    .join('');
  const s = S.stats(l, {}),
    dp = S.dps(l),
    wr = Math.max(S.wrange(l, 0), S.wrange(l, 1)),
    bars = [
      ['Hull', s.hp, 1500, s.hp],
      ['Shield', s.sh, 880, s.sh],
      ['Speed', s.spd, 104, Math.round(s.spd) + ' m/s'],
      ['Agility', s.turn, 2.9, s.turn.toFixed(2)],
      ['Firepower', dp, 700, Math.round(dp) + ' dps'],
      ['Range', wr, 1250, Math.round(wr) + ' m'],
      ...DT.map(t => [DTNAME[t] + ' resist', s.res[t], 1, Math.round(s.res[t] * 100) + '%']),
    ];
  $('#stats').innerHTML = bars
    .map(
      ([n, v, m, t]) =>
        `<div class="st"><span>${n}</span><div class="bar"><i style="width:${clamp((v / m) * 100, 3, 100)}%"></i></div><span class="v">${t}</span></div>`,
    )
    .join('');
}
let ladder = null,
  ladderError = false,
  ladderLoading = false;
async function loadLadder() {
  if (ladderLoading) return;
  ladderLoading = true;
  ladderError = false;
  renderBoard();
  try {
    const r = await fetch('/api/ladder', { cache: 'no-store' });
    if (!r.ok) throw Error('Leaderboard unavailable');
    ladder = await r.json();
    N.online = ladder.online;
    netStatus();
  } catch (e) {
    ladderError = true;
  } finally {
    ladderLoading = false;
    renderBoard();
  }
}
function renderBoard() {
  if (!$('#board').classList.contains('on')) return;
  const choices = [['team', 'Team arena'], ['solo', 'Ranked 1v1'], ...Object.entries(SKINFO).map(([k, v]) => [k, v.n])],
    kind = choices.some(([k]) => k === G.boardKind) ? G.boardKind : 'team',
    skill = kind !== 'team' && kind !== 'solo',
    label = choices.find(([k]) => k === kind)[1],
    rows = ladder
      ? skill
        ? ladder.skills?.[kind] || []
        : kind === 'solo'
          ? ladder.solo || []
          : ladder.players || []
      : [];
  $('#boardtitle').textContent = label + ' leaderboard';
  if (!$('#boardchoices').children.length)
    $('#boardchoices').innerHTML = choices
      .map(([k, n]) => `<button class="chip" data-board="${k}" aria-pressed="false">${esc(n)}</button>`)
      .join('');
  for (const b of $('#boardchoices').children) b.setAttribute('aria-pressed', String(b.dataset.board === kind));
  $('#ladderhead').innerHTML =
    '<tr><th class="n">#</th><th>Pilot</th>' +
    (skill
      ? '<th class="n">Level</th><th class="n">XP</th>'
      : `<th>Tier</th><th class="n">Rating</th><th class="n hide-s">${kind === 'solo' ? 'W–L–D' : 'W–L'}</th><th class="n hide-s">K/D</th>`) +
    '</tr>';
  $('#ladder').innerHTML =
    rows
      .map((r, i) => {
        const mine = r.pid === N.pid,
          t = skill ? null : tier(r.rating);
        return (
          `<tr${mine ? ' class="me"' : ''}><td class="n">${i + 1}</td><td>${esc(r.name)}${mine ? '<span class="tag">You</span>' : ''}</td>` +
          (skill
            ? `<td class="n">${r.level}</td><td class="n">${r.xp.toLocaleString(undefined, { maximumFractionDigits: 2 })}</td>`
            : `<td><span class="tier" style="--c:${t[2]}"><i></i>${esc(t[1])}</span></td><td class="n">${Math.round(r.rating)}</td><td class="n hide-s">${r.w}–${r.l}${kind === 'solo' ? '–' + (r.draws || 0) : ''}</td><td class="n hide-s">${r.d ? (r.k / r.d).toFixed(2) : r.k}</td>`) +
          '</tr>'
        );
      })
      .join('') ||
    `<tr><td colspan="${skill ? 4 : 6}" class="note">${!ladder ? (ladderError ? 'Leaderboards are unavailable.' : 'Loading leaderboards…') : skill ? 'No pilots have earned XP in this skill yet.' : 'No pilots have completed a ranked match yet.'}</td></tr>`;
  $('#boardnote').textContent = ladderError
    ? ladder
      ? 'Showing the last update. Refresh failed; retrying automatically.'
      : 'Could not load leaderboards. Retrying automatically.'
    : !ladder
      ? 'Loading leaderboards…'
      : `Players only · ${rows.length === 300 ? 'Top 300' : rows.length + ' ranked'} · ${ladder.online} online. ` +
        (skill
          ? 'Ranked by total XP. Earn XP in this skill to appear.'
          : kind === 'solo'
            ? 'Ranked by 1v1 rating. Complete a ranked 1v1 against another player to appear.'
            : 'Ranked by team arena rating. Complete a ranked match to appear.');
}

// the team to-do board on the main menu (text set on the server, so it's written as text, never HTML)
function renderTodo(t) {
  const box = $('#todo');
  if (!box) return;
  if (!t || !t.items || !t.items.length) {
    box.hidden = true;
    return;
  }
  $('#todot').textContent = t.title || 'To-do';
  $('#todos').textContent = t.sub || '';
  const ul = $('#todol');
  ul.textContent = '';
  for (const x of t.items) {
    const li = document.createElement('li');
    li.textContent = x.t;
    if (x.done) li.className = 'done';
    ul.appendChild(li);
  }
  box.hidden = false;
}

// ---------- combat / tool mode (sectors): tool mode hands the mouse to the mining laser, combat mode to the guns
function toggleMode() {
  if (G.state !== 'match' || !G.sector || !P) return;
  G.tool = !G.tool;
  if (!G.tool && G.fish) send({ t: 'fishx' });
  sfx('step');
  centerMsg(
    G.tool ? 'Tool mode' : 'Combat mode',
    G.tool
      ? myRig()
        ? 'Click to cast · tow the hook through gas clouds'
        : 'Both mouse buttons run your mining laser'
      : S.SECTORS[G.sector].pve || S.SECTORS[G.sector].gravity
        ? 'Mouse buttons fire your guns'
        : `Weapons stay offline in ${S.SECTORS[G.sector].name}`,
    1.3,
  );
}
// nearest wreck or container worth a prompt
function hackTarget() {
  if (!G.sector || !G.wrecks || !P || !P.alive) return null;
  let best = null,
    bd = 1e9;
  for (const w of G.wrecks.values()) {
    const d = w.p.distanceTo(P.pos);
    if (d < bd) {
      bd = d;
      best = w;
    }
  }
  return best && bd <= S.HACK_R + 60 ? { w: best, d: bd } : null;
}
function tryHack() {
  if (peachFieldAction()) return;
  const t = hackTarget();
  if (!t || G.hack) return;
  if (t.w.own) return centerMsg('', 'That is your own wreck: fly through it to recover your cargo.', 2);
  if (t.d > S.HACK_R) return centerMsg('', `Get within ${S.HACK_R} m to hack it.`, 1.6);
  send({ t: 'hack', id: t.w.id });
}
function hudMode() {
  const tag = $('#modetag'),
    hint = $('#hackhint');
  if (!G.sector) {
    setT(tag, '');
    setT(hint, '');
    return;
  }
  const pve = S.SECTORS[G.sector].pve || S.SECTORS[G.sector].gravity,
    k = n => (PAD.active ? padName(BP[n]) : keyName(BK[n])),
    tool = me.fit && S.CRAFT[me.fit.tool] ? S.CRAFT[me.fit.tool].name : 'Mining laser';
  setT(
    tag,
    G.tool
      ? `Tool · ${tool} · ${k('mode')} for weapons`
      : pve
        ? `Combat · ${k('mode')} for tools`
        : `Weapons offline · ${k('mode')} for tools`,
  );
  tag.className = G.tool ? 'tool' : '';
  if (G.peach?.offer && P?.alive) {
    setT(hint, k('hack') + ' · Tag and release' + (G.peach.offer.kept ? ' · Already in hold' : ' · Hold full'));
    return;
  }
  if (G.peach?.pocket && P?.alive) {
    setT(hint, k('hack') + ' · Share pocket with Haven');
    return;
  }
  const t = G.hack ? null : hackTarget();
  setT(
    hint,
    !t
      ? ''
      : t.w.drop
        ? t.d <= S.HACK_R
          ? `${k('hack')} · Collect ${t.w.dropName || 'Loot Drop'}`
          : `${t.w.dropName || 'Loot Drop'} · get within ${S.HACK_R} m to collect`
        : t.w.own
          ? 'Fly through your wreck to recover your cargo'
          : t.d <= S.HACK_R
            ? `${k('hack')} · Hack ${t.w.cont ? 'container' : 'canister'} (${t.w.n} items)`
            : `${t.w.cont ? 'Container' : 'Canister'} · get within ${S.HACK_R} m to hack`,
  );
}
// ---------- fishing (v30): the server runs bites and fights; this shows the line, the gauges, the catch and the fish log
function myRig() {
  const it = S.CRAFT[me.fit && me.fit.tool];
  return (it && it.fx && it.fx.fish) || null;
}
const RARNAME = { junk: 'Junk', common: 'Common', uncommon: 'Uncommon', rare: 'Rare', legendary: 'Legendary' },
  RARCOL = { junk: '#93a1ad', common: '#d9e4ea', uncommon: '#69ed9b', rare: '#5fb8ff', legendary: '#ffb84d' };
const RARHINT = {
  junk: 'Something light is on the line',
  common: 'Something small is on the line',
  uncommon: 'Something lively is on the line',
  rare: 'Something strong is on the line',
  legendary: 'Something enormous is on the line',
};
function fishMsg(m) {
  const was = G.fish;
  if (!m.ph) {
    G.fish = null;
    if (P && P.fl) fishLine(P, null);
    const w = {
      snag: [
        'Line snapped',
        'The chain snagged or ran out of reach. Reverse around the obstacle before pulling harder.',
      ],
      snap: ['Line snapped', 'It got away. Ease off when the line turns red.'],
      hit: ['Line cut', 'You took a hit.'],
      far: ['Line snapped', 'You flew too far from your line.'],
      late: ['It got away', 'It wore you out. Reel in while the line is slack.'],
      gun: ['Line dropped', 'You opened fire.'],
      reel: ['', 'Line reeled in.'],
    }[m.why];
    if (w) {
      centerMsg(w[0], w[1], 2.2);
      if (m.why !== 'reel') sfx('snap');
    }
    return;
  }
  const f = G.fish && G.fish.ph === m.ph ? G.fish : { dtn: m.tn || 0 };
  Object.assign(f, {
    ph: m.ph,
    firstCatchHelp: !!m.firstCatchHelp,
    id: m.id,
    r: m.r,
    tn: m.tn,
    pg: m.pg,
    p: m.p,
    gas: !!m.gas,
    drag: !!m.drag,
    snag: !!m.snag,
    len: m.len,
    b: new T.Vector3(...m.b),
  });
  if (m.ph !== 'reel') {
    f.dtn = 0;
    f.dpg = 0;
  }
  f.tracked = !!m.tracked;
  if (G.peach && m.ph === 'wait' && !was) G.peach.offer = null;
  if (m.ph === 'bite' && (!was || was.ph !== 'bite')) {
    f.winEnd = performance.now() + Math.max(0.2, m.w) * 1000;
    f.win = Math.max(0.2, m.w);
    sfx('bite');
    G.shake = Math.max(G.shake || 0, 0.15);
  }
  if (m.ph === 'reel' && (!was || was.ph !== 'reel')) {
    f.dtn = m.tn;
    f.dpg = m.pg;
    sfx('locked');
  }
  if (m.ph === 'wait' && (!was || was.ph !== 'wait')) {
    if (m.why === 'miss') centerMsg('', 'Too slow. It swam off. Keep towing through gas.', 2);
    else if (!was) sfx('cast');
  }
  if (P) fishLine(P, f.b, m.line);
  G.fish = f;
}
// canvas gauges under the reticle (rx, ry): cast range, then the wait, the bite and the reel
function fishHUD(rx, ry, h, rg) {
  const F = G.fish;
  ctx.save();
  ctx.textAlign = 'center';
  if (!F) {
    if (rg && !G.peach?.offer && !G.peach?.pocket && !G.peach?.trail) {
      const near = G.peach?.near && P.vpos.distanceToSquared(G.peach.near.puff) <= 120 * 120;
      ctx.fillStyle = near ? '#ffcb9c' : '#bff6ff';
      const hint = near
        ? S.levelOf(me.skills?.fishing || 0) < S.FISH.haven_peachskip.l
          ? 'Peachskip dust · Fishing ' + S.FISH.haven_peachskip.l + ' to hook'
          : 'Cast ahead of the sideways dust'
        : G.sector === 'hub'
          ? 'Line stowed in the Hub · Take a gate out to cast'
          : 'Fire to cast anywhere · tow through gas clouds for bites';
      ctx.fillText(hint, rx, ry + 46, W - 32);
      if (me.bait) ctx.fillText(S.BAITS[me.bait.item].name + ' · ' + me.bait.n + '/50', rx, ry + 64, W - 32);
    }
    ctx.restore();
    return;
  }
  if (F.ph === 'retrieve') {
    ctx.fillStyle = '#bff6ff';
    ctx.fillText(F.snag ? 'Chain snagged · reverse to free it' : 'Reeling in the line', rx, ry + 46);
    ctx.fillText('Fire again to release the line', rx, ry + 64);
  } else if (F.ph === 'wait') {
    ctx.fillStyle = '#bff6ff';
    ctx.fillText(
      F.tracked
        ? 'Hook in the Peachskip’s path · watch for the bite'
        : F.snag
          ? 'Chain snagged · reverse around the obstacle'
          : F.gas
            ? F.drag
              ? 'Towing through gas · watch for a bite'
              : 'Line slack · reverse or strafe to tow the hook'
            : 'No bites in clear space · tow the hook through a gas cloud',
      rx,
      ry + 46,
    );
    ctx.fillText('Fire to reel in the empty line', rx, ry + 64);
  } else if (F.ph === 'bite') {
    const left = clamp((F.winEnd - performance.now()) / 1000 / F.win, 0, 1);
    ctx.font = '800 30px Oxanium,sans-serif';
    ctx.fillStyle = Math.sin(G.t * 30) > 0 ? '#ffd23d' : '#fff';
    ctx.shadowColor = '#000';
    ctx.shadowBlur = 8;
    ctx.fillText('BITE! HOOK!', rx, ry + 82);
    if (F.firstCatchHelp) {
      ctx.font = '12px "Chakra Petch",sans-serif';
      ctx.fillText('FIRST CATCH · EXTRA HOOK TIME', rx, ry + 116);
    }
    ctx.shadowBlur = 0;
    ctx.fillStyle = 'rgba(255,255,255,.2)';
    ctx.fillRect(rx - 80, ry + 94, 160, 4);
    ctx.fillStyle = '#ffd23d';
    ctx.fillRect(rx - 80, ry + 94, 160 * left, 4);
  } else if (F.ph === 'reel') {
    F.dtn += (F.tn - F.dtn) * 0.35;
    F.dpg += (F.pg - F.dpg) * 0.35;
    const w = 280,
      x = rx - w / 2,
      y = ry + 60,
      t = clamp(F.dtn, 0, 1);
    ctx.font = '600 13px "Chakra Petch",sans-serif';
    ctx.fillStyle = RARCOL[F.r] || '#fff';
    ctx.fillText(RARHINT[F.r] || 'Something is on the line', rx, y - 8);
    // line strain: green, amber, red; it snaps at the end
    ctx.fillStyle = 'rgba(6,9,15,.75)';
    ctx.fillRect(x - 2, y - 2, w + 4, 16);
    const g = ctx.createLinearGradient(x, 0, x + w, 0);
    g.addColorStop(0, 'rgba(95,247,166,.25)');
    g.addColorStop(0.62, 'rgba(95,247,166,.25)');
    g.addColorStop(0.72, 'rgba(255,156,62,.3)');
    g.addColorStop(0.88, 'rgba(255,56,56,.4)');
    ctx.fillStyle = g;
    ctx.fillRect(x, y, w, 12);
    ctx.fillStyle = t > 0.85 ? '#ff3838' : t > 0.62 ? '#ff9c3e' : '#5ff7a6';
    if (t > 0.85 && Math.sin(G.t * 24) < 0) ctx.fillStyle = '#fff';
    ctx.fillRect(x, y, w * t, 12);
    ctx.fillStyle = 'rgba(255,255,255,.8)';
    ctx.font = '11px "Chakra Petch",sans-serif';
    ctx.textAlign = 'left';
    ctx.fillText('LINE STRAIN', x, y + 26);
    ctx.textAlign = 'right';
    ctx.fillText(F.p > 0.55 ? 'IT IS PULLING HARD' : '', x + w, y + 26);
    // reeled in so far
    const y2 = y + 34;
    ctx.fillStyle = 'rgba(6,9,15,.75)';
    ctx.fillRect(x - 2, y2 - 2, w + 4, 10);
    ctx.fillStyle = '#5fd5ff';
    ctx.fillRect(x, y2, w * clamp(F.dpg, 0, 1), 6);
    ctx.textAlign = 'center';
    ctx.fillStyle = 'rgba(255,255,255,.75)';
    ctx.fillText(
      F.snag
        ? 'Chain snagged · release fire and reverse to free it'
        : 'Hold fire to reel · let go before the line goes red',
      rx,
      y2 + 22,
    );
  }
  ctx.restore();
}
function fishCatch(m) {
  const f = S.FISH[m.id];
  if (!f) return;
  if (G.peach) G.peach.offer = m.tag ? { tag: m.tag, kept: m.kept } : null;
  G.fish = null;
  if (P && P.fl) fishLine(P, null);
  sfx(m.junk ? 'ui' : f.r === 'legendary' || f.r === 'rare' ? 'cap' : 'kill');
  centerMsg(
    f.n,
    `${RARNAME[f.r]} · +${m.xp} Fishing XP${m.kept ? ' · in your hold' : m.junk ? ' · not worth keeping' : m.tag ? ' · hold full, ready to tag' : ' · hold full, you let it go'}${m.lvl ? ` · Fishing level ${m.lvl}!` : ''}`,
    3.2,
  );
  if (!m.kept && !m.junk && !m.tag) bigNote('Cargo hold full');
  const e = $('#fishcard');
  e.innerHTML = `${fishSprite(m.id, 72)}<div><b style="color:${RARCOL[f.r]}">${esc(f.n)}${m.first ? ' <span class="new">New</span>' : ''}</b><small>${RARNAME[f.r]} · ${S.SECTORS[f.s].name} · Fishing ${f.l}${f.r !== 'junk' ? ` · sells for ${S.fishPrice(m.id)} cr` : ''}</small><p>${esc(f.f)}</p><p class="x">${esc(f.x)}</p></div>`;
  e.classList.add('on');
  G.fcardT = performance.now() + 6500;
}
function fishCardTick() {
  const card = $('#fishcard');
  card.style.visibility = overlayOn() || topOverlay() ? 'hidden' : '';
  if (G.fcardT && performance.now() > G.fcardT) {
    G.fcardT = 0;
    card.classList.remove('on');
  }
}
// the fish log, under the Fishing skill: every creature you've landed, by sector; the rest stay as silhouettes
function fishLog() {
  const lg = me.flog || {},
    caught = key => lg[key] > 0,
    n = S.FISH_KEYS.filter(caught).length;
  return `<div class="flog"><h4>Fish log · ${n} of ${S.FISH_KEYS.length}</h4><p class="note">Craft Mk I at the Hub with 2 Ferrite plates (10 Ferrite ore). Equip it in Tool, fly to Haven and switch to tool mode. Cast in any direction, release fire and tow the hook through a gas cloud. Keep moving for bites, then press fire when you hear one. Hold to reel; release to ease strain. Dock back at the Hub to unload, then open Workshop → Hub Market → Sell to Dockbot. Pilots may pay more on the Exchange.</p><p class="note">Peachskip · Fishing 6 · Look beneath Haven overhangs for puffs of peach-colored dust. Cast ahead of the sideways hop. Tag and release the catch to follow it to a sheltered pocket you can mark for miners.</p>${[
    'haven',
    'drift',
    'rim',
  ]
    .map(sec => {
      const species = S.FISH_KEYS.filter(key => S.FISH[key].s === sec);
      return `<div class="flsec" data-fish-sector="${sec}"><span class="note">${S.SECTORS[sec].name} · ${species.filter(caught).length} of ${species.length}</span><div class="flgrid">${species
        .map(k => {
          const f = S.FISH[k],
            got = lg[k];
          return `<div class="fl${got ? '' : ' unk'}" title="${got ? esc(`${f.n} · ${RARNAME[f.r]} · caught ${got}× · ${f.f}`) : `Unknown · Fishing ${f.l}`}">${fishSprite(k, 40, !got)}<span>${got ? esc(f.n) : '???'}</span></div>`;
        })
        .join('')}</div></div>`;
    })
    .join('')}</div>`;
}
// ---------- the hacking puzzle (same generator as the server, from the seed it sent)
function P_hack_reset() {
  G.hack = null;
  const o = $('#hackov');
  if (o) o.classList.remove('on');
}
function openHack(m) {
  const pz = S.hackGen(m.seed, m.cont, m.lvl, m.stacks.length);
  G.hack = {
    id: m.id,
    pz,
    stacks: m.stacks,
    clicks: new Array(pz.w * pz.h).fill(0),
    end: performance.now() + m.time * 1000,
    total: m.time,
    cont: m.cont,
    sent: false,
  };
  G.released = true;
  for (const k in K) K[k] = false;
  unlockPointer();
  $('#hktitle').textContent = m.cont ? 'Hack container' : 'Hack wreck';
  $('#hkgo').disabled = false;
  $('#hackov').classList.add('on');
  sfx('step');
  renderHack();
}
const nmItem = k => S.NAMES2[k] || (S.CRAFT[k] && S.CRAFT[k].name) || k;
function renderHack() {
  const h = G.hack;
  if (!h) return;
  const pz = h.pz,
    seen = new Array(pz.w * pz.h).fill(false),
    on = new Set(S.hackEval(pz, h.clicks, seen)),
    A = '#3ee8d2',
    D = '#56606b';
  const g = $('#hkgrid');
  g.style.gridTemplateColumns = `repeat(${pz.w},58px)`;
  let html = '';
  for (let i = 0; i < pz.w * pz.h; i++) {
    const e = S.rot4(pz.m[i], pz.rot[i] + h.clicks[i]),
      c = seen[i] ? A : D,
      ni = pz.nodes.indexOf(i);
    let sv = '';
    for (const [b, x, y] of [
      [1, 30, 0],
      [2, 60, 30],
      [4, 30, 60],
      [8, 0, 30],
    ])
      if (e & b)
        sv += `<line x1="30" y1="30" x2="${x}" y2="${y}" stroke="${c}" stroke-width="9" stroke-linecap="square"/>`;
    sv += `<rect x="25" y="25" width="10" height="10" fill="${c}"/>`;
    if (i === pz.src) sv += `<polygon points="0,18 14,30 0,42" fill="${A}"/>`;
    if (ni >= 0)
      sv += `<circle cx="30" cy="30" r="15" fill="${on.has(ni) ? A : '#1d2631'}" stroke="${on.has(ni) ? A : '#8e9aa6'}" stroke-width="2"/><text x="30" y="36" text-anchor="middle" font-size="16" font-family="Oxanium,sans-serif" fill="${on.has(ni) ? '#071016' : '#e9eff1'}">${ni + 1}</text>`;
    html += `<button data-hk="${i}" aria-label="Tile ${i + 1}"><svg viewBox="0 0 60 60">${sv}</svg></button>`;
  }
  g.innerHTML = html;
  $('#hklegend').innerHTML = pz.nodes
    .map((c, ni) => {
      const st = h.stacks
        .filter((s0, si) => S.hackNodeOf(pz, si) === ni)
        .map(([k, n]) => `${n} ${nmItem(k)}`)
        .join(' + ');
      return `<span class="${on.has(ni) ? 'on' : ''}"><b>${ni + 1}</b> ${st}</span>`;
    })
    .join('');
}
function hackTick() {
  const h = G.hack,
    left = Math.max(0, (h.end - performance.now()) / 1000);
  setT($('#hktime'), `${Math.ceil(left)} s left`);
  $('#hkbar').style.width = (left / h.total) * 100 + '%';
  if (left <= 0) submitHack();
}
function submitHack() {
  const h = G.hack;
  if (!h || h.sent) return;
  h.sent = true;
  $('#hkgo').disabled = true;
  send({ t: 'hackdone', clicks: h.clicks });
}
function abortHack() {
  if (!G.hack) return;
  send({ t: 'hackx' });
  P_hack_reset();
}
function hackResult(m) {
  const was = !!G.hack;
  P_hack_reset();
  const list = o =>
    Object.entries(o || {})
      .map(([k, n]) => `${n} ${nmItem(k)}`)
      .join(', ');
  if (m.stop) {
    if (m.stop === 'hit') centerMsg('Hack interrupted', 'You took a hit. Nothing was lost.', 2.4);
    else if (m.stop === 'moved') centerMsg('Hack dropped', 'You drifted out of range.', 2);
    else if (m.stop === 'gone') centerMsg('Hack dropped', 'The loot is gone.', 2);
    return;
  }
  if (m.ok)
    centerMsg(
      'Hack complete',
      `Extracted ${list(m.got) || 'nothing'}${m.full ? ' · cargo hold full' : ''} · +${m.xp} Hacking XP${m.lvl ? ` · Hacking level ${m.lvl}!` : ''}`,
      3.5,
    );
  else
    centerMsg(
      'Hack failed',
      `${m.late ? 'Out of time. ' : ''}${list(m.lost) || 'Nothing'} burned up · +${m.xp} Hacking XP`,
      3.5,
    );
  if (m.ok && m.full) bigNote('Cargo hold full');
  sfx(m.ok ? 'cap' : 'lost');
}

// First outing is inferred from real inventory and collection progress; no client-side rewards.
function firstOuting() {
  const v = me.vault || {},
    c = me.cargo || {},
    f = me.fit || {},
    seen = S.FISH_KEYS.some(k => (me.flog || {})[k] > 0),
    rig = f.tool && S.CRAFT[f.tool]?.fam === 'rig',
    own = Object.keys(v).some(k => v[k] && S.CRAFT[k]?.fam === 'rig');
  if (me.project && !me.project.done && me.project.selected) {
    const d = S.PROJECTS[me.project.selected],
      p = me.project;
    return {
      title: d.name,
      text:
        d.text +
        ' ' +
        Object.entries(d.needs)
          .map(([k, n]) => Math.min(n, p.count[k] || 0) + '/' + n)
          .join(' · '),
    };
  }
  if (seen)
    return {
      title: me.project && !me.project.done ? 'Earn your first ship license' : 'Choose your next outing',
      text:
        me.project && !me.project.done
          ? 'Open Your first ship license below. Pin a project, try a flight style, and earn your choice of Interceptor or Frigate.'
          : 'Mine in Haven or start in Solara Belt (Lv 1–10). The Drift has pirates. Black Rim has Hunters (Lv 50–60 PvE). You keep your cargo on death.',
      done: true,
    };
  if (rig)
    return {
      destination: 'haven',
      title: 'Catch your first space fish',
      text:
        G.sector === 'haven'
          ? `Use ${keyName(BK.mode)} for tools. Cast into a gas cloud, release fire, then reverse or strafe until the line is taut. Keep towing for bites. Click on a bite; hold to reel, release before strain turns red.`
          : 'Follow the green Haven route around the station to the gate. In tool mode, cast and tow your hook through a gas cloud. A stationary hook gets no bites.',
    };
  if (own)
    return {
      title: 'Fit your fishing rig',
      text: 'Dock at the Hub, open Workshop → Equip and select your Fishing Rig in the Tool slot.',
      tab: 'equip',
    };
  if ((v.plate || 0) >= 2)
    return {
      title: 'Build your first fishing rig',
      text: 'Dock at the Hub and open Workshop → Craft. Use 2 Ferrite plates to make your Fishing Rig.',
      tab: 'craft',
    };
  const platesNeeded = Math.max(0, 2 - (v.plate || 0));
  if ((v.ferrite || 0) >= platesNeeded * 5)
    return {
      title: 'Refine your first plates',
      text: `Once docked at the Hub, refine ${platesNeeded * 5} Ferrite into ${platesNeeded} plate${platesNeeded === 1 ? '' : 's'}, then craft a Fishing Rig.`,
      tab: 'refine',
    };
  if ((c.ferrite || 0) + (v.ferrite || 0) + (v.plate || 0) * 5 >= 10)
    return {
      title: 'Bring your ore home',
      text:
        (G.sector === 'hub' ? '' : 'Take the gate to the Hub. ') +
        'Approach anywhere above the Hub ring. Level your ship, lower the gear and slow below 12 m/s. Cargo unloads once secured.',
    };
  return {
    destination: 'haven',
    title: 'Your first outing: 10 Ferrite',
    text:
      G.sector === 'haven'
        ? `Mine a gray asteroid in tool mode. ${Math.min(10, (c.ferrite || 0) + (v.ferrite || 0) + (v.plate || 0) * 5)}/10 Ferrite collected. Your first fishing rig needs just 10 ore.`
        : `Press ${keyName(BK.thrUp)} to throttle up. Follow the green Haven route around the station; ${keyName(BK.boost)} boosts without limit in the Hub. Mine 10 Ferrite in Haven, then return to build your fishing rig.`,
  };
}
function renderJourney() {
  const j = firstOuting(),
    first = !me.tutDone && !inSector();
  $('#journeytitle').textContent = first ? 'Take your first flight' : j.title;
  $('#journeytext').textContent = first
    ? 'Learn to steer, stop and shoot in five short steps. Or explore the safe Hub now.'
    : j.text;
  const b = $('#journeyaction');
  b.hidden = first || !j.tab;
  b.disabled = !dockedAtHub();
  const tab = { equip: 'Equip', craft: 'Craft', refine: 'Refine' }[j.tab] || 'Storage';
  b.textContent = (b.disabled ? 'Dock at Hub for ' : '') + 'Workshop → ' + tab;
}
function journeyHUD() {
  const e = $('#journeyhud'),
    j = firstOuting(),
    on =
      !!G.sector &&
      (!S.SECTORS[G.sector].pve || !!me.project?.selected) &&
      !j.done &&
      !G.released &&
      !G.fish &&
      !G.race &&
      !topOverlay() &&
      !overlayOn();
  e.classList.toggle('on', on);
  if (on) {
    const text = j.title + '|' + j.text;
    if (e._s !== text) {
      e._s = text;
      e.innerHTML = `<b>${esc(j.title)}</b><small>${esc(j.text)}</small>`;
    }
  }
}
function targetHUD() {
  const e = $('#targetcard'),
    s = P && P.tgt,
    on = !!s && s.alive && G.mode !== 'tut' && !G.released;
  e.classList.toggle('on', on);
  if (!on) return;
  const th = Math.round(S.through(P.lo.wep, s.lo.shd) * 100),
    th2 = Math.round(S.through(P.lo.wep2, s.lo.shd) * 100),
    text = s.name + '|' + s.lo.shd + '|' + th + '|' + th2;
  if (e._s !== text) {
    e._s = text;
    e.innerHTML = `<b>${esc(s.name)} · ${s.npcKind === 'dreadnought' ? 'Capital ship' : s.npcKind === 'guardian' ? 'Hub patrol' : s.npcKind === 'civilian' ? 'Civilian' : s.human ? 'Pilot' : 'AI'}</b><span>${esc(S.SHIELDS[s.lo.shd].name)}</span><small>Damage through shield: ${th}% primary · ${th2}% secondary</small>`;
  }
}
function stationTab(id, opening = false, compare = null) {
  const ids = ['craft', 'equip', 'refine', 'vault', 'sell', 'post'];
  if (id === 'post' && dockedAtHub()) {
    const entering = opening || G.stab !== 'post';
    if (entering) resetPostListings();
    if (compare) {
      setExchangeView(compare.side === 'buy' ? 'browse' : 'sell');
      $('#book-item').value = compare.item;
      $('#book-filters').open = true;
    }
    if (entering || Date.now() - (G.postRead || 0) > 15000) requestPostBook();
  }
  G.stab = ids.includes(id) ? id : 'craft';
  for (const b of $$('[data-stab]')) {
    const on = b.dataset.stab === G.stab;
    b.setAttribute('aria-selected', String(on));
    b.tabIndex = on ? 0 : -1;
  }
  for (const p of $$('[data-stpane]')) p.hidden = p.dataset.stpane !== G.stab;
  if (G.stab === 'sell' && dockedAtHub()) dockMarket.sync();
  else dockMarket.leave();
}
document.addEventListener('keydown', e => {
  const tab = e.target.closest('[data-stab]');
  if (!tab || !['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)) return;
  e.preventDefault();
  const tabs = $$('[data-stab]'),
    i = tabs.indexOf(tab),
    n =
      e.key === 'Home'
        ? 0
        : e.key === 'End'
          ? tabs.length - 1
          : (i + (e.key === 'ArrowRight' ? 1 : -1) + tabs.length) % tabs.length;
  stationTab(tabs[n].dataset.stab);
  tabs[n].focus();
});
