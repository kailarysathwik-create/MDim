import gsap from "gsap";
import type { AudioSample } from "../core/audio";

interface DevParticle {
  x: number;
  y: number;
  vx: number;
  vy: number;
  ch: string;
  phase: number;
  orbitR: number;
  angle: number;
  speed: number;
  white: boolean;
}

const DEV_GLYPHS = "SATHWIK♪♫*+#=:.";

/**
 * Brand-new cinematic & musical Dev Tile triggered when clicking "Sathwik" in the footer.
 * Features huge Bodoni Moda SATHWIK letter-rise + red beam reveal, ASCII particles floating
 * & orbiting around the name, musical bars pulse, and a soft optional Web Audio chime on open.
 */
export function mountDevTile(): { update: (dt: number, audio: AudioSample) => void } {
  const trigger = document.getElementById("sathwik-trigger");
  const modal = document.getElementById("dev-tile-modal");
  const closeBtn = document.getElementById("dev-tile-close");
  const backdrop = document.getElementById("dev-tile-backdrop");
  const canvas = document.getElementById("dev-particles-canvas") as HTMLCanvasElement | null;
  const letters = Array.from(document.querySelectorAll<HTMLElement>(".dev-char"));
  const beam = document.getElementById("dev-beam");
  const wipes = Array.from(document.querySelectorAll<HTMLElement>(".dev-wipe"));
  const bars = Array.from(document.querySelectorAll<HTMLElement>(".dev-eq-bar"));

  if (!trigger || !modal || !canvas) return { update: () => undefined };
  const ctx = canvas.getContext("2d");
  if (!ctx) return { update: () => undefined };

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  let open = false;
  let time = 0;
  let beatPulse = 0;
  let ptrX = -999;
  let ptrY = -999;
  let w = 0;
  let h = 0;

  const particles: DevParticle[] = [];
  for (let i = 0; i < 68; i++) {
    particles.push({
      x: 0,
      y: 0,
      vx: 0,
      vy: 0,
      ch: DEV_GLYPHS[i % DEV_GLYPHS.length],
      phase: Math.random() * Math.PI * 2,
      orbitR: 0.14 + Math.random() * 0.34,
      angle: Math.random() * Math.PI * 2,
      speed: (Math.random() > 0.5 ? 1 : -1) * (0.14 + Math.random() * 0.24),
      white: Math.random() > 0.52
    });
  }

  const resize = () => {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    w = window.innerWidth;
    h = window.innerHeight;
    canvas.width = Math.floor(w * dpr);
    canvas.height = Math.floor(h * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  };
  resize();
  window.addEventListener("resize", resize, { passive: true });
  modal.addEventListener("pointermove", (e) => {
    ptrX = e.clientX;
    ptrY = e.clientY;
  }, { passive: true });

  // Soft, delicate glass chord chime strictly on explicit user click
  const playOpenChime = () => {
    try {
      const AudioCtx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
      if (!AudioCtx) return;
      const ac = new AudioCtx();
      const now = ac.currentTime;
      const freqs = [220, 261.63, 329.63, 493.88]; // airy Am9 chord
      freqs.forEach((f, idx) => {
        const osc = ac.createOscillator();
        const gain = ac.createGain();
        osc.type = "sine";
        osc.frequency.setValueAtTime(f, now + idx * 0.055);
        gain.gain.setValueAtTime(0.0001, now + idx * 0.055);
        gain.gain.linearRampToValueAtTime(0.045, now + idx * 0.055 + 0.06);
        gain.gain.exponentialRampToValueAtTime(0.0001, now + idx * 0.055 + 1.45);
        osc.connect(gain);
        gain.connect(ac.destination);
        osc.start(now + idx * 0.055);
        osc.stop(now + idx * 0.055 + 1.5);
      });
      window.setTimeout(() => { void ac.close(); }, 1900);
    } catch {
      // Ignore if audio context is unavailable.
    }
  };

  const openModal = () => {
    if (open) return;
    open = true;
    modal.classList.add("open");
    modal.setAttribute("aria-hidden", "false");
    document.body.style.overflow = "hidden";
    playOpenChime();

    if (reduced) {
      gsap.set(letters, { yPercent: 0, opacity: 1, filter: "blur(0px)" });
      gsap.set(wipes, { opacity: 1, clipPath: "inset(0 0% 0 0)" });
      if (beam) gsap.set(beam, { scaleX: 1, opacity: 0.45 });
      return;
    }

    gsap.set(letters, { yPercent: 115, opacity: 0, filter: "blur(12px)" });
    gsap.set(wipes, { opacity: 0, clipPath: "inset(0 100% 0 0)" });
    if (beam) gsap.set(beam, { scaleX: 0, opacity: 0, transformOrigin: "left center" });

    const tl = gsap.timeline();
    tl.fromTo(modal, { opacity: 0 }, { opacity: 1, duration: 0.34, ease: "power2.out" }, 0);
    tl.to(letters, {
      yPercent: 0,
      opacity: 1,
      filter: "blur(0px)",
      duration: 0.85,
      stagger: { each: 0.055, from: "center" },
      ease: "expo.out",
      onComplete: () => {
        modal.querySelectorAll(".dev-mask").forEach((el) => el.classList.add("revealed"));
      }
    }, 0.12);
    if (beam) {
      tl.to(beam, { opacity: 1, duration: 0.08 }, 0.34);
      tl.to(beam, { scaleX: 1, duration: 0.72, ease: "power3.inOut" }, 0.34);
      tl.to(beam, { opacity: 0.38, duration: 0.5 }, ">");
    }
    tl.to(wipes, {
      opacity: 1,
      clipPath: "inset(0 0% 0 0)",
      duration: 0.65,
      stagger: 0.12,
      ease: "power3.out"
    }, 0.68);
    closeBtn?.focus({ preventScroll: true });
  };

  const closeModal = () => {
    if (!open) return;
    open = false;
    modal.querySelectorAll(".dev-mask").forEach((el) => el.classList.remove("revealed"));
    gsap.to(modal, {
      opacity: 0,
      duration: 0.28,
      ease: "power2.in",
      onComplete: () => {
        modal.classList.remove("open");
        modal.setAttribute("aria-hidden", "true");
        document.body.style.overflow = "";
        trigger.focus({ preventScroll: true });
      }
    });
  };

  trigger.addEventListener("click", openModal);
  closeBtn?.addEventListener("click", closeModal);
  backdrop?.addEventListener("click", closeModal);
  window.addEventListener("keydown", (e) => {
    if (open && e.key === "Escape") closeModal();
  });

  return {
    update: (dt: number, audio: AudioSample) => {
      if (!open) return;
      time += dt;
      if (audio.beat) beatPulse = 1;
      else beatPulse = Math.max(0, beatPulse - dt * 4.5);

      ctx.clearRect(0, 0, w, h);

      // Orbiting ASCII music particles framing the huge SATHWIK name without blocking bio text
      const cx = w * 0.5;
      const cy = h * 0.44;
      const rx = Math.min(w * 0.46, 580);
      const ry = Math.min(h * 0.34, 290);

      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";

      for (let i = 0; i < particles.length; i++) {
        const p = particles[i];
        if (!reduced) p.angle += p.speed * dt * (1 + audio.bass * 0.9 + beatPulse * 0.6);
        const bob = Math.sin(time * 1.4 + p.phase) * 14;
        let px = cx + Math.cos(p.angle) * (rx * (0.78 + p.orbitR * 1.15));
        let py = cy + Math.sin(p.angle) * (ry * (0.78 + p.orbitR * 1.1)) + bob;

        if (!reduced && ptrX > 0) {
          const dx = px - ptrX;
          const dy = py - ptrY;
          const d = Math.hypot(dx, dy);
          if (d < 130 && d > 1) {
            const push = (1 - d / 130) * 34;
            px += (dx / d) * push;
            py += (dy / d) * push;
          }
        }

        const twinkle = 0.45 + 0.55 * Math.sin(time * 2.8 + p.phase);
        const distCenter = Math.hypot((px - cx) / 280, (py - (cy + 95)) / 120);
        const clearBio = Math.max(0.16, Math.min(1, (distCenter - 0.55) / 0.65));
        const size = p.ch === "♪" || p.ch === "♫" ? 16 : 12;
        ctx.font = `${twinkle > 0.8 ? 700 : 500} ${size}px ui-monospace, "Cascadia Mono", Consolas, monospace`;
        ctx.fillStyle = p.white && twinkle > 0.68 ? "#f3ede6" : "#ff1f35";
        ctx.shadowColor = "#ff1f35";
        ctx.shadowBlur = twinkle > 0.72 ? 12 : 4;
        ctx.globalAlpha = (0.24 + twinkle * 0.62) * clearBio;
        ctx.fillText(p.ch, px, py);
      }
      ctx.restore();

      // Gentle rhythmic bars below name
      bars.forEach((b, i) => {
        const base = 0.28 + 0.52 * Math.abs(Math.sin(time * 2.6 + i * 0.55));
        const lvl = Math.min(1.2, base * (0.72 + audio.bass * 0.85 + beatPulse * 0.4));
        b.style.transform = `scaleY(${lvl.toFixed(3)})`;
      });
    }
  };
}
