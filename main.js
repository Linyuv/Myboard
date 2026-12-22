// Linboard — Electron 主进程（只用内置模块，零第三方依赖）
'use strict';
const { app, BrowserWindow, ipcMain } = require('electron');
const path = require('path');

// 任务栏右键/进程名显示为 Linboard
app.setName('Linboard');

let win = null;

function createWindow() {
  win = new BrowserWindow({
    width: 1600,
    height: 1000,
    minWidth: 1024,
    minHeight: 640,
    fullscreen: true,
    frame: false,
    kiosk: false,
    backgroundColor: '#ffffff',
    title: 'Linboard',
    icon: path.join(__dirname, 'renderer', 'icon.ico'),
    autoHideMenuBar: true,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: false
    }
  });
  // 任务栏/系统菜单显示应用名
  win.setTitle('Linboard');
  win.loadFile(path.join(__dirname, 'renderer', 'index.html'));
  win.once('ready-to-show', () => { win.setFullScreen(true); });
  win.on('restore', () => { win.setFullScreen(true); });
  // 退出全屏/退出：Esc 或 F11
  win.on('enter-full-screen', () => { win.webContents.send && null; });
  win.webContents.on('before-input-event', (evt, input) => {
    if (input.type === 'keyDown' && input.key === 'Escape' && input.shift) { app.quit(); }
  });
}

ipcMain.on('win:close', () => {
  if (win && !win.isDestroyed()) { try { win.destroy(); } catch (e) {} }
  app.quit();
});
app.whenReady().then(createWindow);
app.on('window-all-closed', () => { if (process.platform !== 'darwin') app.quit(); });
