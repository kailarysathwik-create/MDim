import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";
import { getTheme } from "../core/theme";

gsap.registerPlugin(ScrollTrigger);

export interface AsciiCelController {
  update: (dt: number, audio: AudioSample) => void;
}

const GLYPHS = "01#@$%*+=:-.:;<>";
const WORDS = ["DIMENSION", "PULSE", "STATIC"];

interface RainCol {
  xRatio: number;
  y: number;
  speed: number;
  charOffset: number;
  length: number;
}

interface Shard {
  ox: number; // normalized -1..1 offset from center
  oy: number;
  tx: number;
  ty: number;
  ch: string;
  phase: number;
}

function getCssVar(name: string, fallback: string): string {
  const v = getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  return v || fallback;
}

/**
 * Dimension 03 — ASCII Rain locking into a 3-tone Cel-Shaded Word.
 * Dim unshaded monospace rain streams down; on scroll beats characters rush inward
 * and snap with squash-and-stretch into a chunky 3-tone cel word (highlight / base / shade,
 * thick #0B0812 ink outline, thin #F6F0FF rim, solid offset shadow — zero blur/gradients).
 */
export function mountAsciiCel(): AsciiCelController {
  const track = document.getElementById("ascii-track");
  const canvas = document.getElementById("ascii-canvas") as HTMLCanvasElement | null;
  const wordLabel = document.getElementById("ascii-word-meta");
  if (!track || !canvas) return { update: () => undefined };

  const ctx = canvas.getContext("2d");
  if (!ctx) return { update: () => undefined };

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const isMobile = window.innerWidth < 768;

  let w = 0;
  let h = 0;
  let scrollProgress = reduced ? 0.5 : 0;
  let inView = false;
  let beatBounce = 0;
  let time = 0;

  const cols: RainCol[] = [];
  const colCount = isMobile ? 28 : 54;
  for (let i = 0; i < colCount; i++) {
    cols.push({
      xRatio: (i + 0.5) / colCount,
      y: Math.random() * 1.4 - 0.2,
      speed: 0.22 + (i * 37 % 100) / 260,
      charOffset: (i * 13) % GLYPHS.length,
      length: 9 + (i * 7 % 10)
    });
  }

  // Deterministic swarm shards rushing into/out of the solid cel word
  const shards: Shard[] = [];
  const shardCount = isMobile ? 48 : 88;
  for (let i = 0; i < shardCount; i++) {
    const angle = (i / shardCount) * Math.PI * 2 + (i % 5) * 0.14;
    const dist = 0.55 + ((i * 29) % 100) / 145;
    shards.push({
      ox: Math.cos(angle) * dist,
      oy: Math.sin(angle) * dist * 0.85,
      tx: (((i * 17) % 100) / 100 - 0.5) * 0.72,
      ty: (((i * 41) % 100) / 100 - 0.5) * 0.16,
      ch: GLYPHS[i % GLYPHS.length],
      phase: (i * 0.37) % (Math.PI * 2)
    });
  }

  const resize = () => {
    const dpr = Math.min(window.devicePixelRatio || 1, isMobile ? 1.5 : 2);
    w = canvas.clientWidth || window.innerWidth;
    h = canvas.clientHeight || window.innerHeight;
    canvas.width = Math.floor(w * dpr);
    canvas.height = Math.floor(h * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  };
  resize();
  window.addEventListener("resize", resize, { passive: true });

  const io = new IntersectionObserver(
    (entries) => {
      inView = entries.some((e) => e.isIntersecting);
    },
    { threshold: 0.01 }
  );
  io.observe(track);

  if (!reduced) {
    ScrollTrigger.create({
      trigger: track,
      start: "top bottom",
      end: "bottom top",
      scrub: 0.35,
      onUpdate: (self) => {
        scrollProgress = self.progress;
      }
    });
  }

  const drawCelWord = (
    word: string,
    snapAmount: number,
    disperseAmount: number,
    fontSize: number
  ) => {
    const hi = getCssVar("--cel-hi", "#a8f6ff");
    const base = getCssVar("--cel-base", "#00e5ff");
    const shade = getCssVar("--cel-shade", "#4c2d8f");
    const ink = "#0b0812";
    const rim = "#f6f0ff";

    // Classic squash-and-stretch snap curve right when assembly locks
    const snapWave = snapAmount > 0.72 && snapAmount < 1
      ? Math.sin(((snapAmount - 0.72) / 0.28) * Math.PI)
      : 0;
    const scaleX = 1 + snapWave * 0.14 - disperseAmount * 0.08 + beatBounce * 0.045;
    const scaleY = 1 - snapWave * 0.10 + disperseAmount * 0.06 + beatBounce * 0.045;
    const alpha = Math.max(0, Math.min(1, snapAmount * 1.35 * (1 - disperseAmount * 1.15)));
    if (alpha <= 0.02) return;

    const cx = w * 0.5;
    const cy = h * 0.5;
    const offset = Math.max(6, Math.round(fontSize * 0.095));

    ctx.save();
    ctx.translate(cx, cy);
    ctx.scale(scaleX, scaleY);
    ctx.globalAlpha = alpha;
    ctx.font = `800 ${fontSize}px "Sora", "Segoe UI", sans-serif`;
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.lineJoin = "round";
    ctx.miterLimit = 2;

    // 1. Solid hard down-right 3D offset shadow
    ctx.fillStyle = ink;
    ctx.fillText(word, offset, offset);
    ctx.lineWidth = Math.max(6, fontSize * 0.14);
    ctx.strokeStyle = ink;
    ctx.strokeText(word, offset, offset);

    // 2. Thin light rim outside dark outline (readable on dark void)
    ctx.lineWidth = Math.max(12, fontSize * 0.2);
    ctx.strokeStyle = rim;
    ctx.strokeText(word, 0, 0);

    // 3. Thick dark ink outline
    ctx.lineWidth = Math.max(8, fontSize * 0.135);
    ctx.strokeStyle = ink;
    ctx.strokeText(word, 0, 0);

    // 4. Flat 3-tone cel fills (hard-edged horizontal bands, ZERO gradients or blur)
    const boxH = fontSize * 1.1;
    const halfW = Math.max(w * 0.6, fontSize * word.length);

    // Base tone
    ctx.fillStyle = base;
    ctx.fillText(word, 0, 0);

    // Top crisp highlight band
    ctx.save();
    ctx.beginPath();
    ctx.rect(-halfW, -boxH * 0.65, halfW * 2, boxH * 0.44);
    ctx.clip();
    ctx.fillStyle = hi;
    ctx.fillText(word, 0, 0);
    ctx.restore();

    // Bottom crisp shadow band
    ctx.save();
    ctx.beginPath();
    ctx.rect(-halfW, boxH * 0.1, halfW * 2, boxH * 0.6);
    ctx.clip();
    ctx.fillStyle = shade;
    ctx.fillText(word, 0, 0);
    ctx.restore();

    ctx.restore();
  };

  const render = (dt: number, audio: AudioSample) => {
    if (!inView && !reduced) return;

    time += dt;
    if (audio.beat) beatBounce = 1;
    else beatBounce = Math.max(0, beatBounce - dt * 6);

    ctx.clearRect(0, 0, w, h);

    // Map track scroll (0..1) cleanly into the 3 words
    const innerP = Math.max(0, Math.min(0.9999, (scrollProgress - 0.14) / 0.72));
    const wordFloat = innerP * WORDS.length;
    const wordIdx = Math.min(WORDS.length - 1, Math.floor(wordFloat));
    const localP = reduced ? 0.52 : wordFloat - Math.floor(wordFloat);
    const word = WORDS[wordIdx];

    if (wordLabel) {
      wordLabel.textContent = `${String(wordIdx + 1).padStart(2, "0")} / ${String(WORDS.length).padStart(2, "0")} · ${word}`;
    }

    // 1. Background dim, unshaded ASCII rain
    const { lightA, lightB } = getTheme();
    const rainFont = isMobile ? 12 : 14;
    ctx.font = `500 ${rainFont}px "JetBrains Mono", Consolas, monospace`;
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";

    const speedBoost = 1 + audio.bass * 0.75 + beatBounce * 0.5;
    for (let i = 0; i < cols.length; i++) {
      const c = cols[i];
      if (!reduced) {
        c.y += c.speed * speedBoost * dt;
        if (c.y > 1.35) c.y = -0.25 - Math.random() * 0.25;
      }
      const px = c.xRatio * w;
      const headY = c.y * h;
      const tint = i % 3 === 0 ? lightB : lightA;
      for (let k = 0; k < c.length; k++) {
        const gy = headY - k * (rainFont + 5);
        if (gy < -20 || gy > h + 20) continue;
        const fade = (1 - k / c.length) * (k === 0 ? 0.42 : 0.2);
        const ch = GLYPHS[(c.charOffset + k + Math.floor(time * 5 + i)) % GLYPHS.length];
        ctx.fillStyle = tint;
        ctx.globalAlpha = fade;
        ctx.fillText(ch, px, gy);
      }
    }
    ctx.globalAlpha = 1;

    // 2. Assembly / hold / shatter timing inside each word slot
    // 0.00 -> 0.34: glyphs rush inward; 0.26 -> 0.80: cel word snaps & holds; 0.78 -> 1.00: shatters outward
    const rush = Math.max(0, Math.min(1, localP / 0.34));
    const snap = Math.max(0, Math.min(1, (localP - 0.16) / 0.22));
    const disperse = Math.max(0, Math.min(1, (localP - 0.76) / 0.24));

    const maxWordW = Math.min(w * 0.84, 960);
    const fontSize = Math.round(Math.max(40, Math.min(146, (maxWordW / Math.max(4, word.length)) * 1.48)));

    // 3. Flying ASCII shards rushing inward (and shattering down-out on exit)
    const shardVisibility = disperse > 0.02
      ? Math.min(1, disperse * 2) * (1 - disperse * 0.6)
      : Math.min(1, rush * 1.5) * (1 - Math.max(0, (localP - 0.32) / 0.18));

    if (shardVisibility > 0.03 && !reduced) {
      ctx.font = `700 ${isMobile ? 13 : 16}px "JetBrains Mono", Consolas, monospace`;
      const easeIn = 1 - Math.pow(1 - rush, 3);
      for (const s of shards) {
        let sx: number;
        let sy: number;
        if (disperse > 0.02) {
          const d = Math.pow(disperse, 1.35);
          sx = w * 0.5 + (s.tx + s.ox * d * 0.85) * w;
          sy = h * 0.5 + (s.ty + d * (0.28 + Math.abs(s.oy) * 0.6)) * h;
        } else {
          sx = w * 0.5 + (s.ox * (1 - easeIn) + s.tx * easeIn) * w;
          sy = h * 0.5 + (s.oy * (1 - easeIn) + s.ty * easeIn) * h;
        }
        ctx.fillStyle = Math.sin(s.phase + time * 4) > 0 ? lightA : lightB;
        ctx.globalAlpha = shardVisibility * 0.85;
        ctx.fillText(s.ch, sx, sy);
      }
      ctx.globalAlpha = 1;
    }

    // 4. Chunky solid 3-tone cel-shaded word
    drawCelWord(word, snap, disperse, fontSize);
  };

  // Initial draw
  render(0.016, { bass: 0, beat: false, playing: false });

  return { update: render };
}
