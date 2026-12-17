// The only native features the game page can reach: settings, lifecycle, Steam and update status.
const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('qub3native', {
  desktop: true,
  get: () => ipcRenderer.invoke('get'),
  set: p => ipcRenderer.invoke('set', p),
  relaunch: () => ipcRenderer.invoke('relaunch'),
  quit: () => ipcRenderer.invoke('quit'),
  retry: () => ipcRenderer.invoke('retry'),
  steam: {
    info: () => ipcRenderer.invoke('steam-info'),
    ticket: () => ipcRenderer.invoke('steam-ticket'),
    presence: t => ipcRenderer.invoke('steam-presence', t),
  },
  update: { state: () => ipcRenderer.invoke('update-state'), restart: () => ipcRenderer.invoke('update-restart') },
});

// The game retains its existing bridge. Only the bundled launcher can request these actions.
if (location.protocol === 'file:' && location.pathname.endsWith('/launcher/index.html')) {
  contextBridge.exposeInMainWorld('qub3Launcher', {
    getState: () => ipcRenderer.invoke('launcher-state'),
    getNews: () => ipcRenderer.invoke('launcher-news'),
    onNews(callback) {
      const listener = (_event, content) => callback(content);
      ipcRenderer.on('launcher-news-changed', listener);
      return () => ipcRenderer.removeListener('launcher-news-changed', listener);
    },
    primary: () => ipcRenderer.invoke('launcher-primary'),
    check: () => ipcRenderer.invoke('launcher-check'),
    onState(callback) {
      const listener = (_event, snapshot) => callback(snapshot);
      ipcRenderer.on('launcher-changed', listener);
      return () => ipcRenderer.removeListener('launcher-changed', listener);
    },
  });
}
