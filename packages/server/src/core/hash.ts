import { createHash } from 'node:crypto';

function sha256(input: string): Buffer {
  return createHash('sha256').update(input, 'utf8').digest();
}

/** Angka tetap di [0, 1) dari SHA-256 (53 bit pertama). */
export function hash01(input: string): number {
  const d = sha256(input);
  const hi = d.readUInt32BE(0) >>> 5; // 27 bit
  const lo = d.readUInt32BE(4) >>> 6; // 26 bit
  return (hi * 67108864 + lo) / 9007199254740992;
}

export type Rng = () => number;

/** PRNG sfc32 yang di-seed dari SHA-256 string. Deterministik dan bisa direplay. */
export function rngFrom(seed: string): Rng {
  const d = sha256(seed);
  let a = d.readUInt32LE(0);
  let b = d.readUInt32LE(4);
  let c = d.readUInt32LE(8);
  let n = d.readUInt32LE(12);
  const next = () => {
    a >>>= 0;
    b >>>= 0;
    c >>>= 0;
    n >>>= 0;
    let t = (a + b) | 0;
    a = b ^ (b >>> 9);
    b = (c + (c << 3)) | 0;
    c = (c << 21) | (c >>> 11);
    n = (n + 1) | 0;
    t = (t + n) | 0;
    c = (c + t) | 0;
    return (t >>> 0) / 4294967296;
  };
  for (let i = 0; i < 12; i++) next();
  return next;
}

export function pickWeighted<T>(rng: Rng, items: readonly T[], weight: (t: T) => number): T | null {
  let total = 0;
  for (const it of items) total += Math.max(0, weight(it));
  if (total <= 0) return null;
  let r = rng() * total;
  for (const it of items) {
    const w = Math.max(0, weight(it));
    if (w <= 0) continue;
    if (r < w) return it;
    r -= w;
  }
  // Pembulatan floating point: ambil item terakhir yang punya bobot.
  for (let i = items.length - 1; i >= 0; i--) if (weight(items[i]) > 0) return items[i];
  return null;
}

export function clamp(x: number, lo: number, hi: number): number {
  return x < lo ? lo : x > hi ? hi : x;
}
