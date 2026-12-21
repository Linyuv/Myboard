/* Linboard —— 白板逻辑
 * 笔 / 橡皮(圈选+橡皮) / 背景 / 选择 / 单点多点 / 清屏 / 撤销 / 多页
 * 点击工具按钮即选中并弹出二级菜单（再次点击收起）
 * 单点模式：双指缩放 + 平移；多点模式：多指同时书写
 * 手背擦除：笔工具下，触点接触面积达阈值自动擦除
 */
'use strict';
(() => {
  const PALETTE = ['#e2483d', '#1e2a38', '#f5a623', '#f5ee1e', '#2f7cf6', '#8e5cf6', '#37c071', '#f59e0b', '#6b7280', '#ffffff'];
  const BG_PRESETS = ['#ffffff', '#f5f1e6', '#e8f1ff', '#eaf7ee', '#fff6e1', '#1d3b2a', '#111111'];
  const SIZES = [2, 4, 8];
  const STORAGE = 'linboard-settings-v1';

  const cv = document.getElementById('board');
  const ctx = cv.getContext('2d');
  const bgEl = document.getElementById('bg');
  const $ = (id) => document.getElementById(id);

  const els = {
    splash: $('splash'), splashOk: $('splashOk'),
    penPop: $('penPop'), eraserPop: $('eraserPop'), bgPop: $('bgPop'),
    selectPop: $('selectPop'), clearPop: $('clearPop'), menuPop: $('menuPop'),
    tUndo: $('tUndo'), tPen: $('tPen'), tEraser: $('tEraser'), tBg: $('tBg'),
    tSelect: $('tSelect'), tMode: $('tMode'), tClear: $('tClear'),
    penSizes: $('penSizes'), penPalette: $('penPalette'), penCustom: $('penCustom'),
    eraserSize: $('eraserSize'), palmToggle: $('palmToggle'), palmCalibrate: $('palmCalibrate'),
    bgPalette: $('bgPalette'), bgCustom: $('bgCustom'),
    prevPage: $('prevPage'), nextPage: $('nextPage'), pageNo: $('pageNo'), addPage: $('addPage'),
    menuBtn: $('menuBtn'), closeBtn: $('closeBtn'),
    menuClose: $('menuClose'), menuSettings: $('menuSettings'), menuList: document.querySelector('.menu-list'),
    setMode: $('setMode'), setPalm: $('setPalm'), setCalibrate: $('setCalibrate'), setBack: $('setBack'),
    calib: $('calib'), calibPad: $('calibPad'), calibVal: $('calibVal'),
    calibClose: $('calibClose'), calibSave: $('calibSave'),
    selDelete: $('selDelete'), selClear: $('selClear'), clearSlide: $('clearSlide'), clearThumb: $('clearThumb')
  };

  const state = {
    tool: 'pen',
    color: '#1e2a38',
    size: 4,
    eraserSize: 28,
    eraseMode: 'normal',      // normal | lasso
    bgColor: '#ffffff',
    multi: false,             // 单点(false) / 多点(true)
    palmErase: true,
    palmThreshold: 30,
    pages: [{ bg: '#ffffff', strokes: [] }],
    pageIndex: 0,
    view: { x: 0, y: 0, s: 1 },
    drawing: null,
    lassoPts: null,
    pointers: new Map(),
    pinch: null,
    selectedId: null,
    history: [],
    historyIndex: -1
  };

  // ---------- 设置 ----------
  function loadSettings() {
    try {
      const s = JSON.parse(localStorage.getItem(STORAGE) || '{}');
      if (s.color) state.color = s.color;
      if (s.size) state.size = s.size;
      if (s.eraserSize) state.eraserSize = s.eraserSize;
      if (s.eraseMode) state.eraseMode = s.eraseMode;
      if (s.bgColor) state.bgColor = s.bgColor;
      if (typeof s.palmErase === 'boolean') state.palmErase = s.palmErase;
      if (s.palmThreshold) state.palmThreshold = s.palmThreshold;
      if (typeof s.multi === 'boolean') state.multi = s.multi;
    } catch (e) {}
  }
  function saveSettings() {
    try {
      localStorage.setItem(STORAGE, JSON.stringify({
        color: state.color, size: state.size, eraserSize: state.eraserSize,
        eraseMode: state.eraseMode, bgColor: state.bgColor,
        palmErase: state.palmErase, palmThreshold: state.palmThreshold, multi: state.multi
      }));
    } catch (e) {}
  }

  // ---------- 画布 ----------
  function resize() {
    const dpr = window.devicePixelRatio || 1;
    const w = window.innerWidth, h = window.innerHeight;
    cv.width = Math.round(w * dpr);
    cv.height = Math.round(h * dpr);
    cv.style.width = w + 'px';
    cv.style.height = h + 'px';
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    render();
  }

  function toBoard(e) {
    const v = state.view;
    return { x: (e.clientX - v.x) / v.s, y: (e.clientY - v.y) / v.s };
  }
  function currentPage() { return state.pages[state.pageIndex]; }

  // ---------- 撤销 ----------
  function snapshot() {
    return JSON.stringify({ pages: state.pages, pageIndex: state.pageIndex });
  }
  function pushHistory() {
    state.history = state.history.slice(0, state.historyIndex + 1);
    state.history.push(snapshot());
    if (state.history.length > 60) state.history.shift();
    state.historyIndex = state.history.length - 1;
    updateUndoBtn();
  }
  function updateUndoBtn() {
    if (els.tUndo) els.tUndo.disabled = state.historyIndex <= 0;
  }
  function restoreHistory(i) {
    if (i < 0 || i >= state.history.length) return;
    try {
      const d = JSON.parse(state.history[i]);
      state.pages = d.pages;
      state.pageIndex = Math.min(d.pageIndex, state.pages.length - 1);
      state.selectedId = null;
      state.historyIndex = i;
      bgEl.style.background = currentPage().bg;
      updatePageUI(); updateUndoBtn(); render();
    } catch (e) { updateUndoBtn(); }
  }
  function undo() { restoreHistory(state.historyIndex - 1); }

  // ---------- 绘制 ----------
  function render() {
    const v = state.view;
    ctx.save();
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.clearRect(0, 0, cv.width, cv.height);
    ctx.restore();
    ctx.save();
    ctx.scale(v.s, v.s);
    ctx.translate(v.x / v.s, v.y / v.s);
    const page = currentPage();
    for (const st of page.strokes) drawStroke(st);
    if (state.drawing) drawStroke(state.drawing);
    if (state.lassoPts) drawLasso(state.lassoPts);
    ctx.restore();
  }

  function drawStroke(st) {
    const pts = st.pts;
    if (!pts.length) return;
    ctx.save();
    ctx.strokeStyle = st.color;
    ctx.fillStyle = st.color;
    ctx.lineWidth = st.size;
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    if (pts.length === 1) {
      ctx.beginPath();
      ctx.arc(pts[0].x, pts[0].y, st.size / 2, 0, Math.PI * 2);
      ctx.fill();
    } else {
      ctx.beginPath();
      ctx.moveTo(pts[0].x, pts[0].y);
      for (let i = 1; i < pts.length - 1; i++) {
        const mx = (pts[i].x + pts[i + 1].x) / 2;
        const my = (pts[i].y + pts[i + 1].y) / 2;
        ctx.quadraticCurveTo(pts[i].x, pts[i].y, mx, my);
      }
      const last = pts[pts.length - 1];
      ctx.lineTo(last.x, last.y);
      ctx.stroke();
    }
    ctx.restore();
  }

  function drawLasso(pts) {
    if (pts.length < 2) return;
    ctx.save();
    ctx.strokeStyle = '#2f7cf6';
    ctx.lineWidth = 2 / state.view.s;
    ctx.setLineDash([8 / state.view.s, 6 / state.view.s]);
    ctx.beginPath();
    ctx.moveTo(pts[0].x, pts[0].y);
    for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i].x, pts[i].y);
    ctx.closePath();
    ctx.stroke();
    ctx.restore();
  }

  function pointInPoly(x, y, poly) {
    let inside = false;
    for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
      const xi = poly[i].x, yi = poly[i].y, xj = poly[j].x, yj = poly[j].y;
      if (((yi > y) !== (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi)) inside = !inside;
    }
    return inside;
  }

  // ---------- 擦除 ----------
  function eraseNormal(pos) {
    const page = currentPage();
    const r = state.eraserSize / 2;
    page.strokes = page.strokes.filter(st => {
      for (const p of st.pts) if (Math.hypot(p.x - pos.x, p.y - pos.y) <= r + st.size / 2) return false;
      return true;
    });
  }
  function eraseLasso(poly) {
    if (poly.length < 3) return;
    const page = currentPage();
    page.strokes = page.strokes.filter(st => {
      for (const p of st.pts) if (pointInPoly(p.x, p.y, poly)) return false;
      return true;
    });
  }

  function capture(e) {
    try { if (cv.setPointerCapture) cv.setPointerCapture(e.pointerId); } catch (err) {}
  }

  // ---------- 手背擦除判定（仅笔工具下生效） ----------
  function isPalmPointer(e) {
    if (state.tool !== 'pen') return false;
    if (!state.palmErase || e.pointerType !== 'touch') return false;
    const w = Math.max(e.width || 0, (e.radiusX || 0) * 2);
    const h = Math.max(e.height || 0, (e.radiusY || 0) * 2);
    return Math.max(w, h) >= state.palmThreshold;
  }

  // ---------- 指针事件 ----------
  cv.addEventListener('pointerdown', (e) => {
    if (e.button !== undefined && e.button !== 0) return;
    if (state.pointers.size === 0) closePopups();

    if (e.pointerType === 'touch') {
      state.pointers.set(e.pointerId, { x: e.clientX, y: e.clientY, id: e.pointerId, type: 'touch' });
      if (isPalmPointer(e)) {
        state.pointers.get(e.pointerId).palm = true;
        eraseNormal(toBoard(e));
        render();
        e.preventDefault();
        return;
      }
      // 双指缩放：仅单点模式
      if (state.pointers.size === 2 && !state.multi) {
        const arr = [...state.pointers.values()].filter(p => !p.palm);
        if (arr.length >= 2) {
          const a = arr[0], b = arr[1];
          state.pinch = {
            mid: { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 },
            dist: Math.hypot(a.x - b.x, a.y - b.y),
            view: { ...state.view }
          };
          state.drawing = null; state.lassoPts = null;
          // 撤销刚才第一根手指可能已经开始画的笔迹
          if (state.pendingStroke) { state.pendingStroke = null; }
          capture(e);
          e.preventDefault();
          return;
        }
      }
    }
    if (state.pinch) return;

    const pos = toBoard(e);
    if (state.tool === 'pen') {
      state.drawing = { color: state.color, size: state.size, pts: [pos] };
    } else if (state.tool === 'eraser') {
      if (state.eraseMode === 'lasso') state.lassoPts = [pos];
      else { eraseNormal(pos); render(); }
    } else if (state.tool === 'select') {
      selectAt(pos);
    }
    capture(e);
    render();
    e.preventDefault();
  });

  cv.addEventListener('pointermove', (e) => {
    if (state.pointers.has(e.pointerId)) {
      const p = state.pointers.get(e.pointerId);
      if (p) { p.x = e.clientX; p.y = e.clientY; }
    }
    if (state.pinch) {
      const arr = [...state.pointers.values()].filter(p => !p.palm);
      if (arr.length >= 2) {
        const a = arr[0], b = arr[1];
        const mid = { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 };
        const dist = Math.hypot(a.x - b.x, a.y - b.y);
        const p = state.pinch;
        const k = Math.max(0.2, Math.min(5, dist / (p.dist || 1)));
        state.view.s = p.view.s * k;
        state.view.x = mid.x - (p.mid.x - p.view.x) * k;
        state.view.y = mid.y - (p.mid.y - p.view.y) * k;
        render();
      }
      e.preventDefault();
      return;
    }
    const palm = state.pointers.get(e.pointerId);
    if (palm && palm.palm) { eraseNormal(toBoard(e)); render(); e.preventDefault(); return; }

    const pos = toBoard(e);
    if (state.drawing) {
      const last = state.drawing.pts[state.drawing.pts.length - 1];
      if (!last || Math.hypot(pos.x - last.x, pos.y - last.y) >= 1) {
        state.drawing.pts.push(pos);
        render();
      }
      e.preventDefault();
    } else if (state.lassoPts) {
      const last = state.lassoPts[state.lassoPts.length - 1];
      if (Math.hypot(pos.x - last.x, pos.y - last.y) >= 2) { state.lassoPts.push(pos); render(); }
      e.preventDefault();
    }
  });

  function endPointer(e) {
    state.pointers.delete(e.pointerId);
    if (state.pinch) {
      if ([...state.pointers.values()].filter(p => !p.palm).length < 2) {
        state.pinch = null;
        // 结束缩放后清掉可能残留的笔迹
        state.drawing = null;
        render();
      }
      return;
    }
    if (state.drawing) {
      if (state.drawing.pts.length) { currentPage().strokes.push(state.drawing); pushHistory(); }
      state.drawing = null;
      render();
    } else if (state.lassoPts) {
      const before = currentPage().strokes.length;
      eraseLasso(state.lassoPts);
      state.lassoPts = null;
      if (currentPage().strokes.length !== before) pushHistory();
      render();
    }
  }
  cv.addEventListener('pointerup', endPointer);
  cv.addEventListener('pointercancel', endPointer);
  cv.addEventListener('contextmenu', e => e.preventDefault());

  // ---------- 选择 ----------
  function selectAt(pos) {
    const page = currentPage();
    let hit = null;
    for (let i = page.strokes.length - 1; i >= 0; i--) {
      const st = page.strokes[i];
      for (const p of st.pts) {
        if (Math.hypot(p.x - pos.x, p.y - pos.y) <= st.size + 8) { hit = st; break; }
      }
      if (hit) break;
    }
    state.selectedId = hit || null;
  }

  // ---------- 工具与二级菜单 ----------
  const TOOL_BTNS = [els.tPen, els.tEraser, els.tBg, els.tSelect, els.tClear];
  let activePop = null;

  function closePopups() {
    [els.penPop, els.eraserPop, els.bgPop, els.selectPop, els.clearPop, els.menuPop].forEach(p => { if (p) p.hidden = true; });
    activePop = null;
    TOOL_BTNS.forEach(b => b.classList.remove('active'));
    els.menuBtn.classList.remove('active');
  }
  function openPop(btn, pop) {
    const isSame = !pop.hidden;
    closePopups();
    if (!isSame) {
      pop.hidden = false;
      btn.classList.add('active');
      activePop = pop;
      // 同步设置显示
      if (pop === els.eraserPop) applyEraserUI();
      if (pop === els.bgPop) buildBgPop();
    }
  }
  function setTool(tool) {
    state.tool = tool;
    render();
  }

  els.tUndo.addEventListener('click', () => undo());
  els.tPen.addEventListener('click', () => { setTool('pen'); openPop(els.tPen, els.penPop); });
  els.tEraser.addEventListener('click', () => { setTool('eraser'); openPop(els.tEraser, els.eraserPop); });
  els.tBg.addEventListener('click', () => openPop(els.tBg, els.bgPop));
  els.tSelect.addEventListener('click', () => { setTool('select'); openPop(els.tSelect, els.selectPop); });
  els.tClear.addEventListener('click', () => openPop(els.tClear, els.clearPop));
  els.tMode.addEventListener('click', () => {
    state.multi = !state.multi;
    applyModeUI();
    saveSettings();
  });
  function applyModeUI() {
    els.tMode.classList.toggle('active', state.multi);
    els.tMode.querySelector('span').textContent = state.multi ? '多点' : '单点';
    if (els.setMode) {
      els.setMode.classList.toggle('on', state.multi);
      els.setMode.textContent = state.multi ? '多点' : '单点';
    }
  }

  // ---------- 笔面板 ----------
  function buildPenPop() {
    els.penSizes.innerHTML = '';
    SIZES.forEach(sz => {
      const b = document.createElement('button');
      b.dataset.size = sz;
      b.className = sz === state.size ? 'active' : '';
      b.innerHTML = `<span style="width:${Math.max(8, sz * 2.2)}px;height:${Math.max(8, sz * 2.2)}px"></span>`;
      b.addEventListener('click', () => { state.size = sz; buildPenPop(); saveSettings(); });
      els.penSizes.appendChild(b);
    });
    els.penPalette.innerHTML = '';
    PALETTE.forEach(c => {
      const b = document.createElement('button');
      b.style.background = c;
      b.className = c === state.color ? 'active' : '';
      b.addEventListener('click', () => { state.color = c; buildPenPop(); saveSettings(); });
      els.penPalette.appendChild(b);
    });
    els.penCustom.value = state.color;
  }
  els.penCustom.addEventListener('input', () => { state.color = els.penCustom.value; buildPenPop(); saveSettings(); });

  // ---------- 橡皮面板（唯一橡皮设置位置） ----------
  function applyEraserUI() {
    els.eraserPop.querySelectorAll('[data-erasemode]').forEach(b => {
      b.classList.toggle('on', b.dataset.erasemode === state.eraseMode);
    });
    els.eraserSize.value = state.eraserSize;
    els.palmToggle.classList.toggle('on', state.palmErase);
    els.palmToggle.textContent = state.palmErase ? '开' : '关';
  }
  els.eraserPop.querySelectorAll('[data-erasemode]').forEach(b => {
    b.addEventListener('click', () => { state.eraseMode = b.dataset.erasemode; applyEraserUI(); saveSettings(); });
  });
  els.eraserSize.addEventListener('input', () => { state.eraserSize = Number(els.eraserSize.value); saveSettings(); });
  els.palmToggle.addEventListener('click', () => { state.palmErase = !state.palmErase; applyEraserUI(); saveSettings(); });

  // ---------- 背景 ----------
  function buildBgPop() {
    els.bgPalette.innerHTML = '';
    BG_PRESETS.forEach(c => {
      const b = document.createElement('button');
      b.style.background = c;
      b.className = c === state.bgColor ? 'active' : '';
      b.addEventListener('click', () => { setBg(c); buildBgPop(); });
      els.bgPalette.appendChild(b);
    });
    els.bgCustom.value = state.bgColor;
  }
  function setBg(c) {
    state.bgColor = c;
    currentPage().bg = c;
    bgEl.style.background = c;
    saveSettings();
  }
  els.bgCustom.addEventListener('input', () => { setBg(els.bgCustom.value); buildBgPop(); });

  // ---------- 选择面板 ----------
  els.selDelete.addEventListener('click', () => {
    if (!state.selectedId) return;
    const page = currentPage();
    page.strokes = page.strokes.filter(st => st !== state.selectedId);
    state.selectedId = null;
    pushHistory();
    closePopups(); render();
  });
  els.selClear.addEventListener('click', () => { state.selectedId = null; closePopups(); render(); });

  // ---------- 清屏滑动条 ----------
  (function bindClearSlide() {
    const slide = els.clearSlide, thumb = els.clearThumb;
    let dragging = false, startX = 0;
    function maxX() { return slide.clientWidth - thumb.offsetWidth - 6; }
    function setThumb(x) { thumb.style.left = Math.max(3, Math.min(3 + maxX(), x)) + 'px'; }
    function doClear() {
      currentPage().strokes = [];
      state.selectedId = null;
      pushHistory();
      slide.classList.add('done');
      closePopups();
      setTimeout(() => { slide.classList.remove('done'); setThumb(3); }, 200);
      render();
    }
    function down(e) {
      dragging = true;
      startX = (e.touches ? e.touches[0].clientX : e.clientX) - (thumb.offsetLeft - 3);
      slide.classList.add('sliding');
      slide.setPointerCapture && slide.setPointerCapture(e.pointerId);
      e.preventDefault();
    }
    function move(e) {
      if (!dragging) return;
      const x = (e.touches ? e.touches[0].clientX : e.clientX) - startX;
      setThumb(x);
      if (x >= maxX()) { dragging = false; slide.classList.remove('sliding'); doClear(); }
      e.preventDefault();
    }
    function up() { if (!dragging) return; dragging = false; slide.classList.remove('sliding'); setThumb(3); }
    slide.addEventListener('pointerdown', down);
    slide.addEventListener('pointermove', move);
    slide.addEventListener('pointerup', up);
    slide.addEventListener('pointercancel', up);
  })();

  // ---------- 菜单 ----------
  function openMenu() {
    els.menuPop.hidden = false;
    els.menuList.hidden = false;
    els.menuSettings.hidden = true;
  }
  els.menuBtn.addEventListener('click', (e) => {
    e.stopPropagation();
    const isSame = !els.menuPop.hidden;
    closePopups();
    if (!isSame) { els.menuBtn.classList.add('active'); openMenu(); }
  });
  els.menuClose.addEventListener('click', () => { els.menuPop.hidden = true; els.menuBtn.classList.remove('active'); });
  els.menuPop.addEventListener('click', (e) => {
    const b = e.target.closest('button');
    if (!b) return;
    const act = b.dataset.act;
    if (act === 'settings') {
      els.menuList.hidden = true;
      els.menuSettings.hidden = false;
      els.setMode.textContent = state.multi ? '多点' : '单点';
      els.setMode.classList.toggle('on', state.multi);
      els.setPalm.classList.toggle('on', state.palmErase);
      els.setPalm.textContent = state.palmErase ? '开' : '关';
      return;
    }
    if (act === 'about') { els.menuPop.hidden = true; openAbout(); }
    if (act === 'clear-all') {
      els.menuPop.hidden = true;
      state.pages = [{ bg: state.bgColor, strokes: [] }];
      state.pageIndex = 0;
      pushHistory();
      updatePageUI(); render();
    }
  });
  // 设置页只保留「全局/状态」项，工具专属设置都在对应工具面板里（避免冲突）
  els.setMode.addEventListener('click', () => { state.multi = !state.multi; applyModeUI(); saveSettings(); });
  els.setPalm.addEventListener('click', () => { state.palmErase = !state.palmErase; els.setPalm.classList.toggle('on', state.palmErase); els.setPalm.textContent = state.palmErase ? '开' : '关'; applyEraserUI(); saveSettings(); });
  els.setCalibrate.addEventListener('click', () => { els.menuPop.hidden = true; openCalibrate(); });
  els.setBack.addEventListener('click', () => { els.menuList.hidden = false; els.menuSettings.hidden = true; });

  // ---------- 关于 ----------
  function openAbout() {
    let m = document.getElementById('aboutMask');
    if (m) { m.remove(); return; }
    m = document.createElement('div');
    m.id = 'aboutMask';
    m.className = 'about-mask';
    m.innerHTML = `
      <div class="about-card">
        <div class="about-logo"><img src="icon.png" alt="Linboard" width="64" height="64"></div>
        <div class="about-name">Linboard</div>
        <div class="about-ver">版本 1.0.0</div>
        <div class="about-desc">简洁的白板工具：笔、橡皮、背景、选择、单点/多点书写、手背擦除与多页。</div>
        <div class="about-foot">Electron · Windows x64</div>
        <button class="about-close" id="aboutClose">关闭</button>
      </div>`;
    document.body.appendChild(m);
    const close = () => m.remove();
    m.querySelector('#aboutClose').addEventListener('click', close);
    m.addEventListener('click', (e) => { if (e.target === m) close(); });
  }

  // ---------- 关闭 ----------
  els.closeBtn.addEventListener('click', () => {
    if (window.lin && window.lin.close) window.lin.close();
  });

  // ---------- 翻页 ----------
  function updatePageUI() {
    const n = state.pages.length;
    els.pageNo.textContent = `${state.pageIndex + 1} / ${n}`;
    els.prevPage.disabled = state.pageIndex <= 0;
    els.nextPage.disabled = state.pageIndex >= n - 1;
  }
  function goPage(i) {
    if (i < 0 || i >= state.pages.length) return;
    state.pageIndex = i;
    state.selectedId = null;
    bgEl.style.background = currentPage().bg;
    updatePageUI(); render();
  }
  els.prevPage.addEventListener('click', () => goPage(state.pageIndex - 1));
  els.nextPage.addEventListener('click', () => goPage(state.pageIndex + 1));
  els.addPage.addEventListener('click', () => {
    state.pages.push({ bg: state.bgColor, strokes: [] });
    pushHistory();
    goPage(state.pages.length - 1);
  });

  // ---------- 手背校准 ----------
  function openCalibrate() {
    els.calib.hidden = false;
    els.calibPad.classList.remove('got');
    els.calibVal.textContent = '—';
    els.calibSave.disabled = true;
    state.calibValue = null;
  }
  els.palmCalibrate.addEventListener('click', openCalibrate);
  els.calibPad.addEventListener('pointerdown', (e) => {
    e.preventDefault();
    const w = Math.max(e.width || 0, (e.radiusX || 0) * 2);
    const h = Math.max(e.height || 0, (e.radiusY || 0) * 2);
    const area = Math.max(w, h);
    state.calibValue = Math.round(area);
    els.calibVal.textContent = `接触面积 ≈ ${state.calibValue}（pointerType: ${e.pointerType}）`;
    els.calibSave.disabled = !(area > 0);
    els.calibPad.classList.toggle('got', area > 0);
  });
  els.calibSave.addEventListener('click', () => {
    if (state.calibValue != null) {
      state.palmThreshold = Math.max(4, Math.round(state.calibValue * 0.8));
      saveSettings();
    }
    els.calib.hidden = true;
  });
  els.calibClose.addEventListener('click', () => { els.calib.hidden = true; });

  // ---------- 全局事件 ----------
  document.addEventListener('click', (e) => {
    if (e.target === cv || e.target.closest('.dock-left') || e.target.closest('.dock-center')) return;
    closePopups();
  });
  window.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') closePopups();
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'z') { e.preventDefault(); undo(); }
  });
  window.addEventListener('resize', () => resize());

  // ---------- 启动提示 ----------
  els.splashOk.addEventListener('click', () => { els.splash.classList.add('hide'); setTimeout(() => els.splash.remove(), 250); });

  // ---------- 初始化 ----------
  loadSettings();
  buildPenPop();
  buildBgPop();
  applyEraserUI();
  applyModeUI();
  currentPage().bg = state.bgColor;
  bgEl.style.background = state.bgColor;
  updatePageUI();
  resize();
  render();

  window.__lin = { state, render };
})();
