import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";
import type { EdgeGlowController } from "../core/edgeGlow";

gsap.registerPlugin(ScrollTrigger);

export interface NightModeController {
  update: (dt: number, audio: AudioSample) => void;
}

/**
 * Dimension 05 — Night Mode.
 * Dims screen into OLED-safe pitch black with a live, slowly drifting local clock
 * and one gently glowing original line.
 */
export function mountNightMode(edgeGlow: EdgeGlowController): NightModeController {
  const track = document.getElementById("night-track");
  const clockEl = document.getElementById("night-clock");
  const lineEl = document.getElementById("night-line");
  const driftWrap = document.getElementById("night-drift-wrap");
  const backdrop = document.getElementById("night-blackout");

  if (!track || !clockEl) return { update: () => undefined };

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  let inView = false;
  let driftTime = 0;
  let colonTimer = 0;
  let colonOn = true;
  let beatGlow = 0;

  const updateClock = () => {
    const now = new Date();
    const hh = String(now.getHours()).padStart(2, "0");
    const mm = String(now.getMinutes()).padStart(2, "0");
    const colonOpacity = colonOn ? "0.86" : "0.24";
    clockEl.innerHTML = `${hh}<span style="opacity:${colonOpacity};transition:opacity 0.25s ease">:</span>${mm}`;
  };
  updateClock();

  const io = new IntersectionObserver(
    (entries) => {
      inView = entries.some((e) => e.isIntersecting);
      if (inView) edgeGlow.setMoodScale(0.32);
    },
    { threshold: 0.25 }
  );
  io.observe(track);

  if (!reduced && backdrop) {
    ScrollTrigger.create({
      trigger: track,
      start: "top 65%",
      end: "bottom 25%",
      onEnter: () => edgeGlow.setMoodScale(0.32),
      onEnterBack: () => edgeGlow.setMoodScale(0.32),
      onLeave: () => edgeGlow.setMoodScale(0.88),
      onLeaveBack: () => edgeGlow.setMoodScale(1.0),
      scrub: 0.5,
      onUpdate: (self) => {
        const p = self.progress;
        // Fade into pitch black OLED night, then lift softly heading into Finish
        const darkness = Math.sin(Math.min(1, p) * Math.PI);
        backdrop.style.opacity = (darkness * 0.94).toFixed(3);
      }
    });
  }

  return {
    update: (dt: number, audio: AudioSample) => {
      colonTimer += dt;
      if (colonTimer >= 0.85) {
        colonTimer = 0;
        colonOn = !colonOn;
        updateClock();
      }
      if (!inView) return;

      if (audio.beat) beatGlow = 1;
      else beatGlow = Math.max(0, beatGlow - dt * 3.5);

      if (!reduced && driftWrap) {
        // Ultra-slow Lissajous drift protecting OLED pixels
        driftTime += dt * 0.14;
        const dx = Math.sin(driftTime) * 16;
        const dy = Math.sin(driftTime * 0.67 + 1.1) * 10;
        driftWrap.style.transform = `translate3d(${dx.toFixed(2)}px, ${dy.toFixed(2)}px, 0)`;
      }
      if (lineEl) {
        const glowAlpha = 0.5 + audio.bass * 0.28 + beatGlow * 0.18;
        lineEl.style.opacity = (0.72 + audio.bass * 0.2 + beatGlow * 0.08).toFixed(3);
        lineEl.style.textShadow = `0 0 28px color-mix(in srgb, var(--light-a) ${Math.round(glowAlpha * 100)}%, transparent)`;
      }
    }
  };
}
