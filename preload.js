'use strict';
const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('lin', {
  close: () => ipcRenderer.send('win:close')
});
