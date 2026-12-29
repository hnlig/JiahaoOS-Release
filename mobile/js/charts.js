/* Jiahao OS Mobile - Canvas 绘制模块（纯 Canvas 2D，无第三方依赖） */
window.JO = window.JO || {};
(function (JO) {
  'use strict';

  const CY = '#22D3EE', MINT = '#34D399', AMBER = '#F59E0B', ROSE = '#FB7185', PINK = '#FF6EC8', VIOLET = '#8B5CF6', ICE = '#9FE8FF';

  function prep(canvas) {
    const dpr = Math.min(window.devicePixelRatio || 1, 2.5);
    const w = Math.max(10, canvas.clientWidth || canvas.parentElement && canvas.parentElement.clientWidth || 300);
    const h = Math.max(10, canvas.clientHeight || Number(canvas.getAttribute('height')) || 120);
    const pw = Math.round(w * dpr), ph = Math.round(h * dpr);
    if (canvas.width !== pw || canvas.height !== ph) { canvas.width = pw; canvas.height = ph; }
    const ctx = canvas.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, w, h);
    return { ctx, w, h };
  }
  JO.prepCanvas = prep;

  /* ---------- 面积曲线图 ---------- */
  JO.drawArea = function (canvas, data, color, opts) {
    if (!canvas) return;
    opts = opts || {};
    const { ctx, w, h } = prep(canvas);
    const padL = 2, padR = 2, padT = 8, padB = 4;
    const pts = (data && data.length) ? data : [];
    const max = opts.max != null ? opts.max : Math.max(1, ...pts) * 1.15;
    const min = opts.min != null ? opts.min : 0;
    ctx.strokeStyle = 'rgba(27,46,64,.75)'; ctx.lineWidth = 1;
    for (let i = 1; i <= 3; i++) {
      const y = padT + (h - padT - padB) * i / 4;
      ctx.beginPath(); ctx.moveTo(padL, y); ctx.lineTo(w - padR, y); ctx.stroke();
    }
    if (pts.length < 2) return;
    const cw = w - padL - padR, ch = h - padT - padB;
    const step = cw / Math.max(1, (opts.maxPoints || 60) - 1);
    const x0 = padL + cw - step * (pts.length - 1);
    const px = (i) => x0 + i * step;
    const py = (v) => padT + ch - Math.max(0, Math.min(1, (v - min) / (max - min))) * ch;
    const grad = ctx.createLinearGradient(0, padT, 0, h - padB);
    grad.addColorStop(0, color + '55'); grad.addColorStop(1, color + '00');
    ctx.beginPath(); ctx.moveTo(px(0), h - padB);
    ctx.lineTo(px(0), py(pts[0]));
    for (let i = 1; i < pts.length; i++) {
      const x = px(i), y = py(pts[i]), xp = px(i - 1), yp = py(pts[i - 1]);
      const mx = (xp + x) / 2;
      ctx.bezierCurveTo(mx, yp, mx, y, x, y);
    }
    ctx.lineTo(px(pts.length - 1), h - padB); ctx.closePath(); ctx.fillStyle = grad; ctx.fill();
    ctx.beginPath(); ctx.moveTo(px(0), py(pts[0]));
    for (let i = 1; i < pts.length; i++) {
      const x = px(i), y = py(pts[i]), xp = px(i - 1), yp = py(pts[i - 1]), mx = (xp + x) / 2;
      ctx.bezierCurveTo(mx, yp, mx, y, x, y);
    }
    ctx.strokeStyle = color; ctx.lineWidth = 1.8; ctx.lineJoin = 'round'; ctx.stroke();
    const lx = px(pts.length - 1), ly = py(pts[pts.length - 1]);
    ctx.fillStyle = color + '33'; ctx.beginPath(); ctx.arc(lx, ly, 6.5, 0, Math.PI * 2); ctx.fill();
    ctx.fillStyle = color; ctx.beginPath(); ctx.arc(lx, ly, 2.6, 0, Math.PI * 2); ctx.fill();
  };

  /* ---------- 环形图 ---------- */
  JO.drawDonut = function (canvas, items, centerText, subText) {
    if (!canvas) return;
    const { ctx, w, h } = prep(canvas);
    const cx = w / 2, cy = h / 2, R = Math.min(w, h) * 0.40, r = R * 0.62;
    ctx.lineWidth = R - r;
    ctx.strokeStyle = 'rgba(27,46,64,.65)';
    ctx.beginPath(); ctx.arc(cx, cy, (R + r) / 2, 0, Math.PI * 2); ctx.stroke();
    const total = (items || []).reduce((s, x) => s + x.value, 0);
    if (total > 0) {
      let a = -Math.PI / 2;
      const gap = 0.045;
      items.forEach((it) => {
        const span = (it.value / total) * Math.PI * 2;
        ctx.strokeStyle = it.color; ctx.lineCap = 'butt';
        ctx.beginPath(); ctx.arc(cx, cy, (R + r) / 2, a + gap / 2, a + Math.max(0.02, span - gap / 2)); ctx.stroke();
        a += span;
      });
    }
    ctx.fillStyle = '#E6F1F7'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
    ctx.font = '700 ' + Math.max(13, Math.min(18, w * 0.09)) + 'px "PingFang SC","Microsoft YaHei UI",sans-serif';
    ctx.fillText(centerText || '', cx, cy - 6);
    ctx.fillStyle = 'rgba(138,163,184,.9)';
    ctx.font = '10px "Cascadia Mono",Consolas,monospace';
    ctx.fillText(subText || '', cx, cy + 11);
  };

  /* ---------- K 线图 ---------- */
  JO.drawKLine = function (canvas, candles, opts) {
    if (!canvas) return;
    opts = opts || {};
    const { ctx, w, h } = prep(canvas);
    if (!candles || !candles.length) {
      ctx.fillStyle = '#4C6478'; ctx.font = '11px sans-serif'; ctx.textAlign = 'center'; ctx.fillText('暂无行情数据', w / 2, h / 2); return;
    }
    const visible = Math.max(8, Math.min(candles.length, opts.visibleCount || 36));
    const end = Math.max(visible, Math.min(candles.length, opts.endIndex || candles.length));
    const start = end - visible;
    const view = candles.slice(start, end);
    const ml = 6, mr = 44, mt = 6, mb = 18, volH = Math.max(22, h * 0.17);
    const priceTop = mt, priceBottom = h - mb - volH - 4, priceH = priceBottom - priceTop;
    const volTop = priceBottom + 4, volBottom = h - mb;
    const plotW = w - ml - mr;
    let hi = -Infinity, lo = Infinity, maxVol = 1;
    view.forEach((c, i) => {
      hi = Math.max(hi, c.h, c.ma5 || 0, c.ma10 || 0); lo = Math.min(lo, c.l, c.ma5 || 9e9, c.ma10 || 9e9); maxVol = Math.max(maxVol, c.v || 1);
    });
    const pad = (hi - lo || 1) * 0.08; hi += pad; lo -= pad;
    const yOf = (p) => priceTop + (1 - (p - lo) / (hi - lo)) * priceH;
    const slot = plotW / visible;
    const xOf = (i) => ml + (i + 0.5) * slot;

    ctx.strokeStyle = 'rgba(27,46,64,.8)'; ctx.lineWidth = 1; ctx.fillStyle = '#4C6478';
    ctx.font = '9px "Cascadia Mono",Consolas,monospace'; ctx.textAlign = 'left'; ctx.textBaseline = 'middle';
    for (let i = 0; i <= 4; i++) {
      const y = priceTop + priceH * i / 4;
      ctx.beginPath(); ctx.moveTo(ml, y); ctx.lineTo(w - mr, y); ctx.stroke();
      const p = hi - (hi - lo) * i / 4;
      ctx.fillStyle = '#607A90'; ctx.fillText(p.toFixed(2), w - mr + 4, y);
    }
    // 成交量
    ctx.strokeStyle = 'rgba(27,46,64,.6)'; ctx.beginPath(); ctx.moveTo(ml, volBottom); ctx.lineTo(w - mr, volBottom); ctx.stroke();
    // K 线与成交量
    view.forEach((c, i) => {
      const x = xOf(i), up = c.c >= c.o;
      const col = up ? ROSE : MINT;
      ctx.strokeStyle = col; ctx.fillStyle = col; ctx.lineWidth = 1.1;
      ctx.beginPath(); ctx.moveTo(x, yOf(c.h)); ctx.lineTo(x, yOf(c.l)); ctx.stroke();
      const bw = Math.max(2, slot * 0.62);
      const yo = yOf(c.o), yc = yOf(c.c);
      const top = Math.min(yo, yc), bh = Math.max(1.2, Math.abs(yc - yo));
      ctx.fillRect(x - bw / 2, top, bw, bh);
      const vh = Math.max(1, (c.v / maxVol) * (volBottom - volTop));
      ctx.globalAlpha = 0.55; ctx.fillRect(x - bw / 2, volBottom - vh, bw, vh); ctx.globalAlpha = 1;
    });
    // MA 线
    function maLine(key, color) {
      ctx.beginPath(); let started = false;
      view.forEach((c, i) => {
        if (!c[key]) return;
        const x = xOf(i), y = yOf(c[key]);
        if (!started) { ctx.moveTo(x, y); started = true; } else ctx.lineTo(x, y);
      });
      ctx.strokeStyle = color; ctx.lineWidth = 1.3; ctx.lineJoin = 'round'; ctx.stroke();
    }
    maLine('ma5', AMBER); maLine('ma10', CY);
    // 日期标签
    ctx.fillStyle = '#607A90'; ctx.textAlign = 'center'; ctx.textBaseline = 'top'; ctx.font = '9px "Cascadia Mono",Consolas,monospace';
    const lblStep = Math.max(1, Math.floor(visible / 4));
    for (let i = 0; i < view.length; i += lblStep) {
      const d = view[i].d || '';
      if (d) ctx.fillText(d, xOf(i), h - mb + 4);
    }
    // 十字线
    if (opts.crosshair != null && opts.crosshair >= start && opts.crosshair < end) {
      const ci = opts.crosshair - start, c = view[ci];
      const x = xOf(ci), y = yOf(c.c);
      ctx.save(); ctx.setLineDash([4, 4]); ctx.strokeStyle = 'rgba(230,241,247,.6)'; ctx.lineWidth = 1;
      ctx.beginPath(); ctx.moveTo(x, priceTop); ctx.lineTo(x, volBottom); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(ml, y); ctx.lineTo(w - mr, y); ctx.stroke();
      ctx.restore();
      const txt = c.c.toFixed(2);
      ctx.fillStyle = '#22D3EE'; ctx.fillRect(w - mr + 2, y - 9, mr - 6, 18);
      ctx.fillStyle = '#041018'; ctx.font = '700 10px "Cascadia Mono",Consolas,monospace'; ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
      ctx.fillText(txt, w - mr + 2 + (mr - 6) / 2, y + 0.5);
      ctx.fillStyle = 'rgba(6,12,20,.92)'; ctx.strokeStyle = 'rgba(34,211,238,.5)';
      const boxW = 158, boxX = Math.min(w - boxW - 4, Math.max(4, x - boxW / 2));
      ctx.fillRect(boxX, 4, boxW, 24); ctx.strokeRect(boxX + 0.5, 4.5, boxW - 1, 23);
      ctx.fillStyle = '#CFE3F2'; ctx.font = '9.5px "Cascadia Mono",Consolas,monospace'; ctx.textAlign = 'left'; ctx.textBaseline = 'middle';
      ctx.fillText(`开 ${c.o.toFixed(2)} 高 ${c.h.toFixed(2)} 低 ${c.l.toFixed(2)} 收 ${c.c.toFixed(2)}`, boxX + 6, 16.5);
    }
  };

  /* ---------- 频谱 / 示波 ---------- */
  JO.drawSpectrum = function (canvas, st) {
    if (!canvas) return;
    const { ctx, w, h } = prep(canvas);
    const bars = 22, t = st.time || 0, play = st.playing ? 1 : 0;
    const energy = st.playing ? (0.26 + 0.74 * Math.max(0, Math.min(1, st.level))) : 0.15;
    const slot = w / bars, bw = Math.max(2, slot * 0.58);
    for (let i = 0; i < bars; i++) {
      const band = i < 8 ? st.bass : (i < 15 ? st.mid : st.treble);
      const shape = 1 - Math.abs(i - (bars - 1) / 2) / (bars / 2) * 0.72;
      const osc = 0.5 + 0.5 * Math.sin(t * (2.4 + (i % 5) * 0.7) + i * 1.3);
      const osc2 = 0.5 + 0.5 * Math.sin(t * (1.2 + (i % 3) * 0.5) + i * 2.1);
      const amp = (0.28 + 0.72 * osc) * (0.45 + 0.55 * osc2);
      const bh = Math.max(2, Math.min(h - 8, amp * (0.42 + 0.58 * band) * shape * energy * h * 1.5));
      const x = i * slot + (slot - bw) / 2;
      const g = ctx.createLinearGradient(0, h - bh, 0, h);
      g.addColorStop(0, '#FB7185'); g.addColorStop(0.5, '#8B5CF6'); g.addColorStop(1, '#22D3EE');
      ctx.fillStyle = g; ctx.globalAlpha = play ? 0.92 : 0.5;
      ctx.fillRect(x, h - bh, bw, bh);
      ctx.globalAlpha = 1;
    }
    // 示波
    ctx.beginPath();
    const mid = h * 0.5, ampW = (st.playing ? (0.25 + 0.75 * st.level) : 0.12) * (0.35 + 0.65 * ((st.bass + st.mid + st.treble) / 3)) * h * 0.26;
    for (let i = 0; i <= 48; i++) {
      const nx = i / 48, x = nx * w, env = Math.sin(Math.PI * nx);
      const y = mid - env * ampW * (Math.sin(t * 3.1 + nx * 17) * 0.62 + Math.sin(t * 5.3 + nx * 31) * 0.3 + Math.sin(t * 1.7 + nx * 7) * 0.28);
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    }
    ctx.strokeStyle = 'rgba(103,232,249,.85)'; ctx.lineWidth = 1.2; ctx.stroke();
  };

  /* ---------- 掌纹解锁 Canvas 场景（竖屏原生动画） ---------- */
  class PalmScene {
    constructor(canvas, callbacks) {
      this.canvas = canvas;
      this.ctx = canvas.getContext('2d');
      this.cb = callbacks || {};
      this.mode = 'idle'; // idle | scanning | verified
      this.t0 = performance.now();
      this.scanStart = 0;
      this.verifiedAt = 0;
      this.running = false;
      this.last = 0;
      this._frame = this._frame.bind(this);
      this.resize = this.resize.bind(this);
      this.particles = [];
      this.stars = [];
      window.addEventListener('resize', this.resize);
      this.resize();
    }
    resize() {
      const dpr = Math.min(window.devicePixelRatio || 1, 2.5);
      const w = this.canvas.clientWidth || window.innerWidth, h = this.canvas.clientHeight || window.innerHeight;
      if (this.canvas.width !== Math.round(w * dpr) || this.canvas.height !== Math.round(h * dpr)) {
        this.canvas.width = Math.round(w * dpr); this.canvas.height = Math.round(h * dpr);
      }
      this.w = w; this.h = h; this.dpr = dpr;
      this.landscape = w > h * 1.15;
      const rnd = mulberry(20261227);
      this.particles = Array.from({ length: 76 }, () => {
        const octx = w * 0.5, octy = h * 0.43;
        return {
          ang: rnd() * Math.PI * 2, rad: Math.min(w, h) * (0.16 + rnd() * 0.52),
          spd: (0.12 + rnd() * 0.35) * (rnd() < 0.5 ? 1 : -1), size: 1 + rnd() * 2.4,
          phase: rnd() * 6.28, tw: 0.6 + rnd() * 2, cx: octx, cy: octy, drift: rnd() * 6.28
        };
      });
      this.stars = Array.from({ length: 18 }, () => ({
        x: rnd() * w, y: rnd() * h * 0.9, r: 2.2 + rnd() * 4, phase: rnd() * 6.28, sp: 0.6 + rnd() * 1.6
      }));
    }
    start() { if (this.running) return; this.running = true; this.last = 0; requestAnimationFrame(this._frame); }
    stop() { this.running = false; }
    beginScan() {
      if (this.mode === 'scanning') return false;
      this.mode = 'scanning';
      this.scanStart = performance.now();
      this.verifiedAt = 0;
      if (this.cb.onPhase) this.cb.onPhase('scanning');
      return true;
    }
    setVerified() {
      if (this.mode === 'verified') return;
      this.mode = 'verified';
      this.verifiedAt = performance.now();
      if (this.cb.onPhase) this.cb.onPhase('verified');
    }
    reset() { this.mode = 'idle'; this.t0 = performance.now(); this.scanStart = 0; this.verifiedAt = 0; }
    _frame(now) {
      if (!this.running) return;
      if (now - this.last < 28) { requestAnimationFrame(this._frame); return; }
      this.last = now;
      this.draw(now);
      requestAnimationFrame(this._frame);
    }
    draw(now) {
      const ctx = this.ctx, w = this.w, h = this.h, dpr = this.dpr;
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, w, h);
      const t = (now - this.t0) / 1000;
      const landscape = this.landscape;
      const cx = w * (landscape ? 0.46 : 0.5), cy = h * (landscape ? 0.54 : 0.43);
      const scale = landscape ? Math.min(w / 900, h / 505) : Math.min(w / 390, h / 760);
      // 扫描时间轴
      let scanP = 0, phase = this.mode, scanLineY = null, flash = 0;
      if (this.mode === 'scanning') {
        const st = (now - this.scanStart) / 1000;
        if (st < 1.25) { scanP = st / 1.25; scanLineY = cy + 118 * (scanP * 2 - 1); if (st > 0.78 && this._ph !== 'cross' && this.cb.onPhase) { this._ph = 'cross'; this.cb.onPhase('cross'); } }
        else if (st < 2.0) { scanP = 1; if (this._ph !== 'verify' && this.cb.onPhase) { this._ph = 'verify'; this.cb.onPhase('verify'); } }
        else if (st < 2.6) { const q = (st - 2.0) / 0.6; scanP = 1; scanLineY = cy + 118 * (1 - q * 2); }
        else { this.setVerified(); }
      }
      if (this.mode === 'verified') {
        const vt = (now - this.verifiedAt) / 1000;
        scanP = 1;
        flash = Math.max(0, 1 - vt / 0.5);
        phase = 'verified';
      }
      const verified = this.mode === 'verified';
      // 背景光晕
      const blobs = [[w * 0.28 + Math.sin(t * 0.35) * 22, h * 0.30, w * 0.55, 'rgba(34,211,238,.16)'],
        [w * 0.78 + Math.cos(t * 0.3) * 18, h * 0.50, w * 0.48, 'rgba(139,92,246,.14)'],
        [w * 0.42, h * 0.72 + Math.sin(t * 0.4) * 12, w * 0.5, verified ? 'rgba(52,211,153,.14)' : 'rgba(34,211,153,.10)']];
      blobs.forEach(([x, y, r, c]) => {
        const g = ctx.createRadialGradient(x, y, 0, x, y, r);
        g.addColorStop(0, c); g.addColorStop(1, 'rgba(0,0,0,0)');
        ctx.fillStyle = g; ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fill();
      });
      // 星芒
      this.stars.forEach((s) => {
        const tw = Math.pow(0.5 + 0.5 * Math.sin(t * s.sp + s.phase), 2);
        if (tw < 0.1) return;
        ctx.save(); ctx.globalAlpha = tw * 0.75; ctx.strokeStyle = 'rgba(159,232,255,.85)'; ctx.lineWidth = 0.9;
        const r = s.r * (0.6 + tw);
        ctx.beginPath(); ctx.moveTo(s.x - r * 1.8, s.y); ctx.lineTo(s.x + r * 1.8, s.y); ctx.moveTo(s.x, s.y - r * 1.8); ctx.lineTo(s.x, s.y + r * 1.8); ctx.stroke();
        ctx.fillStyle = 'rgba(230,250,255,.9)'; ctx.beginPath(); ctx.arc(s.x, s.y, 1.2, 0, 6.28); ctx.fill(); ctx.restore();
      });
      // 粒子（扫描/验证时向掌心汇聚）
      const conv = this.mode === 'idle' ? 0 : (this.mode === 'verified' ? 0.92 : Math.min(1, scanP));
      this.particles.forEach((p) => {
        const a = p.ang + t * p.spd * (1 - conv * 0.8);
        const rr = p.rad * (1 - conv * 0.62);
        const x = cx + Math.cos(a) * rr * 1.05 + Math.sin(t * 0.8 + p.drift) * 8;
        const y = cy + Math.sin(a) * rr * 1.15 + Math.cos(t * 0.7 + p.phase) * 8;
        const tw = 0.3 + 0.7 * (0.5 + 0.5 * Math.sin(t * p.tw + p.phase));
        const alpha = (this.mode === 'idle' ? 0.55 : 0.75) * tw;
        const col = verified ? '159,240,228' : (p.tw > 1.6 ? '255,158,219' : '103,232,249');
        ctx.fillStyle = `rgba(${col},${alpha.toFixed(3)})`;
        ctx.beginPath(); ctx.arc(x, y, p.size * (1 - conv * 0.35), 0, 6.28); ctx.fill();
        if (conv > 0.12) {
          ctx.strokeStyle = `rgba(${col},${(alpha * 0.5).toFixed(3)})`; ctx.lineWidth = 1;
          ctx.beginPath(); ctx.moveTo(x, y); ctx.lineTo(x + Math.cos(a) * (8 + conv * 22), y + Math.sin(a) * (8 + conv * 22)); ctx.stroke();
        }
      });
      // 主掌纹手
      ctx.save();
      ctx.translate(cx, cy);
      ctx.scale(scale, scale);
      const appear = Math.min(1, t / 0.7);
      this._drawHand(ctx, scale, t, appear, scanP, scanLineY != null ? (scanLineY - cy) / scale : null, verified, flash);
      ctx.restore();
      // 侧边紧凑验证点
      const padX = landscape ? w - 86 : w - 56, padY = landscape ? cy + 10 : cy + 96 * scale + 20;
      const pulse = 0.5 + 0.5 * Math.sin(t * 2.4);
      ctx.save();
      ctx.translate(padX, padY);
      ctx.strokeStyle = verified ? `rgba(159,240,228,${0.55 + 0.35 * pulse})` : `rgba(34,211,238,${0.45 + 0.35 * pulse})`;
      ctx.lineWidth = 1.4;
      ctx.beginPath(); ctx.arc(0, 0, 24 + pulse * 3, 0, 6.28); ctx.stroke();
      ctx.strokeStyle = 'rgba(52,211,153,.38)'; ctx.beginPath(); ctx.arc(0, 0, 31 + pulse * 4, 0, 6.28); ctx.stroke();
      ctx.save(); ctx.scale(0.24, 0.24); ctx.translate(0, -30);
      this._drawMiniHand(ctx, verified ? '#9FF0E4' : '#9FE8FF', 0.9);
      ctx.restore();
      ctx.fillStyle = verified ? 'rgba(159,240,228,.9)' : 'rgba(159,232,255,.72)';
      ctx.font = '9px "Cascadia Mono",Consolas,monospace'; ctx.textAlign = 'center';
      ctx.fillText('PA L M   P A D', 0, 47);
      ctx.restore();
      // 主掌纹与验证点的数据流连线
      ctx.save();
      const linkA = 0.35 + 0.3 * Math.sin(t * 2);
      const p0x = cx + 72 * scale, p0y = cy + 14 * scale, p1x = padX - (landscape ? 40 : 36), p1y = padY;
      ctx.strokeStyle = `rgba(159,232,255,${linkA})`; ctx.setLineDash([4, 5]); ctx.lineWidth = 1;
      ctx.beginPath(); ctx.moveTo(p0x, p0y); ctx.lineTo(p1x, p1y); ctx.stroke(); ctx.setLineDash([]);
      const lph = (t * 0.55) % 1;
      ctx.fillStyle = 'rgba(159,240,228,.95)';
      ctx.beginPath(); ctx.arc(p0x + (p1x - p0x) * lph, p0y + (p1y - p0y) * lph, 2.2, 0, 6.28); ctx.fill();
      ctx.restore();
      // 验证闪白
      if (flash > 0.01) { ctx.fillStyle = `rgba(159,240,228,${(flash * flash * 0.42).toFixed(3)})`; ctx.fillRect(0, 0, w, h); }
      // 外框 HUD 角标
      ctx.save(); ctx.strokeStyle = 'rgba(159,232,255,.35)'; ctx.lineWidth = 1; const m = 14, l = 16;
      [[m, m, 1, 1], [w - m, m, -1, 1], [m, h - m, 1, -1], [w - m, h - m, -1, -1]].forEach(([x, y, sx, sy]) => {
        ctx.beginPath(); ctx.moveTo(x + l * sx, y); ctx.lineTo(x, y); ctx.lineTo(x, y + l * sy); ctx.stroke();
      });
      ctx.restore();
    }
    _drawHand(ctx, scale, t, appear, scanP, scanLineOffY, verified, flash) {
      const colLine = verified ? '#9FF0E4' : '#BFEFFF';
      const glow = ctx.createRadialGradient(0, 10, 10, 0, 10, 165);
      glow.addColorStop(0, verified ? 'rgba(52,211,153,.20)' : 'rgba(34,211,238,.20)'); glow.addColorStop(1, 'rgba(0,0,0,0)');
      ctx.fillStyle = glow; ctx.beginPath(); ctx.arc(0, 10, 165, 0, 6.28); ctx.fill();
      // 手形轮廓
      const handPath = new Path2D();
      const caps = [
        [-42, -26, -58, -86, 26], [-13, -40, -17, -106, 27], [18, -38, 27, -100, 26], [47, -22, 65, -76, 23],
        [-52, 34, -98, 6, 29]
      ];
      ctx.save();
      ctx.translate(0, 26);
      ctx.lineCap = 'round'; ctx.lineJoin = 'round';
      // 掌心圆角矩形
      roundRect(ctx, -60, -22, 120, 134, 34);
      ctx.fillStyle = 'rgba(10,34,52,.72)'; ctx.fill();
      caps.forEach(([x1, y1, x2, y2, lw]) => {
        ctx.strokeStyle = 'rgba(10,34,52,.72)'; ctx.lineWidth = lw;
        ctx.beginPath(); ctx.moveTo(x1, y1); ctx.lineTo(x2, y2); ctx.stroke();
      });
      // 外发光描边
      ctx.save();
      ctx.shadowColor = verified ? 'rgba(52,211,153,.85)' : 'rgba(34,211,238,.85)'; ctx.shadowBlur = 16;
      ctx.strokeStyle = colLine; ctx.lineWidth = 2.2;
      roundRect(ctx, -60, -22, 120, 134, 34); ctx.stroke();
      caps.forEach(([x1, y1, x2, y2, lw]) => { ctx.lineWidth = lw; ctx.beginPath(); ctx.moveTo(x1, y1); ctx.lineTo(x2, y2); ctx.stroke(); });
      ctx.restore();
      // 脊线同心弧
      ctx.save();
      const handClip = new Path2D();
      roundRectPath(handClip, -60, -22, 120, 134, 34);
      caps.forEach(([x1, y1, x2, y2, lw]) => {
        const a = Math.atan2(y2 - y1, x2 - x1);
        handClip.moveTo(x1 + Math.cos(a + Math.PI / 2) * lw / 2, y1 + Math.sin(a + Math.PI / 2) * lw / 2);
        handClip.arc(x1, y1, lw / 2, a + Math.PI / 2, a - Math.PI / 2, true);
        handClip.arc(x2, y2, lw / 2, a - Math.PI / 2, a - 3 * Math.PI / 2, true);
        handClip.closePath();
      });
      ctx.clip(handClip);
      ctx.strokeStyle = verified ? 'rgba(159,240,228,.55)' : 'rgba(159,232,255,.42)'; ctx.lineWidth = 1;
      for (let r = 26; r <= 112; r += 13) {
        ctx.beginPath(); ctx.ellipse(0, 40, r * 0.82, r, 0, 0, 6.28); ctx.stroke();
      }
      // 扫描带
      if (scanLineOffY != null && scanP > 0) {
        const gy = ctx.createLinearGradient(0, scanLineOffY - 46, 0, scanLineOffY + 12);
        gy.addColorStop(0, 'rgba(34,211,238,0)'); gy.addColorStop(0.8, 'rgba(34,211,238,.38)'); gy.addColorStop(1, 'rgba(159,232,255,.85)');
        ctx.fillStyle = gy; ctx.fillRect(-110, scanLineOffY - 48, 220, 58);
        ctx.strokeStyle = '#E6FBFF'; ctx.lineWidth = 2.2; ctx.shadowColor = '#22D3EE'; ctx.shadowBlur = 14;
        ctx.beginPath(); ctx.moveTo(-92, scanLineOffY); ctx.lineTo(96, scanLineOffY); ctx.stroke();
      }
      // 掌纹 4 条主线（随扫描/验证进度逐条点亮）
      const lines = [
        { pts: [[-50, 6], [-14, -8], [22, 8], [54, 4]], at: 0.12 },
        { pts: [[-46, 38], [-8, 26], [20, 40], [50, 34]], at: 0.34 },
        { pts: [[-48, 68], [-24, 44], [2, 70], [34, 98]], at: 0.56 },
        { pts: [[6, 96], [10, 58], [16, 26], [22, 2]], at: 0.78 }
      ];
      const prog = verified ? 1 : scanP;
      lines.forEach((ln, idx) => {
        const lp = Math.max(0, Math.min(1, (prog - ln.at) / 0.22));
        if (lp <= 0) return;
        const path = new Path2D();
        path.moveTo(ln.pts[0][0], ln.pts[0][1]);
        path.bezierCurveTo(ln.pts[1][0], ln.pts[1][1], ln.pts[2][0], ln.pts[2][1], ln.pts[3][0], ln.pts[3][1]);
        ctx.save();
        ctx.strokeStyle = verified ? '#9FF0E4' : (idx % 2 ? '#FF9EDB' : '#9FE8FF');
        ctx.lineWidth = 2.4; ctx.lineCap = 'round';
        ctx.shadowColor = ctx.strokeStyle; ctx.shadowBlur = 9;
        ctx.setLineDash([120 * lp, 120]);
        ctx.stroke(path);
        ctx.restore();
      });
      ctx.restore(); // clip restore
      // 指尖/掌缘亮点粒子
      ctx.save();
      ctx.fillStyle = verified ? 'rgba(159,240,228,.95)' : 'rgba(159,232,255,.8)';
      const dots = [[-17, -132], [27, -126], [-58, -112], [65, -98], [-97, 2]];
      dots.forEach(([x, y], i) => {
        const tw = 0.5 + 0.5 * Math.sin(t * 2.2 + i * 1.4);
        ctx.globalAlpha = (0.35 + 0.55 * tw) * appear;
        ctx.beginPath(); ctx.arc(x, y, 2.4 + tw * 1.2, 0, 6.28); ctx.fill();
      });
      ctx.restore();
      // 扫描线外的横向光线（掌外）
      if (scanLineOffY != null && scanP > 0) {
        ctx.save();
        const g = ctx.createLinearGradient(-200, 0, 200, 0);
        g.addColorStop(0, 'rgba(34,211,238,0)'); g.addColorStop(0.5, 'rgba(34,211,238,.65)'); g.addColorStop(1, 'rgba(34,211,238,0)');
        ctx.strokeStyle = g; ctx.lineWidth = 1.5;
        ctx.beginPath(); ctx.moveTo(-200, scanLineOffY); ctx.lineTo(200, scanLineOffY); ctx.stroke();
        ctx.restore();
      }
      // 验证扩散环
      if (verified && typeof flash === 'number') {
        const vt = Math.max(0, (performance.now() - this.verifiedAt) / 1000);
        [0, 0.16].forEach((d, i) => {
          const q = (vt - d) / 0.7;
          if (q <= 0 || q >= 1) return;
          ctx.save(); ctx.globalAlpha = (1 - q) * 0.85;
          ctx.strokeStyle = i === 0 ? '#9FF0E4' : '#67E8F9'; ctx.lineWidth = 2.4;
          ctx.beginPath(); ctx.arc(0, 26, 80 + 190 * (1 - Math.pow(1 - q, 2)), 0, 6.28); ctx.stroke(); ctx.restore();
        });
      }
      ctx.restore(); // translate
    }
    _drawMiniHand(ctx, color, alpha) {
      ctx.save(); ctx.globalAlpha = alpha; ctx.strokeStyle = color; ctx.lineWidth = 2.4; ctx.lineCap = 'round';
      roundRect(ctx, -60, -22, 120, 134, 34); ctx.stroke();
      const caps = [[-42, -26, -58, -86, 26], [-13, -40, -17, -106, 27], [18, -38, 27, -100, 26], [47, -22, 65, -76, 23], [-52, 34, -98, 6, 29]];
      caps.forEach(([x1, y1, x2, y2, lw]) => { ctx.lineWidth = lw; ctx.beginPath(); ctx.moveTo(x1, y1); ctx.lineTo(x2, y2); ctx.stroke(); });
      ctx.lineWidth = 3; ctx.beginPath(); ctx.moveTo(-40, 8); ctx.quadraticCurveTo(0, -6, 46, 8); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(-38, 40); ctx.quadraticCurveTo(0, 28, 44, 42); ctx.stroke();
      ctx.beginPath(); ctx.moveTo(-42, 70); ctx.quadraticCurveTo(-14, 42, 20, 78); ctx.stroke();
      ctx.restore();
    }
  }
  JO.PalmScene = PalmScene;

  function roundRect(ctx, x, y, w, h, r) {
    roundRectPath(ctx, x, y, w, h, r);
  }
  function roundRectPath(ctx, x, y, w, h, r) {
    ctx.moveTo(x + r, y); ctx.lineTo(x + w - r, y); ctx.quadraticCurveTo(x + w, y, x + w, y + r);
    ctx.lineTo(x + w, y + h - r); ctx.quadraticCurveTo(x + w, y + h, x + w - r, y + h);
    ctx.lineTo(x + r, y + h); ctx.quadraticCurveTo(x, y + h, x, y + h - r);
    ctx.lineTo(x, y + r); ctx.quadraticCurveTo(x, y, x + r, y);
  }
  function mulberry(a) {
    return function () {
      a |= 0; a = (a + 0x6D2B79F5) | 0;
      let t = Math.imul(a ^ (a >>> 15), 1 | a);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }
  JO.mulberry = mulberry;

  /* ---------- 背景代码雨 + 粒子 ---------- */
  class BackgroundFx {
    constructor(canvas) {
      this.canvas = canvas; this.ctx = canvas.getContext('2d');
      this.density = 3; this.flex = true; this.running = false; this.last = 0; this.t = 0;
      this.columns = []; this.particles = [];
      this.tokens = ['01', '10', '{}', '[]', '=>', '::', '0x', 'SYS', 'OK', 'NTFS', 'SCAN', '0F', 'FF', '//', '<>', '&&', '#', 'A7', '3E', 'C:', 'EOF'];
      this._frame = this._frame.bind(this);
      this.resize = this.resize.bind(this);
      window.addEventListener('resize', () => { clearTimeout(this._rt); this._rt = setTimeout(this.resize, 120); });
      this.resize();
    }
    resize() {
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      const w = this.canvas.clientWidth || window.innerWidth, h = this.canvas.clientHeight || window.innerHeight;
      if (this.canvas.width !== Math.round(w * dpr)) this.canvas.width = Math.round(w * dpr);
      if (this.canvas.height !== Math.round(h * dpr)) this.canvas.height = Math.round(h * dpr);
      this.w = w; this.h = h; this.dpr = dpr;
      this.colW = 28; this.rowH = 20;
      const rnd = mulberry(20261222 + 7);
      const cols = Math.ceil(w / this.colW);
      this.columns = Array.from({ length: cols }, (_, i) => ({
        x: i * this.colW + this.colW / 2, y: rnd() * h, sp: 28 + rnd() * 52, len: 4 + Math.floor(rnd() * 5), ph: Math.floor(rnd() * 20)
      }));
      const pn = Math.round(Math.min(this.flex ? 30 : 18, w * h / 24000));
      this.particles = Array.from({ length: pn }, () => ({ x: rnd() * w, y: rnd() * h, vx: (rnd() - 0.5) * 16, vy: (rnd() - 0.5) * 16, r: 1 + rnd() * 1.8 }));
    }
    set(opts) { if (opts.density != null) this.density = opts.density; if (opts.flex != null) this.flex = opts.flex; this.resize(); this.updateRunning(); }
    updateRunning() {
      const on = this.density > 0 && !document.hidden;
      if (on && !this.running) { this.running = true; this.last = 0; requestAnimationFrame(this._frame); }
      if (!on) this.running = false;
      this.canvas.style.opacity = this.density === 0 ? '0' : (this.density === 1 ? '0.55' : '0.9');
    }
    _frame(now) {
      if (!this.running) return;
      if (document.hidden || this.density === 0) { this.running = false; return; }
      if (now - this.last < 34) { requestAnimationFrame(this._frame); return; }
      const dt = Math.min(0.1, (now - (this.last || now)) / 1000); this.last = now; this.t += dt;
      this.draw(dt);
      requestAnimationFrame(this._frame);
    }
    draw(dt) {
      const ctx = this.ctx, w = this.w, h = this.h, dpr = this.dpr;
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, w, h);
      const dens = this.density, flex = this.flex;
      const activeCols = Math.ceil(this.columns.length * [0, 0.4, 0.7, 0.86][dens]);
      ctx.font = '10px "Cascadia Mono",Consolas,monospace'; ctx.textAlign = 'center'; ctx.textBaseline = 'top';
      for (let i = 0; i < activeCols; i++) {
        const c = this.columns[i];
        c.y += c.sp * dt * (flex ? 1.12 : 1);
        if (c.y - c.len * this.rowH > h) { c.y = -this.rowH * (2 + Math.random() * 6); c.sp = 28 + Math.random() * 52; c.len = 4 + Math.floor(Math.random() * 5); }
        for (let k = 0; k < c.len; k++) {
          const y = c.y - k * this.rowH;
          if (y < -this.rowH || y > h) continue;
          const alpha = (0.04 + 0.24 * (1 - k / c.len)) * (dens === 1 ? 0.7 : 1);
          ctx.fillStyle = k === 0 ? `rgba(159,232,255,${(alpha * 1.6).toFixed(3)})` : `rgba(52,211,153,${alpha.toFixed(3)})`;
          ctx.fillText(this.tokens[(c.ph + k * 3 + Math.floor(c.y / 10)) % this.tokens.length], c.x, y);
        }
      }
      // 粒子 + 连线
      const pn = Math.round(this.particles.length * [0, 0.5, 0.8, 1][dens]);
      for (let i = 0; i < pn; i++) {
        const p = this.particles[i];
        p.x += p.vx * dt; p.y += p.vy * dt;
        if (p.x < 0 || p.x > w) p.vx = -p.vx;
        if (p.y < 0 || p.y > h) p.vy = -p.vy;
        ctx.fillStyle = flex ? 'rgba(255,110,200,.4)' : 'rgba(34,211,238,.4)';
        ctx.beginPath(); ctx.arc(p.x, p.y, p.r, 0, 6.28); ctx.fill();
      }
      ctx.lineWidth = 0.7;
      for (let i = 0; i < pn; i++) {
        for (let j = i + 1; j < pn; j++) {
          const a = this.particles[i], b = this.particles[j], dx = a.x - b.x, dy = a.y - b.y, d2 = dx * dx + dy * dy;
          if (d2 < 12000) {
            ctx.strokeStyle = flex ? `rgba(255,110,200,${(0.16 * (1 - d2 / 12000)).toFixed(3)})` : `rgba(34,211,238,${(0.16 * (1 - d2 / 12000)).toFixed(3)})`;
            ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke();
          }
        }
      }
    }
  }
  JO.BackgroundFx = BackgroundFx;
})(window.JO);
