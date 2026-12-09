// Node equivalent of build.py, for hosts without Python. Debug hooks are local-test only.
const fs=require('fs'),path=require('path'),crypto=require('crypto');
const pub=path.join(__dirname,'public'),read=f=>fs.readFileSync(path.join(pub,f),'utf8');
let js=['../fishvox.js','../guidance.js','_garden.js','_partA.js','_world.js','_guidance.js','_cockpit.js','_partB.js','_fishart.js','_visuals.js','_visualfx.js','_partC.js'].map(read).join('');
fs.writeFileSync(path.join(pub,'_client.js'),js);
const tail="show(R?null:'menu');await prewarm();requestAnimationFrame(frame);preloadSectors(connect);";
if(js.split(tail).length!==2)throw Error('Build tail not unique');
js=js.replace('const ALLOW_WEBGPU=false;',`const ALLOW_WEBGPU=${process.argv.includes('--debug')&&process.argv.includes('--experimental-webgpu')};`);
if(process.argv.includes('--debug')){js=js.replace(tail,tail+"window.__q3={dockingGuidance,engineHUD,FISH_ART,fishArtMesh,fishArtRender,fishSprite,fishCreatureTick,MAT_CLOAK,VIS,setVisualFeature,visualImpact,visualShipEffects,visualCombatSync,VIS_SKY_BASE,VIS_SKY,setVisualMode,visualRender,visualSync,visualShadow,COCK,preview,RENDERER,camUpdate,cockpitInstruments,bolts,parts,buildHaven,sectorLook,rockTick,toggleEngine,nearbyEngines,get ENG(){return ENG},G,N,K,me,PAD,PROF,R,DYN,buildShip,turretMesh,RSTAT,cam,scene,send,show,renderStation,renderSkills,fishLine,fishLines,fishCatch,fishMsg,havenGuidance,cockpitReadouts,cockpitCoverage,get cockpitScreens(){return cockpitScreens},get cockpitDeck(){return cockpitDeck},get P(){return P}};");js=js.replace('updFx(dt);camUpdate(dt);','updFx(dt);if(window.__q3&&window.__q3.view){cam.position.fromArray(window.__q3.view.p);cam.lookAt(...window.__q3.view.at)}else camUpdate(dt);');}
const threeVersion=require('./package.json').dependencies.three;
if(require('three').REVISION!==threeVersion.split('.')[1])throw Error('Installed Three.js differs from package.json; run pnpm install --frozen-lockfile');
// Version the whole module graph so an older cached engine cannot mix with a new client.
const bootstrap=`import * as THREE from '/vendor/three/${threeVersion}/three.module.js';\nconst THREE_VENDOR='/vendor/three/${threeVersion}/';\nwindow.THREE=THREE;\nawait import('/shared.js');\n`;
const head=read('_head.html'),build=crypto.createHash('sha1').update(js+head+read('../shared.js')+bootstrap).digest('hex').slice(0,10);
fs.writeFileSync(path.join(pub,'index.html'),head+'<script type="module">\n'+bootstrap+'const BUILD=\''+build+'\';\n'+js+'\n</script>\n</body></html>\n');
console.log('Built',build,process.argv.includes('--debug')?'(local debug)':'(production)');
