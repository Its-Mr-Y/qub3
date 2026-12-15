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
function hangarArtRenderer() {
  if (!FISH_ART.renderer) {
    FISH_ART.renderer = new T.WebGLRenderer({ alpha: true, antialias: true, preserveDrawingBuffer: true });
    FISH_ART.renderer.setPixelRatio(1);
    FISH_ART.renderer.setClearColor(0, 0);
  }
  return FISH_ART.renderer;
}
function fishArtRender(k, px = 80, sil = false, width = px, height = px) {
  if (!S.FISH[k]) return '';
  const ren = hangarArtRenderer(),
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
  const cam = frameArtCamera(d.min, d.max, d.dir, width, height);
  ren.outputColorSpace = T.SRGBColorSpace;
  ren.setSize(width, height, false);
  ren.render(sc, cam);
  sc.remove(m);
  return ren.domElement.toDataURL('image/png');
}
function frameArtCamera(low, high, direction, width, height) {
  const cam = new T.OrthographicCamera(-1, 1, 1, -1, 0.1, 500);
  cam.position.fromArray(direction).normalize().multiplyScalar(100);
  cam.lookAt(0, 0, 0);
  cam.updateMatrixWorld();
  const min = new T.Vector3(Infinity, Infinity, Infinity),
    max = new T.Vector3(-Infinity, -Infinity, -Infinity),
    v = new T.Vector3();
  for (const x of [low[0], high[0]])
    for (const y of [low[1], high[1]])
      for (const z of [low[2], high[2]]) {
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
  return cam;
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

// Haven field observations. The server supplies the habitat, catch and release route.
function peachFieldStart(match) {
  if (match.mode !== 'haven') return;
  const sites = (match.peachSites || []).map(site => {
    const puff = new T.Vector3(...site.puff);
    const aim = new T.Vector3(...site.aim);
    return { rock: site.rock, support: site.support, puff, aim, hop: aim.clone().sub(puff), nextPuff: 0 };
  });
  G.peach = { sites, near: null, offer: null, trail: null, pocket: null, marks: new Map() };
  for (const marker of match.peachMarks || []) peachMark(marker, false);
}

function peachTrailClear() {
  const trail = G.peach?.trail;
  if (!trail) return;
  scene.remove(trail.creature);
  trail.creature.clear(); // Geometry and materials belong to FISH_ART.
  G.peach.trail = null;
}

function peachFieldClear() {
  peachTrailClear();
  G.peach = null;
}

function peachTrailStart(message) {
  const field = G.peach;
  if (!field || !P?.alive || !message.path?.length) return;
  peachTrailClear();
  const path = message.path.map(point => new T.Vector3(...point));
  const creature = fishArtMesh('haven_peachskip');
  const model = QUB3_FISHVOX.model('haven_peachskip');
  creature.scale.setScalar(3 / Math.max(...model.max.map((n, i) => n - model.min[i])));
  creature.position.copy(path[0]);
  scene.add(creature);
  field.offer = null;
  field.pocket = null;
  field.trail = {
    tag: message.tag,
    path,
    length: S.fishRopeLength(path),
    speed: message.speed,
    start: performance.now(),
    creature,
  };
  G.fcardT = 0;
  $('#fishcard').classList.remove('on');
  centerMsg('Peachskip tagged', 'Follow its tag to a sheltered pocket.', 3);
}

function peachPocket(message) {
  const field = G.peach;
  if (!field || field.trail?.tag !== message.tag) return;
  peachTrailClear();
  field.pocket = { tag: message.tag, position: new T.Vector3(...message.p) };
  centerMsg('Sheltered ore pocket found', 'Share its marker with pilots in Haven.', 3);
}

function peachMark(message, announce = true) {
  const field = G.peach;
  if (!field || !message.p) return;
  const position = new T.Vector3(...message.p);
  field.marks.set(message.p.join(','), { position, by: message.by, rock: message.rock, support: message.support });
  if (field.pocket?.position.distanceToSquared(position) < 1) field.pocket = null;
  if (announce) centerMsg('Pocket marked', message.by + ' shared a sheltered pocket in Haven.', 3);
}

function peachFieldTick() {
  const field = G.peach;
  if (!field || !P?.alive) return;
  const now = performance.now();
  let nearest = Infinity;
  field.near = null;
  for (const site of field.sites) {
    if (G.mined?.get(site.rock)?.has(site.support)) continue;
    const distance = P.vpos.distanceToSquared(site.puff);
    if (distance < nearest) {
      nearest = distance;
      field.near = site;
    }
    if (distance > 220 * 220 || now < site.nextPuff) continue;
    site.nextPuff = now + 1350;
    for (let grain = 0; grain < 9; grain++) {
      const velocity = site.hop.clone().multiplyScalar(0.65 + grain * 0.065);
      velocity.x += rnd(-1.5, 1.5);
      velocity.y += rnd(-1.5, 1.5);
      velocity.z += rnd(-1.5, 1.5);
      spawnP(site.puff, velocity, 0.85, rnd(0.65, 1.25), grain % 3 ? 0xffb082 : 0xffe4bc, 0);
    }
  }
  const trail = field.trail;
  if (!trail) return;
  const distance = Math.min(trail.length, (now - trail.start) * 0.001 * trail.speed);
  const position = S.fishRopePoint(trail.path, distance);
  const next = S.fishRopePoint(trail.path, Math.min(trail.length, distance + 1));
  trail.creature.position.copy(position);
  if (position.distanceToSquared(next) > 0.01) trail.creature.lookAt(next);
}

function peachFieldAction() {
  const field = G.peach;
  if (!field || !P?.alive || G.released || G.freecam || G.hack || topOverlay() || overlayOn()) return false;
  if (field.offer) {
    send({ t: 'fishTag', tag: field.offer.tag });
    return true;
  }
  if (field.pocket) {
    send({ t: 'fishMark', tag: field.pocket.tag });
    return true;
  }
  return false;
}

function peachFieldMarkers(mark, rig) {
  const field = G.peach;
  if (!field || !P.alive) return;
  function label(position, name, color, arrow) {
    mark(position, color, name + ' · ' + Math.round(P.vpos.distanceTo(position)) + ' m', arrow);
  }
  if (field.trail) label(field.trail.creature.position, 'Tagged Peachskip', '#ffc18b', true);
  else if (field.pocket) label(field.pocket.position, 'Sheltered pocket', '#ffc18b', true);
  else if (
    rig &&
    S.levelOf(me.skills?.fishing || 0) >= S.FISH.haven_peachskip.l &&
    field.near &&
    !G.fish &&
    !field.offer &&
    P.vpos.distanceToSquared(field.near.puff) > 120 * 120
  ) {
    label(field.near.puff, 'Haven overhang', '#ffcb9c', true);
  }
  let closest = null;
  for (const marker of field.marks.values()) {
    if (G.mined?.get(marker.rock)?.has(marker.support)) continue;
    if (!closest || P.vpos.distanceToSquared(marker.position) < P.vpos.distanceToSquared(closest.position))
      closest = marker;
  }
  if (closest) label(closest.position, 'Pocket · ' + closest.by, '#95e8c2', true);
}
