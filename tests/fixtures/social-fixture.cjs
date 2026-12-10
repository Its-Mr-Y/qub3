// Local test harness only. IPC controls the server clock and recorded combat stats.
// This file is excluded from the release; the production server has no IPC commands.
if (process.env.QUB3_TEST !== '1' || !process.send) throw Error('Local IPC fixture only');
const fs = require('fs'),
  path = require('path'),
  Module = require('module'),
  file = path.join(__dirname, 'server.js'),
  fixture = new Module(file, module);
fixture.filename = file;
fixture.paths = module.paths;
fixture._compile(
  fs.readFileSync(file, 'utf8') +
    `
process.on('message',m=>{try{const c=[...conns].find(x=>x.prof&&x.prof.callsign===m.name);if(!c)throw Error('Missing fixture pilot');
 if(m.kind==='expire'){c.duel.expires=0;socialTick()}
 if(m.kind==='finish'){const M=c.match;M.cd=0;M.time=0;if(m.active){c.ship.activeTime=60;c.ship.dmgDone=200}M.step(.04);M.step(3.1)}
 if(m.kind==='botGuard'){let refused=false;try{c.match.addBot(DB.bots[0],0,'fighter')}catch(e){refused=true}if(!refused)throw Error('Bot was accepted')}
 process.send({id:m.id,ok:true})}catch(e){process.send({id:m.id,error:e.stack})}});
`,
  file,
);
