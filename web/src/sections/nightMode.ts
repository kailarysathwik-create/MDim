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
 * Pure obsidian black with crimson ember edge glow, live drifting local clock
 * in Bodoni Moda, and one-time element-by-element entrance reveal.
 */
export function mountNightMode(edgeGlow: EdgeGlowController): NightModeController {
  const track = document.getElementById("night-track");
  const clockEl = document.getElementById("night-clock");
  const lineEl = document.getElementById("night-line");
  const driftWrap = document.getElementById("night-drift-wrap");
  const backdrop = document.getElementById("night-blackout");
  const reveals = Array.from(document.querySelectorAll<HTMLElement>(".night-reveal"));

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
    const colonOpacity = colonOn ? "0.9" : "0.22";
    clockEl.innerHTML = `${hh}<span style="opacity:${colonOpacity};transition:opacity 0.28s ease;color:#ff1f35">:</span>${mm}`;
  };
  updateClock();

  if (!reduced && reveals.length > 0) {
    gsap.set(reveals, { opacity: 0, clipPath: "inset(0 100% 0 0)" });
    ScrollTrigger.create({
      trigger: track,
      start: "top 68%",
      once: true,
      onEnter: () => {
        gsap.to(reveals, {
          opacity: 1,
          clipPath: "inset(0 0% 0 0)",
          duration: 0.72,
          stagger: 0.16,
          ease: "power3.out"
        });
      }
    });
  }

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
        backdrop.style.opacity = (Math.sin(Math.min(1, self.progress) * Math.PI) * 0.92).toFixed(3);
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
        driftTime += dt * 0.14;
        driftWrap.style.transform = `translate3d(${(Math.sin(driftTime) * 14).toFixed(2)}px, ${(Math.sin(driftTime * 0.67 + 1.1) * 9).toFixed(2)}px, 0)`;
      }
      if (lineEl) {
        const g = 0.35 + audio.bass * 0.3 + beatGlow * 0.2;
        lineEl.style.textShadow = `0 0 28px rgba(255, 31, 53, ${g.toFixed(2)})`;
      }
    }
  };
}
