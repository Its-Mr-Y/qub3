// Injected only into the portable localhost review build. Never part of production.
(function () {
  const panel = document.createElement('aside');
  panel.id = 'ally-review';
  panel.style.cssText =
    'position:fixed;z-index:99999;right:8px;top:8px;width:320px;padding:12px;background:#08141ff5;color:#e7fff8;border:1px solid #85e7d0;font:14px system-ui;border-radius:6px';
  panel.innerHTML =
    '<b>QUB3 · local Ally review</b><div style="font-size:12px">Disposable data · no live connection</div><p><label>Power <select id="ar-power"><option>Plugged in</option><option>Battery</option></select></label> <input id="ar-watts" placeholder="Mode / watts" style="width:110px"></p><p><label>Scene <select id="ar-scene"><option value="hub">Hub / docking</option><option value="haven">Haven / gas clouds</option><option value="fresh">Fresh pilot</option></select></label> <label>Graphics <select id="ar-quality"><option>low</option><option selected>medium</option><option>high</option></select></label> <button id="ar-load">Load</button></p><label><input id="ar-cockpit" type="checkbox"> Cockpit view</label><p><button id="ar-run">Compare BEFORE / AFTER</button> <button id="ar-export">Save results</button></p><p><button id="ar-start">Start first-catch timer</button> <button id="ar-hide">Hide panel (F9)</button></p><div id="ar-status">Waiting for the local game…</div>';
  document.body.appendChild(panel);
  const $ = s => panel.querySelector(s),
    sleep = ms => new Promise(r => setTimeout(r, ms));
  let hiddenDuringRun = false;
  addEventListener('visibilitychange', () => {
    if (document.hidden) hiddenDuringRun = true;
  });
  let busy = false,
    start = null,
    events = [],
    lastStage = '',
    results = [];
  try {
    results = JSON.parse(localStorage.getItem('qub3_ally_results') || '[]');
  } catch {}
  const stats = a => {
      a = a.filter(Number.isFinite).sort((a, b) => a - b);
      return {
        count: a.length,
        p50: a[Math.floor(a.length * 0.5)],
        p95: a[Math.floor(a.length * 0.95)],
        p99: a[Math.floor(a.length * 0.99)],
      };
    },
    status = s => ($('#ar-status').textContent = s),
    record = r => {
      results.push(r);
      localStorage.setItem('qub3_ally_results', JSON.stringify(results));
    };
  const scene = new URL(location.href).searchParams.get('scene') || 'hub';
  $('#ar-scene').value = scene;
  $('#ar-load').onclick = () => {
    if (busy) return;
    const q = window.__q3,
      me = q?.me || {},
      quality = $('#ar-quality').value;
    me.set = {
      ...me.set,
      preset: quality,
      quality,
      scale: { low: 0.7, medium: 0.9, high: 1 }[quality],
      aa: quality === 'high',
      dynRes: false,
      fpsCap: 60,
      music: 0,
      showFps: true,
    };
    localStorage.setItem('qub3_me', JSON.stringify(me));
    location.href = '/play?scene=' + $('#ar-scene').value;
  };
  $('#ar-cockpit').onchange = () => {
    if (window.__q3) __q3.me.set.cockpit = $('#ar-cockpit').checked;
  };
  $('#ar-hide').onclick = () => (panel.hidden = true);
  addEventListener('keydown', e => {
    if (e.code === 'F9') {
      e.preventDefault();
      panel.hidden = !panel.hidden;
    }
  });
  $('#ar-export').onclick = () => {
    const blob = new Blob(
        [
          JSON.stringify(
            {
              build: window.ALLY_BUILD,
              intendedDevice: 'ROG Ally X (verify actual test device)',
              results,
              ongoingJourney: start ? { elapsedSeconds: (performance.now() - start) / 1000, events } : null,
            },
            null,
            2,
          ),
        ],
        { type: 'application/json' },
      ),
      a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = 'qub3-ally-results.json';
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  };
  $('#ar-run').onclick = async () => {
    const q = window.__q3;
    if (!q?.P || busy) return;
    busy = true;
    hiddenDuringRun = false;
    $('#ar-run').disabled = true;
    const oldView = q.view,
      oldReleased = q.G.released,
      oldMode = q.VIS.active,
      cockpit = q.me.set.cockpit;
    try {
      q.show(null);
      q.G.released = true;
      q.P.thr = 0;
      const p = q.P.pos.clone();
      q.view =
        scene === 'haven'
          ? {
              p: p
                .clone()
                .add(new THREE.Vector3(40, 20, 55))
                .toArray(),
              at: p.toArray(),
            }
          : { p: [220, 110, 760], at: [0, 20, 540] };
      const samples = [];
      for (const enhanced of [false, true]) {
        status((enhanced ? 'AFTER' : 'BEFORE') + ' · warming up…');
        q.setVisualMode(enhanced);
        await sleep(3000);
        q.PROF.log = [];
        q.PROF.cpu = [];
        status((enhanced ? 'AFTER' : 'BEFORE') + ' · measuring 30 seconds; keep this tab visible');
        await sleep(30000);
        const frames = q.PROF.log.slice(),
          cpu = q.PROF.cpu.slice();
        if (hiddenDuringRun || document.hidden || frames.length < 60) throw Error('Keep the tab visible and retry.');
        samples.push({
          enhanced,
          fps: (1000 * frames.length) / frames.reduce((a, b) => a + b, 0),
          frameMs: stats(frames),
          cpuMs: stats(cpu),
          buffer: [q.R.domElement.width, q.R.domElement.height],
          calls: q.R.info.render.calls,
          triangles: q.R.info.render.triangles,
        });
      }
      record({
        type: 'graphics',
        at: new Date().toISOString(),
        power: $('#ar-power').value,
        powerMode: $('#ar-watts').value,
        scene,
        cockpit,
        settings: { ...q.me.set },
        gpu: (() => {
          const gl = q.R.getContext(),
            ext = gl.getExtension('WEBGL_debug_renderer_info');
          return ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
        })(),
        browser: navigator.userAgent,
        viewport: [innerWidth, innerHeight],
        dpr: devicePixelRatio,
        samples,
      });
      status(
        samples
          .map(
            s =>
              (s.enhanced ? 'AFTER ' : 'BEFORE ') + s.fps.toFixed(1) + ' fps / ' + s.frameMs.p95.toFixed(1) + ' ms p95',
          )
          .join(' · '),
      );
    } catch (e) {
      status(e.message);
    } finally {
      q.view = oldView;
      q.G.released = oldReleased;
      q.setVisualMode(oldMode);
      busy = false;
      $('#ar-run').disabled = false;
    }
  };
  $('#ar-start').onclick = () => {
    if (scene !== 'fresh') return status('Load the Fresh pilot scene first. It has no granted gear or materials.');
    start = performance.now();
    events = [];
    lastStage = '';
    status('Timer started. Play normally; F9 hides this panel.');
  };
  const ready = setInterval(() => {
    const q = window.__q3;
    if (!q?.P?.alive) return;
    clearInterval(ready);
    $('#ar-quality').value = q.me.set.quality;
    $('#ar-cockpit').checked = !!q.me.set.cockpit;
    status('Ready. Compare graphics or try the first-catch journey.');
  }, 300);
  setInterval(() => {
    if (!start || !window.__q3?.P) return;
    const q = __q3,
      d = q.cockpitReadouts(),
      stage = d.quest.title + ' / ' + q.G.sector;
    if (stage !== lastStage) {
      events.push({
        seconds: +((performance.now() - start) / 1000).toFixed(1),
        stage,
        cargo: { ...q.me.cargo },
        vault: { ...q.me.vault },
      });
      lastStage = stage;
    }
    if (QUB3.FISH_KEYS.some(k => (q.me.flog || {})[k] > 0)) {
      const elapsed = (performance.now() - start) / 1000;
      record({ type: 'first-catch', seconds: elapsed, events });
      start = null;
      status('First catch: ' + (elapsed / 60).toFixed(1) + ' minutes. Save results and note any confusing steps.');
    }
  }, 500);
})();
