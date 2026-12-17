// Node equivalent of build.py, for hosts without Python. Debug hooks are local-test only.
const fs = require('fs'),
  path = require('path'),
  crypto = require('crypto');
const pub = path.join(__dirname, 'public'),
  read = f => fs.readFileSync(path.join(pub, f), 'utf8');
// The client fragments (_partA.js through _partC.js) share one block scope, opened and closed here so that
// every fragment is also valid JavaScript on its own (and can be formatted and checked by itself).
let js =
  ['../fishvox.js', '../guidance.js', '_garden.js'].map(read).join('') +
  '{\n' +
  [
    '_partA.js',
    '_world.js',
    '_liveries.js',
    '_guidance.js',
    '_cockpit.js',
    '_partB.js',
    '_mounts.js',
    '_market.js',
    '_freecam.js',
    '_fishart.js',
    '_visuals.js',
    '_visualfx.js',
    '_partC.js',
  ]
    .map(read)
    .join('') +
  '}\n';
fs.writeFileSync(path.join(pub, '_client.js'), js);
// Build variants patch the assembled source. Each patch must match exactly once, so a source edit that moves
// or reformats its target fails the build instead of silently producing a client without the patch.
const patch = (find, replacement) => {
  if (js.split(find).length !== 2) throw Error('Build patch target not found exactly once: ' + JSON.stringify(find));
  js = js.replace(find, () => replacement);
};
const tail = 'requestAnimationFrame(frame);\npreloadSectors(connect);\n';
patch(
  'const ALLOW_WEBGPU = false;',
  `const ALLOW_WEBGPU = ${process.argv.includes('--debug') && process.argv.includes('--experimental-webgpu')};`,
);
if (process.argv.includes('--debug')) {
  patch(
    tail,
    tail +
      'window.__q3={BEAMS,beamTrace,pickTarget,FREECAM,startFreecam,stopFreecam,reconcile,applyCmd,dockingGuidance,engineHUD,FISH_ART,fishArtMesh,fishArtRender,fishSprite,fishCreatureTick,MAT_CLOAK,VIS,VIS_SHADOW,VIS_SHADOW_LEVELS,sun,astTouch,buildRocks,setVisualFeature,visualImpact,visualShipEffects,visualCombatSync,setVisualMode,visualRender,visualSync,visualShadow,COCK,preview,RENDERER,camUpdate,cockpitInstruments,bolts,parts,buildHaven,sectorLook,rockTick,toggleEngine,nearbyEngines,get ENG(){return ENG},G,N,K,me,PAD,PROF,R,DYN,buildShip,turretMesh,RSTAT,cam,scene,send,show,renderStation,renderSkills,fishLine,fishLines,fishCatch,fishMsg,havenGuidance,cockpitReadouts,cockpitCoverage,gateMarker,get gardenGateMesh(){return gardenGateMesh},get cockpitScreens(){return cockpitScreens},get cockpitDeck(){return cockpitDeck},get P(){return P}};',
  );
  patch(
    'updFx(dt);\n  camUpdate(dt);',
    'updFx(dt);\n  if(window.__q3&&window.__q3.view){cam.position.fromArray(window.__q3.view.p);cam.lookAt(...window.__q3.view.at)}else camUpdate(dt);',
  );
}
const threeVersion = require('./package.json').dependencies.three;
if (require('three').REVISION !== threeVersion.split('.')[1])
  throw Error('Installed Three.js differs from package.json; run pnpm install --frozen-lockfile');
// Version the whole module graph so an older cached engine cannot mix with a new client.
const bootstrap = `import * as THREE from '/vendor/three/${threeVersion}/three.module.js';\nconst THREE_VENDOR='/vendor/three/${threeVersion}/';\nwindow.THREE=THREE;\nawait import('/shared.js');\n`;
const head = read('_head.html'),
  build = crypto
    .createHash('sha1')
    .update(js + head + read('../shared.js') + bootstrap)
    .digest('hex')
    .slice(0, 10);
fs.writeFileSync(
  path.join(pub, 'index.html'),
  head +
    '<script type="module">\n' +
    bootstrap +
    "const BUILD='" +
    build +
    "';\n" +
    js +
    '\n</script>\n</body></html>\n',
);
console.log('Built', build, process.argv.includes('--debug') ? '(local debug)' : '(production)');
