import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";

gsap.registerPlugin(ScrollTrigger);

type NoteShape = "treble" | "eighth" | "beamed" | "auto";
type ConcreteShape = Exclude<NoteShape, "auto">;

interface ShapeSlot {
  x: number;
  y: number;
  z: number;
  ch: string;
  tier: "core" | "rim" | "shade";
  glitterPhase: number;
  size: number;
  band: number;
}

interface ParticleState {
  ox: number;
  oy: number;
  oz: number;
  vx: number;
  vy: number;
  vz: number;
  dirX: number;
  dirY: number;
  dirZ: number;
}

const ASCII_CORE = "@#%*";
const ASCII_RIM = "*+~=";
const ASCII_SHADE = ":.-";
const PARTICLE_COUNT = 460;
const AUTO_CYCLE_SECONDS = 5.5;
const MORPH_DURATION_SECONDS = 1.55;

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

function makeSlot(x: number, y: number, z: number, tier: ShapeSlot["tier"], idx: number, boost = 0): ShapeSlot {
  const pool = tier === "core" ? ASCII_CORE : tier === "rim" ? ASCII_RIM : ASCII_SHADE;
  return {
    x,
    y,
    z,
    ch: pool[idx % pool.length],
    tier,
    glitterPhase: (idx * 0.71) % (Math.PI * 2),
    size: (tier === "rim" ? 13 : tier === "core" ? 11.5 : 9.5) + boost,
    band: Math.max(0, Math.min(15, Math.floor(((1.2 - y) / 2.4) * 16)))
  };
}

function normalizeToCount(raw: ShapeSlot[], count: number): ShapeSlot[] {
  const result: ShapeSlot[] = [];
  for (let i = 0; i < count; i++) {
    const pos = (i * (raw.length - 1)) / Math.max(1, count - 1);
    result.push(raw[Math.max(0, Math.min(raw.length - 1, Math.round(pos)))]);
  }
  return result;
}

function buildTrebleClef(): ShapeSlot[] {
  const list: ShapeSlot[] = [];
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
        const tier: ShapeSlot["tier"] = sa > 0.52 || ca > 0.72 ? "rim" : sa > -0.25 ? "core" : "shade";
        list.push(makeSlot(p[0] + nx * ca * rad, p[1] + ny * ca * rad, p[2] + sa * rad * 1.15, tier, idx++));
      }
    }
  };

  emitTube(spiral, 0.082, (u) => 0.7 + 0.55 * Math.sin(u * Math.PI), 5);
  emitTube(spine, 0.072, (u) => 0.75 + 0.45 * Math.sin(Math.min(1, u * 1.35) * Math.PI), 5);

  for (const z of [-0.12, 0, 0.12]) {
    const zf = Math.sqrt(Math.max(0.2, 1 - (z / 0.16) ** 2));
    for (let i = 0; i < 8; i++) {
      const a = (i / 8) * Math.PI * 2;
      const tier: ShapeSlot["tier"] = z > 0.04 ? "rim" : z >= -0.04 ? "core" : "shade";
      list.push(makeSlot(-0.32 + Math.cos(a) * 0.11 * zf, 0.94 + Math.sin(a) * 0.11 * zf, -0.06 + z, tier, idx++, 0.6));
    }
  }
  return list;
}

function buildEighthNote(): ShapeSlot[] {
  const list: ShapeSlot[] = [];
  let idx = 0;

  for (const z of [-0.24, -0.12, 0, 0.12, 0.24]) {
    const zf = Math.sqrt(Math.max(0.08, 1 - (z / 0.28) ** 2));
    for (let r = 0.26; r <= 1.01; r += 0.28) {
      const cnt = Math.max(6, Math.round(16 * r * zf));
      for (let i = 0; i < cnt; i++) {
        const a = (i / cnt) * Math.PI * 2 + z * 2;
        const ex = Math.cos(a) * 0.55 * r * zf;
        const ey = Math.sin(a) * 0.36 * r * zf;
        const tier: ShapeSlot["tier"] = r > 0.8 ? "rim" : z >= 0 ? "core" : "shade";
        list.push(makeSlot(ex * 0.9 - ey * 0.43 - 0.16, ex * 0.43 + ey * 0.9 + 0.62, z, tier, idx++));
      }
    }
  }

  for (let t = 0; t <= 1.001; t += 0.055) {
    const y = 0.56 - t * 1.54;
    for (let s = 0; s < 7; s++) {
      const a = (s / 7) * Math.PI * 2;
      const tier: ShapeSlot["tier"] = s === 1 || s === 2 ? "rim" : Math.sin(a) > -0.05 ? "core" : "shade";
      list.push(makeSlot(0.3 + Math.cos(a) * 0.09, y, Math.sin(a) * 0.1, tier, idx++));
    }
  }

  for (let u = 0; u <= 1.001; u += 0.045) {
    const fx = 0.32 + Math.sin(u * Math.PI * 0.86) * 0.78 + u * 0.14;
    const fy = -0.96 + u * 0.9 + Math.pow(u, 2.2) * 0.24;
    const fz = Math.sin(u * Math.PI) * 0.22;
    const rw = (1 - Math.abs(u - 0.42) * 0.95) * 0.25 + 0.08;
    for (let v = -1; v <= 1.01; v += 0.48) {
      const tier: ShapeSlot["tier"] = Math.abs(v) > 0.75 ? "rim" : v < 0 ? "core" : "shade";
      list.push(makeSlot(fx + v * 0.04, fy + v * rw * 0.62, fz + v * 0.08, tier, idx++));
    }
  }
  return list;
}

function buildBeamedNotes(): ShapeSlot[] {
  const list: ShapeSlot[] = [];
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
          const tier: ShapeSlot["tier"] = r > 0.78 ? "rim" : z >= 0 ? "core" : "shade";
          list.push(makeSlot(hx + ex * 0.9 - ey * 0.42, hy + ex * 0.42 + ey * 0.9, z, tier, idx++));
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
        const tier: ShapeSlot["tier"] = s === 1 ? "rim" : Math.sin(a) > 0 ? "core" : "shade";
        list.push(makeSlot(sx + Math.cos(a) * 0.075, y, Math.sin(a) * 0.085, tier, idx++));
      }
    }
  }

  for (const bOff of [0, 0.28]) {
    for (let u = 0; u <= 1.001; u += 0.045) {
      const bx = -0.24 + u * 1.08;
      const by = -0.76 - u * 0.26 + bOff;
      for (let v = -0.09; v <= 0.091; v += 0.09) {
        for (let z = -0.1; z <= 0.101; z += 0.1) {
          const tier: ShapeSlot["tier"] = v < -0.04 || z > 0.05 ? "rim" : z >= 0 ? "core" : "shade";
          list.push(makeSlot(bx, by + v, z, tier, idx++));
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
  if (!section || !canvas) return { update: () => {} };

  const ctx = canvas.getContext("2d");
  if (!ctx) return { update: () => {} };

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const shapeSets: Record<ConcreteShape, ShapeSlot[]> = {
    treble: normalizeToCount(buildTrebleClef(), PARTICLE_COUNT),
    eighth: normalizeToCount(buildEighthNote(), PARTICLE_COUNT),
    beamed: normalizeToCount(buildBeamedNotes(), PARTICLE_COUNT)
  };

  // Precomputed deterministic scatter directions
  const states: ParticleState[] = Array.from({ length: PARTICLE_COUNT }, (_, i) => {
    const a = ((i * 2.399963) % (Math.PI * 2));
    const z = ((i * 0.618034) % 1) * 2 - 1;
    const r = Math.sqrt(Math.max(0.05, 1 - z * z));
    return { ox: 0, oy: 0, oz: 0, vx: 0, vy: 0, vz: 0, dirX: Math.cos(a) * r, dirY: Math.sin(a) * r, dirZ: z };
  });

  const order: ConcreteShape[] = ["treble", "eighth", "beamed"];
  let activeMode: NoteShape = "treble";
  let fromShape: ConcreteShape = "treble";
  let toShape: ConcreteShape = "treble";
  let morphProgress = 1;
  let autoIndex = 0;
  let autoTimer = 0;
  let beatPulse = 0;
  let time = 0;
  let width = 460;
  let height = 460;
  let isVisible = false;

  const startMorphTo = (next: ConcreteShape) => {
    if (next === toShape) return;
    fromShape = toShape;
    toShape = next;
    morphProgress = 0;
    for (let i = 0; i < PARTICLE_COUNT; i++) {
      const st = states[i];
      st.vx += st.dirX * 0.65;
      st.vy += st.dirY * 0.65;
      st.vz += st.dirZ * 0.55;
    }
  };

  const triggerSoundShockwave = (power: number) => {
    beatPulse = 1;
    const toSlots = shapeSets[toShape];
    for (let i = 0; i < PARTICLE_COUNT; i++) {
      const st = states[i];
      const p = toSlots[i];
      const len = Math.hypot(p.x, p.y, p.z) || 1;
      const force = power * (0.75 + ((i * 13) % 7) * 0.08);
      st.vx += ((p.x / len) * 0.72 + st.dirX * 0.28) * force;
      st.vy += ((p.y / len) * 0.72 + st.dirY * 0.28) * force;
      st.vz += ((p.z / len) * 0.72 + st.dirZ * 0.28) * force;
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
    if (mode === "auto") {
      autoIndex = (order.indexOf(toShape) + 1) % order.length;
      startMorphTo(order[autoIndex]);
    } else {
      startMorphTo(mode);
    }
  };

  buttons.forEach((btn) => {
    btn.addEventListener("click", () => {
      const note = btn.dataset.note as NoteShape | undefined;
      if (note) setActiveMode(note);
    });
  });

  // Clicking the note fires a manual sound-style shockwave!
  canvas.addEventListener("pointerdown", () => {
    if (!reduced) triggerSoundShockwave(2.8);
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
      time += sample.playing ? dt : dt * 0.45;

      if (activeMode === "auto") {
        autoTimer += dt;
        if (autoTimer >= AUTO_CYCLE_SECONDS) {
          autoTimer = 0;
          autoIndex = (autoIndex + 1) % order.length;
          startMorphTo(order[autoIndex]);
        }
      }

      if (morphProgress < 1) {
        morphProgress = Math.min(1, morphProgress + dt / MORPH_DURATION_SECONDS);
      }

      const playing = sample.playing;
      const bass = sample.bass;
      const bands = sample.bands;

      if (sample.beat && playing && !reduced) {
        triggerSoundShockwave(1.9 + bass * 2.8);
      } else {
        beatPulse = Math.max(0, beatPulse - dt * 4.8);
      }

      ctx.clearRect(0, 0, width, height);

      const cx = width * 0.5;
      const cy = height * 0.5 + (reduced ? 0 : Math.sin(time * 1.05) * 5);
      const unitScale = Math.min(width, height) * 0.33;

      // Ambient crimson haze swelling gently with bass & beat shockwave
      const hazeR = unitScale * (1.7 + bass * 0.38 + beatPulse * 0.24);
      const haze = ctx.createRadialGradient(cx, cy, 0, cx, cy, hazeR);
      haze.addColorStop(0, `rgba(255, 31, 53, ${(0.2 + bass * 0.26 + beatPulse * 0.22).toFixed(3)})`);
      haze.addColorStop(0.45, "rgba(130, 10, 22, 0.1)");
      haze.addColorStop(1, "rgba(6, 4, 4, 0)");
      ctx.fillStyle = haze;
      ctx.beginPath();
      ctx.arc(cx, cy, hazeR, 0, Math.PI * 2);
      ctx.fill();

      const yaw = reduced ? 0.18 : Math.sin(time * 0.5) * 0.48 + 0.16;
      const pitch = reduced ? 0.05 : Math.cos(time * 0.36) * 0.1 + 0.05;
      const cosY = Math.cos(yaw);
      const sinY = Math.sin(yaw);
      const cosX = Math.cos(pitch);
      const sinX = Math.sin(pitch);

      const fromSlots = shapeSets[fromShape];
      const toSlots = shapeSets[toShape];
      const mEase = morphProgress * morphProgress * (3 - 2 * morphProgress);
      const midArc = Math.sin(morphProgress * Math.PI);
      const damp = Math.pow(0.055, dt);

      const projected: { x: number; y: number; z: number; scale: number; dispNorm: number; band: number; p: ShapeSlot }[] = [];

      for (let i = 0; i < PARTICLE_COUNT; i++) {
        const fa = fromSlots[i];
        const tb = toSlots[i];
        const st = states[i];

        // Staggered 1-to-1 morphing: present note unravels and reforms cleanly into the next note!
        const stagger = ((i % 19) / 19) * 0.28;
        const localM = Math.max(0, Math.min(1, (morphProgress - stagger * 0.6) / (1 - stagger * 0.6)));
        const lmEase = localM * localM * (3 - 2 * localM);

        let tx = fa.x + (tb.x - fa.x) * lmEase;
        let ty = fa.y + (tb.y - fa.y) * lmEase;
        let tz = fa.z + (tb.z - fa.z) * lmEase;

        if (midArc > 0.001 && !reduced) {
          const swirlA = midArc * 1.65 * (i % 2 === 0 ? 1 : -1);
          const sc = Math.cos(swirlA);
          const ss = Math.sin(swirlA);
          const rx = tx * sc - tz * ss;
          const rz = tx * ss + tz * sc;
          const puff = midArc * 0.28;
          tx = rx + st.dirX * puff;
          ty += st.dirY * puff * 0.65;
          tz = rz + st.dirZ * puff;
        }

        // SOUND REPLACES CURSOR: FFT frequency energy pushes each particle outward & springs snap it back!
        const bandVal = playing ? (bands[tb.band] ?? 0) : 0;
        if (playing && !reduced && bandVal > 0.22) {
          const len = Math.hypot(tx, ty, tz) || 1;
          const push = (bandVal - 0.22) * 3.8 * dt;
          st.vx += ((tx / len) * 0.65 + st.dirX * 0.35) * push;
          st.vy += ((ty / len) * 0.65 + st.dirY * 0.35) * push;
          st.vz += ((tz / len) * 0.65 + st.dirZ * 0.35) * push;
        }

        st.vx += -st.ox * 30 * dt;
        st.vy += -st.oy * 30 * dt;
        st.vz += -st.oz * 30 * dt;
        st.vx *= damp;
        st.vy *= damp;
        st.vz *= damp;
        st.ox = Math.max(-0.95, Math.min(0.95, st.ox + st.vx * dt));
        st.oy = Math.max(-0.95, Math.min(0.95, st.oy + st.vy * dt));
        st.oz = Math.max(-0.95, Math.min(0.95, st.oz + st.vz * dt));

        const bx = tx + st.ox;
        const by = ty + st.oy;
        const bz = tz + st.oz;

        const x1 = bx * cosY + bz * sinY;
        const z1 = -bx * sinY + bz * cosY;
        const y2 = by * cosX - z1 * sinX;
        const z2 = by * sinX + z1 * cosX;
        const persp = 3.2 / (3.2 - z2);
        const disp = Math.hypot(st.ox, st.oy, st.oz);

        projected.push({
          x: cx + x1 * unitScale * persp,
          y: cy + y2 * unitScale * persp,
          z: z2,
          scale: persp,
          dispNorm: Math.min(1, disp / 0.35),
          band: bandVal,
          p: mEase >= 0.5 ? tb : fa
        });
      }

      projected.sort((a, b) => a.z - b.z);

      ctx.save();
      ctx.textAlign = "center";
      ctx.textBaseline = "middle";
      const sf = Math.max(0.75, Math.min(1.12, width / 430));

      for (const item of projected) {
        const { p } = item;
        const depthNorm = Math.max(0, Math.min(1, (item.z + 0.65) / 1.3));
        const twinkle = 0.5 + 0.5 * Math.sin(time * 3.1 + p.glitterPhase);
        const isLit = (p.tier === "rim" && twinkle > 0.85) || item.dispNorm > 0.52 || (midArc > 0.45 && p.tier === "rim");
        const fontSize = Math.max(8, Math.round(p.size * item.scale * sf * (1 + item.dispNorm * 0.16 + item.band * 0.1)));
        ctx.font = `${isLit ? 700 : 500} ${fontSize}px ui-monospace, "Cascadia Mono", Consolas, monospace`;

        if (isLit) {
          ctx.fillStyle = "#f3ede6";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = 12;
          ctx.globalAlpha = Math.min(1, 0.86 + item.dispNorm * 0.14);
        } else if (p.tier === "core") {
          ctx.fillStyle = depthNorm > 0.52 ? "#ff1f35" : "#a80d1e";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = depthNorm > 0.56 ? 8 : 0;
          ctx.globalAlpha = 0.56 + depthNorm * 0.42;
        } else if (p.tier === "rim") {
          ctx.fillStyle = depthNorm > 0.48 ? "#f3ede6" : "#ff4456";
          ctx.shadowColor = "#ff1f35";
          ctx.shadowBlur = 6;
          ctx.globalAlpha = 0.48 + depthNorm * 0.48;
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
