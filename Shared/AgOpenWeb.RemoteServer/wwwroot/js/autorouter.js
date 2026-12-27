// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0
//
// The AutoRouter: its page over the map, and the plan bar that starts and stops the plan.

const AutoRouter = (() => {
  const box = document.getElementById('autorouter'), frame = document.getElementById('ar-frame');
  const bar = document.getElementById('planbar');
  const PART = 400000; // characters of one command (1 MB at most)
  let field = '', removeArmed = 0;

  // How far the tool works behind the pivot axle, as the tractor stands now. Kept until it
  // really changes: a plan is remembered with this number.
  function toolBehind() {
    let was = NaN;
    try { was = parseFloat(localStorage.getItem('autorouter.behind')); } catch (_) {}
    if (!tick || !tick.tool || !tick.pose) return isFinite(was) ? was : 2;
    const p = tick.pose, h = tick.tool.heading;
    const d = (p.e - tick.tool.e) * Math.sin(h) + (p.n - tick.tool.n) * Math.cos(h);
    if (!(d >= 0 && d < 30)) return isFinite(was) ? was : 2;
    if (isFinite(was) && Math.abs(d - was) < 0.15) return was;
    const r = Math.round(d * 10) / 10;
    try { localStorage.setItem('autorouter.behind', String(r)); } catch (_) {}
    return r;
  }

  async function fieldMessage() {
    const boundary = await (await fetch('/autorouter/boundary.txt', { cache: 'no-store' })).text();
    return {
      type: 'field', name: scene.fieldName,
      boundary,
      note: '',
      values: values(),
    };
  }
  function values() {
    const tool = config.tool, trailing = tool.type === 2 || tool.type === 3;
    return {
      W: Math.round((tool.totalWidth - tool.overlap) * 100) / 100,
      R: Math.round(config.uturn.radius * 10) / 10,
      behind: toolBehind(),
      hitch: trailing ? 'trailed' : 'mounted',
    };
  }

  function whyNot() {
    if (!scene || !scene.hasField) return tr('Open a field first');
    if (!config || !config.tool) return tr('Not connected yet');
    const outer = scene.boundaryInner.filter(inner => !inner).length;
    if (!outer) return tr('The field has no boundary');
    if (scene.boundaryInner.length > 1) return tr('Fields with obstacles are not supported yet');
    if (recPath && recPath.isPlaying) return tr('Stop the plan first');
    return '';
  }

  function open() {
    const why = whyNot();
    if (why) { showToast(why); return; }
    lnCloseAll();
    field = scene.fieldName;
    box.classList.add('open');
    frame.src = '/autorouter/AutoRouter.html';
  }
  function close() {
    box.classList.remove('open');
    frame.src = 'about:blank'; // stops what it is still working out
  }

  window.addEventListener('message', e => {
    if (e.source !== frame.contentWindow || e.origin !== location.origin || !e.data) return;
    const m = e.data.autorouter;
    if (!m) return;
    if (m.type === 'ready') fieldMessage().then(f => frame.contentWindow.postMessage({ autorouter: f }, location.origin), e => showToast(String(e)));
    else if (m.type === 'save') { Starts.forget(field); send(m); close(); }
  });

  function send(m) {
    sendParts({ recPath: m.recPath, tracks: m.tracks, headland: m.headland }, 'autorouter.apply|' + field);
  }
  function sendParts(what, then) {
    const text = JSON.stringify(what);
    transport.send('autorouter.begin');
    for (let i = 0; i < text.length; i += PART) transport.send('autorouter.part|' + text.slice(i, i + PART));
    transport.send(then);
  }

  // ---- plan bar ----
  const START_ICON = { Last: 'pathResumeLast', Closest: 'pathResumeClose' };
  const icon = (id, name) => { const i = document.getElementById(id).firstElementChild, p = '/icons/' + name + '.png'; if (!i.src.endsWith(p)) i.src = p; };
  function render() {
    const r = recPath, routes = scene && scene.hasField && scene.recordedPaths;
    const has = !!(r && ((routes && routes.length && !r.isRecording && r.recordedPathInfo !== 'No path loaded') || r.isPlaying));
    document.body.classList.toggle('has-plan', has);
    bar.classList.toggle('open', has);
    document.body.classList.toggle('plan-on', !!r && r.isPlaying);
    document.getElementById('bn-autorouter').classList.toggle('waits', pathWaits());
    document.getElementById('bn-abmenu').classList.toggle('waits', lineWaits());
    if (!r) return;
    document.getElementById('pb-play').classList.toggle('on', r.isPlaying);
    icon('pb-play', r.isPlaying ? 'boundaryStop' : 'boundaryPlay');
    icon('pb-from', START_ICON[r.resumeModeLabel] || 'pathResumeStart');
    document.getElementById('pb-from').disabled = document.getElementById('pb-swap').disabled = r.isPlaying;
    const p = has && PlanMap.progress(), km = m => (m / 1000).toFixed(2);
    document.getElementById('pb-pass').textContent = p && p.passes ? tr('Pass {n}/{k}', { n: p.pass, k: p.passes }) : '';
    document.getElementById('pb-km').textContent = p ? km(p.done) + ' / ' + km(p.total) + ' km' : '';
    document.querySelector('#pb-bar i').style.width = p && p.total ? (100 * p.done / p.total).toFixed(1) + '%' : '0';
    const [dir, left] = (r.driveHint || '').split(':');
    const hint = document.getElementById('pb-hint');
    hint.hidden = !r.isPlaying || !dir;
    hint.classList.toggle('rev', dir === 'rev');
    const word = dir === 'rev' ? '▼ ' + tr('REVERSE') : '▲ ' + tr('FORWARD');
    hint.textContent = left === undefined ? word : word + ' ' + left + ' m';
  }

  // A plan is kept twice: begun at one end of its first pass and at the other one. The second one
  // is worked out once, while there is nothing else to do, so Drive takes the nearer beginning at once.
  const Starts = (() => {
    let job = null, seen = '', none = '', waiting = false, looking = false;
    const db = new Promise((ok, no) => {
      const r = indexedDB.open('planstarts', 1);
      r.onupgradeneeded = () => r.result.createObjectStore('starts');
      r.onsuccess = () => ok(r.result); r.onerror = () => no(r.error);
    });
    const ask = async (mode, f) => {
      const store = (await db).transaction('starts', mode).objectStore('starts');
      return new Promise((ok, no) => { const r = f(store); r.onsuccess = () => ok(r.result); r.onerror = () => no(r.error); });
    };
    const read = async name => { try { return await ask('readonly', s => s.get(name)) || []; } catch (_) { return []; } };
    const passes = () => { const p = PlanMap.progress(); return p ? p.passes : 0; };
    const plan = () => { const p = PlanMap.progress(); return p && p.passes ? scene.fieldName + '|' + p.passes + '|' + Math.round(p.total) : ''; };
    const same = (s, from) => s.passes === passes() && Math.hypot(s.e - from.e, s.n - from.n) < 5 && Math.cos(s.h - from.h) > 0.9;
    async function find(from) { const s = (await read(scene.fieldName)).find(s => same(s, from)); return s ? s.recPath : null; }
    async function keep(name, from, recPath) {
      const s = { e: from.e, n: from.n, h: from.h, passes: passes(), recPath };
      const other = (await read(name)).filter(o => o.passes === s.passes && !same(o, from)).slice(-1);
      try { await ask('readwrite', all => all.put([...other, s], name)); } catch (_) { return false; }
      return true;
    }
    function stop() {
      if (!job) return;
      clearTimeout(job.timer); job.page.remove(); job = null; seen = ''; waiting = false;
    }
    function forget(name) { stop(); seen = none = ''; ask('readwrite', all => all.delete(name)).catch(() => {}); }
    async function finished(j, m) {
      if (job !== j) return;
      const wait = waiting;
      stop(); seen = j.plan;
      if (plan() !== j.plan) return;
      if (!m || m.error || !m.recPath || !await keep(j.field, j.from, m.recPath)) none = j.plan;
      if (wait) drive(0);
    }
    async function look() {
      const now = plan();
      if (!now || now === seen || job || looking) return;
      looking = true;
      try {
        const s = await PlanMap.startOf(-1);
        if (!s || plan() !== now) return;
        seen = now;
        if (!s.replan) { none = now; return; }
        if (await find(s.from) || plan() !== now) return;
        const page = document.createElement('iframe');
        page.style.cssText = 'position:fixed;left:-2000px;width:1000px;height:700px;visibility:hidden';
        const j = job = { page, plan: now, field: scene.fieldName, from: s.from, timer: setTimeout(() => finished(j, null), 300000) };
        page.src = '/autorouter/AutoRouter.html';
        document.body.appendChild(page);
      } finally { looking = false; }
    }
    window.addEventListener('message', e => {
      const j = job, m = e.data && e.data.autorouter;
      if (!j || e.source !== j.page.contentWindow || e.origin !== location.origin || !m) return;
      if (m.type === 'ready') fieldMessage().then(f => j.page.contentWindow.postMessage(
        { autorouter: { type: 'turn', values: f.values, boundary: f.boundary, from: j.from } }, location.origin), () => finished(j, null));
      else if (m.type === 'turned') finished(j, m);
    });
    setInterval(() => {
      const free = scene && scene.hasField && iHoldControl && config && config.tool && recPath && !recPath.isRecording && !turning && !box.classList.contains('open');
      if (!free) { stop(); return; }
      if (recPath.isPlaying || (tick && tick.op && tick.op.autoSteer)) return;
      look();
    }, 1000);
    return {
      find, forget, isNone: () => none === plan(), isBusy: () => !!job,
      // true: Drive goes on by itself when it is ready
      wait: async () => { await look(); waiting = !!job; return waiting; },
    };
  })();

  // Drive: from a pass (its number), or 0 = by the start mode. When the tractor faces a pass the
  // other way, or work before it is left, the plan is first made again to begin there.
  let turning = null;
  async function drive(pass) {
    if (turning) { showToast(tr('The plan is being worked out')); return; }
    if (!pass && recPath && recPath.isPlaying) { rnSend('recpath.play'); return; }
    const s = await PlanMap.startOf(pass);
    if (s && s.finished) { showToast(tr('All passes are worked, the drive is finished')); return; }
    if (!s || !s.byPass) { rnSend(pass ? 'recpath.fromPass|' + pass : 'recpath.play'); return; }
    const n = s.pass;
    if (!s.replan || !config || !config.tool) { driveAsItIs(n); return; }
    if (!pass && !START_ICON[recPath.resumeModeLabel]) { // from the beginning: the nearer of the two
      const ready = Starts.isNone() ? null : await Starts.find(s.from);
      if (ready) { sendTurned(s, scene.fieldName, ready); return; }
      if (!Starts.isNone() && await Starts.wait()) {
        showToast(tr('The second start is being worked out, only once for this plan. The drive starts by itself'), 8000);
        return;
      }
      rnSend('recpath.play');
      return;
    }
    if (recPath.isPlaying) rnSend('recpath.play'); // stopped while the plan is made
    showToast(tr('Working the plan out again. It starts from pass {n} and leaves out the worked passes', { n }), 30000);
    const page = document.createElement('iframe');
    page.style.cssText = 'position:fixed;left:-2000px;width:1000px;height:700px;visibility:hidden';
    const job = turning = { page, start: s, field: scene.fieldName, timer: setTimeout(() => turned(job, null), 60000) };
    page.src = '/autorouter/AutoRouter.html';
    document.body.appendChild(page);
  }
  function driveAsItIs(n) {
    rnSend('recpath.fromPass|' + n);
    showToast(tr('Pass {n}: the tractor is guided to this pass', { n }));
  }
  function turned(job, recPathText) {
    if (turning !== job) return;
    turning = null; clearTimeout(job.timer); job.page.remove();
    if (!scene || scene.fieldName !== job.field) return;
    const s = job.start;
    if (!recPathText) { driveAsItIs(s.pass); return; }
    sendTurned(s, job.field, recPathText);
  }
  function sendTurned(s, name, recPathText) {
    sendParts({ recPath: recPathText, pass: s.pass, e: s.from.e, n: s.from.n, h: s.from.h }, 'autorouter.turn|' + name);
    showToast(tr('Pass {n}: the tractor is guided to this pass', { n: s.pass }));
  }
  window.addEventListener('message', e => {
    const job = turning, m = e.data && e.data.autorouter;
    if (!job || e.source !== job.page.contentWindow || e.origin !== location.origin || !m) return;
    if (m.type === 'ready') fieldMessage().then(f => job.page.contentWindow.postMessage(
      { autorouter: { type: 'turn', values: f.values, boundary: f.boundary, from: job.start.from } }, location.origin), () => turned(job, null));
    else if (m.type === 'turned') turned(job, m.error ? null : m.recPath);
  });

  // A line or a path is in use, never both. The grey button switches to the other one.
  const usesPath = () => document.body.classList.contains('has-plan');
  const pathWaits = () => !usesPath() && !!(recPath && recPath.recFiles.length);
  const lineWaits = () => usesPath() && !!(scene && (scene.trackList || []).some(t => t.visible !== false && t.type !== 'Path' && t.type !== 'Contour'));
  document.getElementById('ln-autorouter').addEventListener('click', open);
  document.getElementById('bn-autorouter').addEventListener('click', () => {
    if (pathWaits()) { rnSend('recpath.use'); showToast(tr('The saved path is in use, the guidance line is off')); } else open();
  });
  function switchToLine() {
    if (!lineWaits()) return false;
    rnSend('track.use'); showToast(tr('The guidance line is in use, the path is off'));
    return true;
  }
  document.getElementById('ar-close').addEventListener('click', close);
  const pathBar = document.getElementById('pathbar');
  for (const b of [bar, pathBar]) b.addEventListener('pointerdown', e => e.stopPropagation());
  const click = (id, f) => document.getElementById(id).addEventListener('click', f);
  click('pb-play', () => drive(0));
  click('pb-from', () => { transport.send('recpath.cycleResume'); setTimeout(PlanMap.showStart, 400); });
  click('pb-swap', () => transport.send('recpath.reverse'));
  click('pb-files', () => { recPathTab = document.body.classList.contains('has-plan') ? 1 : 0; lnOpen('recpath', 'ln-fieldtools', renderRecPath); });
  click('pb-closefield', () => showConfirm(tr('Close the field'), tr('Close the open field?'), () => transport.send('field.close')));
  click('pb-erase', () => showConfirm(tr('Delete Applied Area'), tr('Delete all applied area coverage? This cannot be undone.'),
    () => transport.send('field.deleteApplied')));

  // ---- fields from a zip (Field Operations) ----
  const zip = document.getElementById('fo-zipfile');
  document.getElementById('fo-importzip').addEventListener('click', () => { zip.value = ''; zip.click(); });
  zip.addEventListener('change', async () => {
    if (!zip.files.length) return;
    showToast(tr('Importing fields…'), 60000);
    try {
      const res = await fetch('/fields/import?client=' + encodeURIComponent(myClientId), { method: 'POST', body: zip.files[0] });
      if (!res.ok) throw new Error(await res.text());
      const r = await res.json();
      showToast(tr('Fields added: {n}, already here: {k}', { n: r.added, k: r.kept }), 8000);
      transport.send('lists.refresh'); FieldMap.reload();
    } catch (e) { showToast(tr('The zip could not be read: {why}', { why: e.message }), 8000); }
  });

  return { render, open, close, drive, switchToLine, values, isOpen: () => box.classList.contains('open'), isBusy: () => !!turning || Starts.isBusy() || box.classList.contains('open') };
})();
