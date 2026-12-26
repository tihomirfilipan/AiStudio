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
    const tool = config.tool, trailing = tool.type === 2 || tool.type === 3;
    return {
      type: 'field', name: scene.fieldName,
      boundary,
      note: '',
      values: {
        W: Math.round((tool.totalWidth - tool.overlap) * 100) / 100,
        R: Math.round(config.uturn.radius * 10) / 10,
        behind: toolBehind(),
        hitch: trailing ? 'trailed' : 'mounted',
      },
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
    else if (m.type === 'save') { send(m); close(); }
  });

  function send(m) {
    const text = JSON.stringify({ recPath: m.recPath, tracks: m.tracks, headland: m.headland });
    transport.send('autorouter.begin');
    for (let i = 0; i < text.length; i += PART) transport.send('autorouter.part|' + text.slice(i, i + PART));
    transport.send('autorouter.apply|' + field);
  }

  // ---- plan bar ----
  const startText = (mode) => mode === 'Last' ? tr('Where I stopped') : mode === 'Closest' ? tr('Nearest place') : tr('From the start');
  function render() {
    const r = recPath, routes = scene && scene.hasField && scene.recordedPaths;
    const has = !!(r && routes && routes.length && !r.isRecording && r.recordedPathInfo !== 'No path loaded');
    bar.classList.toggle('open', has || !!(r && r.isPlaying));
    if (!r) return;
    const play = document.getElementById('pb-play');
    play.classList.toggle('on', r.isPlaying);
    document.getElementById('pb-playlbl').textContent = r.isPlaying ? tr('Stop') : tr('Drive');
    const from = document.getElementById('pb-from');
    from.hidden = r.isPlaying;
    from.textContent = startText(r.resumeModeLabel);
    const [dir, left] = (r.driveHint || '').split(':');
    const hint = document.getElementById('pb-hint');
    hint.hidden = !r.isPlaying || !dir;
    hint.classList.toggle('rev', dir === 'rev');
    const word = dir === 'rev' ? '▼ ' + tr('REVERSE') : '▲ ' + tr('FORWARD');
    hint.textContent = left === undefined ? word : word + ' ' + left + ' m';
  }

  document.getElementById('ln-autorouter').addEventListener('pointerdown', e => { e.stopPropagation(); open(); });
  document.getElementById('ar-close').addEventListener('click', close);
  bar.addEventListener('pointerdown', e => e.stopPropagation());
  document.getElementById('pb-play').addEventListener('click', () => rnSend('recpath.play'));
  document.getElementById('pb-from').addEventListener('click', () => transport.send('recpath.cycleResume'));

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
      transport.send('lists.refresh');
    } catch (e) { showToast(tr('The zip could not be read: {why}', { why: e.message }), 8000); }
  });

  return { render, open, close };
})();
