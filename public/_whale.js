// Hub wildlife. Server snapshots own the flight path, contacts and departure.
let whaleView = null;
const whaleProfile = [
  [-390, 20, 25, 12],
  [-280, 54, 54, 8],
  [-150, 96, 84, 4],
  [0, 126, 103, 0],
  [150, 145, 110, 0],
  [280, 143, 96, 0],
  [400, 118, 71, -4],
  [480, 77, 42, -6],
  [518, 25, 15, -7],
];

function whaleSkinNormals(geo) {
  // Blend the cut voxel faces with the broad curvature of the animal. The stepped
  // silhouette stays crisp while the light travels continuously around the flanks.
  const p = geo.attributes.position,
    normals = geo.attributes.normal,
    rounded = new T.Vector3(),
    face = new T.Vector3();
  for (let i = 0; i < p.count; i++) {
    const x = p.getX(i),
      y = p.getY(i),
      z = p.getZ(i);
    const end = whaleProfile.findIndex(row => row[0] >= z);
    if (end < 1) continue;
    const a = whaleProfile[end - 1],
      b = whaleProfile[end],
      span = b[0] - a[0],
      t = (z - a[0]) / span;
    const width = lerp(a[1], b[1], t),
      height = lerp(a[2], b[2], t),
      cy = y - lerp(a[3], b[3], t);
    const nx = x / width,
      ny = cy / height;
    if (nx * nx + ny * ny < 0.64) continue;
    rounded
      .set(
        nx / width,
        ny / height,
        -((nx * nx * (b[1] - a[1])) / width + (ny * ny * (b[2] - a[2])) / height + (ny * (b[3] - a[3])) / height) /
          span,
      )
      .normalize();
    face.fromBufferAttribute(normals, i).lerp(rounded, 0.7).normalize();
    normals.setXYZ(i, face.x, face.y, face.z);
  }
}

function whaleModel() {
  const skin = new T.MeshLambertMaterial({ vertexColors: true, emissive: 0x122033 }),
    markings = new T.MeshBasicMaterial({ vertexColors: true }),
    eye = new T.MeshBasicMaterial({ color: 0x88fff0 }),
    eyeSocket = new T.MeshLambertMaterial({ color: 0x122237 }),
    eyeLight = new T.SpriteMaterial({
      map: GLOW,
      color: 0x66ffe2,
      transparent: true,
      depthWrite: false,
      blending: T.AdditiveBlending,
    }),
    palette = [
      '#20364f',
      '#2a4765',
      '#385c76',
      '#4d788a',
      '#789ba4',
      '#b1c1bb',
      '#dfd7be',
      '#607f85',
      '#294253',
      '#273143',
      '#614652',
      '#77b9ba',
      '#b5e6d8',
    ].map(hex => new T.Color(hex));
  const step = 10;
  // Store only exposed faces in the final static buffers. Each articulated section needs one or two draw calls.
  function section(cells, pivot, curved = false) {
    const group = new T.Group(),
      solid = new Set(),
      matte = [],
      bright = [];
    for (const [x, y, z, index] of cells) {
      solid.add(key(x, y, z));
      const c = palette[index];
      (index >= 11 ? bright : matte).push([x, y, z, c.r, c.g, c.b]);
    }
    for (const [voxels, material] of [
      [matte, skin],
      [bright, markings],
    ]) {
      if (!voxels.length) continue;
      const geo = geoOf([voxGeo(voxels, step, solid)]);
      if (curved) whaleSkinNormals(geo);
      geo.translate(-pivot[0], -pivot[1], -pivot[2]);
      group.add(new T.Mesh(geo, material));
    }
    group.position.set(...pivot);
    return group;
  }
  const trunkCells = [],
    jawCells = [],
    flukeCells = [],
    finCells = [];
  for (let iz = -38; iz <= 51; iz++) {
    const z = iz * step;
    const end = whaleProfile.findIndex(row => row[0] >= z);
    const a = whaleProfile[end - 1],
      b = whaleProfile[end],
      t = (z - a[0]) / (b[0] - a[0]);
    const width = lerp(a[1], b[1], t),
      height = lerp(a[2], b[2], t),
      center = lerp(a[3], b[3], t);
    for (let ix = -Math.floor(width / step); ix <= Math.floor(width / step); ix++) {
      const lateral = Math.abs(ix * step) / width;
      const cap = Math.sqrt(1 - lateral * lateral) * height;
      const seam = -29 + (z - 195) * 0.068 + 9 * (1 - lateral);
      const arch = 1 - 0.32 * T.MathUtils.smoothstep(z, 265, 475);
      const cheek = 0.9 + 0.1 * T.MathUtils.smoothstep(z, 45, 215);
      for (let iy = Math.ceil((center - cap * cheek) / step); iy <= Math.floor((center + cap * arch) / step); iy++) {
        const y = iy * step,
          level = (y - center) / height;
        const jaw = z >= 192 && y < seam;
        const marbling = Math.sin(iz * 0.34 + iy * 0.5) + 0.5 * Math.cos(iz * 0.65 - iy * 0.4 + Math.abs(ix) * 0.3);
        let color = level < -0.44 ? 5 : level < -0.29 ? 4 : level < -0.14 ? 3 : level < 0.34 ? 2 : 1;
        if (level > 0.44 && marbling > 0.72) color = 2;
        if (level > 0.75 && marbling < 0.35) color = 0;
        // Pleated throat, dark mouth line and wine-colored inner palate.
        if (y < seam - 4 && z > 4) {
          const throatAngle = Math.atan2(Math.abs(ix * step) / width, Math.max(0.15, -level));
          const pleat = Math.sin(throatAngle * 26 - z * 0.0018);
          color = pleat > 0.55 ? 7 : pleat < 0 ? 6 : 5;
        }
        if (z >= 192 && Math.abs(y - seam) < 6) color = lateral > 0.71 ? 8 : jaw ? 10 : 9;
        // Soft countershading and two interrupted rows of small luminous photophores.
        const stripe = 0.02 + 0.15 * Math.sin(z / 76);
        if (z > -280 && z < 210 && lateral > 0.78 && Math.abs(level - stripe) < 0.09) color = 3;
        if (z > -260 && z < 200 && lateral > 0.8 && Math.abs(level - stripe) < 0.065 && Math.abs(iz) % 4 === 1)
          color = 11;
        if (
          z > -70 &&
          z < 315 &&
          lateral > 0.62 &&
          Math.abs(level - (0.32 + 0.12 * Math.cos(z / 76))) < 0.06 &&
          Math.abs(iz) % 6 === 2
        )
          color = 11;
        if (z > 65 && z < 435 && level > 0.24 && level < 0.74 && (7 * Math.abs(ix) + 19 * iy + 23 * iz) % 41 === 0)
          color = 12;
        // Paired blowholes sit on a lighter saddle behind the broad crown.
        if (z > 210 && z < 265 && Math.abs(ix) < 3 && level > 0.78) color = Math.abs(ix) === 1 && iz < 25 ? 8 : 3;
        (jaw ? jawCells : trunkCells).push([ix, iy, iz, color]);
      }
      // Rounded tubercles trace the rostrum. The two lateral rows sit lower than the center ridge.
      if (
        z >= 300 &&
        ((ix === 0 && iz % 4 === 0) || (Math.abs(ix) === Math.round((width * 0.65) / step) && iz % 5 === 1))
      ) {
        trunkCells.push([ix, Math.floor((center + cap * arch) / step) + 1, iz, 3]);
      }
    }
  }
  // Low swept dorsal keel. Its leading edge has the steeper rise.
  for (let iz = -25; iz <= -13; iz++) {
    const u = (iz + 25) / 12,
      h = 6 + (u < 0.6 ? u / 0.6 : (1 - u) / 0.4) * 4.3;
    for (let iy = 6; iy < h; iy++) trunkCells.push([0, iy, iz, 1]);
  }
  // Horizontal forked tail. The V-notch and the swept outer tips are visible from the Hub ring.
  for (let ix = -20; ix <= 20; ix++) {
    const t = Math.abs(ix) / 20,
      lead = -350 - 139 * t * t,
      trail = -415 - 102 * Math.sin(t * 1.65) ** 0.66 + 14 * (t > 0.8 ? (t - 0.8) / 0.2 : 0),
      rise = 1 + Math.round(1.15 * t * t);
    for (let iz = Math.ceil(trail / step); iz <= Math.floor(lead / step); iz++) {
      const thickness = t < 0.25 ? 2 : 1;
      for (let iy = 0; iy < thickness; iy++)
        flukeCells.push([ix, iy + rise, iz, iz === Math.ceil(trail / step) ? 5 : iy ? 3 : 2]);
    }
  }
  // Humpback-style pectorals are longer than the head and angle down and aft.
  for (let ix = 9; ix <= 26; ix++) {
    const t = (ix - 9) / 17,
      mid = 90 - 190 * t ** 1.38,
      chord = 49 * Math.sin(0.84 + 2.29 * t) ** 0.7 + 4,
      y = Math.round((-22 - 52 * Math.sin(t * 1.3) + 11 * t * t) / step);
    for (let iz = Math.ceil((mid - chord) / step); iz <= Math.floor((mid + chord) / step); iz++) {
      finCells.push([ix, y, iz, iz === Math.floor((mid + chord) / step) && ix % 3 !== 0 ? 6 : t > 0.56 ? 4 : 3]);
      if (t < 0.82) finCells.push([ix, y - 1, iz, 6]);
    }
  }
  const body = section(trunkCells, [0, 0, 0], true),
    jaw = section(jawCells, [0, -25, 162], true),
    tail = section(flukeCells, [0, 12, -354]),
    rightFin = section(finCells, [96, -20, 96]),
    leftFin = rightFin.clone();
  leftFin.scale.x = -1;
  leftFin.position.x = -rightFin.position.x;
  body.name = 'whale-body';
  body.add(jaw, tail, leftFin, rightFin);
  const eyeGeo = new T.BoxGeometry(1, 1, 1);
  for (const sign of [-1, 1]) {
    const socket = new T.Mesh(eyeGeo, eyeSocket);
    socket.position.set(sign * 142, 9, 262);
    socket.scale.set(12, 15, 32);
    const iris = new T.Mesh(eyeGeo, eye);
    iris.name = 'whale-eye';
    iris.position.set(sign * 149, 10, 265);
    iris.scale.set(4, 12, 21);
    const pupil = new T.Mesh(eyeGeo, eyeSocket);
    pupil.position.set(sign * 151.5, 10, 264);
    pupil.scale.set(1, 6.3, 8);
    const glint = new T.Sprite(eyeLight);
    glint.position.set(sign * 153, 10, 265);
    glint.scale.setScalar(66);
    body.add(socket, iris, pupil, glint);
  }
  return { body, tail, jaw, leftFin, rightFin, eye, eyeLight, materials: [skin, markings, eye, eyeSocket] };
}

function whalePortalTexture() {
  // Painted spiral filaments have transparent edges and an opaque dark throat.
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 512;
  const c = canvas.getContext('2d'),
    rng = S.rng(0x767368);
  c.translate(256, 256);
  const halo = c.createRadialGradient(0, 0, 0, 0, 0, 253);
  for (const [r, color] of [
    [0, '#050b1a'],
    [0.52, '#10192f'],
    [0.65, '#1f4c64'],
    [0.73, '#4ca5bd'],
    [0.76, '#cff6e5'],
    [0.79, '#76d1ce'],
    [0.84, 'rgba(71,109,169,0.59)'],
    [1, 'rgba(20,37,65,0)'],
  ])
    halo.addColorStop(r, color);
  c.fillStyle = halo;
  c.fillRect(-256, -256, 512, 512);
  for (let n = 0; n < 96; n++) {
    const angle = rng() * Math.PI * 2,
      inner = 90 + rng() * 101,
      span = 15 + rng() * 40,
      twist = 0.25 + rng() * 1.3;
    c.strokeStyle = n % 4 === 0 ? 'rgba(236,250,230,.53)' : 'rgba(122,209,216,.48)';
    c.lineWidth = 0.6 + rng() * 2;
    c.beginPath();
    for (let i = 0; i <= 20; i++) {
      const t = i / 20,
        r = inner + span * t,
        a = angle + twist * t;
      const x = Math.cos(a) * r,
        y = Math.sin(a) * r;
      if (i) c.lineTo(x, y);
      else c.moveTo(x, y);
    }
    c.stroke();
  }
  const texture = new T.CanvasTexture(canvas);
  texture.colorSpace = T.SRGBColorSpace;
  return texture;
}

function buildWhaleView(packet) {
  const v = whaleModel(),
    root = new T.Group(),
    portal = new T.Group(),
    cloud = new T.Group();
  root.name = 'hub-space-whale';
  portal.name = 'whale-wormhole';
  cloud.name = 'whale-cloud';
  root.add(v.body, portal, cloud);
  const texture = whalePortalTexture();
  const disc = new T.Mesh(
    new T.PlaneGeometry(1, 1),
    new T.MeshBasicMaterial({
      map: texture,
      side: T.DoubleSide,
      transparent: true,
      depthWrite: false,
      toneMapped: false,
    }),
  );
  const lip = new T.Mesh(
    new T.TorusGeometry(0.375, 0.009, 8, 64),
    new T.MeshBasicMaterial({ color: 0x9cfff0, transparent: true, depthWrite: false, toneMapped: false }),
  );
  portal.add(disc, lip);
  portal.visible = false;
  // One shared material per tint. GLOW belongs to the rest of the game.
  const mists = [0x77b9ba, 0x7d99bb, 0xbcb4c8].map(
    color => new T.SpriteMaterial({ map: GLOW, color, transparent: true, depthWrite: false }),
  );
  const rng = S.rng(0x687562);
  for (let i = 0; i < 17; i++) {
    const puff = new T.Sprite(mists[i % 3]);
    puff.position.set((rng() - 0.5) * 590, (rng() - 0.5) * 320, (rng() - 0.5) * 560);
    puff.scale.setScalar(360 + rng() * 430);
    cloud.add(puff);
  }
  scene.add(root);
  v.body.position.fromArray(packet.p);
  const direction = new T.Vector3().fromArray(packet.dir);
  v.body.lookAt(direction.add(v.body.position));
  const surfaces = [];
  v.body.traverse(o => {
    if (o.isMesh) surfaces.push(o);
  });
  Object.assign(v, {
    root,
    portal,
    cloud,
    disc,
    lip,
    texture,
    mists,
    surfaces,
    id: packet.id,
    targetP: new T.Vector3(),
    targetQ: new T.Quaternion(),
    aim: new T.Object3D(),
    axis: new T.Vector3(),
    plane: new T.Plane(),
    ray: new T.Raycaster(),
    hits: [],
    clipping: false,
    nextSong: 0,
  });
  return v;
}

function clearWhaleView() {
  G.whale = null;
  if (!whaleView) return;
  const v = whaleView,
    geometries = new Set(),
    materials = new Set();
  if (v.clipping) R.localClippingEnabled = v.previousClipping;
  scene.remove(v.root);
  v.root.traverse(o => {
    // Three.js shares one internal quad across all sprites in the scene.
    if (o.geometry && !o.isSprite) geometries.add(o.geometry);
    if (o.material) materials.add(o.material);
  });
  for (const g of geometries) g.dispose();
  for (const m of materials) m.dispose();
  v.texture.dispose();
  whaleView = null;
}

function syncWhaleView(packet) {
  if (!packet || G.sector !== 'hub') {
    if (whaleView) clearWhaleView();
    return;
  }
  if (whaleView?.id !== packet.id) {
    clearWhaleView();
    whaleView = buildWhaleView(packet);
  }
  const v = whaleView;
  const phaseChanged = v.root.userData.phase !== packet.phase;
  G.whale = packet;
  v.root.userData.phase = packet.phase;
  v.received = performance.now() / 1000;
  v.targetP.fromArray(packet.p);
  v.axis.fromArray(packet.dir);
  v.aim.position.copy(v.targetP);
  v.aim.lookAt(v.axis.clone().add(v.targetP));
  v.targetQ.copy(v.aim.quaternion);
  if (packet.portal) v.portal.position.fromArray(packet.portal);
  if (packet.cloud) v.cloud.position.fromArray(packet.cloud);
  if (phaseChanged && packet.phase === 'chase') sfx('whaleAlarm', v.targetP, 3200);
}

function whaleBeamDistance(origin, dir, range) {
  const v = whaleView;
  if (!v || origin.distanceToSquared(v.targetP) > (range + 560) ** 2) return range;
  v.ray.set(origin, dir);
  v.ray.far = range;
  v.hits.length = 0;
  v.ray.intersectObjects(v.surfaces, false, v.hits);
  return v.hits.length ? v.hits[0].distance : range;
}

function whaleFrame(dt) {
  const w = G.whale,
    v = whaleView;
  if (!v || !w) return;
  const time = performance.now() / 1000,
    age = w.age + Math.min(0.25, time - v.received);
  const chasing = w.phase === 'chase',
    swallowed = w.phase === 'swallowed',
    portal = w.phase === 'wormhole',
    cloud = w.phase === 'cloud';
  const smooth = 1 - Math.exp(-dt * (chasing ? 28 : 19));
  if (!chasing && !swallowed && !portal && time > v.nextSong) {
    sfx('whaleSong', v.targetP, 4200);
    v.nextSong = time + 41;
  }
  v.body.position.lerp(v.targetP, smooth);
  v.body.quaternion.slerp(v.targetQ, smooth);
  const stroke = Math.sin((cloud ? 240 + age : age) * (chasing ? 3.8 : 0.85));
  v.tail.rotation.x = stroke * (chasing ? 0.23 : 0.11);
  v.leftFin.rotation.z = 0.075 + 0.065 * stroke;
  v.rightFin.rotation.z = -v.leftFin.rotation.z;
  const gape = chasing ? 0.39 : swallowed ? Math.max(0, 0.39 - age * 1.6) : 0.032;
  v.jaw.rotation.x = lerp(v.jaw.rotation.x, gape, 1 - Math.exp(-dt * 12));
  const angry = chasing || swallowed || portal;
  v.eye.color.setHex(angry ? 0xff2b27 : 0x88fff0);
  v.eyeLight.color.setHex(angry ? 0xff190d : 0x66ffe2);
  v.eyeLight.opacity = angry ? 0.95 : 0.47;

  v.cloud.visible = !!w.cloud && !angry;
  for (const m of v.mists)
    m.opacity = cloud ? (0.19 + 0.12 * Math.min(age / 6, 1)) * (1 - T.MathUtils.smoothstep(age, 11, 15)) : 0.14;
  const fade = cloud ? 1 - T.MathUtils.smoothstep(age, 1.5, 14.8) : 1;
  for (const m of v.materials) {
    if (m.transparent !== fade < 1) {
      m.transparent = fade < 1;
      m.needsUpdate = true;
    }
    m.opacity = fade;
  }
  v.eyeLight.opacity *= fade;
  v.portal.visible = !!w.portal && (swallowed || portal);
  if (v.portal.visible) {
    v.portal.quaternion.copy(v.targetQ);
    const open = swallowed ? T.MathUtils.smoothstep(age, 0.15, 1.9) : 1 - T.MathUtils.smoothstep(age, 3.3, 4);
    v.portal.scale.setScalar(Math.max(0.01, open) * 700);
    v.disc.rotation.z = time * 0.31;
    v.lip.material.opacity = 0.65 + 0.18 * Math.sin(time * 4);
  }
  if (portal && w.portal && !v.clipping && R.isWebGLRenderer) {
    // Geometry beyond the aperture disappears nose-first, from every viewing angle.
    v.previousClipping = R.localClippingEnabled;
    R.localClippingEnabled = true;
    v.plane.setFromNormalAndCoplanarPoint(v.axis.clone().negate(), v.portal.position);
    for (const m of [...v.materials, v.eyeLight]) {
      m.clippingPlanes = [v.plane];
      m.needsUpdate = true;
    }
    v.clipping = true;
  }
}
