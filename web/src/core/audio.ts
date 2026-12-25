export interface AudioSample {
  bass: number;
  mid: number;
  high: number;
  beat: boolean;
  playing: boolean;
  bands: number[];
}

/**
 * 100% original procedural royalty-free Web Audio loop (~104 BPM).
 * Never autoplays; AudioContext is created strictly on user click.
 */
export class DemoAudioEngine {
  private ctx: AudioContext | null = null;
  private analyser: AnalyserNode | null = null;
  private masterGain: GainNode | null = null;
  private freqBuf: Uint8Array<ArrayBuffer> = new Uint8Array(new ArrayBuffer(128));
  private timer: number | null = null;
  private step = 0;
  private playing = false;
  private smoothBass = 0;
  private smoothMid = 0;
  private smoothHigh = 0;
  private bands: number[] = new Array(16).fill(0);
  private lastBeatAt = 0;

  public get isPlaying(): boolean {
    return this.playing;
  }

  public async toggle(): Promise<boolean> {
    if (!this.ctx) {
      this.init();
    }
    if (!this.ctx || !this.masterGain) return false;

    if (this.playing) {
      this.playing = false;
      this.masterGain.gain.setTargetAtTime(0.0001, this.ctx.currentTime, 0.08);
      if (this.timer !== null) {
        window.clearInterval(this.timer);
        this.timer = null;
      }
      await this.ctx.suspend();
      return false;
    }

    await this.ctx.resume();
    this.playing = true;
    this.masterGain.gain.setTargetAtTime(0.32, this.ctx.currentTime, 0.06);
    const stepMs = (60 / 104 / 2) * 1000; // 8th notes at 104 BPM
    this.triggerStep();
    this.timer = window.setInterval(() => this.triggerStep(), stepMs);
    return true;
  }

  public sample(): AudioSample {
    if (!this.playing || !this.analyser) {
      this.smoothBass *= 0.88;
      this.smoothMid *= 0.86;
      this.smoothHigh *= 0.84;
      for (let i = 0; i < 16; i++) this.bands[i] *= 0.86;
      return {
        bass: this.smoothBass,
        mid: this.smoothMid,
        high: this.smoothHigh,
        beat: false,
        playing: false,
        bands: this.bands
      };
    }

    this.analyser.getByteFrequencyData(this.freqBuf);

    // 16 quasi-log bands spanning sub-bass -> air highs
    const ranges: [number, number][] = [
      [0, 1], [1, 2], [2, 3], [3, 4],
      [4, 6], [6, 8], [8, 10], [10, 13],
      [13, 17], [17, 22], [22, 28], [28, 36],
      [36, 46], [46, 58], [58, 76], [76, 108]
    ];
    for (let b = 0; b < 16; b++) {
      const [s, e] = ranges[b];
      let sum = 0;
      for (let i = s; i < e; i++) sum += this.freqBuf[i];
      const v = Math.min(1, sum / Math.max(1, (e - s) * 215));
      this.bands[b] += (v - this.bands[b]) * (v > this.bands[b] ? 0.45 : 0.22);
    }

    let low = 0;
    for (let i = 0; i < 5; i++) low += this.freqBuf[i];
    const bassNorm = Math.min(1, low / (5 * 215));
    const prevBass = this.smoothBass;
    this.smoothBass += (bassNorm - this.smoothBass) * 0.42;

    let midSum = 0;
    for (let i = 5; i < 24; i++) midSum += this.freqBuf[i];
    const midNorm = Math.min(1, midSum / (19 * 175));
    this.smoothMid += (midNorm - this.smoothMid) * 0.36;

    let highSum = 0;
    for (let i = 24; i < 72; i++) highSum += this.freqBuf[i];
    const highNorm = Math.min(1, highSum / (48 * 145));
    this.smoothHigh += (highNorm - this.smoothHigh) * 0.44;

    const now = performance.now();
    const beat = bassNorm > 0.56 && bassNorm - prevBass > 0.11 && now - this.lastBeatAt > 250;
    if (beat) this.lastBeatAt = now;
    return {
      bass: this.smoothBass,
      mid: this.smoothMid,
      high: this.smoothHigh,
      beat,
      playing: true,
      bands: this.bands
    };
  }

  private init(): void {
    const AudioCtx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
    if (!AudioCtx) return;

    this.ctx = new AudioCtx();
    this.masterGain = this.ctx.createGain();
    this.masterGain.gain.value = 0.0001;

    this.analyser = this.ctx.createAnalyser();
    this.analyser.fftSize = 256;
    this.analyser.smoothingTimeConstant = 0.65;
    this.freqBuf = new Uint8Array(new ArrayBuffer(this.analyser.frequencyBinCount));

    this.masterGain.connect(this.analyser);
    this.analyser.connect(this.ctx.destination);
  }

  private triggerStep(): void {
    if (!this.ctx || !this.masterGain || !this.playing) return;
    const t = this.ctx.currentTime;
    const s = this.step % 16;

    // Warm sub kick on 0, 4, 8, 12 (+ subtle syncopation on 14)
    if (s % 4 === 0 || s === 14) {
      const osc = this.ctx.createOscillator();
      const gain = this.ctx.createGain();
      osc.type = "sine";
      osc.frequency.setValueAtTime(128, t);
      osc.frequency.exponentialRampToValueAtTime(42, t + 0.18);
      gain.gain.setValueAtTime(0.95, t);
      gain.gain.exponentialRampToValueAtTime(0.001, t + 0.28);
      osc.connect(gain);
      gain.connect(this.masterGain);
      osc.start(t);
      osc.stop(t + 0.30);
    }

    // Lush minor-9th chord pad every 8 steps
    if (s === 0 || s === 8) {
      const chords = [
        [220, 261.63, 329.63, 392.0], // Am7
        [174.61, 220, 261.63, 329.63] // Fmaj7
      ];
      const freqs = chords[(this.step >> 3) % chords.length];
      for (const f of freqs) {
        const osc = this.ctx.createOscillator();
        const flt = this.ctx.createBiquadFilter();
        const gain = this.ctx.createGain();
        osc.type = "triangle";
        osc.frequency.setValueAtTime(f, t);
        flt.type = "lowpass";
        flt.frequency.setValueAtTime(920, t);
        gain.gain.setValueAtTime(0.001, t);
        gain.gain.linearRampToValueAtTime(0.085, t + 0.28);
        gain.gain.exponentialRampToValueAtTime(0.001, t + 2.2);
        osc.connect(flt);
        flt.connect(gain);
        gain.connect(this.masterGain);
        osc.start(t);
        osc.stop(t + 2.25);
      }
    }

    // Glassy pentatonic pluck arpeggio
    const arp = [440, 523.25, 659.25, 587.33, 659.25, 783.99, 659.25, 523.25];
    if (s % 2 === 1) {
      const osc = this.ctx.createOscillator();
      const gain = this.ctx.createGain();
      osc.type = "sine";
      osc.frequency.setValueAtTime(arp[s % arp.length], t);
      gain.gain.setValueAtTime(0.09, t);
      gain.gain.exponentialRampToValueAtTime(0.001, t + 0.34);
      osc.connect(gain);
      gain.connect(this.masterGain);
      osc.start(t);
      osc.stop(t + 0.36);
    }

    this.step++;
  }
}
