export interface ThemePalette {
  lightA: string;
  lightB: string;
}

export const PRESETS: { name: string; a: string; b: string }[] = [
  { name: "Neon Night", a: "#00e5ff", b: "#ff2bd6" },
  { name: "Solar Dusk", a: "#ffb800", b: "#ff3b5c" },
  { name: "Acid Signal", a: "#7cff6b", b: "#00d4ff" },
  { name: "Velvet Mist", a: "#b983ff", b: "#ff6ec7" }
];

type Listener = (p: ThemePalette) => void;

const listeners = new Set<Listener>();
let current: ThemePalette = { lightA: "#00e5ff", lightB: "#ff2bd6" };

function hexToRgb(hex: string): [number, number, number] {
  const clean = hex.replace("#", "");
  const n = parseInt(clean.length === 3 ? clean.replace(/(.)/g, "$1$1") : clean, 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

function rgbToHex(r: number, g: number, b: number): string {
  const c = (v: number) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, "0");
  return `#${c(r)}${c(g)}${c(b)}`;
}

function mixHex(h1: string, h2: string, t: number): string {
  const a = hexToRgb(h1);
  const b = hexToRgb(h2);
  return rgbToHex(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t);
}

export function getTheme(): ThemePalette {
  return current;
}

export function onThemeChange(fn: Listener): () => void {
  listeners.add(fn);
  return () => listeners.delete(fn);
}

export function setTheme(lightA: string, lightB: string): void {
  current = { lightA, lightB };
  const root = document.documentElement.style;
  const hi = mixHex(lightA, "#ffffff", 0.68);
  const mid = mixHex(lightA, lightB, 0.5);
  const shade = mixHex(mid, "#0b0812", 0.42);

  root.setProperty("--light-a", lightA);
  root.setProperty("--light-b", lightB);
  root.setProperty("--cel-hi", hi);
  root.setProperty("--cel-base", lightA);
  root.setProperty("--cel-shade", shade);

  listeners.forEach((fn) => fn(current));
}

export function mountColorPicker(triggerId: string, popoverId: string): void {
  const trigger = document.getElementById(triggerId);
  const popover = document.getElementById(popoverId);
  if (!trigger || !popover) return;

  const inputA = popover.querySelector<HTMLInputElement>("#pick-a");
  const inputB = popover.querySelector<HTMLInputElement>("#pick-b");

  popover.querySelectorAll<HTMLButtonElement>(".preset-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      const a = btn.dataset.a ?? "#00e5ff";
      const b = btn.dataset.b ?? "#ff2bd6";
      if (inputA) inputA.value = a;
      if (inputB) inputB.value = b;
      setTheme(a, b);
    });
  });

  const syncInputs = () => {
    if (inputA && inputB) setTheme(inputA.value, inputB.value);
  };
  inputA?.addEventListener("input", syncInputs);
  inputB?.addEventListener("input", syncInputs);

  trigger.addEventListener("click", (e) => {
    e.stopPropagation();
    popover.classList.toggle("open");
  });
  document.addEventListener("click", (e) => {
    if (!popover.contains(e.target as Node) && e.target !== trigger) {
      popover.classList.remove("open");
    }
  });
}
