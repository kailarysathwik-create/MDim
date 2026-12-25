import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import Lenis from "lenis";
import "./styles/tokens.css";
import "./styles/base.css";
import { DemoAudioEngine } from "./core/audio";
import { CursorTrail } from "./core/cursorTrail";
import { EdgeGlowController } from "./core/edgeGlow";
import { mountColorPicker } from "./core/theme";
import { mountHero } from "./sections/hero";
import { runIntro } from "./sections/intro";

gsap.registerPlugin(ScrollTrigger);

function boot(): void {
  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  // Smooth scroll inertia synced with GSAP ticker
  let lenis: Lenis | null = null;
  if (!reduced) {
    lenis = new Lenis({
      lerp: 0.085,
      smoothWheel: true
    });
    lenis.on("scroll", ScrollTrigger.update);
    gsap.ticker.add((time) => {
      lenis?.raf(time * 1000);
    });
    gsap.ticker.lagSmoothing(0);
  }

  // Core systems
  const audio = new DemoAudioEngine();
  const edgeGlow = new EdgeGlowController("edge-glow-canvas");
  const cursorTrail = new CursorTrail("cursor-trail-canvas");
  mountColorPicker("color-trigger", "color-popover");

  // Wire both "Play the demo" buttons to the single audio engine
  const demoBtn = document.getElementById("demo-btn");
  const demoLabel = document.getElementById("demo-label");
  const heroDemoBtn = document.getElementById("hero-demo-btn");
  const heroDemoLabel = document.getElementById("hero-demo-label");

  const syncDemoUi = (playing: boolean) => {
    const label = playing ? "Pause demo" : "Play the demo";
    demoBtn?.classList.toggle("active", playing);
    demoBtn?.setAttribute("aria-pressed", String(playing));
    if (demoLabel) demoLabel.textContent = label;
    if (heroDemoLabel) heroDemoLabel.textContent = label;
  };

  const handleDemoToggle = async () => {
    const playing = await audio.toggle();
    syncDemoUi(playing);
  };
  demoBtn?.addEventListener("click", () => { void handleDemoToggle(); });
  heroDemoBtn?.addEventListener("click", () => { void handleDemoToggle(); });

  // Mount Hero & trigger Intro -> Hero handoff
  const hero = mountHero();
  void runIntro(edgeGlow, () => hero.playWrite());

  // Unified 60fps render loop
  let last = performance.now();
  const frame = (now: number) => {
    const dt = Math.min(0.05, Math.max(0.001, (now - last) / 1000));
    last = now;

    const sample = audio.sample();
    edgeGlow.render(dt, sample);
    cursorTrail.render(dt);
    hero.update(dt, sample);

    requestAnimationFrame(frame);
  };
  requestAnimationFrame(frame);
}

boot();
