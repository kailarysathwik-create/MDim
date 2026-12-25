import gsap from "gsap";
import type { EdgeGlowController } from "../core/edgeGlow";

interface AsciiBurstGlyph {
  ox: number;
  oy: number;
  oz: number;
  vx: number;
  vy: number;
  vz: number;
  ch: string;
  white: boolean;
}

const BURST_CHARS = "♪♫@#*+=:01";

function waitAssetsReady(): Promise<void> {
  const fontsReady = document.fonts?.ready ?? Promise.resolve();
  const logoImg = document.querySelector<HTMLImageElement>("#intro-logo img");
  const imgReady = logoImg
    ? (logoImg.complete
      ? Promise.resolve()
      : new Promise<void>((res) => {
          logoImg.addEventListener("load", () => res(), { once: true });
          logoImg.addEventListener("error", () => res(), { once: true });
        }))
    : Promise.resolve();
  const timeout = new Promise<void>((res) => window.setTimeout(res, 780));
  return Promise.race([Promise.all([fontsReady, imgReady]).then(() => undefined), timeout]);
}

/**
 * Heavy 3D ASCII intro reveal (<= 2.35s, skippable, plays cleanly on every visit unless reduced-motion):
 * 1. 9 red musical bars load tied to real fonts + original MDim logo decode.
 * 2. Bars slam into the glowing ORIGINAL MDim logo.
 * 3. Heavy 3D ASCII particle shockwave explodes outward toward the camera with a red ring to reveal the Hero.
 */
export async function runIntro(edgeGlow: EdgeGlowController, onReveal: () => void): Promise<void> {
  const overlay = document.getElementById("intro-overlay");
  const hudBrand = document.getElementById("hud-brand");
  const skipBtn = document.getElementById("skip-intro");
  const bars = Array.from(document.querySelectorAll<HTMLElement>(".intro-bar"));
  const logo = document.getElementById("intro-logo");
  const ring = document.getElementById("intro-ring");
  const asciiCanvas = document.getElementById("intro-ascii-canvas") as HTMLCanvasElement | null;

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const revealImmediately = () => {
    overlay?.classList.add("hidden");
    edgeGlow.setReveal(1);
    if (hudBrand) gsap.set(hudBrand, { opacity: 1, y: 0 });
    onReveal();
  };

  if (!overlay || reduced) {
    revealImmediately();
    return;
  }

  let finished = false;
  let barLoop: gsap.core.Tween | null = null;
  let mainTl: gsap.core.Timeline | null = null;
  let burstRaf = 0;

  // Prepare heavy 3D exploding ASCII particle field
  const ctx = asciiCanvas?.getContext("2d") ?? null;
  let w = window.innerWidth;
  let h = window.innerHeight;
  if (asciiCanvas && ctx) {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    asciiCanvas.width = Math.floor(w * dpr);
    asciiCanvas.height = Math.floor(h * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  const glyphs: AsciiBurstGlyph[] = [];
  for (let i = 0; i < 110; i++) {
    const angle = (i / 110) * Math.PI * 2 + (Math.random() - 0.5) * 0.25;
    const speed = 0.4 + Math.random() * 1.45;
    glyphs.push({
      ox: 0, oy: 0, oz: -1.4 + Math.random() * 0.6,
      vx: Math.cos(angle) * speed,
      vy: Math.sin(angle) * speed,
      vz: 2.0 + Math.random() * 2.2,
      ch: BURST_CHARS[i % BURST_CHARS.length],
      white: i % 3 === 0
    });
  }

  const finish = () => {
    if (finished) return;
    finished = true;
    cancelAnimationFrame(burstRaf);
    barLoop?.kill();
    mainTl?.kill();
    window.removeEventListener("keydown", onKey);
    overlay.removeEventListener("click", onOverlayClick);
    skipBtn?.removeEventListener("click", onSkipClick);
    revealImmediately();
  };

  const onKey = (e: KeyboardEvent) => {
    if (e.key === "Escape" || e.key === " ") {
      e.preventDefault();
      finish();
    }
  };
  const onSkipClick = (e: Event) => {
    e.stopPropagation();
    finish();
  };
  const onOverlayClick = () => finish();

  window.addEventListener("keydown", onKey);
  skipBtn?.addEventListener("click", onSkipClick);
  overlay.addEventListener("click", onOverlayClick);

  // Stage 1: rhythmic crimson musical bars loading
  gsap.set(bars, { scaleY: 0.22, opacity: 0.94 });
  barLoop = gsap.to(bars, {
    scaleY: (i: number) => 0.38 + (i % 3 === 1 ? 0.98 : i % 2 === 0 ? 0.68 : 0.46),
    duration: 0.25,
    stagger: { each: 0.045, from: "center", repeat: -1, yoyo: true },
    ease: "sine.inOut"
  });

  const startedAt = performance.now();
  await waitAssetsReady();
  const minLoaderMs = 680;
  const remaining = Math.max(0, minLoaderMs - (performance.now() - startedAt));
  if (remaining > 0 && !finished) {
    await new Promise<void>((res) => window.setTimeout(res, remaining));
  }
  if (finished) return;

  barLoop.kill();

  // Trigger heavy 3D ASCII shockwave animation
  let burstActive = false;
  let burstTime = 0;
  let lastT = performance.now();
  const drawAsciiShockwave = (now: number) => {
    if (finished || !ctx) return;
    const dt = Math.min(0.05, (now - lastT) / 1000);
    lastT = now;

    ctx.clearRect(0, 0, w, h);
    if (burstActive) {
      burstTime += dt;
      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      for (const g of glyphs) {
        const px = g.vx * burstTime * 0.9;
        const py = g.vy * burstTime * 0.9;
        const pz = g.oz + g.vz * burstTime;
        const persp = 1.6 / Math.max(0.18, 2.0 - pz);
        const sx = w * 0.5 + px * Math.min(w, h) * 0.5 * persp;
        const sy = h * 0.5 + py * Math.min(w, h) * 0.5 * persp;
        const fade = Math.max(0, 1 - burstTime * 1.15);
        if (fade <= 0.02 || sx < -40 || sx > w + 40 || sy < -40 || sy > h + 40) continue;

        ctx.font = `700 ${Math.min(44, Math.max(10, Math.round(13 * persp)))}px ui-monospace, "Cascadia Mono", Consolas, monospace`;
        ctx.fillStyle = g.white ? "#f3ede6" : "#ff1f35";
        ctx.shadowColor = "#ff1f35";
        ctx.shadowBlur = 12;
        ctx.globalAlpha = fade * 0.92;
        ctx.fillText(g.ch, sx, sy);
      }
      ctx.restore();
    }
    if (burstTime < 1.15) burstRaf = requestAnimationFrame(drawAsciiShockwave);
  };
  burstRaf = requestAnimationFrame(drawAsciiShockwave);

  const maxDim = Math.hypot(w, h);
  const ringScale = Math.ceil((maxDim / 96) * 1.25);
  const revealProxy = { v: 0 };
  let heroTriggered = false;

  mainTl = gsap.timeline({ onComplete: () => finish() });

  // Stage 2: bars converge into the glowing ORIGINAL MDim logo
  mainTl.to(bars, {
    x: (i: number) => (4 - i) * 15,
    scaleY: 1.4,
    scaleX: 0.6,
    opacity: 0,
    duration: 0.34,
    stagger: { each: 0.015, from: "edges" },
    ease: "power3.in"
  });

  if (logo) {
    mainTl.to(logo, {
      opacity: 1,
      scale: 1.1,
      duration: 0.34,
      ease: "back.out(1.9)",
      onStart: () => { burstActive = true; }
    }, "-=0.14");
    mainTl.to(logo, {
      scale: 1,
      filter: "brightness(1.4)",
      duration: 0.14,
      ease: "power2.out"
    });
    mainTl.to(logo, { filter: "brightness(1)", duration: 0.22, ease: "power2.out" });
  }

  // Stage 3: glowing crimson ring + 3D ASCII shockwave sweep outward into the Hero
  if (ring) {
    mainTl.set(ring, { opacity: 0.95, scale: 0.8 }, "-=0.12");
    mainTl.to(ring, { scale: ringScale, opacity: 0, duration: 0.72, ease: "power3.inOut" }, "<");
  }

  mainTl.to(revealProxy, {
    v: 1,
    duration: 0.66,
    ease: "power2.out",
    onUpdate: () => {
      edgeGlow.setReveal(revealProxy.v);
      if (!heroTriggered && revealProxy.v > 0.3) {
        heroTriggered = true;
        onReveal();
      }
    }
  }, "<+0.06");

  mainTl.to(overlay, { opacity: 0, duration: 0.44, ease: "power2.out" }, "<+0.26");

  if (hudBrand) {
    mainTl.to(hudBrand, { opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }, "<+0.1");
  }
}
