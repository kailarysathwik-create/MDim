import * as THREE from "three";
import gsap from "gsap";
import { ScrollTrigger } from "gsap/ScrollTrigger";
import type { AudioSample } from "../core/audio";
import { OBJECT_NAMES, renderCelObjectCanvas, type CelPalette } from "./objectArt";

gsap.registerPlugin(ScrollTrigger);

export interface FisheyeObjectsController {
  update: (dt: number, audio: AudioSample) => void;
  dispose: () => void;
}

// Strictly black / crimson red / off-white cel palette (zero cyan/magenta)
const NOIR_CEL: CelPalette = {
  hi: "#f3ede6",
  base: "#ff1f35",
  shade: "#680914",
  ink: "#060404",
  rim: "#f3ede6"
};

const FISHEYE_VERT = /* glsl */ `
  varying vec2 vUv;
  void main() {
    vUv = uv;
    gl_Position = vec4(position.xy, 0.0, 1.0);
  }
`;

// Monochrome crimson/off-white fisheye barrel lens (zero RGB cyan/blue chromatic fringing!)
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

    float k = uStrength;
    vec2 warped = centered * (1.0 + k * r2 * 0.42);
    vec2 uv = warped * 0.5 + 0.5;

    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
      gl_FragColor = vec4(0.0, 0.0, 0.0, 0.0);
      return;
    }

    // Subtle monochrome red-channel optical halo (never cyan/blue)
    vec2 dir = normalize(centered + vec2(0.0001));
    float shift = k * r2 * 0.0034;
    vec4 centerCol = texture2D(tDiffuse, uv);
    vec4 edgeCol = texture2D(tDiffuse, clamp(uv + dir * shift, 0.0, 1.0));

    float lumBoost = max(centerCol.r, edgeCol.r * 0.85);
    vec3 rgb = mix(centerCol.rgb, vec3(lumBoost, centerCol.g * 0.5, centerCol.b * 0.5), smoothstep(0.35, 1.25, r) * 0.42);
    float alpha = max(centerCol.a, edgeCol.a * 0.55);

    float vig = smoothstep(1.38, 0.56, r);
    gl_FragColor = vec4(rgb * (0.7 + 0.3 * vig), alpha * (0.64 + 0.36 * vig));
  }
`;

function revealHeadOnce(track: HTMLElement): void {
  const head = document.getElementById("objects-head");
  if (!head || window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  const els = Array.from(head.children) as HTMLElement[];
  gsap.set(els, { opacity: 0, clipPath: "inset(0 100% 0 0)" });
  ScrollTrigger.create({
    trigger: track,
    start: "top 72%",
    once: true,
    onEnter: () => {
      gsap.to(els, {
        opacity: 1,
        clipPath: "inset(0 0% 0 0)",
        duration: 0.72,
        stagger: 0.14,
        ease: "power3.out"
      });
    }
  });
}

function mountCanvas2DFallback(track: HTMLElement, canvas: HTMLCanvasElement, labelEl: HTMLElement | null): FisheyeObjectsController {
  const ctx = canvas.getContext("2d");
  if (!ctx) return { update: () => undefined, dispose: () => undefined };

  let w = 0;
  let h = 0;
  let p = 0;
  let inView = false;
  let beatBounce = 0;

  const sprites = OBJECT_NAMES.map((name) => renderCelObjectCanvas(name, NOIR_CEL, 192));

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

  return {
    update: (dt: number, audio: AudioSample) => {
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
    },
    dispose: () => {
      io.disconnect();
      st.kill();
      window.removeEventListener("resize", resize);
    }
  };
}

/**
 * Lazy-loaded Three.js + monochrome red GLSL fisheye object tunnel (Dimension 04).
 */
export function mountFisheyeObjects(): FisheyeObjectsController {
  const track = document.getElementById("objects-track");
  const canvas = document.getElementById("objects-canvas") as HTMLCanvasElement | null;
  const labelEl = document.getElementById("active-object-name");
  if (!track || !canvas) return { update: () => undefined, dispose: () => undefined };

  revealHeadOnce(track);

  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  if (window.innerWidth < 768 || reduced) {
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

  // Pure crimson & off-white tunnel rings
  const ringGeo = new THREE.RingGeometry(0.9, 0.92, 64);
  const rings: THREE.Mesh[] = [];
  for (let i = 0; i < 4; i++) {
    const rMat = new THREE.MeshBasicMaterial({
      color: i % 2 === 0 ? 0xff1f35 : 0xf3ede6,
      transparent: true,
      opacity: i % 2 === 0 ? 0.18 : 0.08,
      side: THREE.DoubleSide
    });
    const m = new THREE.Mesh(ringGeo, rMat);
    m.position.z = -12 + i * 5;
    m.scale.setScalar(2.2 + i * 0.7);
    scene.add(m);
    rings.push(m);
  }

  // All 15 noir cel-shaded objects
  const planeGeo = new THREE.PlaneGeometry(1.75, 1.75);
  const textures: THREE.CanvasTexture[] = [];
  const meshes: { mesh: THREE.Mesh; baseAngle: number; baseZ: number; baseRadius: number }[] = [];

  OBJECT_NAMES.forEach((name, i) => {
    const tex = new THREE.CanvasTexture(renderCelObjectCanvas(name, NOIR_CEL, 256));
    tex.colorSpace = THREE.SRGBColorSpace;
    textures.push(tex);
    const mat = new THREE.MeshBasicMaterial({ map: tex, transparent: true, depthWrite: false });
    const mesh = new THREE.Mesh(planeGeo, mat);
    scene.add(mesh);
    meshes.push({
      mesh,
      baseAngle: i * 2.39996,
      baseZ: -i * 1.45,
      baseRadius: 1.65 + (i % 3) * 0.88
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
    onUpdate: (self) => { scrollP = self.progress; }
  });

  const chipEls = Array.from(document.querySelectorAll<HTMLElement>(".obj-chip"));
  let lastActive = -1;

  const smoothstep = (e0: number, e1: number, x: number) => {
    const t = Math.max(0, Math.min(1, (x - e0) / (e1 - e0)));
    return t * t * (3 - 2 * t);
  };

  return {
    update: (dt: number, audio: AudioSample) => {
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
        while (z > 5.2) z -= totalDepth;
        while (z < 5.2 - totalDepth) z += totalDepth;

        const tOut = Math.max(0, Math.min(1, (z + 12) / 17.2));
        const curveR = m.baseRadius * (0.42 + tOut * 1.15);
        const angle = m.baseAngle + smoothP * 1.45 + time * 0.14;
        m.mesh.position.set(Math.cos(angle) * curveR, Math.sin(angle) * curveR * 0.72, z);
        m.mesh.rotation.z = Math.sin(time * 0.9 + i) * 0.22;
        m.mesh.scale.setScalar((0.48 + tOut * 0.85) * (1 + audio.bass * 0.12 + beatSpring * 0.12));
        (m.mesh.material as THREE.MeshBasicMaterial).opacity = smoothstep(-15, -9, z) * smoothstep(5.2, 2.2, z);
      }

      rings.forEach((r, i) => {
        let rz = -12 + ((i * 5 + travel * 0.7) % 20);
        if (rz > 5) rz -= 20;
        r.position.z = rz;
        r.rotation.z = time * (i % 2 === 0 ? 0.12 : -0.1);
      });

      postMat.uniforms.uStrength.value = 0.36 + audio.bass * 0.24 + beatSpring * 0.22;

      renderer.setRenderTarget(rt);
      renderer.clear();
      renderer.render(scene, camera);
      renderer.setRenderTarget(null);
      renderer.clear();
      renderer.render(postScene, postCam);
    },
    dispose: () => {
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
