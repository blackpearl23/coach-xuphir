import type { ServerToDisplay, Viewer } from '@xuphir/shared';
import { loadConfig, type DeepPartial } from '../src/config/loader.js';
import type { Config } from '../src/config/schema.js';
import { Store } from '../src/db/store.js';
import { Game } from '../src/game.js';
import { VirtualClock } from '../src/core/clock.js';
import { Simulator } from '../src/sim/simulator.js';

export interface TestGame {
  game: Game;
  clock: VirtualClock;
  store: Store;
  sim: Simulator;
  /** Semua pesan display yang dikirim, dengan waktu relatif terhadap awal test. */
  sent: { t: number; msg: ServerToDisplay }[];
  of<T extends ServerToDisplay['type']>(type: T): (Extract<ServerToDisplay, { type: T }> & { t: number })[];
  t0: number;
}

/**
 * Timeline yang dipakai test logika: angka PRD awal (0/9/15/20 dtk, timeout 30 dtk). Test tidak ikut
 * berubah saat config.yaml disetel; timeline config.yaml sendiri dites lewat `turn: 'config'`.
 */
export const TEST_TURN = { durationMs: 20_000, introAtMs: 5_000, revealAtMs: 9_000, resultAtMs: 15_000, doneTimeoutMs: 30_000 };

export function makeGame(
  opts: { overrides?: DeepPartial<Config>; dbFile?: string; sessionIds?: string[]; seed?: string; turn?: 'test' | 'config' } = {},
): TestGame {
  const overrides =
    opts.turn === 'config' ? opts.overrides : { ...opts.overrides, turn: { ...TEST_TURN, ...opts.overrides?.turn } };
  const gc = loadConfig({ overrides, checkAudio: false });
  const clock = new VirtualClock();
  const store = new Store(opts.dbFile ?? ':memory:');
  let n = 0;
  const ids = opts.sessionIds ?? [];
  const game = new Game({
    gc,
    store,
    clock,
    seed: opts.seed ?? 'test-seed',
    newSessionId: () => ids[n++] ?? `session-${n}`,
  });
  const t0 = clock.now();
  const sent: TestGame['sent'] = [];
  game.on('display', (msg: ServerToDisplay) => sent.push({ t: clock.now() - t0, msg }));
  game.on('error', (e) => {
    throw e;
  });
  const sim = new Simulator(game, 'test-sim');
  return {
    game,
    clock,
    store,
    sim,
    sent,
    t0,
    of: (type) => sent.filter((s) => s.msg.type === type).map((s) => ({ ...(s.msg as object), t: s.t }) as never),
  };
}

export function viewer(id: string, nickname = id): Viewer {
  return { userId: `uid-${id}`, uniqueId: id, nickname };
}

export const chat = (g: Game, v: Viewer, text: string) => g.ingest({ kind: 'chat', viewer: v, text });
export const gift = (g: Game, v: Viewer, coins: number) => g.ingest({ kind: 'gift', viewer: v, coins });
export const like = (g: Game, v: Viewer, count: number) => g.ingest({ kind: 'like', viewer: v, count });
