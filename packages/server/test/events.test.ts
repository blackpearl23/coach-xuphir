// Bar energi (like) dan event: Happy Hour, Coach Ngamuk, Draft Day, Double Scout, Musim Baru.
import { describe, expect, it } from 'vitest';
import { EVENT_IDS } from '@xuphir/shared';
import { chat, like, makeGame, viewer } from './helpers.js';

describe('bar energi', () => {
  it('setiap like menambah energi; bar penuh memicu satu event acak lalu kosong lagi', () => {
    const t = makeGame();
    t.game.startSession();
    like(t.game, viewer('a'), 1000);
    expect(t.game.energyPercent()).toBe(50);
    like(t.game, viewer('b'), 999);
    expect(t.of('event.start')).toHaveLength(0);
    like(t.game, viewer('c'), 1);
    const started = t.of('event.start');
    expect(started).toHaveLength(1);
    expect(['happyhour', 'ngamuk', 'draftday', 'double']).toContain(started[0].name);
    expect(t.game.energyPercent()).toBe(0);
    expect(t.of('energy.update').map((m) => m.percent)).toContain(50);
  });

  it('ambang bar energi bisa diatur dari panel', () => {
    const t = makeGame();
    t.game.updateSettings({ energyThreshold: 10 });
    t.game.startSession();
    like(t.game, viewer('a'), 10);
    expect(t.of('event.start')).toHaveLength(1);
  });
});

describe('event', () => {
  it('setiap event bisa dipicu manual dan berakhir sesuai durasinya', () => {
    const t = makeGame();
    t.game.startSession();
    const dur = { happyhour: 180_000, ngamuk: 180_000, draftday: 300_000, double: 120_000 } as const;
    for (const name of EVENT_IDS) t.game.startEvent(name);
    expect(t.of('event.start').map((m) => m.name)).toEqual([...EVENT_IDS]);
    for (const [name, ms] of Object.entries(dur)) {
      expect(t.of('event.start').find((m) => m.name === name)!.durationMs).toBe(ms);
    }
    t.clock.advance(120_000);
    expect(t.game.isEventActive('double')).toBe(false);
    expect(t.game.isEventActive('happyhour')).toBe(true);
    t.clock.advance(60_000);
    expect(t.game.isEventActive('happyhour')).toBe(false);
    expect(t.game.isEventActive('ngamuk')).toBe(false);
    t.clock.advance(120_000);
    expect(t.game.isEventActive('draftday')).toBe(false);
    expect(t.of('event.end').map((m) => m.name).sort()).toEqual(['double', 'draftday', 'happyhour', 'ngamuk']);
  });

  it('Happy Hour Legend: eventBoost +0,03 untuk semua giliran', () => {
    const t = makeGame();
    t.game.startSession();
    t.game.startEvent('happyhour');
    chat(t.game, viewer('a'), 'mid');
    const c = t.game.current!.slots[0].card;
    expect(c.eventBoost).toBe(0.03);
    expect(c.u).toBeCloseTo(Math.min(0.9999, t.game.cards.baseU('uid-a', 'mid', t.game.session!.id) + 0.03), 12);
  });

  it('Double Scout: satu giliran memproses 2 penonton sekaligus', () => {
    const t = makeGame();
    t.game.startSession();
    t.game.startEvent('double');
    chat(t.game, viewer('a'), 'mid');
    chat(t.game, viewer('b'), 'gold');
    chat(t.game, viewer('c'), 'exp');
    // a langsung jalan sendiri (saat itu antrian hanya 1), giliran berikutnya b + c.
    t.clock.advance(20_000);
    const start = t.of('turn.start')[1];
    expect(start.split).toBe(true);
    expect(start.players.map((p) => p.userId)).toEqual(['uid-b', 'uid-c']);
    t.clock.advance(15_000);
    expect(t.of('turn.result')[1].results).toHaveLength(2);
  });

  it('Musim Baru: reset Top 3 sesi, Wall of Legend tetap', () => {
    const t = makeGame();
    t.game.startSession();
    for (let i = 0; i < 4; i++) chat(t.game, viewer(`u${i}`), 'mid');
    t.clock.advance(80_000);
    expect(t.game.top3()).toHaveLength(3);
    t.store.addLegend({ userId: 'x', name: 'X', avatarUrl: null, role: 'mid', stats: { mekanik: 99, makro: 99, rotasi: 99, teamfight: 99, mental: 99, heropool: 99 }, ovr: 99, team: 'epos', sessionId: 's', createdAt: 1 });
    const wallBefore = t.game.legends();
    expect(wallBefore.length).toBeGreaterThanOrEqual(1);
    t.game.startEvent('musimbaru');
    expect(t.game.top3()).toHaveLength(0);
    expect(t.of('leaderboard.update').at(-1)!.top3).toEqual([]);
    expect(t.game.legends()).toEqual(wallBefore);
  });

  it('Top 3 sesi: OVR tertinggi', () => {
    const t = makeGame();
    t.game.startSession();
    for (let i = 0; i < 10; i++) chat(t.game, viewer(`u${i}`), 'jungle');
    t.clock.advance(10 * 20_000);
    const all = t.game.history.flatMap((h) => h.players.map((p) => p.ovr)).sort((a, b) => b - a);
    expect(t.game.top3().map((e) => e.ovr)).toEqual(all.slice(0, 3));
  });
});
