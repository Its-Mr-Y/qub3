// WebGL graphics settings. No gameplay or collision changes.
const VIS_FEATURES = {
  materials: 'Ship finishes',
  bloom: 'Selective bloom',
  shadows: 'Ship + asteroid shadows',
  combat: 'Engine exhaust + shield impacts',
  atmosphere: 'Gas cloud atmosphere',
  detail: 'Crevice shading + surface detail',
};
const VIS = {
  active: false,
  ready: false,
  error: '',
  features: Object.fromEntries(Object.keys(VIS_FEATURES).map(k => [k, me.set.visualFeatures?.[k] !== false])),
  envs: new Map(),
  sector: null,
  pipe: null,
  shadowPad: -1,
  stats: { before: null, after: null },
  times: [],
  cpu: [],
  skipUntil: 0,
};
const VIS_BASE = {
  environment: scene.environment,
  environmentIntensity: scene.environmentIntensity,
  sunPosition: sun.position.clone(),
  sunTarget: sun.target.position.clone(),
};
// One local sun map, bounded independently of render scale or sector size.
const VIS_SHADOW_LEVELS = {
  low: { radius: 96, map: 1024, hz: 30, calls: 48, triangles: 100000 },
  medium: { radius: 144, map: 2048, hz: 45, calls: 96, triangles: 240000 },
  high: { radius: 192, map: 2048, hz: 60, calls: 160, triangles: 500000 },
};
const VIS_SHADOW = {
  quality: '',
  sector: null,
  last: -Infinity,
  updates: 0,
  calls: 0,
  triangles: 0,
  candidates: 0,
  skipped: 0,
  casters: [],
  center: new T.Vector3(),
  sphere: new T.Sphere(),
  offset: new T.Vector3(),
  direction: VIS_BASE.sunPosition.clone().sub(VIS_BASE.sunTarget).normalize(),
  right: new T.Vector3(),
  up: new T.Vector3(),
};
VIS_SHADOW.right.crossVectors(new T.Vector3(0, 1, 0), VIS_SHADOW.direction).normalize();
VIS_SHADOW.up.crossVectors(VIS_SHADOW.direction, VIS_SHADOW.right);
const VIS_MATS = [
  new T.MeshPhysicalMaterial({
    vertexColors: true,
    metalness: 0.16,
    roughness: 0.4,
    clearcoat: 0.32,
    clearcoatRoughness: 0.22,
    envMapIntensity: 0.85,
  }),
  new T.MeshStandardMaterial({ vertexColors: true, metalness: 0.92, roughness: 0.18, envMapIntensity: 1.65 }),
  new T.MeshStandardMaterial({ vertexColors: true, metalness: 0.08, roughness: 0.88, envMapIntensity: 0.4 }),
];
const paintMaterials = new Map();
function paintMaterial(paint, enhanced) {
  if (!paint) return enhanced ? VIS_MATS[0] : MAT_BODY;
  const key = paint.finishName + (enhanced ? '/physical' : '/basic');
  if (paintMaterials.has(key)) return paintMaterials.get(key);
  const { roughness, metalness } = paint;
  let material;
  if (enhanced) {
    material = new T.MeshPhysicalMaterial({
      vertexColors: true,
      roughness,
      metalness,
      clearcoat: paint.surface === 'metal' ? 0.1 + metalness * 0.22 : (1 - roughness) * 0.11,
      clearcoatRoughness: roughness,
      envMapIntensity: 0.82 + metalness * 0.64,
    });
    material.onBeforeCompile = VIS_MATS[0].onBeforeCompile;
    material.customProgramCacheKey = VIS_MATS[0].customProgramCacheKey;
  } else {
    // A directional-light highlight still distinguishes the finish on the basic renderer.
    const strength = (1 - roughness) * 0.25 + metalness * 0.55;
    material = new T.MeshPhongMaterial({
      vertexColors: true,
      shininess: 3 + 95 * (1 - roughness) ** 2,
      specular: new T.Color(strength, strength, strength),
    });
  }
  paintMaterials.set(key, material);
  return material;
}
function shipFinishMaterials(sg, enhanced) {
  if (!sg.hullPaint && !sg.trimPaint) return enhanced ? (sg.finish ? VIS_MATS : VIS_MATS[0]) : MAT_BODY;
  const cache = enhanced ? 'physicalMaterials' : 'basicMaterials';
  return (sg[cache] ||= [
    paintMaterial(sg.hullPaint, enhanced),
    enhanced ? VIS_MATS[1] : MAT_BODY,
    enhanced ? VIS_MATS[2] : MAT_BODY,
    paintMaterial(sg.trimPaint, enhanced),
  ]);
}
function applyShipFinish(ship, enhanced) {
  const sg = ship.userData.visualShip,
    body = ship.children[0];
  const custom = (sg.hullPaint || sg.trimPaint) && VIS.features.materials;
  const materials = enhanced || custom ? shipFinishMaterials(sg, enhanced) : MAT_BODY;
  body.geometry = enhanced || custom ? visualFinish(sg) : sg.body;
  ship.userData.visualMaterial = materials;
  if (body.material !== MAT_CLOAK) body.material = materials;
}
const VIS_DARK = new WeakMap();
function visualSupported() {
  return !!R && !R.isWebGPURenderer && !(typeof XR !== 'undefined' && XR.on);
}
function visualFinish(sg) {
  if (!sg.finished) {
    if (!sg.finish) {
      sg.finished = sg.body.clone();
      sg.finished.setAttribute(
        'visualCavity',
        new T.Float32BufferAttribute(new Float32Array(sg.body.attributes.position.count), 1),
      );
      return sg.finished;
    }
    const chunks = sg.finish.map(v => voxGeo(v, VOX, sg.solid, SHIP_OFF, true));
    // Steel-colored highlights need a reflective base color, not nearly black paint.
    for (let i = 0; i < chunks[1].C.length; i++)
      chunks[1].C[i] = chunks[1].C[i] * 0.6 + [0.52, 0.58, 0.64][i % 3] * 0.4;
    sg.finished = geoOf(chunks);
    const cavity = new Float32Array(sg.finished.attributes.position.count);
    let start = 0;
    chunks.forEach((c, i) => {
      const n = c.P.length / 3;
      if (n) sg.finished.addGroup(start, n, i);
      cavity.set(c.AO, start);
      start += n;
    });
    sg.finished.setAttribute('visualCavity', new T.BufferAttribute(cavity, 1));
  }
  return sg.finished;
}
function visualEnvironment(name) {
  if (VIS.envs.has(name)) return VIS.envs.get(name).texture;
  const e = new T.Scene(),
    tints = { hub: 0x749eae, haven: 0x709b87, drift: 0xb08a61, rim: 0x985457 },
    tint = tints[name] || 0x7e91a5;
  e.background = new T.Color(tint).multiplyScalar(0.28);
  const resources = [];
  const panel = (w, h, p, color, intensity) => {
    const g = new T.PlaneGeometry(w, h),
      m = new T.MeshBasicMaterial({ color, side: T.DoubleSide });
    m.color.multiplyScalar(intensity);
    resources.push(g, m);
    const o = new T.Mesh(g, m);
    o.position.set(...p);
    o.lookAt(0, 0, 0);
    e.add(o);
  };
  panel(70, 32, [45, 55, -35], 0xffe3ba, 2.6);
  panel(90, 55, [-60, 15, 25], tint, 1.3);
  panel(160, 160, [0, -80, 0], 0x162330, 0.35);
  panel(12, 90, [-40, 30, 55], 0xe0f2ff, 4.5);
  panel(90, 18, [0, 65, 25], 0xdceeff, 2.8);
  panel(90, 40, [0, 20, 65], 0xc9dfeb, 1.8);
  const pmrem = new T.PMREMGenerator(R);
  let target;
  try {
    target = pmrem.fromScene(e, 0.07, 0.1, 200);
  } finally {
    pmrem.dispose();
    resources.forEach(r => r.dispose());
  }
  VIS.envs.set(name, target);
  return target.texture;
}
// The main camera omits this layer. The sun can still see the pilot's hull in cockpit view.
const PILOT_SHADOW_LAYER = 4;
let cockpitCaster = null;
function shadowReceivers(root, enabled) {
  if (root.userData.visualShip) {
    const cloaked = root.children[0].material === MAT_CLOAK;
    root.traverse(mesh => {
      if (!mesh.isMesh) return;
      const materials = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
      const solid =
        !cloaked && !mesh.userData.visualFX && materials.some(mat => !mat.isMeshBasicMaterial && !mat.transparent);
      mesh.userData.visualShadowShip = solid;
      mesh.receiveShadow = enabled && solid;
      if (!mesh.receiveShadow) mesh.castShadow = false;
    });
  } else if (root.userData.visualSurface) {
    root.receiveShadow = enabled;
    if (!enabled) root.castShadow = false;
  }
}
function visualSync() {
  const on = VIS.active,
    finishes = on && VIS.features.materials,
    shadows = visualSupported() && VIS.features.shadows;
  visualExtrasSync();
  scene.traverse(o => {
    const sg = o.userData.visualShip;
    if (sg) applyShipFinish(o, finishes);
    shadowReceivers(o, shadows);
  });
  if (on) {
    const sector = G.sector || 'arena';
    if (VIS.sector !== sector) {
      scene.environment = visualEnvironment(sector);
      scene.environmentIntensity = 0.65;
      VIS.sector = sector;
    }
  }
}
function visualShadow() {
  const state = VIS_SHADOW,
    on = visualSupported() && VIS.features.shadows;
  if (R && !R.isWebGPURenderer) R.shadowMap.enabled = on;
  if (!on) {
    if (cockpitCaster) cockpitCaster.visible = false;
    sun.castShadow = false;
    state.last = -Infinity;
    state.calls = state.triangles = state.candidates = state.skipped = 0;
    for (const m of state.casters) m.castShadow = false;
    state.casters.length = 0;
    VIS.shadowPad = -1;
    return;
  }
  const quality = VIS_SHADOW_LEVELS[me.set.quality] ? me.set.quality : 'high',
    cfg = VIS_SHADOW_LEVELS[quality],
    now = performance.now(),
    focus = G.freecam ? cam.position : P?.pos || cam.position;
  const pilot = P?.mesh,
    body = pilot?.children[0];
  const cockpitHull =
    pilot && cockpitOn() && !P.hid && body?.material !== MAT_CLOAK && !pilot.visible
      ? pilot.userData.visualShip.body
      : null;
  const changed =
    state.quality !== quality ||
    state.sector !== G.sector ||
    !!cockpitCaster?.visible !== !!cockpitHull ||
    (cockpitHull && cockpitCaster?.geometry !== cockpitHull);
  // Never move the light between map refreshes. Refresh immediately after jumps,
  // sector/quality changes or re-enabling, even when the low-quality timer is held.
  if (!changed && now - state.last < 1000 / cfg.hz && state.center.distanceToSquared(focus) < (cfg.radius * 0.25) ** 2)
    return;
  if (state.quality !== quality) {
    if (sun.shadow.map && sun.shadow.map.width !== cfg.map) {
      sun.shadow.map.dispose();
      sun.shadow.map = null;
    }
    sun.shadow.mapSize.set(cfg.map, cfg.map);
    Object.assign(sun.shadow.camera, {
      left: -cfg.radius,
      right: cfg.radius,
      top: cfg.radius,
      bottom: -cfg.radius,
      near: 1,
      far: cfg.radius * 6,
    });
    sun.shadow.camera.updateProjectionMatrix();
  }
  state.quality = quality;
  state.sector = G.sector;
  state.last = now;
  state.updates++;
  state.center.copy(focus);
  // Snap in light-space, so flying does not crawl the texel grid over surfaces.
  const texel = (2 * cfg.radius) / cfg.map;
  for (const axis of [state.right, state.up]) {
    const d = state.center.dot(axis);
    state.center.addScaledVector(axis, Math.round(d / texel) * texel - d);
  }
  sun.castShadow = true;
  sun.target.position.copy(state.center);
  sun.position.copy(state.center).addScaledVector(state.direction, cfg.radius * 3);
  sun.target.updateMatrixWorld();
  if (!VIS.active) scene.traverseVisible(root => shadowReceivers(root, true));
  if (cockpitHull && !cockpitCaster) {
    cockpitCaster = new T.Mesh(cockpitHull, MAT_BODY);
    cockpitCaster.name = 'Pilot hull shadow';
    cockpitCaster.layers.set(PILOT_SHADOW_LAYER);
    cockpitCaster.matrixAutoUpdate = false;
    cockpitCaster.userData.visualShadowShip = true;
    scene.add(cockpitCaster);
  }
  if (cockpitCaster) {
    cockpitCaster.visible = !!cockpitHull;
    if (cockpitHull) {
      body.updateWorldMatrix(true, false);
      cockpitCaster.geometry = cockpitHull;
      cockpitCaster.matrix.copy(body.matrixWorld);
      cockpitCaster.matrixWorldNeedsUpdate = true;
    }
  }
  scene.updateMatrixWorld(true);
  for (const m of state.casters) m.castShadow = false;
  state.casters.length = 0;
  const candidates = [];
  scene.traverseVisible(m => {
    if (
      !m.isMesh ||
      (m !== cockpitCaster && (!m.receiveShadow || !(m.userData.visualShadowShip || m.userData.visualSurface)))
    )
      return;
    const source = m.isInstancedMesh ? m : m.geometry;
    if (!source.boundingSphere) source.computeBoundingSphere();
    state.sphere.copy(source.boundingSphere).applyMatrix4(m.matrixWorld);
    const r = state.sphere.radius,
      d = state.offset.copy(state.sphere.center).sub(state.center);
    // Include offscreen sunward occluders, but exclude distant/lateral geometry.
    if (
      Math.abs(d.dot(state.right)) > cfg.radius + r ||
      Math.abs(d.dot(state.up)) > cfg.radius + r ||
      Math.abs(d.dot(state.direction)) > cfg.radius * 3 + r
    )
      return;
    const g = m.geometry,
      triangles = ((g.index ? g.index.count : g.attributes.position.count) / 3) * (m.isInstancedMesh ? m.count : 1),
      calls = Array.isArray(m.material) ? g.groups.length : 1;
    candidates.push({
      m,
      triangles,
      calls,
      pilot: m === body || m === cockpitCaster,
      ship: !!m.userData.visualShadowShip,
      distance: Math.max(0, d.length() - r),
    });
  });
  candidates.sort(
    (a, b) =>
      Number(b.pilot) - Number(a.pilot) ||
      Number(b.ship) - Number(a.ship) ||
      a.distance - b.distance ||
      a.m.id - b.m.id,
  );
  state.calls = state.triangles = state.skipped = 0;
  state.candidates = candidates.length;
  for (const c of candidates) {
    if (state.calls + c.calls > cfg.calls || state.triangles + c.triangles > cfg.triangles) {
      state.skipped++;
      continue;
    }
    c.m.castShadow = true;
    state.casters.push(c.m);
    state.calls += c.calls;
    state.triangles += c.triangles;
  }
  R.shadowMap.needsUpdate = true;
  // Retain the pad diagnostic for older local review tools; it no longer gates shadows.
  let index = -1;
  if (G.sector === 'hub') {
    let distance = 180 * 180;
    S.HUB_PADS.forEach((pad, i) => {
      const d = (focus.x - pad.x) ** 2 + (focus.z - pad.z) ** 2 + (focus.y - pad.y) ** 2;
      if (d < distance) {
        distance = d;
        index = i;
      }
    });
  }
  VIS.shadowPad = index;
}
const VIS_VERTEX = 'varying vec2 vUv;void main(){vUv=uv;gl_Position=vec4(position.xy,0.,1.);}';
function visualPipeline() {
  const type = R.extensions.has('EXT_color_buffer_float') ? T.HalfFloatType : T.UnsignedByteType;
  const target = () => new T.WebGLRenderTarget(1, 1, { type, depthBuffer: true });
  const base = target(),
    mask = target(),
    blurA = target(),
    blurB = target();
  base.samples = AA_BOOT ? 4 : 0;
  const blur = new T.ShaderMaterial({
    depthTest: false,
    depthWrite: false,
    toneMapped: false,
    uniforms: { source: { value: null }, stepUV: { value: new T.Vector2() } },
    vertexShader: VIS_VERTEX,
    fragmentShader: `varying vec2 vUv;uniform sampler2D source;uniform vec2 stepUV;
 void main(){vec3 c=texture2D(source,vUv).rgb*.227027;c+=texture2D(source,vUv+stepUV*1.384615).rgb*.316216;c+=texture2D(source,vUv-stepUV*1.384615).rgb*.316216;c+=texture2D(source,vUv+stepUV*3.230769).rgb*.070270;c+=texture2D(source,vUv-stepUV*3.230769).rgb*.070270;gl_FragColor=vec4(c,1.);}`,
  });
  const composite = new T.ShaderMaterial({
    depthTest: false,
    depthWrite: false,
    toneMapped: false,
    uniforms: { base: { value: base.texture }, glow: { value: blurB.texture }, strength: { value: 0.32 } },
    vertexShader: VIS_VERTEX,
    fragmentShader: `varying vec2 vUv;uniform sampler2D base,glow;uniform float strength;void main(){vec3 c=texture2D(base,vUv).rgb;vec3 b=texture2D(glow,vUv).rgb;gl_FragColor=vec4(c+b*strength,1.);}`,
  });
  const quad = new T.Mesh(new T.PlaneGeometry(2, 2), blur),
    screen = new T.Scene(),
    camera = new T.Camera();
  quad.frustumCulled = false;
  screen.add(quad);
  return { base, mask, blurA, blurB, blur, composite, quad, screen, camera, width: 0, height: 0 };
}
function visualResize() {
  if (!VIS.pipe) return;
  const p = VIS.pipe,
    size = R.getDrawingBufferSize(new T.Vector2());
  if (p.width === size.x && p.height === size.y) return;
  p.width = size.x;
  p.height = size.y;
  p.base.setSize(size.x, size.y);
  const k = Math.min(0.5, 960 / size.x, 600 / size.y),
    w = Math.max(1, Math.round(size.x * k)),
    h = Math.max(1, Math.round(size.y * k));
  for (const t of [p.mask, p.blurA, p.blurB]) t.setSize(w, h);
  VIS.stats.before = VIS.stats.after = null;
  VIS.times = [];
  VIS.cpu = [];
  VIS.skipUntil = performance.now() + 1000;
}
function visualDark(material, o) {
  let black = VIS_DARK.get(material);
  if (black) {
    black.opacity = material.opacity;
    return black;
  }
  const params = {
    color: 0x000000,
    side: material.side,
    depthTest: material.depthTest,
    depthWrite: material.depthWrite,
    transparent: material.transparent,
    opacity: material.opacity,
    alphaTest: material.alphaTest,
    map: material.map || null,
    fog: false,
  };
  black = o.isSprite
    ? new T.SpriteMaterial(params)
    : o.isPoints
      ? new T.PointsMaterial({ ...params, size: material.size, sizeAttenuation: material.sizeAttenuation })
      : o.isLine
        ? new T.LineBasicMaterial({
            color: 0,
            depthTest: material.depthTest,
            depthWrite: material.depthWrite,
            fog: false,
          })
        : new T.MeshBasicMaterial({ ...params, wireframe: material.wireframe });
  material.addEventListener('dispose', () => black.dispose());
  VIS_DARK.set(material, black);
  return black;
}
function visualBloomSource(o, m) {
  return (
    !m.userData.visualGas && (m === MAT_GLOW || m.userData.visualBloom || (o.isSprite && m.map === GLOW) || o === bolts)
  );
}
function visualRender() {
  if (!R) return;
  if (!VIS.active) {
    if (R.isWebGPURenderer) R.info.reset();
    else visualShadow();
    R.render(scene, cam);
    return;
  }
  const p = VIS.pipe,
    auto = R.autoClear,
    reset = R.info.autoReset,
    target = R.getRenderTarget(),
    cockpit = COCK.visible,
    background = scene.background,
    changed = [],
    hidden = [];
  const clear = R.getClearColor(new T.Color()),
    alpha = R.getClearAlpha();
  try {
    visualSync();
    visualShadow();
    visualResize();
    R.info.autoReset = false;
    R.info.reset();
    R.autoClear = true;
    COCK.visible = false;
    R.setRenderTarget(p.base);
    R.render(scene, cam);
    if (VIS.features.bloom) {
      scene.traverseVisible(o => {
        if (!o.material) return;
        const materials = Array.isArray(o.material) ? o.material : [o.material];
        const dark = materials.map(m => (visualBloomSource(o, m) ? m : visualDark(m, o)));
        changed.push([o, o.material]);
        o.material = Array.isArray(o.material) ? dark : dark[0];
      });
      scene.background = null;
      R.setClearColor(0x000000, 1);
      R.setRenderTarget(p.mask);
      R.render(scene, cam);
      for (const [o, m] of changed) o.material = m;
      changed.length = 0;
      scene.background = background;
      p.quad.material = p.blur;
      p.blur.uniforms.source.value = p.mask.texture;
      p.blur.uniforms.stepUV.value.set(1 / p.mask.width, 0);
      R.setRenderTarget(p.blurA);
      R.render(p.screen, p.camera);
      p.blur.uniforms.source.value = p.blurA.texture;
      p.blur.uniforms.stepUV.value.set(0, 1 / p.mask.height);
      R.setRenderTarget(p.blurB);
      R.render(p.screen, p.camera);
    }
    p.composite.uniforms.strength.value = VIS.features.bloom ? 0.32 : 0;
    p.quad.material = p.composite;
    R.setRenderTarget(target);
    R.render(p.screen, p.camera);
    if (cockpit) {
      for (const o of scene.children)
        if (o !== COCK && !o.isLight) {
          hidden.push([o, o.visible]);
          o.visible = false;
        }
      COCK.visible = true;
      scene.background = null;
      const env = scene.environment;
      scene.environment = VIS_BASE.environment;
      try {
        R.autoClear = false;
        R.clearDepth();
        R.render(scene, cam);
      } finally {
        scene.environment = env;
      }
    }
  } finally {
    for (const [o, m] of changed) o.material = m;
    for (const [o, v] of hidden) o.visible = v;
    COCK.visible = cockpit;
    scene.background = background;
    R.setRenderTarget(target);
    R.setClearColor(clear, alpha);
    R.autoClear = auto;
    R.info.autoReset = reset;
  }
}
function setVisualMode(enabled, persist = true) {
  enabled = !!enabled;
  if (enabled && !visualSupported()) {
    VIS.error = 'Enhanced graphics require WebGL outside VR.';
    return false;
  }
  if (enabled === VIS.active) return true;
  try {
    if (enabled && !VIS.ready) {
      VIS.pipe = visualPipeline();
      VIS.ready = true;
    }
    VIS_SHADOW.last = -Infinity;
    VIS.active = enabled;
    VIS.error = '';
    VIS.sector = null;
    if (!enabled) {
      scene.environment = VIS_BASE.environment;
      scene.environmentIntensity = VIS_BASE.environmentIntensity;
      sun.castShadow = false;
      sun.position.copy(VIS_BASE.sunPosition);
      sun.target.position.copy(VIS_BASE.sunTarget);
      sun.target.updateMatrixWorld();
      VIS.shadowPad = -1;
    }
    for (const s of G.ships) {
      const fx = s.mesh?.userData.visualEffects;
      if (fx) {
        fx.lastShield = s.sh;
        fx.hitAt = -1000;
      }
    }
    visualSync();
    if (enabled) visualResize();
    else visualShadow();
    // Shadow-map enable/disable changes shader defines even when material identity is shared.
    scene.traverse(o => {
      if (o.material) for (const m of Array.isArray(o.material) ? o.material : [o.material]) m.needsUpdate = true;
    });
    VIS.skipUntil = performance.now() + 1200;
    VIS.times = [];
    VIS.cpu = [];
    if (persist) {
      me.set.visuals = enabled;
      saveMe();
      notice(enabled ? 'Enhanced graphics on' : 'Enhanced graphics off');
    }
    return true;
  } catch (e) {
    const message = 'Enhanced lighting could not start.';
    console.warn(message, e);
    VIS.active = true;
    setVisualMode(false, false);
    VIS.error = message;
    return false;
  }
}
function setVisualFeature(key, enabled) {
  if (!(key in VIS_FEATURES)) return;
  VIS.features[key] = !!enabled;
  me.set.visualFeatures = { ...VIS.features };
  saveMe();
  VIS.stats.after = null;
  VIS.times = [];
  VIS.cpu = [];
  VIS.skipUntil = performance.now() + 1200;
  VIS_SHADOW.last = -Infinity;
  visualSync();
  scene.traverse(o => {
    if (o.material) for (const m of Array.isArray(o.material) ? o.material : [o.material]) m.needsUpdate = true;
  });
}
function visualSettingsHTML() {
  return `<div class="sg"><h3>Graphics effects</h3><label class="sr"><span>Enhanced graphics</span><input type="checkbox" data-visuals ${VIS.active ? 'checked' : ''}${visualSupported() ? '' : ' disabled'}><span class="v">${VIS.active ? 'ON' : 'OFF'}</span></label><p class="note">Enhanced graphics are on by default. Adjust the preset, effects quality and render scale below to balance detail and performance, or disable individual effects here.</p>${Object.entries(
    VIS_FEATURES,
  )
    .map(
      ([k, label]) =>
        `<label class="sr"><span>${label}</span><input type="checkbox" data-visual-feature="${k}" ${VIS.features[k] ? 'checked' : ''}${(k === 'shadows' ? visualSupported() : VIS.active) ? '' : ' disabled'}><span class="v">${VIS.features[k] ? 'ON' : 'OFF'}</span></label>`,
    )
    .join(
      '',
    )}<p class="note">Flight shadows work in every sector with either graphics mode. Video quality controls their range and cost. Surface detail adds baked voxel crevice shading and fine material grain. Atmosphere uses animated shaders; shield ripples respond to impacts. These effects do not change gameplay.</p>${VIS.error ? `<p class="note">${esc(VIS.error)}</p>` : ''}</div>`;
}
function visualSummary() {
  return ['before', 'after']
    .map(k => {
      const s = VIS.stats[k];
      return s
        ? `${k.toUpperCase()}: ${s.fps} fps · ${s.p95} ms p95 · ${s.cpu} ms CPU`
        : `${k.toUpperCase()}: collect 2 seconds in this view`;
    })
    .join(' | ');
}
function visualMeasure(raw, cpu) {
  if (!me.set.showFps || performance.now() < VIS.skipUntil || document.hidden || raw > 250) return;
  VIS.times.push(raw);
  VIS.cpu.push(cpu);
  const total = VIS.times.reduce((a, b) => a + b, 0);
  if (total < 2000) return;
  const a = VIS.times.slice().sort((a, b) => a - b);
  VIS.stats[VIS.active ? 'after' : 'before'] = {
    fps: Math.round((a.length * 1000) / total),
    p95: +a[Math.floor(a.length * 0.95)].toFixed(1),
    cpu: +(VIS.cpu.reduce((x, y) => x + y, 0) / a.length).toFixed(2),
  };
  VIS.times = [];
  VIS.cpu = [];
  const e = $('#visual-summary');
  if (e) e.textContent = visualSummary();
}
function visualInit() {
  if (R && !R.isWebGPURenderer) {
    R.shadowMap.type = T.PCFShadowMap;
    R.shadowMap.autoUpdate = false;
    sun.shadow.bias = -0.0001;
    sun.shadow.normalBias = 0.08;
    sun.shadow.camera.layers.enable(PILOT_SHADOW_LAYER);
  }
  if (me.set.visuals) setVisualMode(true, false);
}
