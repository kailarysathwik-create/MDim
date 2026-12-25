import gsap from "gsap";
import type { EdgeGlowController } from "../core/edgeGlow";

const INTRO_SESSION_KEY = "mdim_intro_seen_v1";

function shouldPlayIntro(): boolean {
  if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) return false;
  const params = new URLSearchParams(window.location.search);
  if (params.get("intro") === "1") return true;
  try {
    return window.sessionStorage.getItem(INTRO_SESSION_KEY) !== "1";
  } catch {
    return true;
  }
}

function markIntroSeen(): void {
  try {
    window.sessionStorage.setItem(INTRO_SESSION_KEY, "1");
  } catch {
    // Ignore storage restriction errors.
  }
}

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

  // Cap real wait at 850ms so intro always finishes under 2.5s.
  const timeout = new Promise<void>((res) => window.setTimeout(res, 850));
  return Promise.race([Promise.all([fontsReady, imgReady]).then(() => undefined), timeout]);
}

/**
 * Intro sequence (<= 2.35s, skippable, once per session):
 * 1. 9 musical bars rise and fall tied to real asset loading.
 * 2. Bars merge into the MDim logo, igniting a cyan/magenta neon pulse.
 * 3. A glowing ring expands to the viewport edges, turning into the live edge glow and revealing the Hero.
 */
export async function runIntro(edgeGlow: EdgeGlowController, onReveal: () => void): Promise<void> {
  const overlay = document.getElementById("intro-overlay");
  const hudBrand = document.getElementById("hud-brand");
  const skipBtn = document.getElementById("skip-intro");
  const bars = Array.from(document.querySelectorAll<HTMLElement>(".intro-bar"));
  const logo = document.getElementById("intro-logo");
  const ring = document.getElementById("intro-ring");

  const revealImmediately = () => {
    overlay?.classList.add("hidden");
    edgeGlow.setReveal(1);
    if (hudBrand) {
      gsap.set(hudBrand, { opacity: 1, y: 0 });
    }
    onReveal();
  };

  if (!overlay || !shouldPlayIntro()) {
    revealImmediately();
    return;
  }

  let finished = false;
  let barLoop: gsap.core.Tween | null = null;
  let mainTl: gsap.core.Timeline | null = null;

  const finish = () => {
    if (finished) return;
    finished = true;
    markIntroSeen();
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

  // Stage 1: rhythmic bar wave tied to real font + logo load
  gsap.set(bars, { scaleY: 0.25, opacity: 0.9 });
  barLoop = gsap.to(bars, {
    scaleY: (i: number) => 0.35 + ((i % 3 === 1 ? 0.95 : i % 2 === 0 ? 0.65 : 0.45)),
    duration: 0.28,
    stagger: { each: 0.05, from: "center", repeat: -1, yoyo: true },
    ease: "sine.inOut"
  });

  const startedAt = performance.now();
  await waitAssetsReady();
  const minLoaderMs = 620;
  const remaining = Math.max(0, minLoaderMs - (performance.now() - startedAt));
  if (remaining > 0 && !finished) {
    await new Promise<void>((res) => window.setTimeout(res, remaining));
  }
  if (finished) return;

  barLoop.kill();

  // Calculate max viewport diagonal scale so the expanding ring sweeps past all four edges.
  const maxDim = Math.hypot(window.innerWidth, window.innerHeight);
  const ringScale = Math.ceil((maxDim / 96) * 1.25);
  const revealProxy = { v: 0 };
  let heroTriggered = false;

  mainTl = gsap.timeline({
    onComplete: () => finish()
  });

  // Stage 2: bars accelerate inward and merge into the logo with red neon ignition (0.62s)
  mainTl.to(bars, {
    x: (i: number) => (4 - i) * 15,
    scaleY: 1.35,
    scaleX: 0.6,
    opacity: 0,
    duration: 0.36,
    stagger: { each: 0.015, from: "edges" },
    ease: "power3.in"
  });

  if (logo) {
    mainTl.to(logo, {
      opacity: 1,
      scale: 1.06,
      duration: 0.34,
      ease: "back.out(1.7)"
    }, "-=0.14");

    mainTl.to(logo, {
      scale: 1,
      filter: "brightness(1.45)",
      duration: 0.14,
      ease: "power2.out"
    });
    mainTl.to(logo, {
      filter: "brightness(1)",
      duration: 0.22,
      ease: "power2.out"
    });
  }

  // Stage 3: glow ring expands outward to screen edges and reveals hero (0.72s)
  if (ring) {
    mainTl.set(ring, { opacity: 0.95, scale: 0.8 }, "-=0.12");
    mainTl.to(ring, {
      scale: ringScale,
      opacity: 0,
      duration: 0.72,
      ease: "power3.inOut"
    }, "<");
  }

  mainTl.to(revealProxy, {
    v: 1,
    duration: 0.64,
    ease: "power2.out",
    onUpdate: () => {
      edgeGlow.setReveal(revealProxy.v);
      if (!heroTriggered && revealProxy.v > 0.35) {
        heroTriggered = true;
        onReveal();
      }
    }
  }, "<+0.06");

  mainTl.to(overlay, {
    opacity: 0,
    duration: 0.42,
    ease: "power2.out"
  }, "<+0.26");

  if (hudBrand) {
    mainTl.to(hudBrand, {
      opacity: 1,
      y: 0,
      duration: 0.45,
      ease: "power3.out"
    }, "<+0.1");
  }
}
