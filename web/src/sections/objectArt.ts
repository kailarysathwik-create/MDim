/**
 * All 15 original cel-shaded vector lyric objects (matching MDim's offline objects.json pack).
 * Hard 3-tone palette fills, thick #0B0812 ink outline, thin #F6F0FF rim, solid offset shadow.
 * Zero blur, zero external artwork, zero copyright issues.
 */
export const OBJECT_NAMES = [
  "heart",
  "broken heart",
  "rain",
  "sun",
  "moon",
  "star",
  "fire",
  "car",
  "road",
  "city",
  "clock",
  "phone",
  "rose",
  "butterfly",
  "crown"
] as const;

export type LyricObjectName = (typeof OBJECT_NAMES)[number];

export interface CelPalette {
  hi: string;
  base: string;
  shade: string;
  ink: string;
  rim: string;
}

function drawShape(
  ctx: CanvasRenderingContext2D,
  name: LyricObjectName,
  p: CelPalette,
  mode: "shadow" | "rim" | "ink" | "fill"
): void {
  const finish = () => {
    if (mode === "shadow") {
      ctx.fillStyle = p.ink;
      ctx.fill();
      ctx.strokeStyle = p.ink;
      ctx.lineWidth = 10;
      ctx.stroke();
    } else if (mode === "rim") {
      ctx.strokeStyle = p.rim;
      ctx.lineWidth = 22;
      ctx.stroke();
    } else if (mode === "ink") {
      ctx.strokeStyle = p.ink;
      ctx.lineWidth = 13;
      ctx.stroke();
    }
  };

  ctx.lineJoin = "round";
  ctx.lineCap = "round";

  switch (name) {
    case "heart": {
      ctx.beginPath();
      ctx.moveTo(0, 62);
      ctx.bezierCurveTo(-86, 12, -88, -68, -40, -68);
      ctx.bezierCurveTo(-14, -68, 0, -44, 0, -34);
      ctx.bezierCurveTo(0, -44, 14, -68, 40, -68);
      ctx.bezierCurveTo(88, -68, 86, 12, 0, 62);
      ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base;
      ctx.fill();
      ctx.save(); ctx.clip();
      ctx.fillStyle = p.shade; ctx.fillRect(0, -80, 100, 160);
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.ellipse(-36, -34, 24, 16, -0.5, 0, Math.PI * 2); ctx.fill();
      ctx.restore();
      break;
    }
    case "broken heart": {
      // Left half
      ctx.save();
      ctx.translate(-8, -3); ctx.rotate(-0.08);
      ctx.beginPath();
      ctx.moveTo(0, 60);
      ctx.bezierCurveTo(-82, 10, -84, -64, -36, -64);
      ctx.bezierCurveTo(-10, -64, 0, -40, 0, -30);
      ctx.lineTo(-14, -8); ctx.lineTo(10, 14); ctx.lineTo(-8, 34); ctx.closePath();
      if (mode !== "fill") { finish(); }
      else { ctx.fillStyle = p.base; ctx.fill(); ctx.fillStyle = p.hi; ctx.beginPath(); ctx.ellipse(-36, -30, 18, 12, -0.4, 0, Math.PI * 2); ctx.fill(); }
      ctx.restore();
      // Right half
      ctx.save();
      ctx.translate(10, 5); ctx.rotate(0.09);
      ctx.beginPath();
      ctx.moveTo(0, 60);
      ctx.bezierCurveTo(82, 10, 84, -64, 36, -64);
      ctx.bezierCurveTo(10, -64, 0, -40, 0, -30);
      ctx.lineTo(-14, -8); ctx.lineTo(10, 14); ctx.lineTo(-8, 34); ctx.closePath();
      if (mode !== "fill") { finish(); }
      else { ctx.fillStyle = p.shade; ctx.fill(); }
      ctx.restore();
      break;
    }
    case "star": {
      ctx.beginPath();
      for (let i = 0; i < 10; i++) {
        const r = i % 2 === 0 ? 74 : 33;
        const a = -Math.PI / 2 + (i * Math.PI) / 5;
        if (i === 0) ctx.moveTo(Math.cos(a) * r, Math.sin(a) * r);
        else ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r);
      }
      ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base; ctx.fill();
      ctx.save(); ctx.clip();
      ctx.fillStyle = p.shade; ctx.fillRect(0, -10, 90, 90);
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.moveTo(0, -76); ctx.lineTo(-76, -10); ctx.lineTo(0, 0); ctx.closePath(); ctx.fill();
      ctx.restore();
      break;
    }
    case "moon": {
      ctx.beginPath();
      ctx.arc(0, 0, 66, 0.35 * Math.PI, 1.65 * Math.PI, false);
      ctx.arc(28, -10, 52, 1.48 * Math.PI, 0.52 * Math.PI, true);
      ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base; ctx.fill();
      ctx.save(); ctx.clip();
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.arc(-26, -18, 42, 0, Math.PI * 2); ctx.fill();
      ctx.fillStyle = p.shade; ctx.beginPath(); ctx.arc(8, 44, 34, 0, Math.PI * 2); ctx.fill();
      ctx.restore();
      break;
    }
    case "sun": {
      ctx.beginPath();
      for (let i = 0; i < 16; i++) {
        const r = i % 2 === 0 ? 78 : 50;
        const a = (i * Math.PI) / 8;
        if (i === 0) ctx.moveTo(Math.cos(a) * r, Math.sin(a) * r);
        else ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r);
      }
      ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.shade; ctx.fill();
      ctx.fillStyle = p.base; ctx.beginPath(); ctx.arc(0, 0, 44, 0, Math.PI * 2); ctx.fill();
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.arc(-12, -14, 24, 0, Math.PI * 2); ctx.fill();
      break;
    }
    case "rain": {
      const drops: [number, number, number][] = [[-36, -12, 1], [8, -28, 1.2], [44, 14, 0.9], [-12, 34, 0.95]];
      for (const [dx, dy, s] of drops) {
        ctx.save(); ctx.translate(dx, dy); ctx.scale(s, s);
        ctx.beginPath();
        ctx.moveTo(0, -28);
        ctx.bezierCurveTo(22, 2, 22, 28, 0, 28);
        ctx.bezierCurveTo(-22, 28, -22, 2, 0, -28);
        ctx.closePath();
        if (mode !== "fill") { finish(); }
        else {
          ctx.fillStyle = p.base; ctx.fill();
          ctx.fillStyle = p.hi; ctx.beginPath(); ctx.ellipse(-6, 8, 5, 9, 0.25, 0, Math.PI * 2); ctx.fill();
        }
        ctx.restore();
      }
      break;
    }
    case "fire": {
      ctx.beginPath();
      ctx.moveTo(0, -76);
      ctx.bezierCurveTo(46, -26, 62, 16, 44, 52);
      ctx.bezierCurveTo(28, 76, -28, 76, -44, 52);
      ctx.bezierCurveTo(-64, 14, -40, -16, -20, -34);
      ctx.bezierCurveTo(-18, -12, -8, -8, -2, -26);
      ctx.bezierCurveTo(0, -48, 0, -64, 0, -76);
      ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.shade; ctx.fill();
      ctx.fillStyle = p.base; ctx.beginPath(); ctx.moveTo(0, -34); ctx.bezierCurveTo(32, 10, 34, 54, 0, 58); ctx.bezierCurveTo(-34, 54, -32, 10, 0, -34); ctx.fill();
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.moveTo(0, 6); ctx.bezierCurveTo(16, 26, 16, 52, 0, 54); ctx.bezierCurveTo(-16, 52, -16, 26, 0, 6); ctx.fill();
      break;
    }
    case "crown": {
      ctx.beginPath();
      ctx.moveTo(-66, 44);
      ctx.lineTo(-72, -26);
      ctx.lineTo(-32, 6);
      ctx.lineTo(0, -46);
      ctx.lineTo(32, 6);
      ctx.lineTo(72, -26);
      ctx.lineTo(66, 44);
      ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base; ctx.fill();
      ctx.save(); ctx.clip();
      ctx.fillStyle = p.shade; ctx.fillRect(0, -50, 90, 110);
      ctx.fillStyle = p.hi; ctx.fillRect(-75, 22, 150, 14);
      ctx.restore();
      break;
    }
    case "butterfly": {
      const wing = (side: number) => {
        ctx.beginPath();
        ctx.moveTo(0, -4);
        ctx.bezierCurveTo(side * 66, -70, side * 86, -4, side * 42, 10);
        ctx.bezierCurveTo(side * 70, 30, side * 52, 68, side * 12, 46);
        ctx.closePath();
        if (mode !== "fill") { finish(); return; }
        ctx.fillStyle = side < 0 ? p.base : p.shade; ctx.fill();
        ctx.fillStyle = p.hi; ctx.beginPath(); ctx.arc(side * 34, -18, 12, 0, Math.PI * 2); ctx.fill();
      };
      wing(-1); wing(1);
      ctx.beginPath(); ctx.roundRect(-8, -36, 16, 74, 8);
      if (mode !== "fill") finish();
      else { ctx.fillStyle = p.ink; ctx.fill(); }
      break;
    }
    case "clock": {
      ctx.beginPath(); ctx.arc(0, 0, 64, 0, Math.PI * 2);
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base; ctx.fill();
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.arc(0, 0, 48, 0, Math.PI * 2); ctx.fill();
      ctx.fillStyle = p.shade; ctx.beginPath(); ctx.arc(0, 0, 48, 0, Math.PI * 0.65); ctx.lineTo(0, 0); ctx.closePath(); ctx.fill();
      ctx.strokeStyle = p.ink; ctx.lineWidth = 10; ctx.beginPath();
      ctx.moveTo(0, 0); ctx.lineTo(0, -30);
      ctx.moveTo(0, 0); ctx.lineTo(24, 10);
      ctx.stroke();
      break;
    }
    case "car": {
      ctx.beginPath();
      ctx.moveTo(-76, 12); ctx.lineTo(-52, 12); ctx.lineTo(-32, -26);
      ctx.lineTo(26, -26); ctx.lineTo(48, 12); ctx.lineTo(78, 12);
      ctx.lineTo(78, 38); ctx.lineTo(-76, 38); ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base; ctx.fill();
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.moveTo(-26, -16); ctx.lineTo(20, -16); ctx.lineTo(36, 10); ctx.lineTo(-40, 10); ctx.closePath(); ctx.fill();
      ctx.fillStyle = p.shade; ctx.fillRect(-76, 24, 154, 14);
      ctx.fillStyle = p.ink; ctx.beginPath(); ctx.arc(-44, 40, 16, 0, Math.PI * 2); ctx.arc(44, 40, 16, 0, Math.PI * 2); ctx.fill();
      ctx.fillStyle = p.rim; ctx.beginPath(); ctx.arc(-44, 40, 6, 0, Math.PI * 2); ctx.arc(44, 40, 6, 0, Math.PI * 2); ctx.fill();
      break;
    }
    case "road": {
      ctx.beginPath();
      ctx.moveTo(-74, 58); ctx.lineTo(-18, -56); ctx.lineTo(18, -56); ctx.lineTo(74, 58); ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.shade; ctx.fill();
      ctx.fillStyle = p.base; ctx.beginPath(); ctx.moveTo(-58, 58); ctx.lineTo(-14, -56); ctx.lineTo(14, -56); ctx.lineTo(58, 58); ctx.closePath(); ctx.fill();
      ctx.fillStyle = p.hi;
      ctx.fillRect(-4, -44, 8, 22); ctx.fillRect(-6, -10, 12, 26); ctx.fillRect(-8, 28, 16, 28);
      break;
    }
    case "city": {
      ctx.beginPath();
      ctx.moveTo(-72, 58); ctx.lineTo(-72, -16); ctx.lineTo(-34, -16); ctx.lineTo(-34, -62);
      ctx.lineTo(14, -62); ctx.lineTo(14, -26); ctx.lineTo(42, -26); ctx.lineTo(42, -46);
      ctx.lineTo(72, -46); ctx.lineTo(72, 58); ctx.closePath();
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base; ctx.fill();
      ctx.fillStyle = p.shade; ctx.fillRect(14, -26, 58, 84);
      ctx.fillStyle = p.hi;
      for (let r = 0; r < 3; r++) {
        ctx.fillRect(-24, -48 + r * 24, 12, 12);
        ctx.fillRect(-4, -48 + r * 24, 12, 12);
        ctx.fillRect(-60, -2 + r * 20, 12, 10);
        ctx.fillRect(50, -32 + r * 24, 12, 12);
      }
      break;
    }
    case "phone": {
      ctx.beginPath(); ctx.roundRect(-40, -68, 80, 136, 16);
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.shade; ctx.fill();
      ctx.fillStyle = p.base; ctx.beginPath(); ctx.roundRect(-30, -52, 60, 96, 8); ctx.fill();
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.moveTo(-30, -52); ctx.lineTo(22, -52); ctx.lineTo(-30, 18); ctx.closePath(); ctx.fill();
      ctx.fillStyle = p.rim; ctx.beginPath(); ctx.arc(0, 56, 6, 0, Math.PI * 2); ctx.fill();
      break;
    }
    case "rose": {
      ctx.beginPath(); ctx.moveTo(0, -10); ctx.lineTo(0, 68);
      if (mode !== "fill") { ctx.strokeStyle = mode === "rim" ? p.rim : p.ink; ctx.lineWidth = mode === "rim" ? 20 : 12; ctx.stroke(); }
      else { ctx.strokeStyle = p.shade; ctx.lineWidth = 10; ctx.stroke(); }
      ctx.beginPath(); ctx.arc(0, -26, 38, 0, Math.PI * 2);
      if (mode !== "fill") { finish(); break; }
      ctx.fillStyle = p.base; ctx.fill();
      ctx.fillStyle = p.hi; ctx.beginPath(); ctx.arc(-10, -34, 18, 0, Math.PI * 2); ctx.fill();
      ctx.strokeStyle = p.ink; ctx.lineWidth = 6; ctx.beginPath(); ctx.arc(0, -26, 14, 0.3, Math.PI * 1.6); ctx.stroke();
      ctx.fillStyle = p.shade; ctx.beginPath(); ctx.ellipse(22, 34, 20, 10, -0.5, 0, Math.PI * 2); ctx.fill();
      break;
    }
  }
}

export function renderCelObjectCanvas(
  name: LyricObjectName,
  palette: CelPalette,
  size = 256
): HTMLCanvasElement {
  const canvas = document.createElement("canvas");
  canvas.width = size;
  canvas.height = size;
  const ctx = canvas.getContext("2d");
  if (!ctx) return canvas;

  const s = size / 220;
  ctx.translate(size * 0.5, size * 0.5);
  ctx.scale(s, s);

  // 1. Offset hard shadow
  ctx.save(); ctx.translate(9, 10); drawShape(ctx, name, palette, "shadow"); ctx.restore();
  // 2. Thin outer light rim
  drawShape(ctx, name, palette, "rim");
  // 3. Thick dark ink outline
  drawShape(ctx, name, palette, "ink");
  // 4. Flat 3-tone cel fill
  drawShape(ctx, name, palette, "fill");

  return canvas;
}
