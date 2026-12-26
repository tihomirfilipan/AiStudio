// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0
//
// The map while no field is open: the satellite picture, the outlines and names of all saved fields
// (a tap chooses one: how far it is, the way to it, open it), and saving the satellite map of the
// fields on the device for work without internet.

const FieldMap = (() => {
  const $ = id => document.getElementById(id);
  const REFRESH_MS = 20000, NEAR_M = 250, TILE_KB = 15, ANCHOR_OFF_M = 30, ANCHOR_WAIT_MS = 2000;
  const MIN_PX_PER_M = 0.01; // the whole county, not only one field
  let on = false, lat0 = 0, lon0 = 0, offSince = 0;
  let raw = [], fields = [], chosen = null, asked = 0, sat = true;
  try { sat = localStorage.getItem('fieldMapSat') !== '0'; } catch (_) {}

  const isOn = () => on && !!(lat0 || lon0);
  const satOn = () => sat && isOn();
  const minZoom = () => scene && !scene.hasField ? MIN_PX_PER_M : 0.2;

  // The host has no origin without a field: it follows from the position and the pose.
  function anchor(now) {
    const s = statusBar, p = tick && tick.pose;
    if (!s || !p || (!s.lat && !s.lon)) return;
    const lat = s.lat - p.n / MPD_LAT, lon = s.lon - p.e / (MPD_LAT * Math.cos(lat * Math.PI / 180));
    const off = Math.hypot((lat - lat0) * MPD_LAT, (lon - lon0) * MPD_LAT * Math.cos(lat * Math.PI / 180));
    if (off < ANCHOR_OFF_M) { offSince = 0; return; }
    // The two frames are not of the same moment, so a difference counts only when it stays.
    if (lat0 || lon0) { if (!offSince) offSince = now; if (now - offSince < ANCHOR_WAIT_MS) return; }
    offSince = 0; lat0 = lat; lon0 = lon;
    place();
  }
  function place() {
    originLat = lat0; originLon = lon0;
    fields = raw.map(f => {
      const ring = f.ring.map(p => ({ e: lonToE(p[1]), n: latToN(p[0]) }));
      let minE = Infinity, maxE = -Infinity, minN = Infinity, maxN = -Infinity, a2 = 0, se = 0, sn = 0;
      const o = ring[0];
      for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
        const p = ring[i], q = ring[j];
        minE = Math.min(minE, p.e); maxE = Math.max(maxE, p.e); minN = Math.min(minN, p.n); maxN = Math.max(maxN, p.n);
        const c = (q.e - o.e) * (p.n - o.n) - (p.e - o.e) * (q.n - o.n);
        a2 += c; se += (q.e + p.e - 2 * o.e) * c; sn += (q.n + p.n - 2 * o.n) * c;
      }
      const f2 = { name: f.name, ring, geo: f.ring, area: Math.abs(a2) / 2, long: Math.max(maxE - minE, maxN - minN),
        e: (minE + maxE) / 2, n: (minN + maxN) / 2, minE, maxE, minN, maxN };
      const c = a2 ? { e: o.e + se / (3 * a2), n: o.n + sn / (3 * a2) } : null;
      f2.at = c && inside(f2, c.e, c.n) ? c : middle(f2);
      return f2;
    }).sort((a, b) => b.area - a.area);
    chosen = chosen && fields.find(f => f.name === chosen.name) || null;
  }
  // The middle of the longest piece of the field on a few rows: for a bent field.
  function middle(f) {
    let best = { e: f.e, n: f.n }, longest = 0;
    for (let k = 1; k < 8; k++) {
      const n = f.minN + (f.maxN - f.minN) * k / 8, x = [], r = f.ring;
      for (let i = 0, j = r.length - 1; i < r.length; j = i++)
        if ((r[i].n > n) !== (r[j].n > n)) x.push(r[j].e + (r[i].e - r[j].e) * (n - r[j].n) / (r[i].n - r[j].n));
      x.sort((a, b) => a - b);
      for (let i = 0; i + 1 < x.length; i += 2) if (x[i + 1] - x[i] > longest) { longest = x[i + 1] - x[i]; best = { e: (x[i] + x[i + 1]) / 2, n }; }
    }
    return best;
  }
  function inside(f, e, n) {
    if (e < f.minE || e > f.maxE || n < f.minN || n > f.maxN) return false;
    let is = false; const r = f.ring;
    for (let i = 0, j = r.length - 1; i < r.length; j = i++)
      if ((r[i].n > n) !== (r[j].n > n) && e < r[j].e + (r[i].e - r[j].e) * (n - r[j].n) / (r[i].n - r[j].n)) is = !is;
    return is;
  }
  function load(now) {
    asked = now;
    fetch('/fields/outlines').then(r => r.ok ? r.json() : null).then(list => {
      if (!list) return;
      const same = JSON.stringify(list) === JSON.stringify(raw);
      if (same) return;
      raw = list; if (on) place();
    }).catch(() => {});
  }

  // Before every picture.
  function frame() {
    const now = performance.now(), is = !!scene && !scene.hasField;
    if (is !== on) {
      on = is; choose(null);
      document.body.classList.toggle('field-map', on);
      if (on) { lat0 = lon0 = 0; asked = 0; }
      else pxPerM = Math.max(0.2, pxPerM);
    }
    if (!on) return;
    if (!asked || now - asked > REFRESH_MS) load(now);
    anchor(now);
    if (isOn()) { originLat = lat0; originLon = lon0; }
    if (chosen) showWay();
  }

  // ---- on the map ----
  const paints = {};
  function paint(color, width) {
    const k = color + width.toFixed(1);
    if (paints[k]) return paints[k];
    const p = new CK.Paint();
    p.setStyle(CK.PaintStyle.Stroke); p.setAntiAlias(true); p.setStrokeWidth(width);
    p.setStrokeJoin(CK.StrokeJoin.Round); p.setColor(ckColor(color));
    return paints[k] = p;
  }
  const reach = () => Math.hypot(vw, vh) / 2 / pxPerM * (pitch > 0.1 ? 4 : 1);
  const inView = f => Math.abs(f.e - camE) < reach() + f.long && Math.abs(f.n - camN) < reach() + f.long;
  function draw(canvas) {
    if (!isOn()) return;
    const w = Math.round(Math.max(1.5, Math.min(4, 1.2 + pxPerM * 1.2)) * 2) / 2;
    for (const f of fields) {
      if (f === chosen || !inView(f)) continue;
      strokeFixedPtsSk(canvas, f.ring, true, paint('rgb(13,13,13)', w + 2.5));
      strokeFixedPtsSk(canvas, f.ring, true, paint('rgb(255,214,51)', w));
    }
    if (!chosen) return;
    strokeFixedPtsSk(canvas, chosen.ring, true, paint('rgb(13,13,13)', w + 4));
    strokeFixedPtsSk(canvas, chosen.ring, true, paint('rgb(0,230,255)', w + 1.5));
    const rp = renderPose();
    if (rp && !inside(chosen, rp.e, rp.n)) {
      const way = [{ e: rp.e, n: rp.n }, chosen.at];
      strokeFixedPtsSk(canvas, way, false, paint('rgb(13,13,13)', 5));
      strokeFixedPtsSk(canvas, way, false, paint('rgb(0,230,255)', 2.5));
    }
  }
  // The names inside the fields: as big as the field allows, never over each other.
  function drawNames(g) {
    if (!isOn() || !perspM) return;
    const taken = [];
    g.textAlign = 'center'; g.textBaseline = 'middle'; g.lineJoin = 'round'; g.strokeStyle = 'rgba(0,0,0,0.85)';
    for (const f of chosen ? [chosen, ...fields.filter(x => x !== chosen)] : fields) {
      if (f !== chosen && (f.long * pxPerM < 26 || !inView(f))) continue;
      if (pw(f.at.e, f.at.n) < 1) continue;
      const [x, y] = w2s(f.at.e, f.at.n);
      if (x < -60 || x > vw + 60 || y < 0 || y > vh + 20) continue;
      const size = Math.max(10, Math.min(f === chosen ? 19 : 17, f.long * pxPerM * 1.5 / Math.max(4, f.name.length)));
      g.font = `700 ${size.toFixed(1)}px system-ui, sans-serif`;
      const half = g.measureText(f.name).width / 2 + 3, box = { l: x - half, r: x + half, t: y - size * 0.7, b: y + size * 0.7 };
      if (taken.some(t => t.l < box.r && t.r > box.l && t.t < box.b && t.b > box.t)) continue;
      taken.push(box);
      g.lineWidth = 3.5; g.strokeText(f.name, x, y);
      g.fillStyle = f === chosen ? '#00e6ff' : '#fff'; g.fillText(f.name, x, y);
    }
  }

  // ---- choosing a field ----
  function tap(e, n) {
    if (!isOn()) return false;
    const slack = 14 / pxPerM; // a small field on the screen is still hit
    const hit = fields.filter(f => inside(f, e, n)).pop()
      || fields.filter(f => f.long * pxPerM < 60).map(f => ({ f, d: Math.hypot(f.at.e - e, f.at.n - n) })).filter(x => x.d < slack).sort((a, b) => a.d - b.d).map(x => x.f)[0];
    if (!hit && !chosen) return false;
    choose(hit || null);
    return true;
  }
  function choose(f) {
    chosen = f;
    $('fm-card').classList.toggle('open', !!f);
    if (!f) return;
    $('fm-name').textContent = f.name;
    $('fm-area').textContent = fmtArea(f.area);
    showWay();
  }
  const POINTS = ['N', 'NE', 'E', 'SE', 'S', 'SW', 'W', 'NW'];
  const pointName = k => [tr('north', {}), tr('north-east', {}), tr('east', {}), tr('south-east', {}), tr('south', {}), tr('south-west', {}), tr('west', {}), tr('north-west', {})][k];
  function showWay() {
    const rp = renderPose(); let text = '';
    if (rp && inside(chosen, rp.e, rp.n)) text = tr('The tractor is in this field');
    else if (rp) {
      const de = chosen.at.e - rp.e, dn = chosen.at.n - rp.n, d = Math.hypot(de, dn);
      const k = (Math.round(Math.atan2(de, dn) / (Math.PI / 4)) + 8) % POINTS.length;
      text = (d < 1000 ? Math.round(d / 10) * 10 + ' m' : (d / 1000).toFixed(1) + ' km') + ', ' + pointName(k);
    }
    if ($('fm-way').textContent !== text) $('fm-way').textContent = text;
  }

  // ---- the buttons ----
  const click = (id, f) => $(id).addEventListener('click', f);
  for (const id of ['fm-bar', 'fm-card']) $(id).addEventListener('pointerdown', e => e.stopPropagation());
  click('fm-close', () => choose(null));
  click('fm-open', () => {
    if (!chosen) return;
    if (!iHoldControl) { showToast(tr('Take control first')); return; }
    transport.send('field.openMap|' + chosen.name); choose(null);
  });
  click('fm-tractor', () => { const rp = renderPose(); if (rp) { camE = rp.e; camN = rp.n; } cameraMode = 0; pxPerM = Math.max(pxPerM, 0.5); });
  click('fm-all', () => {
    if (!fields.length) { showToast(tr('No saved field with a boundary')); return; }
    // The fields round the tractor first: one saved far away would shrink all the others to dots.
    const rp = renderPose() || { e: 0, n: 0 }, near = fields.filter(f => Math.hypot(f.e - rp.e, f.n - rp.n) < 30000), l = near.length ? near : fields;
    const a = Math.min(...l.map(f => f.minE)), b = Math.max(...l.map(f => f.maxE)), c = Math.min(...l.map(f => f.minN)), d = Math.max(...l.map(f => f.maxN));
    cameraMode = 2; mapRotation = 0; pitch = 0; camE = (a + b) / 2; camN = (c + d) / 2;
    pxPerM = Math.max(MIN_PX_PER_M, Math.min(4, 0.75 * Math.min(vw / (b - a + 1), vh / (d - c + 1))));
  });
  function showSat() { $('fm-sat').classList.toggle('on', sat); }
  click('fm-sat', () => { sat = !sat; try { localStorage.setItem('fieldMapSat', sat ? '1' : '0'); } catch (_) {} showSat(); });
  showSat();

  // ---- saving the satellite map ahead ----
  function areas() {
    return raw.map(f => {
      const la = f.ring.map(p => p[0]), lo = f.ring.map(p => p[1]), dLat = NEAR_M / MPD_LAT, dLon = dLat / Math.cos(la[0] * Math.PI / 180);
      return [Math.min(...la) - dLat, Math.min(...lo) - dLon, Math.max(...la) + dLat, Math.max(...lo) + dLon];
    });
  }
  function tileCount(list) {
    const all = new Set();
    for (let z = 12; z <= 18; z++) for (const a of list) {
      const x2 = lonToTileX(a[3], z), y2 = latToTileY(a[0], z);
      for (let x = lonToTileX(a[1], z); x <= x2; x++) for (let y = latToTileY(a[2], z); y <= y2; y++) all.add(z * 1e14 + x * 1e7 + y);
    }
    return all.size;
  }
  let polling = 0;
  function progress(p) {
    const b = $('fm-save'), pct = p.total ? Math.floor(100 * p.done / p.total) : 100;
    b.classList.toggle('on', p.running);
    b.lastElementChild.textContent = p.running ? pct + ' %' : tr('Save map');
    if (p.running) { if (!polling) polling = setInterval(poll, 1000); return; }
    if (!polling) return;
    clearInterval(polling); polling = 0;
    showToast(p.failed > 0 || p.done < p.total ? tr('The map is not saved completely. Check the internet and press again') : tr('The satellite map of the fields is saved'), 8000);
  }
  const ask = (url, o) => fetch(url, o).then(r => { if (!r.ok) throw new Error(r.status); return r.json(); }).then(progress);
  function poll() { ask('/satsave/progress').catch(() => {}); }
  click('fm-save', () => {
    if (polling) { ask('/satsave/stop', { method: 'POST' }).catch(() => {}); return; }
    if (!iHoldControl) { showToast(tr('Take control first')); return; }
    const list = areas();
    if (!list.length) { showToast(tr('No saved field with a boundary')); return; }
    const mb = Math.max(1, Math.round(tileCount(list) * TILE_KB / 1024));
    showConfirm(tr('Save the satellite map'), tr('Save the map of {n} fields for work without internet? About {mb} MB.', { n: list.length, mb }), () => {
      polling = setInterval(poll, 1000);
      ask('/satsave/start?client=' + encodeURIComponent(myClientId), { method: 'POST', body: JSON.stringify(list) })
        .catch(() => { clearInterval(polling); polling = 0; showToast(tr('The map cannot be saved now')); });
    });
  });
  return { frame, draw, drawNames, tap, satOn, minZoom, reload: () => { asked = 0; }, get fields() { return fields; }, get chosen() { return chosen; } };
})();
