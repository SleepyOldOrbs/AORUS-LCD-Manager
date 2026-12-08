// Builds docs/design/mockups.json, the FigCraft command script for the redesign mockups.
//
//   node docs/design/build-mockups.mjs
//   figcraft-cli run docs/design/mockups.json --out docs/design/aorus-lcd-manager.figcraft
//   figcraft-cli export docs/design/aorus-lcd-manager.figcraft -o docs/design/ --format png --scale 2
//
// Every top-level frame is 650 px wide (the app window) and is named after the PNG it exports to.
// Thumbnails are stills from the starter GIFs plus two placeholder images for "My GIFs", all in
// docs/design/thumbs/, embedded in the script as base64 so mockups.json is self-contained.
// FigCraft numbers layers in creation order from 2 in a new document, which is how the image steps at
// the end find the rectangles they fill.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));

const C = {
  bg: '#13171E', chrome: '#0E1116', side: '#0F1318', card: '#1D242D', raised: '#232B35', well: '#0A0C10',
  border: '#303A46', borderStrong: '#3A4654', accent: '#89DFC7', accent2: '#9AF1D9', accentSoft: '#1C3532',
  onAccent: '#111A1C', text: '#EDF2F6', text2: '#B4C1CF', text3: '#8593A3', disabled: '#5F6B78',
  disabledFill: '#1A2028', warn: '#F2C27B', warnSoft: '#3A3022', tooltip: '#2A333E',
};
const UI = 'Segoe UI';
const ICONS = 'Segoe Fluent Icons';
const G = {
  screen: '\uE7F4', library: '\uE8F1', image: '\uEB9F', telemetry: '\uE9D9', chip: '\uE950',
  temp: '\uE9CA', clock: '\uEC4A', load: '\uE9D2', power: '\uE945', memClock: '\uE964', memLoad: '\uEEA1',
  addFolder: '\uE8F4', refresh: '\uE72C', openFolder: '\uE8DA', folder: '\uE8B7', open: '\uE838',
  check: '\uE930', warn: '\uE7BA', info: '\uE946', upload: '\uE898', export: '\uE896', pause: '\uE769',
  reset: '\uE7A7', bus: '\uE9F5', read: '\uE72C', minimize: '\uE921', maximize: '\uE922', close: '\uE8BB',
};

const W = 650;

// ---------- primitives ----------
const text = (s, o = {}) => {
  const n = {
    type: 'text', text: s, name: o.name,
    props: {
      fontFamily: o.family ?? UI, fontSize: o.size ?? 14, fontWeight: o.weight ?? 400, fill: o.color ?? C.text,
      ...(o.align ? { textAlign: o.align } : {}), ...(o.lineHeight ? { lineHeight: o.lineHeight } : {}),
      ...(o.props ?? {}),
    },
  };
  if (o.x !== undefined) { n.x = o.x; n.y = o.y; }
  if (o.width) n.width = o.width;
  return n;
};
const icon = (g, o = {}) => text(g, { ...o, family: ICONS, size: o.size ?? 16, name: o.name ?? 'icon' });
const rect = (x, y, w, h, o = {}) => ({
  type: 'rectangle', name: o.name ?? 'rect', x, y, width: w, height: h,
  props: {
    fill: o.fill ?? 'none', cornerRadius: o.radius ?? 0,
    ...(o.stroke ? { stroke: o.stroke, strokeWeight: o.strokeWeight ?? 1, strokeAlign: o.strokeAlign ?? 'inside' } : {}),
    ...(o.dashes ? { dashes: o.dashes } : {}), ...(o.opacity !== undefined ? { opacity: o.opacity } : {}),
  },
});
const ellipse = (x, y, w, h, o = {}) => ({
  type: 'ellipse', name: o.name ?? 'ellipse', x, y, width: w, height: h,
  props: { fill: o.fill ?? 'none', ...(o.stroke ? { stroke: o.stroke, strokeWeight: o.strokeWeight ?? 1, strokeAlign: 'inside' } : {}) },
});
// Auto layout frame. Without x/y it flows inside its auto layout parent.
const box = (children, o = {}) => {
  const n = {
    type: 'frame', name: o.name ?? 'box',
    props: {
      fill: o.fill ?? 'none', layout: o.dir ?? 'horizontal', gap: o.gap ?? 0, padding: o.padding ?? 0,
      crossAlign: o.cross ?? 'center', mainAlign: o.main ?? 'min',
      sizingH: o.width ? 'fixed' : (o.fillH ? 'fill' : 'hug'), sizingV: o.height ? 'fixed' : 'hug',
      cornerRadius: o.radius ?? 0,
      ...(o.stroke ? { stroke: o.stroke, strokeWeight: o.strokeWeight ?? 1, strokeAlign: 'inside' } : {}),
      ...(o.dashes ? { dashes: o.dashes } : {}), ...(o.opacity !== undefined ? { opacity: o.opacity } : {}),
      ...(o.props ?? {}),
    },
    children,
  };
  if (o.x !== undefined) { n.x = o.x; n.y = o.y; }
  if (o.width) n.width = o.width;
  if (o.height) n.height = o.height;
  return n;
};

// ---------- components ----------
function button(label, o = {}) {
  const kind = o.kind ?? 'secondary';
  const small = o.small ?? false;
  const style = {
    primary: { fill: C.accent, fg: C.onAccent, weight: 600 },
    secondary: { fill: C.raised, fg: C.text, stroke: C.borderStrong, weight: 400 },
    disabled: { fill: C.disabledFill, fg: C.disabled, stroke: C.border, weight: 400 },
    primaryDisabled: { fill: '#2A3A38', fg: '#6F8580', weight: 600 },
  }[kind];
  const kids = [];
  if (o.icon) kids.push(icon(o.icon, { size: small ? 13 : 14, color: o.iconColor ?? (kind === 'secondary' ? C.accent2 : style.fg) }));
  kids.push(text(label, { size: small ? 13 : 14, weight: style.weight, color: style.fg }));
  return box(kids, {
    name: `button: ${label}`, fill: style.fill, stroke: style.stroke, radius: 8, gap: 8,
    padding: small ? [6, 12, 6, 12] : [8, 16, 8, 16], props: { minHeight: small ? 32 : 36 }, x: o.x, y: o.y,
  });
}
const row = (children, o = {}) => box(children, { gap: 10, ...o, name: o.name ?? 'row' });
const col = (children, o = {}) => box(children, { dir: 'vertical', cross: 'min', ...o, name: o.name ?? 'column' });

function iconTile(g, x, y, size = 40, glyphSize = 20) {
  return box([icon(g, { size: glyphSize, color: C.accent2 })],
    { name: 'icon tile', x, y, width: size, height: size, fill: C.accentSoft, radius: Math.round(size / 4), main: 'center' });
}

// ---------- image bookkeeping ----------
const imageTargets = []; // {node, file}
function thumb(file, x, y, w, h, radius = 8) {
  const n = rect(x, y, w, h, { fill: C.well, radius, name: `thumbnail: ${file}` });
  imageTargets.push({ node: n, file });
  return n;
}

// ---------- window chrome and navigation ----------
function titleBar() {
  return [
    rect(0, 0, W, 32, { fill: C.chrome, name: 'title bar' }),
    icon(G.chip, { x: 12, y: 8, size: 14, color: C.accent2 }),
    text('AORUS LCD Manager', { x: 36, y: 7, size: 12, color: C.text2 }),
    icon(G.minimize, { x: W - 46 * 3 + 18, y: 11, size: 10, color: C.text2 }),
    icon(G.maximize, { x: W - 46 * 2 + 18, y: 11, size: 10, color: C.disabled }),
    icon(G.close, { x: W - 46 + 18, y: 11, size: 10, color: C.text2 }),
  ];
}

const NAV = [
  ['Screen', G.screen], ['Library', G.library], ['Image', G.image], ['GPU telemetry', G.telemetry],
];

// Tabs: brand header, then underline tabs. Content starts at y=176.
function tabsShell(selected) {
  const tabs = NAV.map(([label, g]) => {
    const on = label === selected;
    return box([
      row([icon(g, { size: 16, color: on ? C.accent2 : C.text3 }),
        text(label, { size: 14, weight: on ? 600 : 400, color: on ? C.text : C.text2 })], { gap: 8 }),
      rect(0, 0, 10, 3, { fill: C.accent, radius: 1.5, opacity: on ? 1 : 0, name: 'indicator' }),
    ], { name: `tab: ${label}`, dir: 'vertical', gap: 10, padding: [0, 10, 0, 10], cross: 'min', props: {} });
  });
  // Indicators stretch to the tab width.
  for (const t of tabs) t.children[1].props.sizingH = 'fill';
  return [
    ...titleBar(),
    box([icon(G.chip, { size: 20, color: C.onAccent })],
      { name: 'brand mark', x: 25, y: 54, width: 40, height: 40, fill: C.accent, radius: 10, main: 'center' }),
    text('AORUS LCD Manager', { x: 79, y: 51, size: 20, weight: 600 }),
    row([ellipse(0, 0, 8, 8, { fill: C.accent }), text('RTX 5080 MASTER ICE detected', { size: 13, color: C.text2 })],
      { x: 80, y: 80, gap: 8 }),
    box(tabs, { name: 'tabs', x: 15, y: 120, gap: 4, cross: 'max' }),
    rect(0, 152, W, 1, { fill: C.border, name: 'tabs divider' }),
  ];
}

// Sidebar: brand and navigation on the left, the board status at the bottom.
const SIDE = 150;
function sidebarShell(selected, height) {
  const items = NAV.map(([label, g], i) => {
    const on = label === selected;
    const y = 112 + i * 44;
    return [
      ...(on ? [rect(10, y, SIDE - 20, 38, { fill: C.card, radius: 8, name: 'nav selection' }),
        rect(10, y + 10, 3, 18, { fill: C.accent, radius: 1.5, name: 'nav indicator' })] : []),
      row([icon(g, { size: 16, color: on ? C.accent2 : C.text3 }),
        text(label, { size: 14, weight: on ? 600 : 400, color: on ? C.text : C.text2 })],
      { x: 24, y: y + 9, gap: 10, name: `nav: ${label}` }),
    ];
  }).flat();
  return [
    ...titleBar(),
    rect(0, 32, SIDE, height - 32, { fill: C.side, name: 'sidebar' }),
    rect(SIDE, 32, 1, height - 32, { fill: '#222A33', name: 'sidebar edge' }),
    box([icon(G.chip, { size: 18, color: C.onAccent })],
      { name: 'brand mark', x: 16, y: 52, width: 36, height: 36, fill: C.accent, radius: 9, main: 'center' }),
    text('AORUS', { x: 62, y: 50, size: 15, weight: 600 }),
    text('LCD Manager', { x: 62, y: 70, size: 12, color: C.text2 }),
    ...items,
    rect(16, height - 92, SIDE - 32, 1, { fill: '#222A33', name: 'status divider' }),
    ellipse(18, height - 73, 8, 8, { fill: C.accent }),
    text('RTX 5080 MASTER ICE detected', { x: 34, y: height - 79, width: SIDE - 46, size: 12, color: C.text2 }),
  ];
}

// ---------- views ----------
// Each view takes the content box (x, y, w) and returns {nodes, bottom}.

function sectionHeader(title, caption, x, y, w, right) {
  const nodes = [text(title, { x, y, size: 16, weight: 600 })];
  if (caption) nodes.push(text(caption, { x, y: y + 25, width: right ? w - 330 : w, size: 13, color: C.text2 }));
  if (right) nodes.push(box(right, { x: x + w - 330, y: y - 2, width: 330, gap: 8, main: 'max', name: 'section actions' }));
  return nodes;
}

const STARTER = [['Plasma', 'plasma'], ['Aurora', 'aurora'], ['Starfield', 'starfield'], ['Synthwave grid', 'synthwave-grid'],
  ['Rain', 'rain'], ['Embers', 'embers'], ['Stickman', 'stickman']];

function tile(name, file, x, y, tw, o = {}) {
  const th = tw * 17 / 32;
  const nodes = [];
  if (o.hover) nodes.push(rect(x - 3, y - 3, tw + 6, th + 6, { stroke: C.accent, strokeWeight: 2, radius: 10, name: 'hover ring' }));
  if (file) nodes.push(thumb(file, x, y, tw, th));
  else {
    nodes.push(rect(x, y, tw, th, { fill: '#161B22', stroke: C.border, radius: 8, dashes: [4, 3], name: 'unreadable thumbnail' }));
    nodes.push(icon(G.image, { x: x + tw / 2 - 12, y: y + th / 2 - 14, size: 24, color: C.disabled }));
  }
  if (file) nodes.push(rect(x, y, tw, th, { stroke: '#FFFFFF', radius: 8, opacity: 0.08, name: 'thumbnail edge' }));
  const label = o.problem
    ? row([icon(G.warn, { size: 13, color: C.warn }), text(name, { size: 13, color: C.text3 })], { x, y: y + th + 8, gap: 6 })
    : text(name, { x, y: y + th + 8, size: 13, weight: o.hover ? 600 : 400, color: o.hover ? C.accent2 : C.text });
  nodes.push(label);
  return { nodes, height: th + 8 + 18 };
}

function grid(items, x, y, w, cols, o = {}) {
  const gap = o.gap ?? 12;
  const tw = (w - gap * (cols - 1)) / cols;
  const nodes = [];
  let h = 0;
  items.forEach((it, i) => {
    const t = tile(it.name, it.file, x + (i % cols) * (tw + gap), y + Math.floor(i / cols) * (tw * 17 / 32 + 26 + 16), tw, it);
    nodes.push(...t.nodes);
    h = t.height;
  });
  const rows = Math.ceil(items.length / cols);
  return { nodes, bottom: y + rows * h + (rows - 1) * 16, tw };
}

function libraryView(x, y, w, o = {}) {
  const cols = o.cols ?? 3;
  const tw = o.tw ?? 192;
  const gridW = tw * cols + 12 * (cols - 1);
  const nodes = [];
  if (o.pageTitle) {
    nodes.push(text('Library', { x, y, size: 22, weight: 600 }));
    y += 46;
  }
  nodes.push(...sectionHeader('Starter animations',
    'Made for this panel and included with the app. Choose one to open it in Image.', x, y, w));
  y += 60;
  const g1 = grid(STARTER.map(([name, file]) => ({ name, file, hover: name === 'Aurora' })), x, y, gridW, cols);
  nodes.push(...g1.nodes);
  y = g1.bottom + 30;
  nodes.push(rect(x, y, w, 1, { fill: '#252D37', name: 'section divider' }));
  y += 22;

  if (o.empty) {
    nodes.push(...sectionHeader('My GIFs', null, x, y, w));
    y += 36;
    const cw = w, ch = 214;
    nodes.push(rect(x, y, cw, ch, { fill: '#171C23', stroke: C.borderStrong, radius: 12, dashes: [6, 4], name: 'empty state' }));
    nodes.push(box([icon(G.addFolder, { size: 24, color: C.accent2 })],
      { name: 'empty icon', x: x + cw / 2 - 26, y: y + 24, width: 52, height: 52, fill: C.accentSoft, radius: 26, main: 'center' }));
    nodes.push(text('Add a folder of your own GIFs', { x, y: y + 88, width: cw, size: 16, weight: 600, align: 'center' }));
    nodes.push(text('Choose one folder, such as where you save the GIFs you make. Its PNG, JPEG, BMP and GIF files show up here.',
      { x: x + (cw - 400) / 2, y: y + 114, width: 400, size: 13, color: C.text2, align: 'center' }));
    const bw = 136;
    nodes.push(button('Add folder…', { kind: 'primary', icon: G.addFolder, x: x + cw / 2 - bw / 2, y: y + 160 }));
    y += ch;
  } else {
    const actions = [button('Add folder…', { icon: G.addFolder, small: true }), button('Refresh', { icon: G.refresh, small: true }),
      button('Open folder', { icon: G.openFolder, small: true })];
    if (o.narrow) {
      nodes.push(text('My GIFs', { x, y, size: 16, weight: 600 }));
      nodes.push(row([icon(G.folder, { size: 13, color: C.text3 }), text('D:\\Pictures\\LCD GIFs  ·  3 files', { size: 13, color: C.text2 })],
        { x, y: y + 26, gap: 6 }));
      nodes.push(box(actions, { x, y: y + 54, gap: 8, name: 'section actions' }));
      y += 100;
    } else {
      nodes.push(text('My GIFs', { x, y, size: 16, weight: 600 }));
      nodes.push(row([icon(G.folder, { size: 13, color: C.text3 }), text('D:\\Pictures\\LCD GIFs  ·  3 files', { size: 13, color: C.text2 })],
        { x, y: y + 26, gap: 6 }));
      nodes.push(box(actions, { x: x + w - 400, y: y + 2, width: 400, gap: 8, main: 'max', name: 'section actions' }));
      y += 62;
    }
    const mine = [{ name: 'koi-pond.gif', file: 'koi-pond' }, { name: 'long-render.gif', file: null, problem: true },
      { name: 'sunset-drive.gif', file: 'sunset-drive' }];
    const g2 = grid(mine, x, y, gridW, cols);
    nodes.push(...g2.nodes);
    // Tooltip on the greyed item, as the pointer rests on it.
    const i = 1, th = tw * 17 / 32;
    const tx = x + (i % cols) * (tw + 12), ty = y + Math.floor(i / cols) * (th + 42);
    nodes.push({ type: 'vector', name: 'pointer', x: tx + tw * 0.62, y: ty + th - 30, path: 'M0 0 L0 16 L4 12.5 L6.8 19 L9.4 17.9 L6.7 11.6 L11.5 11.6 Z',
      props: { fill: '#FFFFFF', stroke: '#000000', strokeWeight: 1, strokeAlign: 'center' } });
    // Below the item's name, so no name is hidden.
    const tipW = 250, tipY = ty + th + 34;
    const tipX = Math.min(tx + 20, x + w - tipW);
    nodes.push(box([
      text('The GIF exceeds 256 frames or 96 MiB of decoded canvas data.', { size: 12, color: C.text, width: tipW - 24 }),
    ], { name: 'tooltip', dir: 'vertical', cross: 'min', x: tipX, y: tipY, width: tipW, padding: [7, 12, 8, 12],
      fill: C.tooltip, stroke: C.borderStrong, radius: 6 }));
    y = Math.max(g2.bottom, tipY + 48);
  }
  return { nodes, bottom: y };
}

function screenView(x, y, w) {
  const nodes = [];
  const ch = 104;
  nodes.push(rect(x, y, w, ch, { fill: C.card, stroke: C.border, radius: 12, name: 'current screen card' }));
  nodes.push(iconTile(G.screen, x + 20, y + 24, 56, 26));
  nodes.push(text('Current screen', { x: x + 92, y: y + 16, size: 13, color: C.text2 }));
  nodes.push(text('Uploaded animation', { x: x + 92, y: y + 34, size: 22, weight: 600, color: C.accent2 }));
  nodes.push(row([icon(G.check, { size: 13, color: C.accent2 }), text('Legacy LCD firmware F1.2', { size: 13, color: C.text2 })],
    { x: x + 92, y: y + 68, gap: 6 }));
  y += ch + 26;
  nodes.push(text('Select a screen', { x, y, size: 16, weight: 600 }));
  y += 34;
  const options = [['Original animation loop', true, false], ['Built-in screen 2', false, false], ['Uploaded animation', false, true]];
  for (const [label, selected, current] of options) {
    const h = 52;
    nodes.push(rect(x, y, w, h, {
      fill: selected ? '#18292A' : C.card, stroke: selected ? C.accent : C.border, strokeWeight: selected ? 1.5 : 1, radius: 10,
      name: `option: ${label}`,
    }));
    nodes.push(ellipse(x + 18, y + 16, 20, 20, { stroke: selected ? C.accent : C.text3, strokeWeight: 2 }));
    if (selected) nodes.push(ellipse(x + 23, y + 21, 10, 10, { fill: C.accent }));
    nodes.push(text(label, { x: x + 52, y: y + 14, size: 15, weight: selected ? 600 : 400 }));
    if (current) {
      nodes.push(box([text('On the LCD now', { size: 12, weight: 600, color: C.accent2 })],
        { name: 'current chip', x: x + w - 132, y: y + 14, width: 116, padding: [3, 10, 4, 10], fill: C.accentSoft, radius: 12, main: 'center' }));
    }
    y += h + 10;
  }
  y += 10;
  nodes.push(row([button('Apply screen', { kind: 'primary' }), button('Read panel', { icon: G.read }),
    button('Check bus access', { icon: G.bus })], { x, y, gap: 10 }));
  y += 36 + 22;
  nodes.push(row([icon(G.info, { size: 14, color: C.text3 }), text('Panel on. Screen confirmed by readback.', { size: 13, color: C.text2 })],
    { x, y, gap: 8 }));
  y += 20;
  return { nodes, bottom: y };
}

function slider(label, value, frac, x, y, w, disabled) {
  const on = disabled ? C.disabled : C.accent;
  return [
    text(label, { x, y, size: 13, color: disabled ? C.disabled : C.text2 }),
    text(value, { x: x + w - 60, y, width: 60, size: 13, color: disabled ? C.disabled : C.text, align: 'right' }),
    rect(x, y + 32, w, 4, { fill: C.border, radius: 2, name: 'slider track' }),
    rect(x, y + 32, Math.round(w * frac), 4, { fill: on, radius: 2, name: 'slider fill' }),
    ellipse(x + Math.round(w * frac) - 9, y + 25, 18, 18, { fill: disabled ? '#3A4350' : C.accent2, stroke: C.card, strokeWeight: 3 }),
  ];
}

function imageView(x, y, w, o = {}) {
  const busy = o.uploading;
  const nodes = [];
  nodes.push(text('320 × 170 panel preview · RGB565', { x, y, size: 16, weight: 600 }));
  nodes.push(text('koi-pond.gif  ·  480 × 255  ·  8 frames', { x, y: y + 25, size: 13, color: C.text2 }));
  nodes.push(box([button('Open image…', { kind: busy ? 'disabled' : 'primary', icon: G.open })],
    { x: x + w - 200, y: y + 4, width: 200, main: 'max', name: 'open action' }));
  y += 58;
  // Preview well: the panel at 1.2x (384 × 204), exactly 32:17.
  const wh = 236;
  nodes.push(rect(x, y, w, wh, { fill: C.well, stroke: C.border, radius: 12, name: 'preview well' }));
  const px = x + (w - 384) / 2, py = y + 16;
  nodes.push(thumb('koi-pond', px, py, 384, 204, 3));
  nodes.push(rect(px, py, 384, 204, { stroke: '#FFFFFF', radius: 3, opacity: 0.1, name: 'panel edge' }));
  nodes.push(box([icon(G.pause, { size: 12, color: busy ? C.disabled : C.text }), text('Pause', { size: 12, color: busy ? C.disabled : C.text })],
    { name: 'button: Pause', x: x + w - 86, y: y + wh - 40, gap: 6, padding: [5, 12, 5, 12], radius: 14,
      fill: busy ? C.disabledFill : '#1F262F', stroke: busy ? C.border : C.borderStrong }));
  y += wh + 14;
  // Crop card: heading and Reset crop, then the three sliders across the full width.
  const cardH = 106;
  nodes.push(rect(x, y, w, cardH, { fill: C.card, stroke: C.border, radius: 12, name: 'crop card' }));
  nodes.push(text('Crop', { x: x + 16, y: y + 15, size: 14, weight: 600, color: busy ? C.disabled : C.text }));
  nodes.push(box([button('Reset crop', { icon: G.reset, small: true, kind: busy ? 'disabled' : 'secondary', iconColor: busy ? C.disabled : undefined })],
    { x: x + w - 16 - 140, y: y + 10, width: 140, main: 'max', name: 'reset action' }));
  const sw = (w - 32 - 2 * 24) / 3;
  const sx = x + 16, sy = y + 52;
  nodes.push(...slider('Zoom', '1.25×', 0.083, sx, sy, sw, busy));
  nodes.push(...slider('Horizontal position', '50%', 0.5, sx + sw + 24, sy, sw, busy));
  nodes.push(...slider('Vertical position', '42%', 0.42, sx + 2 * (sw + 24), sy, sw, busy));
  y += cardH + 12;
  // Upload check.
  nodes.push(box([icon(G.check, { size: 15, color: C.accent2 }),
    text('Fits · 16,904 bytes · 8 frames at 250 ms · about 5 s to upload', { size: 13, color: C.text })],
  { name: 'upload check', x, y, width: w, gap: 10, padding: [9, 14, 9, 14], fill: '#162826', stroke: '#24433F', radius: 8 }));
  y += 38 + 16;
  if (busy) {
    nodes.push(rect(x, y, w, 70, { fill: C.card, stroke: C.border, radius: 12, name: 'upload progress card' }));
    nodes.push(row([icon(G.upload, { size: 14, color: C.accent2 }), text('Uploading page 23 of 67…', { size: 13, weight: 600 })],
      { x: x + 16, y: y + 14, gap: 8 }));
    nodes.push(text('34%', { x: x + w - 76, y: y + 14, width: 60, size: 13, color: C.text2, align: 'right' }));
    nodes.push(rect(x + 16, y + 46, w - 32, 6, { fill: C.border, radius: 3, name: 'progress track' }));
    nodes.push(rect(x + 16, y + 46, Math.round((w - 32) * 0.34), 6, { fill: C.accent, radius: 3, name: 'progress fill' }));
    y += 70 + 14;
  }
  nodes.push(box([
    // While uploading, the status line is the progress card's heading.
    ...(busy ? [] : [text('Preview uses the GIF’s frame delays', { size: 13, color: C.text2 })]),
    row([button('Export LCD payload…', { icon: G.export, kind: busy ? 'disabled' : 'secondary', iconColor: busy ? C.disabled : undefined }),
      button('Upload to LCD…', { icon: G.upload, kind: busy ? 'primaryDisabled' : 'primary' })], { gap: 10 }),
  ], { name: 'actions', x, y, width: w, main: busy ? 'max' : 'spaceBetween' }));
  y += 36;
  return { nodes, bottom: y };
}

function telemetryView(x, y, w) {
  const nodes = [];
  nodes.push(text('Live GPU telemetry', { x, y, size: 16, weight: 600 }));
  nodes.push(row([ellipse(0, 0, 8, 8, { fill: C.accent }), text('NVIDIA driver readings', { size: 13, color: C.text2 })],
    { x, y: y + 27, gap: 8 }));
  y += 58;
  const metrics = [['Temperature', G.temp, '54 °C'], ['Graphics clock', G.clock, '2,610 MHz'], ['GPU load', G.load, '37%'],
    ['GPU power', G.power, '212.4 W'], ['Memory clock', G.memClock, '15,001 MHz'], ['Memory load', G.memLoad, '21%']];
  const gap = 12, cw = (w - 2 * gap) / 3, ch = 100;
  metrics.forEach(([label, g, value], i) => {
    const cx = x + (i % 3) * (cw + gap), cy = y + Math.floor(i / 3) * (ch + gap);
    nodes.push(rect(cx, cy, cw, ch, { fill: C.card, stroke: C.border, radius: 12, name: `metric: ${label}` }));
    nodes.push(iconTile(g, cx + 16, cy + 16, 28, 15));
    nodes.push(text(label, { x: cx + 54, y: cy + 20, size: 13, color: C.text2 }));
    nodes.push(text(value, { x: cx + 16, y: cy + 52, size: 26, weight: 600, color: C.accent2 }));
  });
  y += 2 * ch + gap + 16;
  const fh = 148;
  nodes.push(rect(x, y, w, fh, { fill: C.card, stroke: C.border, radius: 12, name: 'LCD feed card' }));
  // Switch, on.
  nodes.push(rect(x + 18, y + 20, 44, 24, { fill: C.accent, radius: 12, name: 'switch track' }));
  nodes.push(ellipse(x + 18 + 44 - 21, y + 23, 18, 18, { fill: C.onAccent }));
  nodes.push(text('Show these readings on the LCD', { x: x + 74, y: y + 20, size: 15, weight: 600 }));
  nodes.push(box([button('Remove readings from LCD', { small: true })], { x: x + w - 18 - 230, y: y + 16, width: 230, main: 'max', name: 'remove action' }));
  nodes.push(row([ellipse(0, 0, 8, 8, { fill: C.accent }),
    text('Showing live readings on the LCD · updated 14:32:07', { size: 13, color: C.accent2 })], { x: x + 18, y: y + 60, gap: 8 }));
  nodes.push(text('Sends temperature, clocks, loads and power once a second while the app is open. The fan and FPS widgets are turned off because the driver does not report them. Turning this off removes the readings from the LCD. Both save the panel\'s LCD settings.',
    { x: x + 18, y: y + 86, width: w - 36, size: 12, color: C.text3 }));
  y += fh;
  return { nodes, bottom: y };
}

// ---------- frames ----------
const PAD = 25, CONTENT_Y = 176, BOTTOM = 28;
// The navigation comparison frames show a window of one fixed height, scrolled to the top, so the two
// options can be compared by how much of the Library each shows. The scroll bar marks the overflow.
const NAV_WINDOW = 760;
function scrollBar(top, visible, total) {
  const track = visible - 8;
  const thumbH = Math.max(40, Math.round(track * visible / total));
  return [rect(W - 9, top + 4, 4, thumbH, { fill: C.borderStrong, radius: 2, name: 'scroll bar' })];
}
function tabsFrame(name, selected, view, fixed) {
  const v = view(PAD, CONTENT_Y, W - 2 * PAD);
  const full = Math.ceil(v.bottom + BOTTOM);
  const h = fixed ?? full;
  const bar = fixed && full > fixed ? scrollBar(153, fixed - 153, full - 153) : [];
  return { name, height: h, children: [...tabsShell(selected), ...v.nodes, ...bar] };
}
function sidebarFrame(name, selected, view, fixed) {
  const cx = SIDE + 20;
  const v = view(cx, 56, W - cx - 20);
  const full = Math.max(Math.ceil(v.bottom + BOTTOM), 560);
  const h = fixed ?? full;
  const bar = fixed && full > fixed ? scrollBar(32, fixed - 32, full - 32) : [];
  return { name, height: h, children: [...sidebarShell(selected, h), ...v.nodes, ...bar] };
}

const frames = [
  tabsFrame('screen', 'Screen', screenView),
  tabsFrame('library', 'Library', (x, y, w) => libraryView(x, y, w)),
  tabsFrame('library-empty', 'Library', (x, y, w) => libraryView(x, y, w, { empty: true })),
  tabsFrame('image', 'Image', (x, y, w) => imageView(x, y, w)),
  tabsFrame('image-uploading', 'Image', (x, y, w) => imageView(x, y, w, { uploading: true })),
  tabsFrame('telemetry-feed', 'GPU telemetry', telemetryView),
  tabsFrame('nav-tabs', 'Library', (x, y, w) => libraryView(x, y, w), NAV_WINDOW),
  sidebarFrame('nav-sidebar', 'Library', (x, y, w) => libraryView(x, y, w, { cols: 2, tw: 224, pageTitle: true, narrow: true }), NAV_WINDOW),
];

// ---------- script ----------
const script = [];
let nextId = 2;
function assignIds(n) {
  n._id = nextId++;
  for (const c of n.children ?? []) assignIds(c);
}
function strip(n) {
  const { _id, children, ...rest } = n;
  for (const k of Object.keys(rest)) if (rest[k] === undefined) delete rest[k];
  return children ? { ...rest, children: children.map(strip) } : rest;
}
let fx = 0;
for (const f of frames) {
  const root = {
    type: 'frame', name: f.name, x: fx, y: 0, width: W, height: f.height,
    props: { fill: C.bg, clip: true }, children: f.children, select: false,
  };
  assignIds(root);
  script.push({ command: 'node.create', params: strip(root) });
  fx += W + 80;
}
// Each image is embedded once, then its fill is copied to the other rectangles that show it.
const byFile = new Map();
for (const { node, file } of imageTargets) byFile.set(file, [...(byFile.get(file) ?? []), node._id]);
for (const [file, ids] of byFile) {
  const data = fs.readFileSync(path.join(here, 'thumbs', `${file}.png`)).toString('base64');
  script.push({ command: 'image.place', params: { data, target: ids[0], mode: 'fill' } });
  if (ids.length > 1) {
    script.push({ command: 'fill.copy', params: { id: ids[0] } });
    script.push({ command: 'fill.paste', params: { ids: ids.slice(1) } });
  }
}
fs.writeFileSync(path.join(here, 'mockups.json'), JSON.stringify(script, null, 1) + '\n');
console.log(`${frames.length} frames, ${imageTargets.length} images, ids up to ${nextId - 1}`);
