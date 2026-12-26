// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0
//
// Which bars the screen shows: the menu (left nav) behind its button while a field is open, and the
// bottom buttons, which can be hidden to leave the map free.

const ScreenLayout = (() => {
  const body = document.body.classList, KEY = 'bottomHidden';
  const hide = document.getElementById('bn-hide');
  function showBottom(hidden) {
    body.toggle('bottom-hidden', hidden);
    hide.textContent = hidden ? '▲' : '▼';
    try { localStorage.setItem(KEY, hidden ? '1' : ''); } catch (_) {}
    placeCorner();
  }
  let was = '';
  try { was = localStorage.getItem(KEY); } catch (_) {}
  showBottom(was === '1');
  for (const b of [hide, document.getElementById('sb-menu')]) b.addEventListener('pointerdown', e => e.stopPropagation());
  hide.addEventListener('click', () => showBottom(!body.contains('bottom-hidden')));
  document.getElementById('sb-menu').addEventListener('click', () => {
    const open = !body.contains('menu-open');
    body.toggle('menu-open', open);
    if (!open) lnCloseAll();
  });
  // A field opened or closed: the menu starts closed again.
  function onScene() {
    const has = !!(scene && scene.hasField);
    if (has !== body.contains('has-field')) { body.toggle('has-field', has); body.remove('menu-open'); }
  }
  return { onScene };
})();
