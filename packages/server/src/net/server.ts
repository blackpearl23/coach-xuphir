import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import { WebSocketServer, WebSocket } from 'ws';
import { EVENT_IDS, EVENT_LABELS, ROLES, ROLE_LABELS, STATS, STAT_LABELS, type DisplayToServer, type EventId, type InboundEvent } from '@xuphir/shared';
import type { Game } from '../game.js';
import type { Simulator } from '../sim/simulator.js';

export interface ServerOptions {
  host: string;
  port: number;
  /** Folder hasil build Operator Panel (opsional). */
  panelDir?: string;
  /** Jeda minimum antar snapshot ke operator. */
  snapshotThrottleMs?: number;
  /** Folder aset (berisi audio/). Disajikan di /media/... (bukan /assets, itu milik build panel Vite) untuk klien Unity. */
  assetsDir?: string;
}

export interface RunningServer {
  http: http.Server;
  port: number;
  close(): Promise<void>;
}

class HttpError extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message);
  }
}

type Handler = (body: Record<string, unknown>, params: Record<string, string>) => unknown;

const MIME: Record<string, string> = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.ico': 'image/x-icon',
  '.json': 'application/json',
  '.wav': 'audio/wav',
  '.ogg': 'audio/ogg',
  '.mp3': 'audio/mpeg',
};

function readBody(req: http.IncomingMessage): Promise<Record<string, unknown>> {
  return new Promise((resolve, reject) => {
    let data = '';
    req.on('data', (c) => {
      data += c;
      if (data.length > 1_000_000) reject(new HttpError(413, 'body terlalu besar'));
    });
    req.on('end', () => {
      if (!data) return resolve({});
      try {
        const v = JSON.parse(data);
        resolve(v && typeof v === 'object' ? v : {});
      } catch {
        reject(new HttpError(400, 'JSON tidak valid'));
      }
    });
    req.on('error', reject);
  });
}

const num = (v: unknown, name: string): number => {
  const n = Number(v);
  if (!Number.isFinite(n)) throw new HttpError(400, `${name} harus angka`);
  return n;
};
const str = (v: unknown): string | undefined => (typeof v === 'string' && v.trim() ? v.trim() : undefined);

export function createServer(game: Game, sim: Simulator, opts: ServerOptions): Promise<RunningServer> {
  const routes: { method: string; re: RegExp; keys: string[]; fn: Handler }[] = [];
  const route = (method: string, pattern: string, fn: Handler) => {
    const keys: string[] = [];
    const re = new RegExp('^' + pattern.replace(/:(\w+)/g, (_, k) => (keys.push(k), '([^/]+)')) + '$');
    routes.push({ method, re, keys, fn });
  };
  const guard = <T>(fn: () => T): T => {
    try {
      return fn();
    } catch (e) {
      if (e instanceof HttpError) throw e;
      throw new HttpError(409, (e as Error).message);
    }
  };

  const snapshot = () => ({ ...game.snapshot(), sim: sim.rates() });

  route('GET', '/api/state', () => snapshot());
  route('GET', '/api/legends', () => game.legends());
  route('GET', '/api/lines', () => Object.fromEntries(game.gc.lines.map((l) => [l.id, { text: l.text, mode: l.mode }])));
  // Data statis untuk klien Unity, diambil sekali saat tersambung.
  route('GET', '/api/display/bootstrap', () => {
    const cfg = game.gc.config;
    return {
      teams: game.gc.teams.map((t) => ({ id: t.id, name: t.name, color: t.color, rival: t.rival, logo: t.logo ?? null, plaque: t.plaque ?? null })),
      tiers: cfg.card.tiers.map((t) => ({ id: t.id, label: t.label, ovrMin: t.ovrMin, ovrMax: t.ovrMax })),
      roles: ROLES.map((r) => ({ id: r, label: ROLE_LABELS[r] })),
      stats: STATS.map((s) => ({ id: s, label: STAT_LABELS[s] })),
      events: EVENT_IDS.map((e) => ({ id: e, label: EVENT_LABELS[e] })),
      turn: { durationMs: cfg.turn.durationMs, introAtMs: cfg.turn.introAtMs, revealAtMs: cfg.turn.revealAtMs, resultAtMs: cfg.turn.resultAtMs, doneTimeoutMs: cfg.turn.doneTimeoutMs },
      assetsBase: '/media/',
      room: { bannerSway: cfg.room.bannerSway },
      lines: game.displayLines(),
    };
  });
  route('POST', '/api/session/start', () => ({ sessionId: guard(() => game.startSession()) }));
  route('POST', '/api/session/end', () => {
    sim.stopAll();
    guard(() => game.endSession());
    return { ok: true };
  });
  route('POST', '/api/queue/pause', () => (game.pause(), { ok: true }));
  route('POST', '/api/queue/resume', () => (game.resume(), { ok: true }));
  route('POST', '/api/queue/skip', () => ({ ok: game.skip() }));
  route('POST', '/api/queue/:id/remove', (_, p) => {
    if (!game.removeEntry(p.id)) throw new HttpError(404, 'entri tidak ada');
    return { ok: true };
  });
  route('POST', '/api/queue/:id/top', (_, p) => {
    if (!game.moveEntryToTop(p.id)) throw new HttpError(404, 'entri tidak ada');
    return { ok: true };
  });
  route('GET', '/api/bans', () => game.moderation.list());
  route('POST', '/api/bans', (b) => {
    const user = str(b.user);
    if (!user) throw new HttpError(400, 'user wajib diisi');
    return { banned: game.ban(user) };
  });
  route('POST', '/api/bans/:user/remove', (_, p) => (game.unban(decodeURIComponent(p.user)), { ok: true }));
  route('POST', '/api/events/:name/start', (_, p) => {
    if (!EVENT_IDS.includes(p.name as EventId)) throw new HttpError(404, `event "${p.name}" tidak dikenal`);
    guard(() => game.startEvent(p.name as EventId, 'operator'));
    return { ok: true };
  });
  route('POST', '/api/events/:name/end', (_, p) => (game.endEvent(p.name as EventId), { ok: true }));
  route('POST', '/api/config', (b) => guard(() => game.updateSettings(b)));
  route('POST', '/api/lines/reload', () => guard(() => game.reloadLines()));
  route('POST', '/api/sim/comment', (b) => {
    const text = str(b.text);
    if (!text) throw new HttpError(400, 'text wajib diisi');
    sim.comment(text, str(b.user));
    return { ok: true };
  });
  route('POST', '/api/sim/gift', (b) => (sim.gift(num(b.coins, 'coins'), str(b.user)), { ok: true }));
  route('POST', '/api/sim/like', (b) => (sim.like(num(b.count ?? 1, 'count'), str(b.user)), { ok: true }));
  route('POST', '/api/sim/storm', (b) => (sim.setStorm(num(b.rate ?? 0, 'rate')), sim.rates()));
  route('POST', '/api/sim/auto', (b) => (sim.setAuto(num(b.rate ?? 0, 'rate')), sim.rates()));

  const send = (res: http.ServerResponse, status: number, body: unknown) => {
    res.writeHead(status, { 'content-type': 'application/json; charset=utf-8', 'access-control-allow-origin': '*' });
    res.end(JSON.stringify(body));
  };

  /** /media/<path>: audio untuk Unity. Hanya file di dalam assetsDir. */
  const serveAsset = (req: http.IncomingMessage, res: http.ServerResponse): boolean => {
    if (!opts.assetsDir) return false;
    const url = decodeURIComponent((req.url ?? '/').split('?')[0]);
    if (!url.startsWith('/media/')) return false;
    const root = path.resolve(opts.assetsDir);
    const file = path.resolve(root, '.' + url.slice('/media'.length));
    if (!file.startsWith(root + path.sep) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) {
      send(res, 404, { error: 'aset tidak ditemukan' });
      return true;
    }
    res.writeHead(200, {
      'content-type': MIME[path.extname(file).toLowerCase()] ?? 'application/octet-stream',
      'content-length': fs.statSync(file).size,
      'cache-control': 'max-age=3600',
    });
    fs.createReadStream(file).pipe(res);
    return true;
  };

  const serveStatic = (req: http.IncomingMessage, res: http.ServerResponse): boolean => {
    if (!opts.panelDir || !fs.existsSync(opts.panelDir)) return false;
    const url = decodeURIComponent((req.url ?? '/').split('?')[0]);
    let file = path.normalize(path.join(opts.panelDir, url));
    if (!file.startsWith(path.normalize(opts.panelDir))) return false;
    if (!fs.existsSync(file) || fs.statSync(file).isDirectory()) file = path.join(opts.panelDir, 'index.html');
    if (!fs.existsSync(file)) return false;
    res.writeHead(200, { 'content-type': MIME[path.extname(file)] ?? 'application/octet-stream' });
    fs.createReadStream(file).pipe(res);
    return true;
  };

  const server = http.createServer(async (req, res) => {
    const method = req.method ?? 'GET';
    const url = (req.url ?? '/').split('?')[0];
    if (method === 'OPTIONS') {
      res.writeHead(204, {
        'access-control-allow-origin': '*',
        'access-control-allow-methods': 'GET,POST,OPTIONS',
        'access-control-allow-headers': 'content-type',
      });
      return res.end();
    }
    if (url.startsWith('/api/')) {
      for (const r of routes) {
        if (r.method !== method) continue;
        const m = r.re.exec(url);
        if (!m) continue;
        try {
          const body = method === 'POST' ? await readBody(req) : {};
          const params = Object.fromEntries(r.keys.map((k, i) => [k, m[i + 1]]));
          const out = r.fn(body, params);
          pushSnapshot();
          return send(res, 200, out ?? { ok: true });
        } catch (e) {
          const status = e instanceof HttpError ? e.status : 500;
          if (status === 500) game.emit('error', e);
          return send(res, status, { error: (e as Error).message });
        }
      }
      return send(res, 404, { error: 'tidak ditemukan' });
    }
    if (method === 'GET' && serveAsset(req, res)) return;
    if (method === 'GET' && serveStatic(req, res)) return;
    res.writeHead(200, { 'content-type': 'text/plain; charset=utf-8' });
    res.end('Coach Xuphir Game Server. Operator Panel: jalankan `npm run dev:panel` atau `npm run build:panel`.');
  });

  // --- WebSocket -----------------------------------------------------------
  const displayWss = new WebSocketServer({ noServer: true });
  const operatorWss = new WebSocketServer({ noServer: true });
  const bridgeWss = new WebSocketServer({ noServer: true });

  server.on('upgrade', (req, socket, head) => {
    const url = (req.url ?? '').split('?')[0];
    const target = url === '/ws/display' ? displayWss : url === '/ws/operator' ? operatorWss : url === '/ws/bridge' ? bridgeWss : null;
    if (!target) return socket.destroy();
    target.handleUpgrade(req, socket, head, (ws) => target.emit('connection', ws, req));
  });

  const broadcast = (wss: WebSocketServer, data: string) => {
    for (const c of wss.clients) if (c.readyState === WebSocket.OPEN) c.send(data);
  };

  // Display (Unity): menerima semua perintah tampilan, membalas turn.done.
  const onDisplay = (msg: unknown) => broadcast(displayWss, JSON.stringify(msg));
  game.on('display', onDisplay);
  displayWss.on('connection', (ws) => {
    game.displayClients = displayWss.clients.size;
    for (const m of game.displayHello()) ws.send(JSON.stringify(m));
    ws.on('message', (raw) => {
      try {
        const m = JSON.parse(String(raw)) as DisplayToServer;
        if (m?.type === 'turn.done') game.turnDone(Number(m.turnId));
      } catch {
        /* pesan rusak diabaikan */
      }
    });
    ws.on('close', () => {
      game.displayClients = displayWss.clients.size;
      pushSnapshot();
    });
    pushSnapshot();
  });

  // Bridge (Fase 3): event TikTok ternormalisasi.
  bridgeWss.on('connection', (ws) => {
    game.bridgeConnected = true;
    ws.on('message', (raw) => {
      try {
        const m = JSON.parse(String(raw)) as InboundEvent | { kind: 'status'; connected: boolean };
        if (m.kind === 'status') game.bridgeConnected = !!m.connected;
        else game.ingest(m);
      } catch (e) {
        game.emit('error', e);
      }
    });
    ws.on('close', () => {
      game.bridgeConnected = bridgeWss.clients.size > 0;
      pushSnapshot();
    });
    pushSnapshot();
  });

  // Operator: snapshot state (di-throttle) setiap ada perubahan, plus detak 1 detik.
  const throttle = opts.snapshotThrottleMs ?? 250;
  let pending: NodeJS.Timeout | null = null;
  let last = 0;
  function pushSnapshot(): void {
    if (!operatorWss.clients.size || pending) return;
    const wait = Math.max(0, last + throttle - Date.now());
    pending = setTimeout(() => {
      pending = null;
      last = Date.now();
      broadcast(operatorWss, JSON.stringify({ type: 'snapshot', data: snapshot() }));
    }, wait);
  }
  const onChanged = () => pushSnapshot();
  game.on('changed', onChanged);
  const beat = setInterval(pushSnapshot, 1000);
  operatorWss.on('connection', (ws) => {
    ws.send(JSON.stringify({ type: 'snapshot', data: snapshot() }));
  });

  return new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(opts.port, opts.host, () => {
      const addr = server.address();
      const port = typeof addr === 'object' && addr ? addr.port : opts.port;
      resolve({
        http: server,
        port,
        close: () =>
          new Promise<void>((done) => {
            clearInterval(beat);
            if (pending) clearTimeout(pending);
            game.off('display', onDisplay);
            game.off('changed', onChanged);
            for (const w of [displayWss, operatorWss, bridgeWss]) {
              for (const c of w.clients) c.terminate();
              w.close();
            }
            server.close(() => done());
            server.closeAllConnections();
          }),
      });
    });
  });
}

/**
 * Pesan yang bisa ditindaklanjuti bila server gagal listen (paling sering: port sudah dipakai `npm run dev`
 * atau simulasi lain, sehingga Unity tersambung ke server yang sesinya belum dimulai). null = error lain.
 */
export function explainListenError(e: unknown, fallbackPort: number): string | null {
  const err = e as (NodeJS.ErrnoException & { port?: number }) | undefined;
  const code = err?.code;
  const port = typeof err?.port === 'number' ? err.port : fallbackPort;
  if (code === 'EADDRINUSE') {
    return [
      `Port ${port} sudah dipakai proses lain (biasanya \`npm run dev\` atau simulasi yang masih jalan).`,
      `Unity akan tersambung ke proses itu, bukan ke yang ini.`,
      `- Hentikan proses lama dulu (Ctrl+C di terminalnya), lalu jalankan ulang perintah ini, atau`,
      `- pakai port lain: PORT=${port + 1} <perintah>, lalu jalankan Unity dengan -gameServer http://127.0.0.1:${port + 1}`,
      `  (atau isi "server" di unity/display.json).`,
    ].join('\n');
  }
  if (code === 'EACCES') return `Tidak punya izin membuka port ${port}. Pakai port lain lewat variabel PORT.`;
  return null;
}

