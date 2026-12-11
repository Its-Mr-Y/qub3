'use strict';

const bundled = require('./launcher/news.json');
const jsYaml = require('js-yaml');
const NEWS_URL = 'https://qub3.dev/download/launcher-news.yml';
const MAX_BYTES = 256 * 1024;

function boundedText(text, limit) {
  if (typeof text !== 'string' || !text.trim() || text.length > limit) throw Error('Invalid news text');
  return text.trim();
}

function validateNews(news) {
  if (news?.version !== 1 || !Array.isArray(news.groups) || !news.groups.length || news.groups.length > 120) {
    throw Error('Invalid news feed');
  }
  const dates = new Set();
  let count = 0;
  const groups = news.groups
    .map(group => {
      const date = group?.date;
      if (typeof date !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(date) || dates.has(date))
        throw Error('Invalid news date');
      const instant = new Date(date + 'T00:00:00Z');
      if (!Number.isFinite(+instant) || instant.toISOString().slice(0, 10) !== date) throw Error('Invalid news date');
      dates.add(date);
      if (!Array.isArray(group.entries) || !group.entries.length || (count += group.entries.length) > 160) {
        throw Error('Invalid news entry count');
      }
      const entries = group.entries.map(entry => ({
        title: boundedText(entry?.title, 140),
        body: boundedText(entry?.body, 4000),
      }));
      return { date, entries };
    })
    .sort((a, b) => b.date.localeCompare(a.date));
  return { version: 1, groups };
}

async function readNews(response) {
  if (!response.ok) throw Error('Feed HTTP ' + response.status);
  if (Number(response.headers.get('content-length')) > MAX_BYTES) {
    await response.body?.cancel();
    throw Error('Feed exceeds size limit');
  }
  const reader = response.body?.getReader();
  if (!reader) throw Error('Missing feed content');
  const chunks = [];
  let bytes = 0;
  try {
    while (true) {
      const { done, value } = await reader.read();
      if (done) break;
      bytes += value.byteLength;
      if (bytes > MAX_BYTES) {
        await reader.cancel();
        throw Error('Feed exceeds size limit');
      }
      chunks.push(value);
    }
  } finally {
    reader.releaseLock();
  }
  const source = Buffer.concat(chunks, bytes).toString('utf8');
  return validateNews(jsYaml.load(source, { schema: jsYaml.JSON_SCHEMA }));
}

function createNewsFeed({ fetchNews, onChange, log }) {
  let current = validateNews(bundled);
  let inFlight = null;
  async function refreshOnce() {
    try {
      const response = await fetchNews(NEWS_URL, {
        cache: 'no-store',
        credentials: 'omit',
        redirect: 'error',
        signal: AbortSignal.timeout(6000),
      });
      const next = await readNews(response);
      if (JSON.stringify(current) !== JSON.stringify(next)) {
        current = next;
        onChange(current);
      }
    } catch (error) {
      log('news: retained local feed:', error.message);
    }
  }
  return {
    snapshot: () => current,
    refresh() {
      if (!inFlight)
        inFlight = refreshOnce().finally(() => {
          inFlight = null;
        });
      return inFlight;
    },
  };
}

module.exports = { createNewsFeed };
