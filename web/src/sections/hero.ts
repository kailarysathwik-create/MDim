import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";
import type { AsciiMusicNote } from "./asciiMusicNote";

gsap.registerPlugin(ScrollTrigger);

export interface HeroController {
  playReveal: () => void;
  update: (dt: number, audio: AudioSample) => void;
}

/**
 * Editorial Bodoni Moda Hero reveal sequence:
 * 1. Masked letter rise with subtle optical blur (every beat leaves / a light in the dark).
 * 2. Crisp crimson beam sweeps horizontally across the headline.
 * 3. Side wipe reveals eyebrow, body subtitle, and CTAs cleanly.
 */
export function mountHero(asciiNote: AsciiMusicNote): HeroController {
  const letters = Array.from(document.querySelectorAll<HTMLElement>("#hero-headline .hero-char"));
  const beam = document.getElementById("hero-red-beam");
  const wipeEls = Array.from(document.querySelectorAll<HTMLElement>(".hero-wipe"));
  const heroContent = document.getElementById("hero-content");
  const heroAmbient = document.getElementById("hero-ambient");
  const scrollCue = document.getElementById("scroll-cue");

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  let hasPlayed = reduced;
  let beatGlow = 0;

  if (reduced) {
    letters.forEach((el) => {
      el.style.opacity = "1";
      el.style.transform = "none";
      el.style.filter = "none";
    });
    wipeEls.forEach((el) => {
      el.style.opacity = "1";
      el.style.clipPath = "inset(0 0% 0 0)";
    });
    if (scrollCue) scrollCue.style.opacity = "1";
    asciiNote.setReveal(1);
  } else {
    gsap.set(letters, { yPercent: 112, opacity: 0, filter: "blur(10px)" });
    gsap.set(wipeEls, { opacity: 0, clipPath: "inset(0 100% 0 0)" });
    if (beam) gsap.set(beam, { scaleX: 0, transformOrigin: "left center", opacity: 0 });
    if (scrollCue) gsap.set(scrollCue, { opacity: 0, y: 12 });
  }

  const playReveal = () => {
    if (hasPlayed) return;
    hasPlayed = true;
    asciiNote.setReveal(1);

    const tl = gsap.timeline();

    // 1. Masked letter rise with optical blur clearing into razor-sharp Bodoni Moda
    tl.to(letters, {
      yPercent: 0,
      opacity: 1,
      filter: "blur(0px)",
      duration: 0.78,
      stagger: { each: 0.024, from: "start" },
      ease: "expo.out",
      onComplete: () => {
        document.querySelectorAll(".hero-line").forEach((el) => el.classList.add("revealed"));
      }
    }, 0.05);

    // 2. Red laser beam sweeps across the headline
    if (beam) {
      tl.to(beam, { opacity: 1, duration: 0.1 }, 0.36);
      tl.to(beam, {
        scaleX: 1,
        duration: 0.72,
        ease: "power3.inOut"
      }, 0.36);
      tl.to(beam, {
        opacity: 0.28,
        duration: 0.55,
        ease: "power2.out"
      }, ">-0.06");
    }

    // 3. Side wipe reveals eyebrow, subtitle, and CTAs one by one
    tl.to(wipeEls, {
      opacity: 1,
      clipPath: "inset(0 0% 0 0)",
      duration: 0.68,
      stagger: 0.12,
      ease: "power3.out"
    }, 0.76);

    if (scrollCue) {
      tl.to(scrollCue, { opacity: 1, y: 0, duration: 0.5, ease: "power2.out" }, 1.25);
    }
  };

  if (!reduced && heroContent) {
    const scrollTl = gsap.timeline({
      scrollTrigger: {
        trigger: "#hero-track",
        start: "top top",
        end: "bottom top",
        scrub: 0.6,
        onUpdate: (self) => {
          // Keep the 3D ASCII music note gently dimmed when scrolling deep into other sections
          asciiNote.setScrollFade(1 - self.progress * 0.55);
        }
      }
    });

    scrollTl.to(heroContent, {
      scale: 1.55,
      opacity: 0,
      transformOrigin: "50% 48%",
      ease: "power2.in"
    }, 0);

    if (heroAmbient) {
      scrollTl.to(heroAmbient, { scale: 1.7, opacity: 0.2, ease: "power1.in" }, 0);
    }
    if (scrollCue) {
      scrollTl.to(scrollCue, { opacity: 0, y: 14, duration: 0.16, ease: "power1.out" }, 0);
    }
  }

  return {
    playReveal,
    update: (dt: number, audio: AudioSample) => {
      if (audio.beat) beatGlow = 1;
      else beatGlow = Math.max(0, beatGlow - dt * 3.8);

      if (heroAmbient) {
        const op = 0.75 + audio.bass * 0.35 + beatGlow * 0.18;
        heroAmbient.style.opacity = Math.min(1, op).toFixed(3);
      }
      if (beam && hasPlayed && audio.playing) {
        beam.style.opacity = (0.28 + audio.bass * 0.45 + beatGlow * 0.25).toFixed(3);
      }
    }
  };
}
