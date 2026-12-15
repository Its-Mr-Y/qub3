// Reproduce distributions from an actual NativeMetrics CSV (plain or gzip).
// Software sampling to LateUpdate is not physical input-to-photon latency.
const fs = require('node:fs');
const zlib = require('node:zlib');
const { summarize } = require('../../tools/summarize-profile.cjs');
const file = process.argv[2];
if (!file) throw Error('Pass a captured native CSV or CSV.gz');
const data = fs.readFileSync(file);
const csv = (file.endsWith('.gz') ? zlib.gunzipSync(data) : data).toString('utf8');
console.log(JSON.stringify(summarize(csv), null, 2));
