import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import Lenis from "lenis";
import "./styles/tokens.css";
import "./styles/base.css";
import { DemoAudioEngine } from "./core/audio";
import { CursorTrail } from "./core/cursorTrail";
import { EdgeGlowController } from "./core/edgeGlow";
import { mountAsciiCel } from "./sections/asciiCel";
import { AsciiMusicNote } from "./sections/asciiMusicNote";
import { mountAsciiVisualizerSection } from "./sections/asciiVisualizerSection";
import { mountEffectsPreviewSection } from "./sections/effectsPreviewSection";
import { mountDevTile } from "./sections/devTile";
import { mountFinish } from "./sections/finish";
import { mountHero } from "./sections/hero";
import { runIntro } from "./sections/intro";
import { mountLyrics } from "./sections/lyrics";
import { mountNightMode } from "./sections/nightMode";
import type { FisheyeObjectsController } from "./sections/fisheyeObjects";

gsap.registerPlugin(ScrollTrigger);

function splitMaskedChars(selector: string, charClass: string, accentWords: string[] = []): void {
  document.querySelectorAll<HTMLElement>(selector).forEach((lineEl) => {
    const text = lineEl.dataset.splitLine ?? lineEl.dataset.finishSplit ?? "";
    if (!text) return;
    lineEl.innerHTML = "";
    const words = text.split(" ");
    words.forEach((word, wi) => {
      const isAccent = accentWords.includes(word.toLowerCase());
      for (const ch of word) {
        const span = document.createElement("span");
        span.className = isAccent ? `${charClass} ${charClass}-accent` : charClass;
        span.textContent = ch;
        lineEl.appendChild(span);
      }
      if (wi < words.length - 1) {
        const sp = document.createElement("span");
        sp.className = `${charClass} ${charClass}-space`;
        sp.innerHTML = "&nbsp;";
        lineEl.appendChild(sp);
      }
    });
  });
}

function boot(): void {
  // Split Hero and Finish headlines into crisp masked spans for letter-rise + blur choreography
  splitMaskedChars("[data-split-line]", "hero-char", ["light", "dark"]);
  splitMaskedChars("[data-finish-split]", "finish-char", ["see."]);

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

  let lenis: Lenis | null = null;
  if (!reduced) {
    lenis = new Lenis({ lerp: 0.085, smoothWheel: true });
    lenis.on("scroll", ScrollTrigger.update);
    gsap.ticker.add((time) => { lenis?.raf(time * 1000); });
    gsap.ticker.lagSmoothing(0);
  }

  const railFill = document.getElementById("journey-rail-fill");
  if (railFill) {
    ScrollTrigger.create({
      start: 0,
      end: "max",
      onUpdate: (self) => {
        railFill.style.transform = `scaleX(${self.progress.toFixed(4)})`;
      }
    });
  }

  const audio = new DemoAudioEngine();
  const edgeGlow = new EdgeGlowController("edge-glow-canvas");
  const asciiNote = new AsciiMusicNote("ascii-note-canvas");
  const cursorTrail = new CursorTrail("cursor-trail-canvas");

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

  const hero = mountHero(asciiNote);
  const lyrics = mountLyrics();
  const asciiCel = mountAsciiCel();
  const asciiVisualizer = mountAsciiVisualizerSection();
  const effectsPreview = mountEffectsPreviewSection();
  const nightMode = mountNightMode(edgeGlow);
  const devTile = mountDevTile();
  mountFinish(edgeGlow);

  // Lazy-load Three.js + monochrome red GLSL fisheye tunnel
  let fisheyeCtrl: FisheyeObjectsController | null = null;
  let fisheyeLoading = false;
  const objectsTrack = document.getElementById("objects-track");
  if (objectsTrack) {
    const loadFisheye = () => {
      if (fisheyeLoading || fisheyeCtrl) return;
      fisheyeLoading = true;
      import("./sections/fisheyeObjects")
        .then((mod) => {
          fisheyeCtrl = mod.mountFisheyeObjects();
          ScrollTrigger.refresh();
        })
        .catch(() => { fisheyeLoading = false; });
    };

    const lazyObserver = new IntersectionObserver(
      (entries) => {
        if (entries.some((e) => e.isIntersecting)) {
          loadFisheye();
          lazyObserver.disconnect();
        }
      },
      { rootMargin: "900px 0px" }
    );
    lazyObserver.observe(objectsTrack);
  }

  // Intro -> Hero + 3D ASCII note handoff
  void runIntro(edgeGlow, () => hero.playReveal());

  let last = performance.now();
  const frame = (now: number) => {
    const dt = Math.min(0.05, Math.max(0.001, (now - last) / 1000));
    last = now;

    const sample = audio.sample();
    edgeGlow.render(dt, sample);
    asciiNote.render(dt, sample);
    cursorTrail.render(dt);
    hero.update(dt, sample);
    lyrics.update(dt, sample);
    asciiCel.update(dt, sample);
    asciiVisualizer.update(dt, sample);
    effectsPreview.update(dt, sample);
    fisheyeCtrl?.update(dt, sample);
    nightMode.update(dt, sample);
    devTile.update(dt, sample);

    requestAnimationFrame(frame);
  };
  requestAnimationFrame(frame);
}

boot();
