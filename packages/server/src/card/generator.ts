import { STATS, STAT_LABELS, type Role, type StatId, type Stats, type TierId } from '@xuphir/shared';
import type { Config } from '../config/schema.js';
import { clamp, hash01, rngFrom } from '../core/hash.js';

export interface CardInput {
  userId: string;
  role: Role;
  sessionId: string;
  giftBoost?: number;
  eventBoost?: number;
}

export interface Card {
  userId: string;
  role: Role;
  sessionId: string;
  /** Nilai u akhir (setelah boost) yang menentukan tier. */
  u: number;
  tier: TierId;
  ovr: number;
  stats: Stats;
  signature: { stat: StatId; value: number; label: string };
  giftBoost: number;
  eventBoost: number;
  boosted: boolean;
}

export const U_MAX = 0.9999;

/**
 * Pantulan di batas 0 dan 1. base ~ U[0,1) ditambah jitter simetris lalu dipantulkan
 * tetap berdistribusi seragam tepat, sehingga peluang tier tanpa boost sama persis dengan tabel.
 * (Clamp biasa membuat ujung distribusi bias: Legend ~3,4%, bukan 3%.)
 */
export function reflect01(x: number): number {
  let y = x;
  // Satu pantulan cukup selama |jitter| < 1; loop untuk berjaga-jaga.
  while (y < 0 || y > 1) y = y < 0 ? -y : 2 - y;
  return y;
}

/** OVR = round(sum w_role,s * stat_s), bobot dalam persen bulat (aritmetika integer, tanpa galat floating). */
export function computeOvr(stats: Stats, weights: Record<StatId, number>): number {
  let sum = 0;
  for (const s of STATS) sum += weights[s] * stats[s];
  return Math.round(sum / 100);
}

export interface TierBand {
  id: TierId;
  lo: number;
  hi: number;
  ovrMin: number;
  ovrMax: number;
}

export function tierBands(cfg: Config): TierBand[] {
  let acc = 0;
  return cfg.card.tiers.map((t, i, arr) => {
    const lo = acc;
    acc += t.chance;
    return { id: t.id, lo, hi: i === arr.length - 1 ? 1 : acc, ovrMin: t.ovrMin, ovrMax: t.ovrMax };
  });
}

export function tierForU(bands: TierBand[], u: number): TierBand {
  for (const b of bands) if (u < b.hi) return b;
  return bands[bands.length - 1];
}

export class CardGenerator {
  private readonly bands: TierBand[];
  constructor(private readonly cfg: Config) {
    this.bands = tierBands(cfg);
  }

  /** Nilai u tanpa boost (base + jitter, dipantulkan). */
  baseU(userId: string, role: Role, sessionId: string): number {
    const base = hash01(`${userId}:${role}`);
    const jitter = (rngFrom(`${sessionId}${userId}${role}`)() * 2 - 1) * this.cfg.card.jitter;
    return reflect01(base + jitter);
  }

  generate(input: CardInput): Card {
    const giftBoost = Math.max(0, input.giftBoost ?? 0);
    const eventBoost = Math.max(0, input.eventBoost ?? 0);
    const u = clamp(this.baseU(input.userId, input.role, input.sessionId) + giftBoost + eventBoost, 0, U_MAX);

    const band = tierForU(this.bands, u);
    const span = band.ovrMax - band.ovrMin + 1;
    const frac = (u - band.lo) / (band.hi - band.lo);
    const ovr = Math.min(band.ovrMax, band.ovrMin + Math.floor(frac * span));

    const stats = this.buildStats(input.userId, input.role, ovr);
    let sig: StatId = STATS[0];
    for (const s of STATS) if (stats[s] > stats[sig]) sig = s;

    return {
      userId: input.userId,
      role: input.role,
      sessionId: input.sessionId,
      u,
      tier: band.id,
      ovr,
      stats,
      signature: { stat: sig, value: stats[sig], label: `${STAT_LABELS[sig]} ${stats[sig]}` },
      giftBoost,
      eventBoost,
      boosted: giftBoost > 0,
    };
  }

  /**
   * Stat mentah = OVR target + offset profil role + noise dari hash (jati diri penonton per role),
   * lalu digeser agar rata-rata berbobot = target, dibulatkan, di-clamp, dan dikoreksi satu poin
   * per langkah sampai rumus OVR menghasilkan tepat target.
   */
  buildStats(userId: string, role: Role, target: number): Stats {
    const c = this.cfg.card;
    const w = c.weights[role];
    const meanW = 100 / STATS.length;
    const raw: Record<string, number> = {};
    for (const s of STATS) {
      const noise = (hash01(`${userId}:${role}:${s}`) * 2 - 1) * c.statNoise;
      raw[s] = target + (w[s] - meanW) * c.profileStrength + noise;
    }
    let wm = 0;
    for (const s of STATS) wm += (w[s] * raw[s]) / 100;
    const shift = target - wm;

    const stats = {} as Stats;
    for (const s of STATS) stats[s] = clamp(Math.round(raw[s] + shift), c.statMin, c.statMax);

    // Koreksi: jendela sum berbobot yang dibulatkan ke target lebarnya 100, sedangkan tiap langkah
    // mengubah sum sebesar bobot stat (<= 100), jadi koreksi selalu konvergen tanpa osilasi.
    const lower = 100 * target - 50; // round(x/100) = target  <=>  lower <= x < upper
    const upper = 100 * target + 50;
    const sumW = () => STATS.reduce((a, s) => a + w[s] * stats[s], 0);
    // Urutan koreksi: stat berbobot besar dulu agar profil role tetap terasa, tie-break deterministik.
    const order = [...STATS].sort((a, b) => w[b] - w[a] || hash01(`${userId}:${role}:o:${a}`) - hash01(`${userId}:${role}:o:${b}`));
    let guard = 0;
    for (let x = sumW(); x < lower || x >= upper; x = sumW()) {
      if (++guard > 10000) throw new Error('buildStats tidak konvergen');
      if (x < lower) {
        const s = order.find((k) => stats[k] < c.statMax && w[k] > 0)!;
        stats[s] += 1;
      } else {
        const s = [...order].reverse().find((k) => stats[k] > c.statMin && w[k] > 0)!;
        stats[s] -= 1;
      }
    }
    return stats;
  }
}
