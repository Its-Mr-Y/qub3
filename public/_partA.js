'use strict';
const T = THREE,
  S = QUB3;
// QUB3's palettes and canvas art were authored for r149's unmanaged, linear-output
// pipeline. Keep those numeric colors intact instead of applying a new sRGB curve.
T.ColorManagement.enabled = false;
const LIGHT_SCALE = Math.PI; // r155 removed this factor from legacy light intensities.
const $ = s => document.querySelector(s),
  $$ = s => [...document.querySelectorAll(s)];
const {
  SKILLS,
  SHIPSKILL,
  STEP,
  clamp,
  lerp,
  DT,
  DTNAME,
  HULLS,
  WEAPONS,
  SHIELDS,
  PAINTS,
  TIERS,
  tier,
  VOX,
  GUNS,
  GUNS2,
  RING,
  ARENA,
  MODES,
  BEACONS,
  BEACON_R,
  PRICES,
  UPGRADES,
  UP_MAX,
  COUNTDOWN,
} = S;
const rnd = (a, b) => a + Math.random() * (b - a),
  pick = a => a[Math.floor(Math.random() * a.length)];
const esc = s =>
  String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
const store = {
  get(k, d) {
    try {
      const v = localStorage.getItem(k);
      return v ? JSON.parse(v) : d;
    } catch (e) {
      return d;
    }
  },
  set(k, v) {
    try {
      localStorage.setItem(k, JSON.stringify(v));
    } catch (e) {}
  },
};
const ALLYC = '#3ee8d2',
  ENEMYC = '#ff5a4c',
  LOCKC = '#ff2e2e';

// ---------- local profile (the server keeps the real one)
const me = Object.assign(
  {
    callsign: '',
    rating: 1100,
    w: 0,
    l: 0,
    d: 0,
    kills: 0,
    deaths: 0,
    matches: 0,
    credits: 0,
    owned: { hull: [], wep: ['laser'], shd: ['adaptive'] },
    up: {},
    picked: false,
  },
  store.get('qub3_me', {}),
);
me.lo = S.cleanLo(me.lo);
me.up = S.cleanUp(me.up);
me.set = Object.assign(
  {
    sens: 1,
    inv: false,
    showControls: true,
    mode: 'any',
    master: me.set && me.set.vol !== undefined ? me.set.vol : 0.8,
    sfx: 1,
    eng: 1,
    music: 0.65,
    bgMute: true,
    scale: 1,
    fpsCap: 0,
    aa: true,
    quality: 'high',
    visuals: true,
    fov: 70,
    showFps: false,
    dynRes: false,
    padSens: 1,
    padDead: 0.15,
    padInv: false,
    padSwap: false,
    rumble: true,
    cockpit: false,
    cockpitContrast: true,
    vr: false,
    binds: {},
  },
  me.set || {},
);
const saveMe = () => store.set('qub3_me', me);
function applyProf(p, quiet) {
  if (!p) return;
  if (p.skills) applySkills(p.skills, quiet);
  for (const k of [
    'callsign',
    'named',
    'tutDone',
    'tutOffer',
    'rating',
    'w',
    'l',
    'd',
    'kills',
    'deaths',
    'matches',
    'credits',
    'owned',
    'picked',
    'vault',
    'cargo',
    'fit',
    'mounts',
    'flog',
    'project',
    'projectRewards',
    'solo',
    'cosmetics',
    'equippedLivery',
    'skillLiveries',
    'finishes',
    'bait',
    'tradeSeq',
    'wreckTrip',
    'lastRimLoss',
  ])
    if (p[k] !== undefined) me[k] = p[k];
  if (p.lo) me.lo = S.cleanLo(p.lo);
  if (p.up) me.up = S.cleanUp(p.up);
  saveMe();
}
// ---------- renderer and static world
let cv = $('#gl');
const hc = $('#hud2d'),
  ctx = hc.getContext('2d');
// graphics presets; the first run picks one from the GPU and CPU it finds
const PRESETS = {
  low: { scale: 0.7, aa: false, quality: 'low', dynRes: true, fpsCap: 60 },
  medium: { scale: 0.9, aa: false, quality: 'medium', dynRes: true, fpsCap: 0 },
  high: { scale: 1, aa: true, quality: 'high', dynRes: false, fpsCap: 0 },
};
function detectGPU() {
  try {
    const c = document.createElement('canvas'),
      gl = c.getContext('webgl2');
    if (!gl) return { tier: 'low', name: 'No WebGL 2' };
    const ext = gl.getExtension('WEBGL_debug_renderer_info'),
      name = String(ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER));
    const lose = gl.getExtension('WEBGL_lose_context');
    if (lose) lose.loseContext();
    const n = name.toLowerCase();
    let tier = 'high';
    if (
      /swiftshader|llvmpipe|softpipe|software|basic render|gma|intel\(r\) hd graphics|\bhd graphics|mali|adreno|powervr|radeon\(tm\) r[2-7]|radeon hd|geforce gt |geforce gtx [4-6]\d\d\b|geforce [2-9]\d\d[a-z]*\b|quadro [km]/.test(
        n,
      )
    )
      tier = 'low';
    else if (
      /uhd graphics|iris|intel|radeon\(tm\) graphics|radeon graphics|vega|gtx (7|9|10)\d\d|gtx 16|rx [45]\d\d|mx\s?\d{3}/.test(
        n,
      )
    )
      tier = 'medium';
    const cores = navigator.hardwareConcurrency || 4,
      mem = navigator.deviceMemory || 8;
    if ((cores <= 2 || mem <= 4) && tier !== 'low') tier = tier === 'high' ? 'medium' : 'low';
    return { tier, name };
  } catch (e) {
    return { tier: 'medium', name: 'unknown' };
  }
}
if (!me.set.preset) {
  const d = detectGPU();
  me.set.preset = d.tier;
  me.set.gpu = d.name;
  Object.assign(me.set, PRESETS[d.tier]);
  saveMe();
}
const AA_BOOT = me.set.aa !== false;
// WebGL remains the default. The URL makes experimental selection explicit and reversible.
const ALLOW_WEBGPU = false; // enabled only by a local debug build with --experimental-webgpu
const rendererChoice = ALLOW_WEBGPU ? new URLSearchParams(location.search).get('renderer') : null;
const RENDERER = {
  requested: ['webgpu', 'webgpu-webgl'].includes(rendererChoice) ? rendererChoice : 'webgl',
  active: 'unavailable',
  fallback: '',
  adapter: null,
};
let R = null;
if (RENDERER.requested !== 'webgl') {
  try {
    const { WebGPURenderer } = await import(THREE_VENDOR + 'three.webgpu.js');
    R = new WebGPURenderer({
      canvas: cv,
      antialias: AA_BOOT,
      powerPreference: 'high-performance',
      forceWebGL: RENDERER.requested === 'webgpu-webgl',
    });
    await R.init();
    R.info.autoReset = false;
    RENDERER.active = R.backend.isWebGPUBackend ? 'webgpu' : 'webgl2-fallback';
    if (RENDERER.requested === 'webgpu' && RENDERER.active !== 'webgpu')
      RENDERER.fallback = 'WebGPU is unavailable on this browser or device.';
    const info = R.backend.device?.adapterInfo;
    if (info)
      RENDERER.adapter = {
        vendor: info.vendor,
        architecture: info.architecture,
        device: info.device,
        description: info.description,
      };
  } catch (e) {
    RENDERER.fallback = 'WebGPU could not start; using WebGL.';
    console.warn('QUB3 WebGPU initialization failed:', e);
    try {
      R?.dispose();
    } catch {}
    R = null;
    // A canvas cannot switch context types after a failed GPU initialization.
    const replacement = cv.cloneNode(false);
    cv.replaceWith(replacement);
    cv = replacement;
  }
}
if (!R)
  try {
    R = new T.WebGLRenderer({ canvas: cv, antialias: AA_BOOT, powerPreference: 'high-performance' });
    RENDERER.active = 'webgl';
  } catch (e) {
    R = null;
  }
if (R) {
  R.outputColorSpace = T.LinearSRGBColorSpace;
  R.toneMapping = T.NoToneMapping;
}
const scene = new T.Scene();
scene.fog = new T.FogExp2(0x0a0e1c, 0.00052);
const cam = new T.PerspectiveCamera(50, 1, 0.5, 12000);
scene.add(new T.HemisphereLight(0x9cc0ff, 0x3a2430, 0.8 * LIGHT_SCALE));
const sun = new T.DirectionalLight(0xffe4c4, 1.15 * LIGHT_SCALE);
sun.position.set(0.6, 0.7, -0.4);
scene.add(sun);
scene.add(new T.AmbientLight(0x30384a, 0.6 * LIGHT_SCALE));
let W = innerWidth,
  H = innerHeight,
  DPR = Math.min(devicePixelRatio || 1, 1.75);
let HDPR = 1;
function radTex() {
  const c = document.createElement('canvas');
  c.width = c.height = 64;
  const x = c.getContext('2d');
  const g = x.createRadialGradient(32, 32, 0, 32, 32, 32);
  g.addColorStop(0, 'rgba(255,255,255,1)');
  g.addColorStop(0.25, 'rgba(255,255,255,.5)');
  g.addColorStop(1, 'rgba(255,255,255,0)');
  x.fillStyle = g;
  x.fillRect(0, 0, 64, 64);
  return new T.CanvasTexture(c);
}
const GLOW = radTex();
// Independent additive stars: two turns per hour around a gently tilted axis.
// Project at the far plane using camera rotation only, with no translation/parallax.
const STARBOX = new T.Mesh(
  new T.SphereGeometry(1, 64, 32),
  new T.ShaderMaterial({
    side: T.BackSide,
    depthWrite: false,
    depthTest: true,
    blending: T.AdditiveBlending,
    fog: false,
    toneMapped: false,
    uniforms: { starMap: { value: null }, angle: { value: 0 }, brightness: { value: 0.85 } },
    vertexShader: `varying vec2 vUv;uniform float angle;
 void main(){vUv=uv;vec3 axis=normalize(vec3(.2,1.,.12));float c=cos(angle),s=sin(angle);
 vec3 p=position*c+cross(axis,position)*s+axis*dot(axis,position)*(1.-c);
 vec4 clip=projectionMatrix*vec4(mat3(viewMatrix)*p,1.);gl_Position=clip.xyww;}`,
    fragmentShader: `varying vec2 vUv;uniform sampler2D starMap;uniform float brightness;
 void main(){gl_FragColor=vec4(texture2D(starMap,vUv).rgb*brightness,1.);}`,
  }),
);
STARBOX.name = 'Rotating starbox';
STARBOX.visible = false;
STARBOX.frustumCulled = false;
STARBOX.renderOrder = -10000;
STARBOX.material.userData.visualBloom = true;
STARBOX.onBeforeRender = () => {
  STARBOX.material.uniforms.angle.value = ((performance.now() % 1800000) / 1800000) * Math.PI * 2;
};
scene.add(STARBOX);
new T.TextureLoader().load(
  '/media/qub3-starbox-v1.png',
  texture => {
    texture.colorSpace = T.NoColorSpace;
    texture.wrapS = T.RepeatWrapping;
    STARBOX.material.uniforms.starMap.value = texture;
    STARBOX.visible = true;
  },
  undefined,
  () => console.warn('Rotating starbox could not load.'),
);
const PANORAMAS = {
  'hub': 'qub3-skybox-4-b9d05f58.jpg',
  'haven': 'qub3-skybox-1-starless-d0aab598.jpg',
  'drift': 'qub3-skybox-3-unsmooth-315aa31f.jpg',
  'rim': 'qub3-skybox-5-starless-5722bc71.jpg',
};
let requestedPanorama = null;
let panorama = null;
function selectPanorama(file) {
  if (requestedPanorama === file) return;
  requestedPanorama = file;
  scene.background = null;
  panorama?.dispose();
  panorama = null;
  new T.TextureLoader().load(
    '/media/' + file,
    texture => {
      if (requestedPanorama !== file || panorama) {
        texture.dispose();
        return;
      }
      // Cap the cube target that Three derives from the panorama height.
      if (texture.image.height > 2048) {
        const image = document.createElement('canvas');
        image.height = 2048;
        image.width = Math.round((texture.image.width * image.height) / texture.image.height);
        image.getContext('2d').drawImage(texture.image, 0, 0, image.width, image.height);
        texture.image = image;
        texture.needsUpdate = true;
      }
      texture.mapping = T.EquirectangularReflectionMapping;
      // Preserve the artwork's display values in QUB3's unmanaged linear-output renderer.
      texture.colorSpace = T.NoColorSpace;
      texture.name = file;
      scene.background = panorama = texture;
    },
    undefined,
    () => {
      if (requestedPanorama === file && !panorama) requestedPanorama = null;
      console.warn('Panorama could not load:', file);
    },
  );
}
selectPanorama(PANORAMAS.hub);
// each sector has its own sky: Black Rim sits under a dim red star
function sectorLook(name) {
  const looks = {
      hub: { fog: 0x091523, sun: 0xd5edff, i: 1.25 },
      haven: { fog: 0x08191a, sun: 0xffe6af, i: 1.2 },
      drift: { fog: 0x21130c, sun: 0xffbd78, i: 1.15 },
      rim: { fog: 0x170909, sun: 0xff7a5a, i: 0.85 },
    },
    v = looks[name] || { fog: 0x0a0e1c, sun: 0xffe4c4, i: 1.15 };
  scene.fog.color.setHex(v.fog);
  sun.color.setHex(v.sun);
  sun.intensity = v.i * LIGHT_SCALE;
  selectPanorama(PANORAMAS[name] || PANORAMAS.hub);
}
const FACES = [
  [1, 0, 0],
  [-1, 0, 0],
  [0, 1, 0],
  [0, -1, 0],
  [0, 0, 1],
  [0, 0, -1],
].map(n => {
  const u = n[0] ? [0, 1, 0] : [1, 0, 0];
  return { n, u, w: [n[1] * u[2] - n[2] * u[1], n[2] * u[0] - n[0] * u[2], n[0] * u[1] - n[1] * u[0]] };
});
const CORN = [
    [-1, -1],
    [1, -1],
    [1, 1],
    [-1, 1],
  ],
  TRI = [0, 1, 2, 0, 2, 3],
  key = (x, y, z) => x + ',' + y + ',' + z;
function voxGeo(list, s, solid, mat, ao = false) {
  const vis = [];
  for (const v of list)
    for (let f = 0; f < 6; f++) {
      const n = FACES[f].n;
      if (!solid.has(key(v[0] + n[0], v[1] + n[1], v[2] + n[2]))) vis.push(v, f);
    }
  const nf = vis.length / 2,
    P = new Float32Array(nf * 18),
    N = new Float32Array(nf * 18),
    C = new Float32Array(nf * 18),
    AO = ao ? new Float32Array(nf * 6) : null;
  let o = 0;
  for (let i = 0; i < vis.length; i += 2) {
    const v = vis[i],
      F = FACES[vis[i + 1]],
      n = F.n,
      u = F.u,
      w = F.w,
      cx = v[0] + n[0] * 0.5,
      cy = v[1] + n[1] * 0.5,
      cz = v[2] + n[2] * 0.5;
    for (let t = 0; t < 6; t++) {
      const cc = CORN[TRI[t]],
        ka = cc[0] * 0.5,
        kc = cc[1] * 0.5;
      let px = (cx + u[0] * ka + w[0] * kc) * s,
        py = (cy + u[1] * ka + w[1] * kc) * s,
        pz = (cz + u[2] * ka + w[2] * kc) * s;
      if (mat) {
        const e = mat.elements,
          X = px,
          Y = py,
          Z = pz;
        px = e[0] * X + e[4] * Y + e[8] * Z + e[12];
        py = e[1] * X + e[5] * Y + e[9] * Z + e[13];
        pz = e[2] * X + e[6] * Y + e[10] * Z + e[14];
      }
      P[o] = px;
      P[o + 1] = py;
      P[o + 2] = pz;
      if (mat) {
        const e = mat.elements;
        N[o] = e[0] * n[0] + e[4] * n[1] + e[8] * n[2];
        N[o + 1] = e[1] * n[0] + e[5] * n[1] + e[9] * n[2];
        N[o + 2] = e[2] * n[0] + e[6] * n[1] + e[10] * n[2];
      } else {
        N[o] = n[0];
        N[o + 1] = n[1];
        N[o + 2] = n[2];
      }
      if (AO) {
        const occupied = (a, b) =>
            +solid.has(
              key(
                v[0] + n[0] + u[0] * a + w[0] * b,
                v[1] + n[1] + u[1] * a + w[1] * b,
                v[2] + n[2] + u[2] * a + w[2] * b,
              ),
            ),
          a = occupied(cc[0], 0),
          b = occupied(0, cc[1]);
        AO[o / 3] = (a && b ? 3 : a + b + occupied(cc[0], cc[1])) / 3;
      }
      C[o] = v[3];
      C[o + 1] = v[4];
      C[o + 2] = v[5];
      o += 3;
    }
  }
  return { P, N, C, AO };
}
function geoOf(parts) {
  let n = 0;
  for (const p of parts) n += p.P.length;
  const P = new Float32Array(n),
    N = new Float32Array(n),
    C = new Float32Array(n);
  let o = 0;
  for (const p of parts) {
    P.set(p.P, o);
    N.set(p.N, o);
    C.set(p.C, o);
    o += p.P.length;
  }
  const g = new T.BufferGeometry();
  g.setAttribute('position', new T.BufferAttribute(P, 3));
  g.setAttribute('normal', new T.BufferAttribute(N, 3));
  g.setAttribute('color', new T.BufferAttribute(C, 3));
  g.computeBoundingSphere();
  return g;
}
const MAT_BODY = new T.MeshLambertMaterial({ vertexColors: true }),
  MAT_GLOW = new T.MeshBasicMaterial({ vertexColors: true });
const MAT_CLOAK = new T.MeshBasicMaterial({
  color: 0x9fd8ff,
  transparent: true,
  opacity: 0.16,
  blending: T.AdditiveBlending,
  depthWrite: false,
});
function turretMesh(teamHex, ally) {
  const g = new T.Group(),
    c = new T.Color(teamHex),
    m = new T.MeshLambertMaterial({ color: 0x6b7280 }),
    gl = new T.MeshBasicMaterial({ color: c });
  const base = new T.Mesh(new T.BoxGeometry(3.2, 1.2, 3.2), m),
    head = new T.Group(),
    core = new T.Mesh(new T.BoxGeometry(1.8, 1.4, 1.8), gl),
    bar = new T.Mesh(new T.BoxGeometry(0.5, 0.5, 3.2), m);
  bar.position.z = 1.8; // Object3D.lookAt points +z at the target
  head.add(core, bar);
  head.position.y = 1.3;
  g.add(base, head);
  const leg = new T.BoxGeometry(0.5, 0.5, 2.4);
  for (const [x, z] of [
    [1.6, 1.6],
    [-1.6, 1.6],
    [1.6, -1.6],
    [-1.6, -1.6],
  ]) {
    const l = new T.Mesh(leg, m);
    l.position.set(x, -0.9, z);
    l.lookAt(0, -2.5, 0);
    g.add(l);
  }
  // allies see the repair field
  if (ally) {
    const f = new T.Mesh(
      new T.SphereGeometry(S.TUR_HR, 24, 16),
      new T.MeshBasicMaterial({
        color: 0x6dffa0,
        transparent: true,
        opacity: 0.045,
        depthWrite: false,
        side: T.BackSide,
      }),
    );
    g.add(f);
  }
  g.userData = { head, mats: [m, gl] };
  return g;
}
const hsh = (x, y, z) => ((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) >>> 0;
{
  const V = 1.5,
    Rr = 54,
    rr = 8.4,
    body = [],
    glow = [],
    solid = new Set(),
    cells = [];
  for (let x = -64; x <= 64; x++)
    for (let z = -64; z <= 64; z++)
      for (let y = -9; y <= 9; y++) {
        const q = Math.hypot(x, z) - Rr;
        if (q * q + y * y < rr * rr) {
          solid.add(key(x, y, z));
          cells.push([x, y, z]);
        }
      }
  for (const [x, y, z] of cells) {
    const a = Math.atan2(z, x),
      seg = Math.floor(((a + Math.PI) / (Math.PI * 2)) * 36),
      out = Math.hypot(x, z) > Rr + 6,
      edge = Math.floor(((a + Math.PI) / (Math.PI * 2)) * 36 * 8) % 8 === 0;
    if (y === 0 && out && seg % 3 === 0) glow.push([x, y, z, 1, 0.7, 0.35]);
    else if (Math.abs(y) >= 7 && seg % 6 === 1) glow.push([x, y, z, 0.25, 0.9, 0.85]);
    else {
      const j = 0.85 + (hsh(x, y, z) % 7) * 0.04,
        k = edge ? 0.62 : seg % 2 ? 0.9 : 1;
      body.push([x, y, z, 0.33 * j * k, 0.36 * j * k, 0.42 * j * k]);
    }
  }
  scene.add(new T.Mesh(geoOf([voxGeo(body, V, solid)]), MAT_BODY));
  scene.add(new T.Mesh(geoOf([voxGeo(glow, V, solid)]), MAT_GLOW));
}
// v26: voxel bodies are 1.5 m cubes. Meshes are indexed quads (4 corners a face) and face tests use the body's own cube index.
const VK = S.vkey,
  _rc = [0, 0, 0];
function quads(cells, s, solid, o) {
  const B = { P: [], N: [], C: [] },
    L = { P: [], N: [], C: [] };
  for (const c of cells) {
    const A = c[6] ? L : B;
    for (let f = 0; f < 6; f++) {
      const F = FACES[f],
        n = F.n;
      if (solid(c[0] + n[0], c[1] + n[1], c[2] + n[2])) continue;
      const u = F.u,
        w = F.w,
        cx = c[0] + n[0] * 0.5,
        cy = c[1] + n[1] * 0.5,
        cz = c[2] + n[2] * 0.5;
      for (const cc of CORN) {
        A.P.push(
          (cx + (u[0] * cc[0] + w[0] * cc[1]) * 0.5) * s + o,
          (cy + (u[1] * cc[0] + w[1] * cc[1]) * 0.5) * s + o,
          (cz + (u[2] * cc[0] + w[2] * cc[1]) * 0.5) * s + o,
        );
        A.N.push(n[0], n[1], n[2]);
        A.C.push(c[3], c[4], c[5]);
      }
    }
  }
  const mk = A => {
    const nq = A.P.length / 12;
    if (!nq) return null;
    const I = new (nq * 4 > 65535 ? Uint32Array : Uint16Array)(nq * 6);
    for (let q = 0; q < nq; q++) {
      const b = q * 4,
        j = q * 6;
      I[j] = b;
      I[j + 1] = b + 1;
      I[j + 2] = b + 2;
      I[j + 3] = b;
      I[j + 4] = b + 2;
      I[j + 5] = b + 3;
    }
    const g = new T.BufferGeometry();
    g.setAttribute('position', new T.Float32BufferAttribute(A.P, 3));
    g.setAttribute('normal', new T.Float32BufferAttribute(A.N, 3));
    g.setAttribute('color', new T.Float32BufferAttribute(A.C, 3));
    g.setIndex(new T.BufferAttribute(I, 1));
    g.computeBoundingSphere();
    return g;
  };
  return { body: mk(B), glow: mk(L) };
}
function addQuads(grp, q) {
  if (q.body) {
    const m = new T.Mesh(q.body, MAT_BODY);
    m.userData.visualSurface = true;
    grp.add(m);
  }
  if (q.glow) grp.add(new T.Mesh(q.glow, MAT_GLOW));
  return grp;
}
const dropGrp = g => {
  if (!g) return;
  if (g.parent) g.parent.remove(g);
  g.traverse(o => o.geometry && o.geometry.dispose());
};
const bodySolid = (a, g) => (x, y, z) => {
  const vi = a.idx.get(VK(x, y, z));
  return vi !== undefined && !(g && g.has(vi));
};
const TINT = [
  [0.36, 0.33, 0.31],
  [0.3, 0.31, 0.34],
  [0.42, 0.36, 0.3],
  [0.26, 0.27, 0.3],
];
let rocks = [],
  rockGroup = null;
function syncLocalHubRocks() {
  G.hubSeconds = G.sector === 'hub' ? srvNow() / 1000 : null;
  if (G.hubSeconds !== null) S.syncHubDiscs(rocks, G.hubSeconds);
}
// ranked arena: static voxel cover rocks (no ore), plus the derelict capital ship under the ring.
// The same shapes the server collides with, so tunnels and hollows can be flown through.
function buildRocks(seed, training = false) {
  if (rockGroup) {
    scene.remove(rockGroup);
    rockGroup.traverse(o => o.geometry && o.geometry.dispose());
  }
  rockGroup = new T.Group();
  scene.add(rockGroup);
  rocks = training ? [] : S.genArena(seed);
  for (const a of rocks) {
    if (a.hulk) {
      hulkBuild(a, rockGroup);
      continue;
    }
    const base = TINT[a.tint],
      cells = [];
    for (let i = 0; i < a.n; i++) {
      const x = a.vox[i * 4],
        y = a.vox[i * 4 + 1],
        z = a.vox[i * 4 + 2],
        j = 0.8 + (hsh(x, y, z) % 9) * 0.045,
        dk = hsh(x + 3, y - 5, z) % 23 === 0 ? 0.72 : 1;
      cells.push([x, y, z, base[0] * j * dk, base[1] * j * dk, base[2] * j * dk, 0]);
    }
    const g = addQuads(new T.Group(), quads(cells, S.AST_V, bodySolid(a, null), 0));
    g.position.copy(a.c);
    rockGroup.add(g);
  }
}
// ---------- sectors: mineable voxel asteroids and the station hub
let havenGroup = null;
const ORE_GLOW = { 1: [0.25, 0.95, 0.88], 2: [1, 0.55, 0.2], 3: [0.72, 0.35, 1] },
  ORE_HEX = { 0: 0x9a8f84, 1: 0x5ff7e6, 2: 0xff8c33, 3: 0xb45cff };
const AST_COL = [
  [0.46, 0.43, 0.4],
  [0.5, 0.44, 0.38],
  [0.4, 0.42, 0.45],
  [0.47, 0.47, 0.43],
];
// Near rocks draw fine meshes in chunks of 16 cubes a side, so mining a cube rebuilds one chunk, not the rock. Far rocks draw
// one coarse mesh of 3 m blocks (a block shows when 3 of its 8 cubes are left), the same size and cost as before v26.
// Fine chunks are built when a rock comes near (a few a frame) and dropped again once it's well out of range.
const RSTAT = { chunks: 0, ms: 0, max: 0, coarse: 0, cms: 0 },
  RCH = 4,
  rockLod = () => (me.set.quality === 'low' ? 320 : me.set.quality === 'medium' ? 560 : 820);
const chKey = (x, y, z) => ((x >> RCH) + 8) * 289 + ((y >> RCH) + 8) * 17 + ((z >> RCH) + 8);
function rockCell(a, vi) {
  const x = a.vox[vi * 4],
    y = a.vox[vi * 4 + 1],
    z = a.vox[vi * 4 + 2],
    ore = a.vox[vi * 4 + 3];
  if (ore) {
    const c = ORE_GLOW[ore] || ORE_GLOW[1];
    return [x, y, z, c[0], c[1], c[2], 1];
  }
  const b = AST_COL[a.tint],
    j = 0.78 + (hsh(x, y, z) % 9) * 0.05;
  return [x, y, z, b[0] * j, b[1] * j, b[2] * j, 0];
}
function astCoarse(a) {
  const t0 = performance.now(),
    gone = G.mined.get(a.id),
    cnt = new Map();
  for (let i = 0; i < a.n; i++) {
    if (gone && gone.has(i)) continue;
    const k = VK(a.vox[i * 4] >> 1, a.vox[i * 4 + 1] >> 1, a.vox[i * 4 + 2] >> 1),
      e = cnt.get(k);
    const ore = a.vox[i * 4 + 3];
    if (e) {
      e[0]++;
      if (ore > e[1]) e[1] = ore;
    } else cnt.set(k, [1, ore, a.vox[i * 4] >> 1, a.vox[i * 4 + 1] >> 1, a.vox[i * 4 + 2] >> 1]);
  }
  const cells = [],
    b = AST_COL[a.tint];
  for (const e of cnt.values()) {
    if (e[0] < 3) continue;
    const [, ore, x, y, z] = e;
    if (ore && e[0] >= 4) {
      const c = ORE_GLOW[ore] || ORE_GLOW[1];
      cells.push([x, y, z, c[0], c[1], c[2], 1]);
    } else {
      const j = 0.78 + (hsh(x, y, z) % 9) * 0.05;
      cells.push([x, y, z, b[0] * j, b[1] * j, b[2] * j, 0]);
    }
  }
  dropGrp(a.coarse);
  a.coarse = addQuads(
    new T.Group(),
    quads(
      cells,
      S.AST_V * 2,
      (x, y, z) => {
        const e = cnt.get(VK(x, y, z));
        return !!e && e[0] >= 3;
      },
      S.AST_V / 2,
    ),
  );
  a.grp.add(a.coarse);
  a.coarseDirty = false;
  RSTAT.coarse++;
  RSTAT.cms += performance.now() - t0;
}
function astChunk(a, ck) {
  const t0 = performance.now(),
    gone = G.mined.get(a.id),
    old = a.chunks.get(ck);
  if (old) dropGrp(old);
  const list = a.chOf.get(ck),
    cells = [];
  for (const vi of list) if (!(gone && gone.has(vi))) cells.push(rockCell(a, vi));
  const g = addQuads(new T.Group(), quads(cells, S.AST_V, bodySolid(a, gone), 0));
  a.chunks.set(ck, g);
  a.fine.add(g);
  const dt = performance.now() - t0;
  RSTAT.chunks++;
  RSTAT.ms += dt;
  if (dt > RSTAT.max) RSTAT.max = dt;
}
function astFineStart(a) {
  a.fine = new T.Group();
  a.fine.visible = false;
  a.grp.add(a.fine);
  a.chunks = new Map();
  a.todo = new Set();
  if (!a.chOf) {
    a.chOf = new Map();
    for (let i = 0; i < a.n; i++) {
      const k = chKey(a.vox[i * 4], a.vox[i * 4 + 1], a.vox[i * 4 + 2]);
      let l = a.chOf.get(k);
      if (!l) a.chOf.set(k, (l = []));
      l.push(i);
    }
  }
  for (const k of a.chOf.keys()) a.todo.add(k);
  a.building = true;
}
function astBuild(a) {
  dropGrp(a.grp);
  a.grp = new T.Group();
  a.grp.position.copy(a.c);
  havenGroup.add(a.grp);
  a.fine = null;
  a.chunks = null;
  astCoarse(a);
  a.dirty = false;
}
// a cube was mined or grew back: its chunk (and a neighbouring one, at a chunk edge) and the coarse mesh need rebuilding
function astTouch(a, vi) {
  a.coarseDirty = true;
  if (!a.fine) return;
  const x = a.vox[vi * 4],
    y = a.vox[vi * 4 + 1],
    z = a.vox[vi * 4 + 2];
  a.todo.add(chKey(x, y, z));
  for (const [dx, dy, dz] of [
    [1, 0, 0],
    [-1, 0, 0],
    [0, 1, 0],
    [0, -1, 0],
    [0, 0, 1],
    [0, 0, -1],
  ]) {
    const k = chKey(x + dx, y + dy, z + dz);
    if (a.chOf.has(k)) a.todo.add(k);
  }
}
// once a frame: pick fine or coarse per rock, build what's due within a small time budget
function rockTick() {
  if (!G.field || !havenGroup) return;
  const lod = rockLod(),
    t0 = performance.now(),
    cp = cam.position;
  for (const a of G.field) {
    if (!a.grp) continue;
    const d = cp.distanceTo(a.c) - a.r0,
      near = d < lod;
    if (near && !a.fine) astFineStart(a);
    if (a.fine && a.todo.size && performance.now() - t0 < 6) {
      for (const k of a.todo) {
        astChunk(a, k);
        a.todo.delete(k);
        if (performance.now() - t0 >= 6) break;
      }
    }
    if (a.fine && !a.todo.size) a.building = false;
    const showFine = near && a.fine && !a.building;
    a.fine && (a.fine.visible = showFine);
    a.coarse.visible = !showFine;
    if (!showFine && a.coarseDirty && performance.now() - t0 < 6) astCoarse(a);
    if (a.fine && d > lod * 1.5) {
      dropGrp(a.fine);
      a.fine = null;
      a.chunks = null;
    }
  }
}
// derelict capital ships: grey plating, dark trim bands, a few lit windows, scorched breaches, dead engines
const HULK_COL = [
  [0.42, 0.45, 0.5],
  [0.2, 0.22, 0.26],
  [1, 0.82, 0.45],
  [0.17, 0.14, 0.12],
  [0.9, 0.32, 0.14],
];
function hulkBuild(h, parent) {
  const cells = [];
  for (let i = 0; i < h.n; i++) {
    const x = h.vox[i * 4],
      y = h.vox[i * 4 + 1],
      z = h.vox[i * 4 + 2],
      t = h.vox[i * 4 + 3],
      c = HULK_COL[t],
      gl = t === 2 || t === 4,
      j = gl ? 1 : 0.85 + (hsh(x, y, z) % 7) * 0.03;
    cells.push([x, y, z, c[0] * j, c[1] * j, c[2] * j, gl ? 1 : 0]);
  }
  const g = addQuads(new T.Group(), quads(cells, S.AST_V, bodySolid(h, null), 0));
  g.position.copy(h.c);
  h.mesh = g;
  (parent || havenGroup).add(g);
}
// loot container: a squat crate with a glowing lock strip
const CRATE_GEO = (() => {
  const b = [],
    sd = new Set();
  for (let x = -3; x <= 2; x++)
    for (let y = 0; y <= 3; y++)
      for (let z = -2; z <= 1; z++) {
        sd.add(key(x, y, z));
        const edge = (x === -3 || x === 2) + (y === 0 || y === 3) + (z === -2 || z === 1) >= 2;
        b.push([
          x,
          y,
          z,
          ...(y === 3 && z === 1 && x > -2 && x < 1
            ? [0.25, 0.95, 0.88]
            : edge
              ? [0.2, 0.22, 0.26]
              : [0.32, 0.36, 0.4]),
        ]);
      }
  return geoOf([voxGeo(b, 0.7, sd)]);
})();
let hubResources = [];
let gardenGateMesh = null,
  gateClock = null;
const gardenStatic = S.SECTORS.hub.gates.find(g => g.to === 'greenhouse').p;
const gardenMarker = new T.Vector3(...gardenStatic);
function observeGateOrbit(meta, local = performance.now()) {
  if (G.sector !== 'hub' || meta?.mid !== G.mid) return;
  const { epoch, ts } = meta;
  if (![epoch, ts].every(v => Number.isSafeInteger(v) && v > 0 && v <= 8640000000000000) || epoch - ts > 10000) return;
  if (!gateClock) gateClock = { epoch, ts, local, estimate: ts };
  else if (epoch === gateClock.epoch && ts > gateClock.ts && local >= gateClock.local) {
    // Slew at <= 10% of elapsed time: network jitter cannot reverse the orbit.
    const dt = local - gateClock.local,
      predicted = gateClock.estimate + dt;
    gateClock.estimate = predicted + clamp(ts - predicted, -0.1 * dt, 0.1 * dt);
    gateClock.local = local;
    gateClock.ts = ts;
  }
}
function updateGateOrbit(local = performance.now()) {
  if (!gardenGateMesh || !gateClock) return;
  const a = S.greenhouseOrbit(gateClock.epoch, gateClock.estimate + Math.max(0, local - gateClock.local), gardenMarker);
  gardenGateMesh.position.copy(gardenMarker);
  gardenGateMesh.rotation.y = a;
}
function gateMarker(gt, out) {
  return gt.to === 'greenhouse' ? out.copy(gardenMarker) : out.fromArray(gt.p);
}
// Lightweight browser conservatory on the gate's root. Both ends of the
// central nave are open, as in the native exterior. No per-frame allocations.
function buildGardenExterior(root) {
  const body = new T.MeshStandardMaterial({ color: 0x214256, roughness: 0.65 });
  const glass = new T.MeshStandardMaterial({ color: 0x60ccb6, transparent: true, opacity: 0.2, depthWrite: false });
  const glow = new T.MeshBasicMaterial({ color: 0x7fffc3 });
  hubResources.push(body, glass, glow);
  const mesh = (geo, mat, x, y, z) => {
    const m = new T.Mesh(geo, mat);
    m.position.set(x, y, z);
    root.add(m);
    return m;
  };
  const box = (x, y, z, w, h, d, mat = body) => mesh(new T.BoxGeometry(w, h, d), mat, x, y, z);
  const cylinder = (x, y, z, r, h, mat) => mesh(new T.CylinderGeometry(r, r, h, 32), mat, x, y, z);
  box(0, -62, 62, 436, 20, 168);
  box(0, -58, -23, 424, 2, 2, glow);
  cylinder(0, -94, 64, 116, 8, body);
  cylinder(0, -86, 64, 103, 6, body);
  for (const side of [-1, 1]) {
    for (const z of [12, 116]) {
      cylinder(side * 158, -106, z, 22, 16, body);
      cylinder(side * 158, -116, z, 12, 4, glow);
    }
    box(side * 144, -10, 62, 142, 82, 156, glass);
    box(side * 144, -44, 62, 136, 6, 152, glow);
    for (const z of [-16, 23, 62, 101, 140]) {
      for (const x of [side * 144 - 70, side * 144 + 70]) box(x, -10, z, 3, 84, 3);
      box(side * 144, 32, z, 142, 3, 3);
      box(side * 72, 10, z, 4, 124, 4);
    }
    box(side * 72, 72, 62, 4, 4, 156, glow);
  }
  for (const r of [82, 120])
    mesh(new T.TorusGeometry(r, 1, 6, 64), glow, 0, r === 82 ? -111 : -101, 64).rotation.x = Math.PI / 2;
}
function dropHaven(nextSector = null) {
  gardenGateMesh = gateClock = null;
  gardenMarker.fromArray(gardenStatic);
  dockMechanic = null;
  hubMotion.length = 0;
  for (const r of hubResources) r.dispose();
  hubResources = [];
  dropGasClouds();
  sectorLook(nextSector);
  if (havenGroup) {
    scene.remove(havenGroup);
    havenGroup.traverse(o => o.geometry && o.geometry.dispose());
    havenGroup = null;
  }
  G.field = null;
  G.mined = null;
  G.track = null;
  G.race = null;
  G.rings = [];
  if (G.wrecks) G.wrecks.clear();
}
// v29: every sector's rocks and hulks are generated once, behind the loading screen (preloadSectors), so entering a
// sector doesn't stall for ~0.4 s. Mining never changes this data (mined cubes live in G.mined), so it is reused as is.
const SECT_DATA = {};
let gasGroup = null;
const GAS_MATS = { quarry: 0x74b6b0, haven: 0x74b6b0, drift: 0xb69c70, rim: 0xa56f9e };
function dropGasClouds() {
  if (gasGroup) {
    scene.remove(gasGroup);
    gasGroup.traverse(o => {
      if (o.isSprite) o.material.dispose();
    });
    gasGroup = null;
  }
  G.clouds = [];
}
function buildGasClouds(name) {
  G.clouds = S.genGasClouds(name);
  gasGroup = new T.Group();
  scene.add(gasGroup);
  const R = S.rng(S.SECTORS[name].seed ^ 0x519a);
  for (const c of G.clouds) {
    for (let i = 0; i < 18; i++) {
      const m = new T.SpriteMaterial({
        map: GLOW,
        color: GAS_MATS[name],
        transparent: true,
        opacity: 0.13,
        depthWrite: false,
      });
      const puff = new T.Sprite(m),
        off = new T.Vector3(R() * 2 - 1, R() * 2 - 1, R() * 2 - 1).normalize().multiplyScalar(i ? c.r * R() * 0.65 : 0);
      puff.position.copy(c.c).add(off);
      puff.scale.setScalar(c.r * (i ? 1.1 : 2));
      gasGroup.add(puff);
    }
  }
}
function sectorData(name) {
  let d = SECT_DATA[name];
  if (!d) {
    const cfg = S.SECTORS[name],
      field = S.genField(cfg.seed, cfg);
    d = SECT_DATA[name] = { field, hulks: S.genHulks(cfg.seed, cfg, field) };
  }
  return d;
}
function preloadSectors(done) {
  const names = Object.keys(S.SECTORS).filter(n => !SECT_DATA[n]);
  const ov = document.createElement('div');
  ov.id = 'preload';
  ov.style.cssText =
    'position:fixed;inset:0;z-index:99;display:flex;align-items:center;justify-content:center;background:#05070b;color:#cfe;font:600 18px Oxanium,sans-serif;letter-spacing:.08em';
  document.body.append(ov);
  let i = 0;
  const step = () => {
    if (i >= names.length) {
      ov.remove();
      return done();
    }
    ov.textContent = `Preparing sectors · ${S.SECTORS[names[i]].name} (${i + 1}/${names.length})`;
    setTimeout(() => {
      try {
        sectorData(names[i]);
      } catch (e) {
        console.error(e);
      }
      i++;
      step();
    }, 16);
  };
  step();
}
function buildHaven(name, mined, wrecks) {
  const cfg = S.SECTORS[name];
  if (rockGroup) {
    scene.remove(rockGroup);
    rockGroup.traverse(o => o.geometry && o.geometry.dispose());
    rockGroup = null;
  }
  dropHaven(name);
  havenGroup = new T.Group();
  scene.add(havenGroup);
  const sd = sectorData(name);
  buildGasClouds(name);
  G.field = sd.field;
  G.mined = new Map((mined || []).map(([aid, v]) => [aid, new Set(v)]));
  for (const a of G.field) {
    S.astRadius(a, G.mined.get(a.id) || null);
    a.grp = null;
    a.fine = null;
    a.chunks = null;
    a.todo = null;
    a.building = false;
    a.coarseDirty = false;
    astBuild(a);
  }
  G.hulks = sd.hulks;
  for (const h of G.hulks) hulkBuild(h);
  rocks = G.field.concat(G.hulks, cfg.station ? S.hubBodies() : []);
  syncLocalHubRocks();
  // the jump gates: standing voxel rings with a glowing inner edge (red for a gate into Black Rim)
  const gateStart = havenGroup.children.length;
  for (const gt of cfg.gates) {
    const red = S.SECTORS[gt.to].pvp,
      gb = [],
      gg = [],
      gs = new Set(),
      R0 = 26,
      tube = 3.2,
      lit = red ? [1, 0.22, 0.16] : [0.35, 0.9, 1];
    for (let x = -31; x <= 31; x++)
      for (let y = -31; y <= 31; y++)
        for (let z = -4; z <= 4; z++) {
          const r = Math.hypot(x, y),
            q = r - R0,
            a = Math.atan2(y, x),
            seg = Math.floor(((a + Math.PI) / (Math.PI * 2)) * 24);
          const pod =
            seg % 2 === 0 &&
            Math.abs(((((a + Math.PI) / (Math.PI * 2)) * 24) % 2) - 0.5) < 0.35 &&
            q > 2 &&
            q < 5.2 &&
            Math.abs(z) <= 1;
          if (q * q + z * z <= tube * tube || pod) {
            gs.add(key(x, y, z));
            if (pod && q > 4.2) gg.push([x, y, z, ...lit]);
            else if (q < -2.2) gg.push([x, y, z, ...lit]);
            else {
              const j = 0.85 + (hsh(x, y, z) % 5) * 0.04,
                band = Math.abs(z) === 3 && seg % 2;
              gb.push([x, y, z, (band ? 0.24 : 0.36) * j, (band ? 0.27 : 0.4) * j, (band ? 0.32 : 0.48) * j]);
            }
          }
        }
    const gate = new T.Group();
    gate.position.set(...gt.p);
    gate.add(new T.Mesh(geoOf([voxGeo(gb, 1.5, gs)]), MAT_BODY));
    gate.add(new T.Mesh(geoOf([voxGeo(gg, 1.5, gs)]), MAT_GLOW));
    havenGroup.add(gate);
  }
  const gardenIndex = cfg.gates.findIndex(g => g.to === 'greenhouse');
  if (gardenIndex >= 0) {
    // Reuse the original voxel generator; tint only this ring's shared-shape lights.
    gardenGateMesh = havenGroup.children[gateStart + gardenIndex];
    gardenGateMesh.name = 'Greenhouse gate and exterior';
    const beacon = MAT_GLOW.clone();
    beacon.color.setRGB(0.48 / 0.35, 1 / 0.9, 0.52);
    gardenGateMesh.children[1].material = beacon;
    hubResources.push(beacon);
    buildGardenExterior(gardenGateMesh);
  }
  // time trial rings: thin glowing hoops, no collision. The HUD recolours them (gold start, cyan next gate, dim others)
  G.race = null;
  G.rboard = null;
  G.rings = [];
  G.track = S.RACES[name] ? S.raceGates(name, G.field, G.hulks) : null;
  if (G.track)
    for (const g of G.track) {
      const m = new T.Mesh(
        new T.TorusGeometry(g.r, g.r > 20 ? 1.4 : 1.1, 8, 56),
        new T.MeshBasicMaterial({ color: '#3a5c6a', transparent: true, opacity: 0.45, depthWrite: false, fog: false }),
      );
      m.position.set(...g.c);
      m.quaternion.setFromUnitVectors(new T.Vector3(0, 0, 1), new T.Vector3(...g.n));
      havenGroup.add(m);
      G.rings.push(m);
    }
  G.wrecks = new Map();
  for (const w of wrecks || []) wreckAdd(w[0], w[1], w[2], w[3], w[4], w[5], w[6]);
  if (!cfg.station) return;
  buildGrandHub();
}
// A monumental port: stepped towers, luminous skybridges and a continuous landing ring.
function buildGrandHub() {
  buildLivingHub();
}
// Upgraded v33 salvage canister: larger, less-glowy armored crate/canister in space.
const WRECK_GEO = (() => {
  const b = [],
    sd = new Set();
  for (let x = -3; x <= 3; x++)
    for (let y = -2; y <= 2; y++)
      for (let z = -2; z <= 2; z++) {
        const cy = y === -2 || y === 2,
          cz = z === -2 || z === 2;
        if (cy && cz) continue;
        const cap = x === -3 || x === 3;
        if (cap && (cy || cz)) continue;
        sd.add(key(x, y, z));
        const isLed = x === 0 && (y === 2 || y === -2) && z === 0;
        const isHaz = (x === -1 || x === 1) && (y === 2 || y === -2) && z === 0;
        const isRib = x === -2 || x === 2;
        const col = isLed
          ? [0.3, 0.78, 0.72]
          : isHaz
            ? [0.68, 0.46, 0.16]
            : cap
              ? [0.16, 0.18, 0.22]
              : isRib
                ? [0.22, 0.25, 0.3]
                : [0.31, 0.35, 0.41];
        b.push([x, y, z, ...col]);
      }
  return geoOf([voxGeo(b, 1.05, sd)]);
})();
const DROP_RAR_HEX = {
  common: 0xbccce0,
  uncommon: 0x45e88a,
  rare: 0x4da6ff,
  exotic: 0xc77dff,
  legendary: 0xffd15c,
  ascended: 0xffd15c,
  unique: 0xff7847,
};
const DROP_BEAM_SPEC = {
  common: [16, 0.26, 0.18],
  uncommon: [22, 0.32, 0.24],
  rare: [34, 0.42, 0.34],
  exotic: [46, 0.52, 0.44],
  legendary: [64, 0.66, 0.56],
  ascended: [64, 0.66, 0.56],
  unique: [74, 0.74, 0.64],
};
function makeDropMesh(rarity, family) {
  const grp = new T.Group();
  const hex = DROP_RAR_HEX[(rarity || 'common').toLowerCase()] || DROP_RAR_HEX.common;
  const mat = new T.MeshBasicMaterial({ color: hex, transparent: true, opacity: 0.64, side: T.DoubleSide });
  const body = new T.Mesh(new T.BoxGeometry(1.5, 1.0, family === 'mag' || family === 'gatling' ? 4.4 : 3.2), mat);
  grp.add(body);
  const [bh, br, ba] = DROP_BEAM_SPEC[(rarity || 'common').toLowerCase()] || DROP_BEAM_SPEC.common;
  const beam = new T.Mesh(
    new T.CylinderGeometry(br * 0.7, br, bh, 8, 1, true),
    new T.MeshBasicMaterial({ color: hex, transparent: true, opacity: ba, side: T.DoubleSide, depthWrite: false }),
  );
  beam.position.y = bh * 0.45;
  grp.add(beam);
  return grp;
}
// wrecks, containers, and floating 3D loot drops share one list; cont === 2 is a floating 3D item drop.
function wreckAdd(id, x, y, z, n, owner, cont, rarity, family, slot, dropName) {
  let w = G.wrecks.get(id);
  const isDrop = cont === 2;
  if (!w) {
    const m = isDrop ? makeDropMesh(rarity, family) : new T.Mesh(cont ? CRATE_GEO : WRECK_GEO, MAT_BODY);
    m.position.set(x, y, z);
    havenGroup.add(m);
    w = { id, p: m.position, m, n, cont: cont === 1, drop: isDrop, rarity, family, slot, dropName };
    G.wrecks.set(id, w);
  }
  w.p.set(x, y, z); // Repeated authoritative wk updates move drifting salvage.
  w.n = n;
  w.own = !!owner && owner === N.pid;
  if (isDrop) {
    w.drop = true;
    w.rarity = rarity || w.rarity;
    w.family = family || w.family;
    w.slot = slot || w.slot;
    w.dropName = dropName || w.dropName;
  }
}
function wreckRem(id) {
  const w = G.wrecks && G.wrecks.get(id);
  if (!w) return;
  if (havenGroup) havenGroup.remove(w.m);
  G.wrecks.delete(id);
}
// Belly-mounted winch: the hook drops down first, then pays out a linked chain toward the rock.
// Shared geometry + instancing keep hundreds of alternating steel links to one draw call per pilot.
const FL_MAT = new T.LineBasicMaterial({ color: 0x819da8, transparent: true, opacity: 0.7 }),
  CHAIN_GEO = new T.TorusGeometry(0.2, 0.055, 4, 8),
  CHAIN_MAT = new T.MeshStandardMaterial({ color: 0xb5c6cf, metalness: 0.65, roughness: 0.38 }),
  WINCH_GEO = new T.BoxGeometry(1.4, 0.55, 1.1),
  WINCH_MAT = new T.MeshLambertMaterial({ color: 0x344551 }),
  DRUM_GEO = new T.CylinderGeometry(0.36, 0.36, 1, 10),
  HOOK_GEO = new T.TubeGeometry(
    new T.CatmullRomCurve3([
      new T.Vector3(0, 0.6, 0),
      new T.Vector3(0, -0.35, 0),
      new T.Vector3(0.1, -1, 0),
      new T.Vector3(0.65, -1.2, 0),
      new T.Vector3(1, -0.8, 0),
      new T.Vector3(0.85, -0.25, 0),
    ]),
    14,
    0.13,
    5,
    false,
  ),
  HOOK_TIP = new T.ConeGeometry(0.18, 0.48, 5),
  HOOK_LIGHT = new T.BoxGeometry(0.3, 0.25, 0.3),
  HOOK_GLOW = new T.MeshBasicMaterial({ color: 0xffc56a }),
  _flst = new T.Vector3(),
  _fldown = new T.Vector3(),
  _flpt = new T.Vector3(),
  _flnext = new T.Vector3(),
  _fltan = new T.Vector3(),
  _flobj = new T.Object3D(),
  _flaxis = new T.Vector3(0, 1, 0),
  _fltwist = new T.Quaternion(),
  FISH_MOUNT = {};
function fishLine(s, b, path = null, settled = false) {
  if (s.fl && b) {
    s.fl.target.copy(b);
    if (path?.length > 1) s.fl.path = path.map(p => new T.Vector3(...p));
    return;
  }
  if (s.fl) {
    const f = s.fl;
    fishCreatureClear(f);
    scene.remove(f.group);
    f.line.geometry.dispose();
    f.line.material.dispose();
    f.links.dispose();
    s.fl = null;
  }
  if (!b) return;
  const group = new T.Group(),
    g = new T.BufferGeometry();
  g.setAttribute('position', new T.BufferAttribute(new Float32Array(S.FISH_ROPE_MAX * 3), 3));
  const line = new T.Line(g, FL_MAT.clone()),
    links = new T.InstancedMesh(CHAIN_GEO, CHAIN_MAT, 768);
  line.frustumCulled = false;
  links.frustumCulled = false;
  links.instanceMatrix.setUsage(T.DynamicDrawUsage);
  const mount = new T.Group(),
    housing = new T.Mesh(WINCH_GEO, WINCH_MAT),
    drum = new T.Mesh(DRUM_GEO, CHAIN_MAT);
  drum.rotation.z = Math.PI / 2;
  drum.position.y = -0.35;
  mount.add(housing, drum);
  const bob = new T.Group(),
    hook = new T.Mesh(HOOK_GEO, CHAIN_MAT),
    tip = new T.Mesh(HOOK_TIP, CHAIN_MAT),
    light = new T.Mesh(HOOK_LIGHT, HOOK_GLOW);
  tip.position.set(0.83, -0.13, 0);
  tip.rotation.z = 0.3;
  light.position.y = 0.45;
  bob.add(hook, tip, light);
  bob.position.copy(b);

  group.add(line, links, mount, bob);
  scene.add(group);
  s.fl = {
    b: b.clone(),
    target: b.clone(),
    group,
    line,
    links,
    mount,
    drum,
    bob,
    age: settled ? S.FISH_CAST_TIME : 0,
    path: path?.length > 1 ? path.map(p => new T.Vector3(...p)) : null,
    wrap: {},
    lengths: new Float32Array(S.FISH_ROPE_MAX),
  };
}
function fishLines(dt) {
  for (const s of G.ships) {
    const f = s.fl;
    if (!f) continue;
    if (!s.alive) {
      fishLine(s, null);
      continue;
    }
    f.b.lerp(f.target, 1 - Math.exp(-dt * 14));
    const mine = s === P,
      pos = mine ? P.vpos : s.pos,
      q = mine ? P.vq : s.q,
      F = mine ? G.fish : null,
      reel = F && F.ph === 'reel';
    // Local -Y is the belly on every hull. The first chain section always exits below it.
    _fldown.set(0, -1, 0).applyQuaternion(q);
    _flst.copy(S.fishAnchor(s, pos, q));
    f.mount.position.copy(_flst);
    f.mount.quaternion.copy(q);
    f.age += dt;
    const cast = clamp(f.age / S.FISH_CAST_TIME, 0, 1),
      ease = cast * cast * (3 - 2 * cast),
      bp = f.bob.position,
      previous = f.started ? bp.clone() : _flst.clone();
    f.started = true;
    const base = f.path?.map(p => p.clone()) || [_flst.clone(), f.b.clone()];
    base[0] = _flst.clone();
    base[base.length - 1] = f.b.clone();
    const distance = S.fishRopeLength(base) * ease,
      desired = S.fishRopePoint(base, distance);
    bp.copy(S.fishMove(previous, desired, rocks, G.mined, G.ships, s));
    f.bob.quaternion.copy(q);
    fishCreatureTick(s, f, dt);
    // Draw the same routed spans for the near chain and the distant line. No sag or
    // interpolated shortcut is allowed to cut through a contact corner.
    if (f.path) {
      const prefix = [base[0]];
      let left = distance;
      for (let i = 1; i < base.length; i++) {
        const d = base[i - 1].distanceTo(base[i]);
        if (left >= d) {
          prefix.push(base[i]);
          left -= d;
        } else {
          prefix.push(base[i - 1].clone().lerp(base[i], d ? left / d : 0));
          break;
        }
      }
      if (prefix.length < 2) prefix.push(bp.clone());
      f.wrap.rope = prefix;
    }
    const route = S.fishRope(f.wrap, _flst, bp, rocks, G.mined, G.ships, s, 400);
    f.group.visible = !!route && !s.hid;
    if (!route) continue;
    f.drum.rotation.x += dt * (cast < 1 ? 8 : reel || F?.ph === 'retrieve' ? 6 : 0.1);
    const a = f.line.geometry.attributes.position;
    let arc = 0;
    for (let i = 0; i < route.length; i++) {
      if (i) arc += route[i - 1].distanceTo(route[i]);
      f.lengths[i] = arc;
      a.setXYZ(i, route[i].x, route[i].y, route[i].z);
    }
    a.needsUpdate = true;
    f.line.geometry.setDrawRange(0, route.length);
    f.route = route;
    const visible = !s.hid,
      near = cam.position.distanceTo(pos) < 500;
    f.group.visible = visible;
    f.links.visible = near;
    f.line.visible = !near;
    if (near) {
      const n = Math.min(768, Math.max(4, Math.ceil(arc / 0.47)));
      f.links.count = n;
      let j = 1;
      for (let i = 0; i < n; i++) {
        const d = ((i + 0.5) / n) * arc;
        while (j < route.length - 1 && f.lengths[j] < d) j++;
        _flpt.fromBufferAttribute(a, j - 1);
        _flnext.fromBufferAttribute(a, j);
        _fltan.subVectors(_flnext, _flpt).normalize();
        _flpt.lerp(_flnext, (d - f.lengths[j - 1]) / Math.max(0.001, f.lengths[j] - f.lengths[j - 1]));
        _flobj.position.copy(_flpt);
        _flobj.quaternion.setFromUnitVectors(_flaxis, _fltan);
        _fltwist.setFromAxisAngle(_flaxis, i % 2 ? Math.PI / 2 : 0);
        _flobj.quaternion.multiply(_fltwist);
        _flobj.scale.set(1, 1.4, 1);
        _flobj.updateMatrix();
        f.links.setMatrixAt(i, _flobj.matrix);
      }
      f.links.instanceMatrix.needsUpdate = true;
    }
  }
}
// the mining beam: a thin additive cylinder from the nose to whatever it's cutting
const beam = new T.Mesh(
  new T.CylinderGeometry(0.22, 0.22, 1, 6, 1, true),
  new T.MeshBasicMaterial({
    color: 0x5ff7e6,
    transparent: true,
    opacity: 0.8,
    blending: T.AdditiveBlending,
    depthWrite: false,
  }),
);
beam.visible = false;
beam.frustumCulled = false;
scene.add(beam);
buildRocks(20261207);

// ---------- ship models (v26): 0.21 m cubes. Each hull is a shape tested at every fine-cube centre, in 0.42 m units
// ---------- finer hulls: a predicate over fine-voxel centres, in old-voxel units (so the outline lines up 1:1)
// fine index i has its centre at i/2-.25 old units; x is mirrored, so every shape reads |x|
function fine(fn, R) {
  const out = [];
  for (let i = R[0] * 2; i <= R[1] * 2 + 1; i++)
    for (let j = R[2] * 2; j <= R[3] * 2 + 1; j++)
      for (let k = R[4] * 2; k <= R[5] * 2 + 1; k++) {
        const x = i / 2 - 0.25,
          y = j / 2 - 0.25,
          z = k / 2 - 0.25,
          c = fn(Math.abs(x), y, z, x);
        if (c) out.push([i, j, k, c]);
      }
  return out;
}
const ell = (x, y, z, cx, cy, cz, rx, ry, rz) =>
  ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2 <= 1;
const near = (v, c) => Math.abs(v - c) < 0.26;
// a round nozzle: dark ring, glow recessed one fine layer back
function nozzle(ax, y, z, cx, cy, r, z0, z1) {
  const d = Math.hypot(ax - cx, y - cy);
  if (d > r || z < z0 || z > z1) return null;
  if (d < r * 0.58) return z < (z0 + z1) / 2 ? 'e' : null;
  return 'k';
}

function fighterFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 1.25, 0, 1.05, 6.5, 7.5))) return c;
  // wing engine pods
  {
    const d = Math.hypot(ax - 4.5, y + 1);
    if (d < 0.8 && z > 2.5 && z < 6.6) return z > 6 ? (d < 0.45 ? 'e' : 'k') : near(z, 4.25) ? 'l' : 'm';
  }
  // guns: barrel, then shroud
  {
    const d = Math.hypot(ax - 6, y + 0.75);
    if (d < 0.45 && z > -6.6 && z < -1) return z < -5.9 ? 'w' : 'm';
    if (d < 0.85 && z > -2.6 && z < 0.5) return near(z, -0.75) ? 'w' : 'k';
  }
  // canopy with one frame bar
  if (y > 1 && ell(ax, y, z, 0, 1.3, -2.6, 1.25, 1.05, 2.7))
    return near(z, -1.75) || (ax < 0.26 && z > -1.75) ? 'k' : 'g';
  // dorsal spine with vents
  if (ax < 0.8 && y > 1.4 && y < 2.3 - Math.max(0, z - 2.5) * 0.45 && z > -0.2 && z < 5.2)
    return y > 1.9 && ax < 0.6 && (near(z, 0.75) || near(z, 1.75)) ? 'm' : 'd';
  // twin canted tail fins
  {
    const xc = 1.9 + (y - 1.5) * 0.4;
    if (Math.abs(ax - xc) < 0.26 && y > 1.4 && y < 4.4 && z > 2.2 + (y - 1.5) * 0.9 && z < 5.9 - (y - 1.5) * 0.1)
      return y > 3.9 ? 's' : 'd';
  }
  // fuselage: flat body with a tapered nose and chamfered edges
  if (z > -9.6 && z < 6.5) {
    let hw = 2.5,
      top = 1.5,
      bot = -1.5;
    if (z < -5.5) {
      const t = (z + 9.6) / 4.1;
      hw = 0.35 + 2.15 * t ** 0.75;
      top = -0.5 + 2 * t;
      bot = -1.5 + 0.6 * (1 - t);
    }
    if (ax < hw && y < top && y > bot && ax + y < hw + top - 0.8 && ax - y < hw - bot - 0.6) {
      if (z < -8.6) return 'd';
      if (z > 6) return 'm';
      if (ax > 2 && y > -0.6 && y < 0.6 && z > -4.1 && z < -1.9) return 'k';
      if (y < -1 && ax < 0.6) return 'd';
      if (near(z, -5.25) || near(z, 1.75) || (y > 1 && near(ax, 1.75) && z > 0)) return 'l';
      return 'p';
    }
  }
  // belly sensor pod
  if (ax < 0.8 && y < -1.4 && y > -2 && z > -4.5 && z < -1.5) return near(z, -4.25) ? 'w' : 'm';
  // wings: thinning toward the tip, swept leading edge
  if (ax > 2.4 && ax < 8.6) {
    const s = ax - 2.5,
      zle = -1.4 + s * 0.33,
      zte = 5.6 - s * 0.1,
      ytop = -0.5 - s * 0.08;
    if (y > -1.5 && y < ytop && z > zle && z < zte) {
      if (ax > 6.6 && z < zle + 0.7) return 's';
      if (z > zte - 1.1) return near(ax, 5.25) ? 'l' : 'd';
      if (near(ax, 5.25) || near(z, (zle + zte) / 2 - 0.5)) return 'l';
      return 'p';
    }
  }
  // wingtip fins with nav lights
  if (ax > 8.5 && ax < 9 && y > -2.6 && y < 1.6 && z > 0.6 + Math.abs(y + 0.5) * 0.5 && z < 5.6 - Math.max(0, y) * 0.4)
    return y > 1.1 ? 's' : 'd';
  return null;
}

function interceptorFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 0, 0.5, 1.05, 4.5, 5.5))) return c;
  {
    const d = Math.hypot(ax - 4, y + 1);
    if (d < 0.45 && z > -5.1 && z < 1.2) return z < -4.4 ? 'w' : 'm';
    if (d < 0.8 && z > -0.5 && z < 1.6) return 'k';
  }
  if (y > 1 && ell(ax, y, z, 0, 1.4, -2.6, 0.75, 0.85, 2.1)) return near(z, -1.75) ? 'k' : 'g';
  {
    const xc = 1.1 + (y - 1.5) * 0.35;
    if (Math.abs(ax - xc) < 0.26 && y > 1.4 && y < 3.9 && z > 1.6 + (y - 1.5) * 0.8 && z < 4.6)
      return y > 3.4 ? 's' : 'd';
  }
  if (z > -10.6 && z < 4.5) {
    let hw = 1.5,
      top = 1.5,
      bot = -0.5;
    if (z < -6.5) {
      const t = (z + 10.6) / 4.1;
      hw = 0.25 + 1.25 * t ** 0.8;
      top = 0.3 + 1.2 * t;
      bot = -0.5 + 0.3 * (1 - t);
    }
    if (ax < hw && y < top && y > bot && ax + y < hw + top - 0.6 && ax - y < hw - bot - 0.4) {
      if (z < -9.6) return 'd';
      if (y > 1 && z > -6.6 && z < -4.4) return 's';
      if (near(z, 0.75) || near(z, -4.25)) return 'l';
      return 'p';
    }
  }
  if (ax > 1.4 && ax < 7.6) {
    const s = ax - 1.5,
      zle = -1.6 + s * 0.95;
    if (y > -0.5 && y < (s < 1.6 ? 0.5 : 0) && z > zle && z < 3.6) {
      if (ax > 6.6) return 'd';
      if (z < zle + 0.55 && ax > 2.5) return 's';
      if (z > 2.9) return near(ax, 4.25) ? 'l' : 'd';
      if (near(ax, 4.25)) return 'l';
      return 'p';
    }
  }
  return null;
}

function frigateFine(ax, y, z, x) {
  let c;
  // three main nozzles and two on the sponsons
  if ((c = nozzle(ax, y, z, 0, 0, 1.2, 7.5, 8.6))) return c;
  if ((c = nozzle(ax, y, z, 2.3, 0, 0.95, 7.5, 8.4))) return c;
  if ((c = nozzle(ax, y, z, 5, 0.25, 1.05, 6.5, 7.5))) return c;
  // mast with crossbar and beacon
  if (ax < 0.3 && near(z, 3.25) && y > 5.4 && y < 8.6) return y > 8.1 ? 's' : 'm';
  if (ax < 1.3 && near(z, 3.25) && y > 7 && y < 7.5) return 'm';
  if (ell(ax, y, z, 0, 5.5, 2.5, 0.9, 0.7, 0.9)) return 'm';
  // bridge: sloped glazed front, porthole row down the sides, upper deck
  if (ax < 2.5 && y > 2.4 && y < 4.5 && z > -1.5 + (y - 2.5) * 0.4 && z < 5.5) {
    if (near(y, 3.75) && (z < -0.4 + (y - 2.5) * 0.4 || (ax > 2 && Math.round(z * 2) % 2 === 0))) return 'g';
    return near(z, 2.75) ? 'l' : 'd';
  }
  if (ax < 1.5 && y > 4.4 && y < 5.5 && z > 0.6 && z < 4.5) return 'd';
  // forward point-defence turret
  if (ax < 0.3 && near(y, 2.75) && z > -7.4 && z < -5.5) return z < -6.9 ? 'w' : 'm';
  if (y > 2.4 && ell(ax, y, z, 0, 2.5, -5.5, 0.8, 0.6, 0.8)) return 'k';
  // sponson turrets: twin barrels on a dome
  if (Math.abs(ax - 5) < 0.3 && near(y, 2.75) && z > -5.6 && z < -1.5) return z < -4.9 ? 'w' : 'm';
  if (y > 1.9 && ell(ax, y, z, 5, 2.2, -1.25, 1.1, 0.8, 1.1)) return 'k';
  // sponsons
  if (
    ax > 3.4 &&
    ax < 6.6 &&
    y > -1.5 &&
    y < 2 &&
    z > -3.5 &&
    z < 6.5 &&
    ax - 5.6 + (y - 1) < 1 &&
    ax - 5.6 - (y + 0.5) < 1.2 &&
    z > -3.5 + Math.max(0, ax - 5.6) * 0.8
  ) {
    if (y > 1.4) return near(z, 1.75) ? 'l' : 'p';
    if (near(z, 1.75) || near(z, -1.25)) return 'l';
    if (ax > 6.2 && near(y, 0.25) && Math.round(z * 2) % 3 === 0) return 's';
    return 'd';
  }
  // hull with a stepped prow
  {
    let hw = 3.5,
      top = 2.5,
      bot = -2.5;
    if (z < -7.5) {
      const t = (z + 12.6) / 5.1;
      hw = 0.9 + 2.6 * t ** 0.9;
      top = 2.5 * t - 0.2;
      bot = -1.4 - 1.1 * t;
    }
    if (z > -12.6 && z < 7.5 && ax < hw && y < top && y > bot && ax + y < hw + top - 1 && ax - y < hw - bot - 1.2) {
      if (z < -10.4) return 'd';
      if (z > 7) return 'm';
      if (y > 2 && z > -7.5 && z < -5.5) return 's';
      if (y > 2 && z > 4 && hsh(Math.round(x * 4), Math.round(y * 4), Math.round(z * 4)) % 5 === 0) return 'm';
      if (
        ax > 3.2 &&
        y > -1.2 &&
        y < 1.4 &&
        hsh(Math.round(x * 4) + 7, Math.round(y * 4), Math.round(z * 4)) % 11 === 0
      )
        return 'm';
      if ((near(y, -0.25) && ax > 3) || [-5.25, -2.25, 0.75, 3.75].some(v => near(z, v))) return 'l';
      if (y < -1.8 && ax < 1) return 'd';
      return 'p';
    }
  }
  return null;
}

// ---------- v26 hulls, part 2: the thirteen hulls not in the first mock-up
// Same rules as fighterFine: a predicate over fine-voxel centres in old-voxel units, ax=|x|, nose toward -z.
// Shades: p paint, d trim, g canopy (team), s team stripe/light, w weapon colour, e engine glow,
// l panel seam (dark paint), m bright metal greeble, k dark recess.
const oct = (ax, y, z, cx, cy, cz, rx, ry, rz) =>
  Math.abs(ax - cx) / rx + Math.abs(y - cy) / ry + Math.abs(z - cz) / rz <= 1;

// RECON: low faceted flying wing, forward-swept blades with a saw-tooth trailing edge, sensor spike
function reconFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 0.75, 0.25, 0.55, 4.5, 5.5))) return c;
  if (ax < 0.3 && Math.abs(y - 0.25) < 0.3 && z > -11.6 && z < -8.4) return z < -10.9 ? 's' : 'm';
  if (y > 0.6 && ell(ax, y, z, 0, 0.7, -3, 0.6, 0.5, 2.1)) return near(z, -2.25) ? 'k' : 'g';
  {
    const xc = 1 + (y - 0.6) * 0.9;
    if (Math.abs(ax - xc) < 0.26 && y > 0.6 && y < 2.7 && z > 1.8 + (y - 0.6) * 0.7 && z < 4.4)
      return y > 2.2 ? 's' : 'd';
  }
  if (z > -8.6 && z < 4.5) {
    let hw = 1.9,
      h = 1.3;
    if (z < -5) {
      const t = (z + 8.6) / 3.6;
      hw = 0.35 + 1.55 * t;
      h = 0.35 + 0.95 * t;
    }
    if (ax / hw + Math.abs(y - 0.25) / h < 1.05) {
      if (near(z, -1.75) || near(z, 1.75)) return 'l';
      if (y < -0.2 && ax < 0.5) return 'k';
      if (y > 0.5 && z > -0.5 && z < 1.5) return 's';
      return 'p';
    }
  }
  if (ax > 1.2 && ax < 7.6 && (near(y, 0.25) || (ax < 6.4 && near(y, -0.25)))) {
    const s = ax - 2,
      zle = -1.4 - s,
      saw = Math.floor((ax - 1.25) / 1.5) % 2 ? 0.9 : 0,
      zte = 2.7 - s - saw;
    if (z > zle && z < zte) {
      if (ax > 6.6) return 's';
      if (z < zle + 0.6) return 'd';
      if (near(ax, 4.25)) return 'l';
      return 'p';
    }
  }
  {
    const d = Math.hypot(ax - 3, y + 0.6);
    if (d < 0.35 && z > -5.6 && z < -1) return z < -5 ? 'w' : 'm';
  }
  return null;
}

// MIRAGE: twin-boom catamaran with a tall glowing holo-sail between the booms
function mirageFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 2.5, 0.25, 0.62, 4.4, 5.5))) return c;
  {
    const d = Math.hypot(ax - 2.5, y - 0.25),
      rr = z < -6 ? 0.95 * Math.max(0, (z + 10.2) / 4.2) : 0.95;
    if (z > -10.2 && z < 4.5 && d < rr) return z < -9.2 ? 'd' : near(z, -2.75) || near(z, 1.25) ? 'l' : 'p';
  }
  if (y > 0.6 && ell(ax, y, z, 0, 0.85, -3.4, 0.55, 0.6, 1.6)) return 'g';
  if (ell(ax, y, z, 0, 0.2, -1.8, 1, 0.75, 3.9)) return z > 1.4 ? 'k' : near(z, -0.25) ? 'l' : 'p';
  if (ax < 0.26 && y > 0.6 && y < 4.3 - Math.max(0, z - 1) * 0.7 && z > -1.2 + (y - 0.6) * 0.55 && z < 3.6)
    return Math.round(y * 2) % 3 === 0 || z < -0.7 + (y - 0.6) * 0.55 ? 's' : 'd';
  if (Math.abs(ax - 2.5) < 0.26 && y > 0.9 && y < 2.4 && z > 0.6 + (y - 0.9) * 0.7 && z < 3.4)
    return y > 1.9 ? 's' : 'd';
  if ((near(y, 0.25) || (ax < 5 && near(y, -0.25))) && ax < 6.6 && ax > 0.9) {
    const s = Math.max(0, ax - 3),
      zle = -2.4 + s * 0.95,
      zte = 2.8 + s * 0.15;
    if (z > zle && z < zte) {
      if (ax > 5.6) return 's';
      return near(ax, 4.75) ? 'l' : 'p';
    }
  }
  {
    const d = Math.hypot(ax - 5, y + 0.25);
    if (d < 0.36 && z > -4.6 && z < 0) return z < -4 ? 'w' : 'm';
  }
  return null;
}

// ENGINEER: work tug: boxy cab, hazard bumper, side pontoons, dorsal crane with a claw
function engineerFine(ax, y, z, x) {
  let c;
  if ((c = nozzle(ax, y, z, 1.1, -0.5, 0.8, 4.4, 5.5))) return c;
  if ((c = nozzle(ax, y, z, 4.5, -1, 0.72, 4.4, 5.5))) return c;
  if (ax < 0.3 && near(z, 1.25) && y > 1.4 && y < 5.2) return y > 4.7 ? 's' : 'm';
  if (ax < 0.3 && y > 4.4 && y < 5 && z > -3.6 && z < 1.6) return 'd';
  if (ax < 0.8 && y > 3.1 && y < 4.6 && near(z, -3.25)) return ax < 0.3 && y < 4 ? null : 'm';
  if (y > 1.4 && y < 2.6 && ax < 1.6 && z > -4.6 && z < -1.4) return near(y, 1.75) && (z < -4 || ax > 1.2) ? 'g' : 'd';
  if (z > -7.6 && z < -5.4 && ax < 1.6 && y > -1.6 && y < 0.6 && ax + (z + 7.6) * 0.0 < 1.6)
    return Math.floor((x + y) * 2 + 40) & 1 ? 'd' : 's';
  if (ax < 2.5 && y > -2.5 && y < 1.5 && z > -5.5 && z < 4.5 && ax + y < 3.4 && ax - y < 4.4) {
    if (near(z, -0.75) || near(z, 2.25)) return 'l';
    if (near(y, -1.25) && ax > 2.1) return 'k';
    if (y > 1.1 && z > 0.5 && z < 3.5 && ax < 1.6) return 'm';
    return 'p';
  }
  if (
    ax > 3.4 &&
    ax < 5.6 &&
    y > -2.5 &&
    y < 0.5 &&
    z > -3.6 &&
    z < 4.5 &&
    (ax - 4.5) ** 2 / 1.2 + (y + 1) ** 2 / 2.4 < 1.05
  ) {
    if (near(y, 0.25) && z > -2.6 && z < 2.6) return 's';
    if (near(z, -0.75) || near(z, 2.25)) return 'l';
    return 'p';
  }
  if (ax > 2.4 && ax < 3.6 && near(y, -0.75) && (near(z, -1.25) || near(z, 1.75))) return 'm';
  {
    const d = Math.hypot(ax - 4.5, y + 1);
    if (d < 0.42 && z > -4.7 && z < -3.4) return z < -4.3 ? 'w' : 'm';
  }
  return null;
}

// LANCER: a spinal railgun twice the body's length, coil rings, muzzle brake, wingtip fins
function lancerFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 1.2, 0, 0.9, 6.4, 7.5))) return c;
  if (z > -15.6 && z < -4.4) {
    const r = Math.hypot(ax, y);
    if (z < -14.8 && r < 1.35 && r > 0.4) return near(y, 0) || Math.abs(y) < 0.3 ? 'k' : 'd';
    if (r < 0.3 && z > -15.2) return 'w';
    if (ax < 0.3 && (near(y, 0.75) || near(y, -0.75))) return 'd';
    if (Math.round((z + 15) * 2) % 3 === 0 && z > -12.6 && z < -5.2 && r < 1 && r > 0.4) return 'm';
    if (z > -8.6 && ax < 1.3 && Math.abs(y) < 1.3) return near(z, -6.75) ? 'l' : 'k';
  }
  if (y > 0.9 && ell(ax, y, z, 0, 1.2, -0.6, 0.95, 0.85, 2.1)) return near(z, -0.25) ? 'k' : 'g';
  if (ax < 2.5 && Math.abs(y) < 1.5 && z > -4.6 && z < 6.4 && ax + Math.abs(y) < 3.1) {
    if (y > 1.1 && z > 2.5 && z < 4.5) return 's';
    if (near(z, -1.75) || near(z, 2.25)) return 'l';
    if (z < -3.9) return 'd';
    return 'p';
  }
  if (ax > 2.4 && ax < 7.4 && y > -1.5 && y < -0.5 - (ax - 2.5) * 0.1) {
    const zle = 0.6 + (ax - 2.5) * 0.45;
    if (z > zle && z < 6.4) return z > 5.4 ? 'd' : near(ax, 4.75) ? 'l' : 'p';
  }
  if (ax > 6.9 && ax < 7.6 && y > -1.5 && y < 1.6 && z > 2.6 + Math.abs(y) * 0.5 && z < 6.5) return y > 1.1 ? 's' : 'd';
  if (ax > 2.4 && ax < 4.6 && near(y, 0.25) && z > -3.5 + (ax - 2.5) * 0.6 && z < 0.4) return 'd';
  {
    const d = Math.hypot(ax - 2, y);
    if (d < 0.4 && z > -7.6 && z < -4.4) return z < -7 ? 'w' : 'm';
  }
  return null;
}

// HARPOON: barbed harpoon head on a launcher collar, winch drum behind the canopy, grabber claws
function harpoonFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 1.25, 0, 0.95, 5.5, 6.5))) return c;
  if (z > -13.6 && z < -11.4 && ax + Math.abs(y) < 0.25 + (z + 13.6) * 0.42) return 'w';
  if (Math.abs(y) < 0.3 && z > -11.6 && z < -10.3) {
    const t = z + 11.6;
    if (ax > t * 0.55 && ax < 1 + t * 0.55) return 'd';
  }
  if (ax < 0.3 && Math.abs(y) < 0.3 && z > -11.6 && z < -8.4) return 'm';
  if (z > -9.6 && z < -7.4) {
    const r = Math.hypot(ax, y);
    if (r < 1.2) return r < 0.55 ? 'k' : near(z, -8.75) ? 'm' : 'd';
  }
  if (ax < 1.3 && Math.hypot(y - 1.9, z - 1.6) < 0.75)
    return ax > 1 ? 'd' : near(ax, 0.25) || near(ax, 0.75) ? 'k' : 'm';
  if (y > 1 && ell(ax, y, z, 0, 1.3, -2.5, 1, 0.9, 2)) return near(z, -2.25) ? 'k' : 'g';
  if (ax < 2.5 && Math.abs(y) < 1.5 && z > -7.6 && z < 5.5 && ax + Math.abs(y) < 3.3) {
    if (z < -6.9) return 'd';
    if (y > 1.1 && z > 0.4 && z < 1.1) return 's';
    if (near(z, -4.75) || near(z, 0.75) || near(z, 3.75)) return 'l';
    return 'p';
  }
  if (ax > 2.4 && ax < 6.1 && y > -1.5 && y < -0.5) {
    const zle = -0.4 + (ax - 2.5) * 0.15;
    if (z > zle && z < 4.5) return z > 3.6 ? 'd' : near(ax, 4.25) ? 'l' : 'p';
  }
  if (ax > 5.4 && ax < 6.6 && y > -1.5 && y < 0.6 && z > -2.6 && z < 0.6)
    return z < -1.4 && y > -0.6 && y < 0 ? null : 'd';
  if (Math.abs(ax - 3) < 0.26 && y > -0.5 && y < 2.5 && z > 2.6 + (y + 0.5) * 0.3 && z < 5.4) return y > 2 ? 's' : 'd';
  {
    const d = Math.hypot(ax - 6, y + 1);
    if (d < 0.38 && z > -2.8 && z < -1.2) return 'w';
  }
  return null;
}

// AEGIS: heavy hull behind a curved shield bow with a glowing emitter grid
function aegisFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 1.4, 0, 1, 6.4, 7.5))) return c;
  if ((c = nozzle(ax, y, z, 5, -0.5, 0.8, 5.4, 6.5))) return c;
  {
    const zc = -10.3 + (ax * ax + y * y) * 0.035;
    if ((ax / 5.7) ** 2 + (y / 3.7) ** 2 < 1 && Math.abs(z - zc) < 0.55) {
      if (ax < 1.3 && Math.abs(y) < 0.9) return 'w';
      if (z < zc && (Math.round(ax * 2) % 3 === 0 || Math.round((y + 4) * 2) % 3 === 0)) return 's';
      return (ax / 5.7) ** 2 + (y / 3.7) ** 2 > 0.82 ? 'm' : 'd';
    }
  }
  if (Math.abs(ax - 3) < 0.3 && Math.abs(Math.abs(y) - 2) < 0.3 && z > -9.8 && z < -7.9) return 'm';
  if (y > 2.4 && ell(ax, y, z, 0, 2.5, -1.5, 1.3, 0.9, 1.9)) return near(z, -1.25) ? 'k' : 'g';
  if (ax < 0.3 && y > 2.4 && y < 5 && z > 0.6 && z < 5.4) return y > 4.6 && z < 1.6 ? 's' : 'd';
  if (ax < 3.5 && Math.abs(y) < 2.5 && z > -8.6 && z < 6.4 && ax + Math.abs(y) < 5.2) {
    if (z < -7.9) return 'd';
    if (near(z, -4.75) || near(z, -0.75) || near(z, 3.25)) return 'l';
    if (y < -2 && ax < 1) return 'k';
    return 'p';
  }
  if (ax > 3.4 && ax < 6.6 && Math.abs(y) < 1.5 && z > -4.6 && z < 5.4 && ax - 3.5 < 1.5 + Math.abs(z) * 0) {
    if (near(y, 1.25) && ax > 4.4 && z > -3.5 && z < 3.5) return 's';
    if (near(z, 0.25)) return 'l';
    return 'd';
  }
  {
    const d = Math.hypot(ax - 6, y);
    if (d < 0.42 && z > -6.6 && z < -4.4) return z < -6 ? 'w' : 'm';
  }
  return null;
}

// PRISM: faceted hexagonal hull, a crystal lens for a nose, crystal wingtips
function prismFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 0, 0, 0.95, 4.4, 5.5))) return c;
  if (oct(ax, y, z, 0, 0, -8.4, 1.3, 2.3, 2)) return (Math.round(y * 2) + Math.round(z * 2)) % 2 ? 'w' : 's';
  if (z > -7.1 && z < -6.3 && Math.hypot(ax, y) < 1.6) return Math.hypot(ax, y) > 1.2 ? 'm' : 'd';
  if (oct(ax, y, z, 7.1, -1, 2.5, 0.7, 1.5, 1.1)) return 'w';
  if (y > 1.1 && ell(ax, y, z, 0, 1.3, -2, 0.8, 0.8, 1.6)) return 'g';
  if (ax < 1.6 && ax * 0.58 + Math.abs(y) < 1.45 && z > -6.4 && z < 4.5) {
    if (y > 0.8 && z > -0.6 && z < 3.6) return 's';
    if (near(z, -4.25) || near(z, -0.75) || near(z, 2.75)) return 'l';
    return 'p';
  }
  if (ax > 1.4 && ax < 6.6 && near(y, -0.75)) {
    const s = ax - 2,
      zle = -2 + s * 0.95;
    if (z > zle && z < 3.5) return z < zle + 0.5 ? 'd' : near(ax, 4.25) ? 'l' : 'p';
  }
  if (ax > 1.4 && ax < 2.6 && near(y, 0.25) && z > -0.4 && z < 3.4) return 's';
  {
    const d = Math.hypot(ax - 5, y + 1);
    if (d < 0.35 && z > -1.6 && z < 0.6) return z < -1 ? 'w' : 'm';
  }
  return null;
}

// SAPPER: squat minelayer, two belly racks of armed mines, a rear dispenser chute
function sapperFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 1.5, 0.5, 0.7, 5.4, 6.4))) return c;
  for (const mz of [-1.2, 0.9, 3]) {
    const d = Math.hypot(ax - 4, y + 2.6, z - mz);
    if (d < 0.62) return d < 0.3 && y < -2.9 ? 's' : 'k';
  }
  if (Math.abs(ax - 4) < 0.3 && near(y, -1.75) && z > -2.2 && z < 4) return 'm';
  if (ax < 1.3 && y > -2.6 && y < -0.4 && z > 5.4 && z < 7.6)
    return y < -2.1 && ax < 0.8 && z > 6.9 ? 'k' : near(z, 6.25) ? 's' : 'd';
  if (y > 1 && ell(ax, y, z, 0, 1.2, -3.5, 1.2, 0.85, 2.1)) return near(z, -3.25) ? 'k' : 'g';
  if (ax < 2.5 && y > -2.5 && y < 1.5 && z > -7.6 && z < 5.5 && ax + Math.abs(y + 0.5) < 3.4) {
    if (z < -7) return 'd';
    if (near(z, -4.75) || near(z, -0.75) || near(z, 2.75)) return 'l';
    if (y < -2 && ax < 1) return 'k';
    return 'p';
  }
  if (z > -10.6 && z < -7.4 && ax + Math.abs(y + 0.6) < 0.4 + (z + 10.6) * 0.38) return 'd';
  if (ax > 2.4 && ax < 5.6 && y > -2.5 && y < -0.5 && z > -2.6 + (5.6 - ax) * 0 && z < 5.5) {
    if (near(y, -0.75) && ax > 4.4 && z > -0.6 && z < 4.4) return 's';
    if (near(z, 1.75)) return 'l';
    return 'd';
  }
  if (ax > 5.4 && ax < 6.6 && near(y, -0.75) && z > -0.4 && z < 3.6) return 'p';
  if (ax < 0.6 && near(y, -2.75) && z > -6 && z < -2) return Math.round(z * 2) & 1 ? 'w' : 'm';
  {
    const d = Math.hypot(ax - 6, y + 1);
    if (d < 0.36 && z > -3.6 && z < -0.4) return z < -3 ? 'w' : 'm';
  }
  return null;
}

// BREAKER: slim hull threaded through a true EMP halo ring with glowing coil segments and spokes
function breakerFine(ax, y, z, x) {
  let c;
  if ((c = nozzle(ax, y, z, 0, 0, 0.95, 5.4, 6.5))) return c;
  {
    const r = Math.hypot(ax, y),
      q = r - 4.2;
    if (q * q + (z - 0.5) ** 2 < 0.75 * 0.75) {
      const a = Math.atan2(y, x);
      return Math.round(a / (Math.PI / 12)) % 2 ? 's' : 'm';
    }
    if (r > 1.2 && r < 3.8 && Math.abs(z - 0.5) < 0.3 && (Math.abs(ax - Math.abs(y)) < 0.3 || ax < 0.26)) return 'k';
  }
  if (ax < 0.4 && y > 4.4 && y < 5.4 && z > -0.6 && z < 1.6) return 'w';
  if (y > 0.9 && ell(ax, y, z, 0, 1.1, -4, 0.75, 0.7, 1.7)) return 'g';
  if (z > -10.6 && z < 5.5) {
    let hw = 1.5,
      h = 1.5;
    if (z < -7.5) {
      const t = (z + 10.6) / 3.1;
      hw = 0.25 + 1.25 * t;
      h = 0.25 + 1.25 * t;
    }
    if (ax < hw && Math.abs(y) < h && ax + Math.abs(y) < hw + h - 0.7) {
      if (z < -9.6) return 'd';
      if (near(z, -5.75) || near(z, -1.75) || near(z, 2.75)) return 'l';
      return 'p';
    }
  }
  if (ax > 1.4 && ax < 3.6 && near(y, -0.75) && z > 1.6 && z < 5.4) return z > 4.6 ? 'd' : 'p';
  {
    const d = Math.hypot(ax - 3, y + 1);
    if (d < 0.36 && z > -6.6 && z < -2.4) return z < -6 ? 'w' : 'm';
  }
  return null;
}

// BREACHER: armoured brick behind a ridged chisel ram, overlapping flank plates, hazard stripes
function breacherFine(ax, y, z, x) {
  let c;
  if ((c = nozzle(ax, y, z, 1.6, 0.9, 0.85, 6.4, 7.5))) return c;
  if ((c = nozzle(ax, y, z, 1.6, -0.9, 0.85, 6.4, 7.5))) return c;
  if (z > -11.6 && z < -5.9) {
    const t = (z + 11.6) / 5.7;
    if (ax < 0.25 + 3.1 * t && Math.abs(y) < 0.25 + 2.2 * t) {
      if (z < -10.9) return 'm';
      if (Math.round((z + 12) * 1.4) % 2 === 0 && ax + Math.abs(y) > 0.4 + 3.6 * t - 0.9) return 'm';
      return 'd';
    }
  }
  if (z > -6.6 && z < -5.4 && ax < 3.6 && Math.abs(y) < 2.6) return Math.floor((x + y) * 1.5 + 60) & 1 ? 'd' : 's';
  if (y > 2.4 && ell(ax, y, z, 0, 2.5, -1.5, 1.2, 0.9, 1.8)) return near(z, -1.25) ? 'k' : 'g';
  if (ax < 3.5 && Math.abs(y) < 2.5 && z > -6.6 && z < 6.4 && ax + Math.abs(y) < 5.3) {
    if (y > 2.1 && z > 0.6 && z < 2.4 && ax < 3) return 's';
    if (near(z, -2.25) || near(z, 2.25)) return 'l';
    return 'p';
  }
  for (const pz of [-5, -2.4, 0.2]) {
    if (ax > 3.4 && ax < 4.6 + (z - pz) * 0.25 && Math.abs(y) < 2.3 && z > pz && z < pz + 2.8)
      return near(z, pz + 0.25) ? 'm' : 'd';
  }
  {
    const d = Math.hypot(ax - 6, y + 1);
    if (d < 0.4 && z > -3.6 && z < 0.5) return z < -3 ? 'w' : 'm';
    if (ax > 4.4 && ax < 5.9 && near(y, -1.25) && z > -1.5 && z < 0.4) return 'k';
  }
  return null;
}

// ANCHOR: light hull with drooping wings and a dorsal anchor pylon carrying a beacon orb
function anchorFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 0, -0.5, 0.85, 4.4, 5.5))) return c;
  if (ell(ax, y, z, 0, 4.7, 3.5, 0.6, 0.6, 0.6)) return 's';
  if (ax < 0.3 && y > 0.4 && y < 4.3 && z > 2.9 && z < 4.1) return near(y, 2.25) ? 'm' : 'd';
  if (y > 3.6 && y < 4.3 && ax < 2.3 && z > 2.9 && z < 4.1) return 'd';
  if (ax > 1.7 && ax < 2.3 && y > 3.6 && y < 5 && z > 2.9 && z < 4.1) return y > 4.6 ? 's' : 'd';
  if (y > 0.1 && ell(ax, y, z, 0, 0.3, -3, 0.75, 0.7, 1.6)) return 'g';
  if (z > -9.6 && z < 4.5) {
    let hw = 1.5,
      top = 0.5,
      bot = -1.5;
    if (z < -6.5) {
      const t = (z + 9.6) / 3.1;
      hw = 0.2 + 1.3 * t;
      top = -0.3 + 0.8 * t;
      bot = -0.8 - 0.7 * t;
    }
    if (ax < hw && y < top && y > bot && ax + (y - top) * -1 < hw + 0.8) {
      if (near(z, -3.75) || near(z, 0.75)) return 'l';
      if (y < -1.1 && ax < 0.5) return 's';
      return 'p';
    }
  }
  if (ax > 1.4 && ax < 6.6) {
    const s = ax - 1.5,
      yc = -0.9 - s * 0.32,
      zle = -1.8 + s;
    if (Math.abs(y - yc) < 0.3 && z > zle && z < 1.6 + s) {
      if (ax > 5.6) return 's';
      if (z < zle + 0.5) return 'd';
      return near(ax, 3.75) ? 'l' : 'p';
    }
  }
  {
    const d = Math.hypot(ax - 4, y + 1.9);
    if (d < 0.35 && z > -1.6 && z < 1.2) return z < -1 ? 'w' : 'm';
  }
  return null;
}

// ORACLE: slim hull with a big dorsal sensor dish and a glowing eye, very long sensor wings
function oracleFine(ax, y, z) {
  let c;
  if ((c = nozzle(ax, y, z, 0, 0, 0.95, 5.4, 6.5))) return c;
  if (ell(ax, y, z, 0, 5.6, -0.2, 0.45, 0.45, 0.45)) return 'w';
  if (ax < 0.26 && y > 2.4 && y < 5.2 && Math.abs(z - 0.5) < 0.3) return 'm';
  {
    const rr = ax * ax + (z - 0.5) ** 2,
      yd = 2.9 + rr * 0.13;
    if (rr < 3.4 * 3.4 && y > yd - 0.45 && y < yd + 0.45)
      return rr > 2.9 * 2.9 ? 'm' : rr < 1.4 ? 'k' : Math.round(Math.sqrt(rr) * 2) % 2 ? 'd' : 'l';
  }
  if (y > 0.9 && ell(ax, y, z, 0, 1.1, -4, 0.8, 0.7, 1.6)) return 'g';
  if (z > -9.6 && z < 5.5) {
    let hw = 1.5,
      h = 1.5;
    if (z < -6.5) {
      const t = (z + 9.6) / 3.1;
      hw = 0.2 + 1.3 * t;
      h = 0.25 + 1.25 * t;
    }
    if (ax < hw && Math.abs(y) < h && ax + Math.abs(y) < hw + h - 0.6) {
      if (near(z, -1.75) || near(z, 2.25)) return 'l';
      if (y > 1.1 && z > -1 && z < 2.5) return 'd';
      return 'p';
    }
  }
  if (ax > 1.4 && ax < 8.6 && near(y, 0.25) && z > 0.6 + (ax - 1.5) * 0.12 && z < 3.5)
    return z > 2.9 ? 'd' : near(ax, 5.25) ? 'l' : 'p';
  if (ax > 8.4 && ax < 9.1 && Math.abs(y - 0.25) < 0.8 && z > -0.6 && z < 3.6) return z < 0.2 ? 'w' : 's';
  {
    const d = Math.hypot(ax - 5, y);
    if (d < 0.35 && z > -0.6 && z < 1.5) return z < 0 ? 'w' : 'm';
  }
  return null;
}

// FURNACE: blunt heavy hull whose flanks are stacks of radiator fins glowing with engine heat
function furnaceFine(ax, y, z) {
  let c;
  if (z > 5.4 && z < 6.6 && ax < 2.6 && Math.abs(y) < 2.6)
    return ax < 2 && Math.abs(y) < 2 && z < 6.1 ? 'e' : ax < 2.1 && Math.abs(y) < 2.1 && z > 6 ? null : 'k';
  if (ax > 2.4 && ax < 4.6 && Math.abs(y) < 2.8 - (ax - 2.5) * 0.5 && z > -3.6 && z < 4.6) {
    const fin = Math.round((z + 4) * 2) % 2 === 0;
    if (fin) return ax > 4.1 ? 'm' : 'd';
    return ax < 3.6 ? 'e' : null;
  }
  if (y > 2.4 && ell(ax, y, z, 0, 2.5, -2.5, 1, 0.9, 1.8)) return near(z, -2.25) ? 'k' : 'g';
  if (y > 2.4 && y < 3.1 && ax < 2.1 && z > 0.6 && z < 3.4) return 's';
  if (ax < 2.5 && Math.abs(y) < 2.5 && z > -7.6 && z < 5.5 && ax + Math.abs(y) < 4.2) {
    if (z < -6.9) return 'd';
    if (near(z, -5.25) || near(z, -3.75)) return 'l';
    return 'p';
  }
  if (z > -10.6 && z < -7.4 && ax < 1.6 && Math.abs(y) < 1.6 - (z < -9.6 ? 0.6 : 0)) return z < -10 ? 'k' : 'd';
  if (ax > 4.4 && ax < 6.6 && near(y, -0.75) && z > -0.4 + (ax - 4.5) * 0.4 && z < 4.5) return ax > 6.1 ? 'd' : 'p';
  {
    const d = Math.hypot(ax - 6, y + 1);
    if (d < 0.42 && z > -1.6 && z < 0.6) return z < -1 ? 'w' : 'm';
  }
  return null;
}

const HULL_BOX = {
  'interceptor': [-8, 8, -2, 4, -11, 6],
  'fighter': [-10, 10, -3, 5, -10, 8],
  'frigate': [-8, 8, -3, 9, -13, 9],
  'recon': [-8, 8, -2, 3, -12, 5],
  'mirage': [-7, 7, -1, 5, -11, 5],
  'engineer': [-6, 6, -3, 6, -8, 5],
  'lancer': [-8, 8, -2, 2, -16, 7],
  'harpoon': [-7, 7, -2, 3, -14, 6],
  'aegis': [-7, 7, -4, 5, -11, 7],
  'prism': [-8, 8, -3, 3, -11, 5],
  'sapper': [-7, 7, -4, 2, -11, 7],
  'breaker': [-5, 5, -5, 6, -11, 6],
  'breacher': [-7, 7, -3, 3, -12, 7],
  'anchor': [-7, 7, -3, 5, -10, 5],
  'oracle': [-10, 10, -2, 6, -10, 6],
  'furnace': [-7, 7, -3, 3, -11, 6],
};
const FINE_FN = {
  interceptor: interceptorFine,
  fighter: fighterFine,
  frigate: frigateFine,
  recon: reconFine,
  mirage: mirageFine,
  engineer: engineerFine,
  lancer: lancerFine,
  harpoon: harpoonFine,
  aegis: aegisFine,
  prism: prismFine,
  sapper: sapperFine,
  breaker: breakerFine,
  breacher: breacherFine,
  anchor: anchorFine,
  oracle: oracleFine,
  furnace: furnaceFine,
};
// cube list [x,y,z,shade] in 0.21 m cubes, cached per hull. Shades: p paint, d trim, g canopy, s team light, w weapon, e engine, l seam, m greeble, k recess
const SHIPVOX = {};
function shipVox(h) {
  return SHIPVOX[h] || (SHIPVOX[h] = fine(FINE_FN[h] || fighterFine, HULL_BOX[h] || HULL_BOX.fighter));
}
// damage stages knock voxels off, outer ones first; same order every time so stages only ever add holes
function cutOrder(h) {
  const list = shipVox(h);
  let mx = 1;
  for (const v of list) mx = Math.max(mx, Math.hypot(v[0], v[1], v[2]));
  return list
    .filter(v => v[3] !== 'g')
    .map(v => [v, ((hsh(v[0] + 3, v[1], v[2]) % 1000) / 1000) * 0.6 + Math.hypot(v[0], v[1], v[2]) / mx])
    .sort((a, b) => b[1] - a[1])
    .map(x => key(x[0][0], x[0][1], x[0][2]));
}
const CUTS = {};
function cutSet(h, stage) {
  const o = CUTS[h] || (CUTS[h] = cutOrder(h));
  return new Set(o.slice(0, Math.floor(o.length * 0.1 * stage)));
}
const SHIPGEO = new Map(),
  SHIP_OFF = new T.Matrix4().makeTranslation(-VOX / 2, -VOX / 2, -VOX / 2);
function shipGeo(lo, teamHex, stage) {
  if (lo.skin && GARDEN_DATA[lo.skin]) return gardenGeo(lo);
  const k = [lo.hull, lo.paint, lo.trim, lo.eng, lo.wep, teamHex, stage].join('|');
  let g = SHIPGEO.get(k);
  if (g) return g;
  const cut = cutSet(lo.hull, stage),
    list = shipVox(lo.hull).filter(v => !cut.has(key(v[0], v[1], v[2]))),
    solid = new Set(list.map(v => key(v[0], v[1], v[2])));
  const tc = new T.Color(teamHex),
    pc = new T.Color(PAINTS[lo.paint][1]),
    dc = new T.Color(PAINTS[lo.trim === undefined ? 6 : lo.trim][1]),
    C = {
      p: pc,
      d: dc,
      g: tc,
      e: new T.Color(S.ENGINES[lo.eng || 0][1]),
      s: tc,
      w: new T.Color(WEAPONS[lo.wep].col),
      l: pc.clone().multiplyScalar(0.68),
      m: dc.clone().lerp(new T.Color(0x9aa3ad), 0.45),
      k: dc.clone().lerp(new T.Color(0x06080b), 0.55),
    }; // seams, greebles, recesses come from paint and trim
  const body = [],
    glow = [],
    all = [],
    hullPaint = S.FINISHES[PAINTS[lo.paint][2]],
    trimPaint = S.FINISHES[PAINTS[lo.trim ?? 6][2]],
    finish = hullPaint || trimPaint ? [[], [], [], []] : [[], [], []];
  let ez = 0;
  for (const [x, y, z, kk] of list) {
    const painted = kk === 'p' || kk === 'l' ? PAINTS[lo.paint] : kk === 'd' || kk === 'm' ? PAINTS[lo.trim] : null;
    const finishInfo = painted && S.FINISHES[painted[2]];
    let c = C[kk];
    if (finishInfo?.patterned) {
      const vein = Math.sin(z * 0.7 + Math.abs(x) * 0.85 + y * 0.28);
      const stencil = painted[2] === 'squadStencil';
      const accent = stencil
        ? '#ffc278'
        : finishInfo.family === 'pearlCase'
          ? '#b8ffed'
          : finishInfo.tier === 4
            ? '#ffb24e'
            : '#a5d6ff';
      const blend = stencil
        ? vein > 0.55
          ? 0.85
          : 0
        : finishInfo.tier === 4
          ? Math.max(0, vein - 0.62) * 2.3
          : (1 + vein) * 0.09 * (finishInfo.tier - 1);
      c = c.clone().lerp(new T.Color(accent), blend);
    }
    const j = 1 + ((hsh(x, y, z) % 7) - 3) * 0.015,
      v = [x, y, z, c.r * j, c.g * j, c.b * j];
    all.push(v);
    ('ges'.includes(kk) ? glow : body).push(v);
    if (!'ges'.includes(kk)) {
      let group = kk === 'k' ? 2 : 'mw'.includes(kk) ? 1 : 0;
      if (finish.length === 4 && (kk === 'd' || (kk === 'm' && trimPaint))) group = 3;
      finish[group].push(v);
    }
    if (kk === 'e') ez = Math.max(ez, z);
  }
  g = {
    body: geoOf([voxGeo(body, VOX, solid, SHIP_OFF)]),
    glow: geoOf([voxGeo(glow, VOX, solid, SHIP_OFF)]),
    all,
    ez,
    finish,
    hullPaint,
    trimPaint,
    solid,
  };
  SHIPGEO.set(k, g);
  return g;
}
// meshes share cached geometry; only the engine glow sprite is per ship
function buildShip(lo, teamHex, stage = 0, livery = '') {
  const sg = shipGeo(lo, teamHex, stage),
    g = new T.Group();
  g.scale.setScalar(HULLS[lo.hull].size);
  g.add(new T.Mesh(sg.body, MAT_BODY));
  g.add(new T.Mesh(sg.glow, MAT_GLOW));
  const eng = new T.Sprite(
    new T.SpriteMaterial({ map: GLOW, color: 0xffb070, depthWrite: false, blending: T.AdditiveBlending }),
  );
  eng.position.set(0, 0.2, (sg.ez + 1) * VOX);
  g.add(eng);
  // engine flame: the chosen engine colour, warmer at idle and paler on boost
  const ec = new T.Color(S.ENGINES[lo.eng || 0][1]);
  eng.material.color.copy(ec);
  g.userData = {
    all: sg.all,
    eng,
    visualShip: sg,
    ecIdle: lo.trail
      ? new T.Color(S.TRAILS[lo.trail].edge)
      : ec.clone().lerp(new T.Color(0xff8040), lo.eng ? 0.25 : 0.45),
    ecBoost: lo.trail ? new T.Color(S.TRAILS[lo.trail].core) : ec.clone().lerp(new T.Color(0xffffff), 0.35),
  };
  if (sg.hullPaint || sg.trimPaint) applyShipFinish(g, VIS.active && VIS.features.materials);
  addLandingGear(g, lo);
  if (livery) dressShip(g, lo, livery);
  return g;
}

// ---------- effects
const dummy = new T.Object3D();
const BMAX = 1200,
  bolts = new T.InstancedMesh(
    new T.BoxGeometry(1, 1, 1),
    new T.MeshBasicMaterial({ transparent: true, blending: T.AdditiveBlending, depthWrite: false }),
    BMAX,
  );
const PMAX = 1600,
  parts = new T.InstancedMesh(new T.BoxGeometry(1, 1, 1), new T.MeshBasicMaterial(), PMAX);
for (const im of [bolts, parts]) {
  im.instanceMatrix.setUsage(T.DynamicDrawUsage);
  for (let i = 0; i < im.count; i++) im.setColorAt(i, new T.Color(1, 1, 1));
  im.count = 0;
  im.frustumCulled = false;
  scene.add(im);
}
let PCAP = PMAX,
  pN = 0;
const PP = [];
for (let i = 0; i < PMAX; i++)
  PP.push({ p: new T.Vector3(), v: new T.Vector3(), c: new T.Color(), life: 0, max: 1, s: 1, drag: 0.6, ax: 0, ay: 0 });
function spawnP(p, v, life, size, col, drag = 0.6) {
  const o = pN < PCAP ? PP[pN++] : PP[(Math.random() * pN) | 0];
  o.p.copy(p);
  o.v.copy(v);
  o.life = o.max = life;
  o.s = size;
  if (typeof col === 'number') o.c.setHex(col);
  else o.c.copy(col);
  o.drag = drag;
  o.ax = rnd(-4, 4);
  o.ay = rnd(-4, 4);
}
const FL = [];
let flI = 0;
for (let i = 0; i < 48; i++) {
  const s = new T.Sprite(
    new T.SpriteMaterial({ map: GLOW, depthWrite: false, blending: T.AdditiveBlending, transparent: true }),
  );
  s.visible = false;
  s.frustumCulled = false;
  scene.add(s);
  FL.push({ s, life: 0, max: 1, size: 1 });
}
function flash(p, size, col, life = 0.35) {
  const q = me.set.quality;
  if (q !== 'high' && size < 4 && (q === 'low' || Math.random() < 0.5)) return;
  if (q === 'low') size *= 0.75;
  const f = FL[flI++ % FL.length];
  f.s.position.copy(p);
  f.s.material.color.setHex(col);
  f.s.material.opacity = 1;
  f.s.scale.setScalar(size);
  f.s.visible = true;
  f.life = f.max = life;
  f.size = size;
}
const projs = [],
  PFREE = [];
function newProj(o, v, w, team, mine, slot, wep) {
  const b = PFREE.pop() || { p: new T.Vector3(), q: new T.Vector3(), v: new T.Vector3(), col: new T.Color() };
  b.p.copy(o);
  b.q.copy(o);
  b.v.copy(v);
  b.col.setHex(w.col);
  b.life = w.life;
  b.team = team;
  b.mine = mine;
  b.hm = null;
  b.hA = 0;
  b.slot = slot;
  b.wep = wep;
  b.size = w.size;
  b.splash = w.splash || 0;
  b.len = w.spd > 1000 ? 16 : w.size * 5;
  b.rocket = !!w.rocket;
  b.prox = w.rocket ? 3 : 0;
  b.sm = 0;
  projs.push(b);
  return b;
}
// Pulse Laser beams: one entry per ship gun while its beam is held. The direction is kept in the ship's own frame so the beam turns with
// the ship between damage ticks. Your own beam is predicted (length traced here against what you see); others come from 'bz' events.
const BEAMS = new Map(),
  BEAM_TTL = 0.18,
  _bmL = new T.Vector3(),
  _bmM = new T.Vector3(),
  _bmE = new T.Vector3(),
  _bmD = new T.Vector3(),
  _bmQ = new T.Quaternion(),
  _bmWall = { p: null, n: new T.Vector3(), r: new T.Vector3(), u: new T.Vector3() },
  _bmC = new T.Color(),
  _bmW = new T.Color(1, 1, 1);
function beamSet(s, slot, dir, len, hit, q) {
  const k = s.id * 2 + slot;
  let e = BEAMS.get(k);
  if (!e) {
    e = { s, slot, loc: new T.Vector3(), len: 0, hit: 0, ttl: 0 };
    BEAMS.set(k, e);
  }
  e.s = s;
  e.loc.copy(dir).applyQuaternion(_bmQ.copy(q || s.q).invert());
  e.len = len;
  e.hit = hit;
  e.ttl = BEAM_TTL;
  return e;
}
// your own held beam between ticks: keep it aimed where the latest input points
function beamHold(s, slot, dir) {
  const e = BEAMS.get(s.id * 2 + slot);
  if (e && e.ttl > 0 && !(slot ? s.oh2 : s.oh)) {
    e.loc.copy(dir).applyQuaternion(_bmQ.copy(s.q).invert());
    e.ttl = Math.max(e.ttl, BEAM_TTL * 0.6);
  }
}
function beamTrace(s, slot, o, dir) {
  syncLocalHubRocks();
  const L = S.beamWorld(o, dir, S.srange(s, slot), rocks, G.sector ? G.mined : null),
    h = S.beamShips(o, dir, L, G.ships, s.team, s, x => (x.hid ? null : x.pos));
  for (const item of G.obj?.values() || []) {
    const a = item.a;
    if (!['w', 'm', 'b'].includes(item.k) || (item.k === 'w' ? a[11] : a[5]) === s.team) continue;
    let t;
    if (item.k === 'w') {
      if (a[12] <= 0) continue;
      _bmWall.p = item.m.position;
      _bmWall.n.set(a[5], a[6], a[7]);
      _bmWall.u.set(a[8], a[9], a[10]);
      _bmWall.r.crossVectors(_bmWall.u, _bmWall.n);
      t = S.beamWall(o, dir, _bmWall, h.t);
    } else t = S.beamSphere(o, dir, item.m.position, item.k === 'm' ? 2.5 : 3.5, h.t);
    if (t < h.t) {
      h.t = t;
      h.s = null;
    }
  }
  for (const item of G.tur?.values() || []) {
    if (item.team === s.team || item.hp <= 0) continue;
    const t = S.beamSphere(o, dir, item.m.position, S.TUR_SIZE, h.t);
    if (t < h.t) {
      h.t = t;
      h.s = null;
    }
  }
  return h;
}
// where a beam starts and ends this frame; writes the centre muzzle to _bmM and the end point to _bmE
function beamEnds(e) {
  const s = e.s,
    pos = s === P ? P.vpos : s.pos,
    q = s === P ? P.vq : s.q;
  _bmD.copy(e.loc).applyQuaternion(q);
  const g = (e.slot ? GUNS2 : GUNS)[s.lo && s.lo.hull];
  if (g)
    _bmM
      .set(0, g[1] * VOX, g[2] * VOX)
      .multiplyScalar(s.def ? s.def.size : 1)
      .applyQuaternion(q)
      .add(pos);
  else _bmM.copy(pos).addScaledVector(_bmD, (s.r || 4) + 2);
  _bmE.copy(_bmM).addScaledVector(_bmD, e.len);
  return g;
}
function beamFx(e, w) {
  beamEnds(e);
  if (e.hit || e.len < S.srange(e.s, e.slot) - 1) {
    flash(_bmE, e.hit ? 2.6 : 1.6, w.col, 0.09);
    for (let i = 0; i < 2; i++)
      spawnP(_bmE, _bmL.set(rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)).multiplyScalar(18), 0.25, 0.22, w.col, 2);
  }
}
// draws every live beam into the bolt instances from index n; returns the next free index
function beamDraw(dt, n) {
  for (const [k, e] of BEAMS) {
    e.ttl -= dt;
    const s = e.s;
    if (e.ttl <= 0 || !s.alive || s.hid || !G.byId.has(s.id)) {
      BEAMS.delete(k);
      continue;
    }
    const w = S.wepOf(s.lo, e.slot);
    if (!w || !w.beam) {
      BEAMS.delete(k);
      continue;
    }
    const g = beamEnds(e),
      fade = Math.min(1, e.ttl / (BEAM_TTL * 0.4)),
      fl = 0.85 + 0.15 * Math.sin(G.t * 55 + k);
    const sides = g && g[0] ? [-1, 1] : [0];
    for (const sd of sides) {
      if (n + 2 > BMAX) return n;
      _bmL
        .set(g ? g[0] * sd * VOX : 0, 0, 0)
        .multiplyScalar(s.def ? s.def.size : 1)
        .applyQuaternion(s === P ? P.vq : s.q)
        .add(_bmM);
      const len = _bmL.distanceTo(_bmE);
      if (len < 0.5) continue;
      dummy.position.copy(_bmL).add(_bmE).multiplyScalar(0.5);
      dummy.lookAt(_bmE);
      dummy.scale.set(0.55 * fl, 0.55 * fl, len);
      dummy.updateMatrix();
      bolts.setMatrixAt(n, dummy.matrix);
      bolts.setColorAt(n, _bmC.setHex(w.col).multiplyScalar(0.5 * fade));
      n++;
      dummy.scale.set(0.17, 0.17, len);
      dummy.updateMatrix();
      bolts.setMatrixAt(n, dummy.matrix);
      bolts.setColorAt(n, _bmC.copy(_bmW).multiplyScalar(0.9 * fade));
      n++;
    }
  }
  return n;
}
const MISG = new T.BoxGeometry(0.55, 0.55, 2.4),
  MAT_MIS = new T.MeshBasicMaterial({ color: 0xfff2d0 });
