# 望月白板

望月白板（原名 Linboard）是给 Windows 触摸屏用的轻量白板。打开后全屏显示，直接在屏幕上写，界面没有系统标题栏，也不用联网。

当前版本：1.2.0
系统：Windows 10 / 11，x64
下载：[Releases](https://github.com/Linyuv/Myboard/releases/latest)。文件是单文件 exe，免安装。

## 简介

- 面向触控大屏和触控笔记本的本地白板，完全离线。
- 单文件可执行程序，免安装，启动后直接进入白板。
- 笔迹、橡皮、背景、撤销、选择、翻页、手背擦除都在底部一键可达。
- 界面和提示全部为中文。

## 使用

- **笔**：点底部“笔”选择颜色和粗细。笔工具下，手背或手掌压到屏幕会自动擦除。
- **橡皮**：默认是橡皮擦除，按住拖动即可；也可以切到圈选擦除。手背擦除开关和接触面积校准都在橡皮面板里。
- **背景**：切换纸张背景色，也支持自定义颜色。
- **撤销**：点底部“撤销”，或按 `Ctrl+Z`。
- **选择**：点“选择”后，可以点中一笔，也可以拖一个圈选中多笔。选中的笔迹可以拖动，也可以从面板里删除。
- **单点 / 多点**：单点模式下，双指用于缩放和平移；多点模式下，多根手指可以同时书写。
- **清屏**：在“清屏”面板里把滑条从左拉到右，只清当前页。
- **翻页**：右下角有加页、上页、下页。
- **关闭**：左下角“关闭”，或按 `Shift+Esc`。

底部中间操作区从左到右固定为：笔、橡皮、背景、撤销、选择、单点/多点切换、清屏。

手背擦除没有触发时，进入“橡皮 → 校准手背面积”，按提示把手掌按在方框里。阈值会按这次测到的接触面积计算。

鼠标也能用。页面内容不会保存，退出后就没了；设置保存在 `%AppData%\WangYueBoard\settings.json`（首次启动会自动迁移旧版 `%AppData%\Linboard\settings.json`）。

## 本版变更

- 调整笔迹采样、收笔和渲染逻辑：抬笔时回落到落笔位置的异常点会被拒绝，收笔时清理尾部回跳点，渲染时再兜底，避免落点和抬点之间出现连线。
- 主题色由绿色改为靛蓝色，界面控件、浮层和按钮样式同步更新（不修改图标内容）。
- 移除启动画面，改为直接显示主窗口；按需构建调色板，异步合并界面状态刷新，历史记录改为增量存储，页面笔迹使用绘制缓存。
- 应用更名为「望月白板」，程序集名改为 `WangYueBoard`。
- 补齐崩溃提示窗口、单实例提醒、清空全部页面确认框；错误会写入 `%AppData%\WangYueBoard\last-error.log`。

## 已知情况

- 可执行文件没有代码签名。第一次运行时 Windows SmartScreen 可能拦截，需要手动允许。
- 手背擦除依赖触摸屏上报接触面积。有些只上报坐标的触摸屏，程序读不到面积，校准会显示“未读取到接触面积”。

## 构建

需要 .NET 8 SDK，建议在 Windows x64 上执行：

```powershell
dotnet publish native/Linboard/Linboard.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None `
  -p:DebugSymbols=false `
  -o native/publish
```

GitHub Actions 会在推送到 `main` 时构建，并检查程序能否启动、第二个实例是否会退出。

## 目录

- `native/Linboard/`：当前版本，WPF / .NET 8。
- `main.js`、`preload.js`、`splash.html`、`renderer/`：1.0 的 Electron 版本源码，保留作对照，不再参与构建。
- `.github/workflows/build.yml`：Windows 构建。

## 许可证

[MIT](LICENSE)
