import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";

gsap.registerPlugin(ScrollTrigger);

export interface LyricsController {
  update: (dt: number, audio: AudioSample) => void;
}

const CHUNKS: { text: string; accent: "a" | "b" }[] = [
  { text: "hold the", accent: "a" },
  { text: "quiet room", accent: "b" },
  { text: "let the", accent: "a" },
  { text: "edges breathe", accent: "b" },
  { text: "color follows", accent: "a" },
  { text: "every low note", accent: "b" },
  { text: "words arrive", accent: "a" },
  { text: "right on time", accent: "b" }
];

/**
 * Dimension 02 — Lyrics.
 * Scroll-scrubbed original lines arriving 1–3 words at a time:
 * active chunk sits centered with crisp Sora type and soft spring scale;
 * previous chunk drifts up & dims; next chunk waits faintly below.
 */
export function mountLyrics(): LyricsController {
  const track = document.getElementById("lyrics-track");
  const prevEl = document.getElementById("lyric-prev");
  const currEl = document.getElementById("lyric-curr");
  const nextEl = document.getElementById("lyric-next");
  const barFill = document.getElementById("lyrics-progress-fill");
  const stage = document.getElementById("lyrics-stage");
  const countEl = document.getElementById("lyrics-beat-count");

  if (!track || !currEl || !prevEl || !nextEl) {
    return { update: () => undefined };
  }

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  let activeIdx = -1;
  let localPulse = 0;
  let beatPulse = 0;

  const renderChunk = (idx: number, localT: number) => {
    const safeIdx = Math.max(0, Math.min(CHUNKS.length - 1, idx));
    if (safeIdx !== activeIdx) {
      activeIdx = safeIdx;
      const chunk = CHUNKS[safeIdx];
      currEl.textContent = chunk.text;
      currEl.dataset.accent = chunk.accent;
      prevEl.textContent = safeIdx > 0 ? CHUNKS[safeIdx - 1].text : "";
      nextEl.textContent = safeIdx < CHUNKS.length - 1 ? CHUNKS[safeIdx + 1].text : "";
      if (countEl) {
        countEl.textContent = `${String(safeIdx + 1).padStart(2, "0")} / ${String(CHUNKS.length).padStart(2, "0")}`;
      }
      localPulse = 1;
    }

    if (barFill) {
      const overall = (safeIdx + localT) / CHUNKS.length;
      barFill.style.transform = `scaleX(${Math.max(0.02, Math.min(1, overall)).toFixed(3)})`;
    }

    if (reduced) return;

    // Gentle enter rise -> held glide -> soft exit lift
    const enter = Math.min(1, localT / 0.28);
    const easeEnter = 1 - Math.pow(1 - enter, 3);
    const exit = localT > 0.78 ? (localT - 0.78) / 0.22 : 0;

    const y = (1 - easeEnter) * 26 - exit * 20;
    const opacity = Math.min(1, easeEnter * 1.15) * (1 - exit * 0.48);
    const baseScale = 0.94 + easeEnter * 0.06 - exit * 0.06;

    currEl.style.opacity = opacity.toFixed(3);
    currEl.style.transform = `translate3d(0, ${y.toFixed(1)}px, 0) scale(${(baseScale + beatPulse * 0.03 + localPulse * 0.045).toFixed(3)})`;

    prevEl.style.opacity = (safeIdx > 0 ? Math.max(0.12, 0.28 - easeEnter * 0.1) : 0).toFixed(3);
    prevEl.style.transform = `translate3d(0, ${(-easeEnter * 10 - exit * 8).toFixed(1)}px, 0) scale(0.82)`;

    nextEl.style.opacity = (safeIdx < CHUNKS.length - 1 ? 0.14 + exit * 0.22 : 0).toFixed(3);
    nextEl.style.transform = `translate3d(0, ${(12 - exit * 10).toFixed(1)}px, 0) scale(0.84)`;
  };

  renderChunk(0, 0.45);

  if (!reduced) {
    ScrollTrigger.create({
      trigger: track,
      start: "top top",
      end: "bottom bottom",
      scrub: 0.45,
      onUpdate: (self) => {
        const p = Math.max(0, Math.min(0.9999, self.progress));
        const scaled = p * CHUNKS.length;
        const idx = Math.floor(scaled);
        const localT = scaled - idx;
        renderChunk(idx, localT);

        // Continuous exit fracture near the very end into Dimension 03 ASCII rain
        if (stage) {
          const out = p > 0.88 ? (p - 0.88) / 0.12 : 0;
          stage.style.opacity = (1 - out).toFixed(3);
          stage.style.transform = `translate3d(0, ${(out * 48).toFixed(1)}px, 0) scale(${(1 - out * 0.08).toFixed(3)})`;
        }
      }
    });
  }

  return {
    update: (dt: number, audio: AudioSample) => {
      if (reduced) return;
      localPulse = Math.max(0, localPulse - dt * 4.2);
      if (audio.beat) beatPulse = 1;
      else beatPulse = Math.max(0, beatPulse - dt * 5.2);

      if (audio.playing && activeIdx >= 0 && stage && parseFloat(stage.style.opacity || "1") > 0.05) {
        const scale = 1 + audio.bass * 0.025 + beatPulse * 0.025;
        stage.style.setProperty("--lyric-audio-scale", scale.toFixed(3));
      }
    }
  };
}
