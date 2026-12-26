// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0
//
// The plan (recorded path) on the map, as AgOpenGPS with the AutoRouter shows it: the pass being
// driven yellow, the next one white, the turns coloured, the numbers of the passes, the small map
// of the plan and the mark where a drive starts. A long press on a number drives from that pass.

const PlanMap = (() => {
  const cv = document.getElementById('plan-ov'), g = cv.getContext('2d');
  const mini = document.getElementById('minimap');
  const PASS_KEEP_OUT = ['statusbar', 'planbar', 'leftnav', 'pathbar', 'rightnav', 'simbar', 'sectionbar', 'bottomnav', 'sim-launch',
    'campad', 'rollgauge', 'clock', 'bn-hide', 'toast'];
  const HOLD_MS = 600, MARK_MS = 20000;

  // ---- the plan: its points, runs and lengths ----
  let plan = null, planOf = null, planKey = '';
  function hueColor(h) {
    const c = k => { const x = (k + h / 30) % 12; return Math.round(255 * (0.6 - 0.3 * Math.max(-1, Math.min(x - 3, 9 - x, 1)))); };
    return `rgb(${c(0)},${c(8)},${c(4)})`;
  }
  function current() {
    const routes = scene && scene.hasField && scene.recordedPaths, r = recPath;
    if (!routes || !routes.length || !r || r.isRecording || !r.passes) return null;
    const pts = routes[routes.length - 1], last = r.passes[r.passes.length - 1];
    if (pts.length < 2 || (last && last.end >= pts.length)) return null; // the two frames are of different plans
    const key = r.passes.length + ':' + (last ? last.end : 0);
    if (plan && planOf === pts && planKey === key) return plan;
    planOf = pts; planKey = key;
    const runs = [], length = new Float64Array(pts.length);
    for (let i = 1; i < pts.length; i++) length[i] = length[i - 1] + Math.hypot(pts[i].e - pts[i - 1].e, pts[i].n - pts[i - 1].n);
    let at = 0, turn = 0, number = 0;
    const gap = (from, to) => {
      if (to <= from) return;
      // Every turn its own colour: hues by the golden angle, without yellow and light blue.
      let hue = (turn++ * 137.508) % 360;
      if (hue > 40 && hue < 75) hue += 40;
      if (hue > 185 && hue < 215) hue += 30;
      runs.push({ from, to, turn: true, color: hueColor(hue), line: pts.slice(from, to + 1) });
    };
    for (const p of r.passes) {
      gap(at, p.start);
      runs.push({ from: p.start, to: p.end, headland: p.headland, number: p.headland ? 0 : ++number, line: pts.slice(p.start, p.end + 1) });
      at = p.end;
    }
    gap(at, pts.length - 1);
    plan = { pts, runs, passes: runs.filter(x => x.number), length, total: length[pts.length - 1] };
    miniDirty = true;
    return plan;
  }
  const index = () => Math.max(0, Math.min(plan.pts.length - 1, recPath.planIndex));
  // The pass being driven (or driven first), as an index in plan.passes; -1 = none is left.
  const currentPass = () => { const i = index(); return plan.passes.findIndex(p => p.to >= i); };

  // ---- the route on the map ----
  const paints = {};
  function paint(color, width) {
    const k = color + width;
    if (paints[k]) return paints[k];
    const p = new CK.Paint();
    p.setStyle(CK.PaintStyle.Stroke); p.setAntiAlias(true); p.setStrokeWidth(width);
    p.setStrokeJoin(CK.StrokeJoin.Round); p.setColor(ckColor(color));
    return paints[k] = p;
  }
  function draw(canvas) {
    const routes = scene.recordedPaths || [], p = current();
    for (let i = 0; i < routes.length - (p ? 1 : 0); i++) strokeFixedPtsSk(canvas, routes[i], false, SKP.recPath);
    if (!p) return;
    const at = currentPass(), now = p.passes[at], next = at >= 0 ? p.passes[at + 1] : null;
    for (const r of p.runs) {
      if (r === now || r === next) continue;
      const toNext = r.turn && now && next && r.from >= now.to && r.to <= next.from;
      strokeFixedPtsSk(canvas, r.line, false, toNext ? paint('rgb(153,230,255)', 3) : r.turn ? paint(r.color, 2) : paint('rgb(140,145,153)', 1.5));
    }
    if (next) strokeFixedPtsSk(canvas, next.line, false, paint('#ffffff', 3.5));
    if (now) strokeFixedPtsSk(canvas, now.line, false, paint('rgb(250,235,117)', 3.5));
  }

  // ---- the numbers of the passes ----
  let places = [], placesAt = 0, rowIndex = -1, rowIsColumn = false, keepOut = [], keepOutAt = 0;
  function freeOf(x, y) {
    if (x < 14 || x > vw - 14 || y < 14 || y > vh - 14) return false;
    for (const b of keepOut) if (x > b.l && x < b.r && y > b.t && y < b.b) return false;
    return true;
  }
  function measureKeepOut(now) {
    if (now - keepOutAt < 400) return;
    keepOutAt = now; keepOut = [];
    for (const id of PASS_KEEP_OUT) {
      const el = document.getElementById(id);
      const b = el && zoomRect(el);
      if (b && b.width > 0) keepOut.push({ l: b.left - mapL - 14, r: b.right - mapL + 14, t: b.top - 13, b: b.bottom + 13 });
    }
  }
  const see = p => pw(p.e, p.n) < 1 ? null : w2s(p.e, p.n);
  // 25 m straight on from b, coming from a.
  function runOn(a, b) {
    const l = Math.max(0.01, Math.hypot(b.e - a.e, b.n - a.n));
    return { e: b.e + (b.e - a.e) / l * 25, n: b.n + (b.n - a.n) / l * 25 };
  }
  function lineOf(pass) { // few points, and the pass run straight on at both ends
    if (!pass.ext) { const d = drawnPts(pass.line), n = d.length; pass.ext = n < 2 ? d : [runOn(d[1], d[0]), ...d, runOn(d[n - 2], d[n - 1])]; }
    return pass.ext;
  }
  // Where a pass crosses the row y = at (a column: x = at): the other coordinate, nearest to "near".
  function crossing(px, at, column, near, withEnds) {
    let best = NaN;
    const a = column ? 0 : 1, skip = withEnds ? 0 : 1;
    for (let k = skip; k + 1 < px.length - skip; k++) {
      const p = px[k], q = px[k + 1];
      if (!p || !q || (p[a] > at) === (q[a] > at)) continue;
      const o = p[1 - a] + (q[1 - a] - p[1 - a]) * (at - p[a]) / (q[a] - p[a]);
      if (!isNaN(best) && Math.abs(o - near) >= Math.abs(best - near)) continue;
      if (column ? freeOf(at, o) : freeOf(o, at)) best = o;
    }
    return best;
  }
  // Does the tractor point along the pass, within 15 degrees either way?
  function isAlong(pass, i, heading) {
    const a = Math.max(pass.from, Math.min(pass.to - 1, i)), p = plan.pts[a], q = plan.pts[Math.min(pass.to, a + 5)];
    const l = Math.hypot(p.e - q.e, p.n - q.n);
    return l < 0.01 || Math.abs((q.e - p.e) * Math.sin(heading) + (q.n - p.n) * Math.cos(heading)) > 0.966 * l;
  }
  // The end of a pass on the side of the field where the tractor is; null while it drives along one.
  function fieldEnd(i, rp) {
    const pts = plan.pts, driving = recPath.isPlaying, runs = plan.runs.filter(r => !r.turn), k = runs.findIndex(r => r.to >= i);
    let pass = null, atStart = true;
    if (k >= 0 && runs[k].number) {
      pass = runs[k];
      if (driving && i < pass.from) { if (k > 0 && runs[k - 1].number) { pass = runs[k - 1]; atStart = false; } }
      else if (isAlong(pass, i, rp.heading)) return null;
      else if (driving) atStart = i - pass.from < pass.to - i;
    } else {
      let nearest = Infinity;
      for (const p of plan.passes) for (const s of [true, false]) {
        const at = pts[s ? p.from : p.to], d = Math.hypot(at.e - rp.e, at.n - rp.n);
        if (d < nearest) { nearest = d; pass = p; atStart = s; }
      }
      if (!pass) return null;
    }
    return { end: pts[atStart ? pass.from : pass.to], before: pts[atStart ? Math.min(pass.to, pass.from + 10) : Math.max(pass.from, pass.to - 10)] };
  }
  const median = a => { a.sort((x, y) => x - y); return a[a.length >> 1]; };
  // In a turn: the straight line beside the headland that the numbers stand on.
  function turnLine(i, rp) {
    const f = fieldEnd(i, rp);
    if (!f) return null;
    const end = f.end, l = Math.hypot(end.e - f.before.e, end.n - f.before.n);
    if (l < 0.1) return null;
    const ue = (end.e - f.before.e) / l, un = (end.n - f.before.n) / l, ve = -un, vn = ue;
    const out = p => (p.e - end.e) * ue + (p.n - end.n) * un, across = p => (p.e - end.e) * ve + (p.n - end.n) * vn;
    const hl = scene.headland || [], ends = [];
    let shortest = Infinity;
    for (const pass of plan.passes) {
      const a = plan.pts[pass.from], b = plan.pts[pass.to], ya = out(a), yb = out(b), x = across(ya > yb ? a : b);
      let y = Math.max(ya, yb);
      if (Math.abs(x) > 60 || Math.abs(y) > 60) continue;
      let far = 25; const own = y;
      for (let k = 0; k < hl.length; k++) {
        const p = hl[k], q = hl[(k + 1) % hl.length], xa = across(p) - x, xb = across(q) - x;
        if ((xa > 0) === (xb > 0)) continue;
        const at = out(p) + (out(q) - out(p)) * xa / (xa - xb);
        if (Math.abs(at - own) < far) { far = Math.abs(at - own); y = at; }
      }
      ends.push([x, y]); shortest = Math.min(shortest, Math.abs(ya - yb));
    }
    const slopes = [];
    for (let k = 0; k < ends.length; k++) for (let m = k + 1; m < ends.length; m++)
      if (Math.abs(ends[m][0] - ends[k][0]) > 0.5) slopes.push((ends[m][1] - ends[k][1]) / (ends[m][0] - ends[k][0]));
    if (!slopes.length) return null;
    const slope = Math.max(-1.5, Math.min(1.5, median(slopes)));
    const near = o => { const a = see(o), b = see({ e: o.e - ue, n: o.n - un }); return a && b ? Math.hypot(a[0] - b[0], a[1] - b[1]) : 0; };
    const pixels = Math.max(0.5, near(end) || near(rp));
    const along = median(ends.map(p => p[1] - slope * p[0])) - Math.min(18 / pixels, Math.max(1, shortest * 0.4));
    return { o: { e: end.e + ue * along, n: end.n + un * along }, d: { e: ve + ue * slope, n: vn + un * slope }, in: { e: -ue / pixels, n: -un / pixels } };
  }

  function placeNumbers(rp) {
    const passes = [];
    for (const p of plan.passes) {
      const px = lineOf(p).map(see);
      if (px.length > 1) passes.push({ p, px });
    }
    if (!passes.length) { rowIndex = -1; return []; }
    const i = index(), at = currentPass(), tr0 = see(rp) || [vw / 2, vh * 0.75], tx = tr0[0], ty = tr0[1];
    const onTractor = q => Math.abs(q.x - tx) < 35 && q.y > ty - 75 && q.y < ty + 45;
    let out = [], line = turnLine(i, rp);
    for (let go = 0; line && go < 3; go++) {
      out = [];
      if (go) { const s = go === 1 ? 100 : -100; line = { o: { e: rp.e + line.in.e * s, n: rp.n + line.in.n * s }, d: { e: -line.in.n, n: line.in.e }, in: line.in }; }
      const side = p => (p.e - line.o.e) * line.d.n - (p.n - line.o.n) * line.d.e;
      for (const q of passes) {
        const w = lineOf(q.p);
        for (let k = 0; k + 1 < w.length; k++) {
          const a = side(w[k]), b = side(w[k + 1]);
          if ((a > 0) === (b > 0)) continue;
          const t = a / (a - b), s = see({ e: w[k].e + (w[k + 1].e - w[k].e) * t, n: w[k].n + (w[k + 1].n - w[k].n) * t });
          if (!s || !freeOf(s[0], s[1])) continue;
          out.push({ n: q.p.number, x: s[0], y: s[1] });
          break;
        }
      }
      if (out.filter(q => !onTractor(q)).length >= Math.min(2, passes.length)) break;
    }
    out = out.filter(q => !onTractor(q));
    if (out.length < Math.min(2, passes.length)) {
      out = [];
      // The level row that meets the most passes, in front of the tractor; last frame's row stays unless
      // another is clearly better. A column where the passes lie across the screen.
      let best = -Infinity, bestRow = -1, column = false;
      const STEP = 14;
      for (const c of [false, true]) for (let r = 0; 20 + r * STEP < (c ? vw : vh) - 14; r++) {
        const y = 20 + r * STEP;
        if (!c && y > ty - 80 && y < ty + 45) continue;
        let count = 0;
        for (const q of passes) if (!isNaN(crossing(q.px, y, c, c ? ty : tx, false))) count++;
        if (!count) continue;
        let value = count * 10 - (c ? 25 + Math.abs(y - tx) * 0.004 : (y > ty ? 35 : 0) + r * 0.06);
        if (r === rowIndex && c === rowIsColumn) value += 12;
        if (value > best) { best = value; bestRow = r; column = c; }
      }
      rowIndex = bestRow; rowIsColumn = column;
      if (bestRow < 0) return [];
      const y = 20 + bestRow * STEP;
      for (const q of passes) {
        let o = crossing(q.px, y, column, column ? ty : tx, false);
        if (isNaN(o)) o = crossing(q.px, y, column, column ? ty : tx, true);
        if (!isNaN(o)) out.push({ n: q.p.number, x: column ? y : o, y: column ? o : y });
      }
    }
    // The pass being driven and the coming ones first; what then has no room is left out.
    const now = at >= 0 ? plan.passes[at].number : Infinity;
    out.sort((a, b) => (a.n < now) - (b.n < now) || (a.n < now ? b.n - a.n : a.n - b.n));
    const kept = [];
    for (const q of out) {
      q.w = Math.max(24, String(q.n).length * 11 + 9); q.h = 23; q.state = q.n === now ? 0 : q.n > now ? 1 : 2;
      if (!kept.some(o => Math.abs(o.x - q.x) < (o.w + q.w) / 2 && Math.abs(o.y - q.y) < 23)) kept.push(q);
    }
    return kept;
  }
  const PLATE = ['rgb(250,235,117)', '#ffffff', 'rgb(150,155,163)'];
  function drawNumbers() {
    g.textAlign = 'center'; g.textBaseline = 'middle'; g.font = '600 16px system-ui, sans-serif';
    for (const q of places) {
      g.shadowColor = 'rgba(0,0,0,0.75)'; g.shadowBlur = 7;
      g.fillStyle = held && held.n === q.n ? '#2f8f46' : 'rgba(14,18,26,0.82)';
      g.beginPath(); g.roundRect(q.x - q.w / 2, q.y - q.h / 2, q.w, q.h, q.h / 2); g.fill();
      g.shadowBlur = 0;
      g.fillStyle = PLATE[q.state]; g.fillText(String(q.n), q.x, q.y + 1);
    }
  }

  // ---- the mark where the drive starts ----
  let mark = null;
  function drawMark(rp) {
    if (!mark) return;
    if (performance.now() > mark.until || recPath.isPlaying) { mark = null; return; }
    const m = see(mark), t = see(rp);
    if (!m) return;
    if (t) {
      g.strokeStyle = '#ff4fa3'; g.lineWidth = 3; g.setLineDash([9, 7]);
      g.beginPath(); g.moveTo(t[0], t[1]); g.lineTo(m[0], m[1]); g.stroke(); g.setLineDash([]);
    }
    const a = see({ e: mark.e + Math.sin(mark.h) * 3, n: mark.n + Math.cos(mark.h) * 3 });
    g.shadowColor = '#000'; g.shadowBlur = 6; g.fillStyle = '#39d353';
    g.beginPath(); g.arc(m[0], m[1], 12, 0, 7); g.fill(); g.shadowBlur = 0;
    if (!a) return;
    g.save(); g.translate(m[0], m[1]); g.rotate(Math.atan2(a[1] - m[1], a[0] - m[0]));
    g.fillStyle = '#fff'; g.beginPath(); g.moveTo(8, 0); g.lineTo(-5, -6); g.lineTo(-5, 6); g.fill(); g.restore();
  }
  async function showStart() {
    const s = await startOf(0), rp = renderPose();
    if (!s || !rp) return;
    mark = { e: s.e, n: s.n, h: s.h, until: performance.now() + MARK_MS };
    const m = Math.round(Math.hypot(s.e - rp.e, s.n - rp.n));
    showToast(s.pass ? tr('The drive starts at pass {n}, {m} m from the tractor', { n: s.pass, m }) : tr('The drive starts {m} m from the tractor', { m }));
  }

  // ---- the small map of the plan ----
  let miniDirty = true, miniAt = 0;
  function drawMini(now, rp) {
    const show = !!plan && !!rp && !document.body.classList.contains('menu-open');
    mini.classList.toggle('open', show);
    if (!show || (!miniDirty && now - miniAt < 1000)) return;
    miniAt = now; miniDirty = false;
    const W = 150, H = 130, c = mini.getContext('2d');
    if (mini.height !== H * 2) { mini.width = W * 2; mini.height = H * 2; }
    c.setTransform(2, 0, 0, 2, 0, 0); c.clearRect(0, 0, W, H);
    const all = scene.boundaries[0] || plan.pts;
    let e0 = Infinity, e1 = -Infinity, n0 = Infinity, n1 = -Infinity;
    for (const p of all) { e0 = Math.min(e0, p.e); e1 = Math.max(e1, p.e); n0 = Math.min(n0, p.n); n1 = Math.max(n1, p.n); }
    const k = Math.min((W - 14) / Math.max(1, e1 - e0), (H - 14) / Math.max(1, n1 - n0));
    const X = p => W / 2 + (p.e - (e0 + e1) / 2) * k, Y = p => H / 2 - (p.n - (n0 + n1) / 2) * k;
    const line = (pts, color, w, close) => {
      c.strokeStyle = color; c.lineWidth = w; c.beginPath();
      pts.forEach((p, i) => i ? c.lineTo(X(p), Y(p)) : c.moveTo(X(p), Y(p)));
      if (close) c.closePath(); c.stroke();
    };
    for (const b of scene.boundaries) line(drawnPts(b), '#ff8c5a', 1.5, true);
    const i = index(), at = currentPass();
    for (const r of plan.runs) if (!r.turn) line(drawnPts(r.line), r.to < i ? '#4fae5c' : 'rgba(170,180,195,0.6)', 1);
    if (at >= 0) line(drawnPts(plan.passes[at].line), '#faeb75', 2);
    c.save(); c.translate(X(rp), Y(rp)); c.rotate(rp.heading); c.fillStyle = '#fff'; c.strokeStyle = '#000';
    c.beginPath(); c.moveTo(0, -7); c.lineTo(5, 6); c.lineTo(-5, 6); c.closePath(); c.fill(); c.stroke(); c.restore();
  }

  // ---- every frame ----
  function render(rp) {
    const now = performance.now();
    const w = Math.round(vw * dpr), h = Math.round(vh * dpr);
    if (cv.width !== w || cv.height !== h) { cv.width = w; cv.height = h; cv.style.width = vw + 'px'; cv.style.height = vh + 'px'; }
    cv.style.left = mapL + 'px';
    g.setTransform(dpr, 0, 0, dpr, 0, 0); g.clearRect(0, 0, vw, vh);
    const has = rp && scene && current();
    if (!has) { plan = null; places = []; mark = null; mini.classList.remove('open'); FieldMap.drawNames(g); return; }
    measureKeepOut(now);
    places = placeNumbers(rp); placesAt = now;
    drawMark(rp);
    drawNumbers();
    drawMini(now, rp);
  }

  // ---- a long press on a number ----
  let held = null, holdTimer = 0;
  const release = () => { held = null; clearTimeout(holdTimer); };
  function numberAt(x, y) {
    let best = null, near = Infinity;
    if (performance.now() - placesAt > 2000) return null;
    for (const q of places) {
      const dx = Math.abs(q.x - x), dy = Math.abs(q.y - y);
      if (dx < q.w / 2 + 8 && dy < q.h / 2 + 12 && dx + dy < near) { near = dx + dy; best = q; }
    }
    return best;
  }
  addEventListener('pointerdown', e => {
    release();
    if (!gestureOnMap || !e.isPrimary || mapTap || editSession) return;
    const q = numberAt(e.clientX - mapL, e.clientY);
    if (!q) return;
    held = { n: q.n, x: e.clientX, y: e.clientY };
    holdTimer = setTimeout(() => {
      const n = held && held.n;
      release();
      if (!n) return;
      dragging = false; gestureOnMap = false; // neither a tap nor a pan any more
      if (!iHoldControl) { showToast(tr('Take control first')); return; }
      AutoRouter.drive(n);
    }, HOLD_MS);
  });
  addEventListener('pointermove', e => { if (held && Math.hypot(e.clientX - held.x, e.clientY - held.y) > 15) release(); });
  addEventListener('pointerup', release);
  addEventListener('pointercancel', release);

  async function startOf(pass) {
    try {
      const s = await (await fetch('/autorouter/start/' + pass, { cache: 'no-store' })).json();
      return s && 'e' in s ? s : null;
    } catch (_) { return null; }
  }
  // Where the drive stands, for the plan card.
  function progress() {
    if (!current()) return null;
    const i = index(), at = currentPass();
    return { pass: at < 0 ? plan.passes.length : at + 1, passes: plan.passes.length, done: plan.length[i], total: plan.total };
  }
  return { draw, render, startOf, showStart, progress, get places() { return places; } };
})();
