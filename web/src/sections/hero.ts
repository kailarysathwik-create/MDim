import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import { HERO_STROKES, HERO_VIEWBOX } from "./heroPath";
import type { AudioSample } from "../core/audio";

gsap.registerPlugin(ScrollTrigger);

interface StrokeEntry {
  bloom: SVGPathElement;
  mid: SVGPathElement;
  core: SVGPathElement;
  length: number;
  startWeight: number;
  endWeight: number;
}

export interface HeroController {
  playWrite: () => void;
  update: (dt: number, audio: AudioSample) => void;
}

const SVG_NS = "http://www.w3.org/2000/svg";

function createPath(d: string): SVGPathElement {
  const p = document.createElementNS(SVG_NS, "path");
  p.setAttribute("d", d);
  return p;
}

/**
 * Dimension 01 — Hero.
 * Writes the original Sacramento neon line stroke-by-stroke with a glowing pen tip,
 * breathes gently with Web Audio bass, and pushes forward along Z as the user scrolls.
 */
export function mountHero(): HeroController {
  const svg = document.getElementById("neon-script-svg") as unknown as SVGSVGElement | null;
  const gBloom = document.getElementById("neon-layer-bloom");
  const gMid = document.getElementById("neon-layer-mid");
  const gCore = document.getElementById("neon-layer-core");
  const penTip = document.getElementById("pen-tip") as unknown as SVGCircleElement | null;
  const heroContent = document.getElementById("hero-content");
  const heroAmbient = document.getElementById("hero-ambient");
  const eyebrow = document.getElementById("hero-eyebrow");
  const sub = document.getElementById("hero-sub");
  const actions = document.getElementById("hero-actions");
  const scrollCue = document.getElementById("scroll-cue");

  const entries: StrokeEntry[] = [];
  let totalLen = 0;

  if (svg && gBloom && gMid && gCore) {
    svg.setAttribute("viewBox", HERO_VIEWBOX);

    // First pass: append paths and measure exact lengths
    const raw: { bloom: SVGPathElement; mid: SVGPathElement; core: SVGPathElement; len: number }[] = [];
    for (const d of HERO_STROKES) {
      const bloom = createPath(d);
      const mid = createPath(d);
      const core = createPath(d);
      gBloom.appendChild(bloom);
      gMid.appendChild(mid);
      gCore.appendChild(core);
      const len = Math.max(1, core.getTotalLength());
      raw.push({ bloom, mid, core, len });
      totalLen += len;
    }

    // Weight timeline with small pen-lift pauses between strokes
    const gap = Math.max(14, totalLen * 0.0085);
    const grandTotal = totalLen + gap * Math.max(0, raw.length - 1);
    let cursor = 0;
    for (const item of raw) {
      const startWeight = cursor / grandTotal;
      cursor += item.len;
      const endWeight = cursor / grandTotal;
      cursor += gap;

      for (const p of [item.bloom, item.mid, item.core]) {
        p.style.strokeDasharray = `${item.len}`;
        p.style.strokeDashoffset = `${item.len}`;
      }
      entries.push({
        bloom: item.bloom,
        mid: item.mid,
        core: item.core,
        length: item.len,
        startWeight,
        endWeight
      });
    }
  }

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const setProgress = (p: number) => {
    const clamped = Math.max(0, Math.min(1, p));
    let activeEntry: StrokeEntry | null = null;
    let activeLocal = 0;

    for (const e of entries) {
      if (clamped <= e.startWeight) {
        e.bloom.style.strokeDashoffset = `${e.length}`;
        e.mid.style.strokeDashoffset = `${e.length}`;
        e.core.style.strokeDashoffset = `${e.length}`;
      } else if (clamped >= e.endWeight) {
        e.bloom.style.strokeDashoffset = "0";
        e.mid.style.strokeDashoffset = "0";
        e.core.style.strokeDashoffset = "0";
      } else {
        const span = Math.max(0.0001, e.endWeight - e.startWeight);
        const local = (clamped - e.startWeight) / span;
        const offset = e.length * (1 - local);
        e.bloom.style.strokeDashoffset = `${offset}`;
        e.mid.style.strokeDashoffset = `${offset}`;
        e.core.style.strokeDashoffset = `${offset}`;
        activeEntry = e;
        activeLocal = local;
      }
    }

    if (penTip) {
      if (activeEntry && clamped > 0.005 && clamped < 0.996) {
        const pt = activeEntry.core.getPointAtLength(activeEntry.length * activeLocal);
        penTip.setAttribute("cx", pt.x.toFixed(1));
        penTip.setAttribute("cy", pt.y.toFixed(1));
        penTip.style.opacity = "1";
      } else {
        penTip.style.opacity = "0";
      }
    }
  };

  if (reduced) {
    setProgress(1);
  } else {
    gsap.set([eyebrow, sub, actions, scrollCue].filter(Boolean), { opacity: 0, y: 18 });
  }

  let hasPlayed = reduced;
  const writeState = { p: reduced ? 1 : 0 };

  const playWrite = () => {
    if (hasPlayed) return;
    hasPlayed = true;

    const tl = gsap.timeline();
    if (eyebrow) {
      tl.to(eyebrow, { opacity: 1, y: 0, duration: 0.55, ease: "power3.out" }, 0);
    }
    tl.to(writeState, {
      p: 1,
      duration: 2.35,
      ease: "power1.inOut",
      onUpdate: () => setProgress(writeState.p)
    }, 0.08);

    // Subtle neon ignition settle after pen finishes
    if (gBloom) {
      tl.to(gBloom, { opacity: 0.95, duration: 0.14, ease: "power2.out" }, ">-0.06");
      tl.to(gBloom, { opacity: 0.58, duration: 0.45, ease: "power2.out" });
    }
    if (sub) {
      tl.to(sub, { opacity: 1, y: 0, duration: 0.65, ease: "power3.out" }, 0.95);
    }
    if (actions) {
      tl.to(actions, { opacity: 1, y: 0, duration: 0.65, ease: "power3.out" }, 1.15);
    }
    if (scrollCue) {
      tl.to(scrollCue, { opacity: 1, y: 0, duration: 0.55, ease: "power2.out" }, 1.45);
    }
  };

  // Continuous camera push-forward on scroll (disabled under reduced motion)
  if (!reduced && heroContent) {
    const scrollTl = gsap.timeline({
      scrollTrigger: {
        trigger: "#hero-track",
        start: "top top",
        end: "bottom top",
        scrub: 0.65
      }
    });

    scrollTl.to(heroContent, {
      scale: 2.1,
      opacity: 0,
      transformOrigin: "50% 46%",
      ease: "power2.in"
    }, 0);

    if (heroAmbient) {
      scrollTl.to(heroAmbient, {
        scale: 1.85,
        opacity: 0.25,
        ease: "power1.in"
      }, 0);
    }
    if (scrollCue) {
      scrollTl.to(scrollCue, {
        opacity: 0,
        y: 16,
        duration: 0.18,
        ease: "power1.out"
      }, 0);
    }
  }

  let beatGlow = 0;
  const update = (dt: number, audio: AudioSample) => {
    if (audio.beat) beatGlow = 1;
    else beatGlow = Math.max(0, beatGlow - dt * 3.6);

    if (gBloom && hasPlayed) {
      const targetOpacity = 0.54 + audio.bass * 0.32 + beatGlow * 0.14;
      gBloom.style.opacity = targetOpacity.toFixed(3);
    }
    if (heroAmbient) {
      const s = 1 + audio.bass * 0.14 + beatGlow * 0.06;
      heroAmbient.style.opacity = (0.8 + audio.bass * 0.35).toFixed(3);
      if (reduced) heroAmbient.style.transform = `scale(${s.toFixed(3)})`;
    }
  };

  return { playWrite, update };
}
