import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { EdgeGlowController } from "../core/edgeGlow";

gsap.registerPlugin(ScrollTrigger);

/**
 * Dimension 06 — Finish.
 * One-time element-by-element masked reveal with red beam accent,
 * "Coming soon" download CTA (zero fake stats), and clickable "Sathwik" footer trigger.
 */
export function mountFinish(edgeGlow: EdgeGlowController): void {
  const section = document.getElementById("finish-section");
  const chars = Array.from(document.querySelectorAll<HTMLElement>(".finish-char"));
  const beam = document.getElementById("finish-beam");
  const items = Array.from(document.querySelectorAll<HTMLElement>(".finish-reveal"));
  if (!section) return;

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  if (reduced) {
    chars.forEach((el) => { el.style.opacity = "1"; el.style.transform = "none"; el.style.filter = "none"; });
    items.forEach((el) => { el.style.opacity = "1"; el.style.clipPath = "inset(0 0% 0 0)"; });
    if (beam) gsap.set(beam, { scaleX: 1, opacity: 0.35 });
  } else {
    gsap.set(chars, { yPercent: 112, opacity: 0, filter: "blur(8px)" });
    gsap.set(items, { opacity: 0, clipPath: "inset(0 100% 0 0)" });
    if (beam) gsap.set(beam, { scaleX: 0, opacity: 0, transformOrigin: "left center" });

    ScrollTrigger.create({
      trigger: section,
      start: "top 70%",
      once: true,
      onEnter: () => {
        edgeGlow.setMoodScale(0.9);
        const tl = gsap.timeline();
        tl.to(items.slice(0, 2), {
          opacity: 1,
          clipPath: "inset(0 0% 0 0)",
          duration: 0.62,
          stagger: 0.14,
          ease: "power3.out",
          onComplete: () => {
            items.slice(0, 2).forEach((el) => { el.style.clipPath = "none"; });
          }
        }, 0);
        tl.to(chars, {
          yPercent: 0,
          opacity: 1,
          filter: "blur(0px)",
          duration: 0.72,
          stagger: 0.025,
          ease: "expo.out"
        }, 0.14);
        if (beam) {
          tl.to(beam, { opacity: 1, duration: 0.08 }, 0.38);
          tl.to(beam, { scaleX: 1, duration: 0.66, ease: "power3.inOut" }, 0.38);
          tl.to(beam, { opacity: 0.32, duration: 0.45 }, ">");
        }
        tl.to(items.slice(2), {
          opacity: 1,
          clipPath: "inset(0 0% 0 0)",
          duration: 0.64,
          stagger: 0.11,
          ease: "power3.out",
          onComplete: () => {
            items.slice(2).forEach((el) => { el.style.clipPath = "none"; });
          }
        }, 0.56);
      }
    });
  }

  const dlBtn = document.getElementById("coming-soon-btn");
  const note = document.getElementById("coming-soon-note");
  dlBtn?.addEventListener("click", () => {
    if (!note) return;
    note.classList.add("show");
    window.setTimeout(() => note.classList.remove("show"), 3200);
  });
}
