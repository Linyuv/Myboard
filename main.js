// Linboard — Electron 主进程（只用内置模块，零第三方依赖）
'use strict';
const { app, BrowserWindow } = require('electron');
const path = require('path');

function createWindow() {
  const win = new BrowserWindow({
    width: 1600,
    height: 1000,
    minWidth: 1024,
    minHeight: 640,
    fullscreen: true,
    frame: false,
    kiosk: true,
    backgroundColor: '#ffffff',
    title: 'Linboard',
    autoHideMenuBar: true,
    webPreferences: {
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: false
    }
  });
  win.loadFile(path.join(__dirname, 'renderer', 'index.html'));
  win.once('ready-to-show', () => { win.setFullScreen(true); });
  // 退出全屏/退出：Esc 或 F11
  win.on('enter-full-screen', () => { win.webContents.send && null; });
  win.webContents.on('before-input-event', (evt, input) => {
    if (input.type === 'keyDown' && input.key === 'Escape' && input.shift) { app.quit(); }
  });
}

app.whenReady().then(createWindow);
app.on('window-all-closed', () => { if (process.platform !== 'darwin') app.quit(); });
