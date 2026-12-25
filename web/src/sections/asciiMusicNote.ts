import type { AudioSample } from "../core/audio";

interface NoteParticle {
  bx: number; // base 3D coordinates centered at (0,0,0)
  by: number;
  bz: number;
  ox: number; // interactive spring displacement (2D screen px)
  oy: number;
  vx: number;
  vy: number;
  ch: string;
  tier: "core" | "rim" | "shade";
  glitterPhase: number;
  size: number;
}

interface BurstSpark {
  x: number;
  y: number;
  vx: number;
  vy: number;
  life: number;
  size: number;
  white: boolean;
}

const ASCII_CORE = "@#%*";
const ASCII_RIM = "♪*+";
const ASCII_SHADE = "=:-.";

/**
 * Interactive 3D ASCII music note sculpted half off the left viewport edge.
 * Uses pure black / crimson (#ff1f35) / off-white (#f3ede6) with red atmospheric haze,
 * subtle particle glow, twinkling glitter sparks, and spring-return pointer repulsion.
 */
export class AsciiMusicNote {
  private readonly canvas: HTMLCanvasElement;
  private readonly ctx: CanvasRenderingContext2D;
  private readonly particles: NoteParticle[] = [];
  private readonly bursts: BurstSpark[] = [];
  private readonly reduced: boolean;

  private w = 0;
  private h = 0;
  private time = 0;
  private pointerX = -9999;
  private pointerY = -9999;
  private tiltX = 0;
  private tiltY = 0;
  private beatPulse = 0;
  private scrollFade = 1;
  private reveal = 0;

  constructor(canvasId: string) {
    this.canvas = document.getElementById(canvasId) as HTMLCanvasElement;
    const context = this.canvas.getContext("2d");
    if (!context) throw new Error("2D canvas unavailable");
    this.ctx = context;

    this.reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    this.buildGeometry();
    this.resize();

    window.addEventListener("resize", () => this.resize(), { passive: true });
    window.addEventListener("pointermove", (e) => {
      this.pointerX = e.clientX;
      this.pointerY = e.clientY;
    }, { passive: true });
    window.addEventListener("pointerleave", () => {
      this.pointerX = -9999;
      this.pointerY = -9999;
    }, { passive: true });
    window.addEventListener("pointerdown", (e) => {
      if (e.clientX < this.w * 0.48 && !this.reduced) {
        this.emitBurst(e.clientX, e.clientY, 22);
      }
    }, { passive: true });
  }

  public setReveal(v: number): void {
    this.reveal = Math.max(0, Math.min(1, v));
  }

  public setScrollFade(v: number): void {
    this.scrollFade = Math.max(0.18, Math.min(1, v));
  }

  private resize(): void {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    this.w = window.innerWidth;
    this.h = window.innerHeight;
    this.canvas.width = Math.floor(this.w * dpr);
    this.canvas.height = Math.floor(this.h * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  private buildGeometry(): void {
    const push = (bx: number, by: number, bz: number, tier: NoteParticle["tier"], idx: number) => {
      const pool = tier === "core" ? ASCII_CORE : tier === "rim" ? ASCII_RIM : ASCII_SHADE;
      this.particles.push({
        bx,
        by,
        bz,
        ox: 0,
        oy: 0,
        vx: 0,
        vy: 0,
        ch: pool[idx % pool.length],
        tier,
        glitterPhase: (idx * 0.73) % (Math.PI * 2),
        size: tier === "rim" ? 13 : tier === "core" ? 12 : 10
      });
    };

    let idx = 0;

    // 1. Sculpted 3D tilted ellipsoidal notehead (lower-left body)
    const headLayers = [-0.26, -0.13, 0, 0.13, 0.26];
    for (const z of headLayers) {
      const zFactor = Math.sqrt(Math.max(0.08, 1 - (z / 0.30) ** 2));
      for (let r = 0.2; r <= 1.0; r += 0.22) {
        const ringCount = Math.max(6, Math.round(18 * r * zFactor));
        for (let i = 0; i < ringCount; i++) {
          const a = (i / ringCount) * Math.PI * 2 + z * 2;
          const ex = Math.cos(a) * 0.56 * r * zFactor;
          const ey = Math.sin(a) * 0.38 * r * zFactor;
          // Rotate head -26 deg for classic musical note slant
          const rx = ex * 0.9 - ey * 0.43 - 0.16;
          const ry = ex * 0.43 + ey * 0.9 + 0.68;
          const tier = r > 0.82 ? "rim" : z >= 0 ? "core" : "shade";
          push(rx, ry, z, tier, idx++);
        }
      }
    }

    // 2. Sculpted 3D vertical stem cylinder rising up
    for (let t = 0; t <= 1.0; t += 0.055) {
      const y = 0.62 - t * 1.62;
      const sides = 8;
      for (let s = 0; s < sides; s++) {
        const a = (s / sides) * Math.PI * 2;
        const x = 0.30 + Math.cos(a) * 0.095;
        const z = Math.sin(a) * 0.11;
        const tier = s === 2 || s === 3 ? "rim" : z > -0.02 ? "core" : "shade";
        push(x, y, z, tier, idx++);
      }
    }

    // 3. Sweeping 3D double-curved flag ribbon curving rightward & downward
    for (let u = 0; u <= 1.0; u += 0.048) {
      const fx = 0.32 + Math.sin(u * Math.PI * 0.86) * 0.78 + u * 0.14;
      const fy = -0.98 + u * 0.92 + Math.pow(u, 2.2) * 0.24;
      const fz = Math.sin(u * Math.PI) * 0.22;
      const ribbonW = (1 - Math.abs(u - 0.42) * 0.95) * 0.28 + 0.08;
      for (let v = -1; v <= 1; v += 0.42) {
        const tier = Math.abs(v) > 0.75 ? "rim" : v < 0 ? "core" : "shade";
        push(fx + v * 0.04, fy + v * ribbonW * 0.65, fz + v * 0.09, tier, idx++);
      }
    }
  }

  private emitBurst(x: number, y: number, count: number): void {
    for (let i = 0; i < count; i++) {
      if (this.bursts.length > 90) this.bursts.shift();
      const angle = (Math.PI * 2 * i) / count + (Math.random() - 0.5) * 0.4;
      const speed = 42 + Math.random() * 145;
      this.bursts.push({
        x,
        y,
        vx: Math.cos(angle) * speed,
        vy: Math.sin(angle) * speed - 18,
        life: 1,
        size: 1.4 + Math.random() * 2.4,
        white: Math.random() > 0.45
      });
    }
  }

  public render(dt: number, audio: AudioSample): void {
    const { ctx, w, h } = this;
    ctx.clearRect(0, 0, w, h);
    if (this.reveal <= 0.01) return;

    this.time += dt;
    if (audio.beat) {
      this.beatPulse = 1;
      if (!this.reduced && this.reveal > 0.7) {
        this.emitBurst(w * 0.06, h * 0.48, 8);
      }
    } else {
      this.beatPulse = Math.max(0, this.beatPulse - dt * 4.4);
    }

    // Half visible on the left edge (center sits near x = 0..4% of viewport width)
    const isMobile = w < 768;
    const anchorX = isMobile ? -w * 0.04 : w * 0.015;
    const anchorY = h * 0.52 + Math.sin(this.time * 0.65) * 14;
    const unitScale = Math.min(w, h) * (isMobile ? 0.28 : 0.34) * (1 + audio.bass * 0.055 + this.beatPulse * 0.06);

    // Subtle atmospheric red haze behind the note (haze tool)
    ctx.save();
    ctx.globalAlpha = this.reveal * this.scrollFade * (0.62 + audio.bass * 0.25);
    const hazeR = unitScale * 2.05;
    const haze = ctx.createRadialGradient(anchorX + unitScale * 0.25, anchorY, 0, anchorX + unitScale * 0.25, anchorY, hazeR);
    haze.addColorStop(0, "rgba(255, 31, 53, 0.26)");
    haze.addColorStop(0.38, "rgba(130, 10, 22, 0.14)");
    haze.addColorStop(1, "rgba(6, 4, 4, 0)");
    ctx.fillStyle = haze;
    ctx.beginPath();
    ctx.arc(anchorX + unitScale * 0.25, anchorY, hazeR, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();

    // Smooth pointer-driven 3D tilt
    const targetTiltY = this.pointerX > 0 ? ((this.pointerX / w) - 0.3) * 0.55 : 0.18;
    const targetTiltX = this.pointerY > 0 ? ((this.pointerY / h) - 0.5) * -0.35 : 0.06;
    this.tiltY += (targetTiltY - this.tiltY) * Math.min(1, dt * 3.5);
    this.tiltX += (targetTiltX - this.tiltX) * Math.min(1, dt * 3.5);

    const yaw = this.reduced ? 0.25 : 0.22 + Math.sin(this.time * 0.42) * 0.36 + this.tiltY;
    const pitch = this.reduced ? 0.08 : Math.cos(this.time * 0.31) * 0.12 + this.tiltX;
    const cosY = Math.cos(yaw);
    const sinY = Math.sin(yaw);
    const cosX = Math.cos(pitch);
    const sinX = Math.sin(pitch);

    // Project and depth-sort particles
    const projected: { x: number; y: number; z: number; p: NoteParticle; scale: number }[] = [];
    const interactRadius = isMobile ? 90 : 145;

    for (let i = 0; i < this.particles.length; i++) {
      const p = this.particles[i];
      // Rotate Y then X
      const x1 = p.bx * cosY + p.bz * sinY;
      const z1 = -p.bx * sinY + p.bz * cosY;
      const y2 = p.by * cosX - z1 * sinX;
      const z2 = p.by * sinX + z1 * cosX;

      const persp = 3.2 / (3.2 - z2);
      const baseSx = anchorX + x1 * unitScale * persp;
      const baseSy = anchorY + y2 * unitScale * persp;

      // Interactive pointer repulsion + silky spring return
      if (!this.reduced) {
        const dx = baseSx + p.ox - this.pointerX;
        const dy = baseSy + p.oy - this.pointerY;
        const dist = Math.hypot(dx, dy);
        if (dist < interactRadius && dist > 1) {
          const force = (1 - dist / interactRadius) * 280;
          p.vx += (dx / dist) * force * dt * 8;
          p.vy += (dy / dist) * force * dt * 8;
        }
        p.vx += -p.ox * 28 * dt;
        p.vy += -p.oy * 28 * dt;
        p.vx *= Math.pow(0.06, dt);
        p.vy *= Math.pow(0.06, dt);
        p.ox += p.vx * dt;
        p.oy += p.vy * dt;
      }

      projected.push({
        x: baseSx + p.ox,
        y: baseSy + p.oy,
        z: z2,
        p,
        scale: persp
      });
    }

    projected.sort((a, b) => a.z - b.z);

    ctx.save();
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    const globalAlpha = this.reveal * this.scrollFade * (isMobile ? 0.56 : 0.92);

    for (let i = 0; i < projected.length; i++) {
      const item = projected[i];
      if (item.x < -30 || item.x > w + 30 || item.y < -30 || item.y > h + 30) continue;

      const { p } = item;
      const depthNorm = Math.max(0, Math.min(1, (item.z + 0.65) / 1.3));
      const twinkle = 0.5 + 0.5 * Math.sin(this.time * 3.1 + p.glitterPhase);
      const isGlitter = p.tier === "rim" && twinkle > 0.88;

      const fontSize = Math.max(8, Math.round(p.size * item.scale * (isMobile ? 0.78 : 1.05)));
      ctx.font = `${isGlitter ? 700 : 500} ${fontSize}px ui-monospace, "Cascadia Mono", Consolas, monospace`;

      if (isGlitter) {
        ctx.fillStyle = "#f3ede6";
        ctx.shadowColor = "#ff1f35";
        ctx.shadowBlur = 12;
        ctx.globalAlpha = globalAlpha * 0.98;
      } else if (p.tier === "core") {
        ctx.fillStyle = depthNorm > 0.58 ? "#ff1f35" : "#a80d1e";
        ctx.shadowColor = "#ff1f35";
        ctx.shadowBlur = depthNorm > 0.62 ? 8 : 0;
        ctx.globalAlpha = globalAlpha * (0.45 + depthNorm * 0.5);
      } else if (p.tier === "rim") {
        ctx.fillStyle = depthNorm > 0.55 ? "#f3ede6" : "#ff4456";
        ctx.shadowColor = "#ff1f35";
        ctx.shadowBlur = 6;
        ctx.globalAlpha = globalAlpha * (0.35 + depthNorm * 0.52);
      } else {
        ctx.fillStyle = "#6e0a15";
        ctx.shadowBlur = 0;
        ctx.globalAlpha = globalAlpha * (0.24 + depthNorm * 0.34);
      }

      ctx.fillText(p.ch, item.x, item.y);
    }
    ctx.restore();

    // Update & render interactive glitter burst sparks
    for (let i = this.bursts.length - 1; i >= 0; i--) {
      const s = this.bursts[i];
      s.life -= dt * 1.45;
      if (s.life <= 0) {
        this.bursts.splice(i, 1);
        continue;
      }
      s.x += s.vx * dt;
      s.y += s.vy * dt;
      s.vx *= Math.pow(0.25, dt);
      s.vy += 45 * dt;

      ctx.save();
      ctx.globalAlpha = s.life * globalAlpha;
      ctx.fillStyle = s.white ? "#f3ede6" : "#ff1f35";
      ctx.shadowColor = "#ff1f35";
      ctx.shadowBlur = 10;
      ctx.beginPath();
      ctx.arc(s.x, s.y, s.size * (0.3 + s.life * 0.7), 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }
  }
}
