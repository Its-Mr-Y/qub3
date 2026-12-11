'use strict';

const { test } = require('node:test');
const assert = require('node:assert/strict');
const { createNewsFeed } = require('../launcher-news.cjs');
const bundled = require('../launcher/news.json');

const example = {
  version: 1,
  groups: [{ date: '2026-12-10', entries: [{ title: 'Flight notes', body: 'Two pilots returned.' }] }],
};
const json = value => new Response(JSON.stringify(value));

test('bundled news is immediately available, and online checks deliver only changed news', async () => {
  const changed = [];
  const requests = [];
  const feed = createNewsFeed({
    fetchNews(url, options) {
      requests.push([url, options]);
      return json(example);
    },
    onChange: news => changed.push(news),
    log() {},
  });
  assert.deepEqual(feed.snapshot(), bundled);
  assert.equal(requests.length, 0);
  await feed.refresh();
  await feed.refresh();
  assert.deepEqual(feed.snapshot(), example);
  assert.deepEqual(changed, [example]);
  assert.equal(requests[0][0], 'https://qub3.dev/download/launcher-news.yml');
  assert.equal(requests[0][1].redirect, 'error');
  assert.equal(requests[0][1].credentials, 'omit');
});

test('a conventional YAML feed retains ISO date strings and supports a multiline article body', async () => {
  const source = [
    'version: 1',
    'groups:',
    '  - date: 2026-12-10',
    '    entries:',
    '      - title: Flight notes',
    '        body: >-',
    '          Two pilots',
    '          returned.',
  ].join('\n');
  const feed = createNewsFeed({ fetchNews: () => new Response(source), onChange() {}, log() {} });
  await feed.refresh();
  assert.deepEqual(feed.snapshot(), example);
});

test('duplicate in-flight refreshes share the request and preserve current news until it completes', async () => {
  let resolve;
  let requests = 0;
  const feed = createNewsFeed({
    fetchNews() {
      requests++;
      return new Promise(done => {
        resolve = done;
      });
    },
    onChange() {},
    log() {},
  });
  const first = feed.refresh();
  assert.equal(first, feed.refresh());
  assert.equal(requests, 1);
  assert.deepEqual(feed.snapshot(), bundled);
  resolve(json(example));
  await first;
  assert.deepEqual(feed.snapshot(), example);
});

test('network, bad dates, invalid data and oversized streams leave last good news in place', async () => {
  const invalidDate = structuredClone(example);
  invalidDate.groups[0].date = '2026-02-30';
  const responses = [
    () => json(example),
    () => {
      throw Error('offline');
    },
    () => new Response('Not found', { status: 404 }),
    () => new Response('invalid JSON'),
    () => json(invalidDate),
    () => json({ version: 1, groups: [{ date: '2026-12-10', entries: [{ title: '', body: 'body' }] }] }),
    () => new Response('{}', { headers: { 'Content-Length': '1048577' } }),
    () => new Response(new Uint8Array(256 * 1024 + 1)),
  ];
  const changes = [],
    errors = [];
  const feed = createNewsFeed({
    fetchNews: () => responses.shift()(),
    onChange: s => changes.push(s),
    log: (...a) => errors.push(a),
  });
  while (responses.length) {
    await feed.refresh();
    assert.deepEqual(feed.snapshot(), example);
  }
  assert.deepEqual(changes, [example]);
  assert.equal(errors.length, 7);
});
