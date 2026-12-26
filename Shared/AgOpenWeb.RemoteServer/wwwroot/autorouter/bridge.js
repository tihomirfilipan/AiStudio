// AgOpenWeb
// Copyright (C) 2024-2026 AgOpenWeb Contributors
// SPDX-License-Identifier: Apache-2.0
//
// Loaded before the AutoRouter page's own scripts (RemoteServerHost puts it there). The page
// talks to its program through chrome.webview, as in WebView2: here that is the parent page.
(() => {
  if (window.parent === window) return;
  const listeners = [];
  const webview = {
    postMessage(m) { window.parent.postMessage({ autorouter: m }, location.origin); },
    addEventListener(type, f) { if (type === 'message') listeners.push(f); },
  };
  window.addEventListener('message', e => {
    if (e.source !== window.parent || e.origin !== location.origin || !e.data || !e.data.autorouter) return;
    for (const f of listeners) f({ data: e.data.autorouter });
  });
  if (!window.chrome) window.chrome = {};
  try { window.chrome.webview = webview; } catch (_) {}
  if (window.chrome.webview !== webview) Object.defineProperty(window, 'chrome', { value: { webview } });
})();
