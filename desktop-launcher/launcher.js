'use strict';
(() => {
  const native = window.qub3native;
  document.getElementById('quit').addEventListener('click', () => native?.quit());
  document.getElementById('retry').addEventListener('click', () => native?.retry());
  if (document.body.dataset.mode === 'offline') {
    document.getElementById('message').textContent = "Can't reach the game server";
    document.getElementById('detail').textContent =
      'Check your connection and try again. You can keep this window open while you reconnect.';
    document.getElementById('retry').hidden = false;
  }
  if (native)
    native
      .get()
      .then(config => {
        if (config?.version) document.getElementById('version').textContent = `v${config.version}`;
      })
      .catch(() => {});
})();
