import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";

gsap.registerPlugin(ScrollTrigger);

type NoteShape = "treble" | "eighth" | "beamed" | "auto";

interface VizParticle {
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
  band: number;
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
const ASCII_RIM = "*+~=";
const ASCII_SHADE = ":.-";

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
    ox: 0,
    oy: 0,
    vx: 0,
    vy: 0,
    ch: pool[idx % pool.length],
    tier,
    glitterPhase: (idx * 0.71) % (Math.PI * 2),
    size: (tier === "rim" ? 13 : tier === "core" ? 11.5 : 9.5) + boost,
    band: Math.max(0, Math.min(15, Math.floor(((by + 1.2) / 2.4) * 16)))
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

export function mountAsciiVisualizerSection(): AsciiVisualizerSectionController {
  const section = document.getElementById("visualizer-track");
  const canvas = document.getElementById("visualizer-note-canvas") as HTMLCanvasElement | null;
  const buttons = Array.from(document.querySelectorAll<HTMLButtonElement>(".viz-note-btn"));
  const reveals = Array.from(document.querySelectorAll<HTMLElement>(".viz-reveal"));
  if (!section || !canvas) {
    return { update: () => {} };
  }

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
  let autoTimer = 0;
  let beatPulse = 0;
  let smoothBass = 0;
  let time = 0;
  let width = 460;
  let height = 460;
  let pointerX = -9999;
  let pointerY = -9999;
  let hover = false;
  let tiltX = 0.05;
  let tiltY = 0.16;
  let isVisible = false;

  const sparks: BurstSpark[] = [];
  const orbiters = Array.from({ length: 24 }, (_, i) => ({
    angle: (i / 24) * Math.PI * 2,
    radius: 0.94 + (i % 3) * 0.18,
    speed: 0.25 + (i % 4) * 0.07,
    yOff: Math.sin(i * 1.9) * 0.72,
    ch: i % 3 === 0 ? "♪" : i % 3 === 1 ? "·" : "+",
    phase: i * 0.65,
    band: i % 16
  }));

  const emitBurst = (x: number, y: number, count: number) => {
    for (let i = 0; i < count; i++) {
      if (sparks.length > 90) sparks.shift();
      const angle = (Math.PI * 2 * i) / count + (Math.random() - 0.5) * 0.45;
      const speed = 44 + Math.random() * 145;
      sparks.push({
        x,
        y,
        vx: Math.cos(angle) * speed,
        vy: Math.sin(angle) * speed - 14,
        life: 0.8 + Math.random() * 0.35,
        size: 1.6 + Math.random() * 2.4,
        white: Math.random() > 0.42
      });
    }
  };

  const setActiveMode = (mode: NoteShape) => {
    activeMode = mode;
    autoTimer = 0;
    buttons.forEach((b) => {
      const on = b.dataset.note === mode;
      b.classList.toggle("active", on);
      b.setAttribute("aria-pressed", String(on));
    });
    if (!reduced) {
      emitBurst(width * 0.5, height * 0.5, 22);
    }
  };

  buttons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const note = btn.dataset.note as NoteShape | undefined;
      if (note) setActiveMode(note);
    });
  });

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
    (entries) => {
      isVisible = entries.some((e) => e.isIntersecting);
    },
    { rootMargin: "200px 0px" }
  ).observe(section);

  canvas.addEventListener("pointermove", (e) => {
    const rect = canvas.getBoundingClientRect();
    pointerX = e.clientX - rect.left;
    pointerY = e.clientY - rect.top;
    hover = true;
  }, { passive: true });
  canvas.addEventListener("pointerleave", () => {
    pointerX = -9999;
    pointerY = -9999;
    hover = false;
  }, { passive: true });
  canvas.addEventListener("pointerdown", (e) => {
    if (reduced) return;
    const rect = canvas.getBoundingClientRect();
    emitBurst(e.clientX - rect.left, e.clientY - rect.top, 26);
  }, { passive: true });

  // Reveal choreography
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
          onComplete: () => {
            reveals.forEach((el) => { el.style.clipPath = "none"; });
          }
        });
      }
    });
  }

  const order: Exclude<NoteShape, "auto">[] = ["treble", "eighth", "beamed"];

  return {
    update(dt: number, sample: AudioSample) {
      if (!isVisible) return;

      time += dt;
      if (activeMode === "auto") {
        autoTimer += dt;
        if (autoTimer >= 4.2) {
          autoTimer = 0;
          autoIndex = (autoIndex + 1) % order.length;
          emitBurst(width * 0.5, height * 0.5, 18);
        }
      }

      const targetBass = sample.playing
        ? sample.bass
        : 0.18 + 0.14 * Math.sin(time * 2.1);
      smoothBass += (targetBass - smoothBass) * Math.min(1, dt * 10);

      if (sample.beat && sample.playing) {
        beatPulse = 1;
        if (!reduced) emitBurst(width * 0.5, height * 0.5, 20);
      } else {
        beatPulse = Math.max(0, beatPulse - dt * 4.2);
      }

      ctx.clearRect(0, 0, width, height);

      const cx = width * 0.5;
      const cy = height * 0.5 + (reduced ? 0 : Math.sin(time * 1.1) * 6);
      const unitScale = Math.min(width, height) * (0.31 + smoothBass * 0.055 + beatPulse * 0.032);

      // Ambient crimson haze
      const hazeR = unitScale * (1.85 + beatPulse * 0.28);
      const haze = ctx.createRadialGradient(cx, cy, 0, cx, cy, hazeR);
      haze.addColorStop(0, `rgba(255, 31, 53, ${(0.22 + smoothBass * 0.22 + beatPulse * 0.18).toFixed(3)})`);
      haze.addColorStop(0.45, "rgba(130, 10, 22, 0.1)");
      haze.addColorStop(1, "rgba(6, 4, 4, 0)");
      ctx.fillStyle = haze;
      ctx.beginPath();
      ctx.arc(cx, cy, hazeR, 0, Math.PI * 2);
      ctx.fill();

      // Pointer tilt
      const targetTiltY = hover ? ((pointerX / width) - 0.5) * 1.2 : 0.16;
      const targetTiltX = hover ? ((pointerY / height) - 0.5) * -0.45 : 0.05;
      tiltY += (targetTiltY - tiltY) * Math.min(1, dt * 4.5);
      tiltX += (targetTiltX - tiltX) * Math.min(1, dt * 4.5);

      const yaw = reduced ? 0.2 : tiltY + Math.sin(time * 0.5) * 0.48;
      const pitch = reduced ? 0.05 : tiltX + Math.cos(time * 0.36) * 0.11;
      const cosY = Math.cos(yaw);
      const sinY = Math.sin(yaw);
      const cosX = Math.cos(pitch);
      const sinX = Math.sin(pitch);

      // Orbiting FFT-rippled musical dust
      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      ctx.font = '500 11px ui-monospace, "Cascadia Mono", Consolas, monospace';
      for (const o of orbiters) {
        const bandEnergy = Math.max(0, Math.sin(time * 4.2 + o.band * 0.65) * 0.5 + 0.5) * smoothBass;
        const a = o.angle + (reduced ? 0 : time * o.speed);
        const rad = unitScale * (o.radius + bandEnergy * 0.36 + beatPulse * 0.1);
        const ox = cx + Math.cos(a) * rad;
        const oy = cy + o.yOff * unitScale + Math.sin(a) * unitScale * 0.22;
        const tw = 0.4 + 0.6 * Math.sin(time * 2.4 + o.phase);
        ctx.globalAlpha = Math.min(1, 0.18 + tw * 0.34 + bandEnergy * 0.35);
        ctx.fillStyle = tw > 0.85 || bandEnergy > 0.45 ? "#f3ede6" : "#ff1f35";
        ctx.fillText(o.ch, ox, oy);
      }
      ctx.restore();

      const key = activeMode === "auto" ? order[autoIndex] : activeMode;
      const particles = shapeSets[key];
      const interactRadius = Math.min(width, height) * 0.24;
      const projected: { x: number; y: number; z: number; scale: number; band: number; p: VizParticle }[] = [];

      for (const p of particles) {
        const bandVal = Math.max(0, Math.sin(time * 5.0 + p.band * 0.55) * 0.5 + 0.5) * smoothBass;
        const boost = 1 + bandVal * 0.16 + beatPulse * 0.05;
        const x1 = p.bx * boost * cosY + p.bz * sinY;
        const z1 = -p.bx * boost * sinY + p.bz * cosY;
        const y2 = p.by * boost * cosX - z1 * sinX;
        const z2 = p.by * boost * sinX + z1 * cosX;

        const persp = 3.2 / (3.2 - z2);
        const sx = cx + x1 * unitScale * persp;
        const sy = cy + y2 * unitScale * persp;

        if (!reduced) {
          const dx = sx + p.ox - pointerX;
          const dy = sy + p.oy - pointerY;
          const dist = Math.hypot(dx, dy);
          if (hover && dist < interactRadius && dist > 1) {
            const force = (1 - dist / interactRadius) * 230;
            p.vx += (dx / dist) * force * dt * 7;
            p.vy += (dy / dist) * force * dt * 7;
          }
          p.vx += -p.ox * 28 * dt;
          p.vy += -p.oy * 28 * dt;
          const damp = Math.pow(0.06, dt);
          p.vx *= damp;
          p.vy *= damp;
          p.ox += p.vx * dt;
          p.oy += p.vy * dt;
        }

        projected.push({ x: sx + p.ox, y: sy + p.oy, z: z2, scale: persp, band: bandVal, p });
      }

      projected.sort((a, b) => a.z - b.z);

      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      const sf = Math.max(0.72, Math.min(1.12, width / 430));

      for (const item of projected) {
        const { p } = item;
        const depthNorm = Math.max(0, Math.min(1, (item.z + 0.65) / 1.3));
        const twinkle = 0.5 + 0.5 * Math.sin(time * 3.1 + p.glitterPhase);
        const isGlitter = p.tier === "rim" && (twinkle > 0.85 || beatPulse > 0.55);
        const fontSize = Math.max(8, Math.round(p.size * item.scale * sf * (1 + item.band * 0.16)));

        ctx.font = `${isGlitter ? 700 : 500} ${fontSize}px ui-monospace, "Cascadia Mono", Consolas, monospace`;

        if (isGlitter) {
          ctx.fillStyle = "#f3ede6";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = 12;
          ctx.globalAlpha = 0.98;
        } else if (p.tier === "core") {
          ctx.fillStyle = depthNorm > 0.54 ? "#ff1f35" : "#a80d1e";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = depthNorm > 0.58 ? 8 : 0;
          ctx.globalAlpha = Math.min(1, 0.56 + depthNorm * 0.42 + item.band * 0.1);
        } else if (p.tier === "rim") {
          ctx.fillStyle = depthNorm > 0.52 ? "#f3ede6" : "#ff4456";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = 6;
          ctx.globalAlpha = Math.min(1, 0.48 + depthNorm * 0.48 + item.band * 0.1);
        } else {
          ctx.fillStyle = "#6e0a15";
          ctx.shadowBlur = 0;
          ctx.globalAlpha = 0.28 + depthNorm * 0.34;
        }

        ctx.fillText(p.ch, item.x, item.y);
      }
      ctx.restore();

      // Beat & click glitter bursts
      for (let i = sparks.length - 1; i >= 0; i--) {
        const s = sparks[i];
        s.life -= dt * 1.4;
        if (s.life <= 0) {
          sparks.splice(i, 1);
          continue;
        }
        s.x += s.vx * dt;
        s.y += s.vy * dt;
        s.vx *= Math.pow(0.24, dt);
        s.vy += 38 * dt;

        ctx.save();
        ctx.globalAlpha = s.life;
        ctx.fillStyle = s.white ? "#f3ede6" : "#ff1f35";
        ctx.shadowColor = "#ff1f35";
        ctx.shadowBlur = 10;
        ctx.beginPath();
        ctx.arc(s.x, s.y, s.size * (0.35 + s.life * 0.65), 0, Math.PI * 2);
        ctx.fill();
        ctx.restore();
      }
    }
  };
}
