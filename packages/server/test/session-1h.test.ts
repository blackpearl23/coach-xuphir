// Syarat selesai Fase 1: satu sesi simulasi 1 jam berjalan tanpa error.
// Jam virtual: lalu lintas live realistis + mode badai 50 komentar/detik + gift + like (memicu event),
// dengan Unity tiruan yang membalas turn.done di 19,5–20,5 dtk dan sesekali tidak membalas.
import { describe, expect, it } from 'vitest';
import { ROLES } from '@xuphir/shared';
import { computeOvr } from '../src/card/generator.js';
import { makeGame } from './helpers.js';

describe('simulasi sesi 1 jam', () => {
  it('berjalan tanpa error dan semua invarian terjaga', () => {
    const t = makeGame({ seed: 'sim-1h' });
    const { game, clock, sim } = t;
    const errors: unknown[] = [];
    game.removeAllListeners('error');
    game.on('error', (e) => errors.push(e));

    // Unity tiruan.
    game.displayClients = 1;
    let k = 0;
    game.on('display', (m) => {
      if (m.type !== 'turn.start') return;
      k++;
      if (k % 25 === 0) return; // sesekali tidak membalas -> timeout 30 dtk
      clock.setTimeout(() => game.turnDone(m.turnId), 19_500 + ((k * 211) % 1001));
    });

    game.updateSettings({ energyThreshold: 800 });
    game.startSession();
    sim.setAuto(40); // 40 komentar/menit
    const MIN = 60_000;
    clock.advance(10 * MIN);
    sim.setStorm(50); // badai 1 menit
    clock.advance(MIN);
    sim.setStorm(0);
    game.startEvent('musimbaru');
    clock.advance(10 * MIN);
    game.pause();
    clock.advance(MIN);
    game.resume();
    clock.advance(MIN);
    game.skip();
    clock.advance(37 * MIN);
    sim.stopAll();
    const sessionId = game.session!.id;
    game.endSession();

    expect(errors).toEqual([]);
    expect(game.errors).toBe(0);

    const h = game.history;
    // 1 jam / 20 dtk = 180 giliran maksimum; dikurangi pause 1 menit dan timeout sesekali.
    expect(h.length).toBeGreaterThan(150);
    expect(h.length).toBeLessThanOrEqual(185);

    for (const r of h) {
      if (r.skipped) continue;
      const d = r.endedAt - r.startedAt;
      if (r.timedOut) expect(d).toBe(30_000);
      else {
        expect(d).toBeGreaterThanOrEqual(19_000);
        expect(d).toBeLessThanOrEqual(21_000);
      }
    }

    // Maksimal 1 kartu per role per penonton per sesi -> maksimal 5 kartu per orang.
    const perUser = new Map<string, string[]>();
    for (const r of h) {
      if (r.skipped) continue;
      for (const p of r.players) perUser.set(p.userId, [...(perUser.get(p.userId) ?? []), p.role]);
    }
    for (const [, roles] of perUser) {
      expect(roles.length).toBeLessThanOrEqual(5);
      expect(new Set(roles).size).toBe(roles.length);
    }

    // OVR sesuai rumus untuk setiap kartu.
    for (const r of h) for (const p of r.players) expect(computeOvr(p.stats, game.gc.config.card.weights[p.role])).toBe(p.ovr);

    // Event dari bar energi ikut terpicu, termasuk Double Scout (giliran 2 penonton).
    expect(t.of('event.start').length).toBeGreaterThan(2);
    expect(t.store.countLog(sessionId, 'scout')).toBeGreaterThan(150);
    expect(ROLES.length).toBe(5);
  });
});
