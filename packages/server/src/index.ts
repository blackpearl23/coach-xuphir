import os from 'node:os';
import path from 'node:path';
import { loadConfig, ROOT_DIR } from './config/loader.js';
import { Store } from './db/store.js';
import { Game } from './game.js';
import { RealClock } from './core/clock.js';
import { Simulator } from './sim/simulator.js';
import { createServer, explainListenError } from './net/server.js';

async function main() {
  const gc = loadConfig();
  for (const w of gc.warnings) console.warn(`[config] ${w}`);
  const cfg = gc.config;
  const store = new Store(path.resolve(ROOT_DIR, cfg.server.dbPath));
  const game = new Game({ gc, store, clock: new RealClock() });
  const sim = new Simulator(game, `sim:${Date.now()}`);
  game.on('error', (e) => console.error('[game]', e));

  const srv = await createServer(game, sim, {
    host: cfg.server.host,
    port: Number(process.env.PORT ?? cfg.server.port),
    panelDir: path.join(ROOT_DIR, 'packages/panel/dist'),
    assetsDir: path.resolve(ROOT_DIR, cfg.server.audioBase),
  });
  const lan = Object.values(os.networkInterfaces())
    .flat()
    .filter((i) => i && i.family === 'IPv4' && !i.internal)
    .map((i) => `http://${i!.address}:${srv.port}`);
  console.log(`Coach Xuphir Game Server di http://localhost:${srv.port}`);
  if (lan.length) console.log(`Dari HP di jaringan yang sama: ${lan.join(', ')}`);
  console.log(`Unity (display): ws://localhost:${srv.port}/ws/display`);

  const shutdown = async () => {
    console.log('Menutup server...');
    sim.stopAll();
    if (game.session) game.endSession();
    await srv.close();
    store.close();
    process.exit(0);
  };
  process.on('SIGINT', shutdown);
  process.on('SIGTERM', shutdown);
}

main().catch((e) => {
  const hint = explainListenError(e, Number(process.env.PORT ?? 7420));
  if (hint) console.error(`\n[GAGAL START] ${hint}\n`);
  else console.error(e);
  process.exit(1);
});
