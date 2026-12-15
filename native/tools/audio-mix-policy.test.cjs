const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../../public/_partB.js'), 'utf8');
assert.equal(
  crypto.createHash('sha256').update(source).digest('hex'),
  'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'reviewed original browser audio policy changed',
);
function original(name) {
  const match = source.match(new RegExp(`function ${name}\\(\\) \\{[\\s\\S]*?\\n\\}`));
  assert.ok(match, `missing original ${name}`);
  return match[0];
}

test('actual browser music and WebAudio buses have independent focus, pause, and mix policy', async () => {
  const media = {
    loop: false,
    paused: false,
    volume: -1,
    currentTime: 12,
    plays: 0,
    pauses: 0,
    pause() {
      this.pauses++;
      this.paused = true;
    },
    play() {
      this.plays++;
      this.paused = false;
      return Promise.resolve();
    },
  };
  const bus = { gain: { value: -1 } },
    fx = { gain: { value: -1 } },
    eng = { gain: { value: -1 } };
  const ctx = {
    menuMusic: media,
    BUS: bus,
    FXB: fx,
    ENGB: eng,
    AC: {},
    musicIndex: 0,
    MUSIC_TRACKS: [{ src: '/music/enigma.wav' }],
    dockMusic: { src: '/music/docked.mp3' },
    musicPending: null,
    musicBlocked: false,
    flightMusicPosition: 0,
    me: { set: { master: 0.8, music: 0.65, sfx: 0.35, eng: 0.25, bgMute: true } },
    document: { hidden: false, hasFocus: () => true },
    dockedAtHub: () => false,
    clamp: (v, min, max) => Math.min(max, Math.max(min, v)),
    updateMusicReadout: () => {},
  };
  vm.runInNewContext(`${original('syncMusic')}\n${original('applyAudio')}`, ctx);
  ctx.applyAudio();
  assert.equal(media.volume, 0.8 * 0.65);
  assert.deepEqual([bus.gain.value, fx.gain.value, eng.gain.value], [0.8, 0.35, 0.25]);
  ctx.document.hidden = true;
  ctx.applyAudio();
  assert.equal(media.paused, true);
  assert.equal(bus.gain.value, 0);
  assert.deepEqual([fx.gain.value, eng.gain.value], [0.35, 0.25], 'focus mutes only shared bus');
  ctx.document.hidden = false;
  ctx.document.hasFocus = () => false;
  ctx.applyAudio();
  assert.equal(media.paused, true, 'unfocused visible document must mute too');
  ctx.me.set.bgMute = false;
  ctx.applyAudio();
  assert.equal(media.plays, 1, 'disabled policy resumes separate music');
  assert.equal(bus.gain.value, 0.8, 'disabled policy unmutes shared bus');
  await Promise.resolve();
  await Promise.resolve();
  ctx.me.set.master = 0;
  ctx.applyAudio();
  assert.equal(media.volume, 0);
  assert.equal(media.paused, true, 'zero master pauses music regardless of focus policy');
  assert.equal(bus.gain.value, 0);
  ctx.me.set.master = 0.6;
  ctx.me.set.music = 0.5;
  ctx.me.set.eng = 0;
  ctx.me.set.sfx = 1;
  ctx.applyAudio();
  assert.equal(media.volume, 0.3);
  assert.deepEqual([bus.gain.value, fx.gain.value, eng.gain.value], [0.6, 1, 0]);
});

// Guard the integration seam, not an invented simulated Unity audio device. The
// C#9 compile separately checks these real methods against the installed Unity refs.
test('installed soundtrack delivers both visibility and focus callbacks to the actual selector', () => {
  const runtime = fs.readFileSync(path.join(__dirname, '../Unity/Assets/QUB3/Runtime/NativeSoundtrack.cs'), 'utf8');
  function verify(text) {
    assert.match(
      text,
      /void OnApplicationPause\(bool paused\)\s*\{\s*applicationPaused = paused;\s*if \(selector != null && source != null\)\s*Tick\(\);/,
    );
    assert.match(
      text,
      /void OnApplicationFocus\(bool hasFocus\)\s*\{\s*focusKnown = true;\s*focused = hasFocus;\s*if \(selector != null && source != null\)\s*Tick\(\);/,
    );
    assert.match(text, /bool hasFocus = focusKnown \? focused : Application\.isFocused;/);
    assert.match(text, /applicationPaused \|\| !hasFocus,\s*hasFocus\s*\);/);
    assert.match(text, /bool muted = context\.Muted \|\| !\(context\.Master \* context\.Music > 0\);/);
    assert.match(text, /Apply\(selector\.Sync\(context, CurrentMedia\(\), Elapsed\(\)\), context\);/);
  }
  verify(runtime);
  // Two production-source mutants that once could silently keep music playing.
  for (const bad of [
    runtime.replace('applicationPaused || !hasFocus,', '!hasFocus,'),
    runtime.replace('focused = hasFocus;', 'focused = true;'),
    runtime.replace('applicationPaused = paused;', 'applicationPaused = false;'),
    runtime.replace(
      'if (selector != null && source != null)\n                Tick();',
      'if (selector != null && source != null)\n                return;',
    ),
  ]) {
    assert.notEqual(bad, runtime, 'mutant must change installed source');
    assert.throws(() => verify(bad), 'mutant must fail soundtrack routing assertion');
  }
});
