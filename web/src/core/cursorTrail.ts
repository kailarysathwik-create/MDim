import { getTheme } from "./theme";

interface TrailPoint {
  x: number;
  y: number;
  life: number;
}

/**
 * Lightweight pooled Canvas2D soft cursor light ribbon.
 * Auto-disabled on coarse touch pointers and prefers-reduced-motion.
 */
export class CursorTrail {
  private readonly canvas: HTMLCanvasElement;
  private readonly ctx: CanvasRenderingContext2D;
  private readonly points: TrailPoint[] = [];
  private readonly enabled: boolean;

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
      this.points.push({ x: e.clientX, y: e.clientY, life: 1 });
      if (this.points.length > 22) this.points.shift();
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
    const { ctx, points } = this;
    ctx.clearRect(0, 0, this.canvas.width, this.canvas.height);

    for (let i = points.length - 1; i >= 0; i--) {
      points[i].life -= dt * 3.1;
      if (points[i].life <= 0) points.splice(i, 1);
    }

    if (points.length < 2) return;
    const { lightA, lightB } = getTheme();

    ctx.save();
    ctx.lineCap = "round";
    ctx.lineJoin = "round";

    for (let i = 1; i < points.length; i++) {
      const p0 = points[i - 1];
      const p1 = points[i];
      const t = i / points.length;
      const grad = ctx.createLinearGradient(p0.x, p0.y, p1.x, p1.y);
      grad.addColorStop(0, lightB);
      grad.addColorStop(1, lightA);

      ctx.strokeStyle = grad;
      ctx.globalAlpha = Math.max(0, p1.life * 0.24 * t);
      ctx.lineWidth = 2 + t * 14;
      ctx.beginPath();
      ctx.moveTo(p0.x, p0.y);
      ctx.lineTo(p1.x, p1.y);
      ctx.stroke();
    }

    const head = points[points.length - 1];
    const glow = ctx.createRadialGradient(head.x, head.y, 0, head.x, head.y, 34);
    glow.addColorStop(0, lightA);
    glow.addColorStop(1, "rgba(0,0,0,0)");
    ctx.globalAlpha = Math.max(0, head.life * 0.22);
    ctx.fillStyle = glow;
    ctx.beginPath();
    ctx.arc(head.x, head.y, 34, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();
  }
}
