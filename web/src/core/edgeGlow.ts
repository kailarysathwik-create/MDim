import type { AudioSample } from "./audio";

/**
 * Strict red + black atmospheric screen-edge lighting.
 * Zero cyan/magenta: pure #ff1f35 crimson edge bloom with delicate off-white core shimmer
 * reacting smoothly to audio bass and beat onset.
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
    this.targetMoodScale = Math.max(0.16, Math.min(1.5, v));
  }

  private resize(): void {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    this.w = window.innerWidth;
    this.h = window.innerHeight;
    this.canvas.width = Math.floor(this.w * dpr);
    this.canvas.height = Math.floor(this.h * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  private renderBandTexture(midStop: number): void {
    const bctx = this.bandCtx;
    const bw = this.bandCanvas.width;
    const bh = this.bandCanvas.height;

    bctx.globalCompositeOperation = "source-over";
    bctx.clearRect(0, 0, bw, bh);

    // Pure deep crimson -> bright #ff1f35 -> subtle off-white hot crest -> deep crimson
    const colorGrad = bctx.createLinearGradient(0, 0, bw, 0);
    colorGrad.addColorStop(0, "#4f0710");
    colorGrad.addColorStop(Math.max(0.06, midStop - 0.16), "#ff1f35");
    colorGrad.addColorStop(midStop, "#ff4d5f");
    colorGrad.addColorStop(Math.min(0.94, midStop + 0.16), "#ff1f35");
    colorGrad.addColorStop(1, "#4f0710");
    bctx.fillStyle = colorGrad;
    bctx.fillRect(0, 0, bw, bh);

    bctx.globalCompositeOperation = "destination-in";
    const alphaMask = bctx.createLinearGradient(0, 0, 0, bh);
    alphaMask.addColorStop(0, "rgba(0,0,0,0.95)");
    alphaMask.addColorStop(0.24, "rgba(0,0,0,0.44)");
    alphaMask.addColorStop(0.62, "rgba(0,0,0,0.11)");
    alphaMask.addColorStop(1, "rgba(0,0,0,0)");
    bctx.fillStyle = alphaMask;
    bctx.fillRect(0, 0, bw, bh);
  }

  public render(dt: number, audio: AudioSample): void {
    const { ctx, w, h } = this;
    ctx.clearRect(0, 0, w, h);
    if (this.reveal <= 0.01) return;

    this.phase = (this.phase + dt * 0.12) % 1;
    this.moodScale += (this.targetMoodScale - this.moodScale) * Math.min(1, dt * 4.5);
    if (audio.beat) this.beatFlash = 1;
    else this.beatFlash = Math.max(0, this.beatFlash - dt * 3.8);

    const depth = Math.min(w, h) * (0.07 + audio.bass * 0.048 + this.beatFlash * 0.028) * (0.55 + this.reveal * 0.45) * (0.5 + this.moodScale * 0.5);
    const alpha = Math.min(0.88, (0.42 + audio.bass * 0.34 + this.beatFlash * 0.22) * this.reveal * this.moodScale);

    const pShift = Math.sin(this.phase * Math.PI * 2) * 0.5 + 0.5;
    const stopA = Math.max(0.18, Math.min(0.82, pShift));
    const stopB = Math.max(0.18, Math.min(0.82, 1 - pShift));

    ctx.save();
    ctx.globalCompositeOperation = "screen";
    ctx.globalAlpha = alpha;
    ctx.imageSmoothingEnabled = true;

    // Top edge
    this.renderBandTexture(stopA);
    ctx.drawImage(this.bandCanvas, 0, 0, w, depth);

    // Bottom edge
    this.renderBandTexture(stopB);
    ctx.save();
    ctx.translate(0, h);
    ctx.scale(1, -1);
    ctx.drawImage(this.bandCanvas, 0, 0, w, depth);
    ctx.restore();

    // Left edge
    this.renderBandTexture(stopB);
    ctx.save();
    ctx.translate(0, h);
    ctx.rotate(-Math.PI / 2);
    ctx.drawImage(this.bandCanvas, 0, 0, h, depth);
    ctx.restore();

    // Right edge
    this.renderBandTexture(stopA);
    ctx.save();
    ctx.translate(w, 0);
    ctx.rotate(Math.PI / 2);
    ctx.drawImage(this.bandCanvas, 0, 0, h, depth);
    ctx.restore();

    ctx.restore();
  }
}
