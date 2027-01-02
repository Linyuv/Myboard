// 望月白板 — Electron 主进程（仅旧版对照，旧名 Linboard）
'use strict';
const { app, BrowserWindow, ipcMain } = require('electron');
const path = require('path');

// 任务栏右键/进程名显示为 望月白板
app.setName('WangYueBoard');

let win = null;
let splashWin = null;

function createSplash() {
  splashWin = new BrowserWindow({
    width: 320, height: 150, frame: false, resizable: false, movable: true,
    center: true, alwaysOnTop: true, skipTaskbar: true, show: true,
    backgroundColor: '#ffffff',
    webPreferences: { contextIsolation: true, nodeIntegration: false }
  });
  splashWin.loadFile(path.join(__dirname, 'splash.html'));
}

function createWindow() {
  win = new BrowserWindow({
    width: 1600,
    height: 1000,
    minWidth: 1024,
    minHeight: 640,
    fullscreen: true,
    frame: false,
    show: false,
    kiosk: false,
    backgroundColor: '#ffffff',
    title: '望月白板',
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
  win.setTitle('望月白板');
  win.loadFile(path.join(__dirname, 'renderer', 'index.html'));
  win.once('ready-to-show', () => {
    win.setFullScreen(true);
    win.show();
    if (splashWin && !splashWin.isDestroyed()) { splashWin.close(); splashWin = null; }
  });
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
// 单实例：已有实例在跑时，新进程静默退出
const gotLock = app.requestSingleInstanceLock();
if (!gotLock) {
  app.quit();
} else {
  app.on('second-instance', () => {
    if (win && !win.isDestroyed()) { if (win.isMinimized()) win.restore(); win.show(); win.focus(); }
  });
  app.whenReady().then(() => { createSplash(); createWindow(); });
  app.on('window-all-closed', () => { if (process.platform !== 'darwin') app.quit(); });
}
