// Pemilihan dialog dari config/lines.json: bobot acak, cooldownTurns, mode aman/pedas.
import { describe, expect, it } from 'vitest';
import { loadConfig } from '../src/config/loader.js';
import type { Line } from '../src/config/schema.js';
import { LineSelector } from '../src/dialog/lineSelector.js';
import { rngFrom } from '../src/core/hash.js';
import { makeGame } from './helpers.js';

const gc = loadConfig({ checkAudio: false });
const L = (id: string, category: string, mode: 'aman' | 'pedas' = 'aman', cooldownTurns = 3, weight = 1): Line => ({
  id,
  category,
  text: id,
  audio: `audio/${id}.wav`,
  weight,
  cooldownTurns,
  mode,
});

describe('LineSelector', () => {
  it('memakai lines.json asli: setiap kategori yang dipakai server punya kalimat aman', () => {
    const s = new LineSelector(gc.lines, rngFrom('x'));
    const cats = [
      ...['jungle', 'roam', 'gold', 'exp', 'mid', 'scout'].map((r) => `intro.${r}`),
      ...['darksystem', 'rookie', 'prospect', 'rising', 'pro', 'mpl', 'legend'].map((t) => `react.${t}`),
      ...gc.teams.flatMap((t) => [`team.${t.id}`, `team.${t.id}.reject`]),
      'rival', 'gift.small', 'gift.big', 'idle', 'limit',
    ];
    for (const c of cats) {
      const l = s.select(c, { spicy: false });
      expect(l, c).not.toBeNull();
      expect(l!.mode).toBe('aman');
    }
  });

  it('kalimat tidak terulang sebelum cooldownTurns giliran lewat', () => {
    const lines = Array.from({ length: 10 }, (_, i) => L(`c.${i}`, 'c', 'aman', 5));
    const s = new LineSelector(lines, rngFrom('cd'));
    const last = new Map<string, number>();
    for (let turn = 0; turn < 500; turn++) {
      s.advanceTurn();
      const l = s.select('c', { spicy: false })!;
      if (last.has(l.id)) expect(s.turn - last.get(l.id)!).toBeGreaterThanOrEqual(5);
      last.set(l.id, s.turn);
    }
  });

  it('dengan lines.json asli: intro.<role> tidak terulang dalam 30 giliran', () => {
    const s = new LineSelector(gc.lines, rngFrom('real'));
    const seen = new Map<string, number>();
    for (let i = 0; i < 300; i++) {
      s.advanceTurn();
      const l = s.select('intro.roam', { spicy: false })!;
      // intro.roam berisi 15 kalimat aman dengan cooldown 30 -> setelah 15 giliran semua cooldown,
      // lalu dipilih yang paling lama tidak diputar. Jarak ulang minimal = 15.
      if (seen.has(l.id)) expect(s.turn - seen.get(l.id)!).toBeGreaterThanOrEqual(15);
      seen.set(l.id, s.turn);
    }
  });

  it('semua kalimat cooldown: pilih yang paling lama tidak diputar (tidak pernah kosong)', () => {
    const s = new LineSelector([L('a', 'c', 'aman', 100), L('b', 'c', 'aman', 100)], rngFrom('lru'));
    const picks: string[] = [];
    for (let i = 0; i < 6; i++) {
      s.advanceTurn();
      picks.push(s.select('c', { spicy: false })!.id);
    }
    expect(new Set(picks.slice(0, 2)).size).toBe(2);
    expect(picks.slice(2)).toEqual([picks[0], picks[1], picks[0], picks[1]]);
  });

  it('pemilihan berbobot', () => {
    // Pilihan pertama (belum ada riwayat) mengikuti bobot 9 : 1.
    let x = 0;
    for (let i = 0; i < 5000; i++) {
      const s = new LineSelector([L('x', 'c', 'aman', 0, 9), L('y', 'c', 'aman', 0, 1)], rngFrom(`w${i}`));
      if (s.select('c', { spicy: false })!.id === 'x') x++;
    }
    expect(x / 5000).toBeGreaterThan(0.85);
    expect(x / 5000).toBeLessThan(0.95);
  });

  it('kalimat yang sama tidak dipilih dua kali berturut-turut, berapa pun bobotnya', () => {
    const s = new LineSelector([L('x', 'c', 'aman', 0, 9), L('y', 'c', 'aman', 0, 1)], rngFrom('w'));
    let prev = '';
    for (let i = 0; i < 1000; i++) {
      const id = s.select('c', { spicy: false })!.id;
      expect(id).not.toBe(prev);
      prev = id;
    }
    // Kategori dengan satu kalimat tetap bisa bicara.
    const one = new LineSelector([L('solo', 'c', 'aman', 0)], rngFrom('w'));
    expect([one.select('c', { spicy: false })?.id, one.select('c', { spicy: false })?.id]).toEqual(['solo', 'solo']);
  });

  it('kalimat pedas tidak pernah dipilih saat spicy = false', () => {
    const s = new LineSelector([L('a', 'c'), L('p', 'c', 'pedas')], rngFrom('p'));
    for (let i = 0; i < 1000; i++) {
      s.advanceTurn();
      expect(s.select('c', { spicy: false })!.mode).toBe('aman');
    }
    const onlySpicy = new LineSelector([L('p', 'c', 'pedas')], rngFrom('p'));
    expect(onlySpicy.select('c', { spicy: false })).toBeNull();
    expect(onlySpicy.select('c', { spicy: true })!.id).toBe('p');
  });
});

describe('mode pedas di game', () => {
  const spicyIds = new Set(gc.lines.filter((l) => l.mode === 'pedas').map((l) => l.id));
  const run = (allowSpicy: boolean, ngamuk: boolean) => {
    const t = makeGame({ overrides: { dialog: { allowSpicy } } });
    t.game.startSession();
    if (ngamuk) t.game.startEvent('ngamuk');
    const used = new Set<string>();
    for (let i = 0; i < 4000; i++) {
      const l = t.game.selector.select('intro.jungle', { spicy: (t.game as unknown as { spicy: boolean }).spicy });
      if (l) used.add(l.id);
      t.game.selector.advanceTurn();
    }
    return [...used].filter((id) => spicyIds.has(id)).length;
  };

  it('pedas hanya saat Coach Ngamuk aktif', () => {
    expect(run(true, false)).toBe(0);
    expect(run(true, true)).toBeGreaterThan(0);
  });

  it('toggle allowSpicy mati: pedas tidak pernah muncul, termasuk saat Coach Ngamuk', () => {
    expect(run(false, true)).toBe(0);
    expect(run(false, false)).toBe(0);
  });
});
