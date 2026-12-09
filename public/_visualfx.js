// Optional WebGL appearance only. Shared game rules remain untouched.
const VIS_TIME = { value: 0 },
  VIS_DETAIL = { value: 1 };
for (const [i, mat] of VIS_MATS.entries()) {
  mat.onBeforeCompile = shader => {
    shader.uniforms.visualDetail = VIS_DETAIL;
    shader.vertexShader =
      'attribute float visualCavity;varying float vVisualCavity;varying vec3 vVisualPosition;\n' + shader.vertexShader;
    shader.vertexShader = shader.vertexShader.replace(
      '#include <begin_vertex>',
      '#include <begin_vertex>\nvVisualCavity=visualCavity;vVisualPosition=position;',
    );
    shader.fragmentShader =
      'uniform float visualDetail;varying float vVisualCavity;varying vec3 vVisualPosition;\n' + shader.fragmentShader;
    shader.fragmentShader = shader.fragmentShader.replace(
      '#include <color_fragment>',
      '#include <color_fragment>\ndiffuseColor.rgb*=1.-visualDetail*vVisualCavity*.32;',
    );
    shader.fragmentShader = shader.fragmentShader.replace(
      '#include <roughnessmap_fragment>',
      `#include <roughnessmap_fragment>
   float grainPhase=vVisualPosition.x*235.+vVisualPosition.y*13.+vVisualPosition.z*17.;
   float grain=sin(grainPhase)/(1.+fwidth(grainPhase));
   roughnessFactor=clamp(roughnessFactor+visualDetail*grain*${i === 1 ? '.045' : '.018'},.08,1.);`,
    );
  };
  mat.customProgramCacheKey = () => `qub3-surface-v2-${i}`;
}
const VIS_NOISE = `
float visualHash(vec3 p){p=fract(p*.1031);p+=dot(p,p.yzx+33.33);return fract((p.x+p.y)*p.z);}
float visualNoise(vec3 p){vec3 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);
 return mix(mix(mix(visualHash(i),visualHash(i+vec3(1,0,0)),f.x),mix(visualHash(i+vec3(0,1,0)),visualHash(i+vec3(1,1,0)),f.x),f.y),mix(mix(visualHash(i+vec3(0,0,1)),visualHash(i+vec3(1,0,1)),f.x),mix(visualHash(i+vec3(0,1,1)),visualHash(i+vec3(1,1,1)),f.x),f.y),f.z);}
float visualFbm(vec3 p){float v=0.,a=.5;for(int i=0;i<4;i++){v+=a*visualNoise(p);p=p*2.03+vec3(7.1,3.2,5.7);a*=.5;}return v;}`;
const VIS_SKY_BASE = SKY.material,
  VIS_GAS = new WeakMap();
const VIS_SKY = new T.ShaderMaterial({
  side: T.BackSide,
  depthWrite: false,
  fog: false,
  toneMapped: false,
  uniforms: { time: VIS_TIME, tint: { value: VIS_SKY_BASE.color }, nebula: { value: new T.Color(0x387389) } },
  vertexShader:
    'varying vec3 vDirection;varying vec3 vBase;void main(){vDirection=normalize(position);vBase=color;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}',
  vertexColors: true,
  fragmentShader:
    VIS_NOISE +
    `uniform float time;uniform vec3 tint,nebula;varying vec3 vDirection,vBase;
 void main(){vec3 p=normalize(vDirection)*4.3;float warp=visualFbm(p+vec3(time*.003,0.,0.));
 float n=visualFbm(p*2.1+warp*1.7);float veil=smoothstep(.37,.72,n);float dust=smoothstep(.48,.69,visualFbm(p*3.7+8.));
 vec3 c=vBase*tint*(1.-dust*.3)+nebula*veil*.32*(1.-dust*.7);gl_FragColor=vec4(c,1.);}`,
});
// sectorLook updates this same color object on both original and enhanced skies.
VIS_SKY.color = VIS_SKY_BASE.color;
function visualGasMaterial(base) {
  let mat = VIS_GAS.get(base);
  if (mat) return mat;
  mat = base.clone();
  base.userData.visualGas = mat.userData.visualGas = true;
  mat.onBeforeCompile = shader => {
    shader.uniforms.visualTime = VIS_TIME;
    shader.fragmentShader = 'uniform float visualTime;\n' + VIS_NOISE + shader.fragmentShader;
    shader.fragmentShader = shader.fragmentShader.replace(
      '#include <map_fragment>',
      `#include <map_fragment>
   float cloud=visualFbm(vec3(vMapUv*5.,visualTime*.035));
   float wisps=smoothstep(.24,.77,cloud);diffuseColor.a*=.35+wisps*1.9;diffuseColor.rgb*=.8+wisps*.55;`,
    );
  };
  mat.customProgramCacheKey = () => 'qub3-cloud-v2';
  let disposing = false;
  const dispose = () => {
    if (disposing) return;
    disposing = true;
    base.dispose();
    mat.dispose();
  };
  base.addEventListener('dispose', dispose);
  mat.addEventListener('dispose', dispose);
  VIS_GAS.set(base, mat);
  return mat;
}
function visualAtmosphereSync() {
  const on = VIS.active && VIS.features.atmosphere;
  SKY.material = on ? VIS_SKY : VIS_SKY_BASE;
  VIS_SKY.uniforms.nebula.value.setHex(
    { hub: 0x34788f, haven: 0x3a9c89, drift: 0xb16c3e, rim: 0x8e3768 }[G.sector] || 0x575794,
  );
  if (gasGroup)
    for (const puff of gasGroup.children) {
      const base = puff.userData.visualGasBase || (puff.userData.visualGasBase = puff.material);
      base.userData.visualGas = true;
      puff.material = on ? visualGasMaterial(base) : base;
    }
}
const VIS_FLAME_GEO = new T.CylinderGeometry(0, 1, 1, 12, 6, true);
VIS_FLAME_GEO.rotateX(Math.PI / 2);
VIS_FLAME_GEO.translate(0, 0, 0.5);
const VIS_SHIELD_GEO = new T.SphereGeometry(1, 32, 20);
const VIS_FX_VERTEX = `varying vec2 vUv;varying vec3 vLocal,vNormal,vView;void main(){vUv=uv;vLocal=position;vec4 mv=modelViewMatrix*vec4(position,1.);vNormal=normalize(normalMatrix*normal);vView=-mv.xyz;gl_Position=projectionMatrix*mv;}`;
function visualShipEffects(root) {
  if (root.userData.visualEffects) return root.userData.visualEffects;
  const body = root.children[0];
  if (!body.geometry.boundingBox) body.geometry.computeBoundingBox();
  const bounds = body.geometry.boundingBox,
    size = bounds.getSize(new T.Vector3()),
    center = bounds.getCenter(new T.Vector3());
  const plumeMat = new T.ShaderMaterial({
    transparent: true,
    depthWrite: false,
    blending: T.AdditiveBlending,
    side: T.DoubleSide,
    toneMapped: false,
    uniforms: { time: VIS_TIME, color: { value: new T.Color() }, boost: { value: 0 } },
    vertexShader: VIS_FX_VERTEX,
    fragmentShader: `uniform float time,boost;uniform vec3 color;varying vec2 vUv;varying vec3 vNormal,vView;
   void main(){float t=vUv.y;float facing=abs(dot(normalize(vNormal),normalize(vView)));float flow=.8+.2*sin(t*41.-time*23.+sin(vUv.x*25.+time*4.));
   float rings=pow(.5+.5*cos(t*39.-time*7.),8.)*boost;float a=pow(1.-t,2.)*smoothstep(0.,.07,t)*(.18+.4*facing)*flow;
   vec3 c=mix(color,vec3(.85,.96,1.),pow(1.-t,3.)*.65)+rings*color*.45;gl_FragColor=vec4(c,a*.65);}`,
  });
  plumeMat.userData.visualBloom = true;
  const shieldMat = new T.ShaderMaterial({
    transparent: true,
    depthWrite: false,
    blending: T.AdditiveBlending,
    toneMapped: false,
    uniforms: { age: { value: 1 }, hit: { value: new T.Vector3(0, 0, 1) }, localized: { value: 0 } },
    vertexShader: VIS_FX_VERTEX,
    fragmentShader: `uniform float age,localized;uniform vec3 hit;varying vec3 vLocal,vNormal,vView;
   void main(){float fresnel=pow(1.-abs(dot(normalize(vNormal),normalize(vView))),2.5);float d=acos(clamp(dot(normalize(vLocal),hit),-1.,1.));
   float ripple=exp(-pow((d-(.12+age*3.1))/.11,2.));float grid=pow(abs(sin(vLocal.x*25.)*sin(vLocal.y*25.)*sin(vLocal.z*25.)),8.);
   float fade=pow(1.-age,1.6);float a=fade*(fresnel*.35+ripple*.75*localized+grid*.12+(1.-localized)*.10);
   gl_FragColor=vec4(mix(vec3(.12,.65,1.),vec3(.65,.95,1.),ripple),min(.72,a));}`,
  });
  shieldMat.userData.visualBloom = true;
  const group = new T.Group(),
    plume = new T.Mesh(VIS_FLAME_GEO, plumeMat),
    shield = new T.Mesh(VIS_SHIELD_GEO, shieldMat);
  plume.userData.visualFX = shield.userData.visualFX = true;
  plume.visible = shield.visible = false;
  plume.position.copy(root.userData.eng.position);
  shield.position.copy(center);
  shield.scale.copy(size).multiplyScalar(0.6);
  group.add(plume, shield);
  root.add(group);
  const fx = { group, plume, shield, size, center, hitAt: -1000 };
  root.userData.visualEffects = fx;
  root.userData.eng.material.addEventListener('dispose', () => {
    plumeMat.dispose();
    shieldMat.dispose();
  });
  return fx;
}
function visualImpact(s, point) {
  if (!VIS.active || !VIS.features.combat || !s?.alive || s.hid || s.ckT > 0 || G.ghIds?.has(s.id)) return;
  const root = s.mesh,
    fx = visualShipEffects(root);
  fx.hitAt = G.t;
  if (point) {
    root.updateWorldMatrix(true, false);
    const local = root.worldToLocal(point.clone()).sub(fx.center).divide(fx.shield.scale).normalize();
    fx.shield.material.uniforms.hit.value.copy(local);
    fx.shield.material.uniforms.localized.value = 1;
  } else fx.shield.material.uniforms.localized.value = 0;
}
function visualCombatSync() {
  for (const s of G.ships) {
    const root = s.mesh;
    if (!root) continue;
    let fx = root.userData.visualEffects;
    const on =
      VIS.active &&
      VIS.features.combat &&
      s.alive &&
      !s.hid &&
      !(s.ckT > 0) &&
      !G.ghIds?.has(s.id) &&
      root.children[0].material !== MAT_CLOAK &&
      root.visible &&
      root.position.distanceToSquared(cam.position) < 1440000;
    if (on) {
      fx = visualShipEffects(root);
      if (fx.lastShield !== undefined && s.sh < fx.lastShield - 0.5 && G.t - fx.hitAt > 0.12) visualImpact(s, null);
    }
    if (!fx) continue;
    fx.lastShield = s.sh;
    fx.group.visible = on;
    if (!on) continue;
    const thr = clamp(s.thr || 0, 0, 1),
      boost = s.boosting ? 1 : 0,
      width = Math.max(0.18, Math.min(2, fx.size.x * 0.1));
    fx.plume.visible = !s.engineOff && root.userData.eng.visible;
    fx.plume.scale.set(
      width * (1 + boost * 0.25),
      width * (1 + boost * 0.25),
      Math.max(1, fx.size.z) * (0.1 + thr * 0.3 + boost * 0.35),
    );
    fx.plume.material.uniforms.color.value.copy(root.userData.ecIdle).lerp(root.userData.ecBoost, boost * 0.35);
    fx.plume.material.uniforms.boost.value = boost;
    const age = clamp((G.t - fx.hitAt) / 0.8, 0, 1);
    fx.shield.visible = age < 1;
    fx.shield.material.uniforms.age.value = age;
  }
  // Preview ships and detached test meshes must also return to a clean BEFORE.
  if (!VIS.active || !VIS.features.combat)
    scene.traverse(o => {
      if (o.userData.visualEffects) o.userData.visualEffects.group.visible = false;
    });
}
function visualExtrasSync() {
  VIS_TIME.value = G.t || 0;
  VIS_DETAIL.value = VIS.features.detail ? 1 : 0;
  visualAtmosphereSync();
  visualCombatSync();
}
