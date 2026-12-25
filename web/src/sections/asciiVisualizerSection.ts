import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";

gsap.registerPlugin(ScrollTrigger);

type NoteShape = "treble" | "eighth" | "beamed" | "auto";

interface VizParticle {
  bx: number;
  by: number;
  bz: number;
  ch: string;
  tier: "core" | "rim" | "shade";
  size: number;
  band: number;
}

const ASCII_CORE = "@#%*";
const ASCII_RIM = "*+~=";
const ASCII_SHADE = ":.-";
const EQ_SPOKES = 32;

function sampleCatmullRom(pts: [number, number, number][], samplesPerSeg: number): [number, number, number][] {
  const out: [number, number, number][] = [];
  const get = (i: number) => pts[Math.max(0, Math.min(pts.length - 1, i))];
  for (let i = 0; i < pts.length - 1; i++) {
    const p0 = get(i - 1);
    const p1 = get(i);
    const p2 = get(i + 1);
    const p3 = get(i + 2);
    const steps = i === pts.length - 2 ? samplesPerSeg + 1 : samplesPerSeg;
    for (let s = 0; s < steps; s++) {
      const t = s / samplesPerSeg;
      const t2 = t * t;
      const t3 = t2 * t;
      const interp = (k: number) =>
        0.5 *
        (2 * p1[k] +
          (-p0[k] + p2[k]) * t +
          (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t2 +
          (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t3);
      out.push([interp(0), interp(1), interp(2)]);
    }
  }
  return out;
}

function makeParticle(bx: number, by: number, bz: number, tier: VizParticle["tier"], idx: number, boost = 0): VizParticle {
  const pool = tier === "core" ? ASCII_CORE : tier === "rim" ? ASCII_RIM : ASCII_SHADE;
  return {
    bx,
    by,
    bz,
    ch: pool[idx % pool.length],
    tier,
    size: (tier === "rim" ? 13 : tier === "core" ? 11.5 : 9.5) + boost,
    band: Math.max(0, Math.min(15, Math.floor(((1.2 - by) / 2.4) * 16))) // Bottom=bass, Top=highs
  };
}

function buildTrebleClef(): VizParticle[] {
  const list: VizParticle[] = [];
  let idx = 0;

  const spiral = sampleCatmullRom(
    [
      [0.14, 0.24, 0.20], [0.24, 0.14, 0.22], [0.18, -0.02, 0.19], [-0.02, -0.04, 0.16],
      [-0.22, 0.10, 0.13], [-0.26, 0.36, 0.10], [-0.08, 0.60, 0.06], [0.22, 0.60, 0.04],
      [0.46, 0.42, 0.02], [0.50, 0.12, 0.02], [0.34, -0.18, 0.05], [0.02, -0.34, 0.08],
      [-0.36, -0.22, 0.06], [-0.50, 0.14, 0.02], [-0.36, 0.56, -0.04], [0.04, 0.76, -0.06]
    ],
    7
  );

  const spine = sampleCatmullRom(
    [
      [-0.34, 0.50, -0.04], [-0.38, 0.06, -0.02], [-0.14, -0.36, 0.04], [0.24, -0.70, 0.10],
      [0.32, -1.02, 0.14], [0.12, -1.18, 0.06], [-0.08, -1.04, -0.06], [-0.10, -0.68, -0.08],
      [-0.02, -0.26, -0.03], [0.06, 0.22, 0.02], [0.08, 0.66, 0.04], [-0.04, 0.96, 0.02],
      [-0.24, 1.08, -0.04], [-0.34, 0.96, -0.08]
    ],
    8
  );

  const emitTube = (curve: [number, number, number][], baseRad: number, radFn: (u: number) => number, ringPts: number) => {
    for (let i = 0; i < curve.length; i++) {
      const p = curve[i];
      const u = i / (curve.length - 1);
      const rad = baseRad * radFn(u);
      const prev = curve[Math.max(0, i - 1)];
      const next = curve[Math.min(curve.length - 1, i + 1)];
      const tx = next[0] - prev[0];
      const ty = next[1] - prev[1];
      const len = Math.hypot(tx, ty) || 1;
      const nx = -ty / len;
      const ny = tx / len;
      for (let s = 0; s < ringPts; s++) {
        const a = (s / ringPts) * Math.PI * 2 + u * 1.4;
        const ca = Math.cos(a);
        const sa = Math.sin(a);
        const tier: VizParticle["tier"] = sa > 0.52 || ca > 0.72 ? "rim" : sa > -0.25 ? "core" : "shade";
        list.push(makeParticle(p[0] + nx * ca * rad, p[1] + ny * ca * rad, p[2] + sa * rad * 1.15, tier, idx++));
      }
    }
  };

  emitTube(spiral, 0.082, (u) => 0.7 + 0.55 * Math.sin(u * Math.PI), 5);
  emitTube(spine, 0.072, (u) => 0.75 + 0.45 * Math.sin(Math.min(1, u * 1.35) * Math.PI), 5);

  for (const z of [-0.12, 0, 0.12]) {
    const zf = Math.sqrt(Math.max(0.2, 1 - (z / 0.16) ** 2));
    for (let i = 0; i < 8; i++) {
      const a = (i / 8) * Math.PI * 2;
      const tier: VizParticle["tier"] = z > 0.04 ? "rim" : z >= -0.04 ? "core" : "shade";
      list.push(makeParticle(-0.32 + Math.cos(a) * 0.11 * zf, 0.94 + Math.sin(a) * 0.11 * zf, -0.06 + z, tier, idx++, 0.6));
    }
  }
  return list;
}

function buildEighthNote(): VizParticle[] {
  const list: VizParticle[] = [];
  let idx = 0;

  for (const z of [-0.24, -0.12, 0, 0.12, 0.24]) {
    const zf = Math.sqrt(Math.max(0.08, 1 - (z / 0.28) ** 2));
    for (let r = 0.26; r <= 1.01; r += 0.28) {
      const cnt = Math.max(6, Math.round(16 * r * zf));
      for (let i = 0; i < cnt; i++) {
        const a = (i / cnt) * Math.PI * 2 + z * 2;
        const ex = Math.cos(a) * 0.55 * r * zf;
        const ey = Math.sin(a) * 0.36 * r * zf;
        const tier: VizParticle["tier"] = r > 0.8 ? "rim" : z >= 0 ? "core" : "shade";
        list.push(makeParticle(ex * 0.9 - ey * 0.43 - 0.16, ex * 0.43 + ey * 0.9 + 0.62, z, tier, idx++));
      }
    }
  }

  for (let t = 0; t <= 1.001; t += 0.055) {
    const y = 0.56 - t * 1.54;
    for (let s = 0; s < 7; s++) {
      const a = (s / 7) * Math.PI * 2;
      const tier: VizParticle["tier"] = s === 1 || s === 2 ? "rim" : Math.sin(a) > -0.05 ? "core" : "shade";
      list.push(makeParticle(0.3 + Math.cos(a) * 0.09, y, Math.sin(a) * 0.1, tier, idx++));
    }
  }

  for (let u = 0; u <= 1.001; u += 0.045) {
    const fx = 0.32 + Math.sin(u * Math.PI * 0.86) * 0.78 + u * 0.14;
    const fy = -0.96 + u * 0.9 + Math.pow(u, 2.2) * 0.24;
    const fz = Math.sin(u * Math.PI) * 0.22;
    const rw = (1 - Math.abs(u - 0.42) * 0.95) * 0.25 + 0.08;
    for (let v = -1; v <= 1.01; v += 0.48) {
      const tier: VizParticle["tier"] = Math.abs(v) > 0.75 ? "rim" : v < 0 ? "core" : "shade";
      list.push(makeParticle(fx + v * 0.04, fy + v * rw * 0.62, fz + v * 0.08, tier, idx++));
    }
  }
  return list;
}

function buildBeamedNotes(): VizParticle[] {
  const list: VizParticle[] = [];
  let idx = 0;

  const heads: [number, number][] = [[-0.58, 0.68], [0.44, 0.46]];
  for (const [hx, hy] of heads) {
    for (const z of [-0.19, 0, 0.19]) {
      const zf = Math.sqrt(Math.max(0.14, 1 - (z / 0.25) ** 2));
      for (let r = 0.32; r <= 1.01; r += 0.32) {
        const cnt = Math.max(6, Math.round(14 * r * zf));
        for (let i = 0; i < cnt; i++) {
          const a = (i / cnt) * Math.PI * 2;
          const ex = Math.cos(a) * 0.42 * r * zf;
          const ey = Math.sin(a) * 0.29 * r * zf;
          const tier: VizParticle["tier"] = r > 0.78 ? "rim" : z >= 0 ? "core" : "shade";
          list.push(makeParticle(hx + ex * 0.9 - ey * 0.42, hy + ex * 0.42 + ey * 0.9, z, tier, idx++));
        }
      }
    }
  }

  const stems: [number, number, number][] = [[-0.22, 0.62, -0.78], [0.80, 0.40, -1.04]];
  for (const [sx, y0, y1] of stems) {
    for (let t = 0; t <= 1.001; t += 0.06) {
      const y = y0 + (y1 - y0) * t;
      for (let s = 0; s < 6; s++) {
        const a = (s / 6) * Math.PI * 2;
        const tier: VizParticle["tier"] = s === 1 ? "rim" : Math.sin(a) > 0 ? "core" : "shade";
        list.push(makeParticle(sx + Math.cos(a) * 0.075, y, Math.sin(a) * 0.085, tier, idx++));
      }
    }
  }

  for (const bOff of [0, 0.28]) {
    for (let u = 0; u <= 1.001; u += 0.045) {
      const bx = -0.24 + u * 1.08;
      const by = -0.76 - u * 0.26 + bOff;
      for (let v = -0.09; v <= 0.091; v += 0.09) {
        for (let z = -0.1; z <= 0.101; z += 0.1) {
          const tier: VizParticle["tier"] = v < -0.04 || z > 0.05 ? "rim" : z >= 0 ? "core" : "shade";
          list.push(makeParticle(bx, by + v, z, tier, idx++));
        }
      }
    }
  }
  return list;
}

export interface AsciiVisualizerSectionController {
  update: (dt: number, sample: AudioSample) => void;
}

function stepSpring(state: { pos: number; vel: number }, target: number, k: number, d: number, dt: number): void {
  const accel = k * (target - state.pos) - d * state.vel;
  state.vel += accel * dt;
  state.pos += state.vel * dt;
}

export function mountAsciiVisualizerSection(): AsciiVisualizerSectionController {
  const section = document.getElementById("visualizer-track");
  const canvas = document.getElementById("visualizer-note-canvas") as HTMLCanvasElement | null;
  const buttons = Array.from(document.querySelectorAll<HTMLButtonElement>(".viz-note-btn"));
  const reveals = Array.from(document.querySelectorAll<HTMLElement>(".viz-reveal"));
  if (!section || !canvas) return { update: () => {} };

  const ctx = canvas.getContext("2d");
  if (!ctx) return { update: () => {} };

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const shapeSets: Record<Exclude<NoteShape, "auto">, VizParticle[]> = {
    treble: buildTrebleClef(),
    eighth: buildEighthNote(),
    beamed: buildBeamedNotes()
  };

  let activeMode: NoteShape = "treble";
  let autoIndex = 0;
  let beatCount = 0;
  let beatPulse = 0;
  let grooveDir = 1;
  let time = 0;
  let width = 460;
  let height = 460;
  let isVisible = false;

  // Beat-locked groove springs (same physics as MDim desktop app)
  const hop = { pos: 0, vel: 0 };
  const squash = { pos: 0, vel: 0 };
  const roll = { pos: 0, vel: 0 };
  const yaw = { pos: 0, vel: 0 };
  const sway = { pos: 0, vel: 0 };

  const triggerKick = (power: number) => {
    beatPulse = 1;
    grooveDir = -grooveDir;
    hop.vel = -2.4 * power;
    squash.vel = 2.8 * power;
    roll.vel += grooveDir * 2.1 * power;
    yaw.vel += grooveDir * 2.8 * power;
    sway.vel += grooveDir * 1.4 * power;
  };

  const order: Exclude<NoteShape, "auto">[] = ["treble", "eighth", "beamed"];

  const setActiveMode = (mode: NoteShape) => {
    activeMode = mode;
    beatCount = 0;
    buttons.forEach((b) => {
      const on = b.dataset.note === mode;
      b.classList.toggle("active", on);
      b.setAttribute("aria-pressed", String(on));
    });
    if (!reduced) triggerKick(0.85);
  };

  buttons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const note = btn.dataset.note as NoteShape | undefined;
      if (note) setActiveMode(note);
    });
  });

  // Manual click grooves the note like a drum pad!
  canvas.addEventListener("pointerdown", () => {
    if (!reduced) triggerKick(1.1);
  }, { passive: true });

  const resize = () => {
    const rect = canvas.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    width = Math.max(160, rect.width || 420);
    height = Math.max(160, rect.height || 420);
    canvas.width = Math.floor(width * dpr);
    canvas.height = Math.floor(height * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  };
  resize();
  new ResizeObserver(resize).observe(canvas);

  new IntersectionObserver(
    (entries) => { isVisible = entries.some((e) => e.isIntersecting); },
    { rootMargin: "200px 0px" }
  ).observe(section);

  if (reduced) {
    reveals.forEach((el) => { el.style.opacity = "1"; el.style.clipPath = "none"; });
  } else {
    gsap.set(reveals, { opacity: 0, clipPath: "inset(0 100% 0 0)" });
    ScrollTrigger.create({
      trigger: section,
      start: "top 72%",
      once: true,
      onEnter: () => {
        gsap.to(reveals, {
          opacity: 1,
          clipPath: "inset(0 0% 0 0)",
          duration: 0.65,
          stagger: 0.1,
          ease: "power3.out",
          onComplete: () => { reveals.forEach((el) => { el.style.clipPath = "none"; }); }
        });
      }
    });
  }

  return {
    update(dt: number, sample: AudioSample) {
      if (!isVisible) return;
      time += dt;

      const playing = sample.playing;
      const bass = sample.bass;
      const mid = sample.mid;
      const high = sample.high;
      const bands = sample.bands;

      if (sample.beat && playing && !reduced) {
        triggerKick(0.75 + bass * 0.55);
        if (activeMode === "auto") {
          beatCount++;
          if (beatCount >= 8) {
            beatCount = 0;
            autoIndex = (autoIndex + 1) % order.length;
          }
        }
      } else {
        beatPulse = Math.max(0, beatPulse - dt * 5.2);
      }

      if (!reduced) {
        stepSpring(hop, 0, 150, 14, dt);
        stepSpring(squash, playing ? bass * 0.14 : 0, 190, 13, dt);
        stepSpring(roll, playing ? grooveDir * mid * 0.12 : 0, 95, 10, dt);
        stepSpring(yaw, playing ? grooveDir * mid * 0.24 : 0.08, 70, 8.5, dt);
        stepSpring(sway, playing ? grooveDir * bass * 0.08 : 0, 85, 10, dt);
      }

      ctx.clearRect(0, 0, width, height);

      const unitScale = Math.min(width, height) * 0.30;
      const cx = width * 0.5 + sway.pos * unitScale * 0.35;
      const cy = height * 0.5 + hop.pos * unitScale * 0.18;

      const bassPump = 1 + bass * 0.14;
      const sq = Math.max(-0.22, Math.min(0.28, squash.pos));
      const scaleX = bassPump * (1 + sq);
      const scaleY = bassPump / (1 + sq);

      // Tight beat-locked red glow haze
      const hazeR = unitScale * (1.55 + bass * 0.45 + beatPulse * 0.35);
      const haze = ctx.createRadialGradient(cx, cy, 0, cx, cy, hazeR);
      haze.addColorStop(0, `rgba(255, 31, 53, ${(0.18 + bass * 0.38 + beatPulse * 0.3).toFixed(3)})`);
      haze.addColorStop(0.45, "rgba(130, 10, 22, 0.12)");
      haze.addColorStop(1, "rgba(6, 4, 4, 0)");
      ctx.fillStyle = haze;
      ctx.beginPath();
      ctx.arc(cx, cy, hazeR, 0, Math.PI * 2);
      ctx.fill();

      // Mirrored 16-band circular ASCII equalizer ring
      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      const eqBaseRadius = unitScale * (1.28 + bass * 0.1);
      const eqFont = Math.max(9, Math.round(Math.min(width, height) / 42));
      ctx.font = `600 ${eqFont}px ui-monospace, "Cascadia Mono", Consolas, monospace`;

      for (let s = 0; s < EQ_SPOKES; s++) {
        const bIdx = s < 16 ? s : 31 - s;
        const val = playing ? (bands[bIdx] ?? 0) : 0.04;
        const angle = (s / EQ_SPOKES) * Math.PI * 2 - Math.PI * 0.5;
        const dx = Math.cos(angle);
        const dy = Math.sin(angle);
        const dots = playing ? 1 + Math.min(4, Math.floor(val * 4.5)) : 1;

        for (let d = 0; d < dots; d++) {
          const r = eqBaseRadius + d * eqFont * 0.92 + val * unitScale * 0.18;
          const px = cx + dx * r;
          const py = cy + dy * r;
          const ch = d === dots - 1 ? (val > 0.55 ? "*" : "+") : (d === 0 ? ":" : "|");
          ctx.fillStyle = d === dots - 1 && val > 0.5 ? "#f3ede6" : "#ff1f35";
          ctx.globalAlpha = Math.min(1, (playing ? 0.24 + val * 0.72 : 0.22) * (1 - d * 0.14));
          ctx.fillText(ch, px, py);
        }
      }
      ctx.restore();

      const cosY = Math.cos(Math.max(-0.68, Math.min(0.68, yaw.pos)));
      const sinY = Math.sin(Math.max(-0.68, Math.min(0.68, yaw.pos)));
      const pitch = -0.06 + bass * 0.14 + beatPulse * 0.09;
      const cosX = Math.cos(pitch);
      const sinX = Math.sin(pitch);
      const clampedRoll = Math.max(-0.34, Math.min(0.34, roll.pos));
      const cosZ = Math.cos(clampedRoll);
      const sinZ = Math.sin(clampedRoll);

      const key = activeMode === "auto" ? order[autoIndex] : activeMode;
      const particles = shapeSets[key];
      const projected: { x: number; y: number; z: number; scale: number; energy: number; p: VizParticle }[] = [];

      for (const p of particles) {
        const bandVal = playing ? (bands[p.band] ?? 0) : 0;
        const yNorm = Math.max(0, Math.min(1, (p.by + 1.15) / 2.3));
        const lowW = Math.max(0, (yNorm - 0.52) / 0.48);
        const midW = Math.max(0, 1 - Math.abs(yNorm - 0.5) * 2);
        const highW = Math.max(0, (0.48 - yNorm) / 0.48);

        const headPump = 1 + lowW * (bass * 0.28 + bandVal * 0.18);
        const stemBend = midW * grooveDir * (mid * 0.14 + Math.sin(time * 8 + p.by * 2.5) * mid * 0.08);
        const topFlare = 1 + highW * (high * 0.22 + bandVal * 0.15);

        const bx = p.bx * scaleX * headPump * topFlare + stemBend;
        const by = p.by * scaleY * (1 + highW * high * 0.06);
        const bz = p.bz * (1 + bandVal * 0.22);

        const x1 = bx * cosY + bz * sinY;
        const z1 = -bx * sinY + bz * cosY;
        const y2 = by * cosX - z1 * sinX;
        const z2 = by * sinX + z1 * cosX;
        const xr = x1 * cosZ - y2 * sinZ;
        const yr = x1 * sinZ + y2 * cosZ;

        const persp = 3.2 / (3.2 - z2);
        const energy = Math.min(1.5, lowW * bass + midW * mid + highW * high + bandVal * 0.45);
        projected.push({
          x: cx + xr * unitScale * persp,
          y: cy + yr * unitScale * persp,
          z: z2,
          scale: persp,
          energy,
          p
        });
      }

      projected.sort((a, b) => a.z - b.z);

      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      const sf = Math.max(0.74, Math.min(1.12, width / 430));

      for (const item of projected) {
        const { p } = item;
        const depthNorm = Math.max(0, Math.min(1, (item.z + 0.65) / 1.3));
        const beatFlash = p.tier === "rim" && (beatPulse > 0.48 || item.energy > 0.78);
        const fontSize = Math.max(8, Math.round(p.size * item.scale * sf * (1 + item.energy * 0.18)));
        ctx.font = `${beatFlash ? 700 : 500} ${fontSize}px ui-monospace, "Cascadia Mono", Consolas, monospace`;

        if (beatFlash) {
          ctx.fillStyle = "#f3ede6";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = 12;
          ctx.globalAlpha = 0.98;
        } else if (p.tier === "core") {
          ctx.fillStyle = depthNorm > 0.5 ? "#ff1f35" : "#a80d1e";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = depthNorm > 0.54 ? 8 : 0;
          ctx.globalAlpha = Math.min(1, 0.58 + depthNorm * 0.4 + item.energy * 0.12);
        } else if (p.tier === "rim") {
          ctx.fillStyle = depthNorm > 0.46 ? "#f3ede6" : "#ff4456";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = 6;
          ctx.globalAlpha = Math.min(1, 0.5 + depthNorm * 0.46 + item.energy * 0.12);
        } else {
          ctx.fillStyle = "#6e0a15";
          ctx.shadowBlur = 0;
          ctx.globalAlpha = 0.3 + depthNorm * 0.34;
        }

        ctx.fillText(p.ch, item.x, item.y);
      }
      ctx.restore();
    }
  };
}
