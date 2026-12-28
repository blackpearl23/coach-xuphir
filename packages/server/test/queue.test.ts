// Kriteria: gift kecil menaikkan entri ke P1, gift besar langsung discout setelah giliran berjalan.
import { describe, expect, it } from 'vitest';
import { ScoutQueue } from '../src/queue/queue.js';
import { chat, gift, makeGame, viewer } from './helpers.js';

const add = (q: ScoutQueue, id: string, lane: 0 | 1 | 2 = 0, at = 0) =>
  q.add({ viewer: viewer(id), name: id, role: 'mid', team: null, lane, enqueuedAt: at });

describe('ScoutQueue (unit)', () => {
  it('tiga lapis prioritas, FIFO di dalam lapis', () => {
    const q = new ScoutQueue(60_000);
    add(q, 'a', 0);
    add(q, 'b', 1);
    add(q, 'c', 0);
    add(q, 'd', 2);
    add(q, 'e', 1);
    add(q, 'f', 2);
    expect(q.list().map((e) => e.viewer.uniqueId)).toEqual(['d', 'f', 'b', 'e', 'a', 'c']);
    const order: string[] = [];
    for (let e = q.next(0); e; e = q.next(0)) order.push(e.viewer.uniqueId);
    expect(order).toEqual(['d', 'f', 'b', 'e', 'a', 'c']);
  });

  it('satu entri per penonton', () => {
    const q = new ScoutQueue(60_000);
    expect(add(q, 'a')).not.toBeNull();
    expect(add(q, 'a', 2)).toBeNull();
    expect(q.length).toBe(1);
  });

  it('naik lapis tanpa kehilangan role, ke belakang lapis baru, tidak pernah turun', () => {
    const q = new ScoutQueue(60_000);
    add(q, 'x', 1);
    q.add({ viewer: viewer('a'), name: 'a', role: 'jungle', team: 'epos', lane: 0, enqueuedAt: 0 });
    add(q, 'b', 0);
    q.promote('uid-a', 1);
    expect(q.list().map((e) => e.viewer.uniqueId)).toEqual(['x', 'a', 'b']);
    expect(q.find('uid-a')).toMatchObject({ role: 'jungle', team: 'epos', lane: 1 });
    q.promote('uid-a', 0);
    expect(q.find('uid-a')!.lane).toBe(1);
    q.promote('uid-a', 2);
    expect(q.list()[0].viewer.uniqueId).toBe('a');
  });

  it('entri P0 kedaluwarsa setelah batas waktu; P1/P2 tidak', () => {
    const q = new ScoutQueue(20 * 60_000);
    add(q, 'old', 0, 0);
    add(q, 'p1', 1, 0);
    add(q, 'new', 0, 10 * 60_000);
    expect(q.expire(20 * 60_000 - 1)).toHaveLength(0);
    expect(q.expire(20 * 60_000).map((e) => e.viewer.uniqueId)).toEqual(['old']);
    expect(q.list().map((e) => e.viewer.uniqueId)).toEqual(['p1', 'new']);
  });

  it('operator: hapus dan pindahkan ke atas', () => {
    const q = new ScoutQueue(60_000);
    const a = add(q, 'a', 1)!;
    const b = add(q, 'b', 0)!;
    add(q, 'c', 0);
    q.moveToTop(b.id);
    expect(q.list()[0].viewer.uniqueId).toBe('b');
    q.remove(a.id);
    expect(q.list().map((e) => e.viewer.uniqueId)).toEqual(['b', 'c']);
  });
});

describe('gift dan prioritas (game)', () => {
  it('gift kecil menaikkan entri P0 ke P1 tanpa kehilangan role', () => {
    const { game } = makeGame();
    game.startSession();
    chat(game, viewer('now'), 'mid'); // giliran berjalan
    chat(game, viewer('a'), 'roam');
    chat(game, viewer('b'), 'jungle epos');
    chat(game, viewer('c'), 'gold');
    gift(game, viewer('b'), 5);
    const list = game.queue.list();
    expect(list.map((e) => e.viewer.uniqueId)).toEqual(['b', 'a', 'c']);
    expect(list[0]).toMatchObject({ lane: 1, role: 'jungle', team: 'epos', giftCoins: 5 });
  });

  it('gift besar: penonton langsung discout tepat setelah giliran yang sedang berjalan', () => {
    const { game, clock } = makeGame();
    game.startSession();
    chat(game, viewer('now'), 'mid');
    const running = game.current!.id;
    for (let i = 0; i < 10; i++) chat(game, viewer(`p0-${i}`), 'gold');
    gift(game, viewer('p1'), 10); // gift kecil tanpa komentar: P1
    chat(game, viewer('whale'), 'exp');
    gift(game, viewer('whale'), 99);
    expect(game.queue.list()[0]).toMatchObject({ lane: 2, role: 'exp' });
    expect(game.current!.id).toBe(running); // giliran berjalan tidak dipotong
    clock.advance(20_000);
    expect(game.current!.slots[0].entry.viewer.uniqueId).toBe('whale');
    expect(game.current!.slots[0].card.role).toBe('exp');
    clock.advance(20_000);
    expect(game.current!.slots[0].entry.viewer.uniqueId).toBe('p1');
    clock.advance(20_000);
    expect(game.current!.slots[0].entry.viewer.uniqueId).toBe('p0-0');
  });

  it('gift tanpa komentar keyword: masuk antrian dengan role scout di lapis yang sesuai', () => {
    const { game } = makeGame();
    game.startSession();
    chat(game, viewer('now'), 'mid');
    gift(game, viewer('s'), 1);
    gift(game, viewer('b'), 500);
    expect(game.queue.list().map((e) => [e.viewer.uniqueId, e.role, e.lane])).toEqual([
      ['b', 'scout', 2],
      ['s', 'scout', 1],
    ]);
  });

  it('ambang gift dari gifts.json: 1–98 kecil, >= 99 besar', () => {
    const { game } = makeGame();
    expect(game.giftLane(1)).toBe(1);
    expect(game.giftLane(98)).toBe(1);
    expect(game.giftLane(99)).toBe(2);
    expect(game.giftLane(5000)).toBe(2);
  });

  it('gift memicu efek kosmetik dan ucapan terima kasih (dibatasi jedanya)', () => {
    const t = makeGame();
    t.game.startSession();
    gift(t.game, viewer('a'), 1);
    gift(t.game, viewer('b'), 300);
    expect(t.of('fx.gift').map((m) => m.size)).toEqual(['small', 'big']);
    const thanks = t.of('coach.say').filter((m) => m.reason === 'gift');
    expect(thanks).toHaveLength(1);
    expect(thanks[0].lineId.startsWith('gift.small')).toBe(true);
  });

  it('giftBoost mati secara default: kartu tidak di-boost', () => {
    const { game } = makeGame();
    expect(game.settings.giftBoostEnabled).toBe(false);
    game.startSession();
    gift(game, viewer('a'), 999);
    expect(game.current!.slots[0].card).toMatchObject({ giftBoost: 0, boosted: false });
  });

  it('giftBoost menyala: boost sesuai koin, maksimum +0,05, berlabel BOOSTED', () => {
    const { game, clock } = makeGame();
    game.updateSettings({ giftBoostEnabled: true });
    game.startSession();
    gift(game, viewer('a'), 5);
    expect(game.current!.slots[0].card).toMatchObject({ giftBoost: 0.01, boosted: true });
    clock.advance(20_000);
    gift(game, viewer('b'), 100_000);
    expect(game.current!.slots[0].card.giftBoost).toBe(0.05);
    expect(game.current!.slots[0].cardData.boosted).toBe(true);
    // Koin yang dikirim selama mengantri ikut dihitung.
    chat(game, viewer('c'), 'mid');
    gift(game, viewer('c'), 5);
    gift(game, viewer('c'), 5);
    clock.advance(20_000);
    expect(game.current!.slots[0].card.giftBoost).toBe(0.02);
  });
});
