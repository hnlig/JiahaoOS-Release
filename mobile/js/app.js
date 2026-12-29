/* Jiahao OS Mobile - 应用逻辑（原生 JS，无依赖） */
(function (JO) {
  'use strict';
  const $ = (s, r) => (r || document).querySelector(s);
  const $$ = (s, r) => Array.from((r || document).querySelectorAll(s));
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));
  const fmtNum = (n) => Math.round(n).toLocaleString('en-US');
  function fmtBytes(n) {
    if (!isFinite(n) || n <= 0) return '0 B';
    const u = ['B', 'KB', 'MB', 'GB', 'TB'];
    let i = 0; while (n >= 1024 && i < u.length - 1) { n /= 1024; i++; }
    return (n >= 100 ? n.toFixed(0) : n >= 10 ? n.toFixed(1) : n.toFixed(2)) + ' ' + u[i];
  }
  const fmtRate = (n) => fmtBytes(n) + '/s';
  const pad2 = (n) => String(n).padStart(2, '0');
  const fmtTime = (sec) => { sec = Math.max(0, Math.floor(sec || 0)); return pad2(Math.floor(sec / 60)) + ':' + pad2(sec % 60); };

  const store = {
    get(k, d) { try { const v = localStorage.getItem('jo_' + k); return v == null ? d : JSON.parse(v); } catch (e) { return d; } },
    set(k, v) { try { localStorage.setItem('jo_' + k, JSON.stringify(v)); } catch (e) { /* ignore */ } },
    delAll() { try { Object.keys(localStorage).filter((k) => k.indexOf('jo_') === 0).forEach((k) => localStorage.removeItem(k)); } catch (e) { /* ignore */ } }
  };

  const state = {
    flex: store.get('flex', true),
    density: store.get('density', 3),
    loggedIn: !!store.get('loggedIn', false),
    account: store.get('account', ''),
    track: store.get('track', 0),
    volume: store.get('volume', 0.55),
    muted: store.get('muted', false),
    loop: store.get('loop', true),
    eqLow: store.get('eqLow', 0.65), eqMid: store.get('eqMid', 0.65), eqHi: store.get('eqHi', 0.65),
    autoStocks: store.get('autoStocks', true),
    scanHistory: store.get('scanHistory', []),
    syncInfo: store.get('syncInfo', null),
    currentTab: 'scan',
    monitorSeg: 'hw',
  };

  const ISLAND_COLORS = null; // noop
  const TITLES = {
    scan: 'STORAGE ANALYZER', stocks: 'MARKET TERMINAL', monitor: 'SYSTEM MONITOR',
    tools: 'QUICK TOOLS', music: 'BGM MIXER', settings: 'SETTINGS'
  };

  /* =========================================================
     基础 UI：Toast / 振动 / 灵动岛
     ========================================================= */
  let toastTimer = 0;
  function toast(msg, ms) {
    const el = $('#toast'); el.textContent = msg; el.classList.remove('hidden');
    clearTimeout(toastTimer); toastTimer = setTimeout(() => el.classList.add('hidden'), ms || 2200);
  }
  function buzz(pattern) { try { if (navigator.vibrate) navigator.vibrate(pattern || 12); } catch (e) { /* ignore */ } }

  let islandTimer = 0;
  function showIsland(text) {
    const el = $('#island'); $('#islandText').textContent = text;
    el.classList.remove('show'); void el.offsetWidth; el.classList.add('show');
    clearTimeout(islandTimer); islandTimer = setTimeout(() => el.classList.remove('show'), 3600);
  }

  /* =========================================================
     背景特效 + 音频（音乐在掌纹解锁首次触摸时启动）
     ========================================================= */
  let bgFx = null;
  const audio = new Audio();
  audio.preload = 'metadata';
  const TRACKS = [
    { id: 'bgm', title: '嘉豪の小曲完整版', sub: 'JIAHAO OS · BGM', src: 'assets/bgm.mp3' },
    { id: 'faded', title: 'Faded - Alan Walker', sub: 'ALAN WALKER · FADED', src: 'assets/faded.mp3' }
  ];
  let audioCtx = null, eqNodes = null;
  const mstate = { started: false, playing: false, seeking: false };

  function ensureAudioGraph() {
    if (audioCtx || !(window.AudioContext || window.webkitAudioContext)) return;
    try {
      audioCtx = new (window.AudioContext || window.webkitAudioContext)();
      const src = audioCtx.createMediaElementSource(audio);
      const low = audioCtx.createBiquadFilter(); low.type = 'lowshelf'; low.frequency.value = 220;
      const mid = audioCtx.createBiquadFilter(); mid.type = 'peaking'; mid.frequency.value = 1100; mid.Q.value = 0.8;
      const hi = audioCtx.createBiquadFilter(); hi.type = 'highshelf'; hi.frequency.value = 4200;
      src.connect(low); low.connect(mid); mid.connect(hi); hi.connect(audioCtx.destination);
      eqNodes = { low, mid, hi };
      applyEq();
      if (audioCtx.state === 'suspended') audioCtx.resume().catch(() => {});
    } catch (e) { audioCtx = null; eqNodes = null; }
  }
  function applyEq() {
    if (!eqNodes) return;
    eqNodes.low.gain.value = (state.eqLow - 0.5) * 20;
    eqNodes.mid.gain.value = (state.eqMid - 0.5) * 20;
    eqNodes.hi.gain.value = (state.eqHi - 0.5) * 20;
  }
  function applyVolume() {
    const v = state.muted ? 0 : clamp(state.volume, 0, 1);
    audio.volume = v;
    audio.muted = !!state.muted;
  }
  function loadTrack(idx, play) {
    idx = clamp(idx | 0, 0, TRACKS.length - 1);
    state.track = idx;
    const tr = TRACKS[idx];
    if (!audio.src || !audio.src.endsWith(tr.src)) {
      audio.src = tr.src; audio.load();
    }
    audio.loop = !!state.loop;
    applyVolume();
    store.set('track', idx);
    if (play) {
      ensureAudioGraph();
      if (audioCtx && audioCtx.state === 'suspended') audioCtx.resume().catch(() => {});
      const p = audio.play();
      if (p && p.catch) p.catch(() => { mstate.playing = false; updateMusicUI(); });
    }
    updateMusicUI();
  }
  /** 首次用户手势（掌纹解锁按下）时启动默认背景音乐，贯穿开机/Logo/主界面 */
  function startMusicOnGesture() {
    if (mstate.started) return;
    mstate.started = true;
    // 用户此前若手动暂停过，不自动播放
    if (store.get('userPaused', false)) { updateMusicUI(); return; }
    loadTrack(state.track, true);
  }
  function toggleMusicPlay() {
    if (!mstate.started) { mstate.started = true; }
    if (audio.paused) {
      store.set('userPaused', false);
      loadTrack(state.track, true);
    } else {
      audio.pause();
      store.set('userPaused', true);
    }
  }
  function switchTrack(idx) {
    state.track = idx;
    const shouldPlay = mstate.started && !audio.paused ? true : !store.get('userPaused', false);
    mstate.started = true;
    audio.src = TRACKS[idx].src;
    audio.load();
    audio.loop = !!state.loop;
    applyVolume();
    store.set('track', idx);
    if (shouldPlay) {
      ensureAudioGraph();
      if (audioCtx && audioCtx.state === 'suspended') audioCtx.resume().catch(() => {});
      audio.play().catch(() => { mstate.playing = false; updateMusicUI(); });
    } else updateMusicUI();
    updateMusicUI();
  }

  function updateMusicUI() {
    const tr = TRACKS[state.track];
    const playing = !audio.paused && !audio.ended;
    mstate.playing = playing;
    const titleEls = [$('#musicTitle'), $('#miniTitle')];
    titleEls.forEach((e) => { if (e) e.textContent = tr.title; });
    const sub = $('#miniSub'); if (sub) sub.textContent = tr.sub;
    const stateEl = $('#musicState'); if (stateEl) stateEl.textContent = playing ? 'PLAYING · 播放中' : (audio.currentTime > 0 ? 'PAUSED · 已暂停' : '待播放');
    const btn = $('#btnMusicPlay'); if (btn) btn.textContent = playing ? '❚❚' : '▶';
    const miniPlay = $('#miniPlay'); if (miniPlay) miniPlay.textContent = playing ? '❚❚' : '▶';
    const dur = isFinite(audio.duration) ? audio.duration : 0;
    const cur = isFinite(audio.currentTime) ? audio.currentTime : 0;
    const timeEl = $('#musicTime'); if (timeEl) timeEl.textContent = fmtTime(cur) + ' / ' + fmtTime(dur);
    if (!mstate.seeking) {
      const seek = $('#musicSeek'); if (seek && dur > 0) seek.value = String((cur / dur) * 100);
    }
    $$('.track-chips .chip').forEach((c) => c.classList.toggle('active', Number(c.dataset.track) === state.track));
    const loopBtn = $('#btnMusicLoop'); if (loopBtn) loopBtn.textContent = '单曲循环：' + (state.loop ? '开' : '关');
    const loopLbl = $('#musicLoopLabel'); if (loopLbl) loopLbl.textContent = state.loop ? '单曲循环' : '顺序播放';
    const muteBtn = $('#btnMusicMute'); if (muteBtn) muteBtn.textContent = state.muted ? '取消静音' : '静音';
    const mp = $('#miniPlayer');
    const showMini = mstate.started && introDone && state.currentTab !== 'music';
    if (mp) mp.classList.toggle('hidden', !showMini);
    const appEl = $('#app'); if (appEl) appEl.classList.toggle('has-mini', showMini);
    updateVizLoop();
  }

  /* 频谱动画（仅在音乐页可见且播放中时运行动画） */
  let vizRaf = 0, vizLast = 0, vizT = 0;
  function updateVizLoop() {
    const should = introDone && state.currentTab === 'music' && !document.hidden && !$('#shell').classList.contains('hidden');
    if (should && !vizRaf) { vizLast = 0; vizRaf = requestAnimationFrame(vizFrame); }
    if (!should && vizRaf) { cancelAnimationFrame(vizRaf); vizRaf = 0; }
  }
  function vizFrame(now) {
    if (!vizRaf) return;
    if (!(introDone && state.currentTab === 'music') || document.hidden) { vizRaf = 0; return; }
    if (now - vizLast >= 38) {
      vizT += (now - (vizLast || now)) / 1000; vizLast = now;
      JO.drawSpectrum($('#musicViz'), {
        time: vizT, playing: !audio.paused, level: state.muted ? 0.15 : state.volume,
        bass: state.eqLow, mid: state.eqMid, treble: state.eqHi
      });
    }
    vizRaf = requestAnimationFrame(vizFrame);
  }

  function initAudio() {
    applyVolume();
    audio.addEventListener('timeupdate', () => { if (!mstate.seeking) updateMusicUI(); });
    audio.addEventListener('play', updateMusicUI);
    audio.addEventListener('pause', () => { store.set('userPaused', true); updateMusicUI(); });
    audio.addEventListener('ended', () => { if (!state.loop) { audio.currentTime = 0; updateMusicUI(); } });
    audio.addEventListener('loadedmetadata', updateMusicUI);
    audio.addEventListener('error', () => toast('音频加载失败', 1800));

    $('#btnMusicPlay').addEventListener('click', toggleMusicPlay);
    $('#miniPlay').addEventListener('click', (e) => { e.stopPropagation(); toggleMusicPlay(); });
    $('#miniOpen').addEventListener('click', () => navigate('music'));
    $('#miniPlayer').addEventListener('click', () => navigate('music'));
    $$('.track-chips .chip').forEach((c) => c.addEventListener('click', () => switchTrack(Number(c.dataset.track))));
    $('#btnPrevTrack').addEventListener('click', () => { audio.currentTime = 0; if (audio.paused) toggleMusicPlay(); });
    const seek = $('#musicSeek');
    seek.addEventListener('input', () => {
      mstate.seeking = true;
      const dur = isFinite(audio.duration) ? audio.duration : 0;
      const cur = dur * Number(seek.value) / 100;
      $('#musicTime').textContent = fmtTime(cur) + ' / ' + fmtTime(dur);
    });
    seek.addEventListener('change', () => {
      const dur = isFinite(audio.duration) ? audio.duration : 0;
      if (dur > 0) audio.currentTime = dur * Number(seek.value) / 100;
      mstate.seeking = false; updateMusicUI();
    });
    const vol = $('#volSlider'); vol.value = String(state.volume);
    $('#volVal').textContent = String(Math.round(state.volume * 100));
    vol.addEventListener('input', () => {
      state.volume = Number(vol.value); $('#volVal').textContent = String(Math.round(state.volume * 100));
      applyVolume(); store.set('volume', state.volume);
    });
    [['eqLow', '#eqLow', '#eqLowVal'], ['eqMid', '#eqMid', '#eqMidVal'], ['eqHi', '#eqHi', '#eqHiVal']].forEach(([k, s, v]) => {
      const el = $(s); el.value = String(state[k]); $(v).textContent = String(Math.round(state[k] * 100));
      el.addEventListener('input', () => { state[k] = Number(el.value); $(v).textContent = String(Math.round(state[k] * 100)); applyEq(); store.set(k, state[k]); });
    });
    $('#btnMusicMute').addEventListener('click', () => { state.muted = !state.muted; applyVolume(); store.set('muted', state.muted); updateMusicUI(); });
    $('#btnMusicLoop').addEventListener('click', () => { state.loop = !state.loop; audio.loop = state.loop; store.set('loop', state.loop); updateMusicUI(); });
    $('#btnMvp').addEventListener('click', openMvp);
    updateMusicUI();
  }

  /* =========================================================
     MVP 全屏视频
     ========================================================= */
  let mvpWasPlaying = false, mvpTick = 0;
  function openMvp() {
    const modal = $('#mvpModal'), v = $('#mvpVideo');
    mvpWasPlaying = !audio.paused;
    if (mvpWasPlaying) audio.pause();
    modal.classList.remove('hidden');
    $('#mvpMsg').classList.add('hidden');
    $('#mvpPlay').textContent = '暂停';
    v.currentTime = 0; v.muted = false; v.volume = 1;
    try { v.load(); } catch (e) { /* ignore */ }
    const p = v.play();
    if (p && p.catch) p.catch(() => { $('#mvpMsg').textContent = '点击「暂停/播放」按钮开始播放'; $('#mvpMsg').classList.remove('hidden'); });
    clearInterval(mvpTick); mvpTick = setInterval(updateMvpUI, 180);
    updateMvpUI();
  }
  function updateMvpUI() {
    const v = $('#mvpVideo');
    if ($('#mvpModal').classList.contains('hidden')) return;
    const dur = isFinite(v.duration) ? v.duration : 0;
    const cur = isFinite(v.currentTime) ? v.currentTime : 0;
    $('#mvpSeek').value = dur > 0 ? String(cur / dur * 100) : '0';
    $('#mvpTime').textContent = fmtTime(cur) + ' / ' + fmtTime(dur);
    $('#mvpPlay').textContent = (v.paused || v.ended) ? (v.ended ? '重播' : '播放') : '暂停';
  }
  function closeMvp() {
    const modal = $('#mvpModal'), v = $('#mvpVideo');
    try { v.pause(); } catch (e) { /* ignore */ }
    clearInterval(mvpTick); mvpTick = 0;
    modal.classList.add('hidden');
    if (mvpWasPlaying) { loadTrack(state.track, true); mvpWasPlaying = false; }
  }
  function initMvp() {
    const v = $('#mvpVideo');
    $('#mvpClose').addEventListener('click', closeMvp);
    $('#mvpPlay').addEventListener('click', () => {
      if (v.ended) { v.currentTime = 0; v.play().catch(() => {}); return; }
      if (v.paused) { v.play().catch(() => {}); } else v.pause();
    });
    $('#mvpReplay').addEventListener('click', () => { v.currentTime = 0; v.play().catch(() => {}); });
    $('#mvpBack5').addEventListener('click', () => { v.currentTime = Math.max(0, v.currentTime - 5); });
    $('#mvpFwd5').addEventListener('click', () => { v.currentTime = Math.min(isFinite(v.duration) ? v.duration : v.currentTime + 5, v.currentTime + 5); });
    $('#mvpSeek').addEventListener('input', () => {
      const dur = isFinite(v.duration) ? v.duration : 0;
      if (dur > 0) { v.currentTime = dur * Number($('#mvpSeek').value) / 100; updateMvpUI(); }
    });
    v.addEventListener('ended', () => { $('#mvpPlay').textContent = '重播'; updateMvpUI(); });
    v.addEventListener('error', () => { $('#mvpMsg').textContent = '无法播放《梦的翅膀》：资源缺失或格式不支持'; $('#mvpMsg').classList.remove('hidden'); });
    $('#mvpModal').addEventListener('click', (e) => { if (e.target === $('#mvpModal')) closeMvp(); });
  }

  /* =========================================================
     开场：掌纹解锁 → 开机视频 → Logo 视频 → 主界面
     ========================================================= */
  let introDone = false;
  let palmState = 'idle'; // idle | scanning | verified | boot | logo
  let palmScene = null;

  function setPalmStatus(text, ok) {
    const el = $('#palmStatus'); el.textContent = text; el.classList.toggle('ok', !!ok);
  }
  function initIntro() {
    const params = new URLSearchParams(location.search);
    const skip = params.has('skipintro') || location.hash === '#main';
    palmScene = new JO.PalmScene($('#palmCanvas'), {
      onPhase(ph) {
        if (ph === 'scanning') setPalmStatus('SCANNING PALM RIDGE PATTERN ...', false);
        else if (ph === 'cross') setPalmStatus('CROSS-CHECKING ENCRYPTED RIDGE MAP ...', false);
        else if (ph === 'verify') setPalmStatus('VERIFYING IDENTITY ...', false);
        else if (ph === 'verified') {
          palmState = 'verified';
          setPalmStatus('IDENTITY VERIFIED · MATCH 99.97% · ACCESS GRANTED', true);
          buzz([30, 40, 50]);
          setTimeout(() => gotoBoot(), 560);
        }
      }
    });
    if (skip) { skipIntroToMain(); return; }
    $('#stagePalm').classList.remove('hidden');
    palmScene.start();
    setPalmStatus('等待掌纹验证 · AWAITING PALM VERIFY', false);

    const onPalmPointer = (e) => {
      if (palmState !== 'idle') return;
      e.preventDefault();
      startMusicOnGesture(); // 音频在掌纹解锁（首次触摸）时开始播放
      palmState = 'scanning';
      buzz(15);
      palmScene.beginScan();
    };
    $('#stagePalm').addEventListener('pointerdown', onPalmPointer);
    $('#stagePalm').addEventListener('touchstart', (e) => { if (e.cancelable) e.preventDefault(); }, { passive: false });
    // 桌面/调试：其他手势也尝试启动首次音乐
    document.addEventListener('pointerdown', function once() {
      document.removeEventListener('pointerdown', once);
      if (!mstate.started) startMusicOnGesture();
    }, { once: true });
    // 预加载视频
    [$('#bootVideo'), $('#logoVideo')].forEach((v) => { try { v.load(); } catch (e) { /* ignore */ } });
  }

  function skipIntroToMain() {
    palmState = 'done';
    ['stagePalm', 'stageBoot', 'stageLogo'].forEach((id) => $('#' + id).classList.add('hidden'));
    if (palmScene) palmScene.stop();
    revealShell(true);
  }

  function playStageVideo(video, fallbackEl, expectedMs, onDone) {
    let done = false;
    const finish = () => {
      if (done) return; done = true; clearTimeout(watchdog);
      video.onended = null; video.onerror = null;
      onDone();
    };
    video.classList.remove('hidden'); video.currentTime = 0;
    try { video.load(); } catch (e) { /* ignore */ }
    const p = video.play();
    if (p && p.catch) p.catch(() => { fallbackEl.classList.add('show'); });
    video.onended = finish;
    video.onerror = () => { fallbackEl.classList.add('show'); setTimeout(finish, Math.min(expectedMs, 2400)); };
    // 硬兜底：即使视频无法播放也不会卡死
    const watchdog = setTimeout(() => { fallbackEl.classList.add('show'); setTimeout(finish, 1600); }, expectedMs + 2600);
    setTimeout(() => { if (!done && video.paused && video.readyState < 2) fallbackEl.classList.add('show'); }, 700);
  }

  function gotoBoot() {
    if (palmState === 'boot') return;
    palmState = 'boot';
    palmScene.stop();
    const palm = $('#stagePalm'), boot = $('#stageBoot'), logo = $('#stageLogo');
    boot.classList.remove('hidden'); boot.style.opacity = '0';
    requestAnimationFrame(() => { boot.style.opacity = '1'; });
    setTimeout(() => palm.classList.add('hidden'), 520);
    playStageVideo($('#bootVideo'), $('#bootFallback'), 2467, () => gotoLogo());
  }

  function gotoLogo() {
    if (palmState === 'logo') return;
    palmState = 'logo';
    const boot = $('#stageBoot'), logo = $('#stageLogo');
    logo.classList.remove('hidden'); logo.style.opacity = '0';
    requestAnimationFrame(() => { logo.style.opacity = '1'; });
    setTimeout(() => boot.classList.add('hidden'), 520);
    playStageVideo($('#logoVideo'), $('#logoFallback'), 5100, () => finishIntro());
  }

  function finishIntro() {
    const logo = $('#stageLogo');
    logo.style.opacity = '0';
    setTimeout(() => {
      logo.classList.add('hidden');
      revealShell(false);
    }, 420);
  }

  function revealShell(direct) {
    if (introDone) return;
    introDone = true;
    $('#shell').classList.remove('hidden');
    const app = $('#app');
    if (!direct) { app.style.opacity = '0'; app.style.transition = 'opacity .35s ease'; requestAnimationFrame(() => { app.style.opacity = '1'; }); }
    else app.style.opacity = '1';
    initShell();
    updateMusicUI();
  }

  function replayIntro() {
    // 停止音频不重置音乐进度：只重播动画
    const shell = $('#shell'); shell.classList.add('hidden');
    introDone = false;
    ['stageBoot', 'stageLogo'].forEach((id) => { const el = $('#' + id); el.classList.add('hidden'); el.style.opacity = '0'; });
    [$('#bootVideo'), $('#logoVideo')].forEach((v) => { try { v.pause(); } catch (e) { /* ignore */ } });
    $('#bootFallback').classList.remove('show'); $('#logoFallback').classList.remove('show');
    palmState = 'idle';
    $('#stagePalm').classList.remove('hidden');
    setPalmStatus('等待掌纹验证 · AWAITING PALM VERIFY', false);
    if (!palmScene) palmScene = new JO.PalmScene($('#palmCanvas'), { onPhase() {} });
    palmScene.reset(); palmScene.start();
  }

  /* =========================================================
     主壳导航
     ========================================================= */
  let shellInited = false;
  function initShell() {
    if (shellInited) return;
    shellInited = true;
    navigate('scan', true);
  }
  let loginDismissed = false;
  function navigate(tab, force) {
    if (!force && state.currentTab === tab) return;
    const prev = state.currentTab;
    state.currentTab = tab;
    $$('.page').forEach((p) => p.classList.toggle('active', p.id === 'page-' + tab));
    $$('.nav-btn').forEach((b) => b.classList.toggle('active', b.dataset.tab === tab));
    $('#pageSub').textContent = TITLES[tab] || '';
    $('#content').scrollTop = 0;
    if (tab === 'stocks') {
      loginDismissed = false;
      initStocks();
      renderWatchlist();
      drawAllStockCharts();
      if (!state.loggedIn) openLogin();
      updateStockTickerLoop();
    } else if (tab === 'music') {
      updateVizLoop(); updateMusicUI();
    } else if (tab === 'monitor') {
      initMonitor();
      updateMonitorVisibility();
    } else if (tab === 'scan') {
      startScanPerfLoop();
    } else if (tab === 'tools') {
      renderTools();
    }
    if (prev === 'monitor' && tab !== 'monitor') monitorActive = false;
    if (prev === 'stocks' && tab !== 'stocks') { if (stockTimer) { clearInterval(stockTimer); stockTimer = 0; } }
    updateMusicUI();
  }
  function initNav() {
    $$('.nav-btn').forEach((b) => b.addEventListener('click', () => { navigate(b.dataset.tab); }));
    $('#btnSettings').addEventListener('click', () => navigate('settings'));
    $('#btnFlex').addEventListener('click', () => applyFlex(!state.flex, true));
  }

  /* =========================================================
     设置 / 装逼模式 / 密度 / 导出导入 / 同步
     ========================================================= */
  function applyFlex(on, notify) {
    state.flex = !!on;
    document.body.classList.toggle('flex-mode', state.flex);
    const btn = $('#btnFlex');
    btn.classList.toggle('accent', state.flex);
    btn.textContent = state.flex ? '✦ 装逼' : '装逼';
    const cb = $('#setFlex'); if (cb) cb.checked = state.flex;
    store.set('flex', state.flex);
    if (bgFx) bgFx.set({ flex: state.flex });
    if (notify) { toast(state.flex ? '装逼模式：开 · 霓虹粉主题 + 增强粒子' : '装逼模式：关 · 标准青霓主题'); buzz(10); }
    updateMusicUI();
  }
  function setDensity(d) {
    state.density = clamp(d | 0, 0, 3);
    store.set('density', state.density);
    $$('#setDensity button').forEach((b) => b.classList.toggle('active', Number(b.dataset.d) === state.density));
    if (bgFx) bgFx.set({ density: state.density, flex: state.flex });
  }
  function collectBackup() {
    return {
      app: 'Jiahao OS Mobile', version: '2.2', exportedAt: new Date().toISOString(),
      settings: { flex: state.flex, density: state.density, track: state.track, volume: state.volume, muted: state.muted, eqLow: state.eqLow, eqMid: state.eqMid, eqHi: state.eqHi, loop: state.loop, autoStocks: state.autoStocks },
      account: { loggedIn: state.loggedIn, account: state.account },
      scanHistory: state.scanHistory, syncInfo: state.syncInfo
    };
  }
  function downloadText(name, text) {
    const blob = new Blob([text], { type: 'application/json' });
    const a = document.createElement('a'); a.href = URL.createObjectURL(blob); a.download = name;
    document.body.appendChild(a); a.click(); setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 500);
  }
  function applyImport(obj) {
    if (!obj || typeof obj !== 'object') throw new Error('bad');
    const st = obj.settings || {};
    if (st.flex != null) applyFlex(!!st.flex, false);
    if (st.density != null) setDensity(st.density);
    ['track', 'volume', 'muted', 'eqLow', 'eqMid', 'eqHi', 'loop', 'autoStocks'].forEach((k) => { if (st[k] != null) { state[k] = st[k]; store.set(k, st[k]); } });
    if (obj.account) { state.loggedIn = !!obj.account.loggedIn; state.account = obj.account.account || ''; store.set('loggedIn', state.loggedIn); store.set('account', state.account); updateAccountChip(); }
    if (Array.isArray(obj.scanHistory)) { state.scanHistory = obj.scanHistory.slice(0, 30); store.set('scanHistory', state.scanHistory); renderHistory(); }
    $('#volSlider').value = String(state.volume); $('#volVal').textContent = String(Math.round(state.volume * 100));
    $('#eqLow').value = String(state.eqLow); $('#eqMid').value = String(state.eqMid); $('#eqHi').value = String(state.eqHi);
    applyEq(); applyVolume(); updateMusicUI();
  }
  function updateSyncInfo() {
    const el = $('#syncInfo'); if (!el) return;
    if (!state.syncInfo) { el.textContent = '尚未同步'; return; }
    el.textContent = '上次同步：' + new Date(state.syncInfo.time).toLocaleString('zh-CN') + ' · ' + (state.syncInfo.mode || '本地备份');
  }
  function initSettings() {
    $('#setFlex').addEventListener('change', (e) => applyFlex(e.target.checked, true));
    $$('#setDensity button').forEach((b) => b.addEventListener('click', () => setDensity(Number(b.dataset.d))));
    $('#btnReplayIntro').addEventListener('click', () => { replayIntro(); });
    $('#btnExport').addEventListener('click', () => {
      downloadText('jiahao-os-mobile-backup.json', JSON.stringify(collectBackup(), null, 2));
      toast('已导出本地备份 JSON');
    });
    $('#btnImport').addEventListener('click', () => $('#importFile').click());
    $('#importFile').addEventListener('change', (e) => {
      const f = e.target.files[0]; if (!f) return;
      const fr = new FileReader();
      fr.onload = () => { try { applyImport(JSON.parse(fr.result)); toast('备份已导入并应用'); } catch (err) { toast('导入失败：不是有效的备份文件'); } e.target.value = ''; };
      fr.readAsText(f);
    });
    $('#btnSyncNow').addEventListener('click', () => {
      if (!navigator.onLine) { toast('当前离线 · 无法同步（核心功能仍可离线使用）'); return; }
      const btn = $('#btnSyncNow'); btn.disabled = true; btn.textContent = '同步中…';
      setTimeout(() => {
        state.syncInfo = { time: Date.now(), mode: '本地备份 + 预留 WebDAV/REST', rev: Date.now() };
        store.set('syncInfo', state.syncInfo); updateSyncInfo();
        btn.disabled = false; btn.textContent = '立即同步';
        const data = collectBackup();
        store.set('lastSyncPayloadBytes', JSON.stringify(data).length);
        toast('同步完成（本地备份模拟 · 已记录同步版本）');
      }, 900);
    });
    $('#btnResetData').addEventListener('click', () => {
      if (!confirm('确认重置本地数据并重新启动？')) return;
      store.delAll(); location.reload();
    });
    $('#offlineStatus').textContent = navigator.onLine ? '离线可用 · 当前在线（核心功能不依赖网络）' : '离线可用 · 当前离线';
    window.addEventListener('online', () => { $('#offlineStatus').textContent = '离线可用 · 当前在线（核心功能不依赖网络）'; });
    window.addEventListener('offline', () => { $('#offlineStatus').textContent = '离线可用 · 当前离线'; });
    updateSyncInfo();
  }

  /* PWA 安装 */
  let deferredPrompt = null;
  function initPwa() {
    window.addEventListener('beforeinstallprompt', (e) => {
      e.preventDefault(); deferredPrompt = e;
      const b = $('#btnInstall'); if (b) b.classList.remove('hidden');
    });
    const b = $('#btnInstall');
    if (b) b.addEventListener('click', async () => {
      if (!deferredPrompt) { toast('请使用浏览器菜单「添加到主屏幕」'); return; }
      deferredPrompt.prompt(); try { await deferredPrompt.userChoice; } catch (e) { /* ignore */ } deferredPrompt = null; b.classList.add('hidden');
    });
    if ('serviceWorker' in navigator) {
      window.addEventListener('load', () => { navigator.serviceWorker.register('sw.js').catch(() => {}); });
    }
  }

  /* =========================================================
     股票登录 + 动态岛
     ========================================================= */
  function updateAccountChip() {
    const chip = $('#stockAccountChip');
    if (!chip) return;
    chip.classList.toggle('logged', state.loggedIn);
    chip.textContent = state.loggedIn ? '● 已登录：' + state.account : '● 未登录';
  }
  function openLogin() {
    const sheet = $('#loginSheet');
    $('#loginAccount').value = state.loggedIn ? state.account : '';
    $('#loginPassword').value = '';
    sheet.classList.remove('hidden');
    setTimeout(() => { try { $('#loginAccount').focus(); } catch (e) { /* ignore */ } }, 120);
  }
  function closeLogin() {
    $('#loginSheet').classList.add('hidden');
    if (!state.loggedIn) loginDismissed = true;
  }
  function submitLogin() {
    let account = ($('#loginAccount').value || '').trim();
    if (!account) account = '嘉豪';
    if (account.length > 24) account = account.slice(0, 24);
    state.loggedIn = true; state.account = account;
    store.set('loggedIn', true); store.set('account', account);
    $('#loginSheet').classList.add('hidden');
    updateAccountChip();
    buzz([16, 30, 24]);
    showIsland(account + ' 账户登录成功');
    addLog('股票登录成功：' + account + '（未校验账户名与密码）');
  }
  function initLogin() {
    $('#stockAccountChip').addEventListener('click', openLogin);
    $('#loginClose').addEventListener('click', closeLogin);
    $('#loginCancel').addEventListener('click', closeLogin);
    $('#loginSubmit').addEventListener('click', submitLogin);
    $('#loginAccount').addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); submitLogin(); } });
    $('#loginPassword').addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); submitLogin(); } });
    $('#loginSheet').addEventListener('click', (e) => { if (e.target === $('#loginSheet')) closeLogin(); });
    updateAccountChip();
  }

  /* =========================================================
     扫盘：终端确认（回车启动）→ 演示/文件夹扫描
     ========================================================= */
  const TYPE_COLORS = ['#22D3EE', '#8B5CF6', '#FF6EC8', '#34D399', '#F59E0B', '#FB7185', '#60A5FA', '#94A3B8'];
  const EXT_NAMES = { mp4: '视频 MP4', jpg: '图片 JPG', png: '图片 PNG', zip: '压缩包 ZIP', apk: '安装包 APK', pdf: '文档 PDF', docx: '文档 DOCX', mp3: '音频 MP3', others: '其他' };
  let folderDataset = null;
  let folderName = '';
  const scan = { running: false, timer: 0, startTs: 0, duration: 6000, dataset: null, samples: [], speed: 0, bytes: 0, lastBytes: 0, lastTs: 0, pendingCancel: false, logIdx: 0, termCloseTimer: 0 };

  function demoDataset() {
    const rnd = JO.mulberry(Date.now() % 100000 + 17);
    const totalGB = 180 + rnd() * 90;
    const totalBytes = totalGB * 1024 * 1024 * 1024;
    const totalFiles = 96000 + Math.floor(rnd() * 52000);
    const totalDirs = 6800 + Math.floor(rnd() * 4200);
    const typesRaw = [
      ['mp4', 0.31], ['jpg', 0.22], ['zip', 0.16], ['apk', 0.10], ['pdf', 0.07], ['docx', 0.045], ['mp3', 0.035], ['others', 0.06]
    ];
    const types = typesRaw.map(([ext, ratio], i) => ({
      ext, name: EXT_NAMES[ext] || ext, ratio, value: totalBytes * ratio * (0.82 + rnd() * 0.36),
      color: TYPE_COLORS[i % TYPE_COLORS.length]
    }));
    const sum = types.reduce((s, t) => s + t.value, 0);
    types.forEach((t) => { t.ratio = t.value / sum; });
    const names = ['IMG_2026122', 'VID_2026121', '微信视频', '课程录屏', '梦的翅膀', '冬季校服', '期末复习资料', '扫描件', 'backup', '安装包', '运动会', '黑板报'];
    const exts = ['mp4', 'jpg', 'zip', 'apk', 'pdf', 'docx', 'mp3'];
    const topFiles = Array.from({ length: 20 }, (_, i) => {
      const ext = exts[i % exts.length];
      const size = totalBytes * (0.055 - i * 0.0022) * (0.75 + rnd() * 0.5);
      return { path: `/storage/emulated/0/Download/${names[(i * 3) % names.length]}_${1000 + i * 37}.${ext}`, name: `${names[(i * 3) % names.length]}_${1000 + i * 37}.${ext}`, size, ext };
    }).sort((a, b) => b.size - a.size);
    const walkPaths = ['/storage/emulated/0/Android/media', '/storage/emulated/0/DCIM/Camera', '/storage/emulated/0/Download', '/storage/emulated/0/Movies', '/storage/emulated/0/Documents', '/storage/emulated/0/Pictures/Screenshots', '/storage/emulated/0/Music', '/storage/emulated/0/tencent/MicroMsg'];
    return { kind: 'demo', target: '演示数据集 · 内部存储', targetShort: 'DEMO', totalBytes: sum, totalFiles, totalDirs, types: types.slice(0, 7), topFiles, rateBase: totalBytes / 7.5, walkPaths };
  }
  function datasetFromFiles(fileList) {
    const files = Array.from(fileList || []);
    if (!files.length) return null;
    let totalBytes = 0; const dirs = new Set(); const extMap = new Map(); const list = [];
    const limit = Math.min(files.length, 30000);
    for (let i = 0; i < limit; i++) {
      const f = files[i]; const rel = f.webkitRelativePath || f.name;
      const parts = rel.split('/');
      let dir = ''; for (let j = 0; j < parts.length - 1; j++) { dir += parts[j] + '/'; dirs.add(dir); }
      const ext = (f.name.split('.').pop() || '').toLowerCase();
      const size = f.size || 0; totalBytes += size;
      const key = ['mp4', 'jpg', 'jpeg', 'png', 'zip', 'apk', 'pdf', 'docx', 'mp3'].includes(ext) ? (ext === 'jpeg' ? 'jpg' : ext) : 'others';
      extMap.set(key, (extMap.get(key) || 0) + size);
      if (list.length < 400 || size > 500000) list.push({ path: rel, name: f.name, size, ext: key });
    }
    const types = Array.from(extMap.entries()).sort((a, b) => b[1] - a[1]).slice(0, 7).map(([ext, value], i) => ({ ext, name: EXT_NAMES[ext] || ext, value, ratio: value / (totalBytes || 1), color: TYPE_COLORS[i % TYPE_COLORS.length] }));
    const topFiles = list.sort((a, b) => b.size - a.size).slice(0, 20);
    const root = (files[0].webkitRelativePath || '').split('/')[0] || '已选文件夹';
    const pathSet = new Set(); files.slice(0, 600).forEach((f) => { const p = (f.webkitRelativePath || f.name).split('/'); p.pop(); pathSet.add(root + '/' + p.join('/')); });
    return { kind: 'folder', target: `已选文件夹：${root} · ${files.length} 个文件`, targetShort: root, totalBytes, totalFiles: files.length, totalDirs: dirs.size, types, topFiles, rateBase: Math.max(totalBytes, 1) / 3.2, walkPaths: Array.from(pathSet).slice(0, 12) };
  }

  function setScanStatus(text, cls) {
    const el = $('#scanStatus'); el.textContent = text; el.className = 'scan-status' + (cls ? ' ' + cls : '');
  }
  function addLog(msg) {
    const box = $('#scanLog');
    if (box.querySelector('.empty')) box.innerHTML = '';
    const div = document.createElement('div'); div.className = 'log-line';
    const t = new Date(); div.innerHTML = `<b>[${pad2(t.getHours())}:${pad2(t.getMinutes())}:${pad2(t.getSeconds())}]</b> ${msg}`;
    box.appendChild(div);
    while (box.children.length > 40) box.removeChild(box.firstChild);
    box.scrollTop = box.scrollHeight;
  }
  function terminalWrite(lines, replace) {
    const log = $('#terminalLog');
    if (replace) log.textContent = '';
    lines.forEach((l) => { log.textContent += l + '\n'; });
    log.scrollTop = log.scrollHeight;
  }
  function renderTopFiles(list, emptyText) {
    const box = $('#topFiles'); box.innerHTML = '';
    $('#topCount').textContent = list.length + ' 项';
    if (!list.length) { box.innerHTML = `<div class="empty">${emptyText || '暂无扫描数据'}</div>`; return; }
    list.forEach((f) => {
      const row = document.createElement('div'); row.className = 'file-row';
      row.innerHTML = `<div class="file-path">${escapeHtml(f.path)}</div><div class="file-size">${fmtBytes(f.size)}</div>`;
      box.appendChild(row);
    });
  }
  function renderTypes(types, totalBytes) {
    const box = $('#typeBars'); box.innerHTML = '';
    const items = types.slice(0, 6);
    $('#donutSub').textContent = types.length + ' 类型';
    items.forEach((t) => {
      const row = document.createElement('div'); row.className = 'type-bar';
      row.innerHTML = `<div class="tb-head"><span>${escapeHtml(t.name)}</span><span>${(t.ratio * 100).toFixed(1)}%</span></div><div class="tb-track"><div class="tb-fill" style="width:${(t.ratio * 100).toFixed(1)}%;background:${t.color}"></div></div>`;
      box.appendChild(row);
    });
    JO.drawDonut($('#donutChart'), types.slice(0, 7), fmtBytes(totalBytes), types.length + ' 类型');
  }
  function renderScanResult(ds) {
    renderTypes(ds.types, ds.totalBytes);
    renderTopFiles(ds.topFiles);
    pushRateSample(ds.rateBase / 4);
    $('#rateNow').textContent = fmtRate(ds.rateBase / 4);
    refreshScanCharts();
  }
  function escapeHtml(s) { return String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c])); }

  function openTerminalGate() {
    const ds = folderDataset || demoDataset();
    window.__pendingDataset = ds;
    $('#gateTarget').textContent = ' TARGET : ' + ds.target;
    $('#gateTitle').textContent = 'JIAOHAO OS DISK SCAN :: ' + ds.targetShort + ' [WAIT ENTER]';
    $('#gateInput').value = '';
    $('#terminalModal').classList.remove('hidden');
    setTimeout(() => { try { $('#gateInput').focus(); } catch (e) { /* ignore */ } }, 120);
  }
  function closeTerminalGate() { $('#terminalModal').classList.add('hidden'); }

  function onStartScanClick() {
    if (scan.running) return;
    if ($('#chkTerminal').checked) openTerminalGate();
    else { const ds = folderDataset || demoDataset(); window.__pendingDataset = ds; startScan(ds); }
  }

  function startScan(ds) {
    if (!ds) ds = folderDataset || demoDataset();
    scan.running = true; scan.dataset = ds; scan.pendingCancel = false;
    scan.startTs = performance.now(); scan.duration = ds.kind === 'folder' ? Math.max(1400, Math.min(4200, ds.totalFiles * 10)) : 5600;
    scan.samples = []; scan.speed = 0; scan.bytes = 0; scan.lastBytes = 0; scan.lastTs = scan.startTs; scan.logIdx = 0;
    clearTimeout(scan.termCloseTimer);
    $('#btnScan').disabled = true; $('#btnScan').classList.add('hidden');
    $('#btnCancelScan').classList.remove('hidden');
    setScanStatus('正在扫描 ' + ds.target + ' ... 终端正在执行目录遍历', 'warn');
    $('#kpiCmd').textContent = 'CMD 运行中';
    const card = $('#terminalCard'); card.classList.remove('hidden');
    $('#terminalTitle').textContent = 'JIAOHAO OS DISK SCAN :: ' + ds.targetShort + ' [LIVE TRAVERSAL]';
    const stamp = new Date().toLocaleString('zh-CN');
    terminalWrite(['================================================', ' JIAOHAO OS  /  CMD DIRECTORY TRAVERSAL', '================================================',
      ` TARGET : ${ds.target}`, ` START  : ${stamp}`, ' COMMAND: dir /s /a-d /-c', ' NOTE   : traversing, main UI statistics in parallel...', '================================================', ''], true);
    addLog('已按回车确认 · 开始扫描 ' + ds.target);
    buzz(12);
    scan.timer = setInterval(scanTick, 110);
    scanTick();
  }

  function scanTick() {
    if (!scan.running) return;
    const ds = scan.dataset;
    const now = performance.now();
    let p = clamp((now - scan.startTs) / scan.duration, 0, 1);
    // 轻微非线性让速度看起来更真实
    const e = p * p * (3 - 2 * p);
    const files = Math.round(ds.totalFiles * e);
    const bytes = ds.totalBytes * e;
    const dirs = Math.round(ds.totalDirs * e);
    const elapsed = (now - scan.startTs) / 1000;
    const dt = Math.max(0.05, (now - scan.lastTs) / 1000);
    const inst = (bytes - scan.lastBytes) / dt;
    scan.speed = scan.speed * 0.72 + inst * 0.28;
    scan.lastBytes = bytes; scan.lastTs = now; scan.bytes = bytes;
    $('#kpiFiles').textContent = fmtNum(files);
    $('#kpiBytes').textContent = fmtBytes(bytes);
    $('#kpiDirs').textContent = fmtNum(dirs);
    $('#kpiElapsed').textContent = elapsed.toFixed(1) + ' s';
    $('#kpiRate').textContent = fmtRate(Math.max(0, scan.speed));
    // 速率采样
    if (!scan.samples.length || now - scan.samples[scan.samples.length - 1].t > 280) {
      pushRateSample(Math.max(0, scan.speed));
    }
    // 终端滚动日志
    const path = ds.walkPaths[(scan.logIdx++) % ds.walkPaths.length];
    const sampleName = ds.topFiles[scan.logIdx % Math.max(1, ds.topFiles.length)]?.name || 'file.bin';
    if (Math.random() < 0.85) terminalWrite([`  [${(p * 100).toFixed(1).padStart(5)}%]  ${path}/${sampleName}`]);
    if (p >= 1) finishScan(false);
  }
  function pushRateSample(v) {
    scan.samples.push({ t: performance.now(), v });
    if (scan.samples.length > 60) scan.samples.shift();
  }
  function scanProgress() {
    return scan.samples.map((s) => s.v);
  }
  function drawRateChart() {
    JO.drawArea($('#rateChart'), scanProgress(), '#22D3EE', { maxPoints: 60 });
  }
  function finishScan(cancelled) {
    const ds = scan.dataset;
    scan.running = false; clearInterval(scan.timer); scan.timer = 0;
    $('#btnCancelScan').classList.add('hidden'); $('#btnScan').classList.remove('hidden'); $('#btnScan').disabled = false;
    if (cancelled) {
      setScanStatus('扫描已取消 · 已统计 ' + $('#kpiFiles').textContent + ' 个文件', 'warn');
      $('#kpiCmd').textContent = 'CMD 已终止';
      addLog('扫描已取消');
      terminalWrite(['', '  [SCAN CANCELLED BY USER]', '']);
      setTimeout(() => { if (!scan.running) $('#terminalCard').classList.add('hidden'); }, 1500);
      return;
    }
    const elapsed = (performance.now() - scan.startTs) / 1000;
    $('#kpiFiles').textContent = fmtNum(ds.totalFiles);
    $('#kpiBytes').textContent = fmtBytes(ds.totalBytes);
    $('#kpiDirs').textContent = fmtNum(ds.totalDirs);
    $('#kpiElapsed').textContent = elapsed.toFixed(1) + ' s';
    $('#kpiRate').textContent = fmtRate(ds.totalBytes / Math.max(0.1, elapsed));
    renderScanResult(ds);
    setScanStatus('扫描完成 · ' + fmtNum(ds.totalFiles) + ' 个文件 · ' + elapsed.toFixed(1) + ' s', 'ok');
    addLog(`扫描完成：${fmtNum(ds.totalFiles)} 文件 / ${fmtNum(ds.totalDirs)} 目录 / ${fmtBytes(ds.totalBytes)} / ${elapsed.toFixed(1)} s`);
    terminalWrite(['', '================================================', '  [DIR TRAVERSAL FINISHED]', `  FILES: ${fmtNum(ds.totalFiles)}  SIZE: ${fmtBytes(ds.totalBytes)}`, '================================================', '']);
    $('#terminalTitle').textContent = 'JIAOHAO OS DISK SCAN :: ' + ds.targetShort + ' [DONE]';
    // 保存历史
    state.scanHistory.unshift({ time: Date.now(), target: ds.target, files: ds.totalFiles, bytes: ds.totalBytes, dirs: ds.totalDirs, elapsed: +elapsed.toFixed(1) });
    state.scanHistory = state.scanHistory.slice(0, 20);
    store.set('scanHistory', state.scanHistory); renderHistory();
    if ($('#chkKeepTerminal').checked) {
      $('#kpiCmd').textContent = 'CMD 保持打开（手动关闭）';
    } else {
      let cd = 3; $('#kpiCmd').textContent = `CMD ${cd}s 后自动关闭`;
      scan.termCloseTimer = setInterval(() => {
        cd--;
        if (cd <= 0) {
          clearInterval(scan.termCloseTimer); scan.termCloseTimer = 0;
          if (!scan.running) { $('#terminalCard').classList.add('hidden'); $('#kpiCmd').textContent = 'CMD 已关闭'; }
        } else $('#kpiCmd').textContent = `CMD ${cd}s 后自动关闭`;
      }, 1000);
    }
    buzz([20, 30, 30]);
  }
  function cancelScan() {
    if (!scan.running) return;
    scan.running = false; clearInterval(scan.timer); scan.timer = 0;
    finishScan(true);
  }
  function renderHistory() {
    const box = $('#scanHistory');
    if (!box) return;
    if (!state.scanHistory.length) { box.innerHTML = '<div class="empty">暂无历史记录</div>'; return; }
    box.innerHTML = state.scanHistory.map((h) => `<div class="history-row"><span>${new Date(h.time).toLocaleString('zh-CN', { month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' })} · ${escapeHtml(h.target)}</span><span>${fmtNum(h.files)} 文件 / ${fmtBytes(h.bytes)}</span></div>`).join('');
  }
  function refreshScanCharts() {
    drawRateChart();
  }
  function initScan() {
    $('#btnScan').addEventListener('click', onStartScanClick);
    $('#btnCancelScan').addEventListener('click', cancelScan);
    $('#btnPickFolder').addEventListener('click', () => $('#folderInput').click());
    $('#folderInput').addEventListener('change', (e) => {
      const ds = datasetFromFiles(e.target.files);
      if (!ds) { toast('未选择文件'); return; }
      folderDataset = ds;
      $('#scanTargetLabel').textContent = ds.target;
      toast(`已选择文件夹：${ds.totalFiles} 个文件 · ${fmtBytes(ds.totalBytes)}`);
      e.target.value = '';
    });
    $('#btnScanHistory').addEventListener('click', () => $('#scanHistory').classList.toggle('hidden'));
    $('#terminalClose').addEventListener('click', () => { clearTimeout(scan.termCloseTimer); $('#terminalCard').classList.add('hidden'); });
    // 终端确认弹层
    const gate = $('#terminalModal');
    const confirmGate = () => { closeTerminalGate(); startScan(window.__pendingDataset || demoDataset()); };
    $('#gateEnter').addEventListener('click', confirmGate);
    $('#gateCancel').addEventListener('click', () => { closeTerminalGate(); setScanStatus('已取消 CMD 确认 · 扫描未启动'); addLog('终端确认窗口已取消 · 未启动扫描'); });
    $('#gateInput').addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); confirmGate(); } });
    gate.addEventListener('click', (e) => { if (e.target === gate) { closeTerminalGate(); setScanStatus('已关闭终端确认窗口 · 扫描未启动'); } });
    renderHistory();
    JO.drawDonut($('#donutChart'), [], '待扫描', '0 类型');
    drawRateChart();
    window.addEventListener('resize', () => { refreshScanCharts(); renderTypes(lastTypes(), lastBytes()); drawScanPerf(); });
    updatePerfUI();
  }
  let __lastTypes = [], __lastBytes = 0;
  function lastTypes() { return __lastTypes; }
  function lastBytes() { return __lastBytes; }

  /* =========================================================
     性能监控（1Hz 采样）
     ========================================================= */
  const perf = {
    cpu: [], mem: [], disk: [], net: [], memLarge: [], netLarge: [],
    fps: 60, frames: 0, fpsTs: performance.now(),
    lastCpu: 0, lastMem: 0, lastDisk: 0, lastNet: 0,
    timer: 0, bootTs: Date.now(), battery: null,
  };
  let monitorActive = false;
  function fpsTick(ts) {
    perf.frames++;
    if (ts - perf.fpsTs >= 1000) {
      perf.fps = Math.round(perf.frames * 1000 / (ts - perf.fpsTs));
      perf.frames = 0; perf.fpsTs = ts;
    }
    requestAnimationFrame(fpsTick);
  }
  function beginFps() { requestAnimationFrame(fpsTick); }
  function samplePerf() {
    if (document.hidden) return;
    // CPU：以帧率与调度抖动估算（浏览器无法直接读系统 CPU）
    const cpuLoad = clamp(100 - perf.fps + (Math.sin(Date.now() / 3700) * 4), 6, 96);
    perf.cpu.push(cpuLoad); if (perf.cpu.length > 60) perf.cpu.shift();
    // 内存：Chromium performance.memory 可用则用真实 JS 堆占用
    let memPct = 42 + Math.sin(Date.now() / 5000) * 5;
    let memMB = 0;
    if (performance.memory && performance.memory.jsHeapSizeLimit) {
      const used = performance.memory.usedJSHeapSize;
      memMB = used / 1048576;
      memPct = clamp(used / performance.memory.jsHeapSizeLimit * 100 * 2.2, 3, 95);
    }
    perf.mem.push(memPct); if (perf.mem.length > 60) perf.mem.shift();
    perf.memLarge.push(memPct); if (perf.memLarge.length > 60) perf.memLarge.shift();
    // 磁盘：扫描中反映扫描速率，空闲为小幅波动
    const diskVal = scan.running ? (scan.speed / 1048576) : (0.4 + Math.random() * 0.7);
    perf.disk.push(diskVal); if (perf.disk.length > 60) perf.disk.shift();
    // 网络：connection API 或 0（离线）
    const conn = navigator.connection || {};
    const down = typeof conn.downlink === 'number' && navigator.onLine ? conn.downlink * 128 : 0; // KB/s 估算
    const netVal = down > 0 ? down : (navigator.onLine ? 12 + Math.random() * 26 : 0.2 + Math.random() * 0.5);
    perf.net.push(netVal); if (perf.net.length > 60) perf.net.shift();
    perf.netLarge.push(navigator.onLine ? (conn.rtt || 40) + Math.random() * 8 : 0);
    if (perf.netLarge.length > 60) perf.netLarge.shift();
    perf.lastCpu = cpuLoad; perf.lastMem = memPct; perf.lastDisk = diskVal; perf.lastNet = netVal;
    perf.memMB = memMB;
    updatePerfUI();
  }
  function drawScanPerf() {
    JO.drawArea($('#pmCpuChart'), perf.cpu, '#22D3EE', { max: 100 });
    JO.drawArea($('#pmMemChart'), perf.mem, '#A78BFA', { max: 100 });
    JO.drawArea($('#pmDiskChart'), perf.disk, '#FF6EC8', { max: Math.max(10, ...perf.disk) * 1.2 });
    JO.drawArea($('#pmNetChart'), perf.net, '#34D399', { max: Math.max(50, ...perf.net) * 1.2 });
  }
  function updatePerfUI() {
    const cpu = Math.round(perf.lastCpu), mem = Math.round(perf.lastMem), disk = perf.lastDisk, net = perf.lastNet;
    const set = (id, v) => { const e = $(id); if (e) e.textContent = v; };
    set('#pmCpu', cpu + '%'); set('#pmMem', mem + '%'); set('#pmDisk', disk.toFixed(1) + ' MB/s'); set('#pmNet', net.toFixed(1) + ' KB/s');
    drawScanPerf();
    if (monitorActive && state.monitorSeg === 'perf') {
      set('#perfFps', perf.fps + ' FPS');
      set('#perfMemNow', perf.memMB ? perf.memMB.toFixed(1) + ' MB' : mem + '%');
      set('#perfNetNow', navigator.onLine ? ((navigator.connection && navigator.connection.rtt ? navigator.connection.rtt + ' ms' : '在线') + ' · 估算') : '离线');
      JO.drawArea($('#perfCpuChart'), perf.cpu, '#22D3EE', { max: 100 });
      JO.drawArea($('#perfMemChart'), perf.memLarge, '#A78BFA', { max: 100 });
      JO.drawArea($('#perfNetChart'), perf.netLarge, '#34D399', { max: Math.max(80, ...perf.netLarge) * 1.25 });
    }
    updateHwLive();
  }
  function startScanPerfLoop() { /* 全局 1Hz 采样在 initPerf 里启动 */ }

  /* =========================================================
     行情模拟 + K线
     ========================================================= */
  const STOCK_DEFS = [
    { code: 'AAPL', name: '苹果', base: 232.68 }, { code: 'NVDA', name: '英伟达', base: 138.25 },
    { code: 'AMZN', name: '亚马逊', base: 224.92 }, { code: 'MSFT', name: '微软', base: 446.73 },
    { code: 'GOOGL', name: '谷歌', base: 191.24 }, { code: 'TSLA', name: '特斯拉', base: 352.56 },
    { code: 'META', name: 'Meta', base: 612.4 }, { code: 'AMD', name: '超威半导体', base: 136.8 }
  ];
  const stocks = { inited: false, list: [], index: null, sel: 'AAPL', visible: 36, endOffset: 0, cross: null, tick: 0 };
  let stockTimer = 0;
  function genCandles(seed, base, n) {
    const rnd = JO.mulberry(seed); const out = [];
    let price = base * (0.86 + rnd() * 0.08);
    const now = new Date();
    for (let i = 0; i < n; i++) {
      const drift = (rnd() - 0.46) * base * 0.018;
      const o = price;
      const c = Math.max(base * 0.4, o + drift + (rnd() - 0.5) * base * 0.016);
      const h = Math.max(o, c) + rnd() * base * 0.012;
      const l = Math.min(o, c) - rnd() * base * 0.012;
      const v = Math.round((0.6 + rnd() * 1.8) * 1e7);
      const d = new Date(now.getTime() - (n - 1 - i) * 86400000);
      out.push({ o: +o.toFixed(2), h: +h.toFixed(2), l: +l.toFixed(2), c: +c.toFixed(2), v, d: pad2(d.getMonth() + 1) + '/' + pad2(d.getDate()) });
      price = c;
    }
    computeMA(out, 5, 'ma5'); computeMA(out, 10, 'ma10');
    return out;
  }
  function computeMA(arr, n, key) {
    let sum = 0;
    for (let i = 0; i < arr.length; i++) {
      sum += arr[i].c;
      if (i >= n) sum -= arr[i - n].c;
      arr[i][key] = i >= n - 1 ? +(sum / n).toFixed(2) : 0;
    }
  }
  function initStocks() {
    if (stocks.inited) return;
    stocks.inited = true;
    stocks.index = genCandles(20261227, 3286.42, 36);
    stocks.list = STOCK_DEFS.map((d, i) => {
      const candles = genCandles(1000 + i * 37, d.base, 36);
      const last = candles[candles.length - 1];
      const prev = candles[candles.length - 2];
      return { ...d, candles, price: last.c, prevClose: prev.c, change: (last.c - prev.c) / prev.c * 100 };
    });
    $('#chkAutoStocks').checked = state.autoStocks;
    $('#chkAutoStocks').addEventListener('change', (e) => { state.autoStocks = e.target.checked; store.set('autoStocks', state.autoStocks); updateStockTickerLoop(); });
    $('#btnRefreshStocks').addEventListener('click', () => { tickStocks(true); });
    initKLineGestures();
  }
  function tickStocks(force) {
    if (!force && (!state.autoStocks || state.currentTab !== 'stocks' || document.hidden)) return;
    const rnd = Math.random;
    stocks.list.forEach((s) => {
      const c = s.candles[s.candles.length - 1];
      const delta = (rnd() - 0.5) * s.base * 0.004;
      c.c = +(c.c + delta).toFixed(2);
      c.h = Math.max(c.h, c.c); c.l = Math.min(c.l, c.c);
      computeMA(s.candles, 5, 'ma5'); computeMA(s.candles, 10, 'ma10');
      s.price = c.c; s.change = (s.price - s.prevClose) / s.prevClose * 100;
    });
    const ic = stocks.index[stocks.index.length - 1];
    ic.c = +(ic.c + (rnd() - 0.48) * 8).toFixed(2); ic.h = Math.max(ic.h, ic.c); ic.l = Math.min(ic.l, ic.c);
    computeMA(stocks.index, 5, 'ma5'); computeMA(stocks.index, 10, 'ma10');
    const ip = stocks.index[stocks.index.length - 2].c, icc = ic.c, ipct = (icc - stocks.index[0].c) / stocks.index[0].c * 100;
    $('#idxValue').textContent = icc.toFixed(2);
    const chg = $('#idxChange'); chg.textContent = (ipct >= 0 ? '+' : '') + ipct.toFixed(2) + '%'; chg.className = 'index-change ' + (ipct >= 0 ? 'up' : 'down');
    $('#stockTime').textContent = '本地模拟刷新 · ' + new Date().toLocaleTimeString('zh-CN', { hour12: false });
    renderWatchlist();
    drawAllStockCharts();
    updateSelectedStockInfo();
  }
  function updateStockTickerLoop() {
    if (stockTimer) { clearInterval(stockTimer); stockTimer = 0; }
    if (state.currentTab === 'stocks' && state.autoStocks) stockTimer = setInterval(() => tickStocks(false), 1500);
  }
  function renderWatchlist() {
    const box = $('#watchlist'); if (!box) return;
    box.innerHTML = '';
    stocks.list.forEach((s) => {
      const row = document.createElement('button');
      row.className = 'wl-row' + (s.code === stocks.sel ? ' sel' : '');
      const up = s.change >= 0;
      row.innerHTML = `<div><div class="wl-name">${s.name}</div><div class="wl-code">${s.code}</div></div><div class="wl-right"><div class="wl-price ${up ? 'up' : 'down'}">${s.price.toFixed(2)}</div><div class="wl-chg ${up ? 'up' : 'down'}">${up ? '▲' : '▼'} ${up ? '+' : ''}${s.change.toFixed(2)}%</div></div>`;
      row.addEventListener('click', () => { stocks.sel = s.code; stocks.cross = null; stocks.endOffset = 0; stocks.visible = 36; renderWatchlist(); drawAllStockCharts(); updateSelectedStockInfo(); });
      box.appendChild(row);
    });
    updateSelectedStockInfo();
  }
  function updateSelectedStockInfo() {
    const s = stocks.list.find((x) => x.code === stocks.sel); if (!s) return;
    $('#selStockTitle').textContent = s.name + ' ' + s.code;
    const up = s.change >= 0;
    const q = $('#selStockQuote'); q.textContent = s.price.toFixed(2) + '  ' + (up ? '▲' : '▼') + ' ' + (up ? '+' : '') + s.change.toFixed(2) + '%';
    q.className = 'index-change ' + (up ? 'up' : 'down');
    const c = s.candles[s.candles.length - 1];
    $('#selStockMeta').textContent = `日 K · 36 交易日 · 开 ${c.o.toFixed(2)} 高 ${c.h.toFixed(2)} 低 ${c.l.toFixed(2)}`;
    const idx = stocks.index, idxc = idx[idx.length - 1];
    $('#idxValue').textContent = idxc.c.toFixed(2);
    const pct = (idxc.c - idx[0].c) / idx[0].c * 100;
    const chg = $('#idxChange'); chg.textContent = (pct >= 0 ? '+' : '') + pct.toFixed(2) + '%'; chg.className = 'index-change ' + (pct >= 0 ? 'up' : 'down');
    $('#stockTime').textContent = '本地模拟 · ' + new Date().toLocaleTimeString('zh-CN', { hour12: false });
  }
  function drawAllStockCharts() {
    if (!stocks.index) return;
    const s = stocks.list.find((x) => x.code === stocks.sel) || stocks.list[0];
    const st = getKView(s.candles);
    JO.drawKLine($('#indexKline'), stocks.index, { visibleCount: 36, endIndex: stocks.index.length, crosshair: null });
    JO.drawKLine($('#stockKline'), s.candles, { visibleCount: st.visible, endIndex: st.end, crosshair: stocks.cross });
  }
  function getKView(candles) {
    const visible = clamp(stocks.visible, 8, candles.length);
    const end = clamp(candles.length - stocks.endOffset, visible, candles.length);
    return { visible, end, start: end - visible };
  }
  function initKLineGestures() {
    const cv = $('#stockKline');
    const pointers = new Map();
    let pinchDist = 0, pinchVisible = 36, dragStart = null;
    const local = (e) => { const r = cv.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top, w: r.width }; };
    cv.addEventListener('pointerdown', (e) => {
      cv.setPointerCapture(e.pointerId);
      const p = local(e); pointers.set(e.pointerId, p);
      if (pointers.size === 1) {
        const s = stocks.list.find((x) => x.code === stocks.sel);
        const v = getKView(s.candles); const slot = (p.w - 50) / v.visible;
        stocks.cross = clamp(v.start + Math.floor((p.x - 6) / slot), 0, s.candles.length - 1);
        drawAllStockCharts();
      } else if (pointers.size === 2) {
        const arr = Array.from(pointers.values());
        pinchDist = Math.hypot(arr[0].x - arr[1].x, arr[0].y - arr[1].y) || 1;
        pinchVisible = stocks.visible;
      }
    });
    cv.addEventListener('pointermove', (e) => {
      if (!pointers.has(e.pointerId)) return;
      const p = local(e); pointers.set(e.pointerId, p);
      if (pointers.size === 1) {
        const s = stocks.list.find((x) => x.code === stocks.sel);
        const v = getKView(s.candles); const slot = (p.w - 50) / v.visible;
        stocks.cross = clamp(v.start + Math.floor((p.x - 6) / slot), 0, s.candles.length - 1);
        drawAllStockCharts();
      } else if (pointers.size === 2) {
        const arr = Array.from(pointers.values());
        const d = Math.hypot(arr[0].x - arr[1].x, arr[0].y - arr[1].y) || 1;
        stocks.visible = clamp(Math.round(pinchVisible * (pinchDist / d)), 10, 48);
        drawAllStockCharts();
      }
    });
    const up = (e) => { pointers.delete(e.pointerId); if (pointers.size === 0) { pinchDist = 0; } };
    cv.addEventListener('pointerup', up); cv.addEventListener('pointercancel', up);
    cv.addEventListener('dblclick', () => { stocks.cross = null; stocks.visible = 36; stocks.endOffset = 0; drawAllStockCharts(); });
  }

  /* =========================================================
     监控：硬件 / 性能
     ========================================================= */
  let hwStaticInited = false;
  let battery = null;
  function initBattery() {
    if (battery || !navigator.getBattery) return;
    navigator.getBattery().then((b) => { battery = b; updateHwLive(); }).catch(() => {});
  }
  function parseDeviceInfo() {
    const ua = navigator.userAgent;
    let model = '未知设备', os = '未知系统';
    let m = ua.match(/Android\s+([\d.]+)/i);
    if (m) { os = 'Android ' + m[1]; const mm = ua.match(/Android\s+[\d.]+;\s*([^)]+?)(?:\s+Build|\))/i); model = mm ? mm[1].trim() : 'Android 设备'; }
    else if (/iPhone|iPad|iPod/i.test(ua)) { const v = ua.match(/OS (\d+[_\d]*) like/); os = 'iOS ' + (v ? v[1].replace(/_/g, '.') : ''); model = /iPad/.test(ua) ? 'iPad' : 'iPhone'; }
    else if (/Windows NT/i.test(ua)) { const v = ua.match(/Windows NT ([\d.]+)/); os = 'Windows (NT ' + v[1] + ')'; model = 'PC 浏览器'; }
    else if (/Mac OS X/i.test(ua)) { os = 'macOS'; model = 'Mac'; }
    else if (/Linux/i.test(ua)) { os = 'Linux'; model = 'Linux 设备'; }
    return { model, os };
  }
  function getGpuInfo() {
    try {
      const c = document.createElement('canvas'); const gl = c.getContext('webgl') || c.getContext('experimental-webgl');
      if (!gl) return '不可用';
      const ext = gl.getExtension('WEBGL_debug_renderer_info');
      return ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
    } catch (e) { return '不可用'; }
  }
  function initMonitor() {
    if (hwStaticInited) return;
    hwStaticInited = true;
    const d = parseDeviceInfo();
    const rows = [
      ['设备型号', d.model], ['操作系统', d.os], ['浏览器内核', /Edg\//.test(navigator.userAgent) ? 'Edge' : /Chrome\//.test(navigator.userAgent) ? 'Chromium' : (/Safari/.test(navigator.userAgent) ? 'Safari' : 'WebView')],
      ['CPU 逻辑核心', (navigator.hardwareConcurrency || '未知') + ' 核'], ['设备内存（估计）', (navigator.deviceMemory || '未知') + (navigator.deviceMemory ? ' GB' : '')],
      ['屏幕分辨率', `${window.screen.width} × ${window.screen.height} @${(window.devicePixelRatio || 1).toFixed(2)}x`],
      ['视口 / 触控点', `${window.innerWidth} × ${window.innerHeight} / ${navigator.maxTouchPoints || 0}`],
      ['GPU 渲染器', getGpuInfo()], ['语言 / 时区', `${navigator.language} · ${Intl.DateTimeFormat().resolvedOptions().timeZone}`],
      ['在线状态', navigator.onLine ? '在线' : '离线']
    ];
    const box = $('#hwStatic');
    box.innerHTML = rows.map(([k, v]) => `<div class="kv-row"><span class="kv-k">${k}</span><span class="kv-v">${escapeHtml(String(v))}</span></div>`).join('');
    if (navigator.storage && navigator.storage.estimate) {
      navigator.storage.estimate().then((est) => {
        const row = document.createElement('div'); row.className = 'kv-row';
        row.innerHTML = `<span class="kv-k">存储配额 / 已用</span><span class="kv-v">${fmtBytes(est.quota || 0)} / ${fmtBytes(est.usage || 0)}</span>`;
        box.appendChild(row);
      }).catch(() => {});
    }
    initBattery();
    $$('#monitorSeg button').forEach((b) => b.addEventListener('click', () => {
      state.monitorSeg = b.dataset.seg;
      $$('#monitorSeg button').forEach((x) => x.classList.toggle('active', x === b));
      $('#monHw').classList.toggle('hidden', state.monitorSeg !== 'hw');
      $('#monPerf').classList.toggle('hidden', state.monitorSeg !== 'perf');
      monitorActive = true; updatePerfUI();
    }));
    updateMonitorVisibility();
    updateHwLive();
  }
  function updateMonitorVisibility() { monitorActive = state.currentTab === 'monitor'; }
  function updateHwLive() {
    if (!hwStaticInited) return;
    const live = $('#hwLive'); if (!live) return;
    const memMB = perf.memMB || (performance.memory ? performance.memory.usedJSHeapSize / 1048576 : 0);
    const conn = navigator.connection || {};
    const cards = [
      ['FPS', perf.fps + ' FPS', 'requestAnimationFrame'],
      ['内存 · JS 堆', memMB ? memMB.toFixed(1) + ' MB' : 'N/A', performance.memory ? 'performance.memory' : '浏览器未开放'],
      ['电池', battery ? Math.round(battery.level * 100) + '%' : 'N/A', battery ? (battery.charging ? '充电中' : '使用中') : 'Battery API 不可用'],
      ['网络', navigator.onLine ? (conn.effectiveType || 'online') : '离线', conn.downlink ? ('≈' + conn.downlink + ' Mbps · RTT ' + (conn.rtt || '-') + 'ms') : '无网络/不支持'],
      ['运行时长', fmtTime((Date.now() - perf.bootTs) / 1000), '本次会话'],
      ['页面可见', document.hidden ? '后台' : '前台', '后台自动暂停采样'],
    ];
    live.innerHTML = cards.map(([t, v, s]) => `<div class="hw-card"><div class="t">${t}</div><div class="v">${escapeHtml(String(v))}</div><div class="s">${escapeHtml(String(s))}</div></div>`).join('');
    const st = $('#hwLiveStamp'); if (st) st.textContent = '1 Hz · ' + new Date().toLocaleTimeString('zh-CN', { hour12: false });
  }
  function initPerf() {
    beginFps();
    samplePerf();
    perf.timer = setInterval(() => { if (!document.hidden) { samplePerf(); if (state.currentTab === 'scan') drawRateChart(); } }, 1000);
  }

  /* =========================================================
     快捷工具
     ========================================================= */
  let wakeLock = null;
  function renderTools() {
    const grid = $('#toolGrid'); if (!grid || grid.dataset.ready) return;
    grid.dataset.ready = '1';
    const tools = [
      ['📳', '振动反馈', '调用设备振动马达（需设备支持）', async () => { if (navigator.vibrate) { navigator.vibrate([30, 50, 30]); toast('已触发振动反馈'); } else toast('当前浏览器不支持振动'); }],
      ['🔦', '屏幕常亮', 'Wake Lock 保持屏幕不熄灭', async () => {
        if (wakeLock) { try { await wakeLock.release(); } catch (e) { /* ignore */ } wakeLock = null; toast('已关闭屏幕常亮'); return; }
        if (navigator.wakeLock && navigator.wakeLock.request) { try { wakeLock = await navigator.wakeLock.request('screen'); toast('屏幕常亮已开启（切后台后自动释放）'); } catch (e) { toast('屏幕常亮不可用：' + (e.message || '被拒绝')); } }
        else toast('当前浏览器不支持 Wake Lock');
      }],
      ['⛶', '全屏沉浸', '切换浏览器全屏显示', async () => {
        try { if (document.fullscreenElement) await document.exitFullscreen(); else await document.documentElement.requestFullscreen(); toast(document.fullscreenElement ? '已进入全屏' : '已退出全屏'); } catch (e) { toast('全屏切换不可用'); }
      }],
      ['📋', '复制设备信息', '复制 UA / 屏幕 / 核心数到剪贴板', async () => {
        const txt = 'Jiahao OS Mobile · ' + navigator.userAgent + ' · ' + window.screen.width + 'x' + window.screen.height + ' · cores=' + navigator.hardwareConcurrency;
        try { await navigator.clipboard.writeText(txt); toast('设备信息已复制'); } catch (e) { toast('剪贴板不可用'); }
      }],
      ['🔔', '测试通知', '请求通知权限并发送一条测试通知', async () => {
        if (!('Notification' in window)) { toast('当前浏览器不支持通知'); return; }
        try {
          let perm = Notification.permission;
          if (perm === 'default') perm = await Notification.requestPermission();
          if (perm === 'granted') { new Notification('Jiahao OS', { body: '通知已开启 · 灵动岛与媒体控制可用', icon: 'assets/icons/icon-192.png' }); toast('已发送测试通知'); }
          else toast('通知权限未授予');
        } catch (e) { toast('通知不可用'); }
      }],
      ['🎬', '重播开场', '重新播放 掌纹 → 开机视频 → Logo 视频', async () => { navigate('scan'); replayIntro(); }],
      ['🧹', '重置本地数据', '清除设置、账户与扫描历史', async () => { if (confirm('确认重置本地数据并重新加载？')) { store.delAll(); location.reload(); } }],
      ['⬇', '添加到主屏', '安装为 PWA，离线可用', async () => { if (deferredPrompt) { deferredPrompt.prompt(); deferredPrompt = null; } else toast('请通过浏览器菜单「添加到主屏幕」'); }],
    ];
    grid.innerHTML = tools.map((t, i) => `<button class="card tool-card" data-i="${i}"><span class="tool-ic">${t[0]}</span><span class="tool-name">${t[1]}</span><span class="tool-desc">${t[2]}</span></button>`).join('');
    $$('.tool-card', grid).forEach((b) => b.addEventListener('click', () => { buzz(10); tools[Number(b.dataset.i)][3](); }));
  }

  /* =========================================================
     初始化
     ========================================================= */
  function init() {
    bgFx = new JO.BackgroundFx($('#bgFx'));
    document.body.classList.toggle('flex-mode', state.flex);
    if (bgFx) bgFx.set({ flex: state.flex, density: state.density });
    initNav();
    initAudio();
    initMvp();
    initLogin();
    initScan();
    initSettings();
    initPerf();
    initPwa();
    setDensity(state.density);
    applyFlex(state.flex, false);
    // 初始化静态图标区/颜色
    updateAccountChip();
    initIntro();
    // 桌面（非移动）可选：点击开始等由 pointerdown 处理
    document.addEventListener('visibilitychange', () => {
      if (bgFx) bgFx.set({ flex: state.flex, density: state.density });
      if (!document.hidden) { updateMusicUI(); updateMonitorVisibility(); }
    });
    // 调试接口（便于自动化验收）
    window.JOApp = {
      state, navigate, openLogin, submitLogin, openMvp, closeMvp, replayIntro,
      getScan: () => scan, startDemoScanDirect: () => { const ds = demoDataset(); window.__pendingDataset = ds; openTerminalGate(); },
      finishIntroForTest: skipIntroToMain, toggleMusicPlay, switchTrack, tickStocks,
      getStocks: () => stocks, showIsland
    };
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
  else init();
})(window.JO);
