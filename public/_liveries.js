// Art coordinates are normalized across the full, undamaged hull. Only the body mesh receives a finish.
const LIVERY_LAYOUTS = new Map(),
  LIVERY_MATERIALS = new Map();
const LIVERY_WIDTH = 0.96; // reserve a white strip for weapons and mechanical parts
// Positive-side deck cells from the approved Flight Recorder fittings. The opposite wing mirrors them.
const RECORDER_CELLS = {
  interceptor: [
    [6, 3],
    [7, 3],
    [8, -8],
    [8, -6],
    [8, -3],
    [8, -1],
    [9, -8],
    [9, -6],
    [9, -3],
    [9, -1],
  ],
  fighter: [
    [7, 7],
    [7, 8],
    [9, 7],
    [9, 8],
    [11, 7],
    [11, 8],
    [13, 7],
    [13, 8],
    [15, 7],
    [15, 8],
  ],
  frigate: [
    [6, -11],
    [7, -11],
    [7, -6],
    [7, -2],
    [7, 2],
    [7, 6],
    [8, -6],
    [8, -2],
    [8, 2],
    [8, 6],
  ],
  recon: [
    [6, -9],
    [6, -7],
    [6, 1],
    [7, -9],
    [7, -7],
    [7, 1],
    [8, -5],
    [8, -1],
    [9, -5],
    [9, -1],
  ],
  mirage: [
    [6, -8],
    [6, -5],
    [7, -8],
    [7, -5],
    [7, -2],
    [7, 1],
    [7, 4],
    [8, -2],
    [8, 1],
    [8, 4],
  ],
  engineer: [
    [4, -6],
    [4, 0],
    [4, 2],
    [5, -6],
    [5, 0],
    [5, 2],
    [6, -2],
    [6, 4],
    [7, -2],
    [7, 4],
  ],
  lancer: [
    [3, -13],
    [3, -6],
    [3, -1],
    [3, 3],
    [4, -13],
    [4, -11],
    [4, -6],
    [4, -1],
    [4, 3],
    [5, -11],
  ],
  harpoon: [
    [4, -13],
    [4, -9],
    [4, -5],
    [5, -13],
    [5, -9],
    [5, -5],
    [6, 0],
    [7, 0],
    [7, 3],
    [8, 3],
  ],
  aegis: [
    [6, -9],
    [7, -9],
    [7, -6],
    [7, -2],
    [7, 2],
    [7, 6],
    [8, -6],
    [8, -2],
    [8, 2],
    [8, 6],
  ],
  prism: [
    [2, -9],
    [3, -9],
    [4, -3],
    [5, -3],
    [6, -1],
    [7, -1],
    [8, 1],
    [8, 3],
    [9, 1],
    [9, 3],
  ],
  sapper: [
    [4, -9],
    [5, -9],
    [7, -4],
    [7, -1],
    [7, 2],
    [7, 6],
    [8, -4],
    [8, -1],
    [8, 2],
    [8, 6],
  ],
  breaker: [
    [5, 4],
    [5, 6],
    [5, 1],
    [6, -8],
    [6, -5],
    [6, 4],
    [6, 6],
    [6, 1],
    [7, -8],
    [7, -5],
  ],
  breacher: [
    [6, -10],
    [7, -10],
    [7, -6],
    [7, -2],
    [7, 1],
    [7, 5],
    [8, -6],
    [8, -2],
    [8, 1],
    [8, 5],
  ],
  anchor: [
    [2, -9],
    [2, -6],
    [3, -9],
    [3, -6],
    [7, 1],
    [7, 3],
    [8, -1],
    [8, 1],
    [8, 3],
    [9, -1],
  ],
  oracle: [
    [4, -3],
    [5, -1],
    [5, -3],
    [6, -1],
    [6, 1],
    [7, 1],
    [9, 3],
    [9, 5],
    [10, 3],
    [10, 5],
  ],
  furnace: [
    [4, -9],
    [5, -9],
    [7, -6],
    [7, -2],
    [7, 0],
    [7, 4],
    [8, -6],
    [8, -2],
    [8, 0],
    [8, 4],
  ],
};
function liveryLayout(lo, sg) {
  const id = lo.skin ? lo.skin + '|' + lo.hull : lo.hull;
  if (LIVERY_LAYOUTS.has(id)) return LIVERY_LAYOUTS.get(id);
  const box = new T.Box3(),
    shades = new Map();
  if (lo.skin) {
    // Garden models are scaled to the base hull. Cache their normalized projection per scale.
    sg.body.computeBoundingBox();
    LIVERY_LAYOUTS.set(id, { box: sg.body.boundingBox, shades });
    return LIVERY_LAYOUTS.get(id);
  }
  for (const [x, y, z, shade] of shipVox(lo.hull)) {
    box.expandByPoint(new T.Vector3((x - 1) * VOX, (y - 1) * VOX, (z - 1) * VOX));
    box.expandByPoint(new T.Vector3(x * VOX, y * VOX, z * VOX));
    shades.set(key(x, y, z), shade);
  }
  const layout = { box, shades };
  LIVERY_LAYOUTS.set(id, layout);
  return layout;
}
function liveryBody(sg, layout) {
  if (sg.liveryBody) return sg.liveryBody;
  const body = new T.BufferGeometry(),
    { position, normal, color } = sg.body.attributes;
  body.setAttribute('position', position);
  body.setAttribute('normal', normal);
  const colors = new Float32Array(position.count * 3),
    uv = new Float32Array(position.count * 2),
    coords = new Float32Array(position.count * 4);
  const { min, max } = layout.box;
  for (let f = 0; f < position.count; f += 6) {
    // voxGeo emits two triangles per face. Opposite corners locate its original voxel.
    const cell = axis =>
      Math.round(
        (position.array[f * 3 + axis] + position.array[(f + 2) * 3 + axis]) / (2 * VOX) +
          0.5 -
          normal.array[f * 3 + axis] / 2,
      );
    const shade = layout.shades.get(key(cell(0), cell(1), cell(2)));
    const bare = shade === 'w' || shade === 'k' || shade === 'm';
    const light = shade === 'd' ? 0.78 : shade === 'l' ? 0.68 : 1;
    for (let i = f; i < f + 6; i++) {
      for (let j = 0; j < 3; j++)
        colors[i * 3 + j] = bare ? (shade === 'w' ? color.array[i * 3 + j] : shade === 'k' ? 0.07 : 0.42) : light;
      coords[i * 4] = (2 * (position.getX(i) - min.x)) / (max.x - min.x) - 1;
      coords[i * 4 + 1] = (2 * (position.getY(i) - min.y)) / (max.y - min.y) - 1;
      coords[i * 4 + 2] = (2 * (position.getZ(i) - min.z)) / (max.z - min.z) - 1;
      coords[i * 4 + 3] = Number(bare);
      uv[i * 2] = bare ? 0.99 : (LIVERY_WIDTH * (position.getX(i) - min.x)) / (max.x - min.x);
      uv[i * 2 + 1] = bare ? 0.5 : (max.z - position.getZ(i)) / (max.z - min.z);
    }
  }
  body.setAttribute('color', new T.BufferAttribute(colors, 3));
  body.setAttribute('liveryCoord', new T.BufferAttribute(coords, 4));
  body.setAttribute('uv', new T.BufferAttribute(uv, 2));
  sg.liveryBody = body;
  return body;
}
// Approved level-60 finish patterns use undamaged hull coordinates, with the bow at negative Z.
const SKILL_PATTERNS = {
  'skill-mining': 'mineral(vFinishCoord.xz)',
  'skill-fishing': 'skimmer(vFinishCoord.xyz, normalize(vFinishNormal))',
  'skill-salvage': 'salvage(vFinishCoord.xz)',
  'skill-engineering': 'joinery(vFinishCoord.xz)',
  'skill-hacking': 'circuit(vFinishCoord.xz)',
  'skill-hauling': 'waybill(vFinishCoord.xz)',
  'skill-piloting': 'intercept(vFinishCoord.xz)',
};
const SKILL_FINISH_GLSL = `float ink(float distance, float width) {
  return 1.0 - smoothstep(width, width + .009, distance);
}
float stroke(vec2 p, vec2 a, vec2 b, float width) {
  vec2 d = b - a;
  return ink(length(p - a - d * clamp(dot(p-a,d)/dot(d,d),0.,1.)), width);
}
float gate(vec2 p, vec2 center) {
  vec2 d = abs(p-center);
  return ink(abs(max(d.x,d.y)-.086),.019);
}
vec3 circuit(vec2 p) {
  vec3 c = mix(vec3(.08,.12,.15), vec3(.12,.22,.21),step(.33,abs(p.x)));
  vec2 a=vec2(-.12,-.54), b=vec2(.19,-.10), d=vec2(-.15,.48);
  vec2 j=vec2(a.x,-.36), k=vec2(b.x,-.05), m=vec2(d.x,.30);
  float path=max(max(stroke(p,a,j,.035),stroke(p,j,b,.035)),
                 max(stroke(p,b,k,.035),max(stroke(p,k,m,.035),stroke(p,m,d,.035))));
  c=mix(c,vec3(.28,.89,.83),path);
  // Three solder pads interrupt a continuous etched trace.
  for(int i=0;i<3;i++) {
    vec2 center = i==0?a:(i==1?b:d);
    vec2 delta=abs(p-center);
    c=mix(c,vec3(.07,.11,.19),ink(max(delta.x,delta.y),.083));
    c=mix(c,i==2?vec3(.98,.65,.36):vec3(.80,1.,.49),gate(p,center));
    c=mix(c,vec3(.97,.83,.54),ink(max(delta.x,delta.y),.034));
  }
  return c;
}
float fish(vec2 p) {
  float body=ink(abs(p.x)/.075 + abs(p.y)/.15,1.);
  float tail=step(.105,p.y)*step(p.y,.208)*step(abs(p.x),.85*(p.y-.097));
  return max(body,tail);
}
vec3 skimmer(vec3 p,vec3 n) {
  float x=abs(p.x), z=p.z;
  vec3 c=mix(vec3(.13,.38,.43),vec3(.28,.66,.62),clamp(.38+.36*p.y+.20*z,0.,1.));
  float ribbon=.13+.25*x;
  c=mix(c,vec3(.85,.80,.93),ink(abs(z-ribbon),.137));
  float shoal=0.;
  for(int i=0;i<3;i++){
    float t=.17+float(i)*.31;
    shoal=max(shoal,fish(vec2(z-ribbon,(x-t)*1.38)));
  }
  c=mix(c,vec3(.17,.12,.27),shoal);
  float belly=max(step(n.y,-.5),(1.-step(.5,n.y))*(1.-smoothstep(-.36,-.17,p.y)));
  return mix(c,vec3(.99,.91,.81),belly);
}
vec3 intercept(vec2 p) {
  float sweep=p.y-1.32*abs(p.x);
  vec3 c=mix(vec3(.16,.24,.54),vec3(.10,.14,.29),step(.34,p.y));
  c=mix(c,vec3(.94,.95,.87),ink(abs(sweep+.62),.105));
  c=mix(c,vec3(.40,.75,1.),ink(abs(sweep+.31),.047));
  if(p.y<-.79) c=vec3(1.,.32,.17);
  return c;
}
vec3 mineral(vec2 p) {
  // A displaced mineral bed crosses the whole beam. A bright narrow vein follows its footwall.
  float h=p.y+.44*p.x+.14*abs(p.x+.28)-.10*abs(p.x-.36)+.16*step(.12,p.x);
  vec3 c=vec3(.17,.16,.21);
  if(h>-.58) c=vec3(.49,.28,.29);
  if(h>-.34) c=vec3(.84,.53,.31);
  if(h>-.15) c=vec3(.24,.42,.40);
  if(h>.09) c=vec3(.35,.76,.68);
  if(h>.22) c=vec3(.15,.25,.30);
  if(h>.53) c=vec3(.21,.19,.25);
  return mix(c,vec3(.89,.95,.73),ink(abs(h-.205),.024));
}
vec3 joinery(vec2 p) {
  // Alternating plate fingers make the joint readable on the narrowest spine.
  float split=mod(floor((p.y+.95)/.32),2.)<.5?-.15:.15;
  float cell=fract((p.y+.95)/.32);
  float edge=abs(p.x-split);
  if(abs(p.x)<.15) edge=min(edge,min(cell,1.-cell)*.32);
  vec3 c=p.x<split?vec3(.87,.85,.72):vec3(.65,.29,.16);
  c=mix(c,vec3(.19,.15,.16),ink(edge,.022));
  c=mix(c,vec3(1.,.69,.32),ink(abs(p.x-split-.045),.014)*step(.15,cell)*step(cell,.81));
  return c;
}
vec3 salvage(vec2 p) {
  vec3 c=vec3(.28,.15,.29);
  float strap=abs(abs(p.x)-(.13+.35*(p.y+.56)));
  c=mix(c,vec3(.96,.62,.15),ink(strap,.097));
  c=mix(c,vec3(.34,.16,.18),ink(strap,.012));
  // The squared clasp closes the two recovery straps toward the bow.
  vec2 q=abs(p-vec2(0.,-.38));
  float clasp=max(q.x/.24,q.y/.146);
  c=mix(c,vec3(.15,.17,.21),ink(clasp,1.));
  c=mix(c,vec3(.90,.88,.72),ink(abs(clasp-.85),.13));
  return c;
}
vec3 waybill(vec2 p) {
  vec3 c=mix(vec3(.67,.17,.12),vec3(.84,.28,.16),step(.39,abs(p.x)));
  float label=ink(abs(p.y-.04),.33);
  c=mix(c,vec3(.95,.87,.65),label);
  float bars=max(ink(abs(p.x+.29),.041),ink(abs(p.x+.14),.019));
  bars=max(bars,max(ink(abs(p.x+.025),.036),ink(abs(p.x-.13),.015)));
  bars=max(bars,max(ink(abs(p.x-.24),.030),ink(abs(p.x-.37),.018)));
  c=mix(c,vec3(.17,.13,.14),bars*ink(abs(p.y-.04),.22));
  return c;
}
`;
function skillMaterial(id) {
  const material = new T.MeshLambertMaterial({ vertexColors: true });
  material.onBeforeCompile = shader => {
    const varyings = 'varying vec4 vFinishCoord; varying vec3 vFinishNormal;\n';
    shader.vertexShader =
      'attribute vec4 liveryCoord;\n' +
      varyings +
      shader.vertexShader.replace(
        '#include <begin_vertex>',
        '#include <begin_vertex>\n vFinishCoord=liveryCoord; vFinishNormal=normal;',
      );
    shader.fragmentShader =
      varyings +
      SKILL_FINISH_GLSL +
      shader.fragmentShader.replace(
        '#include <color_fragment>',
        '#include <color_fragment>\n if(vFinishCoord.w<.5) diffuseColor.rgb *= ' + SKILL_PATTERNS[id] + ';',
      );
  };
  material.customProgramCacheKey = () => id;
  return material;
}
function liveryMaterial(id, lo, layout) {
  const key = id === 'flight-recorder' ? id + '|' + (lo.skin || lo.hull) : id;
  if (LIVERY_MATERIALS.has(key)) return LIVERY_MATERIALS.get(key);
  if (Object.hasOwn(SKILL_PATTERNS, id)) {
    const material = skillMaterial(id);
    LIVERY_MATERIALS.set(key, material);
    return material;
  }
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 512;
  const p = canvas.getContext('2d');
  p.fillStyle = '#ffffff';
  p.fillRect(0, 0, 512, 512);
  p.scale(256 * LIVERY_WIDTH, 256);
  p.translate(1, 1);
  p.beginPath();
  p.rect(-1, -1, 2, 2);
  p.clip();
  const rect = (color, x, z, w, h) => {
    p.fillStyle = color;
    p.fillRect(x, z, w, h);
  };
  const line = (color, width, points) => {
    p.strokeStyle = color;
    p.lineWidth = width;
    p.beginPath();
    points.forEach(([x, z], i) => (i ? p.lineTo(x, z) : p.moveTo(x, z)));
    p.stroke();
  };
  const arc = (color, width, rx, rz, from, to) => {
    p.strokeStyle = color;
    p.lineWidth = width;
    p.beginPath();
    p.ellipse(0, 0.1, rx, rz, 0, from, to);
    p.stroke();
  };
  switch (id) {
    case 'flight-recorder': {
      rect('#d6d2bb', -1, -1, 2, 2);
      for (const side of [-1, 1]) {
        rect('#2b383d', side * 0.29, -1, side * 0.71, 2);
        rect('#fa611c', side * 0.9, -1, side * 0.1, 2);
        rect('#fa611c', side * 0.31, 0.03, side * 0.69, 0.14);
      }
      rect('#fa611c', -1, -1, 2, 0.29);
      rect('#fa611c', -1, 0.45, 2, 0.1);
      const box = layout.box;
      if (!lo.skin) {
        const w = (2 * VOX) / (box.max.x - box.min.x),
          h = (2 * VOX) / (box.max.z - box.min.z);
        for (const [x, z] of RECORDER_CELLS[lo.hull] || [])
          for (const mx of [x, 1 - x]) {
            rect(
              '#ffe9b0',
              (((mx - 1) * VOX - box.min.x) * w) / VOX - 1,
              (((z - 1) * VOX - box.min.z) * h) / VOX - 1,
              w,
              h,
            );
          }
      } else
        for (const side of [-1, 1])
          for (let i = 0; i < 5; i++) rect('#ffe9b0', side * 0.23, -0.54 + i * 0.22, side * 0.15, 0.036);
      break;
    }
    case 'sounding-line':
      rect('#125b63', -1, -1, 2, 2);
      rect('#39bfa8', -1, -1, 2, 0.22);
      for (const side of [-1, 1]) {
        rect('#c2fadc', side * 0.27, -0.75, side * 0.032, 1.52);
        for (let i = 0; i < 8; i++)
          rect('#c2fadc', side * 0.28, -0.71 + i * 0.2, side * (i === 3 ? 0.29 : 0.17), 0.028);
      }
      break;
    case 'redshift':
      rect('#701332', -1, -1, 2, 2);
      for (const side of [-1, 1])
        for (const [offset, width, color] of [
          [-0.47, 0.16, '#ff4529'],
          [-0.18, 0.07, '#ff5238'],
          [-0.61, 0.023, '#ffba83'],
        ]) {
          const z = offset + side * 0.1;
          line(color, width, [
            [0, z],
            [side * 1.1, z + 0.94],
          ]);
        }
      break;
    case 'night-survey':
      rect('#302e63', -1, -1, 2, 2);
      for (const side of [-1, 1]) {
        const stars = [
          [0.11, -0.64],
          [0.23, -0.2],
          [0.13, 0.05],
          [0.55, 0.27],
          [0.82, 0.52],
          [0.28, 0.72],
        ].map(([x, z]) => [x * side, z]);
        line('#98adcf', 0.018, stars.slice(0, 5));
        line('#98adcf', 0.018, [stars[3], stars[5]]);
        p.fillStyle = '#f5edd4';
        for (const [x, z] of stars) {
          p.beginPath();
          p.arc(x, z, 0.036, 0, Math.PI * 2);
          p.fill();
        }
      }
      break;
    case 'event-horizon':
      rect('#21182c', -1, -1, 2, 2);
      for (let i = 0; i < 3; i++) {
        const a = (i * Math.PI * 2) / 3 - 0.19;
        arc('#f9b347', 0.071, 0.76, 0.58, a + 0.09, a + 2.01);
        arc('#e2a659', 0.016, 0.65, 0.5, a + 0.33, a + 1.18);
      }
      break;
    default:
      return null;
  }
  const texture = new T.CanvasTexture(canvas);
  const mat =
    id === 'event-horizon'
      ? new T.MeshPhongMaterial({ map: texture, vertexColors: true, specular: 0x9a61ce, shininess: 24 })
      : new T.MeshLambertMaterial({ map: texture, vertexColors: true });
  LIVERY_MATERIALS.set(key, mat);
  return mat;
}
function dressShip(root, lo, id) {
  const sg = root.userData.visualShip,
    layout = liveryLayout(lo, sg),
    material = liveryMaterial(id, lo, layout);
  if (!material) return;
  root.children[0].geometry = liveryBody(sg, layout);
  root.children[0].material = root.userData.visualMaterial = root.userData.liveryMaterial = material;
}

// Preview draws on demand into a separate canvas. The networked ship only changes on server confirmation.
let liveryPreviewKey = '';
function drawLiveryPreview(id) {
  const canvas = $('#livery-preview'),
    turn = G.liveryTurn || 0;
  const previewKey = JSON.stringify([me.lo, id, turn]);
  if (liveryPreviewKey === previewKey) return;
  const renderer = hangarArtRenderer(),
    model = buildShip(me.lo, ALLYC, 0, id);
  const stage = new T.Scene();
  stage.add(model, new T.HemisphereLight(0xffffff, 0x8894a8, 2.4));
  const lamp = new T.DirectionalLight(0xffefdb, 2.3);
  lamp.position.set(-3, 6, -4);
  stage.add(lamp);
  const geo = model.children[0].geometry;
  if (!geo.boundingBox) geo.computeBoundingBox();
  const angle = (turn * Math.PI) / 4 - 0.66;
  model.scale.setScalar(1);
  const camera = frameArtCamera(
    geo.boundingBox.min.toArray(),
    geo.boundingBox.max.toArray(),
    [Math.sin(angle), 1, -Math.cos(angle)],
    canvas.width,
    canvas.height,
  );
  renderer.outputColorSpace = T.LinearSRGBColorSpace;
  renderer.setSize(canvas.width, canvas.height, false);
  renderer.render(stage, camera);
  const ctx = canvas.getContext('2d');
  ctx.clearRect(0, 0, canvas.width, canvas.height);
  ctx.drawImage(renderer.domElement, 0, 0);
  model.userData.eng.material.dispose();
  liveryPreviewKey = previewKey;
}
function renderCosmetics() {
  const catalog = N.liveryCatalog || [],
    equipped = me.equippedLivery ?? N.acct?.equippedLivery ?? '';
  const selected = G.previewLivery ?? equipped,
    choice = $('#livery-choice'),
    apply = $('#livery-apply');
  const items = [{ id: '', name: 'Saved hull finish' }, ...catalog];
  const owns = id => !id || me.skillLiveries?.includes(id) || N.acct?.testerLiveries?.some(item => item.id === id);
  const options = items.map(
    item =>
      new Option(item.name + ' · ' + (item.id === equipped ? 'Equipped' : owns(item.id) ? 'Owned' : 'Locked'), item.id),
  );
  choice.replaceChildren(...options);
  choice.value = selected;
  const item = catalog.find(item => item.id === selected);
  $('#livery-detail').textContent = item?.skill
    ? 'Reach ' + item.skill[0].toUpperCase() + item.skill.slice(1) + ' level 60.'
    : item
      ? (item.rarity ? item.rarity + ' · ' : '') +
        'Playtest reward · ' +
        item.hours +
        ' hours and ' +
        item.receipts +
        ' feedback ' +
        (item.receipts === 1 ? 'submission' : 'submissions')
      : 'Use each hull’s saved paint and trim.';
  $('#livery-hull').textContent = HULLS[me.lo.hull].name + ' · Preview';
  $('#livery-preview').setAttribute(
    'aria-label',
    (item?.name || 'Saved hull finish') + ' on ' + HULLS[me.lo.hull].name,
  );
  apply.disabled = !N.ok || !dockedAtHub() || G.liveryPending || selected === equipped || !owns(selected);
  apply.textContent = G.liveryPending
    ? 'Saving…'
    : selected === equipped
      ? 'Equipped'
      : !owns(selected)
        ? 'Locked'
        : selected
          ? 'Equip across fleet'
          : 'Restore saved finish';
  drawLiveryPreview(selected);
}
$('#livery-choice').addEventListener('change', e => {
  G.previewLivery = e.target.value;
  $('#livery-status').textContent = '';
  renderCosmetics();
});
$('#livery-rotate').addEventListener('click', () => {
  G.liveryTurn = ((G.liveryTurn || 0) + 1) % 8;
  renderCosmetics();
});
$('#livery-apply').addEventListener('click', () => {
  if (!N.ok || !dockedAtHub() || G.liveryPending) return;
  const id = $('#livery-choice').value;
  G.liveryPending = true;
  send({ t: 'equipLivery', id });
  renderCosmetics();
});
