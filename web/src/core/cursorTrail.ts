interface TrailPoint {
  x: number;
  y: number;
  life: number;
}

interface Spark {
  x: number;
  y: number;
  vx: number;
  vy: number;
  life: number;
  size: number;
  white: boolean;
}

/**
 * Pure crimson & off-white cursor light ribbon with delicate glitter sparks on movement.
 * Disabled automatically on touch pointers and prefers-reduced-motion.
 */
export class CursorTrail {
  private readonly canvas: HTMLCanvasElement;
  private readonly ctx: CanvasRenderingContext2D;
  private readonly points: TrailPoint[] = [];
  private readonly sparks: Spark[] = [];
  private readonly enabled: boolean;
  private lastX = -999;
  private lastY = -999;

  constructor(canvasId: string) {
    this.canvas = document.getElementById(canvasId) as HTMLCanvasElement;
    const context = this.canvas.getContext("2d");
    if (!context) throw new Error("2D canvas unavailable");
    this.ctx = context;

    const coarse = window.matchMedia("(pointer: coarse)").matches;
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    this.enabled = !coarse && !reduced;
    if (!this.enabled) return;

    this.resize();
    window.addEventListener("resize", () => this.resize(), { passive: true });
    window.addEventListener("pointermove", (e) => {
      const dx = e.clientX - this.lastX;
      const dy = e.clientY - this.lastY;
      this.lastX = e.clientX;
      this.lastY = e.clientY;
      this.points.push({ x: e.clientX, y: e.clientY, life: 1 });
      if (this.points.length > 20) this.points.shift();

      const speed = Math.hypot(dx, dy);
      if (speed > 8 && this.sparks.length < 36) {
        this.sparks.push({
          x: e.clientX + (Math.random() - 0.5) * 10,
          y: e.clientY + (Math.random() - 0.5) * 10,
          vx: (Math.random() - 0.5) * 28,
          vy: (Math.random() - 0.5) * 28 - 10,
          life: 1,
          size: 1 + Math.random() * 1.8,
          white: Math.random() > 0.45
        });
      }
    }, { passive: true });
  }

  private resize(): void {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    this.canvas.width = Math.floor(window.innerWidth * dpr);
    this.canvas.height = Math.floor(window.innerHeight * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  public render(dt: number): void {
    if (!this.enabled) return;
    const { ctx, points, sparks } = this;
    ctx.clearRect(0, 0, window.innerWidth, window.innerHeight);

    for (let i = points.length - 1; i >= 0; i--) {
      points[i].life -= dt * 3.2;
      if (points[i].life <= 0) points.splice(i, 1);
    }

    if (points.length >= 2) {
      ctx.save();
      ctx.lineCap = "round";
      ctx.lineJoin = "round";

      for (let i = 1; i < points.length; i++) {
        const p0 = points[i - 1];
        const p1 = points[i];
        const t = i / points.length;
        ctx.strokeStyle = "#ff1f35";
        ctx.globalAlpha = Math.max(0, p1.life * 0.22 * t);
        ctx.lineWidth = 1.5 + t * 11;
        ctx.beginPath();
        ctx.moveTo(p0.x, p0.y);
        ctx.lineTo(p1.x, p1.y);
        ctx.stroke();
      }

      const head = points[points.length - 1];
      const glow = ctx.createRadialGradient(head.x, head.y, 0, head.x, head.y, 32);
      glow.addColorStop(0, "rgba(255, 31, 53, 0.34)");
      glow.addColorStop(0.45, "rgba(255, 31, 53, 0.08)");
      glow.addColorStop(1, "rgba(0,0,0,0)");
      ctx.globalAlpha = Math.max(0, head.life);
      ctx.fillStyle = glow;
      ctx.beginPath();
      ctx.arc(head.x, head.y, 32, 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }

    // Subtle off-white / crimson glitter micro-sparks
    for (let i = sparks.length - 1; i >= 0; i--) {
      const s = sparks[i];
      s.life -= dt * 1.9;
      if (s.life <= 0) {
        sparks.splice(i, 1);
        continue;
      }
      s.x += s.vx * dt;
      s.y += s.vy * dt;
      ctx.save();
      ctx.globalAlpha = s.life * 0.8;
      ctx.fillStyle = s.white ? "#f3ede6" : "#ff1f35";
      ctx.shadowColor = "#ff1f35";
      ctx.shadowBlur = 8;
      ctx.beginPath();
      ctx.arc(s.x, s.y, s.size * (0.4 + s.life * 0.6), 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }
  }
}
