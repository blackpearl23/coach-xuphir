// Kriteria: kartu Legend tersimpan di SQLite dan tetap muncul di Wall of Legend setelah aplikasi direstart.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { loadConfig } from '../src/config/loader.js';
import { CardGenerator } from '../src/card/generator.js';
import { Store } from '../src/db/store.js';
import { chat, makeGame, viewer } from './helpers.js';

const gen = new CardGenerator(loadConfig({ checkAudio: false }).config);
const SESSION = 'sesi-legend';

/** Cari penonton yang pasti mendapat Legend di sesi ini untuk role jungle. */
function legendViewerId(): string {
  for (let i = 0; ; i++) if (gen.generate({ userId: `uid-L${i}`, role: 'jungle', sessionId: SESSION }).tier === 'legend') return `L${i}`;
}

const tmpDirs: string[] = [];
const tmpDb = () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'xuphir-'));
  tmpDirs.push(dir);
  return path.join(dir, 'coach.db');
};
afterEach(() => {
  for (const d of tmpDirs.splice(0)) fs.rmSync(d, { recursive: true, force: true });
});

describe('Wall of Legend', () => {
  it('Legend tersimpan di SQLite dan tetap muncul setelah restart', () => {
    const dbFile = tmpDb();
    const id = legendViewerId();

    const a = makeGame({ dbFile, sessionIds: [SESSION] });
    a.game.startSession();
    chat(a.game, viewer(id, 'Si Legend'), 'jungle dewi');
    a.clock.advance(15_000);
    const added = a.of('legend.add');
    expect(added).toHaveLength(1);
    expect(added[0].legend).toMatchObject({ userId: `uid-${id}`, name: 'Si Legend', role: 'jungle', sessionId: SESSION });
    expect(added[0].legend.ovr).toBeGreaterThanOrEqual(95);
    a.clock.advance(5_000);
    a.game.endSession();
    a.store.close();

    // "Restart": proses baru, store baru dari file yang sama.
    const b = makeGame({ dbFile });
    const wall = b.game.legends();
    expect(wall).toHaveLength(1);
    expect(wall[0]).toEqual(added[0].legend);
    // Unity yang baru tersambung langsung menerima isi Wall of Legend.
    expect(b.game.displayHello().filter((m) => m.type === 'legend.add')).toHaveLength(1);
    b.store.close();
  });

  it('statistik sesi dan event log tersimpan', () => {
    const dbFile = tmpDb();
    const t = makeGame({ dbFile, sessionIds: ['S-stat'] });
    t.game.startSession();
    t.game.ingest({ kind: 'viewers', count: 77 });
    chat(t.game, viewer('a'), 'mid');
    chat(t.game, viewer('b'), 'halo');
    t.game.ingest({ kind: 'gift', viewer: viewer('c'), coins: 10 });
    t.game.ingest({ kind: 'like', viewer: viewer('d'), count: 25 });
    t.clock.advance(60_000);
    t.game.endSession();
    const row = t.store.getSession('S-stat')!;
    expect(row).toMatchObject({ total_comments: 2, total_likes: 25, total_coins: 10, scout_count: 2, peak_viewers: 77 });
    expect(row.ended_at).not.toBeNull();
    expect(t.store.countLog('S-stat', 'chat')).toBe(2);
    expect(t.store.countLog('S-stat', 'scout')).toBe(2);
    expect(t.store.countLog('S-stat', 'gift')).toBe(1);
    t.store.close();
  });

  it('Wall of Legend menampilkan maksimal 30 terbaru, sisanya tetap di database', () => {
    const store = new Store(':memory:');
    const t = makeGame();
    for (let i = 0; i < 35; i++) {
      t.store.addLegend({ userId: `u${i}`, name: `U${i}`, avatarUrl: null, role: 'mid', stats: { mekanik: 95, makro: 95, rotasi: 95, teamfight: 95, mental: 95, heropool: 95 }, ovr: 95, team: null, sessionId: 's', createdAt: i });
    }
    expect(t.game.legends()).toHaveLength(30);
    expect(t.game.legends()[0].userId).toBe('u34');
    expect(t.store.countLegends()).toBe(35);
    store.close();
  });
});
