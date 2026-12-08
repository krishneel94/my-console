#!/usr/bin/env python3
# Makes my-console's menu sounds (files/playnite/sounds): soft, short console-style ticks and chimes, built from sine
# tones and a small room echo, so they are ours to share (GPL-3.0 with the rest). Run: python3 tools/make-sounds.py [style]
import math, os, random, struct, sys, wave

RATE = 44100
STYLES = {
    # name: (move: (Hz, decay s), select: (first Hz, second Hz, decay s), back: (Hz from, Hz to, decay s), shimmer)
    'glass': ((2093, 0.030), (1568, 2093, 0.180), (1568, 1175, 0.090), 0.35),
    'soft':  ((1319, 0.026), (1047, 1568, 0.160), (880, 659, 0.080), 0.10),
    'airy':  ((2637, 0.018), (1760, 2637, 0.150), (1319, 988, 0.070), 0.20),
}

def tone(hz, decay, length, shimmer, glide_to=None, attack=0.002):
    out = []
    phase = phase2 = 0.0
    for i in range(int(length * RATE)):
        t = i / RATE
        f = hz if glide_to is None else hz + (glide_to - hz) * min(1, t / 0.06)
        phase += 2 * math.pi * f / RATE
        phase2 += 2 * math.pi * f * 2.76 / RATE   # a bell's inharmonic partial gives the glassy edge
        env = min(1, t / attack) * math.exp(-t / decay)
        out.append(env * (math.sin(phase) + shimmer * math.exp(-t / (decay / 2)) * math.sin(phase2)))
    return out

def air(length=0.006, seed=1):
    rnd, prev, out = random.Random(seed), 0.0, []
    for i in range(int(length * RATE)):
        n = rnd.uniform(-1, 1)
        out.append((n - prev) * 0.25 * (1 - i / (length * RATE))); prev = n   # a soft high "tk" at the start
    return out

def mix(*parts):
    n = max(len(p) + o for o, p in parts)
    out = [0.0] * n
    for o, p in parts:
        for i, v in enumerate(p): out[o + i] += v
    return out

def room(x, tail=0.16):
    out = x + [0.0] * int(tail * RATE)
    for ms, g in ((19, 0.22), (31, 0.17), (47, 0.12), (67, 0.08), (89, 0.05)):
        d, lp = int(ms * RATE / 1000), 0.0
        for i in range(len(x)):
            lp += (x[i] - lp) * 0.35   # duller echoes, like a small room
            out[i + d] += g * lp
    return out

def save(path, x, peak_db):
    peak = max(abs(v) for v in x) or 1
    g = 10 ** (peak_db / 20) / peak
    fade = int(0.01 * RATE)
    for i in range(fade): x[-1 - i] *= i / fade
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes(b''.join(struct.pack('<h', int(v * g * 32767)) for v in x))

def make(style, out):
    (mv, md), (s1, s2, sd), (b1, b2, bd), sh = STYLES[style]
    os.makedirs(out, exist_ok=True)
    save(f'{out}/navigation.wav', room(mix((0, tone(mv, md, 0.12, sh)), (0, air()))), -16)
    gap = int(0.07 * RATE)
    save(f'{out}/activation.wav', room(mix((0, tone(s1, sd * 0.6, 0.25, sh)), (gap, tone(s2, sd, 0.5, sh)), (0, air(seed=2)))), -13)
    save(f'{out}/CloseAdditionalView.wav', room(tone(b1, bd, 0.2, sh * 0.5, glide_to=b2), 0.12), -16)

if __name__ == '__main__':
    style = sys.argv[1] if len(sys.argv) > 1 else 'glass'
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(__file__), '..', 'files', 'playnite', 'sounds')
    make(style, out)
