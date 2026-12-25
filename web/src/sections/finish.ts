import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { EdgeGlowController } from "../core/edgeGlow";

gsap.registerPlugin(ScrollTrigger);

/**
 * Dimension 06 — Finish.
 * Calm resting end-frame: ignited MDim logo, Sora headline, Download button showing "Coming soon"
 * (zero fake stats or reviews), GitHub repository link, and concise About-the-Dev note.
 */
export function mountFinish(edgeGlow: EdgeGlowController): void {
  const section = document.getElementById("finish-section");
  const items = Array.from(document.querySelectorAll<HTMLElement>(".finish-reveal"));
  if (!section) return;

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  if (reduced) {
    items.forEach((el) => {
      el.style.opacity = "1";
      el.style.transform = "none";
    });
    return;
  }

  gsap.set(items, { opacity: 0, y: 24 });

  ScrollTrigger.create({
    trigger: section,
    start: "top 72%",
    onEnter: () => {
      edgeGlow.setMoodScale(0.9);
      gsap.to(items, {
        opacity: 1,
        y: 0,
        duration: 0.75,
        stagger: 0.08,
        ease: "power3.out"
      });
    },
    onEnterBack: () => edgeGlow.setMoodScale(0.9)
  });

  // Gentle feedback when clicking the "Coming soon" download button
  const dlBtn = document.getElementById("coming-soon-btn");
  const note = document.getElementById("coming-soon-note");
  dlBtn?.addEventListener("click", () => {
    if (!note) return;
    note.classList.add("show");
    window.setTimeout(() => note.classList.remove("show"), 3200);
  });
}
