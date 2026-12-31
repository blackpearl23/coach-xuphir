// Simulasi satu sesi 1 jam (syarat selesai Fase 1).
//
//   npm run sim:1h                     jam virtual, selesai dalam hitungan detik, DB di memori
//   npm run sim:1h -- --realtime       1 jam sungguhan + server (panel/Unity bisa tersambung), DB data/sim.db
//   npm run sim:1h -- --minutes 10     durasi lain
import path from 'node:path';
import { TIER_IDS } from '@xuphir/shared';
import { loadConfig, ROOT_DIR } from '../src/config/loader.js';
import { Store } from '../src/db/store.js';
import { Game } from '../src/game.js';
import { RealClock, VirtualClock } from '../src/core/clock.js';
import { Simulator } from '../src/sim/simulator.js';
import { probeAudio } from '../src/dialog/audio.js';
import { createServer, explainListenError } from '../src/net/server.js';

const args = process.argv.slice(2);
const realtime = args.includes('--realtime');
const minutesArg = args.indexOf('--minutes');
const minutes = minutesArg >= 0 ? Number(args[minutesArg + 1]) : 60;
const MIN = 60_000;

async function main() {
  const gc = loadConfig();
  for (const w of gc.warnings) console.warn(`[config] ${w}`);
  const clock = realtime ? new RealClock() : new VirtualClock();
  const store = new Store(realtime ? path.join(ROOT_DIR, 'data/sim.db') : ':memory:');
  const game = new Game({ gc, store, clock, seed: `sim-1h-${Date.now()}` });
  const sim = new Simulator(game, `sim-${Date.now()}`);
  const errors: unknown[] = [];
  game.on('error', (e) => {
    errors.push(e);
    console.error('[ERROR]', e);
  });

  // Setiap kalimat yang dikirim ke display: harus ada di lines.json dengan audio yang terbaca;
  // kalimat pedas hanya boleh saat Coach Ngamuk aktif dan allowSpicy menyala.
  const byId = new Map(gc.lines.map((l) => [l.id, l]));
  const audioOk = new Map<string, boolean>();
  const played = new Map<string, number>();
  const badAudio = new Set<string>();
  let spicyLeak = 0;
  game.on('display', (m: unknown) => {
    // lineId, introLineId, reactLineId, ... di mana pun dalam pesan.
    const ids = new Set([...JSON.stringify(m).matchAll(/"(?:lineId|[a-z]+LineId)":"([^"]+)"/g)].map((x) => x[1]));
    for (const id of ids) {
      played.set(id, (played.get(id) ?? 0) + 1);
      const line = byId.get(id);
      if (!line) {
        badAudio.add(`${id} (tidak ada di lines.json)`);
        continue;
      }
      if (!audioOk.has(id)) audioOk.set(id, probeAudio(path.resolve(ROOT_DIR, gc.config.server.audioBase, line.audio)).ok);
      if (!audioOk.get(id)) badAudio.add(`${id} (${line.audio})`);
      const spicyNow = game.snapshot().config.allowSpicy && game.snapshot().activeEvents.some((e) => e.name === 'ngamuk');
      if (line.mode === 'pedas' && !spicyNow) spicyLeak++;
    }
  });

  let srv: Awaited<ReturnType<typeof createServer>> | null = null;
  if (realtime) {
    srv = await createServer(game, sim, {
      host: gc.config.server.host,
      port: Number(process.env.PORT ?? gc.config.server.port),
      panelDir: path.join(ROOT_DIR, 'packages/panel/dist'),
      assetsDir: path.resolve(ROOT_DIR, gc.config.server.audioBase),
    });
    console.log(`Server simulasi di http://localhost:${srv.port} (Unity: ws://localhost:${srv.port}/ws/display)`);
  }

  const t0 = clock.now();
  game.startSession();
  sim.setAuto(40);

  // Jadwal: badai 50/dtk di menit ke-10 selama 1 menit, Musim Baru di menit ke-30.
  const at = (ms: number, fn: () => void) => clock.setTimeout(fn, ms);
  if (minutes > 11) {
    at(10 * MIN, () => (console.log('-- mode badai 50 komentar/detik'), sim.setStorm(50)));
    at(11 * MIN, () => sim.setStorm(0));
  }
  if (minutes > 30) at(30 * MIN, () => game.startEvent('musimbaru'));
  // Supaya display (Unity) juga mendapat split screen, lampu merah, dan skip di awal sesi.
  if (minutes > 2) at(2 * MIN, () => (console.log('-- Double Scout'), game.startEvent('double')));
  if (minutes > 5) at(5 * MIN, () => (console.log('-- Coach Ngamuk'), game.startEvent('ngamuk')));
  if (minutes > 7) at(7 * MIN + 5_000, () => (console.log('-- operator skip'), game.skip()));

  const report = () => {
    const s = game.snapshot();
    const mins = ((clock.now() - t0) / MIN).toFixed(1);
    console.log(
      `[${mins} mnt] giliran ${s.monitor.turnNumber} | antrian ${s.queue.length} | komentar/mnt ${s.monitor.commentsPerMinute} | energi ${s.energy.percent}% | event ${s.activeEvents.map((e) => e.name).join(',') || '-'} | error ${errors.length}`,
    );
  };

  const finish = async () => {
    sim.stopAll();
    const sessionId = game.session!.id;
    const totals = { ...game.session!.totals };
    game.endSession();
    const tiers: Record<string, number> = {};
    let cards = 0;
    for (const h of game.history) for (const p of h.players) (tiers[p.tier] = (tiers[p.tier] ?? 0) + 1), cards++;
    console.log('\n=== Ringkasan simulasi ===');
    console.log(`Durasi: ${minutes} menit (${realtime ? 'nyata' : 'virtual'})`);
    console.log(`Giliran: ${game.history.length}, kartu: ${cards}, timeout: ${game.history.filter((h) => h.timedOut).length}`);
    const lens = game.history.filter((h) => !h.skipped).map((h) => (h.endedAt - h.startedAt) / 1000);
    if (lens.length) {
      const avg = lens.reduce((a, b) => a + b, 0) / lens.length;
      const target = game.gc.config.turn.durationMs / 1000;
      const out = lens.filter((x) => x < target - 1 || x > target + 1).length;
      console.log(
        `Panjang giliran: min ${Math.min(...lens).toFixed(2)} dtk, rata-rata ${avg.toFixed(2)}, maks ${Math.max(...lens).toFixed(2)}, di luar ${target}±1: ${out}` +
          (realtime ? `, display tersambung saat selesai: ${game.displayClients}` : ''),
      );
    }
    console.log(`Komentar: ${totals.totalComments}, like: ${totals.totalLikes}, koin: ${totals.totalCoins}`);
    console.log('Tier:', Object.fromEntries(TIER_IDS.map((t) => [t, tiers[t] ?? 0])));
    console.log(`Event log: ${store.countLog(sessionId)} baris`);
    const plays = [...played.values()].reduce((a, b) => a + b, 0);
    console.log(`Kalimat dikirim ke display: ${plays} (unik ${played.size}), audio hilang/rusak: ${badAudio.size}, pedas di luar Ngamuk: ${spicyLeak}`);
    for (const b of badAudio) console.log(`  - ${b}`);
    console.log(`Error: ${game.errors}`);
    if (srv) await srv.close();
    store.close();
    const ok = errors.length === 0 && game.errors === 0 && badAudio.size === 0 && spicyLeak === 0;
    console.log(ok ? 'HASIL: LULUS — sesi berjalan tanpa error' : 'HASIL: GAGAL');
    process.exit(ok ? 0 : 1);
  };

  if (realtime) {
    const iv = setInterval(report, MIN);
    setTimeout(() => (clearInterval(iv), void finish()), minutes * MIN);
  } else {
    const v = clock as VirtualClock;
    for (let m = 1; m <= minutes; m++) {
      v.advance(MIN);
      if (m % 5 === 0) report();
    }
    await finish();
  }
}

main().catch((e) => {
  const hint = explainListenError(e, Number(process.env.PORT ?? 7420));
  if (hint) console.error(`\n[GAGAL START] ${hint}\n`);
  else console.error(e);
  process.exit(1);
});
