/**
 * MDim 9:16 Story Poster (1080×1920)
 * Minimal floating 3D laptop mockup running MDim edge glow + synced lyrics.
 * Noir Red palette (#050303 / #ff1f35 / #f3ede6).
 */
import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';

const params = new URLSearchParams(location.search);
const WIDTH = Math.max(320, parseInt(params.get('w') || '1080', 10));
const HEIGHT = Math.max(480, parseInt(params.get('h') || '1920', 10));
const SC = WIDTH / 1080;

const C_BG = 0x050303;
const C_RED_HEX = '#ff1f35';
const C_RED_SOFT = '#ff6373';
const C_WHITE = '#f3ede6';

function hash1(n) {
  const s = Math.sin(n * 127.1 + 311.7) * 43758.5453123;
  return s - Math.floor(s);
}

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

function makeGlowTexture(inner = 'rgba(255, 36, 56, 0.92)', mid = 'rgba(255, 20, 40, 0.28)') {
  const c = document.createElement('canvas');
  c.width = 512;
  c.height = 512;
  const g = c.getContext('2d');
  const grad = g.createRadialGradient(256, 256, 8, 256, 256, 252);
  grad.addColorStop(0.0, inner);
  grad.addColorStop(0.30, mid);
  grad.addColorStop(0.68, 'rgba(170, 8, 24, 0.07)');
  grad.addColorStop(1.0, 'rgba(0, 0, 0, 0)');
  g.fillStyle = grad;
  g.fillRect(0, 0, 512, 512);
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

function drawKey(g, x, y, w, h, rowIndex) {
  g.fillStyle = rowIndex === 0 ? 'rgba(255, 31, 53, 0.30)' : 'rgba(255, 31, 53, 0.48)';
  roundRect(g, x - 0.5, y - 0.5, w + 1, h + 1, 5);
  g.fill();
  g.fillStyle = '#141214';
  roundRect(g, x + 1, y + 1, w - 2, h - 2, 4);
  g.fill();
  if (w > 34 && w < 100 && h > 30) {
    g.fillStyle = 'rgba(255, 210, 214, 0.52)';
    g.fillRect(x + w / 2 - 4, y + h / 2 - 1.5, 8, 2.5);
  }
}

function makeKeyboardDeckTexture() {
  const w = 1024;
  const h = 640;
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  const g = c.getContext('2d');

  const baseGrad = g.createLinearGradient(0, 0, w, h);
  baseGrad.addColorStop(0, '#363135');
  baseGrad.addColorStop(0.45, '#201c1f');
  baseGrad.addColorStop(1, '#2d262a');
  g.fillStyle = baseGrad;
  g.fillRect(0, 0, w, h);

  // Subtle brushed aluminum grain
  g.fillStyle = 'rgba(255,255,255,0.018)';
  for (let y = 0; y < h; y += 3) g.fillRect(0, y, w, 1);

  // Speaker grilles
  g.fillStyle = 'rgba(0,0,0,0.58)';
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
  const kx = 114, ky = 54, kw = w - 228, kh = 312;
  g.fillStyle = '#0c090a';
  roundRect(g, kx, ky, kw, kh, 12);
  g.fill();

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
      let cx = kx + 12;
      row.widths.forEach((uw) => {
        const kw1 = ((innerW - gap * (row.widths.length - 1)) * uw) / sum;
        drawKey(g, cx, curY, kw1, row.h, ri);
        cx += kw1 + gap;
      });
    } else {
      const kw1 = (innerW - gap * (row.n - 1)) / row.n;
      for (let i = 0; i < row.n; i++) drawKey(g, kx + 12 + i * (kw1 + gap), curY, kw1, row.h, ri);
    }
    curY += row.h + gap;
  });

  // Trackpad with crisp rim
  const tx = w / 2 - 175, ty = 398, tw = 350, th = 205;
  const tpGrad = g.createLinearGradient(tx, ty, tx + tw, ty + th);
  tpGrad.addColorStop(0, '#2a2629');
  tpGrad.addColorStop(1, '#1a1618');
  g.fillStyle = tpGrad;
  roundRect(g, tx, ty, tw, th, 16);
  g.fill();
  g.strokeStyle = 'rgba(255, 255, 255, 0.16)';
  g.lineWidth = 2;
  g.stroke();

  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 8;
  return tex;
}

function loadImage(src) {
  return new Promise((res, rej) => {
    const img = new Image();
    img.crossOrigin = 'anonymous';
    img.onload = () => res(img);
    img.onerror = rej;
    img.src = src;
  });
}

function makeLaptopScreenTexture(logoImg) {
  const w = 1600;
  const h = 1000;
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  const g = c.getContext('2d');

  // Deep obsidian screen base with subtle crimson center aura
  g.fillStyle = '#070405';
  g.fillRect(0, 0, w, h);
  const wg = g.createRadialGradient(w / 2, h / 2, 40, w / 2, h / 2, 900);
  wg.addColorStop(0, '#26060b');
  wg.addColorStop(0.55, '#0c0406');
  wg.addColorStop(1, '#040202');
  g.fillStyle = wg;
  g.fillRect(0, 0, w, h);

  // Lush Flow screen-edge lighting around all four borders
  const pad = 128;
  const topG = g.createLinearGradient(0, 0, 0, pad * 1.45);
  topG.addColorStop(0, 'rgba(255, 31, 53, 0.92)');
  topG.addColorStop(0.45, 'rgba(255, 31, 53, 0.24)');
  topG.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = topG;
  g.fillRect(0, 0, w, pad * 1.45);

  const botG = g.createLinearGradient(0, h, 0, h - pad * 1.55);
  botG.addColorStop(0, 'rgba(255, 58, 76, 0.94)');
  botG.addColorStop(0.45, 'rgba(255, 31, 53, 0.26)');
  botG.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = botG;
  g.fillRect(0, h - pad * 1.55, w, pad * 1.55);

  const leftG = g.createLinearGradient(0, 0, pad * 1.4, 0);
  leftG.addColorStop(0, 'rgba(255, 31, 53, 0.88)');
  leftG.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = leftG;
  g.fillRect(0, 0, pad * 1.4, h);

  const rightG = g.createLinearGradient(w, 0, w - pad * 1.4, 0);
  rightG.addColorStop(0, 'rgba(255, 31, 53, 0.88)');
  rightG.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = rightG;
  g.fillRect(w - pad * 1.4, 0, pad * 1.4, h);

  // Subtle flowing white-crimson hot spot near bottom-left & top-right corners
  const orb1 = g.createRadialGradient(w * 0.14, h * 0.86, 12, w * 0.14, h * 0.86, 460);
  orb1.addColorStop(0, 'rgba(255, 224, 226, 0.42)');
  orb1.addColorStop(0.32, 'rgba(255, 31, 53, 0.34)');
  orb1.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = orb1;
  g.fillRect(0, 0, w, h);

  const orb2 = g.createRadialGradient(w * 0.88, h * 0.16, 10, w * 0.88, h * 0.16, 380);
  orb2.addColorStop(0, 'rgba(255, 210, 216, 0.32)');
  orb2.addColorStop(0.38, 'rgba(255, 31, 53, 0.28)');
  orb2.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = orb2;
  g.fillRect(0, 0, w, h);

  // Crisp glowing inner border hairline
  g.strokeStyle = 'rgba(255, 110, 124, 0.55)';
  g.lineWidth = 4;
  g.strokeRect(2, 2, w - 4, h - 4);

  // Previous / active / next synced lyrics
  g.textAlign = 'center';
  g.textBaseline = 'middle';
  g.font = '500 44px Manrope, Segoe UI, sans-serif';
  g.fillStyle = 'rgba(243, 237, 230, 0.24)';
  g.fillText('hold the quiet room', w / 2, h * 0.34);

  // Word-by-word active line
  const words = ['every', 'beat', 'leaves', 'a', 'light'];
  g.font = 'italic 700 88px "Bodoni Moda", Georgia, serif';
  const spaceW = g.measureText(' ').width * 1.15;
  const wordWidths = words.map((wd) => g.measureText(wd).width);
  const totalW = wordWidths.reduce((a, b) => a + b, 0) + spaceW * (words.length - 1);
  let cx = w / 2 - totalW / 2;
  words.forEach((wd, i) => {
    const ww = wordWidths[i];
    g.textAlign = 'left';
    if (i <= 2) {
      g.shadowColor = '#ff1f35';
      g.shadowBlur = i === 2 ? 38 : 18;
      g.fillStyle = i === 2 ? '#ff293f' : '#f3ede6';
    } else {
      g.shadowBlur = 0;
      g.fillStyle = 'rgba(243, 237, 230, 0.34)';
    }
    g.fillText(wd, cx, h * 0.50);
    cx += ww + spaceW;
  });
  g.shadowBlur = 0;

  g.textAlign = 'center';
  g.font = '500 40px Manrope, Segoe UI, sans-serif';
  g.fillStyle = 'rgba(243, 237, 230, 0.16)';
  g.fillText('across the dark edge', w / 2, h * 0.66);

  // Compact bottom now-playing pill
  const bw = 490;
  const bh = 74;
  const bx = w / 2 - bw / 2;
  const by = h - 134;
  g.fillStyle = 'rgba(12, 6, 8, 0.78)';
  roundRect(g, bx, by, bw, bh, bh / 2);
  g.fill();
  g.strokeStyle = 'rgba(255, 255, 255, 0.14)';
  g.lineWidth = 2;
  g.stroke();
  g.save();
  roundRect(g, bx + 16, by + 13, 48, 48, 11);
  g.clip();
  g.drawImage(logoImg, bx + 16, by + 13, 48, 48);
  g.restore();
  g.textAlign = 'left';
  g.font = '700 22px Manrope, Segoe UI, sans-serif';
  g.fillStyle = '#f3ede6';
  g.fillText('MDim · Live Edge Glow', bx + 80, by + 29);
  g.font = '500 17px Manrope, Segoe UI, sans-serif';
  g.fillStyle = 'rgba(243, 237, 230, 0.60)';
  g.fillText('Spotify · Apple Music', bx + 80, by + 52);

  // Subtle diagonal glass screen reflection sweep
  const sheen = g.createLinearGradient(0, 0, w * 0.65, h);
  sheen.addColorStop(0.0, 'rgba(255, 255, 255, 0.06)');
  sheen.addColorStop(0.32, 'rgba(255, 255, 255, 0.015)');
  sheen.addColorStop(0.34, 'rgba(255, 255, 255, 0.0)');
  sheen.addColorStop(1.0, 'rgba(0, 0, 0, 0.0)');
  g.fillStyle = sheen;
  g.fillRect(0, 0, w, h);

  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 8;
  return tex;
}

const [logoImg] = await Promise.all([
  loadImage('/assets/MDim-logo.png'),
  document.fonts.ready.catch(() => null),
]);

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
renderer.toneMappingExposure = 1.28;

const scene = new THREE.Scene();
scene.background = new THREE.Color(C_BG);

const camera = new THREE.PerspectiveCamera(40, WIDTH / HEIGHT, 0.1, 80);
camera.position.set(0.55, 1.85, 13.8);
camera.lookAt(0, -0.05, 0);

// Studio Rim Lighting (pure dark-room float — NO floor!)
scene.add(new THREE.HemisphereLight(0xf6efe8, 0x2a050b, 1.05));

const keyLight = new THREE.DirectionalLight(0xfff4ea, 2.35);
keyLight.position.set(6, 9, 9);
scene.add(keyLight);

const rimRedLeft = new THREE.DirectionalLight(0xff1f35, 3.6);
rimRedLeft.position.set(-8, 4.5, -4);
scene.add(rimRedLeft);

const rimCoolRight = new THREE.DirectionalLight(0xeef2f8, 1.85);
rimCoolRight.position.set(8.5, 5.0, -3.5);
scene.add(rimCoolRight);

const underGlow = new THREE.PointLight(0xff1f35, 11.0, 18, 1.4);
underGlow.position.set(0, -1.8, 0.6);
scene.add(underGlow);

const backGlowTex = makeGlowTexture('rgba(255, 36, 56, 0.96)', 'rgba(255, 18, 38, 0.30)');
const warmDustTex = makeGlowTexture('rgba(255, 224, 220, 0.95)', 'rgba(255, 31, 53, 0.38)');

// Large ambient crimson halo floating behind the laptop
const backdropAura = new THREE.Mesh(
  new THREE.PlaneGeometry(14.5, 14.5),
  new THREE.MeshBasicMaterial({
    map: backGlowTex,
    transparent: true,
    opacity: 0.56,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
backdropAura.position.set(0, 0.15, -3.6);
scene.add(backdropAura);

// Subtle zero-gravity crimson/ivory ember dust particles around laptop
const DUST_N = 140;
const dustGeo = new THREE.BufferGeometry();
const dustPos = new Float32Array(DUST_N * 3);
for (let i = 0; i < DUST_N; i++) {
  dustPos[i * 3] = (hash1(i * 3.1) - 0.5) * 9.5;
  dustPos[i * 3 + 1] = (hash1(i * 7.7) - 0.5) * 14.0;
  dustPos[i * 3 + 2] = -3.8 + hash1(i * 11.3) * 6.5;
}
dustGeo.setAttribute('position', new THREE.BufferAttribute(dustPos, 3));
scene.add(
  new THREE.Points(
    dustGeo,
    new THREE.PointsMaterial({
      map: warmDustTex,
      size: 0.12,
      transparent: true,
      opacity: 0.58,
      blending: THREE.AdditiveBlending,
      depthWrite: false,
      color: 0xffc8cd,
    })
  )
);

// ─── Sculpted Floating 3D Laptop Mockup ──────────────────────────────────────
const metalDarkMat = new THREE.MeshStandardMaterial({
  color: 0x3b363a,
  metalness: 0.88,
  roughness: 0.24,
});
const metalSilverMat = new THREE.MeshStandardMaterial({
  color: 0x6b646a,
  metalness: 0.92,
  roughness: 0.18,
});
const bezelMat = new THREE.MeshStandardMaterial({
  color: 0x0e0c0e,
  metalness: 0.72,
  roughness: 0.14,
});

const laptop = new THREE.Group();
scene.add(laptop);

const lapW = 4.25;
const lapD = 2.74;
const lidH = 2.66;

// Base chassis deck
const lapBase = new THREE.Mesh(
  new RoundedBoxGeometry(lapW, 0.135, lapD, 5, 0.05),
  metalDarkMat
);
lapBase.position.set(0, 0, 0);
laptop.add(lapBase);

// Metallic chamfer top rim lip
const lapFrontTrim = new THREE.Mesh(
  new RoundedBoxGeometry(lapW - 0.04, 0.026, 0.045, 2, 0.01),
  metalSilverMat
);
lapFrontTrim.position.set(0, 0.032, lapD / 2 - 0.012);
laptop.add(lapFrontTrim);

// Backlit chiclet keyboard deck
const lapDeckTop = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW - 0.12, lapD - 0.12),
  new THREE.MeshStandardMaterial({
    map: makeKeyboardDeckTexture(),
    roughness: 0.38,
    metalness: 0.58,
    emissive: new THREE.Color(0x3a070e),
    emissiveIntensity: 0.72,
  })
);
lapDeckTop.rotation.x = -Math.PI / 2;
lapDeckTop.position.set(0, 0.070, 0);
laptop.add(lapDeckTop);

// Hinge barrel
const hingePivot = new THREE.Group();
hingePivot.position.set(0, 0.072, -lapD / 2 + 0.09);
laptop.add(hingePivot);

const hingeBar = new THREE.Mesh(
  new THREE.CylinderGeometry(0.056, 0.056, lapW * 0.64, 24),
  bezelMat
);
hingeBar.rotation.z = Math.PI / 2;
hingePivot.add(hingeBar);

// Lid tilted open at flattering hero angle
const lidPivot = new THREE.Group();
lidPivot.rotation.x = -0.26;
hingePivot.add(lidPivot);

const lidShell = new THREE.Mesh(
  new RoundedBoxGeometry(lapW, lidH, 0.08, 5, 0.045),
  metalSilverMat
);
lidShell.position.set(0, lidH / 2 + 0.02, -0.022);
lidPivot.add(lidShell);

const lidBezel = new THREE.Mesh(
  new RoundedBoxGeometry(lapW - 0.06, lidH - 0.06, 0.024, 3, 0.032),
  bezelMat
);
lidBezel.position.set(0, lidH / 2 + 0.02, 0.017);
lidPivot.add(lidBezel);

const screenTex = makeLaptopScreenTexture(logoImg);
const screenPlane = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW - 0.22, lidH - 0.26),
  new THREE.MeshBasicMaterial({ map: screenTex })
);
screenPlane.position.set(0, lidH / 2 + 0.035, 0.033);
lidPivot.add(screenPlane);

// Soft red aura glow immediately behind the floating laptop screen
const lapGlowPlane = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW + 3.4, lidH + 2.6),
  new THREE.MeshBasicMaterial({
    map: backGlowTex,
    transparent: true,
    opacity: 0.72,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
lapGlowPlane.position.set(0, lidH / 2 + 0.08, -0.35);
lidPivot.add(lapGlowPlane);

// Subtle floating red edge strip under the laptop deck
const underStrip = new THREE.Mesh(
  new THREE.PlaneGeometry(lapW * 1.15, 2.2),
  new THREE.MeshBasicMaterial({
    map: backGlowTex,
    transparent: true,
    opacity: 0.42,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
  })
);
underStrip.rotation.x = -Math.PI / 2;
underStrip.position.set(0, -0.68, 0.25);
laptop.add(underStrip);

// Hero floating zero-gravity tilt with generous side & vertical breathing room
laptop.position.set(0.05, -0.85, 0.0);
laptop.rotation.set(0.22, -0.26, -0.065);
laptop.scale.setScalar(0.84);

renderer.render(scene, camera);

// ─── Minimal Editorial Story Poster Typography Layer ─────────────────────────
hctx.clearRect(0, 0, WIDTH, HEIGHT);

// Soft top/bottom vignette for gallery-grade depth
const vig = hctx.createRadialGradient(WIDTH / 2, HEIGHT * 0.50, WIDTH * 0.22, WIDTH / 2, HEIGHT * 0.50, HEIGHT * 0.62);
vig.addColorStop(0, 'rgba(0,0,0,0)');
vig.addColorStop(1, 'rgba(3,1,2,0.68)');
hctx.fillStyle = vig;
hctx.fillRect(0, 0, WIDTH, HEIGHT);

// Subtle top brand mark + eyebrow
const logoSz = 62 * SC;
hctx.save();
roundRect(hctx, WIDTH / 2 - logoSz / 2, 136 * SC, logoSz, logoSz, 14 * SC);
hctx.clip();
hctx.drawImage(logoImg, WIDTH / 2 - logoSz / 2, 136 * SC, logoSz, logoSz);
hctx.restore();

hctx.textAlign = 'center';
hctx.textBaseline = 'middle';

hctx.font = `700 ${Math.round(23 * SC)}px "JetBrains Mono", Consolas, monospace`;
hctx.fillStyle = C_RED_SOFT;
hctx.fillText('MUSICAL DIMENSION', WIDTH / 2, 238 * SC);

hctx.font = `700 ${Math.round(134 * SC)}px "Bodoni Moda", Georgia, serif`;
hctx.fillStyle = C_WHITE;
hctx.fillText('MDim', WIDTH / 2, 340 * SC);

hctx.font = `italic 600 ${Math.round(54 * SC)}px "Bodoni Moda", Georgia, serif`;
hctx.fillStyle = C_RED_HEX;
hctx.shadowColor = 'rgba(255, 31, 53, 0.45)';
hctx.shadowBlur = 24 * SC;
hctx.fillText('Music you can see.', WIDTH / 2, 428 * SC);
hctx.shadowBlur = 0;

// Thin crimson hairline divider below tagline
hctx.fillStyle = C_RED_HEX;
hctx.fillRect(WIDTH / 2 - 54 * SC, 486 * SC, 108 * SC, 3 * SC);

// Bottom minimal CTA block (Story safe-zone friendly!)
hctx.font = `600 ${Math.round(30 * SC)}px Manrope, Segoe UI, sans-serif`;
hctx.fillStyle = 'rgba(243, 237, 230, 0.88)';
hctx.fillText('Free & Open Source · Windows 10/11', WIDTH / 2, 1510 * SC);

hctx.font = `500 ${Math.round(24 * SC)}px Manrope, Segoe UI, sans-serif`;
hctx.fillStyle = 'rgba(243, 237, 230, 0.56)';
hctx.fillText('Spotify  ·  Apple Music  ·  0% CPU Paused', WIDTH / 2, 1564 * SC);

// Crisp pill URL CTA
const pillText = 'mdim.kpnstudios.com';
hctx.font = `700 ${Math.round(31 * SC)}px "JetBrains Mono", Consolas, monospace`;
const pw = hctx.measureText(pillText).width + 88 * SC;
const ph = 78 * SC;
const py = 1662 * SC;
hctx.fillStyle = 'rgba(255, 31, 53, 0.16)';
roundRect(hctx, WIDTH / 2 - pw / 2, py - ph / 2, pw, ph, ph / 2);
hctx.fill();
hctx.strokeStyle = 'rgba(255, 31, 53, 0.88)';
hctx.lineWidth = 2.6 * SC;
hctx.stroke();
hctx.fillStyle = C_WHITE;
hctx.fillText(pillText, WIDTH / 2, py + 2 * SC);

// Minimal bottom studio tag
hctx.font = `600 ${Math.round(19 * SC)}px "JetBrains Mono", Consolas, monospace`;
hctx.fillStyle = 'rgba(243, 237, 230, 0.36)';
hctx.fillText('KPN STUDIOS  ·  MIT LICENSE', WIDTH / 2, 1762 * SC);

// Ready for single-shot capture via render.mjs
window.__totalFrames = 1;
window.__fps = 30;
window.__setFrame = () => {};
window.__ready = true;
