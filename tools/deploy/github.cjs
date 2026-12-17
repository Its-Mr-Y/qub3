'use strict';
const API = 'https://api.github.com/repos/Its-Mr-Y/qub3/';
function githubGet(token = process.env.GITHUB_TOKEN, request = fetch) {
  return async suffix => {
    let r;
    for (let attempt = 0; attempt < 3; attempt++) {
      try {
        r = await request(API + suffix, {
          // The release runs a long browser suite between provenance reads. Do
          // not reuse a pooled socket after that idle period.
          headers: {
            ...(token ? { Authorization: `Bearer ${token}` } : {}),
            Accept: 'application/vnd.github+json',
            Connection: 'close',
          },
          signal: AbortSignal.timeout(30000),
        });
        break;
      } catch (error) {
        const transient =
          (error instanceof TypeError && error.message === 'fetch failed') || error?.name === 'TimeoutError';
        if (!transient || attempt === 2) throw error;
        await new Promise(resolve => setTimeout(resolve, 200 * (attempt + 1)));
      }
    }
    if (!r.ok) throw Error('GitHub verification failed: ' + r.status);
    return r.json();
  };
}
async function requireGreenMain(commit, token = process.env.GITHUB_TOKEN, request = fetch) {
  if (!/^[a-f0-9]{40}$/.test(commit)) throw Error('Invalid CI commit');
  const get = githubGet(token, request);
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
module.exports = { requireGreenMain, githubGet };
