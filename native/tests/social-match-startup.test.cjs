'use strict';
// Compiles the installed development observer's pure pre-auth gate, and checks
// the original Unity Awake/Start lifecycle seams without starting Unity/services.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime', p), 'utf8');
const host = read('NativeApp.cs');
const hostAuth = read('NativeApp.Authentication.cs');
const observer = read('NativeSocialMatchSmoke.cs');
function lifecycle(h = host, o = observer, auth = hostAuth) {
  const hostAwake = h.split('        void Awake()')[1]?.split('        void Start()')[0];
  const hostStart = h.split('        void Start()')[1]?.split('        public void ReconnectForMiningSmoke()')[0];
  const smokeAwake = o.split('        void Awake()')[1]?.split('        IEnumerator Start()')[0];
  const smokeStart = o.split('        IEnumerator Start()')[1]?.split('        void Log(')[0];
  assert.ok(hostAwake && hostStart && smokeAwake && smokeStart, 'current installed lifecycle methods');
  assert.match(h, /string endpoint = "",/);
  assert.match(hostAwake, /accounts\.User = user;/);
  assert.doesNotMatch(hostAwake, /endpoint\s*=\s*args\[serverArg \+ 1\]/);
  assert.match(hostStart, /ServerEndpoint\.LaunchAddress\(args,/);
  assert.match(hostStart, /endpoint = root\.AbsoluteUri;/);
  assert.match(h, /bool matches = salvage \|\| Flag\("--native-matches"\);/);
  assert.match(hostStart, /nativeMatchesRequested = launch\.Matches;/);
  assert.match(
    hostStart,
    /if \(nativeSocialRequested\) \{ socialPanel = gameObject\.AddComponent<NativeSocialPanel>\(\); socialPanel\.Attach\(this\); \}/,
  );
  assert.match(auth, /session = new Session\(endpoint, requestedFeatureMinor, requestedFeatureMinor == 12\);/);
  assert.match(o, /\[DefaultExecutionOrder\(1000\)\]/);
  assert.match(h, /\[DefaultExecutionOrder\(-100\)\]/);
  assert.doesNotMatch(smokeAwake.replace(/\/\/[^\n]*/g, ''), /\bSignIn\s*\(|signIn\.Invoke|app\.SmokeMode = true/);
  assert.match(smokeAwake, /Need\(ConfigAdmitted\(rawArgs, explicitServer, true, true, true\)/);
  assert.match(smokeAwake, /if \(app != null\) app\.enabled = false;/);
  assert.match(smokeStart, /yield return null;\s*if \(done\) yield break;/);
  assert.ok(smokeStart.indexOf('yield return null;') < smokeStart.indexOf('Need(ConfigAdmitted('));
  assert.ok(smokeStart.indexOf('Need(ConfigAdmitted(') < smokeStart.indexOf('signIn.Invoke(app, null)'));
  assert.match(smokeStart, /GetComponent<NativeSocialPanel>\(\) != null/);
  assert.match(smokeStart, /endpointField\.GetValue\(app\) as string/);
  assert.match(smokeStart, /\(bool\)matchesField\.GetValue\(app\), \(bool\)socialField\.GetValue\(app\), hostStarted/);
  assert.match(smokeStart, /app\.CurrentGame == null && !app\.SmokeMode && !app\.AccountBusyForSmoke/);
  assert.match(o, /Need\(g\.Session\.RequestedMinor == 9, "requested-protocol-is-not-9"\)/);
  assert.match(o, /Need\(g\.CompetitiveSupported && g\.Social\.Supported,\s*"server-did-not-negotiate-exact-1\.9"\)/);
  assert.match(o, /\["requestedMinor"\] = g\.Session\.RequestedMinor/);
  assert.match(o, /&& SelfScope\(g\) && PrivateOwn\(g\)/);
  assert.match(o, /g\.Predictor\.LastAck > 0 && g\.Predictor\.LastAck <= g\.Predictor\.Sequence/);
}
test('installed Host Awake/Start model orders server parsing before observer authentication', () => {
  lifecycle();
  const wrong = [
    [host, observer.replace('yield return null;', '// no lifecycle boundary')],
    [
      host,
      observer.replace(
        'Need(ConfigAdmitted(Environment.GetCommandLineArgs(),',
        'Need(true || ConfigAdmitted(Environment.GetCommandLineArgs(),',
      ),
    ],
    [host, observer.replace('if (app != null) app.enabled = false;', '/* allow host to Start */')],
    [host, observer.replace('app.CurrentGame == null && !app.SmokeMode && !app.AccountBusyForSmoke', 'true')],
    [host.replace('endpoint = root.AbsoluteUri;', '/* ignore explicit endpoint */'), observer],
    [host, observer.replace('Need(g.Session.RequestedMinor == 9', 'Need(true')],
  ];
  for (const [h, o] of wrong) assert.throws(() => lifecycle(h, o));
});
test('installed C#9 startup gate refuses pre-Start/default18080/mismatch/no-optin (compiled wrong variants)', () => {
  lifecycle();
  const extracted = observer.match(
    /        internal static bool ConfigAdmitted\([\s\S]*?&& port <= 65535 && port != 18080;\s*\}/,
  )?.[0];
  assert.ok(extracted, 'use installed actual pure gate');
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-social-startup-'));
  try {
    fs.writeFileSync(
      path.join(dir, 'Gate.csproj'),
      '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable></PropertyGroup></Project>',
    );
    function run(code) {
      fs.writeFileSync(
        path.join(dir, 'Program.cs'),
        `using System; class Gate { ${code}
        static void Main() {
          string[] A(string url) => new[] {"player", "--native-server",url,"--native-matches","--native-social-match-smoke"};
          bool Valid(string[] a,string configured,bool match=true,bool social=true,bool started=true) => ConfigAdmitted(a,configured,match,social,started);
          if (!Valid(A("http://127.0.0.1:19234"),"http://127.0.0.1:19234")
            || Valid(A("http://127.0.0.1:19234"),"http://127.0.0.1:19234",started:false)
            || Valid(A("http://127.0.0.1:18080"),"http://127.0.0.1:18080")
            || Valid(A("http://127.0.0.1:19234"),"http://127.0.0.1:18080")
            || Valid(new[]{"player","--native-server","http://127.0.0.1:19234","--native-social-match-smoke"},"http://127.0.0.1:19234")
            || Valid(A("http://127.0.0.1:19234"),"http://127.0.0.1:19234",match:false)
            || Valid(A("http://127.0.0.1:19234"),"http://127.0.0.1:19234",social:false)
            || Valid(new[]{"player","--native-matches","--native-social-match-smoke"},null)
            || Valid(new[]{"player","--native-server","http://127.0.0.1:19234","--native-server","http://127.0.0.1:19235","--native-matches","--native-social-match-smoke"},"http://127.0.0.1:19235")
            || Valid(A("http://127.0.0.1:19234/other"),"http://127.0.0.1:19234/other")
            || Valid(A("https://127.0.0.1:19234"),"https://127.0.0.1:19234")
            || Valid(A("http://localhost:19234"),"http://localhost:19234")
            || Valid(A("http://127.0.0.1:0"),"http://127.0.0.1:0")
            || Valid(new[]{"player","--native-server","http://127.0.0.1:19234","--native-matches","--native-social-match-smoke","--native-races"},"http://127.0.0.1:19234")
            || Valid(new[]{"player","--native-server","http://127.0.0.1:19234","--native-matches","--native-social-match-smoke","--native-pad-smoke"},"http://127.0.0.1:19234"))
            throw new Exception("startup-admission-wrong-variant");
          Console.WriteLine("actual-source pure startup gate PASS");
        }
      }`,
      );
      return spawnSync(
        process.env.DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet',
        ['run', '--project', path.join(dir, 'Gate.csproj'), '-c', 'Release'],
        { encoding: 'utf8', timeout: 90000, env: { ...process.env, DOTNET_CLI_HOME: '/home/freehand' } },
      );
    }
    const current = run(extracted);
    assert.equal(current.status, 0, current.stdout + current.stderr);
    assert.match(current.stdout, /actual-source pure startup gate PASS/);
    for (const [name, from, to] of [
      ['before Start', '!hostStarted || ', ''],
      ['default endpoint', ' && port != 18080', ''],
      ['configured mismatch', 'configuredEndpoint != explicitEndpoint', 'false'],
      ['no opt-in', 'matchCount != 1', 'false'],
    ]) {
      assert.ok(extracted.includes(from), name);
      const wrong = run(extracted.replace(from, to));
      assert.notEqual(wrong.status, 0, name + ': compiled wrong variant must refuse');
      assert.match(wrong.stderr, /startup-admission-wrong-variant/, name);
    }
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
