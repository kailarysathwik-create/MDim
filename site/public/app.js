const REPO_URL = "https://github.com/kailarysathwik-create/MDim";
const API_REPO = "https://api.github.com/repos/kailarysathwik-create/MDim";

const OBJECTS = [
  ["heart", "Heart", "heart · love · prema · pyaar", `<path d="M50 82 C20 62 12 42 24 27 C34 15 47 22 50 32 C53 22 66 15 76 27 C88 42 80 62 50 82 Z"/>`],
  ["broken-heart", "Broken Heart", "broken heart · toota dil · విరహం", `<path d="M46 31 C42 20 30 16 21 28 C10 42 20 61 46 80 L43 58 L51 47 Z"/><path d="M54 31 C58 20 70 16 79 28 C90 42 80 61 54 80 L57 58 L49 47 Z"/>`],
  ["rain", "Rain", "rain · vaana · baarish · వాన", `<path d="M24 52 C14 52 14 34 28 34 C32 18 58 16 64 32 C78 30 82 52 68 52 Z"/><path d="M32 62 L27 78 M50 62 L45 78 M68 62 L63 78" stroke-linecap="round"/>`],
  ["sun", "Sun", "sun · sunrise · sooryudu · सूरज", `<circle cx="50" cy="50" r="20"/><path d="M50 12 V22 M50 78 V88 M12 50 H22 M78 50 H88 M23 23 L30 30 M70 70 L77 77 M77 23 L70 30 M30 70 L23 77" stroke-linecap="round"/>`],
  ["moon", "Moon", "moon · chandamama · chaand", `<path d="M62 20 A30 30 0 1 0 78 68 A22 22 0 1 1 62 20 Z"/>`],
  ["star", "Star", "star · chukka · sitara · तारा", `<polygon points="50,14 60,38 86,40 66,57 72,83 50,69 28,83 34,57 14,40 40,38"/>`],
  ["fire", "Fire", "fire · flame · agni · आग", `<path d="M50 14 C62 34 78 44 72 68 C67 82 33 82 28 68 C22 50 38 40 36 28 C44 34 46 24 50 14 Z"/>`],
  ["car", "Car", "car · drive · ride · కారు", `<path d="M14 64 V50 H28 L38 32 H64 L74 50 H86 V64 Z"/><circle cx="30" cy="66" r="9"/><circle cx="70" cy="66" r="9"/>`],
  ["road", "Road", "road · highway · street · daari", `<polygon points="40,18 60,18 86,84 14,84"/><path d="M50 28 V38 M50 48 V60 M50 70 V80" stroke-linecap="round"/>`],
  ["city", "City", "city · skyline · nagaram · शहर", `<path d="M16 84 V44 H32 V18 H56 V40 H66 V26 H84 V84 Z"/>`],
  ["clock", "Clock", "clock · midnight · samayam · घड़ी", `<circle cx="50" cy="50" r="30"/><path d="M50 50 V30 M50 50 L64 58" stroke-linecap="round"/>`],
  ["phone", "Phone", "phone · call · ring · ఫోన్", `<rect x="30" y="14" width="40" height="72" rx="10"/><rect x="37" y="24" width="26" height="44" rx="2"/>`],
  ["rose", "Rose", "rose · gulabi · flower · गुलाब", `<path d="M50 52 V86"/><ellipse cx="38" cy="70" rx="10" ry="5"/><ellipse cx="62" cy="64" rx="10" ry="5"/><circle cx="50" cy="34" r="20"/>`],
  ["butterfly", "Butterfly", "butterfly · seethakoka · titli", `<path d="M47 48 C20 18 8 36 22 52 C14 70 30 82 47 58 Z"/><path d="M53 48 C80 18 92 36 78 52 C86 70 70 82 53 58 Z"/><ellipse cx="50" cy="52" rx="4" ry="18"/>`],
  ["crown", "Crown", "crown · king · queen · taaj", `<polygon points="16,72 14,32 34,52 50,20 66,52 86,32 84,72"/>`],
  ["flaming-heart", "Flaming Heart ★", "phrase: \"heart on fire\"", `<path d="M22 54 C14 36 28 24 38 38 C42 20 50 12 56 26 C66 16 80 28 76 52 C74 70 58 82 50 84 C40 82 24 70 22 54 Z"/><path d="M50 72 C36 62 32 50 38 42 C43 36 48 40 50 45 C52 40 57 36 62 42 C68 50 64 62 50 72 Z"/>`]
];

const CHAPTERS = [
  {
    num: "01", title: "Silence",
    caption: "A quiet desktop waiting for a song.",
    heading: "It begins in silence.",
    body: "When music is paused, MDim draws nothing and sleeps at 0.00%–0.16% CPU. Press play in Spotify or Apple Music and your screen comes alive."
  },
  {
    num: "02", title: "Edge Glow",
    caption: "Album art colors flow around your monitor bezel.",
    heading: "Your cover art paints the room.",
    body: "MDim pulls a live 3-color palette from the playing track and pulses around every edge with in-memory WASAPI loopback bass & beat analysis — zero audio recorded."
  },
  {
    num: "03", title: "ASCII Rain → Cel",
    caption: "Dim characters rush in and snap into 3 flat tones.",
    heading: "Sharp words that never wash out.",
    body: "ASCII rain rushes inward and snaps with squash-and-stretch into a solid DirectWrite-shaped word — highlight, base, shade, thick dark outline, light outer rim, and chunky offset shadow. Works cleanly in English, Telugu, and Hindi."
  },
  {
    num: "04", title: "15 Lyric Objects",
    caption: "Offline phrase matching lands one object beside its word.",
    heading: "Stories appear beside every line.",
    body: "No LLM, no API key, no paid service. Editable objects.json matches phrases before single words (\"broken heart\" beats \"heart\"), skips negations (\"no rain\"), and ignores idioms (\"fall in love\")."
  },
  {
    num: "05", title: "Fisheye & Night",
    caption: "Custom HLSL shader + black OLED-safe Night Mode.",
    heading: "Curved lens energy. Calm nights.",
    body: "Toggle the GPU HLSL fisheye shader (Alt+D+E) to warp lyrics & objects while keeping edge glow razor-sharp. Hit Alt+D+M for full-screen Night Mode with keep-awake, dim drifting clock, and Hold-Esc-2s exit to lock Windows."
  }
];

function lerpHex(hex, target, t) {
  const p = h => [parseInt(h.slice(1,3),16), parseInt(h.slice(3,5),16), parseInt(h.slice(5,7),16)];
  const a = p(hex), b = p(target);
  return `rgb(${Math.round(a[0]+(b[0]-a[0])*t)},${Math.round(a[1]+(b[1]-a[1])*t)},${Math.round(a[2]+(b[2]-a[2])*t)})`;
}

function makeObjectSvg(geom, idSuffix, c0, c1) {
  const hi = lerpHex(c0, "#ffffff", 0.72);
  const sh = lerpHex(c0, c1, 0.55);
  return `<svg viewBox="0 0 100 100">
    <defs>
      <linearGradient id="cg_${idSuffix}" x1="0" y1="0" x2="0" y2="1">
        <stop offset="0%" stop-color="${hi}"/><stop offset="30%" stop-color="${hi}"/>
        <stop offset="30%" stop-color="${c0}"/><stop offset="68%" stop-color="${c0}"/>
        <stop offset="68%" stop-color="${sh}"/><stop offset="100%" stop-color="${sh}"/>
      </linearGradient>
    </defs>
    <g transform="translate(4.5,4.5)" fill="#0c0912" stroke="#0c0912" stroke-width="5">${geom}</g>
    <g fill="none" stroke="#f6f0ff" stroke-width="11" stroke-linejoin="round" stroke-linecap="round">${geom}</g>
    <g fill="none" stroke="#0c0912" stroke-width="6.8" stroke-linejoin="round" stroke-linecap="round">${geom}</g>
    <g fill="url(#cg_${idSuffix})" stroke="#0c0912" stroke-width="1.2" stroke-linejoin="round" stroke-linecap="round">${geom}</g>
  </svg>`;
}

let activePal = ["#ff2e5b", "#8f3dff", "#ff8c42"];

function renderGallery() {
  const [c0, c1, c2] = activePal;
  document.documentElement.style.setProperty("--c0", c0);
  document.documentElement.style.setProperty("--c1", c1);
  document.documentElement.style.setProperty("--c2", c2);

  const grid = document.getElementById("objects-grid");
  grid.innerHTML = OBJECTS.map(([id, title, kw, geom], i) => `
    <div class="obj-card">
      ${makeObjectSvg(geom, `gal_${i}`, c0, c1)}
      <div class="name">${title}</div>
      <div class="kw">${kw}</div>
    </div>
  `).join("");

  document.getElementById("obj-slot-left").innerHTML = makeObjectSvg(OBJECTS[15][3], "stage_l", c0, c1);
  document.getElementById("obj-slot-right").innerHTML = makeObjectSvg(OBJECTS[13][3], "stage_r", c0, c1);
}

// Build waveform bars & scatter ASCII characters
const waveLayer = document.getElementById("wave-layer");
const waveBars = [];
for (let i = 0; i < 28; i++) {
  const b = document.createElement("div");
  b.className = "wave-bar";
  waveLayer.appendChild(b);
  waveBars.push(b);
}

const scatter = document.getElementById("ascii-scatter");
const rainChars = "01#@$%*+=:-<>[]/\\";
const asciiNodes = [];
for (let i = 0; i < 32; i++) {
  const el = document.createElement("span");
  el.className = "ascii-ch";
  el.textContent = rainChars[i % rainChars.length];
  const ang = (i / 32) * Math.PI * 2;
  const dist = 120 + (i % 5) * 44;
  asciiNodes.push({ el, sx: Math.cos(ang) * dist * 1.45, sy: Math.sin(ang) * dist * 0.85, tx: (i - 16) * 14, ty: ((i % 3) - 1) * 18 });
  scatter.appendChild(el);
}

// Palette switcher
document.querySelectorAll(".swatch").forEach(btn => {
  btn.addEventListener("click", () => {
    document.querySelectorAll(".swatch").forEach(s => s.classList.remove("active"));
    btn.classList.add("active");
    activePal = btn.dataset.pal.split(",");
    renderGallery();
  });
});

// Scroll scrubbing loop (smooth damped progress 0..1)
const track = document.getElementById("story");
const stageGlow = document.getElementById("stage-glow");
const stageDim = document.getElementById("stage-dim");
const stageNight = document.getElementById("stage-night");
const stageLens = document.getElementById("stage-lens");
const celLayer = document.getElementById("cel-layer");
const celWordWrap = document.getElementById("cel-word-wrap");
const objStage = document.getElementById("obj-stage-layer");
const objLeft = document.getElementById("obj-slot-left");
const objRight = document.getElementById("obj-slot-right");
const nightLayer = document.getElementById("night-layer");
const escFill = document.getElementById("esc-fill");
const hudNum = document.getElementById("hud-num");
const hudTitle = document.getElementById("hud-title");
const hudCaption = document.getElementById("hud-caption");
const hudProgress = document.getElementById("hud-progress");
const copyHeading = document.getElementById("copy-heading");
const copyBody = document.getElementById("copy-body");
const dots = [...document.querySelectorAll(".chapter-dots a")];

let targetP = 0;
let currentP = 0;
let lastChapter = -1;

const clamp01 = v => Math.max(0, Math.min(1, v));
const band = (p, a, b) => clamp01((p - a) / (b - a));

function computeTargetProgress() {
  const rect = track.getBoundingClientRect();
  const maxScroll = Math.max(1, track.offsetHeight - window.innerHeight);
  targetP = clamp01(-rect.top / maxScroll);
}

function tick() {
  currentP += (targetP - currentP) * 0.12;
  const p = currentP;

  hudProgress.style.width = `${(p * 100).toFixed(1)}%`;

  // Chapter selection
  let ch = 0;
  if (p >= 0.80) ch = 4;
  else if (p >= 0.60) ch = 3;
  else if (p >= 0.40) ch = 2;
  else if (p >= 0.18) ch = 1;

  if (ch !== lastChapter) {
    lastChapter = ch;
    const c = CHAPTERS[ch];
    hudNum.textContent = c.num;
    hudTitle.textContent = c.title;
    hudCaption.textContent = c.caption;
    copyHeading.textContent = c.heading;
    copyBody.textContent = c.body;
    dots.forEach((d, idx) => d.classList.toggle("active", idx === ch));
  }

  // Scene 02: Edge Glow & Reactive Waveform
  const glowAmt = band(p, 0.10, 0.28) * (1 - band(p, 0.84, 0.98) * 0.45);
  stageGlow.style.opacity = glowAmt.toFixed(3);
  const waveVis = band(p, 0.14, 0.26) * (1 - band(p, 0.56, 0.68));
  waveLayer.style.opacity = waveVis.toFixed(3);
  if (waveVis > 0.01) {
    waveBars.forEach((b, i) => {
      const h = 14 + Math.abs(Math.sin(p * 26 + i * 0.55)) * 56;
      b.style.height = `${h.toFixed(1)}px`;
    });
  }

  // Scene 03: Focus Dim + ASCII Rain rushing into Cel Word
  const celVis = band(p, 0.34, 0.44) * (1 - band(p, 0.80, 0.88));
  stageDim.style.opacity = (celVis * 0.85).toFixed(3);
  celLayer.style.opacity = celVis.toFixed(3);

  const assemble = band(p, 0.36, 0.52);
  const squash = assemble > 0 && assemble < 1
    ? 1 + 0.18 * Math.sin(assemble * Math.PI)
    : 1;
  celWordWrap.style.opacity = band(p, 0.42, 0.52).toFixed(3);
  celWordWrap.style.transform = `scale(${(0.84 + assemble * 0.16) * squash}, ${(1.12 - assemble * 0.12) / Math.sqrt(squash)})`;

  asciiNodes.forEach((n, i) => {
    const t = clamp01(assemble * 1.15 - (i % 6) * 0.05);
    const ease = 1 - Math.pow(1 - t, 3);
    const x = n.sx + (n.tx - n.sx) * ease;
    const y = n.sy + (n.ty - n.sy) * ease;
    n.el.style.transform = `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px)`;
    n.el.style.opacity = ((1 - ease * 0.82) * celVis).toFixed(3);
  });

  // Scene 04: 15 Cel Objects emerging beside the word
  const objVis = band(p, 0.56, 0.66) * (1 - band(p, 0.80, 0.88));
  objStage.style.opacity = objVis.toFixed(3);
  const pop = 0.35 + band(p, 0.56, 0.68) * 0.65;
  objLeft.style.transform = `translateX(${((1 - objVis) * -40).toFixed(1)}px) scale(${pop.toFixed(3)})`;
  objRight.style.transform = `translateX(${((1 - objVis) * 40).toFixed(1)}px) scale(${pop.toFixed(3)})`;

  // Scene 05: Fisheye rings -> Night Mode + Esc progress
  const fishVis = band(p, 0.72, 0.80) * (1 - band(p, 0.86, 0.94));
  stageLens.style.opacity = fishVis.toFixed(3);
  const nightVis = band(p, 0.80, 0.90);
  stageNight.style.opacity = nightVis.toFixed(3);
  nightLayer.style.opacity = nightVis.toFixed(3);
  escFill.style.width = `${(band(p, 0.88, 1.0) * 100).toFixed(1)}%`;

  requestAnimationFrame(tick);
}

// Live GitHub star count + OAuth status toast
async function loadStars() {
  let stars = 0, forks = 0, oauthConfigured = false;
  try {
    const r = await fetch("/api/stars");
    if (r.ok) {
      const d = await r.json();
      stars = d.stars; forks = d.forks; oauthConfigured = d.oauthConfigured;
    } else {
      throw new Error("fallback");
    }
  } catch {
    try {
      const r2 = await fetch(API_REPO, { headers: { Accept: "application/vnd.github+json" } });
      if (r2.ok) {
        const d2 = await r2.json();
        stars = d2.stargazers_count || 0;
        forks = d2.forks_count || 0;
      }
    } catch {}
  }
  document.getElementById("nav-star-count").textContent = stars;
  document.getElementById("card-star-count").textContent = stars;
  document.getElementById("card-fork-count").textContent = forks;

  if (!oauthConfigured) {
    const oauthBtn = document.getElementById("oauth-star-btn");
    oauthBtn.href = REPO_URL;
    oauthBtn.target = "_blank";
    oauthBtn.rel = "noopener";
    oauthBtn.textContent = "Star on GitHub ★";
  }
}

function showToast(msg) {
  const t = document.getElementById("star-toast");
  t.textContent = msg;
  t.classList.add("show");
  setTimeout(() => t.classList.remove("show"), 4500);
}

const params = new URLSearchParams(window.location.search);
if (params.get("starred") === "1") {
  showToast("★ Starred kailarysathwik-create/MDim on GitHub — thank you!");
  window.history.replaceState({}, "", window.location.pathname);
} else if (params.get("starred") === "denied") {
  showToast("GitHub sign-in cancelled — you can also star directly on the repo.");
  window.history.replaceState({}, "", window.location.pathname);
}

window.addEventListener("scroll", computeTargetProgress, { passive: true });
window.addEventListener("resize", computeTargetProgress, { passive: true });
renderGallery();
computeTargetProgress();
requestAnimationFrame(tick);
loadStars();
