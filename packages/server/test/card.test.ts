// Kriteria: input sama -> kartu identik; distribusi 100.000 kartu tanpa boost sesuai tabel tier
// ±0,5 pp; OVR sama dengan rumus bobot role untuk setiap kartu.
import { describe, expect, it } from 'vitest';
import { ROLES, STATS } from '@xuphir/shared';
import { loadConfig } from '../src/config/loader.js';
import { CardGenerator, computeOvr, reflect01, tierBands } from '../src/card/generator.js';
import { hash01, rngFrom } from '../src/core/hash.js';

const gc = loadConfig({ checkAudio: false });
const cfg = gc.config;
const gen = new CardGenerator(cfg);

/** Rumus OVR ditulis ulang secara independen dari PRD: round(sum w * stat), w dalam pecahan. */
function prdOvr(role: (typeof ROLES)[number], stats: Record<string, number>): number {
  let s = 0;
  for (const k of STATS) s += (cfg.card.weights[role][k] / 100) * stats[k];
  return Math.round(s + 1e-9);
}

describe('generator kartu — deterministik', () => {
  it('input yang sama menghasilkan kartu identik', () => {
    const input = { userId: '7012345678901234567', role: 'jungle' as const, sessionId: 'sesi-2026-12-28', giftBoost: 0.02, eventBoost: 0.03 };
    const a = gen.generate(input);
    const b = new CardGenerator(loadConfig({ checkAudio: false }).config).generate({ ...input });
    expect(b).toEqual(a);
    for (let i = 0; i < 2000; i++) {
      const inp = { userId: `u${i}`, role: ROLES[i % 5], sessionId: `s${i % 7}`, giftBoost: (i % 6) * 0.01, eventBoost: i % 2 ? 0.03 : 0 };
      expect(gen.generate(inp)).toEqual(gen.generate(inp));
    }
  });

  it('hash01 dan rng ber-seed stabil (nilai acuan tetap antar versi)', () => {
    expect(hash01('a:jungle')).toBe(hash01('a:jungle'));
    expect(hash01('a:jungle')).not.toBe(hash01('a:roam'));
    const r1 = rngFrom('seed');
    const r2 = rngFrom('seed');
    for (let i = 0; i < 100; i++) expect(r1()).toBe(r2());
    for (let i = 0; i < 10000; i++) {
      const h = hash01(`x${i}`);
      expect(h).toBeGreaterThanOrEqual(0);
      expect(h).toBeLessThan(1);
    }
  });

  it('jati diri tetap: sesi berbeda hanya menggeser u maksimal ±jitter', () => {
    for (let i = 0; i < 500; i++) {
      const base = hash01(`u${i}:mid`);
      for (const s of ['s1', 's2', 's3']) {
        const u = gen.baseU(`u${i}`, 'mid', s);
        // Pantulan di tepi bisa memindahkan u, tapi jaraknya ke base tetap <= jitter.
        expect(Math.abs(u - base)).toBeLessThanOrEqual(cfg.card.jitter + 1e-12);
      }
    }
  });

  it('sesi berbeda bisa menghasilkan kartu berbeda (kejutan per live)', () => {
    let diff = 0;
    for (let i = 0; i < 200; i++) {
      if (gen.generate({ userId: `u${i}`, role: 'gold', sessionId: 'A' }).ovr !== gen.generate({ userId: `u${i}`, role: 'gold', sessionId: 'B' }).ovr) diff++;
    }
    expect(diff).toBeGreaterThan(100);
  });

  it('pantulan menjaga u di [0, 1]', () => {
    expect(reflect01(-0.03)).toBeCloseTo(0.03);
    expect(reflect01(1.04)).toBeCloseTo(0.96);
    expect(reflect01(0.5)).toBe(0.5);
  });
});

describe('generator kartu — 100.000 kartu', () => {
  const N = 100_000;
  const bands = tierBands(cfg);
  const count: Record<string, number> = {};
  const cards: ReturnType<CardGenerator['generate']>[] = [];
  for (let i = 0; i < N; i++) {
    const c = gen.generate({ userId: `${7_000_000_000 + i * 7919}`, role: ROLES[i % ROLES.length], sessionId: `sesi-${i % 101}` });
    count[c.tier] = (count[c.tier] ?? 0) + 1;
    cards.push(c);
  }

  it('distribusi tier tanpa boost sesuai tabel ±0,5 poin persen', () => {
    const table = { darksystem: 5, rookie: 20, prospect: 27, rising: 22, pro: 15, mpl: 8, legend: 3 };
    for (const [tier, pct] of Object.entries(table)) {
      const got = ((count[tier] ?? 0) / N) * 100;
      expect(Math.abs(got - pct), `${tier}: ${got.toFixed(2)}% vs ${pct}%`).toBeLessThanOrEqual(0.5);
    }
  });

  it('OVR sama dengan rumus bobot role untuk setiap kartu', () => {
    let bad = 0;
    for (const c of cards) {
      if (prdOvr(c.role, c.stats) !== c.ovr || computeOvr(c.stats, cfg.card.weights[c.role]) !== c.ovr) bad++;
    }
    expect(bad).toBe(0);
  });

  it('stat di 30–99, OVR di rentang tiernya, signature = stat tertinggi', () => {
    const problems: string[] = [];
    for (const c of cards) {
      const band = bands.find((b) => b.id === c.tier)!;
      const values = STATS.map((s) => c.stats[s]);
      if (c.ovr < band.ovrMin || c.ovr > band.ovrMax) problems.push(`${c.userId}: OVR ${c.ovr} di luar ${c.tier}`);
      if (values.some((v) => !Number.isInteger(v) || v < 30 || v > 99)) problems.push(`${c.userId}: stat ${values}`);
      if (c.signature.value !== Math.max(...values) || c.stats[c.signature.stat] !== c.signature.value) problems.push(`${c.userId}: signature`);
      if (c.boosted) problems.push(`${c.userId}: boosted tanpa boost`);
    }
    expect(problems.slice(0, 5)).toEqual([]);
  });

  it('profil role terasa: stat berbobot besar rata-rata lebih tinggi', () => {
    const gold = cards.filter((c) => c.role === 'gold');
    const avg = (k: (typeof STATS)[number]) => gold.reduce((a, c) => a + c.stats[k], 0) / gold.length;
    expect(avg('mekanik')).toBeGreaterThan(avg('makro'));
    expect(avg('teamfight')).toBeGreaterThan(avg('rotasi'));
  });
});

describe('boost', () => {
  it('Legend tetap butuh u >= 0,97 dan boost tidak menjamin tier', () => {
    let legends = 0;
    for (let i = 0; i < 20000; i++) {
      const c = gen.generate({ userId: `b${i}`, role: 'exp', sessionId: 'S', giftBoost: 0.05, eventBoost: 0.03 });
      if (c.tier === 'legend') {
        legends++;
        expect(c.u).toBeGreaterThanOrEqual(0.97);
      }
      expect(c.boosted).toBe(true);
    }
    expect(legends).toBeLessThan(20000 * 0.2);
  });

  it('boost menaikkan u persis sebesar boost (sebelum clamp)', () => {
    const a = gen.generate({ userId: 'z', role: 'mid', sessionId: 'S' });
    const b = gen.generate({ userId: 'z', role: 'mid', sessionId: 'S', giftBoost: 0.02, eventBoost: 0.01 });
    expect(b.u).toBeCloseTo(Math.min(0.9999, a.u + 0.03), 12);
  });
});
