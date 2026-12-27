// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0
//
// Plans of the fields nearby are worked out while there is nothing else to do, so the AutoRouter
// shows them at once. A hidden AutoRouter page does it and keeps the plans; it is closed as soon as
// the tractor moves, steers, records or the AutoRouter is opened.

const BackgroundPlans = (() => {
  const NEAR_M = 5000, MOST = 20, IDLE_S = 15, OPENED_S = 2, AGAIN_MS = 300000;
  const button = document.getElementById('as-bgplans');
  const planned = new Set();
  let on = true, page = null, message = null, idle = 0, next = 0, looking = false, had = null, openDone = false;
  try { on = localStorage.getItem('backgroundPlans') !== '0'; } catch (_) {}

  const hasTime = () => on && !document.hidden && iHoldControl && !!(config && config.tool && config.uturn && tick && statusBar)
    && !(tick.op && tick.op.autoSteer) && !(recPath && (recPath.isPlaying || recPath.isRecording)) && Math.abs(tick.pose.speed || 0) < 0.3
    && !AutoRouter.isBusy();

  function stop() { if (page) { page.remove(); page = message = null; next = 0; } }

  function distance(ring, lat, lon) {
    const perLon = MPD_LAT * Math.cos(lat * Math.PI / 180);
    return Math.min(...ring.map(p => Math.hypot((p[0] - lat) * MPD_LAT, (p[1] - lon) * perLon)));
  }
  async function look() {
    looking = true; next = Date.now() + AGAIN_MS; openDone = true;
    try {
      const { lat, lon } = statusBar, open = scene && scene.hasField ? scene.fieldName : '', values = AutoRouter.values();
      const all = await (await fetch('/fields/outlines')).json();
      const near = all.map(f => ({ name: f.name, d: f.name === open ? -1 : distance(f.ring, lat, lon) }))
        .filter(f => f.d <= NEAR_M).sort((a, b) => a.d - b.d).slice(0, MOST);
      const fields = [];
      for (const f of near) {
        const boundary = await (await fetch('/autorouter/boundary/' + encodeURIComponent(f.name))).text();
        const id = f.name + '|' + boundary.length + '|' + boundary.slice(0, 60) + '|' + JSON.stringify(values);
        if (boundary && !planned.has(id)) fields.push({ id, boundary });
      }
      if (!fields.length || !hasTime()) return;
      message = { type: 'fields', values, fields };
      page = document.createElement('iframe');
      page.style.cssText = 'position:fixed;left:-2000px;width:1000px;height:700px;visibility:hidden';
      page.src = '/autorouter/AutoRouter.html';
      document.body.appendChild(page);
    } catch (_) { // no fields or no host now: next time
    } finally { looking = false; }
  }
  window.addEventListener('message', e => {
    const m = page && e.source === page.contentWindow && e.origin === location.origin && e.data && e.data.autorouter;
    if (!m) return;
    if (m.type === 'ready') page.contentWindow.postMessage({ autorouter: message }, location.origin);
    else if (m.type === 'planned') planned.add(m.id);
    else if (m.type === 'done') { const t = next; stop(); next = t; }
  });
  setInterval(() => {
    if (!hasTime()) { idle = 0; stop(); return; }
    const has = !!(scene && scene.hasField);
    if (had !== has) { had = has; stop(); next = 0; idle = 0; openDone = false; } // the open field goes first
    if (++idle < (has && !openDone ? OPENED_S : IDLE_S) || page || looking || Date.now() < next) return;
    look();
  }, 1000);

  const show = () => button.classList.toggle('active', on);
  button.addEventListener('click', () => { on = !on; show(); try { localStorage.setItem('backgroundPlans', on ? '1' : '0'); } catch (_) {} });
  show();
  return { count: () => planned.size, working: () => !!page };
})();
