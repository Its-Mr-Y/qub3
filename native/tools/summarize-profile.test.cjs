const { test } = require('node:test'),
  assert = require('node:assert/strict'),
  { summarize } = require('./summarize-profile.cjs');
test('synthetic profile reduction preserves missing GPU and percentile units', () => {
  const r = summarize(
    '# synthetic test, not a measurement\nelapsed_s,frame_ms,gpu_frame_ms,sample_to_lateupdate_ms\n1,10,NA,NA\n2,20,NA,0.2\n3,30,NA,0.4\n',
  );
  assert.equal(r.frames, 3);
  assert.equal(r.metrics.frame_ms.p50, 20);
  assert.equal(r.metrics.frame_ms.p95, 30);
  assert.equal(r.metrics.gpu_frame_ms.available, false);
  assert.equal(r.metrics.sample_to_lateupdate_ms.samples, 2);
  assert.match(r.warning, /not input-to-photon/);
});
