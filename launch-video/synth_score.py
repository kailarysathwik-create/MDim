"""
Original 30.0s 128 BPM Noir-Red electronic launch soundtrack for MDim.
Generates:
  - score.wav (48 kHz, 16-bit stereo PCM, normalized & softly limited)
  - score_beats.json (per-frame bass, mid, high, beat, and 16 FFT bands @ 30 fps)
100% original procedural synthesis — zero copyrighted samples.
"""
import json
import math
import os
import wave
import numpy as np

SR = 48000
DURATION = 30.0
BPM = 128.0
BEAT_SEC = 60.0 / BPM  # 0.46875s -> exactly 64 beats in 30.0s
FPS = int(os.environ.get("FPS", "30"))
TOTAL_SAMPLES = int(SR * DURATION)
TOTAL_FRAMES = int(round(DURATION * FPS))

t_full = np.arange(TOTAL_SAMPLES, dtype=np.float64) / SR
left = np.zeros(TOTAL_SAMPLES, dtype=np.float64)
right = np.zeros(TOTAL_SAMPLES, dtype=np.float64)
kick_env_track = np.zeros(TOTAL_SAMPLES, dtype=np.float64)
beat_times = []


def add_stereo(start_s: float, sig_l: np.ndarray, sig_r: np.ndarray | None = None):
    if sig_r is None:
        sig_r = sig_l
    i0 = int(round(start_s * SR))
    if i0 >= TOTAL_SAMPLES or i0 + len(sig_l) <= 0:
        return
    src0 = max(0, -i0)
    dst0 = max(0, i0)
    length = min(len(sig_l) - src0, TOTAL_SAMPLES - dst0)
    if length > 0:
        left[dst0:dst0 + length] += sig_l[src0:src0 + length]
        right[dst0:dst0 + length] += sig_r[src0:src0 + length]


def add_kick(t0: float, amp: float = 0.88):
    dur = 0.34
    n = int(dur * SR)
    t = np.arange(n) / SR
    freq = 44.0 + 130.0 * np.exp(-t * 28.0)
    phase = 2.0 * np.pi * np.cumsum(freq) / SR
    env = np.exp(-t * 9.8) * (1.0 - np.exp(-t * 380.0))
    click = np.exp(-t * 160.0) * np.sin(2.0 * np.pi * 1800.0 * t) * 0.22
    sig = (np.sin(phase) * env + click) * amp
    sig = np.tanh(sig * 1.25) / 1.15
    add_stereo(t0, sig, sig)

    i0 = int(round(t0 * SR))
    m = min(int(0.28 * SR), TOTAL_SAMPLES - i0)
    if 0 <= i0 < TOTAL_SAMPLES and m > 0:
        tm = np.arange(m) / SR
        kick_env_track[i0:i0 + m] = np.maximum(kick_env_track[i0:i0 + m], np.exp(-tm * 9.0) * amp)
    beat_times.append(round(t0, 4))


def add_clap(t0: float, amp: float = 0.34, rng: np.random.Generator = None):
    dur = 0.22
    n = int(dur * SR)
    t = np.arange(n) / SR
    noise_l = rng.standard_normal(n)
    noise_r = rng.standard_normal(n)
    # Multi-burst handclap envelope + crisp tail
    burst = (
        np.exp(-((t - 0.000) ** 2) / 0.00008) * 0.65
        + np.exp(-((t - 0.011) ** 2) / 0.00009) * 0.75
        + np.exp(-((t - 0.021) ** 2) / 0.00011) * 0.85
        + np.exp(-np.maximum(0, t - 0.018) * 18.0) * (t >= 0.018) * 0.9
    )
    # Cheap bandpass feel via diff/smoothing
    hp_l = np.diff(noise_l, prepend=0.0)
    hp_r = np.diff(noise_r, prepend=0.0)
    sig_l = hp_l * burst * amp * 0.65
    sig_r = hp_r * burst * amp * 0.65
    add_stereo(t0, sig_l, sig_r)


def add_hat(t0: float, amp: float = 0.14, open_hat: bool = False, rng: np.random.Generator = None):
    dur = 0.16 if open_hat else 0.055
    n = int(dur * SR)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    hp = np.diff(np.diff(noise, prepend=0.0), prepend=0.0) * 0.35
    decay = 16.0 if open_hat else 68.0
    env = np.exp(-t * decay)
    pan = 0.55 + 0.18 * math.sin(t0 * 5.0)
    sig = hp * env * amp
    add_stereo(t0, sig * (1.0 - pan * 0.35), sig * (0.65 + pan * 0.35))


def add_impact(t0: float, amp: float = 0.85, rng: np.random.Generator = None):
    dur = 1.9
    n = int(dur * SR)
    t = np.arange(n) / SR
    sub_f = 34.0 + 75.0 * np.exp(-t * 4.5)
    sub = np.sin(2.0 * np.pi * np.cumsum(sub_f) / SR) * np.exp(-t * 2.1)
    nl = rng.standard_normal(n)
    nr = rng.standard_normal(n)
    # Simple moving average lowpass wash
    k = 18
    kernel = np.ones(k) / k
    wash_l = np.convolve(nl, kernel, mode="same") * np.exp(-t * 2.8) * 0.55
    wash_r = np.convolve(nr, kernel, mode="same") * np.exp(-t * 2.8) * 0.55
    add_stereo(t0, (sub + wash_l) * amp, (sub + wash_r) * amp)
    beat_times.append(round(t0, 4))


def add_riser(t0: float, dur: float, amp: float = 0.28, rng: np.random.Generator = None):
    n = int(dur * SR)
    t = np.arange(n) / SR
    u = t / dur
    freq = 120.0 * (9.0 ** u)
    ph = 2.0 * np.pi * np.cumsum(freq) / SR
    tone = (0.5 * np.sin(ph) + 0.22 * np.sin(ph * 1.501)) * (u ** 2.2)
    nl = rng.standard_normal(n)
    nr = rng.standard_normal(n)
    noise = (np.diff(nl, prepend=0.0) * 0.25) * (u ** 2.8)
    noise_r = (np.diff(nr, prepend=0.0) * 0.25) * (u ** 2.8)
    fade_end = np.clip((1.0 - u) / 0.02, 0.0, 1.0)
    add_stereo(t0, (tone + noise) * amp * fade_end, (tone * 0.96 + noise_r) * amp * fade_end)


def add_pad_chord(t0: float, dur: float, freqs: list[float], amp: float = 0.14):
    n = int(dur * SR)
    t = np.arange(n) / SR
    env = np.clip(t / 0.35, 0.0, 1.0) * np.clip((dur - t) / 0.55, 0.0, 1.0)
    sig_l = np.zeros(n)
    sig_r = np.zeros(n)
    for i, f in enumerate(freqs):
        det = 1.0035 if i % 2 == 0 else 0.9965
        w_l = np.sin(2.0 * np.pi * f * t) + 0.28 * np.sin(2.0 * np.pi * f * 2.0 * t + 0.2)
        w_r = np.sin(2.0 * np.pi * f * det * t + 0.4) + 0.28 * np.sin(2.0 * np.pi * f * 2.0 * det * t + 0.9)
        sig_l += w_l
        sig_r += w_r
    norm = max(1, len(freqs))
    add_stereo(t0, sig_l / norm * env * amp, sig_r / norm * env * amp)


def add_bass_note(t0: float, dur: float, freq: float, amp: float = 0.34):
    n = int(dur * SR)
    t = np.arange(n) / SR
    env = (1.0 - np.exp(-t * 95.0)) * np.exp(-t * 4.5) * np.clip((dur - t) / 0.04, 0.0, 1.0)
    sig = (np.sin(2.0 * np.pi * freq * t) + 0.32 * np.sin(2.0 * np.pi * freq * 2.0 * t) + 0.10 * np.sin(2.0 * np.pi * freq * 3.0 * t)) * env * amp
    sig = np.tanh(sig * 1.35) / 1.2
    add_stereo(t0, sig, sig)


def add_pluck(t0: float, freq: float, amp: float = 0.12, pan: float = 0.0):
    dur = 0.36
    n = int(dur * SR)
    t = np.arange(n) / SR
    env = (1.0 - np.exp(-t * 320.0)) * np.exp(-t * 8.2)
    sig = (np.sin(2.0 * np.pi * freq * t) + 0.35 * np.sin(2.0 * np.pi * freq * 2.0 * t) * np.exp(-t * 14.0)) * env * amp
    gl = math.cos((pan + 1.0) * math.pi * 0.25)
    gr = math.sin((pan + 1.0) * math.pi * 0.25)
    add_stereo(t0, sig * gl, sig * gr)


rng = np.random.default_rng(2026)

# Chord progression (Am9 -> Fmaj7 -> Cmaj9 -> Em7)
chords = [
    [110.0, 164.81, 196.0, 246.94, 261.63],   # Am9
    [87.31, 130.81, 164.81, 220.0, 261.63],   # Fmaj7
    [130.81, 196.0, 246.94, 293.66, 329.63],  # Cmaj9
    [82.41, 123.47, 164.81, 196.0, 293.66],   # Em7
]
bass_roots = [55.0, 43.65, 65.41, 41.20]
arp_notes = [440.0, 523.25, 659.25, 587.33, 659.25, 783.99, 659.25, 523.25]

# Scene 1: 0..8 beats — Cold open Ignition
add_pad_chord(0.0, 8 * BEAT_SEC, chords[0], amp=0.11)
add_riser(0.6, 7.35 * BEAT_SEC, amp=0.22, rng=rng)
add_kick(4 * BEAT_SEC, amp=0.68)
add_kick(6 * BEAT_SEC, amp=0.72)
add_kick(7 * BEAT_SEC, amp=0.80)
add_kick(7.5 * BEAT_SEC, amp=0.66)
add_impact(8 * BEAT_SEC, amp=0.92, rng=rng)

# Scene 2: 8..16 beats — Paid vs Free & Open Source hook
add_pad_chord(8 * BEAT_SEC, 4 * BEAT_SEC, chords[1], amp=0.15)
add_pad_chord(12 * BEAT_SEC, 4 * BEAT_SEC, chords[2], amp=0.17)
for b in range(8, 15):
    add_kick(b * BEAT_SEC, amp=0.84)
    if b % 2 == 1:
        add_clap(b * BEAT_SEC, amp=0.30, rng=rng)
    add_bass_note(b * BEAT_SEC + 0.5 * BEAT_SEC, BEAT_SEC * 0.45, bass_roots[(b // 4) % 4] * 2, amp=0.28)
add_riser(13.0 * BEAT_SEC, 2.9 * BEAT_SEC, amp=0.24, rng=rng)
add_impact(16 * BEAT_SEC, amp=0.98, rng=rng)

# Scene 3: 16..32 beats — Full groove Desktop Monitor + 23 Lyric Effects
for bar in range(4):
    bs = 16 + bar * 4
    add_pad_chord(bs * BEAT_SEC, 4 * BEAT_SEC, chords[bar % 4], amp=0.16)
    root = bass_roots[bar % 4] * 2
    for step in range(8):
        ts = (bs + step * 0.5) * BEAT_SEC
        if step % 2 == 0:
            add_kick(ts, amp=0.90)
        if step in (2, 6):
            add_clap(ts, amp=0.34, rng=rng)
        add_hat(ts, amp=0.11 if step % 2 == 0 else 0.16, open_hat=(step in (3, 7)), rng=rng)
        if step % 2 == 1:
            add_bass_note(ts, BEAT_SEC * 0.42, root, amp=0.34)
        add_pluck(ts, arp_notes[(bar * 3 + step) % len(arp_notes)], amp=0.11, pan=math.sin(step * 1.1) * 0.65)

# Scene 4: 32..44 beats — Laptop Mockup + 3D ASCII Note Morph
add_impact(32 * BEAT_SEC, amp=0.72, rng=rng)
for bar in range(3):
    bs = 32 + bar * 4
    add_pad_chord(bs * BEAT_SEC, 4 * BEAT_SEC, chords[(bar + 1) % 4], amp=0.17)
    root = bass_roots[(bar + 1) % 4] * 2
    for step in range(8):
        ts = (bs + step * 0.5) * BEAT_SEC
        if step % 2 == 0:
            add_kick(ts, amp=0.88)
        if step in (2, 6):
            add_clap(ts, amp=0.32, rng=rng)
        add_hat(ts, amp=0.13, open_hat=(step == 7), rng=rng)
        if step % 2 == 1:
            add_bass_note(ts, BEAT_SEC * 0.42, root, amp=0.32)
        freq = arp_notes[(bar * 2 + step) % len(arp_notes)] * (2.0 if step % 4 == 0 else 1.0)
        add_pluck(ts, freq, amp=0.125, pan=math.cos(step * 0.9) * 0.72)

# Scene 5: 44..52 beats — Dual Mockup + Night Mode strip-down
add_pad_chord(44 * BEAT_SEC, 8 * BEAT_SEC, chords[0], amp=0.14)
for b in range(44, 52):
    if b % 2 == 0:
        add_kick(b * BEAT_SEC, amp=0.62)
    add_hat(b * BEAT_SEC + 0.5 * BEAT_SEC, amp=0.07, open_hat=False, rng=rng)
    add_pluck(b * BEAT_SEC, arp_notes[b % len(arp_notes)] * 0.5, amp=0.08, pan=math.sin(b) * 0.5)

# Scene 6: 52..64 beats — Grand Finale & End Card ring-out
add_riser(49.5 * BEAT_SEC, 2.4 * BEAT_SEC, amp=0.20, rng=rng)
add_impact(52 * BEAT_SEC, amp=0.95, rng=rng)
add_pad_chord(52 * BEAT_SEC, 11.8 * BEAT_SEC, [110.0, 164.81, 220.0, 261.63, 329.63, 493.88], amp=0.18)
for b in [52, 54, 56, 58]:
    add_kick(b * BEAT_SEC, amp=0.78 if b == 52 else 0.65)
add_bass_note(52 * BEAT_SEC, 4.5, 55.0, amp=0.26)
for i, freq in enumerate([440.0, 523.25, 659.25, 880.0]):
    add_pluck((52.5 + i * 0.5) * BEAT_SEC, freq, amp=0.11, pan=-0.5 + i * 0.33)

# Soft master fade out in last 1.2s + stereo limiter
fade_n = int(1.2 * SR)
fade = np.linspace(1.0, 0.0, fade_n)
left[-fade_n:] *= fade
right[-fade_n:] *= fade

peak = max(1e-6, float(np.max(np.abs(left))), float(np.max(np.abs(right))))
left = np.tanh((left / peak) * 1.12) * 0.90
right = np.tanh((right / peak) * 1.12) * 0.90

out_dir = os.path.dirname(os.path.abspath(__file__))
wav_path = os.path.join(out_dir, "score.wav")
interleaved = np.empty(TOTAL_SAMPLES * 2, dtype=np.int16)
interleaved[0::2] = np.clip(left * 32767.0, -32768, 32767).astype(np.int16)
interleaved[1::2] = np.clip(right * 32767.0, -32768, 32767).astype(np.int16)

with wave.open(wav_path, "wb") as wf:
    wf.setnchannels(2)
    wf.setsampwidth(2)
    wf.setframerate(SR)
    wf.writeframes(interleaved.tobytes())

# Extract exact per-frame audio features + 16 FFT bands synced to score.wav
mono = 0.5 * (left + right)
fft_size = 1024
hann = np.hanning(fft_size)
freqs = np.fft.rfftfreq(fft_size, 1.0 / SR)
band_edges = np.geomspace(40.0, 12000.0, 17)

frames_data = []
smooth_bands = np.zeros(16)
beat_set = sorted(set(beat_times))
last_beat_idx = -1
raw_bass_list = []
raw_mid_list = []
raw_high_list = []
raw_bands_list = []

for f in range(TOTAL_FRAMES):
    t_center = (f + 0.5) / FPS
    c = int(round(t_center * SR))
    s0 = max(0, c - fft_size // 2)
    chunk = np.zeros(fft_size)
    avail = min(fft_size, TOTAL_SAMPLES - s0)
    if avail > 0:
        chunk[:avail] = mono[s0:s0 + avail]
    mag = np.abs(np.fft.rfft(chunk * hann)) * (4.0 / fft_size)

    def avg_hz(lo, hi):
        mask = (freqs >= lo) & (freqs <= hi)
        return float(np.mean(mag[mask])) if np.any(mask) else 0.0

    b_val = avg_hz(40, 220)
    m_val = avg_hz(220, 2000)
    h_val = avg_hz(2000, 9000)
    bands = np.array([avg_hz(band_edges[i], band_edges[i + 1]) * (1.0 + i * 0.16) for i in range(16)])

    raw_bass_list.append(b_val)
    raw_mid_list.append(m_val)
    raw_high_list.append(h_val)
    raw_bands_list.append(bands)

b_peak = max(1e-5, max(raw_bass_list))
m_peak = max(1e-5, max(raw_mid_list))
h_peak = max(1e-5, max(raw_high_list))
band_peak = max(1e-5, max(float(np.max(x)) for x in raw_bands_list))

s_b = s_m = s_h = 0.0
for f in range(TOTAL_FRAMES):
    t_sec = f / FPS
    nb = min(1.0, raw_bass_list[f] / b_peak)
    nm = min(1.0, raw_mid_list[f] / m_peak)
    nh = min(1.0, raw_high_list[f] / h_peak)
    s_b += (nb - s_b) * (0.65 if nb > s_b else 0.20)
    s_m += (nm - s_m) * (0.58 if nm > s_m else 0.20)
    s_h += (nh - s_h) * (0.65 if nh > s_h else 0.24)

    scaled_bands = np.clip(raw_bands_list[f] / band_peak, 0.0, 1.0)
    for k in range(16):
        smooth_bands[k] += (scaled_bands[k] - smooth_bands[k]) * (0.65 if scaled_bands[k] > smooth_bands[k] else 0.22)

    # Exact beat flag if a kick/impact occurred during this frame window
    beat_hit = False
    for bi, bt in enumerate(beat_set):
        if bi > last_beat_idx and bt <= t_sec + (0.5 / FPS):
            beat_hit = True
            last_beat_idx = bi

    frames_data.append({
        "b": round(s_b, 4),
        "m": round(s_m, 4),
        "h": round(s_h, 4),
        "k": 1 if beat_hit else 0,
        "f": [round(float(x), 3) for x in smooth_bands]
    })

json_path = os.path.join(out_dir, "score_beats.json")
with open(json_path, "w", encoding="utf-8") as jf:
    json.dump({"fps": FPS, "duration": DURATION, "bpm": BPM, "frames": frames_data}, jf)

print(f"Generated {wav_path} ({TOTAL_SAMPLES} samples, {DURATION}s) & {json_path} ({TOTAL_FRAMES} frames, {len(beat_set)} beats)")
