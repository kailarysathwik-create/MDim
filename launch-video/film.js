/**
 * MDim 3D Motion Graphic Launch Film (30.0s, 128 BPM)
 * Deterministic frame-by-frame Three.js WebGL2 + crisp Canvas2D typographic overlay.
 *
 * Exposes:
 *   window.__ready        boolean
 *   window.__totalFrames  number
 *   window.__fps          number
 *   window.__setFrame(i)  void  (renders exact deterministic frame i)
 */
import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';

const params = new URLSearchParams(location.search);
const WIDTH = Math.max(320, parseInt(params.get('w') || '1920', 10));
const HEIGHT = Math.max(240, parseInt(params.get('h') || '1080', 10));
const ASPECT = WIDTH / HEIGHT;
const IS_PORTRAIT = ASPECT < 0.85;

// ─── Color Palette (Noir Red) ────────────────────────────────────────────────
const C_BG = 0x050303;
const C_RED = 0xff1f35;
const C_RED_HEX = '#ff1f35';
const C_RED_SOFT = '#ff5c6c';
const C_WHITE = '#f3ede6';
const C_MUTED = 'rgba(243, 237, 230, 0.68)';

// ─── Math & Easing Helpers ───────────────────────────────────────────────────
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
const lerp = (a, b, t) => a + (b - a) * t;
const invLerp = (a, b, v) => clamp((v - a) / (b - a));
const smoothstep = (a, b, x) => {
  const t = invLerp(a, b, x);
  return t * t * (3 - 2 * t);
};
const easeOutCubic = (t) => 1 - Math.pow(1 - clamp(t), 3);
const easeOutExpo = (t) => (t >= 1 ? 1 : 1 - Math.pow(2, -10 * clamp(t)));
const easeInOutCubic = (t) => {
  t = clamp(t);
  return t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
};
const easeOutBack = (t) => {
  t = clamp(t);
  const c1 = 1.70158;
  const c3 = c1 + 1;
  return 1 + c3 * Math.pow(t - 1, 3) + c1 * Math.pow(t - 1, 2);
};
function hash1(n) {
  const s = Math.sin(n * 127.1 + 311.7) * 43758.5453123;
  return s - Math.floor(s);
}

// ─── Canvas Helpers ──────────────────────────────────────────────────────────
function roundRect(ctx, x, y, w, h, r) {
  const rr = Math.min(r, w / 2, h / 2);
  ctx.beginPath();
  ctx.moveTo(x + rr, y);
  ctx.arcTo(x + w, y, x + w, y + h, rr);
  ctx.arcTo(x + w, y + h, x, y + h, rr);
  ctx.arcTo(x, y + h, x, y, rr);
  ctx.arcTo(x, y, x + w, y, rr);
  ctx.closePath();
}

function makeGlowTexture(inner = 'rgba(255, 31, 53, 0.92)', mid = 'rgba(255, 31, 53, 0.25)') {
  const c = document.createElement('canvas');
  c.width = 256;
  c.height = 256;
  const g = c.getContext('2d');
  const grad = g.createRadialGradient(128, 128, 4, 128, 128, 126);
  grad.addColorStop(0.0, inner);
  grad.addColorStop(0.32, mid);
  grad.addColorStop(0.7, 'rgba(180, 10, 26, 0.06)');
  grad.addColorStop(1.0, 'rgba(0, 0, 0, 0)');
  g.fillStyle = grad;
  g.fillRect(0, 0, 256, 256);
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function makeSoftShadowTexture() {
  const c = document.createElement('canvas');
  c.width = 256;
  c.height = 256;
  const g = c.getContext('2d');
  const grad = g.createRadialGradient(128, 128, 10, 128, 128, 124);
  grad.addColorStop(0, 'rgba(0,0,0,0.88)');
  grad.addColorStop(0.55, 'rgba(0,0,0,0.42)');
  grad.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = grad;
  g.fillRect(0, 0, 256, 256);
  return new THREE.CanvasTexture(c);
}

function makeRoundedLogoTexture(img) {
  const size = 1024;
  const c = document.createElement('canvas');
  c.width = size;
  c.height = size;
  const g = c.getContext('2d');
  roundRect(g, 0, 0, size, size, 195);
  g.clip();
  g.drawImage(img, 0, 0, size, size);
  // Subtle crisp glass rim
  const rim = g.createLinearGradient(0, 0, size, size);
  rim.addColorStop(0, 'rgba(255, 220, 220, 0.45)');
  rim.addColorStop(0.35, 'rgba(255, 31, 53, 0.35)');
  rim.addColorStop(0.7, 'rgba(255, 255, 255, 0.08)');
  rim.addColorStop(1, 'rgba(255, 31, 53, 0.65)');
  g.strokeStyle = rim;
  g.lineWidth = 10;
  roundRect(g, 5, 5, size - 10, size - 10, 190);
  g.stroke();
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 4;
  return tex;
}

function makeFloorGridTexture() {
  const c = document.createElement('canvas');
  c.width = 512;
  c.height = 512;
  const g = c.getContext('2d');
  g.fillStyle = '#090506';
  g.fillRect(0, 0, 512, 512);
  g.strokeStyle = 'rgba(255, 31, 53, 0.14)';
  g.lineWidth = 1.5;
  const step = 64;
  for (let i = 0; i <= 512; i += step) {
    g.beginPath();
    g.moveTo(i, 0);
    g.lineTo(i, 512);
    g.stroke();
    g.beginPath();
    g.moveTo(0, i);
    g.lineTo(512, i);
    g.stroke();
  }
  g.strokeStyle = 'rgba(255, 240, 235, 0.04)';
  g.lineWidth = 1;
  g.beginPath();
  g.moveTo(256, 0);
  g.lineTo(256, 512);
  g.moveTo(0, 256);
  g.lineTo(512, 256);
  g.stroke();
  const tex = new THREE.CanvasTexture(c);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  tex.repeat.set(16, 16);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function makeKeyboardDeckTexture() {
  const w = 1024;
  const h = 640;
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  const g = c.getContext('2d');

  // Machined space-black anodized aluminum deck
  const baseGrad = g.createLinearGradient(0, 0, w, h);
  baseGrad.addColorStop(0, '#2a282a');
  baseGrad.addColorStop(0.5, '#1d1b1d');
  baseGrad.addColorStop(1, '#262225');
  g.fillStyle = baseGrad;
  g.fillRect(0, 0, w, h);

  // Subtle brushed metal lines
  g.fillStyle = 'rgba(255,255,255,0.015)';
  for (let y = 0; y < h; y += 3) g.fillRect(0, y, w, 1);

  // Speaker grilles
  g.fillStyle = 'rgba(0,0,0,0.55)';
  for (const sideX of [40, w - 92]) {
    for (let y = 66; y < 350; y += 8) {
      for (let x = sideX; x < sideX + 52; x += 8) {
        g.beginPath();
        g.arc(x + 2, y + 2, 1.5, 0, Math.PI * 2);
        g.fill();
      }
    }
  }

  // Recessed keyboard well
  const kx = 114;
  const ky = 54;
  const kw = w - 228;
  const kh = 312;
  g.fillStyle = '#0c0a0b';
  roundRect(g, kx, ky, kw, kh, 12);
  g.fill();
  g.strokeStyle = 'rgba(255, 255, 255, 0.08)';
  g.lineWidth = 2;
  g.stroke();

  // Backlit chiclet rows
  const rows = [
    { h: 28, n: 14 },
    { h: 46, n: 14 },
    { h: 46, n: 14 },
    { h: 46, n: 13 },
    { h: 46, n: 12 },
    { h: 48, widths: [1, 1, 1.2, 5.2, 1.2, 1, 1, 1] },
  ];
  let curY = ky + 12;
  const gap = 6;
  rows.forEach((row, ri) => {
    const innerW = kw - 24;
    if (row.widths) {
      const sum = row.widths.reduce((a, b) => a + b, 0);
      const totalGap = gap * (row.widths.length - 1);
      let cx = kx + 12;
      row.widths.forEach((uw) => {
        const kw1 = ((innerW - totalGap) * uw) / sum;
        drawKey(g, cx, curY, kw1, row.h, ri);
        cx += kw1 + gap;
      });
    } else {
      const totalGap = gap * (row.n - 1);
      const kw1 = (innerW - totalGap) / row.n;
      for (let i = 0; i < row.n; i++) {
        drawKey(g, kx + 12 + i * (kw1 + gap), curY, kw1, row.h, ri);
      }
    }
    curY += row.h + gap;
  });

  // Glass Force-Touch trackpad
  const tx = w / 2 - 175;
  const ty = 398;
  const tw = 350;
  const th = 205;
  const tpGrad = g.createLinearGradient(tx, ty, tx + tw, ty + th);
  tpGrad.addColorStop(0, '#232022');
  tpGrad.addColorStop(0.5, '#191618');
  tpGrad.addColorStop(1, '#262124');
  g.fillStyle = tpGrad;
  roundRect(g, tx, ty, tw, th, 16);
  g.fill();
  g.strokeStyle = 'rgba(255, 255, 255, 0.12)';
  g.lineWidth = 2;
  g.stroke();

  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 4;
  return tex;
}

function drawKey(g, x, y, w, h, rowIndex) {
  // Subtle crimson under-key glow seam
  g.fillStyle = rowIndex === 0 ? 'rgba(255, 31, 53, 0.25)' : 'rgba(255, 31, 53, 0.38)';
  roundRect(g, x - 0.5, y - 0.5, w + 1, h + 1, 5);
  g.fill();
  g.fillStyle = '#151315';
  roundRect(g, x + 1, y + 1, w - 2, h - 2, 4);
  g.fill();
  // Tiny subtle legend bar
  if (w > 34 && w < 100 && h > 30) {
    g.fillStyle = 'rgba(255, 200, 205, 0.42)';
    g.fillRect(x + w / 2 - 4, y + h / 2 - 1.5, 8, 2.5);
  }
}

// ─── Load Assets + Beat Data ─────────────────────────────────────────────────
function loadImage(src) {
  return new Promise((res, rej) => {
    const img = new Image();
    img.crossOrigin = 'anonymous';
    img.onload = () => res(img);
    img.onerror = rej;
    img.src = src;
  });
}

const [beatData, logoImg, bannerImg] = await Promise.all([
  fetch('./score_beats.json').then((r) => r.json()),
  loadImage('/assets/MDim-logo.png'),
  loadImage('/assets/MDim-banner.png'),
  document.fonts.ready.catch(() => null),
]);

const FPS = beatData.fps || 30;
const TOTAL_FRAMES = beatData.frames.length;
const DURATION = beatData.duration || TOTAL_FRAMES / FPS;

// ─── Renderer & Scene Setup ──────────────────────────────────────────────────
const glCanvas = document.getElementById('gl-canvas');
const hudCanvas = document.getElementById('hud-canvas');
glCanvas.width = WIDTH;
glCanvas.height = HEIGHT;
hudCanvas.width = WIDTH;
hudCanvas.height = HEIGHT;
const hctx = hudCanvas.getContext('2d');

const renderer = new THREE.WebGLRenderer({
  canvas: glCanvas,
  antialias: true,
  powerPreference: 'high-performance',
  preserveDrawingBuffer: true,
});
renderer.setPixelRatio(1);
renderer.setSize(WIDTH, HEIGHT, false);
renderer.outputColorSpace = THREE.SRGBColorSpace;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.24;

const scene = new THREE.Scene();
scene.background = new THREE.Color(C_BG);
scene.fog = new THREE.FogExp2(0x050303, 0.052);

const camera = new THREE.PerspectiveCamera(IS_PORTRAIT ? 48 : 38, ASPECT, 0.1, 90);
camera.position.set(0, 2.3, 9.8);

// ─── Studio Lighting (crisp rims so dark aluminum pops!) ────────────────────
const hemi = new THREE.HemisphereLight(0xf3ede6, 0x26060b, 0.95);
scene.add(hemi);

const keyLight = new THREE.DirectionalLight(0xfff4ea, 2.15);
keyLight.position.set(6, 9, 8);
scene.add(keyLight);

const rimRed = new THREE.DirectionalLight(0xff233a, 3.0);
rimRed.position.set(-7, 5.5, -5.5);
scene.add(rimRed);

const rimCool = new THREE.DirectionalLight(0xe6ecf5, 1.55);
rimCool.position.set(7.5, 4.0, -5.0);
scene.add(rimCool);

const fillBounce = new THREE.DirectionalLight(0xff6b78, 0.55);
fillBounce.position.set(0, -2, 6);
scene.add(fillBounce);

const beatPointMain = new THREE.PointLight(C_RED, 6.0, 22, 1.5);
beatPointMain.position.set(0, 2.4, 2.0);
scene.add(beatPointMain);

const beatPointBack = new THREE.PointLight(C_RED, 10.0, 24, 1.4);
beatPointBack.position.set(0, 2.8, -3.5);
scene.add(beatPointBack);

// ─── Shared Textures ─────────────────────────────────────────────────────────
const glowRedTex = makeGlowTexture('rgba(255, 45, 65, 0.95)', 'rgba(255, 22, 42, 0.30)');
const glowWarmTex = makeGlowTexture('rgba(255, 210, 200, 0.90)', 'rgba(255, 31, 53, 0.35)');
const softShadowTex = makeSoftShadowTexture();
const logoTex = makeRoundedLogoTexture(logoImg);

// Backdrop volumetric red aura dome
const bgAura = new THREE.Mesh(
  new THREE.PlaneGeometry(36, 20),
  new THREE.MeshBasicMaterial({
    map: glowRedTex,
    transparent: true,
    opacity: 0.38,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
bgAura.position.set(0, 3.6, -12.5);
scene.add(bgAura);

// Reflective obsidian floor fading seamlessly into #050303 void (zero seams, zero extra overlay plane!)
const floorTex = makeFloorGridTexture();
const floorAlphaCanvas = document.createElement('canvas');
floorAlphaCanvas.width = 512;
floorAlphaCanvas.height = 512;
const fag = floorAlphaCanvas.getContext('2d');
const faGrad = fag.createRadialGradient(256, 256, 30, 256, 256, 240);
faGrad.addColorStop(0.0, '#ffffff');
faGrad.addColorStop(0.45, '#b8b8b8');
faGrad.addColorStop(0.80, '#222222');
faGrad.addColorStop(1.0, '#000000');
fag.fillStyle = faGrad;
fag.fillRect(0, 0, 512, 512);
const floorAlphaTex = new THREE.CanvasTexture(floorAlphaCanvas);

const floorMat = new THREE.MeshStandardMaterial({
  map: floorTex,
  alphaMap: floorAlphaTex,
  transparent: true,
  color: 0xffffff,
  roughness: 0.30,
  metalness: 0.65,
  emissive: new THREE.Color(0x160205),
  emissiveIntensity: 0.38,
  depthWrite: false,
});
const floor = new THREE.Mesh(new THREE.PlaneGeometry(46, 46), floorMat);
floor.rotation.x = -Math.PI / 2;
floor.position.y = 0;
floor.renderOrder = -2;
scene.add(floor);

// ─── Shared Materials ────────────────────────────────────────────────────────
const metalDarkMat = new THREE.MeshStandardMaterial({
  color: 0x3b373a,
  metalness: 0.88,
  roughness: 0.26,
});
const metalSilverMat = new THREE.MeshStandardMaterial({
  color: 0x5c575c,
  metalness: 0.90,
  roughness: 0.22,
});
const bezelMat = new THREE.MeshStandardMaterial({
  color: 0x100e10,
  metalness: 0.65,
  roughness: 0.18,
});
const crimsonEdgeMat = new THREE.MeshBasicMaterial({
  color: C_RED,
  transparent: true,
  opacity: 0.92,
  blending: THREE.AdditiveBlending,
});

// ─── Floating Ambient Dust Particles (crimson/ivory glitter) ─────────────────
const DUST_COUNT = 220;
const dustGeo = new THREE.BufferGeometry();
const dustPos = new Float32Array(DUST_COUNT * 3);
const dustBase = new Float32Array(DUST_COUNT * 3);
const dustSpeed = new Float32Array(DUST_COUNT);
for (let i = 0; i < DUST_COUNT; i++) {
  const bx = (hash1(i * 3.1) - 0.5) * 20;
  const by = 0.2 + hash1(i * 7.3) * 8.5;
  const bz = -8.5 + hash1(i * 11.7) * 16;
  dustBase[i * 3] = dustPos[i * 3] = bx;
  dustBase[i * 3 + 1] = dustPos[i * 3 + 1] = by;
  dustBase[i * 3 + 2] = dustPos[i * 3 + 2] = bz;
  dustSpeed[i] = 0.3 + hash1(i * 5.9) * 0.9;
}
dustGeo.setAttribute('position', new THREE.BufferAttribute(dustPos, 3));
const dustPoints = new THREE.Points(
  dustGeo,
  new THREE.PointsMaterial({
    map: glowWarmTex,
    size: 0.13,
    transparent: true,
    opacity: 0.52,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
    color: 0xffb8bf,
  })
);
scene.add(dustPoints);

// ─── ACT 1: 9 Musical Equalizer Bars ─────────────────────────────────────────
const barsGroup = new THREE.Group();
barsGroup.position.set(0, 0, 0);
scene.add(barsGroup);
const eqBars = [];
const BAR_COUNT = 9;
for (let i = 0; i < BAR_COUNT; i++) {
  const x = (i - (BAR_COUNT - 1) / 2) * 0.54;
  const geo = new RoundedBoxGeometry(0.28, 1.0, 0.28, 3, 0.05);
  geo.translate(0, 0.5, 0);
  const mat = new THREE.MeshStandardMaterial({
    color: 0x6e030c,
    emissive: new THREE.Color(0xff0b22),
    emissiveIntensity: 1.95,
    roughness: 0.14,
    metalness: 0.45,
  });
  const bar = new THREE.Mesh(geo, mat);
  bar.position.set(x, 0, 0);
  barsGroup.add(bar);
  eqBars.push({ mesh: bar, baseX: x });
}
const barsAura = new THREE.Mesh(
  new THREE.PlaneGeometry(8.5, 5.2),
  new THREE.MeshBasicMaterial({
    map: glowRedTex,
    transparent: true,
    opacity: 0.42,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
barsAura.position.set(0, 1.8, -0.5);
barsGroup.add(barsAura);

// ─── Hero 3D MDim Logo Monolith (Act 1 + Act 6) ──────────────────────────────
const logoGroup = new THREE.Group();
logoGroup.position.set(0, 2.35, 0);
scene.add(logoGroup);

// Match slab corner radius exactly to rounded logo texture (no corner peek)
const logoBody = new THREE.Mesh(
  new RoundedBoxGeometry(2.14, 2.14, 0.22, 6, 0.42),
  new THREE.MeshStandardMaterial({
    color: 0x160507,
    emissive: new THREE.Color(0x52040d),
    emissiveIntensity: 0.55,
    metalness: 0.88,
    roughness: 0.14,
  })
);
logoGroup.add(logoBody);

const logoFace = new THREE.Mesh(
  new THREE.PlaneGeometry(2.16, 2.16),
  new THREE.MeshBasicMaterial({ map: logoTex, transparent: true })
);
logoFace.position.z = 0.114;
logoGroup.add(logoFace);

const logoFaceBack = logoFace.clone();
logoFaceBack.rotation.y = Math.PI;
logoFaceBack.position.z = -0.114;
logoGroup.add(logoFaceBack);

const logoHalo = new THREE.Mesh(
  new THREE.PlaneGeometry(6.8, 6.8),
  new THREE.MeshBasicMaterial({
    map: glowRedTex,
    transparent: true,
    opacity: 0.72,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
logoHalo.position.z = -0.16;
logoGroup.add(logoHalo);

// Expanding shockwave ring for ignition & beats
const shockRing = new THREE.Mesh(
  new THREE.TorusGeometry(1.15, 0.032, 12, 96),
  new THREE.MeshBasicMaterial({
    color: 0xff3b4e,
    transparent: true,
    opacity: 0,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
shockRing.position.set(0, 2.35, 0);
scene.add(shockRing);

// Thin orbital ASCII ring around logo for Act 6 finale
const haloRingGroup = new THREE.Group();
haloRingGroup.position.set(0, 2.35, 0);
scene.add(haloRingGroup);
const haloRingMat = new THREE.MeshBasicMaterial({
  color: 0xff283e,
  transparent: true,
  opacity: 0,
  blending: THREE.AdditiveBlending,
  depthWrite: false,
});
const ringOuter = new THREE.Mesh(new THREE.TorusGeometry(1.70, 0.013, 8, 128), haloRingMat);
const ringInner = new THREE.Mesh(new THREE.TorusGeometry(1.42, 0.008, 8, 96), haloRingMat);
ringInner.rotation.x = 0.45;
haloRingGroup.add(ringOuter, ringInner);

// ─── ACT 2: 3D Paid Card ($19/mo) + Shatter Shards + Laser Slash ─────────────
const paidGroup = new THREE.Group();
paidGroup.position.set(0, 2.35, 0.2);
scene.add(paidGroup);

const paidCanvas = document.createElement('canvas');
paidCanvas.width = 960;
paidCanvas.height = 560;
const pg = paidCanvas.getContext('2d');
function drawPaidCardTexture() {
  pg.clearRect(0, 0, 960, 560);
  // Frosted dark glass card
  const bg = pg.createLinearGradient(0, 0, 960, 560);
  bg.addColorStop(0, 'rgba(30, 22, 24, 0.96)');
  bg.addColorStop(1, 'rgba(14, 10, 12, 0.98)');
  pg.fillStyle = bg;
  roundRect(pg, 12, 12, 936, 536, 38);
  pg.fill();
  pg.strokeStyle = 'rgba(243, 237, 230, 0.28)';
  pg.lineWidth = 4;
  pg.stroke();

  // Top label
  pg.font = '700 28px Manrope, Segoe UI, sans-serif';
  pg.fillStyle = 'rgba(243, 237, 230, 0.56)';
  pg.textAlign = 'center';
  pg.fillText('TYPICAL MUSIC OVERLAY APPS', 480, 110);

  // Price
  pg.font = '700 132px Bodoni Moda, Georgia, serif';
  pg.fillStyle = '#f3ede6';
  pg.fillText('$19 / mo', 480, 268);

  // Subtitle
  pg.font = '600 32px Manrope, Segoe UI, sans-serif';
  pg.fillStyle = 'rgba(243, 237, 230, 0.65)';
  pg.fillText('Locked features · Subscriptions · Closed source', 480, 355);

  // Mock disabled CTA
  pg.fillStyle = 'rgba(243, 237, 230, 0.12)';
  roundRect(pg, 260, 405, 440, 84, 42);
  pg.fill();
  pg.strokeStyle = 'rgba(243, 237, 230, 0.28)';
  pg.lineWidth = 2;
  pg.stroke();
  pg.font = '700 28px Manrope, Segoe UI, sans-serif';
  pg.fillStyle = 'rgba(243, 237, 230, 0.72)';
  pg.fillText('Upgrade to Pro  →', 480, 457);
}
drawPaidCardTexture();
const paidTex = new THREE.CanvasTexture(paidCanvas);
paidTex.colorSpace = THREE.SRGBColorSpace;
paidTex.anisotropy = 4;

const paidSlab = new THREE.Mesh(
  new RoundedBoxGeometry(4.4, 2.55, 0.16, 4, 0.18),
  metalDarkMat
);
const paidFace = new THREE.Mesh(
  new THREE.PlaneGeometry(4.32, 2.50),
  new THREE.MeshBasicMaterial({ map: paidTex, transparent: true })
);
paidFace.position.z = 0.086;
paidGroup.add(paidSlab, paidFace);

// Crimson laser slash beam
const slashBeam = new THREE.Mesh(
  new THREE.PlaneGeometry(6.8, 0.09),
  new THREE.MeshBasicMaterial({
    color: 0xffeff0,
    transparent: true,
    opacity: 0,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
const slashGlow = new THREE.Mesh(
  new THREE.PlaneGeometry(7.2, 0.65),
  new THREE.MeshBasicMaterial({
    map: glowRedTex,
    transparent: true,
    opacity: 0,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
slashBeam.rotation.z = 0.48;
slashGlow.rotation.z = 0.48;
slashBeam.position.set(0, 2.35, 0.55);
slashGlow.position.set(0, 2.35, 0.52);
scene.add(slashBeam, slashGlow);

// Shatter shards emitted when paid card splits
const shardGroup = new THREE.Group();
scene.add(shardGroup);
const shards = [];
for (let i = 0; i < 36; i++) {
  const s = new THREE.Mesh(
    new THREE.OctahedronGeometry(0.11 + hash1(i * 4.2) * 0.18, 0),
    new THREE.MeshStandardMaterial({
      color: i % 3 === 0 ? 0xff283e : 0x2b2427,
      emissive: i % 3 === 0 ? new THREE.Color(0xff142c) : new THREE.Color(0x000000),
      emissiveIntensity: i % 3 === 0 ? 1.8 : 0,
      metalness: 0.78,
      roughness: 0.25,
      transparent: true,
      opacity: 0,
    })
  );
  const bx = (hash1(i * 2.1) - 0.5) * 3.8;
  const by = 2.35 + (hash1(i * 5.7) - 0.5) * 2.0;
  const angle = Math.atan2(by - 2.35, bx) + (hash1(i * 9.3) - 0.5) * 0.8;
  const spd = 2.2 + hash1(i * 3.9) * 5.2;
  shards.push({
    mesh: s,
    bx,
    by,
    vx: Math.cos(angle) * spd,
    vy: Math.sin(angle) * spd + 1.2,
    vz: (hash1(i * 8.1) - 0.35) * 4.2,
    rx: (hash1(i * 6.3) - 0.5) * 8,
    ry: (hash1(i * 1.7) - 0.5) * 8,
  });
  shardGroup.add(s);
}

// ─── Sculpted 3D DESKTOP MONITOR MOCKUP ──────────────────────────────────────
const deskScreenCanvas = document.createElement('canvas');
deskScreenCanvas.width = 1280;
deskScreenCanvas.height = 720;
const dctx = deskScreenCanvas.getContext('2d');
const deskScreenTex = new THREE.CanvasTexture(deskScreenCanvas);
deskScreenTex.colorSpace = THREE.SRGBColorSpace;
deskScreenTex.anisotropy = 4;

const desktopRig = new THREE.Group();
scene.add(desktopRig);

// Monitor back chassis
const monW = 5.4;
const monH = 3.12;
const monY = 2.55;
const monBody = new THREE.Mesh(
  new RoundedBoxGeometry(monW + 0.16, monH + 0.16, 0.22, 4, 0.08),
  metalDarkMat
);
monBody.position.set(0, monY, -0.10);
desktopRig.add(monBody);

// Slim front metallic edge highlight
const monRim = new THREE.Mesh(
  new RoundedBoxGeometry(monW + 0.18, monH + 0.18, 0.04, 3, 0.07),
  metalSilverMat
);
monRim.position.set(0, monY, -0.005);
desktopRig.add(monRim);

// Inner glass bezel
const monBezel = new THREE.Mesh(
  new RoundedBoxGeometry(monW + 0.08, monH + 0.08, 0.03, 3, 0.04),
  bezelMat
);
monBezel.position.set(0, monY, 0.016);
desktopRig.add(monBezel);

// Active Display Panel
const monScreen = new THREE.Mesh(
  new THREE.PlaneGeometry(monW - 0.08, monH - 0.08),
  new THREE.MeshBasicMaterial({ map: deskScreenTex })
);
monScreen.position.set(0, monY, 0.036);
desktopRig.add(monScreen);

// Monitor rear LED halo glow (casts ambient crimson wall aura)
const monBackGlow = new THREE.Mesh(
  new THREE.PlaneGeometry(monW + 3.6, monH + 2.8),
  new THREE.MeshBasicMaterial({
    map: glowRedTex,
    transparent: true,
    opacity: 0.72,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
monBackGlow.position.set(0, monY, -0.35);
desktopRig.add(monBackGlow);

// Thin crimson LED perimeter edge behind display
const monEdgeStrip = new THREE.Mesh(
  new RoundedBoxGeometry(monW + 0.24, monH + 0.24, 0.035, 3, 0.09),
  crimsonEdgeMat
);
monEdgeStrip.position.set(0, monY, -0.22);
desktopRig.add(monEdgeStrip);

// Sculpted L-Stand Neck + Weighted Base
const standNeck = new THREE.Mesh(
  new RoundedBoxGeometry(0.46, 1.38, 0.16, 3, 0.04),
  metalSilverMat
);
standNeck.position.set(0, 0.76, -0.38);
standNeck.rotation.x = 0.08;
desktopRig.add(standNeck);

const standArm = new THREE.Mesh(
  new RoundedBoxGeometry(0.48, 0.16, 0.42, 3, 0.03),
  metalDarkMat
);
standArm.position.set(0, 1.44, -0.25);
desktopRig.add(standArm);

const standBase = new THREE.Mesh(
  new RoundedBoxGeometry(1.92, 0.085, 1.05, 4, 0.038),
  metalSilverMat
);
standBase.position.set(0, 0.045, -0.18);
desktopRig.add(standBase);

const deskShadow = new THREE.Mesh(
  new THREE.PlaneGeometry(6.8, 3.0),
  new THREE.MeshBasicMaterial({ map: softShadowTex, transparent: true, opacity: 0.85, depthWrite: false })
);
deskShadow.rotation.x = -Math.PI / 2;
deskShadow.position.set(0, 0.008, 0.0);
desktopRig.add(deskShadow);

// ─── Sculpted 3D LAPTOP MOCKUP ───────────────────────────────────────────────
const lapScreenCanvas = document.createElement('canvas');
lapScreenCanvas.width = 1280;
lapScreenCanvas.height = 800;
const lctx = lapScreenCanvas.getContext('2d');
const lapScreenTex = new THREE.CanvasTexture(lapScreenCanvas);
lapScreenTex.colorSpace = THREE.SRGBColorSpace;
lapScreenTex.anisotropy = 4;
const kbTex = makeKeyboardDeckTexture();

const laptopRig = new THREE.Group();
scene.add(laptopRig);

const lapW = 4.05;
const lapD = 2.62;

// Base chassis deck
const lapBase = new THREE.Mesh(
  new RoundedBoxGeometry(lapW, 0.125, lapD, 4, 0.045),
  metalDarkMat
);
lapBase.position.set(0, 0.065, 0);
laptopRig.add(lapBase);

const lapDeckTop = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW - 0.12, lapD - 0.12),
  new THREE.MeshStandardMaterial({
    map: kbTex,
    roughness: 0.42,
    metalness: 0.55,
    emissive: new THREE.Color(0x28060a),
    emissiveIntensity: 0.55,
  })
);
lapDeckTop.rotation.x = -Math.PI / 2;
lapDeckTop.position.set(0, 0.13, 0);
laptopRig.add(lapDeckTop);

// Chrome/silver chamfer front lip
const lapFrontTrim = new THREE.Mesh(
  new RoundedBoxGeometry(lapW - 0.04, 0.025, 0.04, 2, 0.01),
  metalSilverMat
);
lapFrontTrim.position.set(0, 0.09, lapD / 2 - 0.01);
laptopRig.add(lapFrontTrim);

// Hinge barrel
const lapHingePivot = new THREE.Group();
lapHingePivot.position.set(0, 0.13, -lapD / 2 + 0.08);
laptopRig.add(lapHingePivot);

const hingeBar = new THREE.Mesh(
  new THREE.CylinderGeometry(0.055, 0.055, lapW * 0.62, 20),
  bezelMat
);
hingeBar.rotation.z = Math.PI / 2;
lapHingePivot.add(hingeBar);

// Opened lid (~110 deg from closed -> -0.34 rad tilted back from vertical)
const lidPivot = new THREE.Group();
lidPivot.rotation.x = -0.32;
lapHingePivot.add(lidPivot);

const lidH = 2.55;
const lidShell = new THREE.Mesh(
  new RoundedBoxGeometry(lapW, lidH, 0.075, 4, 0.04),
  metalSilverMat
);
lidShell.position.set(0, lidH / 2 + 0.02, -0.02);
lidPivot.add(lidShell);

const lidBezel = new THREE.Mesh(
  new RoundedBoxGeometry(lapW - 0.06, lidH - 0.06, 0.022, 3, 0.03),
  bezelMat
);
lidBezel.position.set(0, lidH / 2 + 0.02, 0.016);
lidPivot.add(lidBezel);

const lapScreen = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW - 0.22, lidH - 0.28),
  new THREE.MeshBasicMaterial({ map: lapScreenTex })
);
lapScreen.position.set(0, lidH / 2 + 0.04, 0.031);
lidPivot.add(lapScreen);

// Backside glowing MDim emblem on lid
const lidBackLogo = new THREE.Mesh(
  new THREE.PlaneGeometry(0.68, 0.68),
  new THREE.MeshBasicMaterial({ map: logoTex, transparent: true, opacity: 0.9 })
);
lidBackLogo.rotation.y = Math.PI;
lidBackLogo.position.set(0, lidH / 2 + 0.05, -0.062);
lidPivot.add(lidBackLogo);

const lapBackGlow = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW + 2.8, lidH + 2.0),
  new THREE.MeshBasicMaterial({
    map: glowRedTex,
    transparent: true,
    opacity: 0.55,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
lapBackGlow.position.set(0, lidH / 2 + 0.1, -0.25);
lidPivot.add(lapBackGlow);

const lapShadow = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW + 2.2, lapD + 1.8),
  new THREE.MeshBasicMaterial({ map: softShadowTex, transparent: true, opacity: 0.82, depthWrite: false })
);
lapShadow.rotation.x = -Math.PI / 2;
lapShadow.position.set(0, 0.008, 0);
laptopRig.add(lapShadow);

// ─── 3D ASCII PARTICLE MUSIC NOTE VISUALIZER (460 Morphing Glyphs!) ─────────
function sampleTrebleClef(n) {
  const pts = [];
  for (let i = 0; i < n; i++) {
    const u = i / n;
    let x = 0, y = 0, z = (hash1(i * 13.1) - 0.5) * 0.24;
    if (u < 0.34) {
      // Spiral belly
      const a = (u / 0.34) * Math.PI * 2.55 - 0.3;
      const r = 0.26 + (u / 0.34) * 0.32;
      x = Math.cos(a) * r + 0.04;
      y = Math.sin(a) * r - 0.24;
    } else if (u < 0.62) {
      // Upper loop
      const t = (u - 0.34) / 0.28;
      const a = t * Math.PI * 1.45 - Math.PI * 0.2;
      x = Math.cos(a) * 0.26 + 0.09;
      y = 0.45 + Math.sin(a) * 0.52;
    } else if (u < 0.90) {
      // Central S-stem
      const t = (u - 0.62) / 0.28;
      y = lerp(1.02, -0.95, t);
      x = Math.sin(t * Math.PI * 2.0) * 0.14 - 0.04;
    } else {
      // Bottom curl ball
      const t = (u - 0.90) / 0.10;
      const a = t * Math.PI * 1.8;
      x = -0.22 + Math.cos(a) * 0.15;
      y = -0.88 + Math.sin(a) * 0.15;
    }
    const spread = (hash1(i * 7.7) - 0.5) * 0.075;
    pts.push(x + spread, y + spread, z);
  }
  return pts;
}

function sampleEighthNote(n) {
  const pts = [];
  for (let i = 0; i < n; i++) {
    const u = i / n;
    let x = 0, y = 0, z = (hash1(i * 19.3) - 0.5) * 0.24;
    if (u < 0.38) {
      // Filled tilted notehead oval
      const a = hash1(i * 3.7) * Math.PI * 2;
      const r = Math.sqrt(hash1(i * 5.3));
      const lx = Math.cos(a) * 0.38 * r;
      const ly = Math.sin(a) * 0.26 * r;
      const ca = Math.cos(0.35), sa = Math.sin(0.35);
      x = lx * ca - ly * sa - 0.22;
      y = lx * sa + ly * ca - 0.58;
    } else if (u < 0.72) {
      // Vertical stem
      const t = (u - 0.38) / 0.34;
      x = 0.14 + (hash1(i * 2.9) - 0.5) * 0.075;
      y = lerp(-0.52, 0.88, t);
    } else {
      // Flowing flag
      const t = (u - 0.72) / 0.28;
      x = 0.14 + Math.sin(t * Math.PI * 0.88) * 0.55;
      y = 0.88 - t * 0.82 - Math.sin(t * Math.PI) * 0.08;
    }
    pts.push(x, y, z);
  }
  return pts;
}

function sampleBeamedNotes(n) {
  const pts = [];
  for (let i = 0; i < n; i++) {
    const u = i / n;
    let x = 0, y = 0, z = (hash1(i * 23.1) - 0.5) * 0.26;
    if (u < 0.22) {
      const a = hash1(i * 4.1) * Math.PI * 2;
      const r = Math.sqrt(hash1(i * 9.7));
      x = -0.58 + Math.cos(a) * 0.28 * r;
      y = -0.62 + Math.sin(a) * 0.20 * r;
    } else if (u < 0.44) {
      const a = hash1(i * 6.3) * Math.PI * 2;
      const r = Math.sqrt(hash1(i * 11.3));
      x = 0.42 + Math.cos(a) * 0.28 * r;
      y = -0.45 + Math.sin(a) * 0.20 * r;
    } else if (u < 0.60) {
      const t = (u - 0.44) / 0.16;
      x = -0.34 + (hash1(i * 1.9) - 0.5) * 0.06;
      y = lerp(-0.56, 0.70, t);
    } else if (u < 0.76) {
      const t = (u - 0.60) / 0.16;
      x = 0.66 + (hash1(i * 3.3) - 0.5) * 0.06;
      y = lerp(-0.38, 0.88, t);
    } else {
      // Double slanted beams
      const t = (u - 0.76) / 0.24;
      const beamIdx = i % 2;
      const s = beamIdx === 0 ? t : t;
      x = lerp(-0.36, 0.68, s);
      y = lerp(0.68, 0.86, s) - beamIdx * 0.22;
    }
    pts.push(x, y, z);
  }
  return pts;
}

const ASCII_COUNT = 460;
const shapeTreble = sampleTrebleClef(ASCII_COUNT);
const shapeEighth = sampleEighthNote(ASCII_COUNT);
const shapeBeamed = sampleBeamedNotes(ASCII_COUNT);
const allShapes = [shapeTreble, shapeEighth, shapeBeamed];

// Make crisp ASCII glyph sprite sheet textures (8 chars on individual canvas sprites via Instanced/Points)
const GLYPHS = ['@', '#', '%', '*', '+', '♪', '♫', ':'];
const glyphMats = GLYPHS.map((ch, idx) => {
  const c = document.createElement('canvas');
  c.width = 64;
  c.height = 64;
  const g = c.getContext('2d');
  g.clearRect(0, 0, 64, 64);
  g.font = '700 44px "JetBrains Mono", Consolas, monospace';
  g.textAlign = 'center';
  g.textBaseline = 'middle';
  g.shadowColor = '#ff1f35';
  g.shadowBlur = 12;
  g.fillStyle = idx % 3 === 0 ? '#fff5f3' : idx % 3 === 1 ? '#ff3a4d' : '#ff99a3';
  g.fillText(ch, 32, 34);
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace;
  return new THREE.SpriteMaterial({
    map: t,
    transparent: true,
    opacity: 0.96,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  });
});

const noteRig = new THREE.Group();
noteRig.position.set(0, 3.2, 0.6);
noteRig.renderOrder = 4;
scene.add(noteRig);

const asciiSprites = [];
for (let i = 0; i < ASCII_COUNT; i++) {
  const sp = new THREE.Sprite(glyphMats[i % glyphMats.length]);
  sp.scale.set(0.16, 0.16, 0.16);
  sp.renderOrder = 4;
  noteRig.add(sp);
  // Precomputed radial scatter unit vector per particle
  const th = hash1(i * 15.7) * Math.PI * 2;
  const ph = (hash1(i * 21.3) - 0.5) * Math.PI;
  asciiSprites.push({
    sp,
    phase: hash1(i * 4.9),
    dx: Math.cos(th) * Math.cos(ph),
    dy: Math.sin(ph),
    dz: Math.sin(th) * Math.cos(ph),
    dist: 0.8 + hash1(i * 8.9) * 1.9,
  });
}

// ─── Screen Content Renderers (Live Desktop & Laptop CanvasTextures) ─────────
function drawEdgeGlow(g, w, h, t, mode, bass, thickness = 38) {
  const pad = thickness;
  const pulse = 1 + bass * 0.65;
  const alpha = clamp(0.45 + bass * 0.5, 0, 1);

  if (mode === 'ascii') {
    g.save();
    g.font = '700 18px "JetBrains Mono", Consolas, monospace';
    const ramp = ' .:-=+*#%@';
    const step = 22;
    for (let x = 14; x < w - 10; x += step) {
      for (const y of [20, 42, h - 36, h - 14]) {
        const wave = 0.5 + 0.5 * Math.sin(x * 0.015 + t * 5.2 + (y > h / 2 ? 2.1 : 0));
        const e = clamp(wave * (0.45 + bass * 0.85), 0.1, 0.99);
        const ch = ramp[Math.floor(e * (ramp.length - 1))];
        g.fillStyle = e > 0.72 ? '#f3ede6' : `rgba(255, 31, 53, ${0.35 + e * 0.65})`;
        g.fillText(ch, x, y);
      }
    }
    for (let y = 62; y < h - 56; y += step) {
      for (const x of [14, 34, w - 42, w - 20]) {
        const wave = 0.5 + 0.5 * Math.cos(y * 0.018 - t * 4.5 + (x > w / 2 ? 1.4 : 0));
        const e = clamp(wave * (0.45 + bass * 0.85), 0.1, 0.99);
        const ch = ramp[Math.floor(e * (ramp.length - 1))];
        g.fillStyle = e > 0.72 ? '#f3ede6' : `rgba(255, 31, 53, ${0.35 + e * 0.65})`;
        g.fillText(ch, x, y);
      }
    }
    g.restore();
    return;
  }

  g.save();
  const topGrad = g.createLinearGradient(0, 0, 0, pad * 2.2 * pulse);
  topGrad.addColorStop(0, `rgba(255, 31, 53, ${0.88 * alpha})`);
  topGrad.addColorStop(0.5, `rgba(255, 31, 53, ${0.22 * alpha})`);
  topGrad.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = topGrad;
  g.fillRect(0, 0, w, pad * 2.2 * pulse);

  const botGrad = g.createLinearGradient(0, h, 0, h - pad * 2.4 * pulse);
  botGrad.addColorStop(0, mode === 'night' ? `rgba(255, 31, 53, ${0.95 * alpha})` : `rgba(255, 80, 96, ${0.78 * alpha})`);
  botGrad.addColorStop(0.5, `rgba(255, 31, 53, ${0.24 * alpha})`);
  botGrad.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = botGrad;
  g.fillRect(0, h - pad * 2.4 * pulse, w, pad * 2.4 * pulse);

  const lGrad = g.createLinearGradient(0, 0, pad * 2.0 * pulse, 0);
  lGrad.addColorStop(0, `rgba(255, 31, 53, ${0.82 * alpha})`);
  lGrad.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = lGrad;
  g.fillRect(0, 0, pad * 2.0 * pulse, h);

  const rGrad = g.createLinearGradient(w, 0, w - pad * 2.0 * pulse, 0);
  rGrad.addColorStop(0, `rgba(255, 31, 53, ${0.82 * alpha})`);
  rGrad.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = rGrad;
  g.fillRect(w - pad * 2.0 * pulse, 0, pad * 2.0 * pulse, h);

  // Moving orbital highlight for Flow / Ripple
  const ang = t * 1.65;
  const hx = w / 2 + Math.cos(ang) * (w * 0.48);
  const hy = h / 2 + Math.sin(ang) * (h * 0.48);
  const orb = g.createRadialGradient(hx, hy, 10, hx, hy, mode === 'night' ? 460 : 340);
  orb.addColorStop(0, 'rgba(255, 220, 222, 0.35)');
  orb.addColorStop(0.35, 'rgba(255, 31, 53, 0.28)');
  orb.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = orb;
  g.fillRect(0, 0, w, h);

  if (mode === 'ripple') {
    const waveR = ((t * 1.7) % 1) * (w * 0.52);
    g.strokeStyle = `rgba(255, 90, 105, ${0.55 * (1 - ((t * 1.7) % 1))})`;
    g.lineWidth = 6;
    g.beginPath();
    g.arc(w / 2, h, waveR, Math.PI, Math.PI * 2);
    g.stroke();
  }
  g.restore();
}

function drawDesktopScreen(t, bass, kick, subMode) {
  const w = 1280;
  const h = 720;
  dctx.fillStyle = subMode === 'night' ? '#040202' : '#080506';
  dctx.fillRect(0, 0, w, h);

  // Subtle wallpaper vignette
  const wg = dctx.createRadialGradient(w / 2, h / 2, 60, w / 2, h / 2, 720);
  wg.addColorStop(0, subMode === 'night' ? '#120305' : '#24060b');
  wg.addColorStop(1, '#050303');
  dctx.fillStyle = wg;
  dctx.fillRect(0, 0, w, h);

  if (subMode === 'flow') {
    drawEdgeGlow(dctx, w, h, t, 'flow', bass, 42);
    // Faint previous line
    dctx.textAlign = 'center';
    dctx.textBaseline = 'middle';
    dctx.font = '500 34px Manrope, Segoe UI, sans-serif';
    dctx.fillStyle = 'rgba(243, 237, 230, 0.25)';
    dctx.fillText('hold the quiet room', w / 2, h * 0.34);

    // Big Line active word-by-word highlight
    const words = ['every', 'beat', 'leaves', 'a', 'light'];
    const prog = invLerp(7.8, 10.1, t) * words.length;
    const totalFont = `700 ${Math.round(78 + bass * 5)}px "Bodoni Moda", Georgia, serif`;
    dctx.font = totalFont;
    const full = words.join(' ');
    const widths = words.map((wd) => dctx.measureText(wd + ' ').width);
    const totalW = dctx.measureText(full).width;
    let cx = w / 2 - totalW / 2;
    words.forEach((wd, i) => {
      const ww = dctx.measureText(wd).width;
      const active = clamp(prog - i, 0, 1);
      dctx.fillStyle = active > 0.1 ? (active > 0.85 ? '#f3ede6' : '#ff3045') : 'rgba(243,237,230,0.34)';
      if (active > 0.1 && active < 0.99) {
        dctx.shadowColor = '#ff1f35';
        dctx.shadowBlur = 24;
      } else {
        dctx.shadowBlur = 0;
      }
      dctx.textAlign = 'left';
      dctx.fillText(wd, cx, h * 0.50);
      cx += widths[i];
    });
    dctx.shadowBlur = 0;
    dctx.textAlign = 'center';
    dctx.font = '500 30px Manrope, Segoe UI, sans-serif';
    dctx.fillStyle = 'rgba(243, 237, 230, 0.16)';
    dctx.fillText('across the dark edge', w / 2, h * 0.65);

    // Style pill
    drawScreenBadge(dctx, 64, 56, 'FLOW GLOW · BIG LINE');
    drawNowPlayingBar(dctx, w, h, t, 'Midnight Signal', 'Original Demo · Spotify');
  } else if (subMode === 'effects') {
    drawEdgeGlow(dctx, w, h, t, 'ripple', bass, 48);
    const fxList = [
      { name: 'MARKER HIGHLIGHT', word: 'electric', type: 'marker' },
      { name: 'OUTLINE TO FILL', word: 'horizon', type: 'outline' },
      { name: '3D EXTRUDE', word: 'crimson', type: 'extrude' },
      { name: 'RGB GLITCH', word: 'frequency', type: 'glitch' },
      { name: 'SQUIGGLE UNDERLINE', word: 'heartbeat', type: 'squiggle' },
    ];
    const idx = Math.floor(invLerp(10.2, 12.45, t) * fxList.length) % fxList.length;
    const fx = fxList[idx];
    const localU = (invLerp(10.2, 12.45, t) * fxList.length) % 1;

    dctx.textAlign = 'center';
    dctx.textBaseline = 'middle';
    if (fx.type === 'marker') {
      dctx.font = '700 112px "Bodoni Moda", Georgia, serif';
      const mw = dctx.measureText(fx.word).width + 64;
      dctx.fillStyle = '#ff1f35';
      roundRect(dctx, w / 2 - mw / 2, h / 2 - 58, mw * easeOutCubic(localU * 1.4), 116, 18);
      dctx.fill();
      dctx.fillStyle = '#f3ede6';
      dctx.fillText(fx.word, w / 2, h / 2);
    } else if (fx.type === 'outline') {
      dctx.font = '800 118px Manrope, Segoe UI, sans-serif';
      dctx.lineWidth = 4;
      dctx.strokeStyle = '#ff1f35';
      dctx.strokeText(fx.word, w / 2, h / 2);
      dctx.save();
      const fw = dctx.measureText(fx.word).width + 20;
      dctx.beginPath();
      dctx.rect(w / 2 - fw / 2, h / 2 - 90, fw * clamp(localU * 1.2), 180);
      dctx.clip();
      dctx.fillStyle = '#f3ede6';
      dctx.fillText(fx.word, w / 2, h / 2);
      dctx.restore();
    } else if (fx.type === 'extrude') {
      dctx.font = '800 118px Manrope, Segoe UI, sans-serif';
      for (let d = 14; d >= 1; d--) {
        dctx.fillStyle = d < 4 ? '#ff1f35' : `rgba(140, 12, 26, ${0.4 + d * 0.03})`;
        dctx.fillText(fx.word, w / 2 + d * 2, h / 2 + d * 2);
      }
      dctx.fillStyle = '#f3ede6';
      dctx.fillText(fx.word, w / 2, h / 2);
    } else if (fx.type === 'glitch') {
      dctx.font = '800 112px Manrope, Segoe UI, sans-serif';
      const split = Math.round(10 * (0.4 + bass));
      dctx.fillStyle = 'rgba(255, 31, 53, 0.88)';
      dctx.fillText(fx.word, w / 2 - split, h / 2);
      dctx.fillStyle = 'rgba(243, 237, 230, 0.45)';
      dctx.fillText(fx.word, w / 2 + split, h / 2);
      dctx.fillStyle = '#f3ede6';
      dctx.fillText(fx.word, w / 2, h / 2);
    } else {
      dctx.font = '700 114px "Bodoni Moda", Georgia, serif';
      dctx.fillStyle = '#f3ede6';
      dctx.fillText(fx.word, w / 2, h / 2 - 14);
      const uw = dctx.measureText(fx.word).width;
      dctx.strokeStyle = '#ff1f35';
      dctx.lineWidth = 10;
      dctx.lineCap = 'round';
      dctx.beginPath();
      const maxX = w / 2 - uw / 2 + uw * easeOutCubic(localU * 1.4);
      for (let x = w / 2 - uw / 2; x <= maxX; x += 8) {
        const y = h / 2 + 54 + Math.sin((x - w / 2) * 0.06 + t * 5) * 8;
        if (x === w / 2 - uw / 2) dctx.moveTo(x, y);
        else dctx.lineTo(x, y);
      }
      dctx.stroke();
    }

    drawScreenBadge(dctx, 64, 56, `AUTO MIX · 23 EFFECTS · ${fx.name}`);
    drawNowPlayingBar(dctx, w, h, t, 'Pulse Drive', '23 Word-Synced Styles');
  } else if (subMode === 'ascii') {
    drawEdgeGlow(dctx, w, h, t, 'ascii', bass, 42);
    // Dim falling ASCII rain background
    dctx.font = '600 19px "JetBrains Mono", Consolas, monospace';
    const rainChars = '01#@%*+=:~♪';
    for (let col = 0; col < 34; col++) {
      const rx = 56 + col * 36;
      const spd = 220 + hash1(col * 3.1) * 260;
      const baseOff = hash1(col * 9.7) * 720;
      for (let k = 0; k < 5; k++) {
        const ry = ((t * spd + baseOff + k * 42) % 660) + 30;
        const ch = rainChars[(col + k + Math.floor(t * 8)) % rainChars.length];
        dctx.fillStyle = k === 0 ? 'rgba(255, 80, 96, 0.42)' : 'rgba(255, 31, 53, 0.16)';
        dctx.fillText(ch, rx, ry);
      }
    }

    // Cel-shaded 3-tone solid word ("DIMENSION") with thick dark outline & offset shadow
    const snap = easeOutBack(invLerp(12.45, 13.05, t));
    dctx.save();
    dctx.translate(w / 2, h / 2);
    dctx.scale(lerp(1.18, 1.0 + bass * 0.04, snap), lerp(0.82, 1.0 + bass * 0.04, snap));
    dctx.font = '800 128px Manrope, Segoe UI, sans-serif';
    dctx.textAlign = 'center';
    dctx.textBaseline = 'middle';
    // Solid chunky offset shadow
    dctx.fillStyle = '#090203';
    dctx.fillText('DIMENSION', 11, 12);
    // Outer light rim
    dctx.strokeStyle = '#f3ede6';
    dctx.lineWidth = 22;
    dctx.lineJoin = 'round';
    dctx.strokeText('DIMENSION', 0, 0);
    // Thick dark ink outline
    dctx.strokeStyle = '#120709';
    dctx.lineWidth = 14;
    dctx.strokeText('DIMENSION', 0, 0);
    // 3 flat tones clip (top highlight, mid red, bottom shade)
    dctx.fillStyle = '#ff1f35';
    dctx.fillText('DIMENSION', 0, 0);
    dctx.save();
    dctx.beginPath();
    dctx.rect(-550, -80, 1100, 62);
    dctx.clip();
    dctx.fillStyle = '#ff6a78';
    dctx.fillText('DIMENSION', 0, 0);
    dctx.restore();
    dctx.save();
    dctx.beginPath();
    dctx.rect(-550, 22, 1100, 60);
    dctx.clip();
    dctx.fillStyle = '#990d1b';
    dctx.fillText('DIMENSION', 0, 0);
    dctx.restore();
    dctx.restore();

    // Small cel-shaded heart lyric object floating beside word
    const hx = w * 0.84;
    const hy = h * 0.34 + Math.sin(t * 3.8) * 12;
    dctx.save();
    dctx.translate(hx, hy);
    dctx.scale(1.0 + kick * 0.12, 1.0 + kick * 0.12);
    dctx.beginPath();
    dctx.moveTo(0, 26);
    dctx.bezierCurveTo(-48, -10, -48, -50, 0, -24);
    dctx.bezierCurveTo(48, -50, 48, -10, 0, 26);
    dctx.closePath();
    dctx.fillStyle = '#0a0304';
    dctx.strokeStyle = '#f3ede6';
    dctx.lineWidth = 12;
    dctx.stroke();
    dctx.strokeStyle = '#100608';
    dctx.lineWidth = 7;
    dctx.stroke();
    dctx.fillStyle = '#ff1f35';
    dctx.fill();
    dctx.restore();

    drawScreenBadge(dctx, 64, 56, 'ASCII RAIN → CEL · 15 OFFLINE OBJECTS');
    drawNowPlayingBar(dctx, w, h, t, 'Cel Dimension', 'Offline Objects · No LLM');
  } else {
    // OLED Night Mode
    drawEdgeGlow(dctx, w, h, t, 'night', bass * 0.6, 68);
    const dx = Math.sin(t * 0.6) * 24;
    const dy = Math.cos(t * 0.45) * 14;
    dctx.textAlign = 'center';
    dctx.textBaseline = 'middle';
    dctx.font = '600 186px "Bodoni Moda", Georgia, serif';
    dctx.fillStyle = 'rgba(243, 237, 230, 0.90)';
    dctx.fillText('23:47', w / 2 + dx, h * 0.44 + dy);
    dctx.font = '500 32px Manrope, Segoe UI, sans-serif';
    dctx.fillStyle = 'rgba(255, 110, 125, 0.78)';
    dctx.fillText('sleep while the light keeps watch', w / 2 + dx, h * 0.64 + dy);
    drawScreenBadge(dctx, 64, 56, 'NIGHT MODE · OLED SAFE · 1.8× GLOW');
  }
  deskScreenTex.needsUpdate = true;
}

function drawLaptopScreen(t, bass, kick, subMode) {
  const w = 1280;
  const h = 800;
  lctx.fillStyle = '#070405';
  lctx.fillRect(0, 0, w, h);

  if (subMode === 'night') {
    drawEdgeGlow(lctx, w, h, t + 1.2, 'night', bass * 0.55, 62);
    lctx.textAlign = 'center';
    lctx.textBaseline = 'middle';
    lctx.font = '600 156px "Bodoni Moda", Georgia, serif';
    lctx.fillStyle = 'rgba(243, 237, 230, 0.88)';
    lctx.fillText('23:47', w / 2, h * 0.43);
    lctx.font = '600 28px Manrope, Segoe UI, sans-serif';
    lctx.fillStyle = 'rgba(255, 110, 125, 0.75)';
    lctx.fillText('MDim Night Mode · Multi-Monitor Sync', w / 2, h * 0.62);
    lctx.font = '700 22px "JetBrains Mono", monospace';
    lctx.fillStyle = 'rgba(243, 237, 230, 0.46)';
    lctx.fillText('SPOTIFY · APPLE MUSIC · 0% CPU PAUSED', w / 2, h * 0.74);
  } else {
    drawEdgeGlow(lctx, w, h, t, 'flow', bass, 34);
    // Clean MDim Clay Settings mock + live Visualizer preview inside laptop
    lctx.fillStyle = 'rgba(24, 16, 18, 0.92)';
    roundRect(lctx, 64, 62, w - 128, h - 124, 34);
    lctx.fill();
    lctx.strokeStyle = 'rgba(255, 31, 53, 0.35)';
    lctx.lineWidth = 3;
    lctx.stroke();

    // Header
    lctx.drawImage(logoImg, 108, 102, 54, 54);
    lctx.textAlign = 'left';
    lctx.textBaseline = 'middle';
    lctx.font = '800 32px Manrope, Segoe UI, sans-serif';
    lctx.fillStyle = '#f3ede6';
    lctx.fillText('MDim', 180, 120);
    lctx.font = '600 18px Manrope, Segoe UI, sans-serif';
    lctx.fillStyle = '#ff6b78';
    lctx.fillText('FREE · OPEN SOURCE · v1.11.0', 180, 149);

    // Status pills
    lctx.fillStyle = 'rgba(255, 31, 53, 0.18)';
    roundRect(lctx, w - 418, 108, 308, 44, 22);
    lctx.fill();
    lctx.strokeStyle = 'rgba(255, 31, 53, 0.52)';
    lctx.lineWidth = 2;
    lctx.stroke();
    lctx.textAlign = 'center';
    lctx.font = '700 18px "JetBrains Mono", monospace';
    lctx.fillStyle = '#f3ede6';
    lctx.fillText('● SPOTIFY · APPLE MUSIC', w - 264, 130);

    // Control rows (clay pillows)
    const cards = [
      { y: 204, title: 'Edge Glow', val: 'Flow · Audio Reactive' },
      { y: 318, title: 'Lyric Style', val: 'Auto Mix (23 Effects)' },
      { y: 432, title: '3D ASCII Visualizer', val: 'Auto-Cycle Morphing' },
      { y: 546, title: 'Privacy & License', val: 'MIT · Zero Cloud · Local FFT' },
    ];
    cards.forEach((card, i) => {
      lctx.fillStyle = i === 2 ? 'rgba(255, 31, 53, 0.18)' : 'rgba(255, 255, 255, 0.05)';
      roundRect(lctx, 108, card.y, w - 216, 88, 22);
      lctx.fill();
      lctx.strokeStyle = i === 2 ? 'rgba(255, 31, 53, 0.65)' : 'rgba(255, 255, 255, 0.08)';
      lctx.lineWidth = 2;
      lctx.stroke();
      lctx.textAlign = 'left';
      lctx.font = '700 24px Manrope, Segoe UI, sans-serif';
      lctx.fillStyle = '#f3ede6';
      lctx.fillText(card.title, 144, card.y + 44);
      lctx.textAlign = 'right';
      lctx.font = '600 22px "JetBrains Mono", monospace';
      lctx.fillStyle = i === 2 ? '#ff6b78' : 'rgba(243, 237, 230, 0.68)';
      lctx.fillText(card.val, w - 144, card.y + 44);
    });

    // Bottom live waveform strip
    const barN = 32;
    for (let i = 0; i < barN; i++) {
      const e = 0.25 + 0.75 * Math.abs(Math.sin(t * 7 + i * 0.48)) * (0.4 + bass * 0.9);
      const bh = 10 + e * 38;
      lctx.fillStyle = i % 4 === 0 ? '#f3ede6' : '#ff1f35';
      roundRect(lctx, 144 + i * 31, 686 - bh / 2, 16, bh, 6);
      lctx.fill();
    }
  }
  lapScreenTex.needsUpdate = true;
}

function drawScreenBadge(g, x, y, text) {
  g.save();
  g.font = '700 18px "JetBrains Mono", Consolas, monospace';
  const tw = g.measureText(text).width + 44;
  g.fillStyle = 'rgba(12, 6, 8, 0.78)';
  roundRect(g, x, y, tw, 44, 22);
  g.fill();
  g.strokeStyle = 'rgba(255, 31, 53, 0.55)';
  g.lineWidth = 2;
  g.stroke();
  g.fillStyle = '#ff1f35';
  g.beginPath();
  g.arc(x + 20, y + 22, 5, 0, Math.PI * 2);
  g.fill();
  g.fillStyle = '#f3ede6';
  g.textAlign = 'left';
  g.textBaseline = 'middle';
  g.fillText(text, x + 34, y + 23);
  g.restore();
}

function drawNowPlayingBar(g, w, h, t, title, sub) {
  g.save();
  const bw = 420;
  const x = w / 2 - bw / 2;
  const y = h - 98;
  g.fillStyle = 'rgba(10, 6, 7, 0.76)';
  roundRect(g, x, y, bw, 58, 29);
  g.fill();
  g.strokeStyle = 'rgba(243, 237, 230, 0.14)';
  g.lineWidth = 1.5;
  g.stroke();
  g.drawImage(logoImg, x + 12, y + 10, 38, 38);
  g.textAlign = 'left';
  g.textBaseline = 'middle';
  g.font = '700 18px Manrope, Segoe UI, sans-serif';
  g.fillStyle = '#f3ede6';
  g.fillText(title, x + 64, y + 22);
  g.font = '500 14px Manrope, Segoe UI, sans-serif';
  g.fillStyle = 'rgba(243, 237, 230, 0.6)';
  g.fillText(sub, x + 64, y + 41);
  // Animated mini progress line
  const prog = (t * 0.08) % 1;
  g.fillStyle = 'rgba(255,255,255,0.16)';
  roundRect(g, x + bw - 118, y + 27, 94, 4, 2);
  g.fill();
  g.fillStyle = '#ff1f35';
  roundRect(g, x + bw - 118, y + 27, 94 * prog, 4, 2);
  g.fill();
  g.restore();
}

// ─── Crisp 2D Typographic HUD Layer (Noir Red Editorial Motion) ──────────────
function drawMaskedLine(text, x, y, size, font, color, progress, align = 'center', italic = false) {
  if (progress <= 0.001) return;
  const p = easeOutCubic(progress);
  hctx.save();
  hctx.font = `${italic ? 'italic ' : ''}${font}`;
  hctx.textAlign = align;
  hctx.textBaseline = 'alphabetic';
  const ascent = size * 1.05;
  const descent = size * 0.35;
  hctx.beginPath();
  hctx.rect(0, y - ascent, WIDTH, ascent + descent);
  hctx.clip();
  hctx.globalAlpha = clamp(p * 1.25);
  hctx.fillStyle = color;
  hctx.fillText(text, x, y + (1 - p) * (size * 0.85));
  hctx.restore();
}

function drawPill(x, y, text, alpha, borderColor = 'rgba(255, 31, 53, 0.58)', fillColor = 'rgba(18, 7, 9, 0.80)') {
  if (alpha <= 0.01) return;
  const sc = WIDTH / 1920;
  hctx.save();
  hctx.globalAlpha = alpha;
  hctx.font = `700 ${Math.round(18 * sc)}px "JetBrains Mono", Consolas, monospace`;
  const padX = 24 * sc;
  const w = hctx.measureText(text).width + padX * 2;
  const h = 42 * sc;
  hctx.fillStyle = fillColor;
  roundRect(hctx, x - w / 2, y - h / 2, w, h, h / 2);
  hctx.fill();
  hctx.strokeStyle = borderColor;
  hctx.lineWidth = 1.6 * sc;
  hctx.stroke();
  hctx.fillStyle = C_WHITE;
  hctx.textAlign = 'center';
  hctx.textBaseline = 'middle';
  hctx.fillText(text, x, y + 1 * sc);
  hctx.restore();
  return w;
}

function drawCornerHUD(t, alpha) {
  if (alpha <= 0.01) return;
  const sc = WIDTH / 1920;
  hctx.save();
  hctx.globalAlpha = alpha;
  // Subtle film edge vignette frame + micro brand mark
  const m = 48 * sc;
  hctx.drawImage(logoImg, m, m - 2 * sc, 30 * sc, 30 * sc);
  hctx.font = `700 ${Math.round(18 * sc)}px Manrope, Segoe UI, sans-serif`;
  hctx.fillStyle = 'rgba(243, 237, 230, 0.82)';
  hctx.textAlign = 'left';
  hctx.textBaseline = 'middle';
  hctx.fillText('MDim', m + 40 * sc, m + 13 * sc);

  hctx.textAlign = 'right';
  hctx.font = `600 ${Math.round(14 * sc)}px "JetBrains Mono", Consolas, monospace`;
  hctx.fillStyle = 'rgba(243, 237, 230, 0.45)';
  hctx.fillText('FREE · OPEN SOURCE · WINDOWS', WIDTH - m, m + 13 * sc);
  hctx.restore();
}

function drawSectionCallout(eyebrow, headline, sub, alpha, xFrac = 0.052, yFrac = 0.855) {
  if (alpha <= 0.01) return;
  const sc = WIDTH / 1920;
  const x = WIDTH * xFrac;
  const y = HEIGHT * yFrac;
  hctx.save();
  hctx.globalAlpha = alpha;
  // Soft feathered radial scrim (zero rectangular box edge!)
  const cx = x + 230 * sc;
  const grad = hctx.createRadialGradient(cx, y + 6 * sc, 20 * sc, cx, y + 6 * sc, 480 * sc);
  grad.addColorStop(0, 'rgba(5, 3, 3, 0.82)');
  grad.addColorStop(0.58, 'rgba(5, 3, 3, 0.42)');
  grad.addColorStop(1, 'rgba(5, 3, 3, 0)');
  hctx.fillStyle = grad;
  hctx.fillRect(0, y - 220 * sc, WIDTH * 0.72, 460 * sc);

  // Red eyebrow bar
  hctx.fillStyle = C_RED_HEX;
  hctx.fillRect(x, y - 50 * sc, 28 * sc, 3 * sc);
  hctx.font = `700 ${Math.round(15 * sc)}px "JetBrains Mono", Consolas, monospace`;
  hctx.fillStyle = C_RED_SOFT;
  hctx.textAlign = 'left';
  hctx.textBaseline = 'middle';
  hctx.fillText(eyebrow, x + 38 * sc, y - 49 * sc);

  hctx.font = `700 ${Math.round(44 * sc)}px "Bodoni Moda", Georgia, serif`;
  hctx.fillStyle = C_WHITE;
  hctx.fillText(headline, x, y + 2 * sc);

  hctx.font = `500 ${Math.round(20 * sc)}px Manrope, Segoe UI, sans-serif`;
  hctx.fillStyle = C_MUTED;
  hctx.fillText(sub, x, y + 46 * sc);
  hctx.restore();
}

function drawHUD(t, bass, kick) {
  hctx.clearRect(0, 0, WIDTH, HEIGHT);
  const sc = WIDTH / 1920;

  // Cinematic letterbox subtle vignette + ultra-clean perimeter red pulse
  const vig = hctx.createRadialGradient(WIDTH / 2, HEIGHT / 2, HEIGHT * 0.30, WIDTH / 2, HEIGHT / 2, WIDTH * 0.72);
  vig.addColorStop(0, 'rgba(0,0,0,0)');
  vig.addColorStop(1, 'rgba(3,1,2,0.68)');
  hctx.fillStyle = vig;
  hctx.fillRect(0, 0, WIDTH, HEIGHT);

  // Subtle corner frame branding after intro
  const hudA = smoothstep(2.6, 3.3, t) * (1 - smoothstep(24.2, 25.0, t));
  drawCornerHUD(t, hudA);

  // ── Act 1 (0.0 – 3.75s): Ignition Title ──
  if (t < 3.9) {
    const aOut = 1 - smoothstep(3.3, 3.85, t);
    const p1 = invLerp(1.95, 2.65, t);
    const p2 = invLerp(2.15, 2.85, t);
    hctx.save();
    hctx.globalAlpha = aOut;
    if (p1 > 0) {
      drawMaskedLine('MUSICAL DIMENSION', WIDTH / 2, HEIGHT * 0.78, 22 * sc, '700 22px "JetBrains Mono", Consolas, monospace', C_RED_SOFT, p1);
    }
    if (p2 > 0) {
      drawMaskedLine('Every beat, illuminated.', WIDTH / 2, HEIGHT * 0.87, 68 * sc, '700 68px "Bodoni Moda", Georgia, serif', C_WHITE, p2, 'center', true);
    }
    hctx.restore();
  }

  // ── Act 2 (3.75 – 7.8s): Paid vs Free & Open Source Hook ──
  if (t >= 3.75 && t <= 7.95) {
    // Part A: "Apps like this are usually paid."
    const aA = smoothstep(3.85, 4.25, t) * (1 - smoothstep(5.35, 5.65, t));
    if (aA > 0.01) {
      hctx.save();
      hctx.globalAlpha = aA;
      drawMaskedLine('Apps like this are usually paid.', WIDTH / 2, HEIGHT * 0.16, 62 * sc, '700 62px "Bodoni Moda", Georgia, serif', C_WHITE, invLerp(3.9, 4.5, t));
      hctx.restore();
    }

    // Part B: "MDim is free. & open source."
    const aB = smoothstep(5.72, 6.0, t) * (1 - smoothstep(7.45, 7.85, t));
    if (aB > 0.01) {
      hctx.save();
      hctx.globalAlpha = aB;
      // Dark soft readability halo + red rim aura behind hero statement
      const darkRim = hctx.createRadialGradient(WIDTH / 2, HEIGHT * 0.48, 30 * sc, WIDTH / 2, HEIGHT * 0.48, 660 * sc);
      darkRim.addColorStop(0, 'rgba(5, 3, 3, 0.72)');
      darkRim.addColorStop(0.55, 'rgba(40, 4, 8, 0.42)');
      darkRim.addColorStop(1, 'rgba(0,0,0,0)');
      hctx.fillStyle = darkRim;
      hctx.fillRect(0, 0, WIDTH, HEIGHT);

      drawMaskedLine('NOT HERE.', WIDTH / 2, HEIGHT * 0.30, 24 * sc, '700 24px "JetBrains Mono", Consolas, monospace', C_RED_SOFT, invLerp(5.75, 6.08, t));
      drawMaskedLine('MDim is free.', WIDTH / 2, HEIGHT * 0.46, 128 * sc, '700 128px "Bodoni Moda", Georgia, serif', C_WHITE, invLerp(5.78, 6.26, t));
      drawMaskedLine('& open source.', WIDTH / 2, HEIGHT * 0.60, 124 * sc, '700 124px "Bodoni Moda", Georgia, serif', C_RED_HEX, invLerp(5.90, 6.38, t), 'center', true);

      // Sweeping red beam right below headline
      const bw = 720 * sc * easeOutCubic(invLerp(5.98, 6.50, t));
      hctx.fillStyle = C_RED_HEX;
      hctx.shadowColor = C_RED_HEX;
      hctx.shadowBlur = 24 * sc;
      hctx.fillRect(WIDTH / 2 - bw / 2, HEIGHT * 0.645, bw, 3 * sc);
      hctx.shadowBlur = 0;

      // Trust pills fade cleanly and hold bright
      const pillA = invLerp(6.02, 6.36, t) * aB;
      const py = HEIGHT * 0.728;
      drawPill(WIDTH / 2 - 350 * sc, py, 'MIT LICENSE', pillA);
      drawPill(WIDTH / 2 - 122 * sc, py, 'ZERO ADS', pillA);
      drawPill(WIDTH / 2 + 122 * sc, py, 'NO SUBSCRIPTION', pillA);
      drawPill(WIDTH / 2 + 372 * sc, py, 'LOCAL FFT', pillA);
      hctx.restore();
    }
  }

  // ── Act 3 (7.8 – 15.0s): Desktop Monitor Captions ──
  if (t >= 7.8 && t <= 15.0) {
    const a1 = smoothstep(8.0, 8.4, t) * (1 - smoothstep(10.0, 10.3, t));
    drawSectionCallout('01 · DESKTOP EDGE GLOW', 'Screen-edge lighting & lyrics.', 'Flow, Pulse, Ripple, ASCII Edge — colored from your album art.', a1);

    const a2 = smoothstep(10.3, 10.65, t) * (1 - smoothstep(12.25, 12.5, t));
    drawSectionCallout('02 · 23 LYRIC EFFECTS', 'Auto mix at every break.', 'Word-synced entrances in English, Telugu, and Hindi clusters.', a2);

    const a3 = smoothstep(12.55, 12.9, t) * (1 - smoothstep(14.65, 15.0, t));
    drawSectionCallout('03 · ASCII RAIN → CEL', '15 offline lyric objects.', 'Flat 3-tone cel words with hard ink outlines. Zero API keys.', a3);
  }

  // ── Act 4 (15.0 – 20.625s): Laptop + 3D ASCII Visualizer Callout ──
  if (t >= 15.0 && t <= 20.625) {
    const a4 = smoothstep(15.25, 15.65, t) * (1 - smoothstep(20.2, 20.6, t));
    drawSectionCallout('04 · 3D ASCII VISUALIZER', 'Sound scatters every glyph.', 'Treble clef → Eighth note → Beamed notes, morphing on the beat.', a4, 0.052, 0.855);

    // Tiny active shape pill top right
    const sLabel = t < 16.875 ? 'SHAPE: TREBLE CLEF' : t < 18.75 ? 'SHAPE: EIGHTH NOTE' : 'SHAPE: BEAMED NOTES';
    drawPill(WIDTH * 0.85, HEIGHT * 0.14, sLabel, a4);
  }

  // ── Act 5 (20.625 – 24.5s): Dual Mockup (Desktop + Laptop) + Night Mode ──
  if (t >= 20.625 && t <= 24.55) {
    const a5 = smoothstep(20.85, 21.3, t) * (1 - smoothstep(24.1, 24.5, t));
    hctx.save();
    hctx.globalAlpha = a5;
    hctx.textAlign = 'center';
    hctx.font = `700 ${Math.round(18 * sc)}px "JetBrains Mono", Consolas, monospace`;
    hctx.fillStyle = C_RED_SOFT;
    hctx.fillText('05 · NIGHT MODE · MULTI-MONITOR', WIDTH / 2, HEIGHT * 0.12);
    hctx.font = `700 ${Math.round(58 * sc)}px "Bodoni Moda", Georgia, serif`;
    hctx.fillStyle = C_WHITE;
    hctx.fillText('Desktops & laptops. In perfect sync.', WIDTH / 2, HEIGHT * 0.19);

    const py = HEIGHT * 0.90;
    drawPill(WIDTH / 2 - 270 * sc, py, 'SPOTIFY & APPLE MUSIC', a5);
    drawPill(WIDTH / 2 + 40 * sc, py, '0% CPU PAUSED', a5);
    drawPill(WIDTH / 2 + 295 * sc, py, 'OLED SAFE', a5);
    hctx.restore();
  }

  // ── Act 6 (24.5 – 30.0s): Grand End Card ──
  if (t >= 24.5) {
    const pHead = invLerp(25.1, 25.85, t);
    const pTag = invLerp(25.55, 26.25, t);
    const pUrl = invLerp(26.0, 26.6, t);
    const fadeOut = 1 - smoothstep(29.35, 30.0, t);
    hctx.save();
    hctx.globalAlpha = fadeOut;

    drawMaskedLine('Music you can see.', WIDTH / 2, HEIGHT * 0.68, 108 * sc, '700 108px "Bodoni Moda", Georgia, serif', C_WHITE, pHead, 'center', true);

    // Sweeping red laser beam
    const bw = 640 * sc * easeOutCubic(invLerp(25.35, 26.15, t));
    hctx.fillStyle = C_RED_HEX;
    hctx.shadowColor = C_RED_HEX;
    hctx.shadowBlur = 22 * sc;
    hctx.fillRect(WIDTH / 2 - bw / 2, HEIGHT * 0.72, bw, 3 * sc);
    hctx.shadowBlur = 0;

    drawMaskedLine('Free & Open Source · Windows 10/11 · MIT License', WIDTH / 2, HEIGHT * 0.785, 28 * sc, '600 28px Manrope, Segoe UI, sans-serif', 'rgba(243, 237, 230, 0.88)', pTag);

    drawPill(WIDTH / 2, HEIGHT * 0.865, 'mdim.kpnstudios.com', easeOutCubic(pUrl), 'rgba(255, 31, 53, 0.85)', 'rgba(255, 31, 53, 0.22)');

    hctx.font = `500 ${Math.round(17 * sc)}px "JetBrains Mono", Consolas, monospace`;
    hctx.fillStyle = 'rgba(243, 237, 230, 0.48)';
    hctx.textAlign = 'center';
    hctx.globalAlpha = easeOutCubic(pUrl) * fadeOut;
    hctx.fillText('github.com/kailarysathwik-create/MDim  ·  Built by Sathwik · KPN Studios  ·  iOS soon', WIDTH / 2, HEIGHT * 0.935);
    hctx.restore();
  }

  // Subtle crimson flash on big impact transitions
  const flash = Math.max(
    Math.exp(-Math.pow((t - 2.34) / 0.10, 2)) * 0.55,
    Math.exp(-Math.pow((t - 5.62) / 0.08, 2)) * 0.62,
    Math.exp(-Math.pow((t - 24.85) / 0.12, 2)) * 0.35
  );
  if (flash > 0.01) {
    hctx.fillStyle = `rgba(255, 40, 62, ${flash * 0.35})`;
    hctx.fillRect(0, 0, WIDTH, HEIGHT);
  }
}

// ─── Main Deterministic Frame Function ──────────────────────────────────────
function setFrame(frameIdx) {
  const i = clamp(Math.floor(frameIdx), 0, TOTAL_FRAMES - 1);
  const f = beatData.frames[i];
  const t = i / FPS;
  const bass = f.b || 0;
  const mid = f.m || 0;
  const high = f.h || 0;
  const kick = f.k || 0;
  const bands = f.f || [];

  // Smooth kick decay from recent frames for buttery motion (zero stutter)
  let kickSmooth = kick;
  for (let d = 1; d <= 7; d++) {
    const prev = beatData.frames[Math.max(0, i - d)];
    if (prev && prev.k > 0.5) kickSmooth = Math.max(kickSmooth, Math.exp(-d * 0.42));
  }

  // Ambient dust drift
  const dArr = dustGeo.attributes.position.array;
  for (let k = 0; k < DUST_COUNT; k++) {
    const sp = dustSpeed[k];
    dArr[k * 3] = dustBase[k * 3] + Math.sin(t * 0.5 * sp + k) * 0.35;
    dArr[k * 3 + 1] = ((dustBase[k * 3 + 1] + t * 0.22 * sp) % 8.5) + 0.2;
    dArr[k * 3 + 2] = dustBase[k * 3 + 2];
  }
  dustGeo.attributes.position.needsUpdate = true;

  // Dynamic beat lights
  beatPointMain.intensity = 4.5 + bass * 9.0 + kickSmooth * 6.0;
  beatPointBack.intensity = 8.0 + bass * 10.0;
  bgAura.material.opacity = 0.28 + bass * 0.26 + kickSmooth * 0.14;
  floorMat.emissiveIntensity = 0.30 + bass * 0.55;

  // Reset visibility per act cleanly
  barsGroup.visible = false;
  logoGroup.visible = false;
  shockRing.visible = false;
  haloRingGroup.visible = false;
  paidGroup.visible = false;
  slashBeam.visible = false;
  slashGlow.visible = false;
  shardGroup.visible = false;
  desktopRig.visible = false;
  laptopRig.visible = false;
  noteRig.visible = false;

  // ── ACT 1: 0.00 – 3.75s (Bars -> MDim 3D Logo Ignition) ──
  if (t < 3.75) {
    camera.position.set(Math.sin(t * 0.45) * 0.65, lerp(1.9, 2.35, easeInOutCubic(t / 3.75)), lerp(9.4, 7.6, easeInOutCubic(t / 3.75)));
    camera.lookAt(0, 2.25, 0);

    const mergeU = easeInOutCubic(invLerp(1.65, 2.32, t));
    if (t < 2.42) {
      barsGroup.visible = true;
      eqBars.forEach((b, idx) => {
        const bandVal = bands[idx] ?? bass;
        const introWave = 0.35 + 0.65 * Math.abs(Math.sin(t * 5.2 + idx * 0.72));
        const h = (0.35 + introWave * 2.1 + bandVal * 2.6) * (1 - mergeU * 0.85);
        b.mesh.position.x = lerp(b.baseX, 0, mergeU);
        b.mesh.position.y = lerp(0, 2.35 - h * 0.5, mergeU);
        b.mesh.scale.set(lerp(1, 0.35, mergeU), Math.max(0.05, h), lerp(1, 0.35, mergeU));
        b.mesh.material.emissiveIntensity = 1.2 + bandVal * 2.5 + mergeU * 2.2;
      });
    }

    if (t >= 2.05) {
      logoGroup.visible = true;
      const pop = easeOutBack(invLerp(2.05, 2.68, t));
      logoGroup.position.set(0, 2.45 + Math.sin(t * 2.8) * 0.08, 0);
      logoGroup.scale.setScalar(pop * (1 + kickSmooth * 0.06));
      logoGroup.rotation.y = Math.sin((t - 2.34) * 1.4) * 0.24;
      logoGroup.rotation.x = Math.cos(t * 1.1) * 0.06;
      logoHalo.material.opacity = 0.55 + kickSmooth * 0.55;

      // Shockwave ring expands on ignition hit (2.34s)
      const swU = invLerp(2.34, 3.65, t);
      if (swU > 0 && swU < 1) {
        shockRing.visible = true;
        shockRing.position.set(0, 2.45, 0);
        shockRing.scale.setScalar(0.8 + easeOutExpo(swU) * 6.8);
        shockRing.material.opacity = (1 - swU) * 0.85;
      }
    }
  }

  // ── ACT 2: 3.75 – 7.80s (Paid $19/mo Card -> Slash -> Free & Open Source) ──
  else if (t < 7.80) {
    const camU = easeInOutCubic(invLerp(3.75, 7.80, t));
    camera.position.set(lerp(-0.9, 0.8, camU), lerp(2.45, 2.25, camU), lerp(8.6, 8.2, camU));
    camera.lookAt(0, 2.28, 0);

    // Paid card present until slashed at t=5.58s
    if (t < 5.75) {
      paidGroup.visible = true;
      const enter = easeOutBack(invLerp(3.78, 4.38, t));
      const shake = t > 5.45 ? Math.sin(t * 85) * 0.06 : 0;
      paidGroup.position.set(shake, 2.28 + Math.sin(t * 2.2) * 0.06, 0.25);
      paidGroup.rotation.y = lerp(-0.32, 0.14, invLerp(3.78, 5.58, t));
      paidGroup.rotation.x = 0.04;
      paidGroup.scale.setScalar(enter * (t > 5.58 ? 1 - invLerp(5.58, 5.75, t) : 1));
    }

    // Crimson laser slash
    const slU = invLerp(5.50, 5.88, t);
    if (slU > 0 && slU < 1) {
      slashBeam.visible = true;
      slashGlow.visible = true;
      const env = Math.sin(slU * Math.PI);
      slashBeam.material.opacity = env;
      slashGlow.material.opacity = env * 0.9;
      slashBeam.scale.set(easeOutExpo(slU * 1.4), 1, 1);
      slashGlow.scale.set(easeOutExpo(slU * 1.4), 1 + env * 0.6, 1);
    }

    // Shatter explosion shards
    const shT = t - 5.56;
    if (shT > 0 && shT < 2.2) {
      shardGroup.visible = true;
      shards.forEach((s) => {
        s.mesh.position.set(
          s.bx + s.vx * shT,
          Math.max(0.08, s.by + s.vy * shT - 4.8 * shT * shT * 0.45),
          0.25 + s.vz * shT
        );
        s.mesh.rotation.set(s.rx * shT, s.ry * shT, 0);
        s.mesh.material.opacity = clamp(1 - shT / 1.9);
      });
    }

    // Soft distant glowing MDim emblem behind "MDim is free."
    if (t >= 5.75) {
      logoGroup.visible = true;
      logoGroup.position.set(0, 2.38, -5.8);
      logoGroup.scale.setScalar(0.85 + easeOutCubic(invLerp(5.75, 6.4, t)) * 0.25 + kickSmooth * 0.04);
      logoGroup.rotation.y = Math.sin(t * 0.8) * 0.14;
      logoHalo.material.opacity = 0.28 + kickSmooth * 0.22;
    }
  }

  // ── ACT 3: 7.80 – 15.00s (Sculpted 3D Desktop Monitor Showcase) ──
  else if (t < 15.00) {
    desktopRig.visible = true;
    const u = invLerp(7.80, 15.00, t);
    const orbitAngle = lerp(-0.42, 0.34, easeInOutCubic(u));
    const dist = IS_PORTRAIT ? 12.8 : lerp(9.2, 8.2, Math.sin(u * Math.PI));
    camera.position.set(Math.sin(orbitAngle) * dist, lerp(2.75, 2.38, u), Math.cos(orbitAngle) * dist);
    camera.lookAt(0.25, 1.98, 0);

    desktopRig.position.set(0.55, 0.28, 0);
    desktopRig.scale.setScalar(0.91);
    desktopRig.rotation.y = lerp(0.14, -0.08, u);
    monBackGlow.material.opacity = 0.55 + bass * 0.55 + kickSmooth * 0.25;
    monEdgeStrip.material.opacity = 0.65 + bass * 0.35;

    const subMode = t < 10.2 ? 'flow' : t < 12.45 ? 'effects' : 'ascii';
    drawDesktopScreen(t, bass, kickSmooth, subMode);
  }

  // ── ACT 4: 15.00 – 20.625s (3D Laptop Mockup + Morphing 3D ASCII Note) ──
  else if (t < 20.625) {
    laptopRig.visible = true;
    noteRig.visible = true;

    const u = invLerp(15.00, 20.625, t);
    const orbit = lerp(0.46, -0.28, easeInOutCubic(u));
    const dist = IS_PORTRAIT ? 12.2 : 8.5;
    camera.position.set(Math.sin(orbit) * dist, lerp(2.95, 2.58, u), Math.cos(orbit) * dist);
    camera.lookAt(0.2, 2.08, 0);

    laptopRig.position.set(-1.35, 0.0, -0.15);
    laptopRig.scale.setScalar(0.88);
    laptopRig.rotation.y = 0.28;
    lapBackGlow.material.opacity = 0.45 + bass * 0.45;
    drawLaptopScreen(t, bass, kickSmooth, 'settings');

    // Morph between Treble Clef -> Eighth Note -> Beamed Notes
    let idxA = 0, idxB = 0, morph = 0;
    if (t < 16.875) {
      idxA = 0; idxB = 0; morph = 0;
    } else if (t < 18.75) {
      idxA = 0; idxB = 1; morph = easeInOutCubic(invLerp(16.65, 17.55, t));
    } else {
      idxA = 1; idxB = 2; morph = easeInOutCubic(invLerp(18.52, 19.40, t));
    }

    // Elevated cleanly above the obsidian floor so every particle reads clearly
    noteRig.position.set(2.35, 2.72 + Math.sin(t * 2.1) * 0.12, 0.35);
    noteRig.rotation.y = Math.sin(t * 0.95) * 0.36;
    const noteScale = 1.12 + kickSmooth * 0.08;
    noteRig.scale.setScalar(noteScale);

    // Sound-driven radial particle scatter (snappy & controlled so note silhouette stays clear!)
    const scatter = clamp((kickSmooth * 0.55 + Math.max(0, bass - 0.18) * 0.95), 0, 0.85);
    const shapeA = allShapes[idxA];
    const shapeB = allShapes[idxB];
    for (let p = 0; p < ASCII_COUNT; p++) {
      const spInfo = asciiSprites[p];
      const localM = clamp((morph - spInfo.phase * 0.22) / 0.78);
      const easeM = easeInOutCubic(localM);
      // Slight swirl arc while morphing between notes
      const swirl = Math.sin(easeM * Math.PI) * 0.42;
      const bx = lerp(shapeA[p * 3], shapeB[p * 3], easeM) + spInfo.dx * swirl;
      const by = lerp(shapeA[p * 3 + 1], shapeB[p * 3 + 1], easeM) + spInfo.dy * swirl;
      const bz = lerp(shapeA[p * 3 + 2], shapeB[p * 3 + 2], easeM) + spInfo.dz * swirl;

      const kickPush = scatter * spInfo.dist * 0.24;
      spInfo.sp.position.set(bx + spInfo.dx * kickPush, by + spInfo.dy * kickPush, bz + spInfo.dz * kickPush);
      const s = 0.13 + (kickSmooth * 0.04) + (high * 0.025);
      spInfo.sp.scale.set(s, s, s);
    }
  }

  // ── ACT 5: 20.625 – 24.50s (DUAL Desktop + Laptop Mockup · Night Mode) ──
  else if (t < 24.50) {
    desktopRig.visible = true;
    laptopRig.visible = true;
    const u = invLerp(20.625, 24.50, t);

    const dist = IS_PORTRAIT ? 16.5 : lerp(10.8, 12.2, easeInOutCubic(u));
    camera.position.set(Math.sin((u - 0.5) * 0.28) * 1.4, lerp(3.45, 3.05, u), dist);
    camera.lookAt(0, 2.0, 0);

    desktopRig.position.set(-2.15, 0, -0.8);
    desktopRig.rotation.y = 0.24;
    desktopRig.scale.setScalar(0.92);
    monBackGlow.material.opacity = 0.72 + bass * 0.45;
    monEdgeStrip.material.opacity = 0.85;
    drawDesktopScreen(t, bass, kickSmooth, 'night');

    laptopRig.position.set(2.55, 0, 0.95);
    laptopRig.rotation.y = -0.34;
    laptopRig.scale.setScalar(0.96);
    lapBackGlow.material.opacity = 0.65 + bass * 0.42;
    drawLaptopScreen(t, bass, kickSmooth, 'night');
  }

  // ── ACT 6: 24.50 – 30.00s (Grand End Card) ──
  else {
    logoGroup.visible = true;
    haloRingGroup.visible = true;
    const enter = easeOutBack(invLerp(24.55, 25.35, t));
    const u = invLerp(24.50, 30.00, t);
    camera.position.set(Math.sin(u * 0.6) * 0.4, 2.35, lerp(8.4, 7.6, easeInOutCubic(u)));
    camera.lookAt(0, 2.1, 0);

    logoGroup.position.set(0, 3.28 + Math.sin(t * 2.2) * 0.05, 0);
    logoGroup.scale.setScalar(enter * 0.80 * (1 + kickSmooth * 0.04));
    logoGroup.rotation.y = Math.sin((t - 24.5) * 0.85) * 0.18;
    logoHalo.material.opacity = 0.62 + bass * 0.38;

    haloRingGroup.position.set(0, 3.28, 0);
    haloRingGroup.rotation.z = t * 0.45;
    haloRingGroup.rotation.y = t * 0.28;
    haloRingMat.opacity = clamp(invLerp(24.8, 25.6, t) * 0.52);
  }

  renderer.render(scene, camera);
  drawHUD(t, bass, kickSmooth);
}

// Render initial hero pose & signal readiness to headless Chrome
setFrame(0);
window.__totalFrames = TOTAL_FRAMES;
window.__fps = FPS;
window.__setFrame = setFrame;
window.__ready = true;
