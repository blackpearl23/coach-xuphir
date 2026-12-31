// Kriteria: panel bisa pause/skip, ban, memicu setiap event, dan menjalankan simulator.
// Diuji lewat REST + WebSocket sungguhan (server di port acak), game memakai jam virtual.
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import WebSocket from 'ws';
import { EVENT_IDS, type OperatorSnapshot, type ServerToDisplay } from '@xuphir/shared';
import { createServer, type RunningServer } from '../src/net/server.js';
import { makeGame, type TestGame } from './helpers.js';

let t: TestGame;
let srv: RunningServer;
let base: string;

const api = async (method: 'GET' | 'POST', url: string, body?: unknown) => {
  const res = await fetch(base + url, {
    method,
    headers: { 'content-type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: res.status, body: (await res.json()) as any };
};
const state = async () => (await api('GET', '/api/state')).body as OperatorSnapshot;

beforeEach(async () => {
  t = makeGame();
  srv = await createServer(t.game, t.sim, { host: '127.0.0.1', port: 0, snapshotThrottleMs: 10 });
  base = `http://127.0.0.1:${srv.port}`;
});
afterEach(async () => {
  await srv.close();
  t.store.close();
});

describe('Operator Panel API', () => {
  it('mulai dan akhiri sesi', async () => {
    expect((await state()).session).toBeNull();
    const r = await api('POST', '/api/session/start');
    expect(r.status).toBe(200);
    expect((await state()).session?.id).toBe(r.body.sessionId);
    expect((await api('POST', '/api/session/start')).status).toBe(409);
    await api('POST', '/api/session/end');
    expect((await state()).session).toBeNull();
  });

  it('simulator: komentar, gift (nilai koin), like dengan username buatan', async () => {
    await api('POST', '/api/session/start');
    await api('POST', '/api/sim/comment', { user: 'budi', text: 'jungle epos' });
    await api('POST', '/api/sim/comment', { user: 'sari', text: 'mid' });
    await api('POST', '/api/sim/gift', { user: 'joko', coins: 150 });
    await api('POST', '/api/sim/like', { user: 'sari', count: 500 });
    const s = await state();
    expect(s.turn?.players[0]).toMatchObject({ name: 'budi', role: 'jungle' });
    expect(s.queue.items.map((i) => [i.name, i.lane])).toEqual([
      ['joko', 2],
      ['sari', 0],
    ]);
    expect(s.energy.percent).toBe(25);
    expect(s.monitor.commentsPerMinute).toBe(2);
    expect(s.monitor.coinsPerHour).toBe(150);
    expect((await api('POST', '/api/sim/comment', { text: '' })).status).toBe(400);
  });

  it('mode badai: 50 komentar/detik', async () => {
    await api('POST', '/api/session/start');
    expect((await api('POST', '/api/sim/storm', { rate: 50 })).body.stormRate).toBe(50);
    t.clock.advance(10_000);
    await api('POST', '/api/sim/storm', { rate: 0 });
    const s = await state();
    expect(t.sim.sent).toBeGreaterThanOrEqual(500);
    expect(s.queue.length).toBeGreaterThan(50);
    expect(s.monitor.errors).toBe(0);
    t.clock.advance(10_000);
    expect(t.sim.sent).toBeLessThanOrEqual(550);
  });

  it('pause/lanjut dan skip giliran berjalan', async () => {
    await api('POST', '/api/session/start');
    for (const u of ['a', 'b', 'c']) await api('POST', '/api/sim/comment', { user: u, text: 'scout' });
    expect((await state()).turn?.players[0].name).toBe('a');

    await api('POST', '/api/queue/pause');
    t.clock.advance(20_000); // giliran a selesai, tapi tidak ada giliran baru
    let s = await state();
    expect(s.paused).toBe(true);
    expect(s.turn).toBeNull();
    expect(s.queue.length).toBe(2);

    await api('POST', '/api/queue/resume');
    expect((await state()).turn?.players[0].name).toBe('b');

    t.clock.advance(3_000);
    expect((await api('POST', '/api/queue/skip')).body.ok).toBe(true);
    s = await state();
    expect(s.turn?.players[0].name).toBe('c');
    expect(t.of('turn.skip')).toHaveLength(1);
    // Skip sebelum hasil: slot role b dikembalikan, b boleh minta lagi.
    expect(t.game.history.at(-1)).toMatchObject({ skipped: true });
  });

  it('hapus entri dan pindahkan entri ke atas', async () => {
    await api('POST', '/api/session/start');
    for (const u of ['now', 'a', 'b', 'c']) await api('POST', '/api/sim/comment', { user: u, text: 'mid' });
    let s = await state();
    const [a, , c] = s.queue.items;
    await api('POST', `/api/queue/${c.id}/top`);
    await api('POST', `/api/queue/${a.id}/remove`);
    s = await state();
    expect(s.queue.items.map((i) => i.name)).toEqual(['c', 'b']);
    expect((await api('POST', '/api/queue/nope/remove')).status).toBe(404);
  });

  it('ban: komentar dan gift orang itu diabaikan, daftar disimpan permanen', async () => {
    await api('POST', '/api/session/start');
    await api('POST', '/api/sim/comment', { user: 'now', text: 'mid' });
    await api('POST', '/api/sim/comment', { user: 'troll', text: 'gold' });
    await api('POST', '/api/bans', { user: '@Troll' });
    let s = await state();
    expect(s.bans).toEqual(['troll']);
    expect(s.queue.items).toHaveLength(0); // entri yang sudah ada ikut dibuang
    await api('POST', '/api/sim/comment', { user: 'troll', text: 'jungle' });
    await api('POST', '/api/sim/gift', { user: 'troll', coins: 500 });
    s = await state();
    expect(s.queue.items).toHaveLength(0);
    expect(t.of('fx.gift')).toHaveLength(0);
    expect(t.store.listBans()).toEqual(['troll']);
    await api('POST', '/api/bans/troll/remove');
    expect((await state()).bans).toEqual([]);
  });

  it('filter kata kasar pada nama tampilan', async () => {
    await api('POST', '/api/session/start');
    t.game.ingest({ kind: 'chat', viewer: { userId: 'x1', uniqueId: 'x1', nickname: 'Si Bangsat 99' }, text: 'mid' });
    t.game.ingest({ kind: 'chat', viewer: { userId: 'x2', uniqueId: 'x2', nickname: 'Asuransi Jaya' }, text: 'mid' });
    t.game.ingest({ kind: 'chat', viewer: { userId: 'x3', uniqueId: 'x3', nickname: 'go8l0k T0L0L' }, text: 'mid' });
    const s = await state();
    expect(s.turn?.players[0].name).toBe('Si ******* 99');
    expect(s.queue.items.map((i) => i.name)).toEqual(['Asuransi Jaya', 'go8l0k *****']);
  });

  it('memicu setiap event manual', async () => {
    await api('POST', '/api/session/start');
    for (const name of EVENT_IDS) expect((await api('POST', `/api/events/${name}/start`)).status).toBe(200);
    const s = await state();
    expect(s.activeEvents.map((e) => e.name).sort()).toEqual(['double', 'draftday', 'happyhour', 'ngamuk']);
    expect(t.of('event.start').map((m) => m.name)).toEqual([...EVENT_IDS]);
    expect((await api('POST', '/api/events/bogus/start')).status).toBe(404);
  });

  it('toggle konfigurasi: giftBoostEnabled, ambang energi, durasi giliran, allowSpicy', async () => {
    const r = await api('POST', '/api/config', { giftBoostEnabled: true, energyThreshold: 500, turnDurationMs: 15000, allowSpicy: false });
    expect(r.body).toEqual({ giftBoostEnabled: true, energyThreshold: 500, turnDurationMs: 15000, allowSpicy: false, voiceVolume: 1, sfxVolume: 1, musicVolume: 1, aliasesEnabled: true });
    expect((await api('POST', '/api/config', { aliasesEnabled: false })).body.aliasesEnabled).toBe(false);
    expect((await state()).config.aliasesEnabled).toBe(false);
    await api('POST', '/api/config', { aliasesEnabled: true });
    expect((await state()).config).toEqual(r.body);
    expect((await api('POST', '/api/config', { turnDurationMs: 10 })).status).toBe(409);
    // Slider volume audio Unity.
    const v = await api('POST', '/api/config', { sfxVolume: 0.35 });
    expect(v.body).toMatchObject({ sfxVolume: 0.35, voiceVolume: 1 });
    expect(t.of('audio.volume').at(-1)).toMatchObject({ voice: 1, sfx: 0.35, music: 1 });
    expect((await api('POST', '/api/config', { musicVolume: 2 })).status).toBe(409);
  });
});

describe('WebSocket', () => {
  const open = (path: string) =>
    new Promise<{ ws: WebSocket; msgs: any[] }>((resolve, reject) => {
      const ws = new WebSocket(`ws://127.0.0.1:${srv.port}${path}`);
      const msgs: any[] = [];
      ws.on('message', (d) => msgs.push(JSON.parse(String(d))));
      ws.on('open', () => resolve({ ws, msgs }));
      ws.on('error', reject);
    });
  const until = async (fn: () => boolean, ms = 2000) => {
    const end = Date.now() + ms;
    while (!fn()) {
      if (Date.now() > end) throw new Error('timeout');
      await new Promise((r) => setTimeout(r, 10));
    }
  };

  it('Unity (display) menerima perintah tampilan dan membalas turn.done', async () => {
    const d = await open('/ws/display');
    await until(() => t.game.displayClients === 1);
    await api('POST', '/api/session/start');
    await api('POST', '/api/sim/comment', { user: 'a', text: 'mid' });
    await api('POST', '/api/sim/comment', { user: 'b', text: 'mid' });
    t.clock.advance(20_000);
    await until(() => d.msgs.some((m: ServerToDisplay) => m.type === 'turn.result'));
    expect(t.game.current?.id).toBe(1); // menunggu turn.done
    d.ws.send(JSON.stringify({ type: 'turn.done', turnId: 1 }));
    await until(() => t.game.current?.id === 2);
    const types = d.msgs.map((m) => m.type);
    for (const k of ['queue.update', 'leaderboard.update', 'energy.update', 'session.start', 'turn.start', 'card.reveal', 'turn.result']) {
      expect(types).toContain(k);
    }
    d.ws.close();
    await until(() => t.game.displayClients === 0);
  });

  it('operator menerima snapshot langsung', async () => {
    const o = await open('/ws/operator');
    await until(() => o.msgs.length > 0);
    expect(o.msgs[0].type).toBe('snapshot');
    await api('POST', '/api/session/start');
    await until(() => o.msgs.some((m) => m.data?.session));
    o.ws.close();
  });

  it('bridge: event TikTok ternormalisasi masuk lewat /ws/bridge', async () => {
    await api('POST', '/api/session/start');
    const b = await open('/ws/bridge');
    b.ws.send(JSON.stringify({ kind: 'chat', viewer: { userId: '1', uniqueId: 'real', nickname: 'Real' }, text: 'gold' }));
    await until(() => t.game.current !== null);
    expect((await state()).monitor.tiktok).toBe('connected');
    b.ws.close();
  });
});
