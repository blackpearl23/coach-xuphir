// Fase 2: data yang dibutuhkan klien Unity dari server (bootstrap + audio lewat HTTP).
import http from 'node:http';
import path from 'node:path';
import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { ROLES, STATS, TIER_IDS } from '@xuphir/shared';
import { ROOT_DIR } from '../src/config/loader.js';
import { createServer, type RunningServer } from '../src/net/server.js';
import { makeGame, type TestGame } from './helpers.js';

let t: TestGame;
let srv: RunningServer;
let base: string;

beforeAll(async () => {
  t = makeGame();
  srv = await createServer(t.game, t.sim, {
    host: '127.0.0.1',
    port: 0,
    assetsDir: path.resolve(ROOT_DIR, t.game.gc.config.server.audioBase),
  });
  base = `http://127.0.0.1:${srv.port}`;
});
afterAll(async () => {
  await srv.close();
  t.store.close();
});

describe('Bootstrap display', () => {
  it('berisi tim, tier, role, stat, timeline, dan semua kalimat beserta audionya', async () => {
    const res = await fetch(base + '/api/display/bootstrap');
    expect(res.status).toBe(200);
    const b = (await res.json()) as any;
    expect(b.teams).toHaveLength(9);
    for (const team of b.teams) expect(team.color).toMatch(/^#[0-9A-Fa-f]{6}$/);
    expect(b.tiers.map((x: any) => x.id)).toEqual([...TIER_IDS]);
    expect(b.roles.map((x: any) => x.id)).toEqual([...ROLES]);
    expect(b.stats.map((x: any) => x.id)).toEqual([...STATS]);
    expect(b.turn).toEqual({ durationMs: 20000, introAtMs: 5000, revealAtMs: 9000, resultAtMs: 15000, doneTimeoutMs: 30000 });
    expect(b.room).toEqual({ bannerSway: true });
    expect(b.lines).toHaveLength(t.game.gc.lines.length);
    expect(b.lines[0]).toEqual(
      expect.objectContaining({ id: expect.any(String), category: expect.any(String), text: expect.any(String), audio: expect.any(String) }),
    );
  });
});

describe('Tampilan ruangan', () => {
  it('room.bannerSway dari config.yaml bisa dimatikan', async () => {
    const off = makeGame({ overrides: { room: { bannerSway: false } } });
    const srv2 = await createServer(off.game, off.sim, { host: '127.0.0.1', port: 0 });
    try {
      const b = (await (await fetch(`http://127.0.0.1:${srv2.port}/api/display/bootstrap`)).json()) as any;
      expect(b.room).toEqual({ bannerSway: false });
    } finally {
      await srv2.close();
      off.store.close();
    }
  });
});

describe('Aset audio', () => {
  it('menyajikan file audio dari lines.json', async () => {
    const line = t.game.gc.lines[0];
    const res = await fetch(base + '/media/' + line.audio);
    expect(res.status).toBe(200);
    expect(res.headers.get('content-type')).toBe('audio/wav');
    const buf = Buffer.from(await res.arrayBuffer());
    expect(buf.subarray(0, 4).toString('ascii')).toBe('RIFF');
  });

  it('menolak path di luar folder aset dan file yang tidak ada', async () => {
    expect((await fetch(base + '/media/audio/tidak-ada.wav')).status).toBe(404);
    expect((await fetch(base + '/media/..%2F..%2Fpackage.json')).status).toBe(404);
    // Path mentah (tanpa normalisasi fetch).
    const raw = await new Promise<number>((resolve, reject) => {
      http.get({ host: '127.0.0.1', port: srv.port, path: '/media/../config/config.yaml' }, (r) => {
        r.resume();
        resolve(r.statusCode ?? 0);
      }).on('error', reject);
    });
    expect(raw).toBe(404);
  });
});

describe('Panel dan audio berdampingan', () => {
  it('file build panel di /assets/ tetap tersaji saat folder audio aktif', async () => {
    const fs = await import('node:fs');
    const os = await import('node:os');
    const panelDir = fs.mkdtempSync(path.join(os.tmpdir(), 'xuphir-panel-'));
    fs.mkdirSync(path.join(panelDir, 'assets'));
    fs.writeFileSync(path.join(panelDir, 'index.html'), '<script src="/assets/index-x.js"></script>');
    fs.writeFileSync(path.join(panelDir, 'assets', 'index-x.js'), 'console.log(1)');
    const s = await createServer(t.game, t.sim, {
      host: '127.0.0.1',
      port: 0,
      panelDir,
      assetsDir: path.resolve(ROOT_DIR, t.game.gc.config.server.audioBase),
    });
    try {
      const js = await fetch(`http://127.0.0.1:${s.port}/assets/index-x.js`);
      expect(js.status).toBe(200);
      expect(await js.text()).toBe('console.log(1)');
      const line = t.game.gc.lines[0]!;
      expect((await fetch(`http://127.0.0.1:${s.port}/media/${line.audio}`)).status).toBe(200);
    } finally {
      await s.close();
      fs.rmSync(panelDir, { recursive: true, force: true });
    }
  });
});

describe('Port sudah dipakai', () => {
  it('createServer menolak dengan EADDRINUSE dan pesannya menjelaskan langkah perbaikan', async () => {
    const { explainListenError } = await import('../src/net/server.js');
    const err = await createServer(t.game, t.sim, { host: '127.0.0.1', port: srv.port }).then(
      () => null,
      (e: unknown) => e,
    );
    expect((err as NodeJS.ErrnoException).code).toBe('EADDRINUSE');
    const msg = explainListenError(err, 0)!;
    expect(msg).toContain(`Port ${srv.port} sudah dipakai`);
    expect(msg).toContain('npm run dev');
    expect(msg).toContain(`-gameServer http://127.0.0.1:${srv.port + 1}`);
    expect(explainListenError(new Error('lain'), 7420)).toBeNull();
  });
});
