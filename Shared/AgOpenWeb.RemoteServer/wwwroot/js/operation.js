'use strict';
// ---- Operation (Radnja): what is being done on the field — fertilising, spraying or tillage — with
// the product and the rate. The first line on the map is the work and the area covered, the second
// the product, the rate and the amount used. The choices are kept by the host (WorkOperation), which
// also writes the work to the job and colours the coverage.
const Operation = (() => {
  // The names are the operator's own words, as on the Windows program; they are not translated.
  const OWN = 'Vlastiti unos';
  const KINDS = {
    Gnojidba: ['Osnovna gnojidba', 'Predsjetvena', 'Prihrana 1', 'Prihrana 2', 'Folijarno'],
    Prskanje: ['Kukuruz', 'Pšenica', 'Soja', 'Ječam', 'Suncokret', 'Uljana repica', 'Lucerna', 'DTS', 'Tritikale'],
    Obrada: ['Oranje', 'Rotodrljanje', 'Tanjuranje', 'Podrivanje', 'Drljanje', 'Kultivacija', 'Sjetvospremanje'],
  };
  const FERTILISERS = ['NPK 7-20-30', 'NPK 15-15-15', 'UREA', 'KAN'];
  const SPRAYS = [
    'Adengo – zemljišni i rani folijarni herbicid (kukuruz)',
    'Laudis – folijarni herbicid za širokolisne korove (kukuruz)',
    'Equip – folijarni herbicid za uskolisne korove / sirak (kukuruz)',
    'Motivell Extra 6 OD – folijarni herbicid za uskolisne korove / sirak (kukuruz)',
    'Elumis Peak – kombinirani folijarni herbicid za sve korove (kukuruz)',
    'Alister New – jesenski/proljetni herbicid širokog spektra (pšenica)',
    'Tornado Forte – jesenski/proljetni herbicid širokog spektra (pšenica)',
    'Sekator OD – proljetni folijarni herbicid za širokolisne korove (pšenica)',
    'Biathlon 4D – proljetni folijarni herbicid za širokolisne korove (pšenica)',
    'Elatus Era – fungicid za zaštitu lista u proljeće (pšenica)',
    'Ascra Xpro – fungicid za zaštitu lista u proljeće (pšenica)',
    'Prosaro 250 EC – fungicid za zaštitu klasa u cvatnji (pšenica)',
    'Karate Zeon – insekticid za žitnog balca i lisne uši (pšenica)',
    'Decis 2,5 EC – insekticid širokog spektra (pšenica, kukuruz)',
    'Sencor WG 70 (ili Mistral 70 WG) – zemljišni herbicid prije nicanja (soja)',
    'Frontier X2 (ili Proman) – zemljišni partner herbicid prije nicanja (soja)',
    'Corum – folijarni herbicid za širokolisne korove (soja)',
    'Laguna 75 WG + Harmony SX – folijarna kombinacija za širokolisne korove (soja)',
    'Focus Ultra (ili Fusilade Forte) – folijarni herbicid za uskolisne korove / trave (soja)',
    'Vertimec 018 EC – akaricid protiv crvenog pauka / grinje (soja)',
  ];
  const $ = id => document.getElementById(id);
  const label = $('oplabel');
  let now = {}; // what is in force: { type, kind, product: {type: name}, rate: {type: number}, colors: {type|kind: #rgb}, useColor, save, name, note, color }

  const usesProduct = type => type !== 'Obrada';
  const unit = type => type === 'Prskanje' ? 'l' : 'kg';
  const key = (type, kind) => type + '|' + kind;
  function defaultColor(type, kind) {
    if (type === 'Gnojidba') return kind.startsWith('Prihrana') ? '#32cd32' : kind === 'Folijarno' ? '#ffa000' : '#0078ff';
    return type === 'Prskanje' ? '#c850dc' : type === 'Obrada' ? '#00a046' : '#ffa000';
  }

  // A list with a last entry to type something else.
  function choice(id, onChange) {
    const box = $(id), sel = document.createElement('select'), own = document.createElement('input');
    own.className = 'cfg-num'; own.type = 'text'; own.maxLength = 60; own.hidden = true;
    box.append(sel, own);
    sel.addEventListener('change', () => { own.hidden = sel.value !== OWN; if (!own.hidden) { own.value = ''; own.focus(); } onChange(); });
    own.addEventListener('input', onChange);
    return {
      get: () => sel.value === OWN ? own.value.trim() : sel.value,
      fill(items, value) {
        sel.replaceChildren(...[...items, OWN].map(i => { const o = document.createElement('option'); o.value = o.textContent = i; return o; }));
        const known = !value || items.includes(value);
        sel.value = known ? value || items[0] || OWN : OWN;
        own.hidden = sel.value !== OWN; own.value = known ? '' : value;
      },
    };
  }
  const type = choice('op-type', () => fillKind()), kind = choice('op-kind', () => showColor()), product = choice('op-prod', () => {});
  const nameOf = spray => spray.split(' – ')[0].trim();

  let colors = {};
  function fillKind(value) {
    const t = type.get();
    kind.fill(KINDS[t] || [], value);
    $('op-kindname').textContent = t === 'Prskanje' ? tr('Crop') : tr('Kind');
    const spray = t === 'Prskanje', products = spray ? SPRAYS : t === 'Obrada' ? [] : FERTILISERS;
    const old = (now.product || {})[t];
    product.fill(products, spray ? SPRAYS.find(s => nameOf(s) === old) || old : old);
    $('op-prodname').textContent = spray ? tr('Preparation') : tr('Fertiliser / product');
    $('op-ratename').textContent = spray ? tr('Rate (l/ha)') : tr('Rate (kg/ha)');
    const rate = (now.rate || {})[t];
    $('op-rate').value = rate > 0 ? rate : spray ? '' : 250;
    for (const e of document.querySelectorAll('#operation .op-prod')) e.hidden = !usesProduct(t);
    showColor();
  }
  function showColor() { $('op-color').value = colors[key(type.get(), kind.get())] || defaultColor(type.get(), kind.get()); }

  function open() {
    lnOpen('operation', 'ln-fieldops');
    colors = Object.assign({}, now.colors);
    type.fill(Object.keys(KINDS), now.type);
    fillKind(now.kind);
    $('op-usecolor').checked = now.useColor !== false;
    $('op-nosave').checked = now.save === false;
  }
  function apply(next) {
    if (!iHoldControl) { showToast(tr('Take control first')); return; }
    now = next;
    transport.send('operation.set|' + JSON.stringify(now));
    lnCloseAll();
    render();
  }
  function save() {
    const t = type.get(), k = kind.get();
    if (!t) { showToast(tr('Choose the operation')); return; }
    const p = usesProduct(t) ? product.get() : '', r = usesProduct(t) ? Math.max(0, Math.min(5000, parseFloat($('op-rate').value) || 0)) : 0;
    const rate = r > 0 ? num(r, r % 1 ? 1 : 0) + ' ' + unit(t) + '/ha' : '', useColor = $('op-usecolor').checked;
    apply({
      type: t, kind: k, product: Object.assign({}, now.product, usesProduct(t) ? { [t]: t === 'Prskanje' ? nameOf(p) : p } : null),
      rate: Object.assign({}, now.rate, usesProduct(t) ? { [t]: r } : null), colors, useColor, save: !$('op-nosave').checked,
      name: k ? t + ' - ' + k : t, note: [p, rate].filter(Boolean).join(', '),
      color: useColor ? colors[key(t, k)] || defaultColor(t, k) : '',
    });
  }

  const num = (v, d) => v.toLocaleString(document.documentElement.lang || undefined, { minimumFractionDigits: d, maximumFractionDigits: d });
  function render() {
    const on = !!(now.type && scene && scene.hasField);
    label.classList.toggle('open', on);
    if (!on) return;
    const ha = ((statusBar && statusBar.workedAreaSqM) || 0) / 10000, u = unit(now.type);
    const lines = [now.name, tr('Covered: {area}', { area: num(ha, 2) + ' ha' })];
    if (usesProduct(now.type)) {
      const p = (now.product || {})[now.type], r = (now.rate || {})[now.type];
      if (p) lines.push(p + (r > 0 ? ' (' + num(r, r % 1 ? 1 : 0) + ' ' + u + '/ha)' : ''));
      if (r > 0) lines.push(tr('Used: {amount}', { amount: num(ha * r, ha * r < 10 ? 1 : 0) + ' ' + u }));
    }
    const text = lines.join('\n');
    if (label.textContent !== text) label.textContent = text;
  }
  function load() { fetch('/operation').then(r => r.json()).then(o => { now = o || {}; render(); }).catch(() => {}); }

  $('op-color').addEventListener('input', e => { colors[key(type.get(), kind.get())] = e.target.value; $('op-usecolor').checked = true; });
  $('op-colordef').addEventListener('click', () => { delete colors[key(type.get(), kind.get())]; showColor(); });
  $('op-ok').addEventListener('click', save);
  $('op-none').addEventListener('click', () => apply(Object.assign({}, now, { type: '', kind: '', name: '', note: '', color: '' })));
  $('fo-operation').addEventListener('click', open);
  label.addEventListener('click', open);
  label.addEventListener('pointerdown', e => e.stopPropagation());
  load();
  setInterval(render, 1000);
  return { open, load };
})();
