import { afterEach, describe, expect, it } from 'vitest';
import { WebSocketServer } from 'ws';
import type { AddressInfo } from 'node:net';
import { ServerLink } from '../src/link.js';

const viewer = { userId: '1', uniqueId: 'a', nickname: 'A' };
const wait = (ms: number) => new Promise((r) => setTimeout(r, ms));
async function until(ok: () => boolean, ms = 3000): Promise<void> {
  const end = Date.now() + ms;
  while (!ok()) {
    if (Date.now() > end) throw new Error('timeout');
    await wait(10);
  }
}

function fakeServer(port = 0) {
  const got: any[] = [];
  const wss = new WebSocketServer({ port });
  wss.on('connection', (ws) => ws.on('message', (raw) => got.push(JSON.parse(String(raw)))));
  const close = () =>
    new Promise<void>((r) => {
      for (const c of wss.clients) c.terminate();
      wss.close(() => r());
    });
  return { wss, got, close, port: () => (wss.address() as AddressInfo).port };
}

let cleanup: (() => Promise<void>)[] = [];
afterEach(async () => {
  for (const c of cleanup.reverse()) await c();
  cleanup = [];
});

describe('ServerLink', () => {
  it('kirim status TikTok saat tersambung lalu event', async () => {
    const s = fakeServer();
    await new Promise((r) => s.wss.once('listening', r));
    const link = new ServerLink({ url: `ws://127.0.0.1:${s.port()}` });
    cleanup.push(s.close); cleanup.push(() => link.stop());
    link.setTikTokConnected(true);
    link.start();
    await until(() => link.connected);
    link.send({ kind: 'chat', viewer, text: '!mid' });
    await until(() => s.got.length >= 2);
    expect(s.got[0]).toEqual({ kind: 'status', connected: true });
    expect(s.got[1]).toEqual({ kind: 'chat', viewer, text: '!mid' });
    expect(link.sent).toBe(1);
  });

  it('server mati: event ditahan (terbatas), dikirim setelah tersambung lagi', async () => {
    const probe = fakeServer();
    await new Promise((r) => probe.wss.once('listening', r));
    const port = probe.port();
    await probe.close();

    const link = new ServerLink({ url: `ws://127.0.0.1:${port}`, maxQueue: 3 });
    cleanup.push(() => link.stop());
    link.start();
    for (let i = 0; i < 5; i++) link.send({ kind: 'like', viewer, count: i + 1 });
    expect(link.queued).toBe(3);
    expect(link.dropped).toBe(2);

    const s = fakeServer(port);
    cleanup.push(s.close);
    await until(() => s.got.filter((m) => m.kind === 'like').length === 3, 5000);
    expect(s.got[0]).toEqual({ kind: 'status', connected: false });
    expect(s.got.filter((m) => m.kind === 'like').map((m) => m.count)).toEqual([3, 4, 5]);
    expect(link.queued).toBe(0);
  });
});
