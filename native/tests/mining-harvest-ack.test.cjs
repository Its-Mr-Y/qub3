'use strict';
// Compile the EXACT observer Hold/receipt expression with the actual Core Predictor.
// A historical admitted ACK must survive Reset without borrowing a new pilot's ACK.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { execFileSync, spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const relative = 'native/Unity/Assets/QUB3/Runtime/NativeMiningSmoke.cs';
const current = fs.readFileSync(path.join(root, relative), 'utf8');
const before = execFileSync(
  'git',
  ['-C', root, 'show', '3b921ac:native/Unity/Assets/QUB3/Runtime/NativeMiningSmoke.cs'],
  { encoding: 'utf8' },
);
function probe(name, source) {
  const begin = source.indexOf('if (!edited || !inventory || g.Predictor.LastAck < firingSequence) return;');
  const end = source.indexOf('Change(Phase.Receipt); return;', begin);
  assert(begin >= 0 && end > begin, 'preserve existing authoritative edit+cargo+ACK gate');
  const expression = source.match(/\["currentAckObserved"\] = ([^,]+),/);
  assert(expression, 'actual final JSON evidence expression');
  return `class ${name} {
 public bool edited, inventory, harvestAckObserved, receipt; public long firingSequence;
 public Holder app=new Holder(); enum Phase{Receipt}
 public class Holder{public GameHolder CurrentGame=new GameHolder();}
 public class GameHolder{public Qub3.Native.Predictor Predictor=new Qub3.Native.Predictor();}
 void Queue(bool held){} void Capture(string value){} void Change(Phase phase){receipt=true;}
 public void Hold(){var g=app.CurrentGame;${source.slice(begin, end + 'Change(Phase.Receipt); return;'.length)}}
 public bool Evidence()=>${expression[1]}; }
`;
}
test(
  'harvest ACK is latched only after admitted edit/cargo/ACK and survives actual Predictor.Reset',
  { timeout: 90000 },
  () => {
    const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-harvest-ack-'));
    try {
      const files = fs.readdirSync(path.join(root, 'native/Unity/Assets/QUB3/Core')).filter(n => n.endsWith('.cs'));
      fs.writeFileSync(
        path.join(temp, 'Checks.csproj'),
        `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup>${files.map(n => `<Compile Include="${path.join(root, 'native/Unity/Assets/QUB3/Core', n)}"/>`).join('')}<Compile Include="Checks.cs"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
      );
      fs.writeFileSync(
        path.join(temp, 'Checks.cs'),
        probe('Before', before) +
          probe('Current', current) +
          `
class Checks {
 static void Check(bool value,string name){if(!value)throw new System.Exception(name);}
 static void Main(){
 var before=new Before{edited=true,inventory=true,firingSequence=4198};before.app.CurrentGame.Predictor.LastAck=4200;before.Hold();before.app.CurrentGame.Predictor.Reset(2);
 Check(before.receipt && !before.Evidence(),"baseline reproduces evidence loss after actual reset");
 var good=new Current{edited=true,inventory=true,firingSequence=4198};good.app.CurrentGame.Predictor.LastAck=4200;good.Hold();good.app.CurrentGame.Predictor.Reset(2);
 Check(good.receipt && good.Evidence(),"observed harvest ACK survives reset");
 for(int bad=0;bad<4;bad++){var denied=new Current{edited=bad!=0,inventory=bad!=1,firingSequence=bad==3?0:4198};denied.app.CurrentGame.Predictor.LastAck=bad==2?4197:4200;denied.Hold();Check(!denied.Evidence(),"missing edit/cargo/ACK/positive sequence refuses "+bad);if(bad<3)Check(!denied.receipt,"original gate remains closed "+bad);}
 var latest=new Current{edited=false,inventory=true,firingSequence=4198};latest.app.CurrentGame.Predictor.LastAck=5000;Check(!latest.Evidence(),"a later ACK alone is not harvest proof");
 System.Console.WriteLine("PASS actual observer source + actual Core Reset: baseline reproduced; historical ACK retained; five denials");}}
`,
      );
      const result = spawnSync(
        process.env.DOTNET || 'dotnet',
        ['run', '--project', path.join(temp, 'Checks.csproj'), '-c', 'Release'],
        { encoding: 'utf8', timeout: 85000 },
      );
      assert.equal(result.status, 0, result.stdout + result.stderr);
      assert.match(result.stdout, /PASS actual observer source/);
      process.stdout.write(result.stdout);
    } finally {
      fs.rmSync(temp, { recursive: true, force: true });
    }
  },
);
