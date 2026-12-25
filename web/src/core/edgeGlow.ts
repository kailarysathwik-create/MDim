import { getTheme } from "./theme";
import type { AudioSample } from "./audio";

/**
 * Persistent live screen-edge glow framing the entire viewport.
 * Uses smooth per-edge multi-stop gradients with zero seams or banding,
 * reacting to theme colours and Web Audio bass + beat onset.
 */
export class EdgeGlowController {
  private readonly canvas: HTMLCanvasElement;
  private readonly ctx: CanvasRenderingContext2D;
  private readonly bandCanvas: HTMLCanvasElement;
  private readonly bandCtx: CanvasRenderingContext2D;
  private phase = 0;
  private reveal = 0;
  private beatFlash = 0;
  private moodScale = 1;
  private targetMoodScale = 1;
  private w = 0;
  private h = 0;

  constructor(canvasId: string) {
    this.canvas = document.getElementById(canvasId) as HTMLCanvasElement;
    const context = this.canvas.getContext("2d");
    if (!context) throw new Error("2D canvas unavailable");
    this.ctx = context;

    // Tiny offscreen canvas for one seamless masked edge strip (eliminates corner holes & seams).
    this.bandCanvas = document.createElement("canvas");
    this.bandCanvas.width = 512;
    this.bandCanvas.height = 128;
    const bCtx = this.bandCanvas.getContext("2d");
    if (!bCtx) throw new Error("Offscreen 2D canvas unavailable");
    this.bandCtx = bCtx;

    this.resize();
    window.addEventListener("resize", () => this.resize(), { passive: true });
  }

  public setReveal(v: number): void {
    this.reveal = Math.max(0, Math.min(1, v));
  }

  public setMoodScale(v: number): void {
    this.targetMoodScale = Math.max(0.15, Math.min(1.6, v));
  }

  private resize(): void {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    this.w = window.innerWidth;
    this.h = window.innerHeight;
    this.canvas.width = Math.floor(this.w * dpr);
    this.canvas.height = Math.floor(this.h * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  private renderBandTexture(c0: string, c1: string, midStop: number): void {
    const bctx = this.bandCtx;
    const bw = this.bandCanvas.width;
    const bh = this.bandCanvas.height;

    bctx.globalCompositeOperation = "source-over";
    bctx.clearRect(0, 0, bw, bh);

    const colorGrad = bctx.createLinearGradient(0, 0, bw, 0);
    colorGrad.addColorStop(0, c0);
    colorGrad.addColorStop(midStop, c1);
    colorGrad.addColorStop(1, c0);
    bctx.fillStyle = colorGrad;
    bctx.fillRect(0, 0, bw, bh);

    bctx.globalCompositeOperation = "destination-in";
    const alphaMask = bctx.createLinearGradient(0, 0, 0, bh);
    alphaMask.addColorStop(0, "rgba(0,0,0,1)");
    alphaMask.addColorStop(0.22, "rgba(0,0,0,0.58)");
    alphaMask.addColorStop(0.58, "rgba(0,0,0,0.16)");
    alphaMask.addColorStop(1, "rgba(0,0,0,0)");
    bctx.fillStyle = alphaMask;
    bctx.fillRect(0, 0, bw, bh);
  }

  public render(dt: number, audio: AudioSample): void {
    const { ctx, w, h } = this;
    ctx.clearRect(0, 0, w, h);
    if (this.reveal <= 0.01) return;

    this.phase = (this.phase + dt * 0.14) % 1;
    this.moodScale += (this.targetMoodScale - this.moodScale) * Math.min(1, dt * 4.5);
    if (audio.beat) this.beatFlash = 1;
    else this.beatFlash = Math.max(0, this.beatFlash - dt * 3.8);

    const { lightA, lightB } = getTheme();
    const depth = Math.min(w, h) * (0.085 + audio.bass * 0.055 + this.beatFlash * 0.032) * (0.55 + this.reveal * 0.45) * (0.5 + this.moodScale * 0.5);
    const alpha = Math.min(0.95, (0.52 + audio.bass * 0.34 + this.beatFlash * 0.22) * this.reveal * this.moodScale);

    const pShift = Math.sin(this.phase * Math.PI * 2) * 0.5 + 0.5;
    const stopA = Math.max(0.14, Math.min(0.86, pShift));
    const stopB = Math.max(0.14, Math.min(0.86, 1 - pShift));

    ctx.save();
    ctx.globalCompositeOperation = "screen";
    ctx.globalAlpha = alpha;
    ctx.imageSmoothingEnabled = true;

    // Top edge
    this.renderBandTexture(lightA, lightB, stopA);
    ctx.drawImage(this.bandCanvas, 0, 0, w, depth);

    // Bottom edge (flipped vertically)
    this.renderBandTexture(lightB, lightA, stopB);
    ctx.save();
    ctx.translate(0, h);
    ctx.scale(1, -1);
    ctx.drawImage(this.bandCanvas, 0, 0, w, depth);
    ctx.restore();

    // Left edge (rotated 90deg CCW)
    this.renderBandTexture(lightA, lightB, stopB);
    ctx.save();
    ctx.translate(0, h);
    ctx.rotate(-Math.PI / 2);
    ctx.drawImage(this.bandCanvas, 0, 0, h, depth);
    ctx.restore();

    // Right edge (rotated 90deg CW)
    this.renderBandTexture(lightB, lightA, stopA);
    ctx.save();
    ctx.translate(w, 0);
    ctx.rotate(Math.PI / 2);
    ctx.drawImage(this.bandCanvas, 0, 0, h, depth);
    ctx.restore();

    ctx.restore();
  }
}
