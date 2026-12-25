import * as THREE from "three";
import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";
import { onThemeChange } from "../core/theme";
import { OBJECT_NAMES, renderCelObjectCanvas, type CelPalette } from "./objectArt";

gsap.registerPlugin(ScrollTrigger);

export interface FisheyeObjectsController {
  update: (dt: number, audio: AudioSample) => void;
  dispose: () => void;
}

function readCelPalette(): CelPalette {
  const s = getComputedStyle(document.documentElement);
  return {
    hi: s.getPropertyValue("--cel-hi").trim() || "#a8f6ff",
    base: s.getPropertyValue("--cel-base").trim() || "#00e5ff",
    shade: s.getPropertyValue("--cel-shade").trim() || "#4c2d8f",
    ink: "#0b0812",
    rim: "#f6f0ff"
  };
}

const FISHEYE_VERT = /* glsl */ `
  varying vec2 vUv;
  void main() {
    vUv = uv;
    gl_Position = vec4(position.xy, 0.0, 1.0);
  }
`;

const FISHEYE_FRAG = /* glsl */ `
  uniform sampler2D tDiffuse;
  uniform float uStrength;
  uniform float uAspect;
  varying vec2 vUv;

  void main() {
    vec2 centered = vUv * 2.0 - 1.0;
    vec2 asp = vec2(centered.x * uAspect, centered.y);
    float r2 = dot(asp, asp);
    float r = sqrt(r2);

    // Barrel distortion keeping the center calm and curving outer objects past the lens
    float k = uStrength;
    vec2 warped = centered * (1.0 + k * r2 * 0.42);
    vec2 uv = warped * 0.5 + 0.5;

    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
      gl_FragColor = vec4(0.0, 0.0, 0.0, 0.0);
      return;
    }

    // Radial chromatic aberration capped subtly (<= 3px equivalent near corners)
    vec2 dir = normalize(centered + vec2(0.0001));
    float ca = k * r2 * 0.0042;
    vec4 colR = texture2D(tDiffuse, clamp(uv + dir * ca, 0.0, 1.0));
    vec4 colG = texture2D(tDiffuse, uv);
    vec4 colB = texture2D(tDiffuse, clamp(uv - dir * ca, 0.0, 1.0));

    vec3 rgb = vec3(colR.r, colG.g, colB.b);
    float alpha = max(max(colR.a, colG.a), colB.a);

    // Slight radial vignette darkening far lens edges
    float vig = smoothstep(1.38, 0.58, r);
    gl_FragColor = vec4(rgb * (0.72 + 0.28 * vig), alpha * (0.65 + 0.35 * vig));
  }
`;

function mountCanvas2DFallback(track: HTMLElement, canvas: HTMLCanvasElement, labelEl: HTMLElement | null): FisheyeObjectsController {
  const ctx = canvas.getContext("2d");
  if (!ctx) return { update: () => undefined, dispose: () => undefined };

  let w = 0;
  let h = 0;
  let p = 0;
  let inView = false;
  let beatBounce = 0;
  let sprites: HTMLCanvasElement[] = [];

  const rebuildSprites = () => {
    const pal = readCelPalette();
    sprites = OBJECT_NAMES.map((name) => renderCelObjectCanvas(name, pal, 192));
  };
  rebuildSprites();
  const unsub = onThemeChange(rebuildSprites);

  const resize = () => {
    const dpr = Math.min(window.devicePixelRatio || 1, 1.5);
    w = canvas.clientWidth || window.innerWidth;
    h = canvas.clientHeight || window.innerHeight;
    canvas.width = Math.floor(w * dpr);
    canvas.height = Math.floor(h * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  };
  resize();
  window.addEventListener("resize", resize, { passive: true });

  const io = new IntersectionObserver((e) => { inView = e.some((x) => x.isIntersecting); }, { threshold: 0.01 });
  io.observe(track);

  const st = ScrollTrigger.create({
    trigger: track,
    start: "top bottom",
    end: "bottom top",
    scrub: 0.4,
    onUpdate: (self) => { p = self.progress; }
  });

  const update = (dt: number, audio: AudioSample) => {
    if (!inView) return;
    if (audio.beat) beatBounce = 1;
    else beatBounce = Math.max(0, beatBounce - dt * 5.2);

    ctx.clearRect(0, 0, w, h);
    const activeIdx = Math.min(OBJECT_NAMES.length - 1, Math.floor(p * OBJECT_NAMES.length));
    if (labelEl) labelEl.textContent = OBJECT_NAMES[activeIdx];

    for (let i = 0; i < sprites.length; i++) {
      const z = ((i / sprites.length) - p * 1.45 + 2) % 1;
      const depth = Math.pow(1 - z, 1.85);
      if (depth < 0.06 || depth > 0.99) continue;

      const angle = i * 2.39996 + p * 0.9;
      const radius = Math.min(w, h) * (0.06 + depth * 0.56);
      const sx = w * 0.5 + Math.cos(angle) * radius;
      const sy = h * 0.5 + Math.sin(angle) * radius * 0.85;
      const size = (28 + depth * 118) * (1 + beatBounce * 0.08);
      const alpha = Math.sin(Math.min(1, z) * Math.PI);

      ctx.save();
      ctx.globalAlpha = alpha;
      ctx.translate(sx, sy);
      ctx.rotate(Math.sin(p * 3 + i) * 0.25);
      ctx.drawImage(sprites[i], -size * 0.5, -size * 0.5, size, size);
      ctx.restore();
    }
  };

  return {
    update,
    dispose: () => {
      unsub();
      io.disconnect();
      st.kill();
      window.removeEventListener("resize", resize);
    }
  };
}

/**
 * Lazy-loaded Three.js + GLSL fisheye object tunnel (Dimension 04).
 * Automatically falls back to a smooth Canvas2D curved-depth pass on mobile (< 768px) or if WebGL is unavailable.
 */
export function mountFisheyeObjects(): FisheyeObjectsController {
  const track = document.getElementById("objects-track");
  const canvas = document.getElementById("objects-canvas") as HTMLCanvasElement | null;
  const labelEl = document.getElementById("active-object-name");
  if (!track || !canvas) return { update: () => undefined, dispose: () => undefined };

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const isMobile = window.innerWidth < 768;

  if (isMobile || reduced) {
    return mountCanvas2DFallback(track, canvas, labelEl);
  }

  let renderer: THREE.WebGLRenderer;
  try {
    renderer = new THREE.WebGLRenderer({ canvas, alpha: true, antialias: true, powerPreference: "high-performance" });
  } catch {
    return mountCanvas2DFallback(track, canvas, labelEl);
  }

  const dpr = Math.min(window.devicePixelRatio || 1, 2);
  let w = canvas.clientWidth || window.innerWidth;
  let h = canvas.clientHeight || window.innerHeight;
  renderer.setPixelRatio(dpr);
  renderer.setSize(w, h, false);
  renderer.setClearColor(0x000000, 0);

  const rt = new THREE.WebGLRenderTarget(Math.floor(w * dpr), Math.floor(h * dpr), {
    minFilter: THREE.LinearFilter,
    magFilter: THREE.LinearFilter,
    format: THREE.RGBAFormat
  });

  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(58, w / Math.max(1, h), 0.1, 45);
  camera.position.z = 6.2;

  const postScene = new THREE.Scene();
  const postCam = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
  const postMat = new THREE.ShaderMaterial({
    vertexShader: FISHEYE_VERT,
    fragmentShader: FISHEYE_FRAG,
    transparent: true,
    uniforms: {
      tDiffuse: { value: rt.texture },
      uStrength: { value: 0.42 },
      uAspect: { value: w / Math.max(1, h) }
    }
  });
  postScene.add(new THREE.Mesh(new THREE.PlaneGeometry(2, 2), postMat));

  // Create subtle ambient ring particles for depth perception
  const ringGeo = new THREE.RingGeometry(0.9, 0.93, 64);
  const rings: THREE.Mesh[] = [];
  for (let i = 0; i < 4; i++) {
    const rMat = new THREE.MeshBasicMaterial({
      color: i % 2 === 0 ? 0x00e5ff : 0xff2bd6,
      transparent: true,
      opacity: 0.14,
      side: THREE.DoubleSide
    });
    const m = new THREE.Mesh(ringGeo, rMat);
    m.position.z = -12 + i * 5;
    m.scale.setScalar(2.2 + i * 0.7);
    scene.add(m);
    rings.push(m);
  }

  // Create all 15 cel-shaded vector object planes arranged in a spiral tunnel
  const planeGeo = new THREE.PlaneGeometry(1.75, 1.75);
  const textures: THREE.CanvasTexture[] = [];
  const meshes: { mesh: THREE.Mesh; baseAngle: number; baseZ: number; baseRadius: number }[] = [];

  const pal0 = readCelPalette();
  OBJECT_NAMES.forEach((name, i) => {
    const art = renderCelObjectCanvas(name, pal0, 256);
    const tex = new THREE.CanvasTexture(art);
    tex.colorSpace = THREE.SRGBColorSpace;
    textures.push(tex);

    const mat = new THREE.MeshBasicMaterial({ map: tex, transparent: true, depthWrite: false });
    const mesh = new THREE.Mesh(planeGeo, mat);
    const baseAngle = i * 2.39996;
    const baseRadius = 1.65 + (i % 3) * 0.88;
    const baseZ = -i * 1.45;
    scene.add(mesh);
    meshes.push({ mesh, baseAngle, baseZ, baseRadius });
  });

  const unsubTheme = onThemeChange((theme) => {
    const pal = readCelPalette();
    OBJECT_NAMES.forEach((name, i) => {
      const next = renderCelObjectCanvas(name, pal, 256);
      textures[i].image = next;
      textures[i].needsUpdate = true;
    });
    rings.forEach((r, i) => {
      (r.material as THREE.MeshBasicMaterial).color.set(i % 2 === 0 ? theme.lightA : theme.lightB);
    });
  });

  const resize = () => {
    w = canvas.clientWidth || window.innerWidth;
    h = canvas.clientHeight || window.innerHeight;
    const curDpr = Math.min(window.devicePixelRatio || 1, 2);
    renderer.setPixelRatio(curDpr);
    renderer.setSize(w, h, false);
    rt.setSize(Math.floor(w * curDpr), Math.floor(h * curDpr));
    camera.aspect = w / Math.max(1, h);
    camera.updateProjectionMatrix();
    postMat.uniforms.uAspect.value = w / Math.max(1, h);
  };
  window.addEventListener("resize", resize, { passive: true });

  let scrollP = 0;
  let smoothP = 0;
  let inView = false;
  let beatSpring = 0;
  let time = 0;

  const io = new IntersectionObserver((entries) => {
    inView = entries.some((e) => e.isIntersecting);
  }, { threshold: 0.01 });
  io.observe(track);

  const st = ScrollTrigger.create({
    trigger: track,
    start: "top bottom",
    end: "bottom top",
    scrub: 0.35,
    onUpdate: (self) => {
      scrollP = self.progress;
    }
  });

  // Highlight active chip label
  const chipEls = Array.from(document.querySelectorAll<HTMLElement>(".obj-chip"));
  let lastActive = -1;

  const update = (dt: number, audio: AudioSample) => {
    if (!inView) return;

    time += dt;
    smoothP += (scrollP - smoothP) * Math.min(1, dt * 7);
    if (audio.beat) beatSpring = 1;
    else beatSpring = Math.max(0, beatSpring - dt * 5.2);

    const travel = smoothP * 22.0;
    const activeIdx = Math.min(OBJECT_NAMES.length - 1, Math.max(0, Math.floor(smoothP * OBJECT_NAMES.length)));
    if (activeIdx !== lastActive) {
      lastActive = activeIdx;
      if (labelEl) labelEl.textContent = OBJECT_NAMES[activeIdx];
      chipEls.forEach((chip, i) => chip.classList.toggle("active", i === activeIdx));
    }

    const totalDepth = OBJECT_NAMES.length * 1.45;
    for (let i = 0; i < meshes.length; i++) {
      const m = meshes[i];
      let z = m.baseZ + travel;
      // Wrap smoothly through tunnel range [-16.5 .. 5.2]
      while (z > 5.2) z -= totalDepth;
      while (z < 5.2 - totalDepth) z += totalDepth;

      const tOut = Math.max(0, Math.min(1, (z + 12) / 17.2));
      const curveR = m.baseRadius * (0.42 + tOut * 1.15);
      const angle = m.baseAngle + smoothP * 1.45 + time * 0.14;

      m.mesh.position.set(
        Math.cos(angle) * curveR,
        Math.sin(angle) * curveR * 0.72,
        z
      );
      m.mesh.rotation.z = Math.sin(time * 0.9 + i) * 0.22;
      const pulse = 1 + audio.bass * 0.12 + beatSpring * 0.12;
      const scale = (0.48 + tOut * 0.85) * pulse;
      m.mesh.scale.setScalar(scale);

      const mat = m.mesh.material as THREE.MeshBasicMaterial;
      mat.opacity = Math.max(0, Math.min(1, smoothstep(-15, -9, z) * smoothstep(5.2, 2.2, z)));
    }

    rings.forEach((r, i) => {
      let rz = -12 + ((i * 5 + travel * 0.7) % 20);
      if (rz > 5) rz -= 20;
      r.position.z = rz;
      r.rotation.z = time * (i % 2 === 0 ? 0.12 : -0.1);
    });

    // Live GLSL fisheye strength reacts gently to bass & beats
    postMat.uniforms.uStrength.value = 0.36 + audio.bass * 0.24 + beatSpring * 0.22;

    renderer.setRenderTarget(rt);
    renderer.clear();
    renderer.render(scene, camera);
    renderer.setRenderTarget(null);
    renderer.clear();
    renderer.render(postScene, postCam);
  };

  function smoothstep(edge0: number, edge1: number, x: number): number {
    const t = Math.max(0, Math.min(1, (x - edge0) / (edge1 - edge0)));
    return t * t * (3 - 2 * t);
  }

  return {
    update,
    dispose: () => {
      unsubTheme();
      io.disconnect();
      st.kill();
      window.removeEventListener("resize", resize);
      textures.forEach((t) => t.dispose());
      planeGeo.dispose();
      ringGeo.dispose();
      rt.dispose();
      postMat.dispose();
      renderer.dispose();
    }
  };
}
