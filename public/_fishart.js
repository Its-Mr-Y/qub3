// Shared, culled creature geometry. GPU resources live in a bounded 45-entry cache;
// each hooked instance only owns its Group, so removing it cannot invalidate icons.
const FISH_ART = { meshes: new Map(), icons: new Map(), renderer: null, scene: null, halo: null };
function fishArtColor(hex) {
  const c = new T.Color(hex);
  return T.ColorManagement.enabled ? c : c.convertSRGBToLinear();
}
function fishArtMesh(k, sil = false) {
  const cacheKey = k + (sil ? ':sil' : ''),
    d = QUB3_FISHVOX.model(k);
  if (!d) return null;
  let template = FISH_ART.meshes.get(cacheKey);
  if (!template) {
    template = new T.Group();
    const p = QUB3_FISHVOX.palette(k, S.FISH[k]);
    for (const [shade, g] of Object.entries(d.groups)) {
      if (!g.positions.length) continue;
      const geo = new T.BufferGeometry();
      geo.setAttribute('position', new T.Float32BufferAttribute(g.positions, 3));
      geo.setAttribute('normal', new T.Float32BufferAttribute(g.normals, 3));
      geo.computeBoundingSphere();
      const glow = QUB3_FISHVOX.GLOW.has(shade),
        mat = sil
          ? new T.MeshBasicMaterial({ color: fishArtColor('#292932') })
          : glow
            ? new T.MeshBasicMaterial({ color: fishArtColor(p[shade]) })
            : new T.MeshLambertMaterial({
                color: fishArtColor(p[shade]),
                transparent: shade === 't',
                opacity: shade === 't' ? 0.38 : 1,
                depthWrite: shade !== 't',
              });
      template.add(new T.Mesh(geo, mat));
    }
    // At most twelve halo sprites, rather than one draw call for every glowing voxel.
    if (!sil) {
      const gl = d.list.filter(v => QUB3_FISHVOX.GLOW.has(v[3]));
      if (gl.length && !FISH_ART.halo) {
        const c = document.createElement('canvas');
        c.width = c.height = 32;
        const cx = c.getContext('2d'),
          g = cx.createRadialGradient(16, 16, 0, 16, 16, 16);
        g.addColorStop(0, 'rgba(255,255,255,.6)');
        g.addColorStop(1, 'rgba(255,255,255,0)');
        cx.fillStyle = g;
        cx.fillRect(0, 0, 32, 32);
        FISH_ART.halo = new T.CanvasTexture(c);
      }
      for (let i = 0; i < gl.length; i += Math.max(1, Math.ceil(gl.length / 12))) {
        const v = gl[i],
          sp = new T.Sprite(
            new T.SpriteMaterial({
              map: FISH_ART.halo,
              color: fishArtColor(p[v[3]]),
              transparent: true,
              opacity: 0.35,
              blending: T.AdditiveBlending,
              depthWrite: false,
            }),
          );
        sp.position.set(v[0], v[1], v[2]);
        sp.scale.setScalar(3);
        template.add(sp);
      }
    }
    FISH_ART.meshes.set(cacheKey, template);
  }
  return template.clone(true);
}
function fishArtRender(k, px = 80, sil = false, width = px, height = px) {
  if (!S.FISH[k]) return '';
  if (!FISH_ART.renderer) {
    FISH_ART.renderer = new T.WebGLRenderer({ alpha: true, antialias: true, preserveDrawingBuffer: true });
    FISH_ART.renderer.setPixelRatio(1);
    FISH_ART.renderer.setClearColor(0, 0);
    FISH_ART.renderer.outputColorSpace = T.SRGBColorSpace;
  }
  const ren = FISH_ART.renderer,
    sc = new T.Scene(),
    f = S.FISH[k],
    m = fishArtMesh(k, sil),
    d = QUB3_FISHVOX.model(k);
  sc.add(m);
  if (!sil) {
    const sec = f.s,
      hemi = new T.HemisphereLight(
        fishArtColor(sec === 'haven' ? '#ffeeda' : sec === 'drift' ? '#d9e3d6' : '#6f6c8c'),
        fishArtColor(sec === 'rim' ? '#100a0e' : '#403b32'),
        sec === 'rim' ? 0.8 : 1.5,
      );
    sc.add(hemi);
    const key = new T.DirectionalLight(
      fishArtColor(sec === 'haven' ? '#ffe0b8' : sec === 'drift' ? '#e8efe0' : '#b3aed6'),
      sec === 'rim' ? 1.2 : 2.2,
    );
    key.position.set(-0.6, 1, 0.8);
    sc.add(key);
    const rim = new T.DirectionalLight(fishArtColor(sec === 'rim' ? '#ff3b3b' : '#c9a86a'), sec === 'rim' ? 3.2 : 0.9);
    rim.position.set(0.8, 0.3, -1);
    sc.add(rim);
  }
  const cam = new T.OrthographicCamera(-1, 1, 1, -1, 0.1, 500);
  cam.position.fromArray(d.dir).normalize().multiplyScalar(100);
  cam.lookAt(0, 0, 0);
  cam.updateMatrixWorld();
  const min = new T.Vector3(Infinity, Infinity, Infinity),
    max = new T.Vector3(-Infinity, -Infinity, -Infinity),
    v = new T.Vector3();
  for (const x of [d.min[0], d.max[0]])
    for (const y of [d.min[1], d.max[1]])
      for (const z of [d.min[2], d.max[2]]) {
        v.set(x, y, z).applyMatrix4(cam.matrixWorldInverse);
        min.min(v);
        max.max(v);
      }
  const cx = (min.x + max.x) / 2,
    cy = (min.y + max.y) / 2,
    hw = Math.max((max.x - min.x) / 2, (((max.y - min.y) / 2) * width) / height) * 1.15,
    hh = (hw * height) / width;
  cam.left = cx - hw;
  cam.right = cx + hw;
  cam.top = cy + hh;
  cam.bottom = cy - hh;
  cam.updateProjectionMatrix();
  ren.setSize(width, height, false);
  ren.render(sc, cam);
  sc.remove(m);
  return ren.domElement.toDataURL('image/png');
}
function fishSprite(k, px, sil = false) {
  if (!S.FISH[k]) return '';
  const key = k + ':' + px + ':' + sil;
  let url = FISH_ART.icons.get(key);
  if (!url) {
    url = fishArtRender(k, px, sil, px * 2, px * 2);
    FISH_ART.icons.set(key, url);
  }
  return `<img class="fsprite" width="${px}" height="${px}" src="${url}" alt="" aria-hidden="true">`;
}
function fishCreatureClear(f) {
  if (f?.creature) {
    f.group.remove(f.creature);
    f.creature.clear();
    f.creature = null;
    f.creatureId = null;
  }
}
function fishCreatureTick(s, f, dt) {
  const F = s === P ? G.fish : null,
    id = F?.ph === 'reel' ? F.id : null;
  if (!id || !S.FISH[id]) {
    fishCreatureClear(f);
    return;
  }
  if (f.creatureId !== id) {
    fishCreatureClear(f);
    const m = fishArtMesh(id);
    if (!m) return;
    const d = QUB3_FISHVOX.model(id),
      span = Math.max(...d.max.map((n, i) => n - d.min[i])),
      size = { tiny: 2, small: 3, medium: 4.5, large: 6, huge: 8 }[S.FISH[id].z] || 3;
    m.scale.setScalar(size / span);
    f.group.add(m);
    f.creature = m;
    f.creatureId = id;
    f.creatureAge = 0;
  }
  f.creatureAge += dt;
  const pull = Number.isFinite(F.p) ? F.p : S.fishPull(id, f.creatureAge);
  f.creature.position.copy(f.bob.position);
  f.creature.rotation.set(
    Math.sin(f.creatureAge * 5) * 0.12,
    Math.sin(f.creatureAge * (3 + pull * 5)) * (0.12 + pull * 0.25),
    Math.sin(f.creatureAge * 4) * 0.12,
  );
}
