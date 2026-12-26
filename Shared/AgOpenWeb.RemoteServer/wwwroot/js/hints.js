'use strict';
// ---- Descriptions of the main screen's buttons: a held finger (or mouse button) shows what the
// button does, and then the button does nothing. A short press works as always. A button that
// switches something off (steering, sections, the drive) is never held up by this.
const Hints = (() => {
  const HOLD_MS = 600;
  const LIST = [
    ['#rn-steer', tr('AutoSteer'), tr('Switches steering along the guidance line on or off.')],
    ['#rn-youturn', tr('Automatic U-turn'), tr('The tractor turns into the next pass by itself at the end of the field. Needs a boundary.')],
    ['#rn-auto', tr('Sections automatic'), tr('The implement switches on and off by itself, so nothing is worked twice.')],
    ['#rn-manual', tr('Sections by hand'), tr('Switches all sections on or off, also over worked ground.')],
    ['#rn-autotrack', tr('Auto track'), tr('While autosteer is off, the line nearest to the tractor is selected by itself.')],
    ['#rn-cycle', tr('Next line'), tr('Selects the next guidance line. Switches autosteer off.')],
    ['#rn-cycleback', tr('Previous line'), tr('Selects the previous guidance line. Switches autosteer off.')],
    ['#rn-contour', tr('Contour'), tr('Guides beside the worked track, without a guidance line.')],
    ['#rn-contourlock', tr('Lock contour'), tr('Stays on the current contour line, does not jump to another one.')],
    ['#bn-abmenu', tr('Guidance lines'), tr('Grey: switches to the guidance line, the path goes off. Coloured: opens the menu for new lines and moving them.')],
    ['#bn-autorouter', tr('AutoRouter'), tr('Grey: switches to the saved path, the guidance line goes off. Coloured, or no saved path: opens the AutoRouter.')],
    ['#ln-autorouter', tr('AutoRouter'), tr('Works out the plan for the whole field: headland, passes and turns.')],
    ['#pb-closefield', tr('Close the field'), tr('Saves everything and closes the open field.')],
    ['#pb-erase', tr('Delete the work'), tr('Deletes the worked area of this field, after a question. The boundary, lines and plans stay.')],
    ['#pb-play', tr('Drive the path'), tr('Starts or stops driving along the selected path (plan).')],
    ['#pb-from', tr('Where to start'), tr('Where the path starts: at the beginning, at the last stop or at the nearest point.')],
    ['#pb-swap', tr('Reverse the path'), tr('Drives the path the other way, from the end to the beginning.')],
    ['#pb-files', tr('Saved paths'), tr('Opens the list of the saved paths and plans of the field.')],
    ['#bn-hide', tr('Bottom buttons'), tr('Hides or shows the bottom buttons, so more of the map is seen.')],
    ['#bn-flags', tr('Flags'), tr('Puts a flag at the place of the tractor or on the map.')],
    ['#bottomnav [data-cmd="track.snapPivot"]', tr('Line to the tractor'), tr('Moves the guidance line to where the tractor is now.')],
    ['#bottomnav [data-cmd="track.nudgeLeft"]', tr('Line to the left'), tr('Moves the guidance line a little to the left.')],
    ['#bottomnav [data-cmd="track.nudgeRight"]', tr('Line to the right'), tr('Moves the guidance line a little to the right.')],
    ['#bn-headland', tr('Headland'), tr('Switches the headland on or off.')],
    ['#bn-secheadland', tr('Sections at the headland'), tr('When on, the headland switches the sections off and on.')],
    ['#bn-tram', tr('Tram lines'), tr('Changes which tram lines are shown: all, lines only, outer only or none.')],
    ['#bottomnav [data-cmd="tool.resetHeading"]', tr('Implement straight'), tr('Puts the drawn trailed implement straight behind the tractor.')],
    ['#bottomnav [data-cmd="map.cycleColor"]', tr('Colour of the work'), tr('Changes the colour of the worked area.')],
    ['#bn-skiptoggle', tr('Skipping passes'), tr('How passes are skipped at a turn: normal, alternating or past the worked ones.')],
    ['#bn-skipcycle', tr('Passes to skip'), tr('How many passes are skipped at a U-turn.')],
    ['#bn-refnudge', tr('Move the original line'), tr('Moves the saved line itself, not only the pass being driven.')],
    ['#bn-quickab', tr('New line quickly'), tr('Makes a new guidance line while driving.')],
    ['#bn-tracks', tr('List of lines'), tr('All guidance lines: select, add, rename or delete.')],
    ['#sb-menu', tr('Menu'), tr('Opens or closes the menu on the left side.')],
    ['#ln-filemenu', tr('Main menu'), tr('Language, settings, simulator, reset, updates and help.')],
    ['#ln-screenalerts', tr('View and sounds'), tr('Display, on-screen buttons, day and night, and the sounds.')],
    ['#ln-tools', tr('Special functions'), tr('Wizards, charts, boundary tool, contour deletion and position offset.')],
    ['#ln-vehicle', tr('Vehicle and implement'), tr('Tractor and implement: measures, sections and saved profiles.')],
    ['#ln-autosteer', tr('Steering settings'), tr('Settings and tuning of the autosteer.')],
    ['#ln-fieldops', tr('Fields'), tr('Open, make or close a field.')],
    ['#ln-fieldtools', tr('Field tools'), tr('Boundary, headland, tram lines, paths, plan and deletion of the work. Needs an open field.')],
    ['#ln-network', tr('Connections'), tr('The connection with the GPS, NTRIP and the modules.')],
    ['#sb-fixbtn', tr('GPS data'), tr('Shows the position, satellites and accuracy.')],
  ];
  const isOn = b => {
    const op = tick && tick.op;
    switch (b.id) {
      case 'rn-steer': return !!(op && op.autoSteer);
      case 'rn-youturn': return !!(op && op.youturn);
      case 'rn-auto': return !!(op && op.sectionAuto);
      case 'rn-manual': return !!(op && op.sectionManual);
      case 'pb-play': return !!(recPath && recPath.isPlaying);
    }
    return false;
  };
  const box = document.createElement('div');
  box.id = 'hint';
  box.innerHTML = '<b></b><span></span>';
  document.body.appendChild(box);

  let press = null, hideTimer = 0, swallow = null;
  const find = t => {
    const b = t && t.closest && t.closest('button');
    if (!b) return null;
    const h = LIST.find(x => b.matches(x[0]));
    return h && { button: b, title: h[1], text: h[2] };
  };
  function show(p) {
    p.shown = true; swallow = p.button;
    box.firstChild.textContent = p.title; box.lastChild.textContent = p.text;
    box.style.left = box.style.top = '0px';
    box.classList.add('open');
    const r = zoomRect(p.button), b = zoomRect(box), W = window.innerWidth, H = window.innerHeight;
    // Beside a button at the left or right edge, above or below one at the bottom or the top.
    let x = r.left + r.width / 2 - b.width / 2, y = r.top - b.height - 10;
    if (r.right < W * 0.25 && r.bottom < H * 0.86) { x = r.right + 10; y = r.top + r.height / 2 - b.height / 2; }
    else if (r.left > W * 0.75 && r.bottom < H * 0.86) { x = r.left - b.width - 10; y = r.top + r.height / 2 - b.height / 2; }
    else if (y < 6) y = r.bottom + 10;
    box.style.left = Math.max(6, Math.min(W - b.width - 6, x)) / uiZoom + 'px';
    box.style.top = Math.max(6, Math.min(H - b.height - 6, y)) / uiZoom + 'px';
  }
  function hide(ms) { clearTimeout(hideTimer); hideTimer = setTimeout(() => box.classList.remove('open'), ms); }
  function end() { if (!press) return; clearTimeout(press.timer); if (press.shown) hide(1800); press = null; }

  window.addEventListener('pointerdown', e => {
    if (!e.isTrusted) return; // the press handed on below
    end(); swallow = null; clearTimeout(hideTimer); box.classList.remove('open');
    if (e.button) return;
    const h = find(e.target);
    if (!h || h.button.disabled || isOn(h.button)) return;
    e.stopImmediatePropagation();
    press = Object.assign(h, { id: e.pointerId, target: e.target, x: e.clientX, y: e.clientY });
    press.timer = setTimeout(show, HOLD_MS, press);
  }, true);
  window.addEventListener('pointerup', e => {
    const p = press;
    if (!p || e.pointerId !== p.id) return;
    end();
    const r = p.button.getBoundingClientRect(), at = e.clientX >= r.left - 8 && e.clientX <= r.right + 8 && e.clientY >= r.top - 8 && e.clientY <= r.bottom + 8;
    if (p.shown || !at) return;
    p.target.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, cancelable: true, composed: true, pointerId: p.id,
      pointerType: e.pointerType, isPrimary: true, button: 0, buttons: 1, clientX: p.x, clientY: p.y }));
  }, true);
  window.addEventListener('pointercancel', end, true);
  window.addEventListener('click', e => {
    if (swallow && swallow.contains(e.target)) { e.preventDefault(); e.stopImmediatePropagation(); }
    swallow = null;
  }, true);
  window.addEventListener('contextmenu', e => { if (find(e.target)) e.preventDefault(); }, true);
  return { shown: () => box.classList.contains('open') };
})();
