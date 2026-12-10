'use strict';
const API = 'https://api.github.com/repos/Its-Mr-Y/qub3/';
async function requireGreenMain(commit, token = process.env.GITHUB_TOKEN, request = fetch) {
  if (!token) throw Error('GITHUB_TOKEN with contents/Actions read access is required');
  const get = async suffix => {
    const r = await request(API + suffix, {
      headers: { Authorization: `Bearer ${token}`, Accept: 'application/vnd.github+json' },
      signal: AbortSignal.timeout(30000),
    });
    if (!r.ok) throw Error('GitHub verification failed: ' + r.status);
    return r.json();
  };
  if ((await get('git/ref/heads/main')).object?.sha !== commit)
    throw Error('Release must match current main; rebuild after new merges');
  const latest = (await get(`actions/workflows/ci.yml/runs?head_sha=${commit}&event=push&per_page=100`))
    .workflow_runs?.[0];
  if (
    latest?.status !== 'completed' ||
    latest.conclusion !== 'success' ||
    latest.head_sha !== commit ||
    latest.head_branch !== 'main' ||
    latest.event !== 'push'
  )
    throw Error('Latest main CI for this commit has not passed');
  return latest;
}
module.exports = { requireGreenMain };
