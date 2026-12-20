'use strict';
const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('lin', {
  minimize: () => ipcRenderer.send('win:minimize')
});
