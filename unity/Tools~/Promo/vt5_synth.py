"""Synth chiptune VT 5: musik loop 60 detik + SFX yang tidak ada di bank SFX game.

Semua suara dibuat dari gelombang dasar (pulse, segitiga, noise), tanpa sampel.
Musik: 120 BPM, 30 birama x 2 detik = tepat 60,0 detik. Ekor nada yang melewati detik 60
dilipat ke awal, jadi ujung file menyambung mulus ke awal (loop tanpa klik).

    python unity/Tools~/Promo/vt5_synth.py            # tulis ke unity/Assets/Promo/VT5/Audio
    python unity/Tools~/Promo/vt5_synth.py --out DIR
"""
import argparse
import math
import os
import random
import struct
import wave
from array import array

SR = 48000


def write_wav(path, left, right=None):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    ch = 1 if right is None else 2
    peak = max(max((abs(x) for x in left), default=0), max((abs(x) for x in right), default=0) if right else 0)
    g = 0.89 / peak if peak > 0.89 else 1.0
    out = array('h')
    if right is None:
        out.extend(int(max(-1, min(1, x * g)) * 32767) for x in left)
    else:
        for a, b in zip(left, right):
            out.append(int(max(-1, min(1, a * g)) * 32767))
            out.append(int(max(-1, min(1, b * g)) * 32767))
    with wave.open(path, 'wb') as w:
        w.setnchannels(ch)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(out.tobytes())
    print(f"{os.path.basename(path)}: {len(left) / SR:.2f} dtk, {ch} ch")


def midi_hz(n):
    return 440.0 * 2 ** ((n - 69) / 12)


class Rng:
    def __init__(self, seed):
        self.r = random.Random(seed)

    def noise(self):
        return self.r.uniform(-1, 1)


# ---------------------------------------------------------------- musik

BPM = 120
BEAT = 60 / BPM          # 0,5 dtk
BAR = 4 * BEAT           # 2 dtk
BARS = 30                # 60 dtk
LEN = int(round(BARS * BAR * SR))

# Progresi 4 birama: Am F C G (akar, MIDI).
PROG = [(57, 'm'), (53, 'M'), (60, 'M'), (55, 'M')]


def chord_tones(root, kind):
    third = 3 if kind == 'm' else 4
    return [root, root + third, root + 7]


# Melodi per frase 4 birama: (birama, ketukan 1/8, panjang dalam 1/8, nada relatif terhadap A4=69).
MOTIF_A = [
    (0, 0, 2, 0), (0, 2, 1, 3), (0, 3, 1, 7), (0, 4, 2, 5), (0, 6, 2, 3),
    (1, 0, 3, 0), (1, 4, 2, -2), (1, 6, 2, 0),
    (2, 0, 2, 3), (2, 2, 1, 5), (2, 3, 1, 7), (2, 4, 3, 10), (2, 7, 1, 7),
    (3, 0, 2, 5), (3, 2, 2, 3), (3, 4, 4, 2),
]
MOTIF_B = [
    (0, 0, 1, 12), (0, 1, 1, 10), (0, 2, 2, 7), (0, 4, 1, 3), (0, 5, 1, 5), (0, 6, 2, 7),
    (1, 0, 2, 8), (1, 2, 2, 7), (1, 4, 4, 5),
    (2, 0, 1, 7), (2, 1, 1, 8), (2, 2, 2, 10), (2, 4, 2, 12), (2, 6, 2, 15),
    (3, 0, 3, 14), (3, 3, 1, 12), (3, 4, 2, 10), (3, 6, 2, 7),
]


def song_structure():
    """Daftar (birama awal, motif) untuk lead; 30 birama."""
    plan = []
    for bar in range(0, 8, 4):
        plan.append((bar, MOTIF_A))
    for bar in range(8, 16, 4):
        plan.append((bar, MOTIF_B))
    for bar in range(16, 24, 4):
        plan.append((bar, MOTIF_A))
    plan.append((24, MOTIF_B))
    # birama 28-29: lead istirahat (arpeggio + drum saja), menuju awal lagi.
    return plan


def add_wrapped(buf, start, samples):
    n = len(buf)
    for i, v in enumerate(samples):
        buf[(start + i) % n] += v


def pulse_note(hz, seconds, duty=0.25, amp=0.2, vib=0.0, attack=0.004, decay=0.10, sustain=0.6, release=0.05):
    total = int((seconds + release) * SR)
    out = [0.0] * total
    phase = 0.0
    hold = int(seconds * SR)
    for i in range(total):
        t = i / SR
        f = hz * (1 + vib * math.sin(2 * math.pi * 5.5 * t) * min(1, t / 0.15))
        phase = (phase + f / SR) % 1.0
        s = 1.0 if phase < duty else -1.0
        if i < attack * SR:
            env = i / (attack * SR)
        elif t < attack + decay:
            env = 1 - (1 - sustain) * (t - attack) / decay
        elif i < hold:
            env = sustain
        else:
            env = sustain * max(0.0, 1 - (i - hold) / (release * SR))
        out[i] = s * env * amp
    return out


def tri_note(hz, seconds, amp=0.3, release=0.02):
    total = int((seconds + release) * SR)
    hold = int(seconds * SR)
    out = [0.0] * total
    phase = 0.0
    for i in range(total):
        phase = (phase + hz / SR) % 1.0
        s = 4 * abs(phase - 0.5) - 1
        # segitiga 4-bit ala NES
        s = round(s * 7.5) / 7.5
        env = 1.0 if i < hold else max(0.0, 1 - (i - hold) / (release * SR))
        if i < 48:
            env *= i / 48
        out[i] = s * env * amp
    return out


def kick(amp=0.55):
    n = int(0.16 * SR)
    out = [0.0] * n
    phase = 0.0
    for i in range(n):
        t = i / SR
        f = 150 * math.exp(-t * 30) + 45
        phase = (phase + f / SR) % 1.0
        s = 4 * abs(phase - 0.5) - 1
        out[i] = s * amp * math.exp(-t * 18)
    return out


def snare(rng, amp=0.32):
    n = int(0.14 * SR)
    out = [0.0] * n
    lp = 0.0
    phase = 0.0
    for i in range(n):
        t = i / SR
        x = rng.noise()
        lp += 0.55 * (x - lp)
        phase = (phase + 190 / SR) % 1.0
        tone = (1.0 if phase < 0.5 else -1.0) * math.exp(-t * 40) * 0.3
        out[i] = (lp + tone) * amp * math.exp(-t * 22)
    return out


def hat(rng, amp=0.10, open_=False):
    n = int((0.09 if open_ else 0.03) * SR)
    out = [0.0] * n
    prev = 0.0
    for i in range(n):
        t = i / SR
        x = rng.noise()
        hp = x - prev
        prev = x
        out[i] = hp * amp * math.exp(-t * (25 if open_ else 90))
    return out


def render_music():
    left = [0.0] * LEN
    right = [0.0] * LEN
    rng = Rng(5)
    eighth = BEAT / 2
    sixteenth = BEAT / 4

    # Lead (pulse 25%), sedikit ke kiri.
    for bar0, motif in song_structure():
        for b, step, length, rel in motif:
            start = int(round(((bar0 + b) * BAR + step * eighth) * SR))
            note = pulse_note(midi_hz(69 + rel), length * eighth * 0.9, duty=0.25, amp=0.16, vib=0.006)
            add_wrapped(left, start, [v * 1.0 for v in note])
            add_wrapped(right, start, [v * 0.75 for v in note])

    for bar in range(BARS):
        root, kind = PROG[bar % 4]
        tones = chord_tones(root, kind)
        t0 = bar * BAR
        # Bas segitiga: akar/kuin per 1/8.
        for k in range(8):
            n = root - 24 + (7 if k % 4 == 3 else 0) + (12 if k in (2, 6) else 0)
            add_wrapped(left, int(round((t0 + k * eighth) * SR)), tri_note(midi_hz(n), eighth * 0.82, amp=0.26))
            add_wrapped(right, int(round((t0 + k * eighth) * SR)), tri_note(midi_hz(n), eighth * 0.82, amp=0.26))
        # Arpeggio pulse 12,5% per 1/16, sedikit ke kanan.
        for k in range(16):
            n = tones[k % 3] + 12 + (12 if k % 8 >= 6 else 0)
            note = pulse_note(midi_hz(n), sixteenth * 0.7, duty=0.125, amp=0.055, decay=0.04, sustain=0.4, release=0.02)
            s = int(round((t0 + k * sixteenth) * SR))
            add_wrapped(left, s, [v * 0.6 for v in note])
            add_wrapped(right, s, note)
        # Drum: kick 1 & 3 (+ 3a), snare 2 & 4, hat tiap 1/8.
        for beat in range(4):
            bt = t0 + beat * BEAT
            if beat in (0, 2):
                add_wrapped(left, int(round(bt * SR)), kick())
                add_wrapped(right, int(round(bt * SR)), kick())
            else:
                sn = snare(rng)
                add_wrapped(left, int(round(bt * SR)), sn)
                add_wrapped(right, int(round(bt * SR)), sn)
            if beat == 2 and bar % 2 == 1:
                add_wrapped(left, int(round((bt + eighth * 1.5) * SR)), kick(0.4))
                add_wrapped(right, int(round((bt + eighth * 1.5) * SR)), kick(0.4))
        for k in range(8):
            hh = hat(rng, open_=(k % 4 == 3))
            add_wrapped(left, int(round((t0 + k * eighth) * SR)), [v * 0.8 for v in hh])
            add_wrapped(right, int(round((t0 + k * eighth) * SR)), hh)
        # Fill di birama terakhir tiap 8 birama: snare 1/16.
        if bar % 8 == 7 or bar == BARS - 1:
            for k in range(8, 16):
                sn = snare(rng, amp=0.18 + 0.02 * (k - 8))
                s = int(round((t0 + k * sixteenth) * SR))
                add_wrapped(left, s, sn)
                add_wrapped(right, s, sn)
    return left, right


# ---------------------------------------------------------------- SFX

def env_ad(i, n, attack):
    a = int(attack * SR)
    return i / a if i < a else max(0.0, 1 - (i - a) / max(1, n - a))


def sfx_whoosh():
    rng = Rng(11)
    n = int(0.38 * SR)
    out = []
    lp = bp = 0.0
    for i in range(n):
        k = i / n
        cutoff = 0.02 + 0.35 * math.sin(math.pi * k)
        x = rng.noise()
        lp += cutoff * (x - lp)
        bp += cutoff * (lp - bp)
        out.append((lp - bp) * 2.2 * math.sin(math.pi * k) ** 1.5)
    return out


def sfx_drum(big=False):
    rng = Rng(21 if big else 22)
    n = int((0.75 if big else 0.4) * SR)
    out = []
    phase = 0.0
    lp = 0.0
    for i in range(n):
        t = i / SR
        f = (220 if big else 180) * math.exp(-t * (14 if big else 20)) + (52 if big else 62)
        phase = (phase + f / SR) % 1.0
        body = (4 * abs(phase - 0.5) - 1) * math.exp(-t * (5 if big else 9))
        x = rng.noise()
        lp += 0.4 * (x - lp)
        crack = lp * math.exp(-t * (16 if big else 30)) * (0.7 if big else 0.4)
        sq = (1.0 if (phase * 2) % 1 < 0.5 else -1.0) * math.exp(-t * 25) * 0.25
        out.append((body * 0.9 + crack + sq) * (1.0 if big else 0.85))
    return out


def sfx_record_scratch():
    rng = Rng(31)
    n = int(0.62 * SR)
    out = []
    phase = 0.0
    lp = 0.0
    for i in range(n):
        t = i / SR
        k = t / 0.62
        # "zrrp" naik lalu jatuh: frekuensi bergoyang cepat seperti piringan didorong.
        f = 900 + 1500 * math.sin(math.pi * min(1, k * 1.6)) + 400 * math.sin(2 * math.pi * 38 * t)
        if k > 0.62:
            f *= max(0.15, 1 - (k - 0.62) * 2.2)
        phase = (phase + f / SR) % 1.0
        saw = 2 * phase - 1
        x = rng.noise()
        lp += 0.3 * (x - lp)
        amp = min(1, t / 0.01) * (1 if k < 0.75 else max(0, 1 - (k - 0.75) / 0.25))
        out.append((saw * 0.5 + lp * 0.6) * amp * 0.8)
    return out


def sfx_paper():
    rng = Rng(41)
    n = int(0.24 * SR)
    out = []
    prev = 0.0
    for i in range(n):
        t = i / SR
        x = rng.noise()
        hp = x - prev * 0.6
        prev = x
        flutter = 0.6 + 0.4 * math.sin(2 * math.pi * 34 * t) ** 2
        env = math.sin(math.pi * min(1, t / 0.24)) ** 0.7
        out.append(hp * env * flutter * 0.55)
    return out


def sfx_crickets(seconds=2.8):
    n = int(seconds * SR)
    out = [0.0] * n
    for c, (hz, offset, period) in enumerate([(4200, 0.0, 0.46), (3700, 0.21, 0.52)]):
        t0 = offset
        while t0 < seconds - 0.12:
            for p in range(3):
                s = int((t0 + p * 0.034) * SR)
                m = int(0.022 * SR)
                phase = 0.0
                for i in range(m):
                    if s + i >= n:
                        break
                    phase = (phase + hz / SR) % 1.0
                    out[s + i] += (1.0 if phase < 0.5 else -1.0) * 0.16 * math.sin(math.pi * i / m)
            t0 += period
    fade = int(0.3 * SR)
    for i in range(fade):
        out[n - 1 - i] *= i / fade
    return out


def sfx_crack():
    rng = Rng(51)
    n = int(0.55 * SR)
    out = []
    phase = 0.0
    for i in range(n):
        t = i / SR
        burst = 1.0 if (int(t * 70) % 3 == 0 and t < 0.28) else 0.25
        x = rng.noise() * burst * math.exp(-t * 9)
        f = 700 * math.exp(-t * 4) + 120
        phase = (phase + f / SR) % 1.0
        sq = (1.0 if phase < 0.5 else -1.0) * math.exp(-t * 6) * 0.3
        out.append(x * 0.8 + sq)
    return out


def main():
    ap = argparse.ArgumentParser()
    here = os.path.dirname(os.path.abspath(__file__))
    ap.add_argument('--out', default=os.path.normpath(os.path.join(here, '..', '..', 'Assets', 'Promo', 'VT5', 'Audio')))
    a = ap.parse_args()
    write_wav(os.path.join(a.out, 'vt5_whoosh.wav'), sfx_whoosh())
    write_wav(os.path.join(a.out, 'vt5_drum_hit.wav'), sfx_drum(False))
    write_wav(os.path.join(a.out, 'vt5_drum_big.wav'), sfx_drum(True))
    write_wav(os.path.join(a.out, 'vt5_record_scratch.wav'), sfx_record_scratch())
    write_wav(os.path.join(a.out, 'vt5_paper_flip.wav'), sfx_paper())
    write_wav(os.path.join(a.out, 'vt5_crickets.wav'), sfx_crickets())
    write_wav(os.path.join(a.out, 'vt5_card_crack.wav'), sfx_crack())
    l, r = render_music()
    write_wav(os.path.join(a.out, 'vt5_music_loop.wav'), l, r)


if __name__ == '__main__':
    main()
