import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";

gsap.registerPlugin(ScrollTrigger);

interface EffectDef {
  id: string;
  label: string;
  sample: string[];
  prevLine: string;
  nextLine: string;
}

const EFFECTS: EffectDef[] = [
  { id: "big-line", label: "Big Line", sample: ["hold", "the", "red"], prevLine: "midnight echoes fade", nextLine: "feel the edge glow" },
  { id: "ascii-rain", label: "ASCII Rain", sample: ["fall", "in", "glow"], prevLine: "glyphs drift downward", nextLine: "locking into light" },
  { id: "ascii-type", label: "ASCII Type", sample: ["signal", "locked", "in"], prevLine: "console waking up", nextLine: "ready for the drop" },
  { id: "bubbles", label: "Bubbles", sample: ["soft", "drift", "up"], prevLine: "floating past the", nextLine: "quiet dark room" },
  { id: "drop", label: "Drop", sample: ["bounce", "on", "beat"], prevLine: "sub bass rises", nextLine: "catch the downbeat" },
  { id: "fisheye", label: "Fisheye", sample: ["curve", "the", "frame"], prevLine: "through the glass", nextLine: "center stays sharp" },
  { id: "typewriter", label: "Typewriter", sample: ["type", "each", "word"], prevLine: "cursor blinking red", nextLine: "line by line" },
  { id: "scramble", label: "Scramble decode", sample: ["decode", "the", "sound"], prevLine: "static clears away", nextLine: "true word shines" },
  { id: "mask-rise", label: "Mask rise", sample: ["rise", "from", "dark"], prevLine: "behind the beam", nextLine: "clean silhouette" },
  { id: "gradient-flow", label: "Gradient flow", sample: ["crimson", "to", "white"], prevLine: "light moves across", nextLine: "matching the cover" },
  { id: "word-stagger", label: "Word stagger", sample: ["one", "by", "one"], prevLine: "rhythm takes hold", nextLine: "step into tempo" },
  { id: "variable-weight", label: "Variable weight", sample: ["grow", "with", "voice"], prevLine: "thin to bold", nextLine: "holding the note" },
  { id: "marker-highlight", label: "Marker highlight", sample: ["sweep", "the", "line"], prevLine: "ink lights up", nextLine: "behind the word" },
  { id: "number-count-up", label: "Number count-up", sample: ["104", "bpm", "pulse"], prevLine: "counting up live", nextLine: "locked in time" },
  { id: "rotating-word", label: "Rotating word", sample: ["roll", "in", "time"], prevLine: "turning the drum", nextLine: "snapping upright" },
  { id: "scroll-reveal", label: "Scroll reveal", sample: ["bright", "as", "sung"], prevLine: "fade from shadow", nextLine: "into full focus" },
  { id: "outline-to-fill", label: "Outline to fill", sample: ["fill", "the", "edge"], prevLine: "hollow at start", nextLine: "solid at finish" },
  { id: "rgb-glitch", label: "RGB glitch", sample: ["split", "the", "beat"], prevLine: "red channel shift", nextLine: "capped at 3 hz" },
  { id: "text-on-path", label: "Text on a path", sample: ["ride", "the", "wave"], prevLine: "gentle sine motion", nextLine: "flowing with bass" },
  { id: "squiggle-underline", label: "Squiggle underline", sample: ["draw", "under", "light"], prevLine: "hand-drawn stroke", nextLine: "traces every word" },
  { id: "3d-extrude", label: "3D extrude", sample: ["deep", "in", "space"], prevLine: "solid stacked depth", nextLine: "tilted for impact" },
  { id: "text-mask", label: "Text mask", sample: ["light", "shines", "through"], prevLine: "cover hue sweeps", nextLine: "inside the letters" },
  { id: "strike-replace", label: "Strike and replace", sample: ["fade", "then", "burn"], prevLine: "cross the old", nextLine: "drop in the new" }
];

const SCRAMBLE_POOL = "#%&*+=?/\\0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
const WORD_DURATION = 0.78;
const PHRASE_PAUSE = 0.55;

export interface EffectsPreviewController {
  update: (dt: number, sample: AudioSample) => void;
}

export function mountEffectsPreviewSection(): EffectsPreviewController {
  const section = document.getElementById("effects-track");
  const canvas = document.getElementById("effects-preview-canvas") as HTMLCanvasElement | null;
  const activeNameEl = document.getElementById("effects-active-name");
  const progressEl = document.getElementById("effects-progress-fill");
  const grid = document.getElementById("effects-pill-grid");
  const autoMixBtn = document.getElementById("effects-automix-btn");
  const replayBtn = document.getElementById("effects-replay-btn");
  const reveals = Array.from(document.querySelectorAll<HTMLElement>(".fx-reveal"));

  if (!section || !canvas || !grid) return { update: () => {} };
  const ctx = canvas.getContext("2d");
  if (!ctx) return { update: () => {} };

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  // Populate all 23 clickable effect pills dynamically
  const pillButtons: HTMLButtonElement[] = [];
  for (const fx of EFFECTS) {
    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = "fx-pill";
    btn.dataset.fxId = fx.id;
    btn.textContent = fx.label;
    btn.setAttribute("aria-pressed", "false");
    grid.appendChild(btn);
    pillButtons.push(btn);
  }

  let autoMix = false;
  let activeIndex = 0;
  let cycleTime = 0;
  let elapsed = 0;
  let width = 760;
  let height = 250;
  let isVisible = false;

  const syncButtons = () => {
    autoMixBtn?.classList.toggle("active", autoMix);
    autoMixBtn?.setAttribute("aria-pressed", String(autoMix));
    pillButtons.forEach((b, i) => {
      const on = !autoMix && i === activeIndex;
      b.classList.toggle("active", on);
      b.setAttribute("aria-pressed", String(on));
    });
    if (activeNameEl) {
      const fx = EFFECTS[activeIndex];
      activeNameEl.textContent = autoMix ? `Auto mix · ${fx.label}` : fx.label;
    }
  };

  pillButtons.forEach((btn, idx) => {
    btn.addEventListener("click", () => {
      autoMix = false;
      activeIndex = idx;
      cycleTime = 0;
      syncButtons();
    });
  });

  autoMixBtn?.addEventListener("click", () => {
    autoMix = true;
    cycleTime = 0;
    syncButtons();
  });

  replayBtn?.addEventListener("click", () => {
    cycleTime = 0;
  });

  syncButtons();

  const resize = () => {
    const rect = canvas.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    width = Math.max(260, rect.width || 720);
    height = Math.max(180, rect.height || 240);
    canvas.width = Math.floor(width * dpr);
    canvas.height = Math.floor(height * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  };
  resize();
  new ResizeObserver(resize).observe(canvas);

  new IntersectionObserver(
    (entries) => { isVisible = entries.some((e) => e.isIntersecting); },
    { rootMargin: "200px 0px" }
  ).observe(section);

  if (reduced) {
    reveals.forEach((el) => { el.style.opacity = "1"; el.style.clipPath = "none"; });
  } else {
    gsap.set(reveals, { opacity: 0, clipPath: "inset(0 100% 0 0)" });
    ScrollTrigger.create({
      trigger: section,
      start: "top 74%",
      once: true,
      onEnter: () => {
        gsap.to(reveals, {
          opacity: 1,
          clipPath: "inset(0 0% 0 0)",
          duration: 0.62,
          stagger: 0.09,
          ease: "power3.out",
          onComplete: () => { reveals.forEach((el) => { el.style.clipPath = "none"; }); }
        });
      }
    });
  }

  const measureWords = (words: string[], font: string) => {
    ctx.font = font;
    const spaceW = Math.max(14, ctx.measureText(" ").width * 1.15);
    const widths = words.map((w) => ctx.measureText(w).width);
    const total = widths.reduce((a, b) => a + b, 0) + spaceW * Math.max(0, words.length - 1);
    const xs: number[] = [];
    let cur = 0;
    for (let i = 0; i < widths.length; i++) {
      xs.push(cur);
      cur += widths[i] + spaceW;
    }
    return { xs, widths, total };
  };

  const easeOut3 = (t: number) => 1 - Math.pow(1 - Math.max(0, Math.min(1, t)), 3);

  const renderEffect = (sample: AudioSample) => {
    const fx = EFFECTS[activeIndex];
    const words = fx.sample;
    const phraseDur = words.length * WORD_DURATION + PHRASE_PAUSE;
    const tPhrase = cycleTime % phraseDur;
    const activeWordIdx = Math.min(words.length - 1, Math.floor(tPhrase / WORD_DURATION));
    const wElapsed = Math.max(0, tPhrase - activeWordIdx * WORD_DURATION);
    const wProg = Math.min(1, wElapsed / WORD_DURATION);
    const ent = easeOut3(wElapsed / 0.15); // <= 150 ms crisp entrance!

    if (progressEl) {
      progressEl.style.transform = `scaleX(${Math.min(1, tPhrase / phraseDur).toFixed(4)})`;
    }

    ctx.clearRect(0, 0, width, height);

    const cx = width * 0.5;
    const cy = height * 0.5;
    const fontSize = Math.max(28, Math.min(64, width * 0.082));
    const displayFont = `800 ${Math.round(fontSize)}px Manrope, system-ui, sans-serif`;
    const monoFont = `700 ${Math.round(fontSize * 0.88)}px ui-monospace, "Cascadia Mono", Consolas, monospace`;
    const isMono = fx.id === "ascii-rain" || fx.id === "ascii-type" || fx.id === "scramble";
    const font = isMono ? monoFont : displayFont;

    // Subtle crimson aura reacting to audio demo bass
    const bassBoost = sample.playing ? sample.bass * 0.25 : 0.06;
    const glow = ctx.createRadialGradient(cx, cy, 0, cx, cy, Math.max(width * 0.36, 180));
    glow.addColorStop(0, `rgba(255, 31, 53, ${(0.18 + bassBoost).toFixed(3)})`);
    glow.addColorStop(1, "rgba(6, 4, 4, 0)");
    ctx.fillStyle = glow;
    ctx.fillRect(0, 0, width, height);

    const { xs, widths, total } = measureWords(words, font);
    const startX = cx - total * 0.5;

    ctx.save();
    ctx.textBaseline = "middle";
    ctx.textAlign = "left";
    ctx.font = font;

    const accent = "#ff1f35";
    const white = "#f3ede6";
    const flashTick = Math.floor(elapsed * 3.0); // <= 3 Hz safe flash gate!

    switch (fx.id) {
      case "big-line": {
        words.forEach((w, i) => {
          const lit = i <= activeWordIdx;
          const s = i === activeWordIdx ? 1 + (1 - Math.abs(wProg - 0.15)) * 0.07 : 1;
          ctx.save();
          ctx.translate(startX + xs[i] + widths[i] * 0.5, cy);
          ctx.scale(s, s);
          ctx.textAlign = "center";
          ctx.fillStyle = i === activeWordIdx ? accent : lit ? white : "rgba(243,237,230,0.24)";
          ctx.shadowColor = i === activeWordIdx ? accent : "transparent";
          ctx.shadowBlur = i === activeWordIdx ? 18 : 0;
          ctx.fillText(w, 0, 0);
          ctx.restore();
        });
        break;
      }

      case "ascii-rain": {
        // Dim falling rain glyphs behind solid 3-tone cel word
        ctx.save();
        ctx.font = '600 13px ui-monospace, "Cascadia Mono", Consolas, monospace';
        const rainChars = ".:-=+*#%@";
        for (let r = 0; r < 22; r++) {
          const rx = ((r * 47 + 20) % Math.max(100, width - 20));
          const ry = ((elapsed * (45 + (r % 5) * 16) + r * 37) % (height + 30)) - 15;
          ctx.fillStyle = "rgba(255,31,53,0.22)";
          ctx.fillText(rainChars[(r + flashTick) % rainChars.length], rx, ry);
        }
        ctx.restore();
        ctx.font = font;
        words.forEach((w, i) => {
          const x = startX + xs[i];
          const snap = i === activeWordIdx ? ent : i < activeWordIdx ? 1 : 0.15;
          const yOff = i === activeWordIdx ? (1 - ent) * -18 : 0;
          ctx.fillStyle = "#060404";
          ctx.fillText(w, x + 5, cy + yOff + 5);
          ctx.strokeStyle = "#f3ede6";
          ctx.lineWidth = 2.5;
          ctx.globalAlpha = i <= activeWordIdx ? 0.95 : 0.2;
          ctx.strokeText(w, x, cy + yOff);
          ctx.fillStyle = i === activeWordIdx ? accent : white;
          ctx.globalAlpha = Math.max(0.22, snap);
          ctx.fillText(w, x, cy + yOff);
        });
        break;
      }

      case "ascii-type":
      case "typewriter": {
        const useAccent = fx.id === "typewriter";
        words.forEach((w, i) => {
          if (i > activeWordIdx) return;
          const shown = i < activeWordIdx ? w : w.slice(0, Math.max(1, Math.ceil(ent * w.length)));
          const x = startX + xs[i];
          ctx.fillStyle = i === activeWordIdx ? white : "rgba(243,237,230,0.58)";
          ctx.fillText(shown, x, cy);
          if (i === activeWordIdx) {
            const cw = ctx.measureText(shown).width;
            if (Math.floor(elapsed * 2.5) % 2 === 0 || ent < 0.99) {
              ctx.fillStyle = useAccent ? accent : white;
              ctx.fillRect(x + cw + 5, cy - fontSize * 0.42, 6, fontSize * 0.84);
            }
          }
        });
        break;
      }

      case "bubbles": {
        words.forEach((w, i) => {
          if (i > activeWordIdx) return;
          const e = i === activeWordIdx ? ent : 1;
          const x = startX + xs[i];
          const yOff = i < activeWordIdx ? -12 : (1 - e) * 26;
          const padX = 16;
          const bw = widths[i] + padX * 2;
          const bh = fontSize * 1.18;
          ctx.globalAlpha = i === activeWordIdx ? e : 0.52;
          ctx.fillStyle = i === activeWordIdx ? accent : "rgba(243,237,230,0.12)";
          ctx.beginPath();
          ctx.roundRect(x - padX, cy + yOff - bh * 0.5, bw, bh, bh * 0.48);
          ctx.fill();
          ctx.fillStyle = white;
          ctx.fillText(w, x, cy + yOff);
        });
        break;
      }

      case "drop": {
        words.forEach((w, i) => {
          if (i > activeWordIdx) return;
          let yOff = 0;
          if (i === activeWordIdx) {
            const b = ent;
            yOff = (1 - b) * -76 + Math.sin(b * Math.PI) * -10 * (1 - b);
          }
          ctx.fillStyle = i === activeWordIdx ? accent : white;
          ctx.globalAlpha = i === activeWordIdx ? 1 : 0.62;
          ctx.fillText(w, startX + xs[i], cy + yOff);
        });
        break;
      }

      case "fisheye": {
        words.forEach((w, i) => {
          const dist = Math.abs(i - activeWordIdx);
          const s = dist === 0 ? 1.24 + (sample.playing ? sample.bass * 0.1 : 0) : 0.8;
          const xOff = (i - activeWordIdx) * fontSize * 1.7;
          ctx.save();
          ctx.translate(cx + xOff, cy);
          ctx.scale(s, s);
          ctx.textAlign = "center";
          ctx.fillStyle = dist === 0 ? accent : "rgba(243,237,230,0.34)";
          ctx.shadowColor = dist === 0 ? accent : "transparent";
          ctx.shadowBlur = dist === 0 ? 20 : 0;
          ctx.fillText(w, 0, 0);
          ctx.restore();
        });
        break;
      }

      case "scramble": {
        words.forEach((w, i) => {
          const x = startX + xs[i];
          if (i < activeWordIdx) {
            ctx.fillStyle = "rgba(243,237,230,0.58)";
            ctx.fillText(w, x, cy);
          } else if (i > activeWordIdx) {
            ctx.fillStyle = "rgba(243,237,230,0.2)";
            ctx.fillText(w, x, cy);
          } else {
            const res = Math.floor(ent * w.length);
            let out = "";
            for (let k = 0; k < w.length; k++) {
              out += k < res || ent >= 0.99
                ? w[k]
                : SCRAMBLE_POOL[Math.abs(k * 17 + flashTick * 13 + i * 7) % SCRAMBLE_POOL.length];
            }
            ctx.fillStyle = res >= w.length ? white : accent;
            ctx.fillText(out, x, cy);
          }
        });
        break;
      }

      case "mask-rise": {
        ctx.save();
        ctx.beginPath();
        ctx.rect(startX - 24, cy - fontSize * 0.72, total + 48, fontSize * 1.44);
        ctx.clip();
        words.forEach((w, i) => {
          if (i > activeWordIdx) return;
          const rise = i === activeWordIdx ? (1 - ent) * fontSize * 1.3 : 0;
          ctx.fillStyle = i === activeWordIdx ? white : "rgba(243,237,230,0.56)";
          ctx.fillText(w, startX + xs[i], cy + rise);
        });
        ctx.restore();
        if (ent < 0.99) {
          ctx.fillStyle = accent;
          ctx.fillRect(startX + xs[activeWordIdx], cy + fontSize * 0.56, widths[activeWordIdx], 3);
        }
        break;
      }

      case "gradient-flow": {
        const shift = ((elapsed * 0.65) % 1) * total * 1.6 - total * 0.3;
        const grad = ctx.createLinearGradient(startX + shift - total * 0.4, cy, startX + shift + total * 0.4, cy);
        grad.addColorStop(0, accent);
        grad.addColorStop(0.5, white);
        grad.addColorStop(1, accent);
        ctx.fillStyle = grad;
        ctx.textAlign = "center";
        ctx.fillText(words.join(" "), cx, cy);
        break;
      }

      case "word-stagger": {
        words.forEach((w, i) => {
          if (i > activeWordIdx) return;
          const e = i === activeWordIdx ? ent : 1;
          ctx.save();
          ctx.translate(startX + xs[i] + widths[i] * 0.5, cy + (1 - e) * 28);
          ctx.scale(0.86 + e * 0.14, 0.86 + e * 0.14);
          ctx.textAlign = "center";
          ctx.globalAlpha = i === activeWordIdx ? e : 0.62;
          ctx.fillStyle = i === activeWordIdx ? accent : white;
          ctx.fillText(w, 0, 0);
          ctx.restore();
        });
        break;
      }

      case "variable-weight": {
        words.forEach((w, i) => {
          const wt = i < activeWordIdx ? 700 : i === activeWordIdx ? Math.round(300 + wProg * 500) : 300;
          ctx.font = `${wt} ${Math.round(fontSize)}px Manrope, system-ui, sans-serif`;
          ctx.fillStyle = i === activeWordIdx ? accent : i < activeWordIdx ? white : "rgba(243,237,230,0.32)";
          ctx.fillText(w, startX + xs[i], cy);
        });
        break;
      }

      case "marker-highlight": {
        words.forEach((w, i) => {
          const x = startX + xs[i];
          if (i === activeWordIdx) {
            ctx.fillStyle = accent;
            ctx.beginPath();
            ctx.roundRect(x - 10, cy - fontSize * 0.48, (widths[i] + 20) * Math.max(0.1, ent), fontSize * 0.96, 10);
            ctx.fill();
            ctx.fillStyle = "#060404";
          } else if (i < activeWordIdx) {
            ctx.fillStyle = "rgba(255,31,53,0.28)";
            ctx.beginPath();
            ctx.roundRect(x - 10, cy - fontSize * 0.48, widths[i] + 20, fontSize * 0.96, 10);
            ctx.fill();
            ctx.fillStyle = "rgba(243,237,230,0.75)";
          } else {
            ctx.fillStyle = "rgba(243,237,230,0.28)";
          }
          ctx.fillText(w, x, cy);
        });
        break;
      }

      case "number-count-up": {
        ctx.save();
        ctx.beginPath();
        ctx.rect(startX - 24, cy - fontSize * 0.72, total + 48, fontSize * 1.44);
        ctx.clip();
        words.forEach((w, i) => {
          if (i > activeWordIdx) return;
          let txt = w;
          let rise = 0;
          if (/^\d+$/.test(w)) {
            if (i === activeWordIdx && ent < 0.99) {
              txt = String(Math.round(Number(w) * ent)).padStart(w.length, "0");
            }
          } else if (i === activeWordIdx) {
            rise = (1 - ent) * fontSize * 1.25;
          }
          ctx.fillStyle = /^\d+$/.test(w) && i === activeWordIdx ? accent : white;
          ctx.globalAlpha = i === activeWordIdx ? 1 : 0.6;
          ctx.fillText(txt, startX + xs[i], cy + rise);
        });
        ctx.restore();
        break;
      }

      case "rotating-word": {
        words.forEach((w, i) => {
          if (i > activeWordIdx) return;
          const e = i === activeWordIdx ? ent : 1;
          const angle = (1 - e) * Math.PI * 0.5;
          ctx.save();
          ctx.translate(startX + xs[i] + widths[i] * 0.5, cy + Math.sin(angle) * fontSize * 0.8);
          ctx.scale(1, Math.max(0.12, Math.cos(angle)));
          ctx.textAlign = "center";
          ctx.fillStyle = i === activeWordIdx ? accent : white;
          ctx.globalAlpha = i === activeWordIdx ? Math.min(1, e * 1.3) : 0.55;
          ctx.fillText(w, 0, 0);
          ctx.restore();
        });
        break;
      }

      case "scroll-reveal": {
        const shift = (1 - ent) * 16;
        ctx.textAlign = "center";
        ctx.font = `500 ${Math.round(fontSize * 0.44)}px Manrope, system-ui, sans-serif`;
        ctx.fillStyle = "rgba(243,237,230,0.26)";
        ctx.fillText(fx.prevLine, cx, cy - fontSize * 0.92 - shift * 0.3);
        ctx.fillStyle = "rgba(243,237,230,0.18)";
        ctx.fillText(fx.nextLine, cx, cy + fontSize * 0.92 + shift * 0.3);
        ctx.font = font;
        ctx.textAlign = "left";
        words.forEach((w, i) => {
          const b = i < activeWordIdx ? 0.78 : i === activeWordIdx ? 0.45 + ent * 0.55 : 0.25;
          ctx.fillStyle = `rgba(243,237,230,${b.toFixed(2)})`;
          ctx.fillText(w, startX + xs[i], cy + shift);
        });
        break;
      }

      case "outline-to-fill": {
        words.forEach((w, i) => {
          const x = startX + xs[i];
          ctx.strokeStyle = "rgba(243,237,230,0.62)";
          ctx.lineWidth = 2;
          ctx.strokeText(w, x, cy);
          const frac = i < activeWordIdx ? 1 : i === activeWordIdx ? wProg : 0;
          if (frac > 0.01) {
            ctx.save();
            ctx.beginPath();
            ctx.rect(x - 2, cy - fontSize, (widths[i] + 6) * frac, fontSize * 2);
            ctx.clip();
            ctx.fillStyle = accent;
            ctx.fillText(w, x, cy);
            ctx.restore();
          }
        });
        break;
      }

      case "rgb-glitch": {
        const split = sample.playing && sample.bass > 0.45 ? 7 : Math.floor(elapsed * 3) % 3 === 0 ? 5 : 0;
        const dir = flashTick % 2 === 0 ? 1 : -1;
        words.forEach((w, i) => {
          const x = startX + xs[i];
          if (i === activeWordIdx && split > 0) {
            ctx.fillStyle = "rgba(255,31,53,0.85)";
            ctx.fillText(w, x - split * dir, cy - 1);
            ctx.fillStyle = "rgba(243,237,230,0.65)";
            ctx.fillText(w, x + split * dir, cy + 1);
          }
          ctx.fillStyle = i === activeWordIdx ? white : i < activeWordIdx ? "rgba(243,237,230,0.62)" : "rgba(243,237,230,0.28)";
          ctx.fillText(w, x, cy);
        });
        break;
      }

      case "text-on-path": {
        words.forEach((w, i) => {
          const norm = (xs[i] + widths[i] * 0.5) / Math.max(1, total);
          const phase = norm * Math.PI * 2 - elapsed * 2.2;
          const waveY = Math.sin(phase) * fontSize * 0.34;
          const rot = Math.cos(phase) * 0.16;
          ctx.save();
          ctx.translate(startX + xs[i] + widths[i] * 0.5, cy + waveY);
          ctx.rotate(rot);
          ctx.textAlign = "center";
          ctx.fillStyle = i === activeWordIdx ? accent : white;
          ctx.globalAlpha = i === activeWordIdx ? 1 : i < activeWordIdx ? 0.68 : 0.32;
          ctx.fillText(w, 0, 0);
          ctx.restore();
        });
        break;
      }

      case "squiggle-underline": {
        words.forEach((w, i) => {
          const x = startX + xs[i];
          ctx.fillStyle = i === activeWordIdx ? white : i < activeWordIdx ? "rgba(243,237,230,0.68)" : "rgba(243,237,230,0.28)";
          ctx.fillText(w, x, cy);
          if (i <= activeWordIdx) {
            const frac = i < activeWordIdx ? 1 : ent;
            const endX = x + widths[i] * frac;
            ctx.strokeStyle = i === activeWordIdx ? accent : "rgba(255,31,53,0.38)";
            ctx.lineWidth = 4;
            ctx.lineCap = "round";
            ctx.beginPath();
            for (let px = x; px <= endX; px += 6) {
              const py = cy + fontSize * 0.52 + Math.sin(px * 0.15 + i) * 4.5;
              if (px === x) ctx.moveTo(px, py);
              else ctx.lineTo(px, py);
            }
            ctx.stroke();
          }
        });
        break;
      }

      case "3d-extrude": {
        ctx.save();
        ctx.transform(1, -0.04, -0.14, 1, fontSize * 0.18, 0);
        words.forEach((w, i) => {
          const x = startX + xs[i];
          const steps = i === activeWordIdx ? 8 : 4;
          for (let d = steps; d >= 1; d--) {
            ctx.fillStyle = i === activeWordIdx
              ? `rgba(255,31,53,${(0.28 + (1 - d / steps) * 0.5).toFixed(2)})`
              : "rgba(120,16,28,0.45)";
            ctx.fillText(w, x + d * 1.5, cy + d * 1.5);
          }
          ctx.fillStyle = i === activeWordIdx ? white : "rgba(243,237,230,0.55)";
          ctx.fillText(w, x, cy);
        });
        ctx.restore();
        break;
      }

      case "text-mask": {
        const sx = cx + Math.sin(elapsed * 1.5) * total * 0.45;
        const sy = cy + Math.cos(elapsed * 1.1) * fontSize * 0.3;
        const rg = ctx.createRadialGradient(sx, sy, 4, sx, sy, Math.max(120, total * 0.55));
        rg.addColorStop(0, white);
        rg.addColorStop(0.32, accent);
        rg.addColorStop(0.7, "#5e0914");
        rg.addColorStop(1, "#140709");
        ctx.textAlign = "center";
        ctx.strokeStyle = "rgba(243,237,230,0.24)";
        ctx.lineWidth = 2;
        ctx.strokeText(words.join(" "), cx, cy);
        ctx.fillStyle = rg;
        ctx.fillText(words.join(" "), cx, cy);
        break;
      }

      case "strike-replace": {
        const prev = activeWordIdx > 0 ? words[activeWordIdx - 1] : words[words.length - 1];
        const curr = words[activeWordIdx];
        ctx.textAlign = "center";
        ctx.font = `600 ${Math.round(fontSize * 0.62)}px Manrope, system-ui, sans-serif`;
        const pw = ctx.measureText(prev).width;
        const py = cy - fontSize * 0.72;
        ctx.fillStyle = "rgba(243,237,230,0.36)";
        ctx.fillText(prev, cx, py);
        ctx.strokeStyle = accent;
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.moveTo(cx - pw * 0.55, py);
        ctx.lineTo(cx - pw * 0.55 + pw * 1.1 * Math.min(1, ent * 1.3), py);
        ctx.stroke();

        ctx.font = font;
        ctx.fillStyle = accent;
        ctx.globalAlpha = ent;
        ctx.fillText(curr, cx, cy + fontSize * 0.24 - (1 - ent) * 28);
        break;
      }
    }
    ctx.restore();
  };

  return {
    update(dt: number, sample: AudioSample) {
      if (!isVisible) return;
      elapsed += dt;
      cycleTime += dt;

      const fx = EFFECTS[activeIndex];
      const phraseDur = fx.sample.length * WORD_DURATION + PHRASE_PAUSE;
      if (cycleTime >= phraseDur) {
        cycleTime -= phraseDur;
        if (autoMix) {
          activeIndex = (activeIndex + 1) % EFFECTS.length;
          syncButtons();
        }
      }

      renderEffect(sample);
    }
  };
}
