import gsap from "gsap";
import type { AudioSample } from "../core/audio";

interface DevParticle {
  ch: string;
  phase: number;
  orbitR: number;
  angle: number;
  speed: number;
  white: boolean;
}

const DEV_GLYPHS = "SATHWIK♪♫*+#=:.";

/**
 * Reworked Developer 3D Tilt Tile (from user's Developer3DTile spec),
 * styled strictly in MDim's Noir Red theme (#060404 / #ff1f35 / #f3ede6, Bodoni Moda + Manrope).
 * Features ±14deg 3D perspective tilt, dynamic crimson shine beam, translateZ depth pop,
 * orbiting ASCII music particles, miniature red equalizer bars, and a soft Am9 click chime.
 */
export function mountDevTile(): { update: (dt: number, audio: AudioSample) => void } {
  const trigger = document.getElementById("sathwik-trigger");
  const modal = document.getElementById("dev-tile-modal");
  const closeBtn = document.getElementById("dev-tile-close");
  const backdrop = document.getElementById("dev-tile-backdrop");
  const canvas = document.getElementById("dev-particles-canvas") as HTMLCanvasElement | null;
  const tiltWrap = document.getElementById("dev-card-perspective");
  const tiltCard = document.getElementById("dev-card-3d");
  const shineEl = document.getElementById("dev-card-shine");
  const bars = Array.from(document.querySelectorAll<HTMLElement>(".dev-eq-bar"));
  const reveals = Array.from(document.querySelectorAll<HTMLElement>(".dev-reveal"));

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
  for (let i = 0; i < 64; i++) {
    particles.push({
      ch: DEV_GLYPHS[i % DEV_GLYPHS.length],
      phase: Math.random() * Math.PI * 2,
      orbitR: 0.16 + Math.random() * 0.34,
      angle: Math.random() * Math.PI * 2,
      speed: (Math.random() > 0.5 ? 1 : -1) * (0.14 + Math.random() * 0.22),
      white: Math.random() > 0.5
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

  // Interactive 3D tilt + specular crimson shine reflecting mouse / touch position
  const applyTilt = (clientX: number, clientY: number) => {
    if (!tiltWrap || !tiltCard || reduced) return;
    const rect = tiltWrap.getBoundingClientRect();
    const x = clientX - rect.left;
    const y = clientY - rect.top;
    const rx = ((y - rect.height * 0.5) / (rect.height * 0.5)) * -14;
    const ry = ((x - rect.width * 0.5) / (rect.width * 0.5)) * 14;
    const sx = (x / rect.width) * 100;
    const sy = (y / rect.height) * 100;

    tiltCard.classList.add("tilting");
    tiltCard.style.transform = `rotateX(${rx.toFixed(2)}deg) rotateY(${ry.toFixed(2)}deg) scale3d(1.02, 1.02, 1)`;
    if (shineEl) {
      shineEl.style.opacity = "1";
      shineEl.style.background = `radial-gradient(circle at ${sx.toFixed(1)}% ${sy.toFixed(1)}%, rgba(255, 31, 53, 0.28) 0%, rgba(243, 237, 230, 0.06) 24%, transparent 65%)`;
    }
  };
  const resetTilt = () => {
    if (!tiltCard) return;
    tiltCard.classList.remove("tilting");
    tiltCard.style.transform = "rotateX(0deg) rotateY(0deg) scale3d(1, 1, 1)";
    if (shineEl) shineEl.style.opacity = "0.38";
  };

  tiltWrap?.addEventListener("pointermove", (e) => applyTilt(e.clientX, e.clientY));
  tiltWrap?.addEventListener("pointerleave", resetTilt);
  tiltWrap?.addEventListener("touchmove", (e) => {
    if (e.touches[0]) applyTilt(e.touches[0].clientX, e.touches[0].clientY);
  }, { passive: true });
  tiltWrap?.addEventListener("touchend", resetTilt);

  // Soft delicate musical glass chime strictly on user click
  const playOpenChime = () => {
    try {
      const AudioCtx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
      if (!AudioCtx) return;
      const ac = new AudioCtx();
      const now = ac.currentTime;
      [220, 261.63, 329.63, 493.88].forEach((f, idx) => {
        const osc = ac.createOscillator();
        const gain = ac.createGain();
        osc.type = "sine";
        osc.frequency.setValueAtTime(f, now + idx * 0.05);
        gain.gain.setValueAtTime(0.0001, now + idx * 0.05);
        gain.gain.linearRampToValueAtTime(0.042, now + idx * 0.05 + 0.055);
        gain.gain.exponentialRampToValueAtTime(0.0001, now + idx * 0.05 + 1.4);
        osc.connect(gain);
        gain.connect(ac.destination);
        osc.start(now + idx * 0.05);
        osc.stop(now + idx * 0.05 + 1.45);
      });
      window.setTimeout(() => { void ac.close(); }, 1800);
    } catch {
      // Ignore if audio context unavailable.
    }
  };

  const openModal = () => {
    if (open) return;
    open = true;
    modal.classList.add("open");
    modal.setAttribute("aria-hidden", "false");
    document.body.style.overflow = "hidden";
    resetTilt();
    playOpenChime();

    if (reduced) {
      gsap.set(modal, { opacity: 1 });
      gsap.set(reveals, { opacity: 1, y: 0, filter: "blur(0px)" });
      return;
    }

    gsap.set(reveals, { opacity: 0, y: 18, filter: "blur(8px)" });
    const tl = gsap.timeline();
    tl.fromTo(modal, { opacity: 0 }, { opacity: 1, duration: 0.32, ease: "power2.out" }, 0);
    tl.to(reveals, {
      opacity: 1,
      y: 0,
      filter: "blur(0px)",
      duration: 0.65,
      stagger: 0.08,
      ease: "expo.out"
    }, 0.12);
    closeBtn?.focus({ preventScroll: true });
  };

  const closeModal = () => {
    if (!open) return;
    open = false;
    gsap.to(modal, {
      opacity: 0,
      duration: 0.25,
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

  // Fallback avatar handler if /me.png isn't uploaded yet (handles already-failed cached loads too)
  const avatarImg = document.getElementById("dev-avatar-img") as HTMLImageElement | null;
  const avatarFallback = document.getElementById("dev-avatar-fallback");
  const showFallback = () => {
    if (avatarImg) avatarImg.style.display = "none";
    if (avatarFallback) avatarFallback.style.display = "grid";
  };
  if (avatarImg && avatarFallback) {
    if (avatarImg.complete && avatarImg.naturalWidth === 0) {
      showFallback();
    } else {
      avatarImg.addEventListener("error", showFallback, { once: true });
    }
  }

  return {
    update: (dt: number, audio: AudioSample) => {
      if (!open) return;
      time += dt;
      if (audio.beat) beatPulse = 1;
      else beatPulse = Math.max(0, beatPulse - dt * 4.5);

      ctx.clearRect(0, 0, w, h);

      // Orbiting ASCII music particles framing the 3D card
      const cx = w * 0.5;
      const cy = h * 0.5;
      const rx = Math.min(w * 0.46, 560);
      const ry = Math.min(h * 0.36, 300);

      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      for (let i = 0; i < particles.length; i++) {
        const p = particles[i];
        if (!reduced) p.angle += p.speed * dt * (1 + audio.bass * 0.8 + beatPulse * 0.6);
        let px = cx + Math.cos(p.angle) * (rx * (0.82 + p.orbitR * 1.1));
        let py = cy + Math.sin(p.angle) * (ry * (0.82 + p.orbitR * 1.1)) + Math.sin(time * 1.3 + p.phase) * 12;

        if (!reduced && ptrX > 0) {
          const dx = px - ptrX;
          const dy = py - ptrY;
          const d = Math.hypot(dx, dy);
          if (d < 120 && d > 1) {
            px += (dx / d) * (1 - d / 120) * 28;
            py += (dy / d) * (1 - d / 120) * 28;
          }
        }

        const twinkle = 0.45 + 0.55 * Math.sin(time * 2.8 + p.phase);
        const size = p.ch === "♪" || p.ch === "♫" ? 16 : 12;
        ctx.font = `${twinkle > 0.8 ? 700 : 500} ${size}px ui-monospace, "Cascadia Mono", Consolas, monospace`;
        ctx.fillStyle = p.white && twinkle > 0.68 ? "#f3ede6" : "#ff1f35";
        ctx.shadowColor = "#ff1f35";
        ctx.shadowBlur = twinkle > 0.72 ? 12 : 4;
        ctx.globalAlpha = 0.25 + twinkle * 0.58;
        ctx.fillText(p.ch, px, py);
      }
      ctx.restore();

      bars.forEach((b, i) => {
        const base = 0.28 + 0.52 * Math.abs(Math.sin(time * 2.6 + i * 0.55));
        b.style.transform = `scaleY(${Math.min(1.2, base * (0.72 + audio.bass * 0.85 + beatPulse * 0.4)).toFixed(3)})`;
      });
    }
  };
}
