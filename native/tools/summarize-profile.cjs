const fs = require('node:fs');
function summarize(csv) {
  const lines = csv.split(/\r?\n/),
    comments = lines.filter(x => x.startsWith('#')),
    data = lines.filter(x => x && !x.startsWith('#')),
    header = data.shift()?.split(',');
  if (!header?.includes('frame_ms')) throw Error('Not a native profile CSV');
  const rows = data.map(x => x.split(','));
  const report = {
    warning:
      'Only actual Unity player captures are performance evidence. Software sample-to-LateUpdate is not input-to-photon latency.',
    frames: rows.length,
    metadata: comments,
    metrics: {},
  };
  for (let col = 0; col < header.length; col++) {
    const values = rows
      .map(r => r[col])
      .filter(x => x !== undefined && x !== 'NA' && x !== '')
      .map(Number)
      .filter(Number.isFinite)
      .sort((a, b) => a - b);
    if (!values.length) {
      report.metrics[header[col]] = { available: false };
      continue;
    }
    const p = f => values[Math.min(values.length - 1, Math.ceil(values.length * f) - 1)];
    report.metrics[header[col]] = {
      samples: values.length,
      min: values[0],
      p50: p(0.5),
      p95: p(0.95),
      p99: p(0.99),
      max: values.at(-1),
    };
  }
  return report;
}
if (require.main === module) {
  if (!process.argv[2]) throw Error('Pass a CSV from --profile-native');
  console.log(JSON.stringify(summarize(fs.readFileSync(process.argv[2], 'utf8')), null, 2));
}
module.exports = { summarize };
