// Bridge → Game Server sungguhan (port acak, DB di memori): status TikTok tampil di Operator Panel,
// chat role dari TikTok masuk antrean, gift dihitung koinnya, penonton tercatat.
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { OperatorSnapshot } from '@xuphir/shared';
import { createServer, type RunningServer } from '../../server/src/net/server.js';
import { makeGame, type TestGame } from '../../server/test/helpers.js';
import { ServerLink } from '../src/link.js';
import { mapChat, mapGift, mapViewers } from '../src/map.js';

let t: TestGame;
let srv: RunningServer;
let link: ServerLink;
const state = async () => (await (await fetch(`http://127.0.0.1:${srv.port}/api/state`)).json()) as OperatorSnapshot;
async function until(ok: () => Promise<boolean>, ms = 3000): Promise<void> {
  const end = Date.now() + ms;
  while (!(await ok())) {
    if (Date.now() > end) throw new Error('timeout');
    await new Promise((r) => setTimeout(r, 20));
  }
}

beforeEach(async () => {
  t = makeGame();
  srv = await createServer(t.game, t.sim, { host: '127.0.0.1', port: 0, snapshotThrottleMs: 10 });
  link = new ServerLink({ url: `ws://127.0.0.1:${srv.port}/ws/bridge` });
});
afterEach(async () => {
  await link.stop();
  await srv.close();
  t.store.close();
});

describe('Bridge ke Game Server', () => {
  it('status TikTok, chat role masuk antrean, gift, penonton', async () => {
    t.game.startSession();
    link.start();
    await until(async () => link.connected);
    expect((await state()).monitor.tiktok).toBe('disconnected');
    link.setTikTokConnected(true);
    await until(async () => (await state()).monitor.tiktok === 'connected');

    const user = { id: '9001', displayId: 'penonton_satu', nickname: 'Penonton Satu' };
    link.send(mapViewers({ total: '57' })!);
    link.send(mapChat({ user, content: '!mid' })!);
    link.send(mapGift({ user: { id: '9002', displayId: 'sultan' }, repeatCount: 3, repeatEnd: 1, gift: { name: 'Rose', diamondCount: 1, type: 1 } })!);
    await until(async () => (await state()).monitor.viewers === 57);
    await until(async () => t.game.session!.totals.totalComments >= 1 && t.game.session!.totals.totalCoins >= 3);
    expect(t.game.session!.totals.totalCoins).toBe(3);
    const s = await state();
    const inQueue = s.queue.items.some((q: any) => JSON.stringify(q).includes('9001')) || s.turn !== null;
    expect(inQueue).toBe(true);

    link.setTikTokConnected(false);
    await until(async () => (await state()).monitor.tiktok === 'disconnected');
  });
});
