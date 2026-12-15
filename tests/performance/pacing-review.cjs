// Actual rules, deterministic control policy. This is not a human playtest.
const fs = require('fs'),
  path = require('path'),
  T = require('three'),
  S = require('./shared')(T),
  out = path.resolve(__dirname, '../test-results/pacing-review');
fs.mkdirSync(out, { recursive: true });
const rig = S.CRAFT.rig1.fx.fish,
  eligible = S.FISH_KEYS.filter(k => S.FISH[k].s === 'haven' && S.FISH[k].l <= 1),
  reels = [];
for (const id of eligible)
  for (let phase = 0; phase < 10; phase++) {
    const f = { id, tn: 0.2, pg: 0.15, rt: phase, k: S.fishEase(id, 1) };
    let held = true,
      t = 0,
      result = 0;
    for (; t < 60 && result === 0; t += 1 / 60) {
      if (held && f.tn > 0.65) held = false;
      else if (!held && f.tn < 0.3) held = true;
      result = S.fishReel(f, held, 1 / 60, rig);
    }
    reels.push({ id, phase, seconds: +t.toFixed(2), landed: result === 1 });
  }
const window = S.fishHookWindow(rig, {}),
  network = [0, 120, 240, 450].map(rtt => ({
    rttMs: rtt,
    usableReactionMs: Math.round(window * 1000 - rtt - 1000 / 30),
    humanReactionAssumptions: [250, 450, 650].map(reaction => ({
      reactionMs: reaction,
      marginMs: Math.round(window * 1000 - rtt - 1000 / 30 - reaction),
    })),
  }));
const seconds = reels.map(r => r.seconds).sort((a, b) => a - b),
  result = {
    targetMinutes: [5, 10],
    method:
      'Deterministic reel policy using actual shared rules at Fishing 1; bite margins subtract a full RTT and one server tick. Human reaction values are scenarios, not observed players.',
    recipe: S.CRAFT.rig1.cost,
    oreNeeded: S.CRAFT.rig1.cost.plate * S.REFINE.plate.n,
    activeTowWaitSeconds: S.FISH_WAIT,
    serverHookWindowSeconds: window,
    experiencedHookWindowSeconds: S.fishHookWindow(rig, { haven_crumbpod: 1 }),
    network,
    reels: {
      trials: reels.length,
      landed: reels.filter(r => r.landed).length,
      min: seconds[0],
      median: seconds[Math.floor(seconds.length / 2)],
      max: seconds.at(-1),
    },
    recommendation:
      'Keep the 10-ore recipe, rewards and tier costs. Reduce navigation/unloading confusion first. First non-junk catch gets 0.35 seconds of hook grace; later catches retain their previous timing. Verify actual first-catch time and missed bites in an unassisted Ally playtest.',
  };
fs.writeFileSync(path.join(out, 'results.json'), JSON.stringify(result, null, 2));
console.log(JSON.stringify(result, null, 2));
