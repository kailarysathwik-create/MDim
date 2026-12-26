/**
 * Zero-dependency headless Chrome + CDP -> FFmpeg renderer for MDim Launch Video.
 *
 * Usage:
 *   node render.mjs --stills                           # Fast keyframe audit PNGs in out/stills/
 *   node render.mjs --out out/MDim-Launch-1080p.mp4    # Full 1920x1080 @ 30fps H.264/AAC MP4
 *   node render.mjs --w 1080 --h 1920 --out out/MDim-Launch-9x16.mp4
 */
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');

const args = process.argv.slice(2);
const flagVal = (name, def) => {
  const i = args.indexOf(name);
  return i >= 0 && args[i + 1] ? args[i + 1] : def;
};
const hasFlag = (name) => args.includes(name);

const STILLS_MODE = hasFlag('--stills');
const W = parseInt(flagVal('--w', STILLS_MODE ? '1280' : '1920'), 10);
const H = parseInt(flagVal('--h', STILLS_MODE ? '720' : '1080'), 10);
const FPS = parseInt(flagVal('--fps', '30'), 10);
const PAGE = flagVal('--page', 'index.html');
const OUT_MP4 = path.resolve(__dirname, flagVal('--out', 'out/MDim-Launch-1080p.mp4'));
const SCORE_WAV = path.join(__dirname, 'score.wav');

const CHROME_CANDIDATES = [
  'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
  'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
  'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
];
const CHROME = CHROME_CANDIDATES.find((p) => fs.existsSync(p));
if (!CHROME) throw new Error('Chrome/Edge not found.');

const FFMPEG_CANDIDATES = [
  'ffmpeg',
  'C:\\Users\\GOPI GUNDLAPLLI\\AppData\\Local\\Microsoft\\WinGet\\Packages\\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\\ffmpeg-9.0.2-full_build\\bin\\ffmpeg.exe',
];
const FFMPEG = FFMPEG_CANDIDATES.find((p) => p === 'ffmpeg' || fs.existsSync(p));

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'application/javascript; charset=utf-8',
  '.mjs': 'application/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.svg': 'image/svg+xml',
  '.wav': 'audio/wav',
};

function startServer() {
  return new Promise((resolve) => {
    const server = http.createServer((req, res) => {
      const urlPath = decodeURIComponent((req.url || '/').split('?')[0]);
      let filePath;
      if (urlPath.startsWith('/three/')) {
        filePath = path.join(ROOT, 'web', 'node_modules', 'three', 'build', urlPath.slice('/three/'.length));
      } else if (urlPath.startsWith('/three-addons/')) {
        filePath = path.join(ROOT, 'web', 'node_modules', 'three', 'examples', 'jsm', urlPath.slice('/three-addons/'.length));
      } else if (urlPath === '/assets/MDim-logo.png') {
        filePath = path.join(ROOT, 'MDim-logo.png');
      } else if (urlPath === '/assets/MDim-banner.png') {
        filePath = path.join(ROOT, 'MDim-banner.png');
      } else {
        const clean = urlPath === '/' ? 'index.html' : urlPath.replace(/^\/+/, '');
        filePath = path.join(__dirname, clean);
      }

      fs.readFile(filePath, (err, data) => {
        if (err) {
          res.writeHead(404);
          res.end(`Not found: ${urlPath}`);
          return;
        }
        const ext = path.extname(filePath).toLowerCase();
        res.writeHead(200, { 'Content-Type': MIME[ext] || 'application/octet-stream', 'Cache-Control': 'no-cache' });
        res.end(data);
      });
    });
    server.listen(0, '127.0.0.1', () => {
      const addr = server.address();
      resolve({ server, port: addr.port });
    });
  });
}

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms));
}

async function connectCDP(port) {
  let targets = [];
  for (let i = 0; i < 60; i++) {
    try {
      const r = await fetch(`http://127.0.0.1:${port}/json/list`);
      if (r.ok) {
        targets = await r.json();
        const page = targets.find((t) => t.type === 'page');
        if (page?.webSocketDebuggerUrl) {
          return page.webSocketDebuggerUrl;
        }
      }
    } catch {}
    await sleep(150);
  }
  throw new Error('Timed out waiting for Chrome DevTools target.');
}

function createCDPSession(wsUrl) {
  const ws = new WebSocket(wsUrl);
  let nextId = 1;
  const pending = new Map();
  ws.addEventListener('message', (ev) => {
    const msg = JSON.parse(ev.data);
    if (msg.id && pending.has(msg.id)) {
      const { res, rej } = pending.get(msg.id);
      pending.delete(msg.id);
      if (msg.error) rej(new Error(msg.error.message));
      else res(msg.result);
    }
  });
  const ready = new Promise((res, rej) => {
    ws.addEventListener('open', res, { once: true });
    ws.addEventListener('error', rej, { once: true });
  });
  const send = (method, params = {}) =>
    new Promise((res, rej) => {
      const id = nextId++;
      const timer = setTimeout(() => {
        pending.delete(id);
        rej(new Error(`CDP timeout on ${method}`));
      }, 30000);
      pending.set(id, {
        res: (v) => { clearTimeout(timer); res(v); },
        rej: (e) => { clearTimeout(timer); rej(e); },
      });
      ws.send(JSON.stringify({ id, method, params }));
    });
  return { ready, send, close: () => ws.close() };
}

const useGpu = !hasFlag('--swiftshader');
const glFlags = useGpu
  ? ['--enable-webgl', '--enable-gpu-rasterization', '--use-gl=angle', '--use-angle=d3d11', '--ignore-gpu-blocklist']
  : ['--disable-gpu-sandbox', '--enable-webgl', '--use-gl=angle', '--use-angle=swiftshader-webgl', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'];
const CAPTURE_FMT = flagVal('--fmt', STILLS_MODE ? 'png' : 'jpeg');

async function main() {
  const { server, port: httpPort } = await startServer();
  const userDataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'mdim-render-'));
  const chromeProc = spawn(
    CHROME,
    [
      '--headless=new',
      ...glFlags,
      '--no-first-run',
      '--no-default-browser-check',
      '--disable-extensions',
      '--disable-background-networking',
      '--mute-audio',
      '--hide-scrollbars',
      `--window-size=${W},${H}`,
      '--remote-debugging-port=0',
      `--user-data-dir=${userDataDir}`,
      'about:blank',
    ],
    { stdio: ['ignore', 'ignore', 'pipe'] }
  );

  // Extract actual debugging port from stderr
  const debugPort = await new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error('Chrome did not print DevTools port')), 15000);
    let buf = '';
    chromeProc.stderr.on('data', (chunk) => {
      buf += chunk.toString();
      const m = buf.match(/DevTools listening on ws:\/\/127\.0\.0\.1:(\d+)\//);
      if (m) {
        clearTimeout(timeout);
        resolve(parseInt(m[1], 10));
      }
    });
    chromeProc.on('exit', (code) => {
      clearTimeout(timeout);
      reject(new Error(`Chrome exited early with code ${code}: ${buf}`));
    });
  });

  const wsUrl = await connectCDP(debugPort);
  const cdp = createCDPSession(wsUrl);
  await cdp.ready;

  try {
    await cdp.send('Page.enable');
    await cdp.send('Runtime.enable');
    await cdp.send('Emulation.setDeviceMetricsOverride', {
      width: W,
      height: H,
      deviceScaleFactor: 1,
      mobile: false,
    });

    // Listen to console errors / uncaught exceptions for instant debugging
    const url = `http://127.0.0.1:${httpPort}/${PAGE}?w=${W}&h=${H}&fps=${FPS}`;
    await cdp.send('Page.navigate', { url });

    // Wait for window.__ready === true
    let info = null;
    for (let i = 0; i < 120; i++) {
      const evalRes = await cdp.send('Runtime.evaluate', {
        expression: 'window.__ready ? { total: window.__totalFrames, fps: window.__fps } : null',
        returnByValue: true,
      });
      if (evalRes.exceptionDetails) {
        throw new Error(`Page error: ${JSON.stringify(evalRes.exceptionDetails)}`);
      }
      if (evalRes.result?.value) {
        info = evalRes.result.value;
        break;
      }
      await sleep(200);
    }
    if (!info) throw new Error('Timed out waiting for film.js window.__ready');

    console.log(`Loaded film.js: ${W}x${H}, ${info.total} frames @ ${info.fps} fps`);

    if (STILLS_MODE) {
      const stillsDir = path.join(__dirname, 'out', 'stills');
      fs.mkdirSync(stillsDir, { recursive: true });
      const timesArg = flagVal('--times', '');
      const times = timesArg
        ? timesArg.split(',').map((s) => parseFloat(s.trim())).filter((n) => !Number.isNaN(n))
        : [1.2, 2.7, 4.7, 5.6, 6.4, 9.0, 11.4, 13.5, 16.0, 18.2, 19.8, 22.4, 27.2];
      for (const sec of times) {
        const fi = Math.min(info.total - 1, Math.round(sec * info.fps));
        await cdp.send('Runtime.evaluate', { expression: `window.__setFrame(${fi})` });
        const shot = await cdp.send('Page.captureScreenshot', { format: 'png' });
        const outFile = path.join(stillsDir, `still_${String(sec.toFixed(1)).padStart(4, '0')}s_f${String(fi).padStart(3, '0')}.png`);
        fs.writeFileSync(outFile, Buffer.from(shot.data, 'base64'));
        console.log(`Saved ${path.basename(outFile)}`);
      }
    } else {
      fs.mkdirSync(path.dirname(OUT_MP4), { recursive: true });
      const hasScore = fs.existsSync(SCORE_WAV);
      const ffArgs = [
        '-y',
        '-loglevel', 'warning',
        '-f', 'image2pipe',
        '-vcodec', CAPTURE_FMT === 'jpeg' ? 'mjpeg' : 'png',
        '-r', String(info.fps),
        '-i', '-',
      ];
      if (hasScore) {
        ffArgs.push('-i', SCORE_WAV);
      }
      ffArgs.push(
        '-c:v', 'libx264',
        '-preset', 'medium',
        '-crf', '17',
        '-pix_fmt', 'yuv420p',
      );
      if (hasScore) {
        ffArgs.push('-c:a', 'aac', '-b:a', '256k', '-shortest');
      }
      ffArgs.push('-movflags', '+faststart', OUT_MP4);

      const ff = spawn(FFMPEG, ffArgs, { stdio: ['pipe', 'inherit', 'inherit'] });
      const shotOpts = CAPTURE_FMT === 'jpeg' ? { format: 'jpeg', quality: 96 } : { format: 'png' };
      const start = Date.now();
      for (let fi = 0; fi < info.total; fi++) {
        await cdp.send('Runtime.evaluate', { expression: `window.__setFrame(${fi})` });
        const shot = await cdp.send('Page.captureScreenshot', shotOpts);
        const buf = Buffer.from(shot.data, 'base64');
        if (!ff.stdin.write(buf)) {
          await new Promise((res) => ff.stdin.once('drain', res));
        }
        if ((fi + 1) % 30 === 0 || fi === info.total - 1) {
          const el = ((Date.now() - start) / 1000).toFixed(1);
          const fpsActual = ((fi + 1) / ((Date.now() - start) / 1000)).toFixed(1);
          const eta = (((Date.now() - start) / (fi + 1)) * (info.total - fi - 1) / 1000).toFixed(0);
          console.log(`Frame ${fi + 1}/${info.total} (${Math.round(((fi + 1) / info.total) * 100)}%) — ${fpsActual} fps, elapsed ${el}s, ETA ${eta}s`);
        }
      }
      ff.stdin.end();
      await new Promise((res, rej) => {
        ff.on('close', (code) => (code === 0 ? res() : rej(new Error(`ffmpeg exited with ${code}`))));
      });
      console.log(`Finished MP4: ${OUT_MP4}`);
    }
  } finally {
    cdp.close();
    chromeProc.kill();
    server.close();
    try { fs.rmSync(userDataDir, { recursive: true, force: true }); } catch {}
  }
  process.exit(0);
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
