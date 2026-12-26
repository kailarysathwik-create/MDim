/**
 * MDim 9:16 After Effects-Style Kinetic Motion Graphic Reel (1080×1920, 30.0s, 128 BPM)
 *
 * Features:
 *   - True AE Graph Editor cubic-bezier easing solver (with velocity derivative for directional motion blur & squash/stretch!)
 *   - Whip-pan & speed-ramp transitions synced exactly to 128 BPM beats (0.46875s / beat)
 *   - Real sculpted 3D Desktop Monitor & Laptop mockups stacked/framed natively for vertical 9:16
 *   - 460-particle sound-reactive morphing 3D ASCII Visualizer above the laptop screen
 *   - High-contrast black / crimson (#ff1f35) / off-white (#f3ede6) kinetic editorial typography
 *   - Paid vs Free & Open Source slash-and-shatter hook + 1-beat rapid-fire feature cards (English / తెలుగు / हिन्दी)
 *
 * Deterministic API:
 *   window.__ready, window.__totalFrames, window.__fps, window.__setFrame(i)
 */
import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';

const params = new URLSearchParams(location.search);
const WIDTH = Math.max(240, parseInt(params.get('w') || '1080', 10));
const HEIGHT = Math.max(320, parseInt(params.get('h') || '1920', 10));
const SC = WIDTH / 1080; // base scale factor anchored to 1080×1920

// ─── Noir Red Palette ────────────────────────────────────────────────────────
const C_BG = 0x050303;
const C_RED = 0xff1f35;
const C_RED_HEX = '#ff1f35';
const C_RED_SOFT = '#ff6373';
const C_WHITE = '#f3ede6';
const C_DARK = '#080405';
const C_MUTED = 'rgba(243, 237, 230, 0.72)';

const BPM = 128;
const BEAT = 60 / BPM; // 0.46875s exactly -> 64 beats in 30.0s

// ─── True AE Speed Graph Cubic-Bezier Solver ─────────────────────────────────
function makeCubicBezier(x1, y1, x2, y2) {
  const cx = 3 * x1;
  const bx = 3 * (x2 - x1) - cx;
  const ax = 1 - cx - bx;
  const cy = 3 * y1;
  const by = 3 * (y2 - y1) - cy;
  const ay = 1 - cy - by;
  const sampleX = (t) => ((ax * t + bx) * t + cx) * t;
  const sampleY = (t) => ((ay * t + by) * t + cy) * t;
  const sampleDX = (t) => (3 * ax * t + 2 * bx) * t + cx;
  const solveT = (x) => {
    let t = x;
    for (let i = 0; i < 6; i++) {
      const dx = sampleDX(t);
      if (Math.abs(dx) < 1e-6) break;
      const err = sampleX(t) - x;
      t -= err / dx;
    }
    return Math.max(0, Math.min(1, t));
  };
  return (x) => {
    if (x <= 0) return 0;
    if (x >= 1) return 1;
    return sampleY(solveT(x));
  };
}

// Signature AE Graph Editor curves
const aeSnap = makeCubicBezier(0.16, 1.0, 0.28, 1.0); // Exponential fast-in, silky settle
const aeWhip = makeCubicBezier(0.84, 0.0, 0.14, 1.0); // Huge middle speed spike!
const aePop = makeCubicBezier(0.32, 1.58, 0.62, 1.0); // Crisp overshoot bounce
const aeExit = makeCubicBezier(0.76, 0.0, 0.94, 0.28); // Accelerate out
const aeSmooth = makeCubicBezier(0.42, 0.0, 0.18, 1.0);

function aeVel(fn, x) {
  const e = 0.012;
  if (x <= 0 || x >= 1) return 0;
  const a = fn(Math.max(0, x - e));
  const b = fn(Math.min(1, x + e));
  return (b - a) / (2 * e);
}

const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
const lerp = (a, b, t) => a + (b - a) * t;
const invLerp = (a, b, v) => clamp((v - a) / (b - a));
const smoothstep = (a, b, x) => {
  const t = invLerp(a, b, x);
  return t * t * (3 - 2 * t);
};
function hash1(n) {
  const s = Math.sin(n * 127.1 + 311.7) * 43758.5453123;
  return s - Math.floor(s);
}

// ─── Canvas Helpers ──────────────────────────────────────────────────────────
function roundRect(ctx, x, y, w, h, r) {
  const rr = Math.min(r, Math.max(0, w / 2), Math.max(0, h / 2));
  ctx.beginPath();
  ctx.moveTo(x + rr, y);
  ctx.arcTo(x + w, y, x + w, y + h, rr);
  ctx.arcTo(x + w, y + h, x, y + h, rr);
  ctx.arcTo(x, y + h, x, y, rr);
  ctx.arcTo(x, y, x + w, y, rr);
  ctx.closePath();
}

function makeGlowTexture(inner = 'rgba(255, 40, 60, 0.94)', mid = 'rgba(255, 22, 42, 0.28)') {
  const c = document.createElement('canvas');
  c.width = 256;
  c.height = 256;
  const g = c.getContext('2d');
  const grad = g.createRadialGradient(128, 128, 4, 128, 128, 126);
  grad.addColorStop(0.0, inner);
  grad.addColorStop(0.32, mid);
  grad.addColorStop(0.7, 'rgba(170, 10, 26, 0.06)');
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
  grad.addColorStop(0.55, 'rgba(0,0,0,0.40)');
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
  const rim = g.createLinearGradient(0, 0, size, size);
  rim.addColorStop(0, 'rgba(255, 224, 224, 0.50)');
  rim.addColorStop(0.35, 'rgba(255, 31, 53, 0.40)');
  rim.addColorStop(0.7, 'rgba(255, 255, 255, 0.08)');
  rim.addColorStop(1, 'rgba(255, 31, 53, 0.72)');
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
  g.strokeStyle = 'rgba(255, 31, 53, 0.16)';
  g.lineWidth = 1.6;
  for (let i = 0; i <= 512; i += 64) {
    g.beginPath(); g.moveTo(i, 0); g.lineTo(i, 512); g.stroke();
    g.beginPath(); g.moveTo(0, i); g.lineTo(512, i); g.stroke();
  }
  const tex = new THREE.CanvasTexture(c);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  tex.repeat.set(14, 14);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function drawKey(g, x, y, w, h, rowIndex) {
  g.fillStyle = rowIndex === 0 ? 'rgba(255, 31, 53, 0.28)' : 'rgba(255, 31, 53, 0.44)';
  roundRect(g, x - 0.5, y - 0.5, w + 1, h + 1, 5);
  g.fill();
  g.fillStyle = '#151315';
  roundRect(g, x + 1, y + 1, w - 2, h - 2, 4);
  g.fill();
  if (w > 34 && w < 100 && h > 30) {
    g.fillStyle = 'rgba(255, 200, 205, 0.48)';
    g.fillRect(x + w / 2 - 4, y + h / 2 - 1.5, 8, 2.5);
  }
}

function makeKeyboardDeckTexture() {
  const w = 1024, h = 640;
  const c = document.createElement('canvas');
  c.width = w; c.height = h;
  const g = c.getContext('2d');
  const baseGrad = g.createLinearGradient(0, 0, w, h);
  baseGrad.addColorStop(0, '#2e2b2e');
  baseGrad.addColorStop(0.5, '#1d1b1d');
  baseGrad.addColorStop(1, '#282427');
  g.fillStyle = baseGrad;
  g.fillRect(0, 0, w, h);
  g.fillStyle = 'rgba(0,0,0,0.55)';
  for (const sideX of [40, w - 92]) {
    for (let y = 66; y < 350; y += 8) {
      for (let x = sideX; x < sideX + 52; x += 8) {
        g.beginPath(); g.arc(x + 2, y + 2, 1.5, 0, Math.PI * 2); g.fill();
      }
    }
  }
  const kx = 114, ky = 54, kw = w - 228, kh = 312;
  g.fillStyle = '#0c0a0b';
  roundRect(g, kx, ky, kw, kh, 12);
  g.fill();
  const rows = [
    { h: 28, n: 14 }, { h: 46, n: 14 }, { h: 46, n: 14 }, { h: 46, n: 13 }, { h: 46, n: 12 },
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
      const kw1 = (innerW - gap * (row.n - 1)) / row.n;
      for (let i = 0; i < row.n; i++) drawKey(g, kx + 12 + i * (kw1 + gap), curY, kw1, row.h, ri);
    }
    curY += row.h + gap;
  });
  const tx = w / 2 - 175, ty = 398, tw = 350, th = 205;
  const tpGrad = g.createLinearGradient(tx, ty, tx + tw, ty + th);
  tpGrad.addColorStop(0, '#252224'); tpGrad.addColorStop(1, '#1a1719');
  g.fillStyle = tpGrad;
  roundRect(g, tx, ty, tw, th, 16);
  g.fill();
  g.strokeStyle = 'rgba(255, 255, 255, 0.14)';
  g.lineWidth = 2;
  g.stroke();
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 4;
  return tex;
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

const [beatData, logoImg] = await Promise.all([
  fetch('./score_beats.json').then((r) => r.json()),
  loadImage('/assets/MDim-logo.png'),
  document.fonts.ready.catch(() => null),
]);

const FPS = beatData.fps || 30;
const TOTAL_FRAMES = beatData.frames.length;

// ─── WebGL2 Scene Setup (Native 9:16 Vertical Framing!) ──────────────────────
const glCanvas = document.getElementById('gl-canvas');
const hudCanvas = document.getElementById('hud-canvas');
glCanvas.width = WIDTH; glCanvas.height = HEIGHT;
hudCanvas.width = WIDTH; hudCanvas.height = HEIGHT;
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
renderer.toneMappingExposure = 1.25;

const scene = new THREE.Scene();
scene.background = new THREE.Color(C_BG);
scene.fog = new THREE.FogExp2(0x050303, 0.048);

const camera = new THREE.PerspectiveCamera(44, WIDTH / HEIGHT, 0.1, 90);
camera.position.set(0, 2.5, 11.2);

// Studio Rim Lighting
scene.add(new THREE.HemisphereLight(0xf3ede6, 0x26060b, 1.0));
const keyLight = new THREE.DirectionalLight(0xfff4ea, 2.25);
keyLight.position.set(5, 10, 9); scene.add(keyLight);
const rimRed = new THREE.DirectionalLight(0xff233a, 3.2);
rimRed.position.set(-7, 6, -5); scene.add(rimRed);
const rimCool = new THREE.DirectionalLight(0xe6ecf5, 1.65);
rimCool.position.set(7.5, 4, -5); scene.add(rimCool);
const beatPointMain = new THREE.PointLight(C_RED, 7.0, 24, 1.4);
beatPointMain.position.set(0, 2.6, 2.2); scene.add(beatPointMain);

const glowRedTex = makeGlowTexture('rgba(255, 42, 62, 0.96)', 'rgba(255, 22, 42, 0.30)');
const glowWarmTex = makeGlowTexture('rgba(255, 212, 204, 0.92)', 'rgba(255, 31, 53, 0.36)');
const softShadowTex = makeSoftShadowTexture();
const logoTex = makeRoundedLogoTexture(logoImg);

// Backdrop Volumetric Aura
const bgAura = new THREE.Mesh(
  new THREE.PlaneGeometry(24, 34),
  new THREE.MeshBasicMaterial({ map: glowRedTex, transparent: true, opacity: 0.36, blending: THREE.AdditiveBlending, depthWrite: false })
);
bgAura.position.set(0, 3.2, -11.5);
scene.add(bgAura);

// Seamless Radial Obsidian Floor
const floorTex = makeFloorGridTexture();
const faC = document.createElement('canvas'); faC.width = 512; faC.height = 512;
const fag = faC.getContext('2d');
const faG = fag.createRadialGradient(256, 256, 28, 256, 256, 238);
faG.addColorStop(0.0, '#ffffff'); faG.addColorStop(0.45, '#b2b2b2'); faG.addColorStop(0.80, '#222222'); faG.addColorStop(1.0, '#000000');
fag.fillStyle = faG; fag.fillRect(0, 0, 512, 512);
const floorAlphaTex = new THREE.CanvasTexture(faC);

const floorMat = new THREE.MeshStandardMaterial({
  map: floorTex, alphaMap: floorAlphaTex, transparent: true, color: 0xffffff,
  roughness: 0.30, metalness: 0.65, emissive: new THREE.Color(0x160205), emissiveIntensity: 0.40, depthWrite: false,
});
const floor = new THREE.Mesh(new THREE.PlaneGeometry(42, 42), floorMat);
floor.rotation.x = -Math.PI / 2; floor.position.y = 0; floor.renderOrder = -2;
scene.add(floor);

// Shared Metal Materials
const metalDarkMat = new THREE.MeshStandardMaterial({ color: 0x3b373a, metalness: 0.88, roughness: 0.25 });
const metalSilverMat = new THREE.MeshStandardMaterial({ color: 0x625c62, metalness: 0.90, roughness: 0.20 });
const bezelMat = new THREE.MeshStandardMaterial({ color: 0x100e10, metalness: 0.68, roughness: 0.16 });
const crimsonEdgeMat = new THREE.MeshBasicMaterial({ color: C_RED, transparent: true, opacity: 0.94, blending: THREE.AdditiveBlending });

// Floating Ambient Glitter Dust
const DUST_COUNT = 220;
const dustGeo = new THREE.BufferGeometry();
const dustPos = new Float32Array(DUST_COUNT * 3);
const dustBase = new Float32Array(DUST_COUNT * 3);
const dustSpeed = new Float32Array(DUST_COUNT);
for (let i = 0; i < DUST_COUNT; i++) {
  dustBase[i * 3] = dustPos[i * 3] = (hash1(i * 3.1) - 0.5) * 14;
  dustBase[i * 3 + 1] = dustPos[i * 3 + 1] = 0.2 + hash1(i * 7.3) * 10.5;
  dustBase[i * 3 + 2] = dustPos[i * 3 + 2] = -7.5 + hash1(i * 11.7) * 13;
  dustSpeed[i] = 0.35 + hash1(i * 5.9) * 1.1;
}
dustGeo.setAttribute('position', new THREE.BufferAttribute(dustPos, 3));
scene.add(new THREE.Points(
  dustGeo,
  new THREE.PointsMaterial({ map: glowWarmTex, size: 0.14, transparent: true, opacity: 0.56, blending: THREE.AdditiveBlending, depthWrite: false, color: 0xffb8bf })
));

// ─── EQ Bars (Ignition Whip) ─────────────────────────────────────────────────
const barsGroup = new THREE.Group();
scene.add(barsGroup);
const eqBars = [];
for (let i = 0; i < 9; i++) {
  const x = (i - 4) * 0.44;
  const geo = new RoundedBoxGeometry(0.24, 1.0, 0.24, 3, 0.045);
  geo.translate(0, 0.5, 0);
  const mesh = new THREE.Mesh(geo, new THREE.MeshStandardMaterial({
    color: 0x6e030c, emissive: new THREE.Color(0xff0b22), emissiveIntensity: 2.0, roughness: 0.14, metalness: 0.45,
  }));
  mesh.position.set(x, 0, 0);
  barsGroup.add(mesh);
  eqBars.push({ mesh, baseX: x });
}

// ─── 3D MDim Logo Monolith ───────────────────────────────────────────────────
const logoGroup = new THREE.Group();
scene.add(logoGroup);
const logoBody = new THREE.Mesh(
  new RoundedBoxGeometry(2.14, 2.14, 0.22, 6, 0.42),
  new THREE.MeshStandardMaterial({ color: 0x160507, emissive: new THREE.Color(0x52040d), emissiveIntensity: 0.55, metalness: 0.88, roughness: 0.14 })
);
const logoFace = new THREE.Mesh(new THREE.PlaneGeometry(2.16, 2.16), new THREE.MeshBasicMaterial({ map: logoTex, transparent: true }));
logoFace.position.z = 0.114;
const logoFaceBack = logoFace.clone(); logoFaceBack.rotation.y = Math.PI; logoFaceBack.position.z = -0.114;
const logoHalo = new THREE.Mesh(new THREE.PlaneGeometry(6.8, 6.8), new THREE.MeshBasicMaterial({ map: glowRedTex, transparent: true, opacity: 0.72, blending: THREE.AdditiveBlending, depthWrite: false }));
logoHalo.position.z = -0.16;
logoGroup.add(logoBody, logoFace, logoFaceBack, logoHalo);

const shockRing = new THREE.Mesh(
  new THREE.TorusGeometry(1.15, 0.036, 12, 96),
  new THREE.MeshBasicMaterial({ color: 0xff3b4e, transparent: true, opacity: 0, blending: THREE.AdditiveBlending, depthWrite: false })
);
scene.add(shockRing);

const haloRingGroup = new THREE.Group();
scene.add(haloRingGroup);
const haloRingMat = new THREE.MeshBasicMaterial({ color: 0xff283e, transparent: true, opacity: 0, blending: THREE.AdditiveBlending, depthWrite: false });
const ringOuter = new THREE.Mesh(new THREE.TorusGeometry(1.66, 0.015, 8, 128), haloRingMat);
const ringInner = new THREE.Mesh(new THREE.TorusGeometry(1.38, 0.010, 8, 96), haloRingMat);
ringInner.rotation.x = 0.45;
haloRingGroup.add(ringOuter, ringInner);

// ─── 3D Paid Card ($19/mo) + Slash + Shards ─────────────────────────────────
const paidGroup = new THREE.Group();
scene.add(paidGroup);
const pC = document.createElement('canvas'); pC.width = 960; pC.height = 560;
const pg = pC.getContext('2d');
const pGrad = pg.createLinearGradient(0, 0, 960, 560);
pGrad.addColorStop(0, 'rgba(32, 22, 25, 0.98)'); pGrad.addColorStop(1, 'rgba(14, 10, 12, 0.98)');
pg.fillStyle = pGrad; roundRect(pg, 12, 12, 936, 536, 40); pg.fill();
pg.strokeStyle = 'rgba(243, 237, 230, 0.34)'; pg.lineWidth = 4; pg.stroke();
pg.textAlign = 'center';
pg.font = '700 28px Manrope, Segoe UI, sans-serif'; pg.fillStyle = 'rgba(243, 237, 230, 0.62)';
pg.fillText('TYPICAL MUSIC OVERLAY APPS', 480, 110);
pg.font = '700 138px "Bodoni Moda", Georgia, serif'; pg.fillStyle = '#f3ede6';
pg.fillText('$19 / mo', 480, 275);
pg.font = '600 30px Manrope, Segoe UI, sans-serif'; pg.fillStyle = 'rgba(243, 237, 230, 0.68)';
pg.fillText('Subscriptions · Paywalls · Closed Source', 480, 360);
pg.fillStyle = 'rgba(255, 31, 53, 0.16)'; roundRect(pg, 240, 412, 480, 82, 41); pg.fill();
pg.strokeStyle = 'rgba(255, 31, 53, 0.55)'; pg.lineWidth = 2; pg.stroke();
pg.font = '700 28px Manrope, Segoe UI, sans-serif'; pg.fillStyle = '#f3ede6';
pg.fillText('Upgrade to Pro →', 480, 463);
const paidTex = new THREE.CanvasTexture(pC); paidTex.colorSpace = THREE.SRGBColorSpace;
paidGroup.add(new THREE.Mesh(new RoundedBoxGeometry(3.9, 2.28, 0.16, 4, 0.18), metalDarkMat));
const paidFace = new THREE.Mesh(new THREE.PlaneGeometry(3.84, 2.22), new THREE.MeshBasicMaterial({ map: paidTex, transparent: true }));
paidFace.position.z = 0.086;
paidGroup.add(paidFace);

const slashBeam = new THREE.Mesh(new THREE.PlaneGeometry(6.6, 0.10), new THREE.MeshBasicMaterial({ color: 0xfff0f0, transparent: true, opacity: 0, blending: THREE.AdditiveBlending, depthWrite: false }));
const slashGlow = new THREE.Mesh(new THREE.PlaneGeometry(7.0, 0.72), new THREE.MeshBasicMaterial({ map: glowRedTex, transparent: true, opacity: 0, blending: THREE.AdditiveBlending, depthWrite: false }));
slashBeam.rotation.z = 0.52; slashGlow.rotation.z = 0.52;
scene.add(slashBeam, slashGlow);

const shardGroup = new THREE.Group(); scene.add(shardGroup);
const shards = [];
for (let i = 0; i < 38; i++) {
  const s = new THREE.Mesh(
    new THREE.OctahedronGeometry(0.11 + hash1(i * 4.2) * 0.20, 0),
    new THREE.MeshStandardMaterial({
      color: i % 3 === 0 ? 0xff283e : 0x2b2427,
      emissive: i % 3 === 0 ? new THREE.Color(0xff142c) : new THREE.Color(0x000000),
      emissiveIntensity: i % 3 === 0 ? 1.9 : 0,
      metalness: 0.78, roughness: 0.25, transparent: true, opacity: 0,
    })
  );
  const bx = (hash1(i * 2.1) - 0.5) * 3.4;
  const by = (hash1(i * 5.7) - 0.5) * 1.9;
  const ang = Math.atan2(by, bx) + (hash1(i * 9.3) - 0.5) * 0.8;
  const spd = 2.6 + hash1(i * 3.9) * 6.0;
  shards.push({ mesh: s, bx, by, vx: Math.cos(ang) * spd, vy: Math.sin(ang) * spd + 1.4, vz: (hash1(i * 8.1) - 0.35) * 4.5, rx: (hash1(i * 6.3) - 0.5) * 10, ry: (hash1(i * 1.7) - 0.5) * 10 });
  shardGroup.add(s);
}

// ─── Sculpted 3D DESKTOP MONITOR MOCKUP ──────────────────────────────────────
const deskScreenCanvas = document.createElement('canvas'); deskScreenCanvas.width = 1280; deskScreenCanvas.height = 720;
const dctx = deskScreenCanvas.getContext('2d');
const deskScreenTex = new THREE.CanvasTexture(deskScreenCanvas); deskScreenTex.colorSpace = THREE.SRGBColorSpace; deskScreenTex.anisotropy = 4;

const desktopRig = new THREE.Group(); scene.add(desktopRig);
const monW = 5.2, monH = 3.0, monY = 2.48;
const monBody = new THREE.Mesh(new RoundedBoxGeometry(monW + 0.16, monH + 0.16, 0.22, 4, 0.08), metalDarkMat);
monBody.position.set(0, monY, -0.10);
const monRim = new THREE.Mesh(new RoundedBoxGeometry(monW + 0.18, monH + 0.18, 0.04, 3, 0.07), metalSilverMat);
monRim.position.set(0, monY, -0.005);
const monBezel = new THREE.Mesh(new RoundedBoxGeometry(monW + 0.08, monH + 0.08, 0.03, 3, 0.04), bezelMat);
monBezel.position.set(0, monY, 0.016);
const monScreen = new THREE.Mesh(new THREE.PlaneGeometry(monW - 0.08, monH - 0.08), new THREE.MeshBasicMaterial({ map: deskScreenTex }));
monScreen.position.set(0, monY, 0.036);
const monBackGlow = new THREE.Mesh(new THREE.PlaneGeometry(monW + 3.8, monH + 3.0), new THREE.MeshBasicMaterial({ map: glowRedTex, transparent: true, opacity: 0.72, blending: THREE.AdditiveBlending, depthWrite: false }));
monBackGlow.position.set(0, monY, -0.34);
const monEdgeStrip = new THREE.Mesh(new RoundedBoxGeometry(monW + 0.24, monH + 0.24, 0.035, 3, 0.09), crimsonEdgeMat);
monEdgeStrip.position.set(0, monY, -0.22);
const standNeck = new THREE.Mesh(new RoundedBoxGeometry(0.44, 1.32, 0.16, 3, 0.04), metalSilverMat);
standNeck.position.set(0, 0.74, -0.36); standNeck.rotation.x = 0.08;
const standBase = new THREE.Mesh(new RoundedBoxGeometry(1.86, 0.085, 1.02, 4, 0.038), metalSilverMat);
standBase.position.set(0, 0.045, -0.18);
const deskShadow = new THREE.Mesh(new THREE.PlaneGeometry(6.4, 2.8), new THREE.MeshBasicMaterial({ map: softShadowTex, transparent: true, opacity: 0.85, depthWrite: false }));
deskShadow.rotation.x = -Math.PI / 2; deskShadow.position.set(0, 0.008, 0);
desktopRig.add(monBody, monRim, monBezel, monScreen, monBackGlow, monEdgeStrip, standNeck, standBase, deskShadow);

// ─── Sculpted 3D LAPTOP MOCKUP ───────────────────────────────────────────────
const lapScreenCanvas = document.createElement('canvas'); lapScreenCanvas.width = 1280; lapScreenCanvas.height = 800;
const lctx = lapScreenCanvas.getContext('2d');
const lapScreenTex = new THREE.CanvasTexture(lapScreenCanvas); lapScreenTex.colorSpace = THREE.SRGBColorSpace; lapScreenTex.anisotropy = 4;

const laptopRig = new THREE.Group(); scene.add(laptopRig);
const lapW = 4.05, lapD = 2.62, lidH = 2.55;
const lapBase = new THREE.Mesh(new RoundedBoxGeometry(lapW, 0.125, lapD, 4, 0.045), metalDarkMat);
lapBase.position.set(0, 0.065, 0);
const lapDeckTop = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW - 0.12, lapD - 0.12),
  new THREE.MeshStandardMaterial({ map: makeKeyboardDeckTexture(), roughness: 0.42, metalness: 0.55, emissive: new THREE.Color(0x2e060b), emissiveIntensity: 0.65 })
);
lapDeckTop.rotation.x = -Math.PI / 2; lapDeckTop.position.set(0, 0.13, 0);
const lapFrontTrim = new THREE.Mesh(new RoundedBoxGeometry(lapW - 0.04, 0.025, 0.04, 2, 0.01), metalSilverMat);
lapFrontTrim.position.set(0, 0.09, lapD / 2 - 0.01);
const lapHingePivot = new THREE.Group(); lapHingePivot.position.set(0, 0.13, -lapD / 2 + 0.08);
const hingeBar = new THREE.Mesh(new THREE.CylinderGeometry(0.055, 0.055, lapW * 0.62, 20), bezelMat);
hingeBar.rotation.z = Math.PI / 2; lapHingePivot.add(hingeBar);
const lidPivot = new THREE.Group(); lidPivot.rotation.x = -0.32; lapHingePivot.add(lidPivot);
const lidShell = new THREE.Mesh(new RoundedBoxGeometry(lapW, lidH, 0.075, 4, 0.04), metalSilverMat);
lidShell.position.set(0, lidH / 2 + 0.02, -0.02);
const lidBezel = new THREE.Mesh(new RoundedBoxGeometry(lapW - 0.06, lidH - 0.06, 0.022, 3, 0.03), bezelMat);
lidBezel.position.set(0, lidH / 2 + 0.02, 0.016);
const lapScreen = new THREE.Mesh(new THREE.PlaneGeometry(lapW - 0.22, lidH - 0.28), new THREE.MeshBasicMaterial({ map: lapScreenTex }));
lapScreen.position.set(0, lidH / 2 + 0.04, 0.031);
const lapBackGlow = new THREE.Mesh(new THREE.PlaneGeometry(lapW + 2.8, lidH + 2.0), new THREE.MeshBasicMaterial({ map: glowRedTex, transparent: true, opacity: 0.58, blending: THREE.AdditiveBlending, depthWrite: false }));
lapBackGlow.position.set(0, lidH / 2 + 0.1, -0.25);
lidPivot.add(lidShell, lidBezel, lapScreen, lapBackGlow);
const lapShadow = new THREE.Mesh(new THREE.PlaneGeometry(lapW + 2.2, lapD + 1.8), new THREE.MeshBasicMaterial({ map: softShadowTex, transparent: true, opacity: 0.82, depthWrite: false }));
lapShadow.rotation.x = -Math.PI / 2; lapShadow.position.set(0, 0.008, 0);
laptopRig.add(lapBase, lapDeckTop, lapFrontTrim, lapHingePivot, lapShadow);

// ─── 460-Particle Morphing 3D ASCII Music Note Visualizer ────────────────────
function sampleTrebleClef(n) {
  const pts = [];
  for (let i = 0; i < n; i++) {
    const u = i / n;
    let x = 0, y = 0, z = (hash1(i * 13.1) - 0.5) * 0.22;
    if (u < 0.34) {
      const a = (u / 0.34) * Math.PI * 2.55 - 0.3;
      const r = 0.26 + (u / 0.34) * 0.32;
      x = Math.cos(a) * r + 0.04; y = Math.sin(a) * r - 0.24;
    } else if (u < 0.62) {
      const t = (u - 0.34) / 0.28;
      const a = t * Math.PI * 1.45 - Math.PI * 0.2;
      x = Math.cos(a) * 0.26 + 0.09; y = 0.45 + Math.sin(a) * 0.52;
    } else if (u < 0.90) {
      const t = (u - 0.62) / 0.28;
      y = lerp(1.02, -0.95, t); x = Math.sin(t * Math.PI * 2.0) * 0.14 - 0.04;
    } else {
      const t = (u - 0.90) / 0.10;
      const a = t * Math.PI * 1.8;
      x = -0.22 + Math.cos(a) * 0.15; y = -0.88 + Math.sin(a) * 0.15;
    }
    const sp = (hash1(i * 7.7) - 0.5) * 0.065;
    pts.push(x + sp, y + sp, z);
  }
  return pts;
}
function sampleEighthNote(n) {
  const pts = [];
  for (let i = 0; i < n; i++) {
    const u = i / n;
    let x = 0, y = 0, z = (hash1(i * 19.3) - 0.5) * 0.22;
    if (u < 0.38) {
      const a = hash1(i * 3.7) * Math.PI * 2, r = Math.sqrt(hash1(i * 5.3));
      const lx = Math.cos(a) * 0.38 * r, ly = Math.sin(a) * 0.26 * r;
      const ca = Math.cos(0.35), sa = Math.sin(0.35);
      x = lx * ca - ly * sa - 0.22; y = lx * sa + ly * ca - 0.58;
    } else if (u < 0.72) {
      const t = (u - 0.38) / 0.34;
      x = 0.14 + (hash1(i * 2.9) - 0.5) * 0.07; y = lerp(-0.52, 0.88, t);
    } else {
      const t = (u - 0.72) / 0.28;
      x = 0.14 + Math.sin(t * Math.PI * 0.88) * 0.55; y = 0.88 - t * 0.82 - Math.sin(t * Math.PI) * 0.08;
    }
    pts.push(x, y, z);
  }
  return pts;
}
function sampleBeamedNotes(n) {
  const pts = [];
  for (let i = 0; i < n; i++) {
    const u = i / n;
    let x = 0, y = 0, z = (hash1(i * 23.1) - 0.5) * 0.24;
    if (u < 0.22) {
      const a = hash1(i * 4.1) * Math.PI * 2, r = Math.sqrt(hash1(i * 9.7));
      x = -0.58 + Math.cos(a) * 0.28 * r; y = -0.62 + Math.sin(a) * 0.20 * r;
    } else if (u < 0.44) {
      const a = hash1(i * 6.3) * Math.PI * 2, r = Math.sqrt(hash1(i * 11.3));
      x = 0.42 + Math.cos(a) * 0.28 * r; y = -0.45 + Math.sin(a) * 0.20 * r;
    } else if (u < 0.60) {
      const t = (u - 0.44) / 0.16; x = -0.34 + (hash1(i * 1.9) - 0.5) * 0.06; y = lerp(-0.56, 0.70, t);
    } else if (u < 0.76) {
      const t = (u - 0.60) / 0.16; x = 0.66 + (hash1(i * 3.3) - 0.5) * 0.06; y = lerp(-0.38, 0.88, t);
    } else {
      const t = (u - 0.76) / 0.24; const b = i % 2;
      x = lerp(-0.36, 0.68, t); y = lerp(0.68, 0.86, t) - b * 0.22;
    }
    pts.push(x, y, z);
  }
  return pts;
}

const ASCII_COUNT = 460;
const allShapes = [sampleTrebleClef(ASCII_COUNT), sampleEighthNote(ASCII_COUNT), sampleBeamedNotes(ASCII_COUNT)];
const GLYPHS = ['@', '#', '%', '*', '+', '♪', '♫', ':'];
const glyphMats = GLYPHS.map((ch, idx) => {
  const c = document.createElement('canvas'); c.width = 64; c.height = 64;
  const g = c.getContext('2d');
  g.font = '700 44px "JetBrains Mono", Consolas, monospace';
  g.textAlign = 'center'; g.textBaseline = 'middle';
  g.shadowColor = '#ff1f35'; g.shadowBlur = 12;
  g.fillStyle = idx % 3 === 0 ? '#fff5f3' : idx % 3 === 1 ? '#ff3a4d' : '#ff99a3';
  g.fillText(ch, 32, 34);
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace;
  return new THREE.SpriteMaterial({ map: t, transparent: true, opacity: 0.96, blending: THREE.AdditiveBlending, depthWrite: false });
});

const noteRig = new THREE.Group(); noteRig.renderOrder = 4; scene.add(noteRig);
const asciiSprites = [];
for (let i = 0; i < ASCII_COUNT; i++) {
  const sp = new THREE.Sprite(glyphMats[i % glyphMats.length]);
  sp.renderOrder = 4; noteRig.add(sp);
  const th = hash1(i * 15.7) * Math.PI * 2, ph = (hash1(i * 21.3) - 0.5) * Math.PI;
  asciiSprites.push({ sp, phase: hash1(i * 4.9), dx: Math.cos(th) * Math.cos(ph), dy: Math.sin(ph), dz: Math.sin(th) * Math.cos(ph), dist: 0.8 + hash1(i * 8.9) * 1.7 });
}

// ─── Screen Canvas Renderers ─────────────────────────────────────────────────
function drawEdgeGlow(g, w, h, t, mode, bass, thickness = 44) {
  const pulse = 1 + bass * 0.65;
  const alpha = clamp(0.5 + bass * 0.5, 0, 1);
  if (mode === 'ascii') {
    g.save();
    g.font = '700 20px "JetBrains Mono", Consolas, monospace';
    const ramp = ' .:-=+*#%@';
    for (let x = 14; x < w - 10; x += 24) {
      for (const y of [22, 46, h - 40, h - 16]) {
        const e = clamp((0.5 + 0.5 * Math.sin(x * 0.015 + t * 5.6 + (y > h / 2 ? 2.1 : 0))) * (0.48 + bass * 0.85), 0.1, 0.99);
        g.fillStyle = e > 0.72 ? '#f3ede6' : `rgba(255, 31, 53, ${0.38 + e * 0.62})`;
        g.fillText(ramp[Math.floor(e * (ramp.length - 1))], x, y);
      }
    }
    for (let y = 70; y < h - 64; y += 24) {
      for (const x of [16, 40, w - 44, w - 20]) {
        const e = clamp((0.5 + 0.5 * Math.cos(y * 0.018 - t * 4.9 + (x > w / 2 ? 1.4 : 0))) * (0.48 + bass * 0.85), 0.1, 0.99);
        g.fillStyle = e > 0.72 ? '#f3ede6' : `rgba(255, 31, 53, ${0.38 + e * 0.62})`;
        g.fillText(ramp[Math.floor(e * (ramp.length - 1))], x, y);
      }
    }
    g.restore();
    return;
  }
  const pad = thickness * pulse;
  const tg = g.createLinearGradient(0, 0, 0, pad * 2.1); tg.addColorStop(0, `rgba(255,31,53,${0.9 * alpha})`); tg.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = tg; g.fillRect(0, 0, w, pad * 2.1);
  const bg = g.createLinearGradient(0, h, 0, h - pad * 2.2); bg.addColorStop(0, `rgba(255,48,68,${0.88 * alpha})`); bg.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = bg; g.fillRect(0, h - pad * 2.2, w, pad * 2.2);
  const lg = g.createLinearGradient(0, 0, pad * 1.9, 0); lg.addColorStop(0, `rgba(255,31,53,${0.85 * alpha})`); lg.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = lg; g.fillRect(0, 0, pad * 1.9, h);
  const rg = g.createLinearGradient(w, 0, w - pad * 1.9, 0); rg.addColorStop(0, `rgba(255,31,53,${0.85 * alpha})`); rg.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = rg; g.fillRect(w - pad * 1.9, 0, pad * 1.9, h);
  const hx = w / 2 + Math.cos(t * 2.2) * (w * 0.45), hy = h / 2 + Math.sin(t * 2.2) * (h * 0.45);
  const orb = g.createRadialGradient(hx, hy, 10, hx, hy, 380);
  orb.addColorStop(0, 'rgba(255,220,222,0.34)'); orb.addColorStop(0.35, 'rgba(255,31,53,0.28)'); orb.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = orb; g.fillRect(0, 0, w, h);
}

function drawDesktopScreen(t, bass, kick, mode) {
  const w = 1280, h = 720;
  dctx.fillStyle = '#070405'; dctx.fillRect(0, 0, w, h);
  const wg = dctx.createRadialGradient(w / 2, h / 2, 40, w / 2, h / 2, 720);
  wg.addColorStop(0, mode === 'night' ? '#140306' : '#26060b'); wg.addColorStop(1, '#050303');
  dctx.fillStyle = wg; dctx.fillRect(0, 0, w, h);

  if (mode === 'flow') {
    drawEdgeGlow(dctx, w, h, t, 'flow', bass, 48);
    dctx.textAlign = 'center'; dctx.textBaseline = 'middle';
    dctx.font = '700 84px "Bodoni Moda", Georgia, serif';
    const words = ['every', 'beat', 'leaves', 'a', 'light'];
    const prog = invLerp(4.69, 6.45, t) * words.length;
    const widths = words.map((wd) => dctx.measureText(wd + ' ').width);
    const totalW = dctx.measureText(words.join(' ')).width;
    let cx = w / 2 - totalW / 2;
    words.forEach((wd, i) => {
      const a = clamp(prog - i, 0, 1);
      dctx.fillStyle = a > 0.1 ? (a > 0.8 ? '#f3ede6' : '#ff2f45') : 'rgba(243,237,230,0.3)';
      dctx.textAlign = 'left'; dctx.fillText(wd, cx, h * 0.50);
      cx += widths[i];
    });
  } else if (mode === 'effects') {
    drawEdgeGlow(dctx, w, h, t, 'flow', bass, 52);
    const words = ['electric', 'horizon', 'crimson', 'frequency', 'heartbeat'];
    const idx = Math.floor(invLerp(6.56, 8.44, t) * words.length) % words.length;
    const lu = (invLerp(6.56, 8.44, t) * words.length) % 1;
    const wd = words[idx];
    dctx.textAlign = 'center'; dctx.textBaseline = 'middle';
    if (idx % 3 === 0) {
      dctx.font = '700 124px "Bodoni Moda", Georgia, serif';
      const mw = dctx.measureText(wd).width + 64;
      dctx.fillStyle = '#ff1f35'; roundRect(dctx, w / 2 - mw / 2, h / 2 - 64, mw * aeSnap(lu * 1.4), 128, 20); dctx.fill();
      dctx.fillStyle = '#f3ede6'; dctx.fillText(wd, w / 2, h / 2);
    } else if (idx % 3 === 1) {
      dctx.font = '800 132px Manrope, Segoe UI, sans-serif';
      for (let d = 14; d >= 1; d--) { dctx.fillStyle = d < 4 ? '#ff1f35' : '#6e0814'; dctx.fillText(wd, w / 2 + d * 2, h / 2 + d * 2); }
      dctx.fillStyle = '#f3ede6'; dctx.fillText(wd, w / 2, h / 2);
    } else {
      dctx.font = '800 126px Manrope, Segoe UI, sans-serif';
      const sp = Math.round(12 * (0.4 + bass));
      dctx.fillStyle = 'rgba(255,31,53,0.9)'; dctx.fillText(wd, w / 2 - sp, h / 2);
      dctx.fillStyle = '#f3ede6'; dctx.fillText(wd, w / 2, h / 2);
    }
  } else if (mode === 'ascii') {
    drawEdgeGlow(dctx, w, h, t, 'ascii', bass, 44);
    const snap = aePop(invLerp(8.44, 9.0, t));
    dctx.save(); dctx.translate(w / 2, h / 2); dctx.scale(lerp(1.3, 1.0 + kick * 0.06, snap), lerp(0.7, 1.0 + kick * 0.06, snap));
    dctx.font = '800 134px Manrope, Segoe UI, sans-serif'; dctx.textAlign = 'center'; dctx.textBaseline = 'middle';
    dctx.fillStyle = '#090203'; dctx.fillText('DIMENSION', 12, 13);
    dctx.strokeStyle = '#f3ede6'; dctx.lineWidth = 24; dctx.lineJoin = 'round'; dctx.strokeText('DIMENSION', 0, 0);
    dctx.strokeStyle = '#120709'; dctx.lineWidth = 14; dctx.strokeText('DIMENSION', 0, 0);
    dctx.fillStyle = '#ff1f35'; dctx.fillText('DIMENSION', 0, 0);
    dctx.save(); dctx.beginPath(); dctx.rect(-580, -82, 1160, 62); dctx.clip(); dctx.fillStyle = '#ff6a78'; dctx.fillText('DIMENSION', 0, 0); dctx.restore();
    dctx.save(); dctx.beginPath(); dctx.rect(-580, 22, 1160, 64); dctx.clip(); dctx.fillStyle = '#990d1b'; dctx.fillText('DIMENSION', 0, 0); dctx.restore();
    dctx.restore();
    // Cel heart beside word
    dctx.save(); dctx.translate(w * 0.84, h * 0.30 + Math.sin(t * 5) * 10); dctx.scale(1 + kick * 0.16, 1 + kick * 0.16);
    dctx.beginPath(); dctx.moveTo(0, 28); dctx.bezierCurveTo(-50, -10, -50, -52, 0, -24); dctx.bezierCurveTo(50, -52, 50, -10, 0, 28); dctx.closePath();
    dctx.strokeStyle = '#f3ede6'; dctx.lineWidth = 14; dctx.stroke(); dctx.strokeStyle = '#100608'; dctx.lineWidth = 7; dctx.stroke();
    dctx.fillStyle = '#ff1f35'; dctx.fill(); dctx.restore();
  } else {
    drawEdgeGlow(dctx, w, h, t, 'night', bass * 0.65, 74);
    dctx.textAlign = 'center'; dctx.textBaseline = 'middle';
    dctx.font = '600 198px "Bodoni Moda", Georgia, serif'; dctx.fillStyle = '#f3ede6';
    dctx.fillText('23:47', w / 2, h * 0.45);
    dctx.font = '600 34px Manrope, Segoe UI, sans-serif'; dctx.fillStyle = '#ff7280';
    dctx.fillText('sleep while the light keeps watch', w / 2, h * 0.66);
  }
  deskScreenTex.needsUpdate = true;
}

function drawLaptopScreen(t, bass, mode) {
  const w = 1280, h = 800;
  lctx.fillStyle = '#070405'; lctx.fillRect(0, 0, w, h);
  if (mode === 'night') {
    drawEdgeGlow(lctx, w, h, t + 1.0, 'night', bass * 0.6, 68);
    lctx.textAlign = 'center'; lctx.textBaseline = 'middle';
    lctx.font = '600 166px "Bodoni Moda", Georgia, serif'; lctx.fillStyle = '#f3ede6';
    lctx.fillText('23:47', w / 2, h * 0.44);
    lctx.font = '600 28px Manrope, Segoe UI, sans-serif'; lctx.fillStyle = '#ff7280';
    lctx.fillText('MDim Night Mode · OLED Safe', w / 2, h * 0.64);
  } else {
    drawEdgeGlow(lctx, w, h, t, 'flow', bass, 38);
    lctx.fillStyle = 'rgba(24, 15, 18, 0.94)'; roundRect(lctx, 64, 62, w - 128, h - 124, 34); lctx.fill();
    lctx.strokeStyle = 'rgba(255, 31, 53, 0.42)'; lctx.lineWidth = 3; lctx.stroke();
    lctx.drawImage(logoImg, 108, 102, 56, 56);
    lctx.textAlign = 'left'; lctx.textBaseline = 'middle';
    lctx.font = '800 34px Manrope, Segoe UI, sans-serif'; lctx.fillStyle = '#f3ede6'; lctx.fillText('MDim', 182, 120);
    lctx.font = '700 19px "JetBrains Mono", monospace'; lctx.fillStyle = '#ff6b78'; lctx.fillText('3D ASCII VISUALIZER · LIVE', 182, 150);
    const cards = [
      { y: 214, t: 'Audio Source', v: 'Spotify · Apple Music' },
      { y: 332, t: 'Note Mode', v: 'Auto-Cycle Morphing' },
      { y: 450, t: 'Reaction', v: 'Sound-Scatter Physics' },
    ];
    cards.forEach((c, i) => {
      lctx.fillStyle = i === 1 ? 'rgba(255,31,53,0.22)' : 'rgba(255,255,255,0.06)';
      roundRect(lctx, 108, c.y, w - 216, 94, 24); lctx.fill();
      lctx.strokeStyle = i === 1 ? 'rgba(255,31,53,0.75)' : 'rgba(255,255,255,0.09)'; lctx.lineWidth = 2; lctx.stroke();
      lctx.textAlign = 'left'; lctx.font = '700 28px Manrope, Segoe UI, sans-serif'; lctx.fillStyle = '#f3ede6'; lctx.fillText(c.t, 146, c.y + 47);
      lctx.textAlign = 'right'; lctx.font = '700 24px "JetBrains Mono", monospace'; lctx.fillStyle = i === 1 ? '#ff7c89' : 'rgba(243,237,230,0.72)'; lctx.fillText(c.v, w - 146, c.y + 47);
    });
    for (let i = 0; i < 32; i++) {
      const e = 0.25 + 0.75 * Math.abs(Math.sin(t * 9 + i * 0.45)) * (0.45 + bass * 0.9);
      const bh = 14 + e * 56;
      lctx.fillStyle = i % 4 === 0 ? '#f3ede6' : '#ff1f35';
      roundRect(lctx, 144 + i * 31, 650 - bh / 2, 16, bh, 6); lctx.fill();
    }
  }
  lapScreenTex.needsUpdate = true;
}

// ─── AE Kinetic Typography Primitives (with Real Speed-Graph Motion Blur!) ───
function drawKineticWord(text, x, y, size, fontSpec, color, progress, opts = {}) {
  const {
    dir = 'up', // 'up' | 'down' | 'left' | 'right' | 'zoom'
    curve = aeSnap,
    italic = false,
    align = 'center',
    outlineOnly = false,
    ghosts = 3,
    travel = 140 * SC,
    alphaMul = 1,
    rgbSplit = 0,
  } = opts;
  if (progress <= 0 || alphaMul <= 0.01) return;

  const p = curve(clamp(progress));
  const vel = aeVel(curve, clamp(progress));
  const dx = dir === 'left' ? (1 - p) * travel : dir === 'right' ? -(1 - p) * travel : 0;
  const dy = dir === 'up' ? (1 - p) * travel : dir === 'down' ? -(1 - p) * travel : 0;
  const sx = dir === 'zoom' ? lerp(1.55, 1.0, p) : 1 + Math.min(0.14, vel * 0.04) * (dir === 'left' || dir === 'right' ? 1 : -0.45);
  const sy = dir === 'zoom' ? lerp(1.55, 1.0, p) : 1 + Math.min(0.16, vel * 0.045) * (dir === 'up' || dir === 'down' ? 1 : -0.35);

  const smear = Math.min(34 * SC, vel * 6.5 * SC);

  hctx.save();
  hctx.font = `${italic ? 'italic ' : ''}${fontSpec}`;
  hctx.textAlign = align;
  hctx.textBaseline = 'middle';

  // Authentic AE Directional Motion-Blur Ghosts proportional to Speed Graph derivative!
  if (smear > 2.0 && ghosts > 0) {
    for (let g = ghosts; g >= 1; g--) {
      const f = g / ghosts;
      const gx = x + dx + (dir === 'left' ? smear * f : dir === 'right' ? -smear * f : 0);
      const gy = y + dy + (dir === 'up' ? smear * f : dir === 'down' ? -smear * f : 0);
      hctx.save();
      hctx.translate(gx, gy);
      hctx.scale(sx, sy);
      hctx.globalAlpha = clamp(p * 1.4) * (0.14 / g) * alphaMul;
      hctx.fillStyle = color;
      hctx.fillText(text, 0, 0);
      hctx.restore();
    }
  }

  // Optional chromatic RGB hit split
  if (rgbSplit > 0.5) {
    hctx.save();
    hctx.translate(x + dx, y + dy);
    hctx.scale(sx, sy);
    hctx.globalAlpha = clamp(p * 1.4) * 0.72 * alphaMul;
    hctx.fillStyle = '#ff1f35';
    hctx.fillText(text, -rgbSplit, 0);
    hctx.fillStyle = '#f3ede6';
    hctx.fillText(text, rgbSplit, 0);
    hctx.restore();
  }

  hctx.translate(x + dx, y + dy);
  hctx.scale(sx, sy);
  hctx.globalAlpha = clamp(p * 1.65) * alphaMul;
  if (outlineOnly) {
    hctx.lineWidth = Math.max(2, size * 0.032);
    hctx.strokeStyle = color;
    hctx.strokeText(text, 0, 0);
  } else {
    hctx.fillStyle = color;
    hctx.fillText(text, 0, 0);
  }
  hctx.restore();
}

function drawPill(x, y, text, alpha, opts = {}) {
  if (alpha <= 0.01) return;
  const { bg = 'rgba(18, 7, 9, 0.85)', border = 'rgba(255, 31, 53, 0.72)', fg = C_WHITE, scale = 1, size = 26 } = opts;
  hctx.save();
  hctx.translate(x, y);
  hctx.scale(scale, scale);
  hctx.globalAlpha = clamp(alpha);
  hctx.font = `700 ${Math.round(size * SC)}px "JetBrains Mono", Consolas, monospace`;
  const w = hctx.measureText(text).width + 54 * SC;
  const h = (size * 2.25) * SC;
  hctx.fillStyle = bg;
  roundRect(hctx, -w / 2, -h / 2, w, h, h / 2);
  hctx.fill();
  hctx.strokeStyle = border;
  hctx.lineWidth = 2.4 * SC;
  hctx.stroke();
  hctx.fillStyle = fg;
  hctx.textAlign = 'center';
  hctx.textBaseline = 'middle';
  hctx.fillText(text, 0, 2 * SC);
  hctx.restore();
}

// ─── Whip-Pan Streak Lines Overlay (Authentic AE Transition Energy!) ─────────
function drawWhipLines(strength, horizontal = true) {
  if (strength <= 0.02) return;
  hctx.save();
  hctx.globalAlpha = strength * 0.65;
  for (let i = 0; i < 16; i++) {
    const pos = hash1(i * 17.3);
    const len = (260 + hash1(i * 5.9) * 520) * SC * strength;
    hctx.fillStyle = i % 3 === 0 ? C_WHITE : C_RED_HEX;
    if (horizontal) {
      hctx.fillRect(pos * WIDTH - len / 2, hash1(i * 9.1) * HEIGHT, len, (3 + (i % 4) * 2) * SC);
    } else {
      hctx.fillRect(hash1(i * 9.1) * WIDTH, pos * HEIGHT - len / 2, (3 + (i % 4) * 2) * SC, len);
    }
  }
  hctx.restore();
}

// ─── Vertical 9:16 Safe HUD Layer ────────────────────────────────────────────
function drawReelHUD(t, bass, kick, kickSmooth, frameIdx) {
  hctx.clearRect(0, 0, WIDTH, HEIGHT);

  // Subtle top/bottom editorial frame vignette
  const vig = hctx.createRadialGradient(WIDTH / 2, HEIGHT / 2, WIDTH * 0.28, WIDTH / 2, HEIGHT / 2, HEIGHT * 0.62);
  vig.addColorStop(0, 'rgba(0,0,0,0)');
  vig.addColorStop(1, 'rgba(3,1,2,0.62)');
  hctx.fillStyle = vig;
  hctx.fillRect(0, 0, WIDTH, HEIGHT);

  // Minimal beat-reactive hairline progress bar along bottom edge
  const prog = frameIdx / Math.max(1, TOTAL_FRAMES - 1);
  hctx.fillStyle = 'rgba(243,237,230,0.12)';
  hctx.fillRect(0, HEIGHT - 8 * SC, WIDTH, 8 * SC);
  hctx.fillStyle = C_RED_HEX;
  hctx.fillRect(0, HEIGHT - 8 * SC, WIDTH * prog, 8 * SC);

  // Micro corner brand tag (skip during pure strobe kinetic cards for clean contrast)
  const inStrobe = t >= 16.88 && t < 20.16;
  const inRecap = t >= 23.91 && t < 26.25;
  if (t > 2.34 && t < 26.25 && !inStrobe && !inRecap) {
    hctx.save();
    hctx.drawImage(logoImg, 54 * SC, 68 * SC, 46 * SC, 46 * SC);
    hctx.font = `800 ${Math.round(28 * SC)}px Manrope, Segoe UI, sans-serif`;
    hctx.fillStyle = C_WHITE;
    hctx.textAlign = 'left'; hctx.textBaseline = 'middle';
    hctx.fillText('MDim', 114 * SC, 92 * SC);
    hctx.textAlign = 'right';
    hctx.font = `700 ${Math.round(18 * SC)}px "JetBrains Mono", monospace`;
    hctx.fillStyle = 'rgba(243,237,230,0.52)';
    hctx.fillText('FREE · OPEN SOURCE', WIDTH - 54 * SC, 92 * SC);
    hctx.restore();
  }

  // ── 0.00 – 2.34s: BEAT-LOCKED KINETIC HOOK ──
  if (t < 2.34) {
    const out = 1 - aeExit(invLerp(1.88, 2.28, t));
    if (t < 0.47) {
      drawKineticWord('YOUR', WIDTH / 2, HEIGHT * 0.25, 162 * SC, `800 ${Math.round(162 * SC)}px Manrope, sans-serif`, C_WHITE, invLerp(0.0, 0.26, t), { dir: 'zoom', curve: aeSnap, rgbSplit: kickSmooth * 10 * SC });
    } else if (t < 0.94) {
      drawKineticWord('MUSIC', WIDTH / 2, HEIGHT * 0.25, 178 * SC, `800 ${Math.round(178 * SC)}px Manrope, sans-serif`, C_WHITE, invLerp(0.47, 0.70, t), { dir: 'left', curve: aeSnap, rgbSplit: 7 * SC });
    } else if (t < 1.41) {
      drawKineticWord('DESERVES', WIDTH / 2, HEIGHT * 0.21, 114 * SC, `800 ${Math.round(114 * SC)}px Manrope, sans-serif`, C_WHITE, invLerp(0.94, 1.14, t), { dir: 'right', curve: aeSnap });
      drawKineticWord('BETTER.', WIDTH / 2, HEIGHT * 0.305, 148 * SC, `700 ${Math.round(148 * SC)}px "Bodoni Moda", serif`, C_RED_HEX, invLerp(1.04, 1.28, t), { dir: 'up', italic: true, curve: aePop });
    } else {
      drawKineticWord('LIGHT.', WIDTH / 2, HEIGHT * 0.23, 168 * SC, `700 ${Math.round(168 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(1.41, 1.64, t), { dir: 'zoom', italic: true, curve: aePop, alphaMul: out, rgbSplit: (1 - invLerp(1.41, 1.64, t)) * 18 * SC });
      drawKineticWord('MUSICAL DIMENSION', WIDTH / 2, HEIGHT * 0.78, 28 * SC, `700 ${Math.round(28 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(1.52, 1.82, t), { dir: 'up', curve: aeSnap, alphaMul: out });
    }
  }

  // ── 2.34 – 4.69s: PAID ($19/mo) -> SLASH -> FREE & OPEN SOURCE ──
  else if (t < 4.69) {
    if (t < 3.78) {
      const a = 1 - smoothstep(3.62, 3.78, t);
      drawKineticWord('APPS LIKE THIS', WIDTH / 2, HEIGHT * 0.16, 46 * SC, `700 ${Math.round(46 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(2.38, 2.66, t), { dir: 'down', curve: aeSnap, alphaMul: a });
      drawKineticWord('are usually paid.', WIDTH / 2, HEIGHT * 0.23, 96 * SC, `700 ${Math.round(96 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(2.44, 2.82, t), { dir: 'up', italic: true, curve: aeSnap, alphaMul: a });
    } else {
      const bgFlash = Math.exp(-Math.pow((t - 3.78) / 0.08, 2));
      if (bgFlash > 0.02) { hctx.fillStyle = `rgba(255,31,53,${bgFlash * 0.55})`; hctx.fillRect(0, 0, WIDTH, HEIGHT); }
      drawKineticWord('NOT', WIDTH / 2, HEIGHT * 0.24, 54 * SC, `700 ${Math.round(54 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(3.80, 4.02, t), { dir: 'down', curve: aeSnap });
      drawKineticWord('MDim.', WIDTH / 2, HEIGHT * 0.34, 186 * SC, `700 ${Math.round(186 * SC)}px "Bodoni Moda", serif`, C_RED_HEX, invLerp(3.82, 4.10, t), { dir: 'zoom', italic: true, curve: aePop, rgbSplit: (1 - invLerp(3.82, 4.12, t)) * 18 * SC });
      drawKineticWord('100% FREE.', WIDTH / 2, HEIGHT * 0.49, 128 * SC, `800 ${Math.round(128 * SC)}px Manrope, sans-serif`, C_WHITE, invLerp(3.94, 4.18, t), { dir: 'left', curve: aeSnap });
      drawKineticWord('OPEN SOURCE.', WIDTH / 2, HEIGHT * 0.59, 108 * SC, `800 ${Math.round(108 * SC)}px Manrope, sans-serif`, C_RED_HEX, invLerp(4.06, 4.30, t), { dir: 'right', curve: aeSnap });
      const bp = aePop(invLerp(4.06, 4.30, t));
      drawPill(WIDTH * 0.28, HEIGHT * 0.72, 'MIT LICENSE', bp, { scale: bp, size: 22 });
      drawPill(WIDTH * 0.72, HEIGHT * 0.72, 'ZERO ADS', bp, { scale: bp, size: 22 });
      const bp2 = aePop(invLerp(4.12, 4.36, t));
      drawPill(WIDTH * 0.50, HEIGHT * 0.795, 'NO SUBSCRIPTIONS · LOCAL FFT', bp2, { scale: bp2, size: 22 });
    }
  }

  // ── 4.69 – 8.44s: 01 · EDGE GLOW & 23 LYRIC EFFECTS (Desktop Monitor!) ──
  else if (t < 8.44) {
    if (t < 6.56) {
      drawKineticWord('01 · SCREEN-EDGE LIGHTING', WIDTH / 2, HEIGHT * 0.16, 26 * SC, `700 ${Math.round(26 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(4.72, 4.98, t), { dir: 'left', curve: aeSnap });
      drawKineticWord('Colors pulled from', WIDTH / 2, HEIGHT * 0.22, 68 * SC, `700 ${Math.round(68 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(4.76, 5.06, t), { dir: 'up', curve: aeSnap });
      drawKineticWord('your album art.', WIDTH / 2, HEIGHT * 0.28, 86 * SC, `700 ${Math.round(86 * SC)}px "Bodoni Moda", serif`, C_RED_HEX, invLerp(4.84, 5.18, t), { dir: 'up', italic: true, curve: aeSnap });
      drawPill(WIDTH / 2, HEIGHT * 0.835, 'FLOW · PULSE · RIPPLE · ASCII EDGE', aePop(invLerp(5.05, 5.38, t)), { size: 22 });
    } else {
      const fxCount = Math.min(23, Math.max(1, Math.floor(aeSnap(invLerp(6.56, 7.65, t)) * 23) + 1));
      drawKineticWord('02 · WORD-SYNCED LYRICS', WIDTH / 2, HEIGHT * 0.15, 26 * SC, `700 ${Math.round(26 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(6.58, 6.80, t), { dir: 'right', curve: aeSnap });
      drawKineticWord(`${String(fxCount).padStart(2, '0')} EFFECTS.`, WIDTH / 2, HEIGHT * 0.24, 134 * SC, `800 ${Math.round(134 * SC)}px Manrope, sans-serif`, C_WHITE, invLerp(6.56, 6.84, t), { dir: 'zoom', curve: aePop });
      drawKineticWord('Auto mix at every break.', WIDTH / 2, HEIGHT * 0.835, 46 * SC, `700 ${Math.round(46 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(6.72, 7.05, t), { dir: 'up', italic: true, curve: aeSnap });
    }
  }

  // ── 8.44 – 12.19s: ASCII -> CEL + 15 OFFLINE OBJECTS ──
  else if (t < 12.19) {
    drawKineticWord('03 · ASCII RAIN → CEL', WIDTH / 2, HEIGHT * 0.15, 26 * SC, `700 ${Math.round(26 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(8.46, 8.70, t), { dir: 'up', curve: aeSnap });
    drawKineticWord('15 offline objects.', WIDTH / 2, HEIGHT * 0.22, 86 * SC, `700 ${Math.round(86 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(8.52, 8.84, t), { dir: 'up', italic: true, curve: aeSnap });
    drawKineticWord('No LLM. No API keys.', WIDTH / 2, HEIGHT * 0.285, 34 * SC, `600 ${Math.round(34 * SC)}px Manrope, sans-serif`, C_MUTED, invLerp(8.66, 8.95, t), { dir: 'up', curve: aeSnap });

    const objs = ['HEART', 'MOON', 'STAR', 'FIRE', 'CAR', 'ROSE', 'CROWN', 'CITY'];
    const oi = Math.floor(invLerp(8.8, 12.0, t) * objs.length) % objs.length;
    drawPill(WIDTH / 2, HEIGHT * 0.835, `MATCHED: ${objs[oi]}`, 1, { size: 28, scale: 1 + kickSmooth * 0.10 });
  }

  // ── 12.19 – 16.88s: 3D LAPTOP + 3D ASCII NOTE VISUALIZER ──
  else if (t < 16.88) {
    drawKineticWord('04 · 3D ASCII VISUALIZER', WIDTH / 2, HEIGHT * 0.115, 26 * SC, `700 ${Math.round(26 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(12.22, 12.48, t), { dir: 'left', curve: aeSnap });
    drawKineticWord('Sound scatters', WIDTH / 2, HEIGHT * 0.17, 72 * SC, `700 ${Math.round(72 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(12.28, 12.60, t), { dir: 'up', curve: aeSnap });
    drawKineticWord('every glyph.', WIDTH / 2, HEIGHT * 0.228, 80 * SC, `700 ${Math.round(80 * SC)}px "Bodoni Moda", serif`, C_RED_HEX, invLerp(12.36, 12.70, t), { dir: 'up', italic: true, curve: aeSnap });

    const shapeLabel = t < 13.75 ? 'TREBLE CLEF' : t < 15.31 ? 'EIGHTH NOTE' : 'BEAMED NOTES';
    drawPill(WIDTH / 2, HEIGHT * 0.87, `MORPH → ${shapeLabel}`, 1, { size: 25, scale: 1 + kickSmooth * 0.08 });
  }

  // ── 16.88 – 20.16s: 1-BEAT AE KINETIC STROBE CARDS!! ──
  else if (t < 20.16) {
    const cards = [
      { bg: C_DARK, fg1: C_MUTED, l1: 'WORKS WITH', fg2: C_RED_HEX, l2: 'SPOTIFY.' },
      { bg: C_WHITE, fg1: C_DARK, l1: 'AND', fg2: C_RED_HEX, l2: 'APPLE MUSIC.' },
      { bg: C_DARK, fg1: C_WHITE, l1: 'EN · తెలుగు · हिन्दी', fg2: C_RED_HEX, l2: 'ANY SCRIPT.', mono1: false, font1: `700 ${Math.round(68 * SC)}px "Ramabhadra", "Kalam", "Manrope", sans-serif` },
      { bg: C_RED_HEX, fg1: C_DARK, l1: 'WHEN PAUSED', fg2: C_WHITE, l2: '0% CPU.' },
      { bg: C_DARK, fg1: C_RED_SOFT, l1: 'AUDIO IS LOCAL', fg2: C_WHITE, l2: 'ZERO TRACKING.' },
      { bg: C_WHITE, fg1: C_DARK, l1: 'NATIVE REFRESH', fg2: C_RED_HEX, l2: '60 / 120 FPS.' },
      { bg: C_RED_HEX, fg1: C_WHITE, l1: 'OPEN SOURCE', fg2: C_DARK, l2: 'FREE FOREVER.' },
    ];
    const idx = Math.min(cards.length - 1, Math.floor((t - 16.88) / BEAT));
    const localT = ((t - 16.88) % BEAT) / BEAT;
    const c = cards[idx];
    hctx.fillStyle = c.bg; hctx.fillRect(0, 0, WIDTH, HEIGHT);

    drawKineticWord(c.l1, WIDTH / 2, HEIGHT * 0.43, 52 * SC, c.font1 || `700 ${Math.round(48 * SC)}px "JetBrains Mono", monospace`, c.fg1, localT * 2.4, { dir: idx % 2 === 0 ? 'down' : 'left', curve: aeSnap });
    drawKineticWord(c.l2, WIDTH / 2, HEIGHT * 0.54, 128 * SC, `800 ${Math.round(122 * SC)}px Manrope, sans-serif`, c.fg2, localT * 2.8, { dir: idx % 2 === 0 ? 'zoom' : 'right', curve: aePop, rgbSplit: (1 - clamp(localT * 3)) * 10 * SC });
  }

  // ── 20.16 – 23.91s: DUAL HARDWARE (Desktop + Laptop) NIGHT MODE ──
  else if (t < 23.91) {
    drawKineticWord('05 · OLED NIGHT MODE', WIDTH / 2, HEIGHT * 0.105, 26 * SC, `700 ${Math.round(26 * SC)}px "JetBrains Mono", monospace`, C_RED_SOFT, invLerp(20.18, 20.48, t), { dir: 'down', curve: aeSnap });
    drawKineticWord('Desktop & Laptop.', WIDTH / 2, HEIGHT * 0.16, 74 * SC, `700 ${Math.round(74 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(20.22, 20.56, t), { dir: 'up', curve: aeSnap });
    drawKineticWord('One calm glow.', WIDTH / 2, HEIGHT * 0.215, 70 * SC, `700 ${Math.round(70 * SC)}px "Bodoni Moda", serif`, C_RED_HEX, invLerp(20.30, 20.66, t), { dir: 'up', italic: true, curve: aeSnap });
    drawPill(WIDTH / 2, HEIGHT * 0.89, '1.8× NIGHT GLOW · MULTI-MONITOR', aePop(invLerp(20.5, 20.9, t)), { size: 22 });
  }

  // ── 23.91 – 26.25s: RAPID-FIRE RECAP STROBE (Half-beat cuts!) ──
  else if (t < 26.25) {
    const step = Math.floor((t - 23.91) / (BEAT * 0.625));
    const labels = ['EDGE GLOW', '23 EFFECTS', 'ASCII → CEL', '3D NOTES', 'NIGHT MODE', '100% FREE'];
    const word = labels[step % labels.length];
    const u = ((t - 23.91) % (BEAT * 0.625)) / (BEAT * 0.625);
    hctx.fillStyle = step % 2 === 0 ? 'rgba(255,31,53,0.16)' : 'rgba(5,3,3,0.42)';
    hctx.fillRect(0, 0, WIDTH, HEIGHT);
    drawKineticWord(word, WIDTH / 2, HEIGHT * 0.50, 128 * SC, `800 ${Math.round(126 * SC)}px Manrope, sans-serif`, step % 2 === 0 ? C_WHITE : C_RED_HEX, u * 3.0, { dir: 'zoom', curve: aePop, rgbSplit: (1 - clamp(u * 3)) * 14 * SC });
  }

  // ── 26.25 – 30.00s: GRAND 9:16 END CARD ──
  else {
    const fadeOut = 1 - smoothstep(29.4, 30.0, t);
    hctx.save();
    hctx.globalAlpha = fadeOut;
    drawKineticWord('Music you', WIDTH / 2, HEIGHT * 0.58, 122 * SC, `700 ${Math.round(122 * SC)}px "Bodoni Moda", serif`, C_WHITE, invLerp(26.35, 26.85, t), { dir: 'up', italic: true, curve: aeSnap, alphaMul: fadeOut });
    drawKineticWord('can see.', WIDTH / 2, HEIGHT * 0.66, 134 * SC, `700 ${Math.round(134 * SC)}px "Bodoni Moda", serif`, C_RED_HEX, invLerp(26.50, 27.00, t), { dir: 'up', italic: true, curve: aeSnap, alphaMul: fadeOut });

    const bw = 620 * SC * aeSnap(invLerp(26.62, 27.20, t));
    hctx.fillStyle = C_RED_HEX; hctx.shadowColor = C_RED_HEX; hctx.shadowBlur = 24 * SC;
    hctx.fillRect(WIDTH / 2 - bw / 2, HEIGHT * 0.715, bw, 4 * SC);
    hctx.shadowBlur = 0;

    drawKineticWord('FREE & OPEN SOURCE · MIT', WIDTH / 2, HEIGHT * 0.76, 30 * SC, `700 ${Math.round(30 * SC)}px "JetBrains Mono", monospace`, C_WHITE, invLerp(26.75, 27.18, t), { dir: 'up', curve: aeSnap, alphaMul: fadeOut });
    drawKineticWord('Windows 10/11 · iOS soon', WIDTH / 2, HEIGHT * 0.80, 30 * SC, `600 ${Math.round(30 * SC)}px Manrope, sans-serif`, C_MUTED, invLerp(26.82, 27.24, t), { dir: 'up', curve: aeSnap, alphaMul: fadeOut });

    const up = aePop(invLerp(26.95, 27.45, t));
    drawPill(WIDTH / 2, HEIGHT * 0.87, 'mdim.kpnstudios.com', up * fadeOut, { size: 32, scale: up, bg: 'rgba(255,31,53,0.22)', border: 'rgba(255,31,53,0.92)' });

    hctx.font = `600 ${Math.round(20 * SC)}px "JetBrains Mono", monospace`;
    hctx.fillStyle = 'rgba(243,237,230,0.48)';
    hctx.textAlign = 'center';
    hctx.globalAlpha = clamp(invLerp(27.1, 27.6, t)) * fadeOut;
    hctx.fillText('github.com/kailarysathwik-create/MDim · KPN Studios', WIDTH / 2, HEIGHT * 0.93);
    hctx.restore();
  }

  // Authentic AE Whip-Cut Speed Streaks on Major Transitions!
  const whipMoments = [2.34, 4.69, 6.56, 8.44, 12.19, 16.88, 20.16, 23.91, 26.25];
  for (const wm of whipMoments) {
    const dt = Math.abs(t - wm);
    if (dt < 0.14) drawWhipLines(1 - dt / 0.14, wm === 12.19 || wm === 6.56);
  }
}

// ─── Main Deterministic Frame Render ─────────────────────────────────────────
function setFrame(frameIdx) {
  const i = clamp(Math.floor(frameIdx), 0, TOTAL_FRAMES - 1);
  const f = beatData.frames[i];
  const t = i / FPS;
  const bass = f.b || 0;
  const high = f.h || 0;
  const kick = f.k || 0;
  const bands = f.f || [];

  let kickSmooth = kick;
  for (let d = 1; d <= 6; d++) {
    const prev = beatData.frames[Math.max(0, i - d)];
    if (prev && prev.k > 0.5) kickSmooth = Math.max(kickSmooth, Math.exp(-d * 0.48));
  }

  // Ambient dust
  const dArr = dustGeo.attributes.position.array;
  for (let k = 0; k < DUST_COUNT; k++) {
    const sp = dustSpeed[k];
    dArr[k * 3] = dustBase[k * 3] + Math.sin(t * 0.6 * sp + k) * 0.35;
    dArr[k * 3 + 1] = ((dustBase[k * 3 + 1] + t * 0.32 * sp) % 10.5) + 0.2;
    dArr[k * 3 + 2] = dustBase[k * 3 + 2];
  }
  dustGeo.attributes.position.needsUpdate = true;

  beatPointMain.intensity = 5.5 + bass * 10 + kickSmooth * 7;
  bgAura.material.opacity = 0.28 + bass * 0.28 + kickSmooth * 0.15;

  // Hide all actors before active shot setup
  barsGroup.visible = logoGroup.visible = shockRing.visible = haloRingGroup.visible = false;
  paidGroup.visible = slashBeam.visible = slashGlow.visible = shardGroup.visible = false;
  desktopRig.visible = laptopRig.visible = noteRig.visible = false;

  // ── 0.00 – 2.34s: EQ Bars Whip -> MDim Logo Ignition ──
  if (t < 2.34) {
    const u = aeWhip(invLerp(0, 2.34, t));
    camera.position.set(0, lerp(2.2, 2.4, u), lerp(10.8, 8.8, u) - kickSmooth * 0.28);
    camera.lookAt(0, 2.2, 0);
    if (t < 1.48) {
      barsGroup.visible = true;
      eqBars.forEach((b, idx) => {
        const band = bands[idx] ?? bass;
        const wave = 0.36 + 0.64 * Math.abs(Math.sin(t * 7.2 + idx * 0.72));
        const merge = aeWhip(invLerp(1.18, 1.47, t));
        const h = (0.35 + wave * 2.0 + band * 2.2) * (1 - merge * 0.88);
        b.mesh.position.x = lerp(b.baseX, 0, merge);
        b.mesh.position.y = lerp(-0.15, 2.25 - h * 0.5, merge);
        b.mesh.scale.set(lerp(1, 0.2, merge), Math.max(0.05, h), lerp(1, 0.2, merge));
      });
    }
    if (t >= 1.46) {
      logoGroup.visible = true;
      const pop = aePop(invLerp(1.46, 1.94, t));
      logoGroup.position.set(0, 2.35, 0);
      logoGroup.scale.setScalar(pop * 0.90 * (1 + kickSmooth * 0.08));
      logoGroup.rotation.y = Math.sin(t * 1.8) * 0.24;
      const sw = invLerp(1.52, 2.28, t);
      if (sw > 0) {
        shockRing.visible = true; shockRing.position.set(0, 2.35, 0);
        shockRing.scale.setScalar(0.7 + aeSnap(sw) * 5.8); shockRing.material.opacity = (1 - sw) * 0.86;
      }
    }
  }

  // ── 2.34 – 4.69s: Paid Card -> Slash -> Shatter ──
  else if (t < 4.69) {
    camera.position.set(0, 2.25, 9.6 - kickSmooth * 0.22);
    camera.lookAt(0, 2.25, 0);
    if (t < 3.82) {
      paidGroup.visible = true;
      const enter = aePop(invLerp(2.36, 2.86, t));
      paidGroup.position.set(0, 2.08 + Math.sin(t * 3.0) * 0.06, 0.2);
      paidGroup.rotation.y = lerp(-0.28, 0.14, aeSmooth(invLerp(2.36, 3.74, t)));
      paidGroup.rotation.z = lerp(0.14, -0.04, aeSnap(invLerp(2.36, 2.82, t)));
      paidGroup.scale.setScalar(enter * (t > 3.68 ? 1 - invLerp(3.68, 3.82, t) : 1));
    }
    const slU = invLerp(3.66, 3.98, t);
    if (slU > 0 && slU < 1) {
      slashBeam.visible = slashGlow.visible = true;
      slashBeam.position.set(0, 2.08, 0.5); slashGlow.position.set(0, 2.08, 0.48);
      const env = Math.sin(slU * Math.PI);
      slashBeam.material.opacity = env; slashGlow.material.opacity = env * 0.92;
      slashBeam.scale.set(aeSnap(slU * 1.4), 1, 1); slashGlow.scale.set(aeSnap(slU * 1.4), 1 + env * 0.6, 1);
    }
    const shT = t - 3.72;
    if (shT > 0 && shT < 1.2) {
      shardGroup.visible = true;
      shards.forEach((s) => {
        s.mesh.position.set(s.bx + s.vx * shT, Math.max(0.08, 2.08 + s.by + s.vy * shT - 4.8 * shT * shT * 0.45), 0.2 + s.vz * shT);
        s.mesh.rotation.set(s.rx * shT, s.ry * shT, 0);
        s.mesh.material.opacity = clamp(1 - shT / 1.0);
      });
    }
    if (t >= 3.80) {
      logoGroup.visible = true;
      logoGroup.position.set(0, 2.2, -7.2);
      logoGroup.scale.setScalar(0.78 + kickSmooth * 0.06);
      logoHalo.material.opacity = 0.18 + kickSmooth * 0.16;
    }
  }

  // ── 4.69 – 12.19s: Vertical Hero 3D Desktop Monitor (Flow -> 23 Effects -> ASCII→Cel) ──
  else if (t < 12.19) {
    desktopRig.visible = true;
    desktopRig.position.set(0, 0.55, 0);
    desktopRig.scale.setScalar(0.76);
    const orbit = t < 6.56
      ? lerp(-0.24, 0.14, aeWhip(invLerp(4.69, 6.56, t)))
      : t < 8.44
        ? lerp(0.14, -0.14, aeWhip(invLerp(6.56, 8.44, t)))
        : lerp(-0.14, 0.06, aeSnap(invLerp(8.44, 10.6, t)));
    const dist = (t < 6.56 ? 11.4 : t < 8.44 ? 10.8 : 11.2) - kickSmooth * 0.20;
    camera.position.set(Math.sin(orbit) * dist, 2.68, Math.cos(orbit) * dist);
    camera.lookAt(0, 2.55, 0);
    desktopRig.rotation.y = orbit * -0.18;
    const mode = t < 6.56 ? 'flow' : t < 8.44 ? 'effects' : 'ascii';
    monBackGlow.material.opacity = 0.62 + bass * 0.45 + kickSmooth * 0.24;
    drawDesktopScreen(t, bass, kickSmooth, mode);
  }

  // ── 12.19 – 16.88s: Vertical Stack — 3D ASCII Note ABOVE Sculpted Laptop! ──
  else if (t < 16.88) {
    laptopRig.visible = true; noteRig.visible = true;
    const u = aeSmooth(invLerp(12.19, 16.88, t));
    const orbit = lerp(0.28, -0.22, u);
    camera.position.set(Math.sin(orbit) * 10.9, 3.05, Math.cos(orbit) * 10.9 - kickSmooth * 0.18);
    camera.lookAt(0, 2.55, 0);

    // Laptop sits lower-center; 3D ASCII Note floats with generous clearance ABOVE its open screen!
    laptopRig.position.set(0, 0.08, 0.25);
    laptopRig.scale.setScalar(0.84);
    laptopRig.rotation.y = lerp(-0.16, 0.16, u);
    drawLaptopScreen(t, bass, 'settings');

    let idxA = 0, idxB = 0, morph = 0;
    if (t < 13.75) { idxA = 0; idxB = 0; morph = 0; }
    else if (t < 15.31) { idxA = 0; idxB = 1; morph = aeWhip(invLerp(13.55, 14.25, t)); }
    else { idxA = 1; idxB = 2; morph = aeWhip(invLerp(15.10, 15.80, t)); }

    noteRig.position.set(0, 3.38 + Math.sin(t * 2.4) * 0.06, 0.45);
    noteRig.rotation.y = Math.sin(t * 1.1) * 0.34;
    noteRig.scale.setScalar(0.88 + kickSmooth * 0.07);

    const scatter = clamp(kickSmooth * 0.55 + Math.max(0, bass - 0.18) * 0.85, 0, 0.80);
    const sA = allShapes[idxA], sB = allShapes[idxB];
    for (let p = 0; p < ASCII_COUNT; p++) {
      const sp = asciiSprites[p];
      const lm = aeSnap(clamp((morph - sp.phase * 0.22) / 0.78));
      const sw = Math.sin(lm * Math.PI) * 0.40;
      const bx = lerp(sA[p * 3], sB[p * 3], lm) + sp.dx * sw;
      const by = lerp(sA[p * 3 + 1], sB[p * 3 + 1], lm) + sp.dy * sw;
      const bz = lerp(sA[p * 3 + 2], sB[p * 3 + 2], lm) + sp.dz * sw;
      const kp = scatter * sp.dist * 0.22;
      sp.sp.position.set(bx + sp.dx * kp, by + sp.dy * kp, bz + sp.dz * kp);
      const sz = 0.13 + kickSmooth * 0.04 + high * 0.025;
      sp.sp.scale.set(sz, sz, sz);
    }
  }

  // ── 16.88 – 20.16s: Kinetic Strobe Background (no heavy 3D draw needed!) ──
  else if (t < 20.16) {
    // Keep WebGL frame dark obsidian
  }

  // ── 20.16 – 23.91s: VERTICAL DUAL HARDWARE (Desktop TOP + Laptop BOTTOM!) ──
  else if (t < 23.91) {
    desktopRig.visible = true; laptopRig.visible = true;
    const u = aeSmooth(invLerp(20.16, 23.91, t));
    camera.position.set(Math.sin((u - 0.5) * 0.28) * 1.1, lerp(3.4, 3.1, u), 13.2 - kickSmooth * 0.20);
    camera.lookAt(0, 2.68, 0);

    // Desktop elevated behind & upper center
    desktopRig.position.set(0, 2.15, -1.6);
    desktopRig.scale.setScalar(0.72);
    desktopRig.rotation.y = 0.08;
    drawDesktopScreen(t, bass, kickSmooth, 'night');

    // Laptop foreground lower center
    laptopRig.position.set(0, 0.06, 1.65);
    laptopRig.scale.setScalar(0.80);
    laptopRig.rotation.y = -0.10;
    drawLaptopScreen(t, bass, 'night');
  }

  // ── 23.91 – 26.25s: Recap Flash Background ──
  else if (t < 26.25) {
    const step = Math.floor((t - 23.91) / (BEAT * 0.625));
    if (step % 3 === 0) {
      desktopRig.visible = true; desktopRig.position.set(0, 0.3, 0); desktopRig.scale.setScalar(0.85);
      camera.position.set(0, 2.6, 9.2); camera.lookAt(0, 2.4, 0);
      drawDesktopScreen(t, bass, kickSmooth, 'ascii');
    } else if (step % 3 === 1) {
      laptopRig.visible = true; laptopRig.position.set(0, 0.2, 0); laptopRig.scale.setScalar(0.92);
      camera.position.set(0, 2.7, 9.0); camera.lookAt(0, 2.0, 0);
      drawLaptopScreen(t, bass, 'settings');
    } else {
      logoGroup.visible = true; logoGroup.position.set(0, 2.5, 0); logoGroup.scale.setScalar(0.96);
      camera.position.set(0, 2.5, 8.8); camera.lookAt(0, 2.5, 0);
    }
  }

  // ── 26.25 – 30.00s: Grand Vertical End Card ──
  else {
    logoGroup.visible = true; haloRingGroup.visible = true;
    const enter = aePop(invLerp(26.25, 26.85, t));
    camera.position.set(0, 2.5, lerp(10.0, 9.2, aeSmooth(invLerp(26.25, 30.0, t))));
    camera.lookAt(0, 1.95, 0);
    logoGroup.position.set(0, 3.65 + Math.sin(t * 2.2) * 0.06, 0);
    logoGroup.scale.setScalar(enter * 0.86 * (1 + kickSmooth * 0.05));
    logoGroup.rotation.y = Math.sin((t - 26.25) * 0.9) * 0.20;
    logoHalo.material.opacity = 0.65 + bass * 0.35;
    haloRingGroup.position.set(0, 3.65, 0);
    haloRingGroup.rotation.z = t * 0.45;
    haloRingGroup.rotation.y = t * 0.30;
    haloRingMat.opacity = clamp(invLerp(26.4, 27.0, t) * 0.56);
  }

  renderer.render(scene, camera);
  drawReelHUD(t, bass, kick, kickSmooth, i);
}

setFrame(0);
window.__totalFrames = TOTAL_FRAMES;
window.__fps = FPS;
window.__setFrame = setFrame;
window.__ready = true;
