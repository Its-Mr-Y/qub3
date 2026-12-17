'use strict';
const fs = require('node:fs');
const path = require('node:path');

const CAPABILITY = 'greenhouse-orbit';
const VERSION = 'v33.4';
const START_LEAD_MS = 5000;
const MAX_EPOCH = 8_640_000_000_000_000;

function parseFeed(text) {
  if (!text) return {};
  const field = key => {
    const lines = [...text.matchAll(new RegExp(`^${key}:[ \\t]*([^\\s]+)[ \\t]*\\r?$`, 'gm'))];
    return lines.length === 1 ? lines[0][1] : '';
  };
  return { version: field('version'), commit: field('commit') };
}

function pairedFeeds(windows, mac) {
  return (
    windows.version === VERSION &&
    mac.version === VERSION &&
    /^[a-f0-9]{10}$/.test(windows.commit) &&
    windows.commit === mac.commit
  );
}

// A process uses a monotonic clock after sampling UTC at startup. The epoch survives
// restart; this is release state, not part of the pilot save or downloadable release.
const startedAt = Date.now() - Math.floor(process.uptime() * 1000);
const clock = () => startedAt + Math.floor(process.uptime() * 1000);

function loadEpoch(file) {
  let raw;
  try {
    raw = fs.readFileSync(file, 'utf8');
  } catch (error) {
    if (error.code === 'ENOENT') return null;
    throw error;
  }
  const epoch = Number(raw);
  if (!/^[1-9]\d*\n$/.test(raw) || !Number.isSafeInteger(epoch) || epoch > MAX_EPOCH)
    throw Error('Invalid Greenhouse orbit epoch: refusing to reset phase');
  return epoch;
}

function writeEpoch(file, epoch) {
  // Single authoritative server owns this path. Do not publish from memory until
  // the replacement and its containing directory are both durable.
  const tmp = `${file}.tmp`;
  const fd = fs.openSync(tmp, 'w', 0o600);
  try {
    fs.writeFileSync(fd, `${epoch}\n`);
    fs.fsyncSync(fd);
  } finally {
    fs.closeSync(fd);
  }
  fs.renameSync(tmp, file);
  const dir = fs.openSync(path.dirname(file), 'r');
  try {
    fs.fsyncSync(dir);
  } finally {
    fs.closeSync(dir);
  }
}

function createRollout(file, now = clock) {
  let epoch = loadEpoch(file);
  return {
    get epoch() {
      return epoch;
    },
    blocksLegacy(paired) {
      return epoch !== null || paired;
    },
    advance(paired, draining) {
      if (epoch !== null || !paired || draining) return false;
      const start = now() + START_LEAD_MS;
      writeEpoch(file, start);
      epoch = start;
      return true;
    },
    frame(mid, ts = now()) {
      return epoch === null ? undefined : { mid, epoch, ts };
    },
  };
}

module.exports = { CAPABILITY, VERSION, clock, parseFeed, pairedFeeds, createRollout };
