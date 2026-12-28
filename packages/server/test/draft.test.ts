// Hasil draft per tier, tim incaran, bidding war Legend, Draft Day.
import { describe, expect, it } from 'vitest';
import { TIER_IDS, type TierId } from '@xuphir/shared';
import { loadConfig } from '../src/config/loader.js';
import { CardGenerator, type Card } from '../src/card/generator.js';
import { Drafter, type DraftContext } from '../src/draft/draft.js';

const gc = loadConfig({ checkAudio: false });
const drafter = new Drafter(gc.config, gc.teams);
const gen = new CardGenerator(gc.config);

/** Kartu nyata (dari generator) dengan tier tertentu. */
const cardsByTier = new Map<TierId, Card[]>();
for (let i = 0; cardsByTier.size < TIER_IDS.length || [...cardsByTier.values()].some((v) => v.length < 50); i++) {
  const c = gen.generate({ userId: `d${i}`, role: 'jungle', sessionId: 'D' });
  const arr = cardsByTier.get(c.tier) ?? [];
  if (arr.length < 50) arr.push(c);
  cardsByTier.set(c.tier, arr);
}
const card = (tier: TierId, i = 0) => cardsByTier.get(tier)![i];
const ctx = (c: Card, over: Partial<DraftContext> = {}): DraftContext => ({
  card: c,
  requestedRole: 'jungle',
  targetTeam: null,
  viewerCoins: 0,
  viewerLikes: 0,
  draftDay: false,
  seed: '1',
  ...over,
});

describe('hasil per tier', () => {
  it.each([
    ['darksystem', 'poke', /^Poke nih dasar Dark System$/],
    ['rookie', 'fail', /^Coba lagi musim depan$/],
    ['prospect', 'academy', /^Masuk Akademi \S+$/],
    ['pro', 'bench', /^DRAFTED — \S+ \(bench\)$/],
    ['mpl', 'starter', /^DRAFTED — \S+ \(starter\)$/],
    ['legend', 'bidding', /^BIDDING WAR! \S+ menang$/],
  ] as const)('%s -> %s', (tier, outcome, text) => {
    for (let i = 0; i < 20; i++) {
      const r = drafter.draft(ctx(card(tier, i), { seed: String(i) }));
      expect(r.outcome).toBe(outcome);
      expect(r.text).toMatch(text);
      expect(r.team === null).toBe(tier === 'darksystem' || tier === 'rookie');
    }
  });

  it('Rising Star: akademi atau trial', () => {
    const outs = new Set(Array.from({ length: 50 }, (_, i) => drafter.draft(ctx(card('rising', i), { seed: String(i) })).outcome));
    expect(outs).toEqual(new Set(['academy', 'trial']));
  });

  it('Legend: 2–3 tim berebut, pemenang salah satunya', () => {
    for (let i = 0; i < 50; i++) {
      const r = drafter.draft(ctx(card('legend', i), { seed: String(i) }));
      expect(r.contenders.length).toBeGreaterThanOrEqual(2);
      expect(r.contenders.length).toBeLessThanOrEqual(3);
      expect(new Set(r.contenders).size).toBe(r.contenders.length);
      expect(r.contenders).toContain(r.team);
    }
  });

  it('undian bisa direplay (seed sama -> hasil sama)', () => {
    const c = card('pro', 3);
    expect(drafter.draft(ctx(c, { seed: '7' }))).toEqual(drafter.draft(ctx(c, { seed: '7' })));
  });
});

describe('tim incaran', () => {
  it('tier cukup: tim incaran yang mendraft, undian dilewati', () => {
    for (let i = 0; i < 20; i++) {
      const r = drafter.draft(ctx(card('pro', i), { targetTeam: 'epos', seed: String(i) }));
      expect(r.team).toBe('epos');
      expect(r.targetRejected).toBe(false);
    }
  });

  it('tier tidak cukup: tim incaran menolak, lalu undian tim biasa (tanpa tim itu)', () => {
    for (let i = 0; i < 20; i++) {
      const r = drafter.draft(ctx(card('pro', i), { targetTeam: 'onik', seed: String(i) }));
      expect(r.targetRejected).toBe(true);
      expect(r.team).not.toBe('onik');
      expect(r.team).not.toBeNull();
    }
  });

  it('Legend: tim incaran selalu ikut bidding war dan menang ~50%', () => {
    let wins = 0;
    const N = 2000;
    for (let i = 0; i < N; i++) {
      const r = drafter.draft(ctx(card('legend', i % 50), { targetTeam: 'dewi', seed: `L${i}` }));
      expect(r.contenders).toContain('dewi');
      if (r.team === 'dewi') wins++;
    }
    expect(wins / N).toBeGreaterThan(0.45);
    expect(wins / N).toBeLessThan(0.55);
  });

  it('Dark System tetap di-poke, tim incaran ikut menyindir', () => {
    const r = drafter.draft(ctx(card('darksystem'), { targetTeam: 'ppq' }));
    expect(r).toMatchObject({ outcome: 'poke', team: null, targetTeam: 'ppq', targetRejected: true });
  });

  it('tier minimal tiap tim dari teams.json', () => {
    const min = Object.fromEntries(gc.teams.map((t) => [t.id, t.minTierForTarget]));
    expect(min).toEqual({
      epos: 'pro', ppq: 'rising', onik: 'legend', napi: 'rising', begitron: 'rising',
      dewi: 'mpl', gikpam: 'prospect', alterboge: 'rising', likuid: 'prospect',
    });
  });
});

describe('bobot preferensi', () => {
  it('ONIK tidak pernah mendraft non-Legend ke tim utama tanpa diincar', () => {
    for (const tier of ['rising', 'pro', 'mpl'] as const) {
      for (let i = 0; i < 50; i++) expect(drafter.draft(ctx(card(tier, i), { seed: `o${i}` })).team).not.toBe('onik');
    }
  });

  it('PPQ lebih sering mengambil penonton yang sering gift/like', () => {
    const count = (coins: number) => {
      let n = 0;
      for (let i = 0; i < 3000; i++) if (drafter.draft(ctx(card('pro', i % 50), { viewerCoins: coins, seed: `p${i}` })).team === 'ppq') n++;
      return n;
    };
    expect(count(100)).toBeGreaterThan(count(0) * 2);
  });

  it('LIKUID lebih sering mengambil role acak (all/scout)', () => {
    const count = (requestedRole: 'scout' | 'jungle') => {
      let n = 0;
      for (let i = 0; i < 3000; i++) if (drafter.draft(ctx(card('prospect', i % 50), { requestedRole, seed: `l${i}` })).team === 'likuid') n++;
      return n;
    };
    expect(count('scout')).toBeGreaterThan(count('jungle') * 2);
  });
});

describe('Draft Day', () => {
  it('kartu Pro ke atas langsung diperebutkan 2 tim', () => {
    for (const tier of ['pro', 'mpl'] as const) {
      for (let i = 0; i < 20; i++) {
        const r = drafter.draft(ctx(card(tier, i), { draftDay: true, seed: String(i) }));
        expect(r.contenders).toHaveLength(2);
        expect(r.contenders).toContain(r.team);
      }
    }
    expect(drafter.draft(ctx(card('prospect'), { draftDay: true })).contenders).toHaveLength(0);
  });
});
