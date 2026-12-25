import type { AudioSample } from "../core/audio";

interface NoteParticle {
  bx: number;
  by: number;
  bz: number;
  ox: number;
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
const ASCII_RIM = "♪♫*+";
const ASCII_SHADE = "=:-.";

function buildSingleEighthNote(): NoteParticle[] {
  const list: NoteParticle[] = [];
  const push = (bx: number, by: number, bz: number, tier: NoteParticle["tier"], idx: number) => {
    const pool = tier === "core" ? ASCII_CORE : tier === "rim" ? ASCII_RIM : ASCII_SHADE;
    list.push({
      bx, by, bz, ox: 0, oy: 0, vx: 0, vy: 0,
      ch: pool[idx % pool.length],
      tier,
      glitterPhase: (idx * 0.73) % (Math.PI * 2),
      size: tier === "rim" ? 13 : tier === "core" ? 12 : 10
    });
  };

  let idx = 0;
  // Tilted 3D ellipsoidal notehead
  for (const z of [-0.24, -0.12, 0, 0.12, 0.24]) {
    const zf = Math.sqrt(Math.max(0.08, 1 - (z / 0.28) ** 2));
    for (let r = 0.22; r <= 1.0; r += 0.24) {
      const cnt = Math.max(6, Math.round(16 * r * zf));
      for (let i = 0; i < cnt; i++) {
        const a = (i / cnt) * Math.PI * 2 + z * 2;
        const ex = Math.cos(a) * 0.56 * r * zf;
        const ey = Math.sin(a) * 0.37 * r * zf;
        push(ex * 0.9 - ey * 0.43 - 0.16, ex * 0.43 + ey * 0.9 + 0.66, z, r > 0.82 ? "rim" : z >= 0 ? "core" : "shade", idx++);
      }
    }
  }
  // Vertical stem cylinder
  for (let t = 0; t <= 1.0; t += 0.06) {
    const y = 0.6 - t * 1.58;
    for (let s = 0; s < 8; s++) {
      const a = (s / 8) * Math.PI * 2;
      push(0.3 + Math.cos(a) * 0.09, y, Math.sin(a) * 0.1, s === 2 || s === 3 ? "rim" : Math.sin(a) > -0.05 ? "core" : "shade", idx++);
    }
  }
  // Sweeping flag ribbon
  for (let u = 0; u <= 1.0; u += 0.05) {
    const fx = 0.32 + Math.sin(u * Math.PI * 0.86) * 0.78 + u * 0.14;
    const fy = -0.96 + u * 0.9 + Math.pow(u, 2.2) * 0.24;
    const fz = Math.sin(u * Math.PI) * 0.22;
    const rw = (1 - Math.abs(u - 0.42) * 0.95) * 0.26 + 0.08;
    for (let v = -1; v <= 1; v += 0.48) {
      push(fx + v * 0.04, fy + v * rw * 0.62, fz + v * 0.08, Math.abs(v) > 0.75 ? "rim" : v < 0 ? "core" : "shade", idx++);
    }
  }
  return list;
}

function buildDoubleBeamedNote(): NoteParticle[] {
  const list: NoteParticle[] = [];
  const push = (bx: number, by: number, bz: number, tier: NoteParticle["tier"], idx: number) => {
    const pool = tier === "core" ? ASCII_CORE : tier === "rim" ? ASCII_RIM : ASCII_SHADE;
    list.push({
      bx, by, bz, ox: 0, oy: 0, vx: 0, vy: 0,
      ch: pool[idx % pool.length],
      tier,
      glitterPhase: (idx * 0.81) % (Math.PI * 2),
      size: tier === "rim" ? 13 : tier === "core" ? 12 : 10
    });
  };

  let idx = 0;
  // Two sculptural 3D noteheads (left lower, right slightly higher)
  const heads: [number, number][] = [[-0.58, 0.72], [0.44, 0.50]];
  for (const [hx, hy] of heads) {
    for (const z of [-0.2, 0, 0.2]) {
      const zf = Math.sqrt(Math.max(0.12, 1 - (z / 0.26) ** 2));
      for (let r = 0.28; r <= 1.0; r += 0.32) {
        const cnt = Math.max(6, Math.round(14 * r * zf));
        for (let i = 0; i < cnt; i++) {
          const a = (i / cnt) * Math.PI * 2;
          const ex = Math.cos(a) * 0.42 * r * zf;
          const ey = Math.sin(a) * 0.28 * r * zf;
          push(hx + ex * 0.9 - ey * 0.42, hy + ex * 0.42 + ey * 0.9, z, r > 0.78 ? "rim" : z >= 0 ? "core" : "shade", idx++);
        }
      }
    }
  }
  // Two vertical stems rising to a slanted double beam
  const stems: [number, number, number][] = [[-0.22, 0.66, -0.78], [0.80, 0.44, -1.04]];
  for (const [sx, y0, y1] of stems) {
    for (let t = 0; t <= 1.0; t += 0.075) {
      const y = y0 + (y1 - y0) * t;
      for (let s = 0; s < 6; s++) {
        const a = (s / 6) * Math.PI * 2;
        push(sx + Math.cos(a) * 0.075, y, Math.sin(a) * 0.085, s === 1 ? "rim" : Math.sin(a) > 0 ? "core" : "shade", idx++);
      }
    }
  }
  // Two bold slanted connecting beams
  for (const beamOffset of [0, 0.26]) {
    for (let u = 0; u <= 1.0; u += 0.055) {
      const bx = -0.24 + u * 1.06;
      const by = -0.78 - u * 0.26 + beamOffset;
      for (let v = -1; v <= 1; v += 0.65) {
        push(bx, by + v * 0.07, Math.sin(u * Math.PI) * 0.12 + v * 0.07, Math.abs(v) > 0.7 ? "rim" : "core", idx++);
      }
    }
  }
  return list;
}

/**
 * Dual interactive 3D ASCII music notes:
 * - Left edge (half visible): sculpted single eighth note (♪)
 * - Right edge (half visible): sculpted double beamed note (♫)
 * Both use pure black / crimson (#ff1f35) / off-white (#f3ede6) with red haze,
 * glitter sparks, spring-return pointer scatter, and click glitter bursts.
 */
export class AsciiMusicNote {
  private readonly canvas: HTMLCanvasElement;
  private readonly ctx: CanvasRenderingContext2D;
  private readonly leftNote: NoteParticle[];
  private readonly rightNote: NoteParticle[];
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
    this.leftNote = buildSingleEighthNote();
    this.rightNote = buildDoubleBeamedNote();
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
      if ((e.clientX < this.w * 0.36 || e.clientX > this.w * 0.64) && !this.reduced) {
        this.emitBurst(e.clientX, e.clientY, 20);
      }
    }, { passive: true });
  }

  public setReveal(v: number): void {
    this.reveal = Math.max(0, Math.min(1, v));
  }

  public setScrollFade(v: number): void {
    this.scrollFade = Math.max(0.22, Math.min(1, v));
  }

  private resize(): void {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    this.w = window.innerWidth;
    this.h = window.innerHeight;
    this.canvas.width = Math.floor(this.w * dpr);
    this.canvas.height = Math.floor(this.h * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  private emitBurst(x: number, y: number, count: number): void {
    for (let i = 0; i < count; i++) {
      if (this.bursts.length > 96) this.bursts.shift();
      const angle = (Math.PI * 2 * i) / count + (Math.random() - 0.5) * 0.4;
      const speed = 42 + Math.random() * 145;
      this.bursts.push({
        x, y,
        vx: Math.cos(angle) * speed,
        vy: Math.sin(angle) * speed - 18,
        life: 1,
        size: 1.4 + Math.random() * 2.4,
        white: Math.random() > 0.45
      });
    }
  }

  private drawNote(
    particles: NoteParticle[],
    anchorX: number,
    anchorY: number,
    unitScale: number,
    yaw: number,
    pitch: number,
    dt: number,
    audio: AudioSample,
    isMobile: boolean,
    hazeOffsetX: number
  ): void {
    const { ctx, w, h } = this;

    // Atmospheric crimson haze around note
    ctx.save();
    ctx.globalAlpha = this.reveal * this.scrollFade * (0.58 + audio.bass * 0.25);
    const hazeR = unitScale * 2.0;
    const haze = ctx.createRadialGradient(anchorX + hazeOffsetX, anchorY, 0, anchorX + hazeOffsetX, anchorY, hazeR);
    haze.addColorStop(0, "rgba(255, 31, 53, 0.25)");
    haze.addColorStop(0.42, "rgba(120, 10, 22, 0.12)");
    haze.addColorStop(1, "rgba(6, 4, 4, 0)");
    ctx.fillStyle = haze;
    ctx.beginPath();
    ctx.arc(anchorX + hazeOffsetX, anchorY, hazeR, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();

    const cosY = Math.cos(yaw);
    const sinY = Math.sin(yaw);
    const cosX = Math.cos(pitch);
    const sinX = Math.sin(pitch);
    const interactRadius = isMobile ? 84 : 140;

    const projected: { x: number; y: number; z: number; p: NoteParticle; scale: number }[] = [];
    for (let i = 0; i < particles.length; i++) {
      const p = particles[i];
      const x1 = p.bx * cosY + p.bz * sinY;
      const z1 = -p.bx * sinY + p.bz * cosY;
      const y2 = p.by * cosX - z1 * sinX;
      const z2 = p.by * sinX + z1 * cosX;

      const persp = 3.2 / (3.2 - z2);
      const baseSx = anchorX + x1 * unitScale * persp;
      const baseSy = anchorY + y2 * unitScale * persp;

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

      projected.push({ x: baseSx + p.ox, y: baseSy + p.oy, z: z2, p, scale: persp });
    }

    projected.sort((a, b) => a.z - b.z);

    ctx.save();
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    const globalAlpha = this.reveal * this.scrollFade * (isMobile ? 0.5 : 0.92);

    for (let i = 0; i < projected.length; i++) {
      const item = projected[i];
      if (item.x < -30 || item.x > w + 30 || item.y < -30 || item.y > h + 30) continue;

      const { p } = item;
      const depthNorm = Math.max(0, Math.min(1, (item.z + 0.65) / 1.3));
      const twinkle = 0.5 + 0.5 * Math.sin(this.time * 3.1 + p.glitterPhase);
      const isGlitter = p.tier === "rim" && twinkle > 0.88;

      ctx.font = `${isGlitter ? 700 : 500} ${Math.max(8, Math.round(p.size * item.scale * (isMobile ? 0.78 : 1.04)))}px ui-monospace, "Cascadia Mono", Consolas, monospace`;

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
  }

  public render(dt: number, audio: AudioSample): void {
    const { ctx, w, h } = this;
    ctx.clearRect(0, 0, w, h);
    if (this.reveal <= 0.01) return;

    this.time += dt;
    if (audio.beat) {
      this.beatPulse = 1;
      if (!this.reduced && this.reveal > 0.7) {
        this.emitBurst(w * 0.05, h * 0.5, 6);
        this.emitBurst(w * 0.95, h * 0.46, 6);
      }
    } else {
      this.beatPulse = Math.max(0, this.beatPulse - dt * 4.4);
    }

    const isMobile = w < 768;
    const targetTiltY = this.pointerX > 0 ? ((this.pointerX / w) - 0.5) * 0.62 : 0.16;
    const targetTiltX = this.pointerY > 0 ? ((this.pointerY / h) - 0.5) * -0.32 : 0.05;
    this.tiltY += (targetTiltY - this.tiltY) * Math.min(1, dt * 3.5);
    this.tiltX += (targetTiltX - this.tiltX) * Math.min(1, dt * 3.5);

    const pulse = 1 + audio.bass * 0.055 + this.beatPulse * 0.06;
    const leftScale = Math.min(w, h) * (isMobile ? 0.25 : 0.33) * pulse;
    const rightScale = Math.min(w, h) * (isMobile ? 0.23 : 0.30) * pulse;

    // Left edge — single eighth note (♪), half visible
    this.drawNote(
      this.leftNote,
      isMobile ? -w * 0.04 : w * 0.015,
      h * 0.52 + Math.sin(this.time * 0.65) * 14,
      leftScale,
      this.reduced ? 0.25 : 0.22 + Math.sin(this.time * 0.42) * 0.34 + this.tiltY,
      this.reduced ? 0.08 : Math.cos(this.time * 0.31) * 0.12 + this.tiltX,
      dt, audio, isMobile, leftScale * 0.25
    );

    // Right edge — double beamed note (♫), half visible, counter-rotating
    this.drawNote(
      this.rightNote,
      isMobile ? w * 1.05 : w * 0.995,
      h * 0.46 + Math.cos(this.time * 0.56 + 1.2) * 16,
      rightScale,
      this.reduced ? -0.28 : -0.28 + Math.cos(this.time * 0.38) * 0.34 - this.tiltY,
      this.reduced ? -0.06 : Math.sin(this.time * 0.29) * 0.12 - this.tiltX,
      dt, audio, isMobile, -rightScale * 0.28
    );

    const globalAlpha = this.reveal * this.scrollFade;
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
