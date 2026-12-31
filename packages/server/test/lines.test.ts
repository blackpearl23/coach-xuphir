// Kriteria: lines.json baru (676 kalimat) terbaca semua, punya audio, dan dipakai di momen yang benar.
// Pedas hanya saat Coach Ngamuk + allowSpicy, cooldown dihormati, tidak ada kalimat sama dua kali berturut-turut,
// react.pro.02 khusus Mode Orang Dalam, Reload kalimat tanpa restart, salam akhir musim saat Akhiri sesi.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { EVENT_IDS, type ServerToDisplay } from '@xuphir/shared';
import { DEFAULT_CONFIG_DIR, loadConfig, ROOT_DIR } from '../src/config/loader.js';
import type { Line } from '../src/config/schema.js';
import { probeAudio } from '../src/dialog/audio.js';
import { checkLines } from '../src/dialog/check.js';
import { CATEGORY, ORANG_DALAM_CATEGORIES, usedCategories } from '../src/dialog/categories.js';
import { LineSelector } from '../src/dialog/lineSelector.js';
import { rngFrom } from '../src/core/hash.js';
import { VirtualClock } from '../src/core/clock.js';
import { Store } from '../src/db/store.js';
import { Game } from '../src/game.js';
import { createServer } from '../src/net/server.js';
import { chat, gift, makeGame, viewer } from './helpers.js';

const gc = loadConfig({ checkAudio: false });
const teamIds = gc.teams.map((t) => t.id);
const special = gc.config.dialog.orangDalamOnly;
const tmpDirs: string[] = [];
const tmp = () => {
  const d = fs.mkdtempSync(path.join(os.tmpdir(), 'xuphir-lines-'));
  tmpDirs.push(d);
  return d;
};
afterEach(() => {
  while (tmpDirs.length) fs.rmSync(tmpDirs.pop()!, { recursive: true, force: true });
});

/** WAV PCM 16-bit mono berdurasi `seconds`. */
function wav(seconds: number, rate = 22050): Buffer {
  const data = Math.round(seconds * rate) * 2;
  const b = Buffer.alloc(44 + data);
  b.write('RIFF', 0);
  b.writeUInt32LE(36 + data, 4);
  b.write('WAVE', 8);
  b.write('fmt ', 12);
  b.writeUInt32LE(16, 16);
  b.writeUInt16LE(1, 20);
  b.writeUInt16LE(1, 22);
  b.writeUInt32LE(rate, 24);
  b.writeUInt32LE(rate * 2, 28);
  b.writeUInt16LE(2, 32);
  b.writeUInt16LE(16, 34);
  b.write('data', 36);
  b.writeUInt32LE(data, 40);
  return b;
}

const line = (id: string, category: string, extra: Partial<Line> = {}) => ({
  id,
  category,
  text: id,
  audio: `audio/${id}.wav`,
  weight: 1,
  cooldownTurns: 2,
  mode: 'aman',
  ...extra,
});

describe('lines.json di repo', () => {
  it('676 kalimat valid, id unik, audio semua ada dan terbaca', () => {
    const raw = JSON.parse(fs.readFileSync(path.join(DEFAULT_CONFIG_DIR, 'lines.json'), 'utf8'));
    const c = checkLines(raw, { teamIds, audioDir: path.join(ROOT_DIR, 'assets'), orangDalamOnly: special });
    expect(raw.length).toBe(676);
    expect(c.invalid).toEqual([]);
    expect(c.lines.length).toBe(676);
    expect(c.audio).toMatchObject({ checked: true, ok: 676, missing: [], broken: [] });
    expect(c.audio.totalSeconds).toBeGreaterThan(60);
    expect(c.unused).toEqual([]);
    expect(c.empty).toEqual([]);
    expect(c.special).toEqual([]);
  });

  it('kategori baru terdaftar; react.pro.02 dipindah ke Mode Orang Dalam lewat config, teksnya tetap', () => {
    const cats = new Set(gc.lines.map((l) => l.category));
    for (const c of [CATEGORY.seasonEnd, ...ORANG_DALAM_CATEGORIES]) {
      expect(cats.has(c), c).toBe(true);
      expect(usedCategories(teamIds).has(c), c).toBe(true);
    }
    expect(special['react.pro.02']).toBe('mode.orang.dalam.high');
    const pro02 = gc.lines.find((l) => l.id === 'react.pro.02')!;
    expect(pro02.category).toBe('react.pro');
  });
});

describe('pemilihan 10.000 kali per kategori (lines.json asli)', () => {
  const categories = [...new Set([...gc.lines.map((l) => l.category), ...Object.values(special)])].sort();

  it.each(categories)('%s', (category) => {
    for (const spicy of [false, true]) {
      const s = new LineSelector(gc.lines, rngFrom(`10k-${category}-${spicy}`), { orangDalamOnly: special });
      const pool = s.pool(category);
      const allowed = pool.filter((l) => l.mode === 'aman' || spicy);
      const seen = new Set<string>();
      const lastTurn = new Map<string, number>();
      let prev: string | undefined;
      for (let i = 0; i < 10_000; i++) {
        s.advanceTurn();
        const ready = allowed.filter((l) => l.id !== prev && (lastTurn.get(l.id) === undefined || s.turn - lastTurn.get(l.id)! >= l.cooldownTurns));
        const l = s.select(category, { spicy });
        if (!allowed.length) {
          expect(l).toBeNull();
          break;
        }
        expect(l).not.toBeNull();
        if (!spicy) expect(l!.mode, l!.id).toBe('aman');
        if (category === 'react.pro') expect(l!.id).not.toBe('react.pro.02');
        if (allowed.length > 1) expect(l!.id).not.toBe(prev);
        // Cooldown: selama masih ada kalimat yang siap, yang dipilih harus sudah lewat cooldown-nya.
        if (ready.length) expect(ready.map((x) => x.id)).toContain(l!.id);
        lastTurn.set(l!.id, s.turn);
        seen.add(l!.id);
        prev = l!.id;
      }
      // Setiap kalimat (lama dan baru) yang boleh dipakai benar-benar terpilih.
      expect([...seen].sort()).toEqual(allowed.map((l) => l.id).sort());
    }
  });

  it('react.pro.02 hanya keluar lewat mode.orang.dalam.high', () => {
    const s = new LineSelector(gc.lines, rngFrom('pro02'), { orangDalamOnly: special });
    expect(s.pool('react.pro').map((l) => l.id)).not.toContain('react.pro.02');
    expect(s.pool('mode.orang.dalam.high').map((l) => l.id)).toContain('react.pro.02');
    expect(s.categoryOf(gc.lines.find((l) => l.id === 'react.pro.02')!)).toBe('mode.orang.dalam.high');
    // Tanpa config khusus, kalimat itu kembali ke kategori aslinya.
    expect(new LineSelector(gc.lines, rngFrom('x')).pool('react.pro').map((l) => l.id)).toContain('react.pro.02');
  });
});

describe('aturan pedas di game', () => {
  const pedasIds = new Set(gc.lines.filter((l) => l.mode === 'pedas').map((l) => l.id));
  const picks = (game: Game, n = 3000) => {
    const out: string[] = [];
    const g = game as unknown as { lineId(c: string[]): string | null };
    for (let i = 0; i < n; i++) out.push(g.lineId(['intro.jungle'])!);
    return out;
  };

  it('pedas hanya saat Coach Ngamuk aktif DAN allowSpicy menyala', () => {
    const t = makeGame({ seed: 'pedas' });
    t.game.startSession();
    t.game.updateSettings({ allowSpicy: true });
    expect(picks(t.game).some((id) => pedasIds.has(id))).toBe(false);
    t.game.startEvent('ngamuk', 'operator');
    t.game.updateSettings({ allowSpicy: false });
    expect(picks(t.game).some((id) => pedasIds.has(id))).toBe(false);
    t.game.updateSettings({ allowSpicy: true });
    expect(picks(t.game).some((id) => pedasIds.has(id))).toBe(true);
    t.game.endEvent('ngamuk');
    expect(picks(t.game).some((id) => pedasIds.has(id))).toBe(false);
  });
});

describe('momen pemakaian', () => {
  it('Akhiri sesi memutar salam event.musimbaru.end sebelum session.end', () => {
    const t = makeGame({ seed: 'season' });
    t.game.startSession();
    chat(t.game, viewer('a'), 'mid');
    t.clock.advance(60_000);
    t.game.endSession();
    const msgs = t.sent.map((s) => s.msg);
    const say = msgs.findIndex((m) => m.type === 'coach.say' && m.reason === 'season');
    const end = msgs.findIndex((m) => m.type === 'session.end');
    expect(say).toBeGreaterThanOrEqual(0);
    expect(say).toBeLessThan(end);
    const id = (msgs[say] as Extract<ServerToDisplay, { type: 'coach.say' }>).lineId;
    expect(gc.lines.find((l) => l.id === id)?.category).toBe('event.musimbaru.end');
  });

  it('setiap kategori yang diminta game selama simulasi terdaftar dan punya kalimat', () => {
    const t = makeGame({ seed: 'used', turn: 'config', overrides: { gift: { giftBoostEnabled: true }, dialog: { limitTauntChance: 1 } } });
    const selector = (t.game as unknown as { selector: LineSelector }).selector;
    const asked = new Set<string>();
    const orig = selector.select.bind(selector);
    selector.select = (c, o) => (asked.add(c), orig(c, o));
    t.game.startSession();
    // Penonton yang memakai kelima role lalu minta lagi -> sindiran limit.
    for (const role of ['jungle', 'roam', 'gold', 'exp', 'mid', 'scout']) {
      chat(t.game, viewer('rakus'), role);
      t.clock.advance(70_000);
    }
    // Laju rendah supaya antrean sempat kosong (idle) di akhir.
    t.sim.setAuto(2);
    for (const e of EVENT_IDS) {
      t.game.startEvent(e, 'operator');
      t.clock.advance(90_000);
      t.game.endEvent(e);
    }
    gift(t.game, viewer('kecil'), 5);
    gift(t.game, viewer('besar'), 199);
    t.clock.advance(5 * 60_000);
    t.sim.stopAll();
    t.clock.advance(120_000);
    t.game.endSession();
    const used = usedCategories(teamIds);
    for (const c of asked) expect(used.has(c), `kategori "${c}" tidak terdaftar di categories.ts`).toBe(true);
    for (const c of ['idle', 'gift.small', 'gift.big', 'limit', CATEGORY.seasonEnd, 'intro.mid', 'react.rookie']) expect(asked).toContain(c);
    const said = t.sent.map((s) => s.msg).filter((m) => m.type === 'coach.say' || m.type === 'event.start' || m.type === 'event.end');
    for (const m of said) {
      const id = (m as { lineId?: string | null }).lineId;
      if (id) expect(gc.lines.some((l) => l.id === id), id).toBe(true);
    }
  });
});

describe('checkLines dan probeAudio', () => {
  it('membuang entri rusak tanpa melempar, melaporkan audio hilang/rusak dan kategori tak terpakai', () => {
    const dir = tmp();
    fs.mkdirSync(path.join(dir, 'audio'));
    fs.writeFileSync(path.join(dir, 'audio/ok.wav'), wav(1.5));
    fs.writeFileSync(path.join(dir, 'audio/kosong.wav'), Buffer.alloc(0));
    fs.writeFileSync(path.join(dir, 'audio/sampah.wav'), Buffer.from('bukan audio sama sekali'));
    const raw = [
      line('ok', 'idle'),
      line('ok', 'idle'),
      line('kosong', 'idle'),
      line('sampah', 'idle'),
      line('hilang', 'idle'),
      { ...line('mode', 'idle'), mode: 'galak' },
      { id: 'tanpa-teks', category: 'idle', audio: 'audio/x.wav' },
      line('asing', 'kategori.asing', { audio: 'audio/ok.wav' }),
    ];
    const c = checkLines(raw, { teamIds, audioDir: dir });
    expect(c.lines.map((l) => l.id)).toEqual(['ok', 'kosong', 'sampah', 'hilang', 'asing']);
    expect(c.invalid).toHaveLength(3);
    expect(c.invalid.join('\n')).toMatch(/id ganda/);
    expect(c.invalid.join('\n')).toMatch(/"mode"/);
    expect(c.invalid.join('\n')).toMatch(/"tanpa-teks"/);
    expect(c.audio.ok).toBe(2);
    expect(c.audio.missing.map((m) => m.id)).toEqual(['hilang']);
    expect(c.audio.broken.map((m) => m.id).sort()).toEqual(['kosong', 'sampah']);
    expect(c.unused).toEqual(['kategori.asing']);
    expect(c.empty).toContain('intro.mid');
    expect(checkLines({ bukan: 'array' }, { teamIds, audioDir: null }).invalid).toEqual(['lines.json harus berupa array']);
  });

  it('probeAudio membaca durasi WAV asli dan menolak file kosong/rusak/hilang', () => {
    const dir = tmp();
    fs.writeFileSync(path.join(dir, 'a.wav'), wav(2));
    fs.writeFileSync(path.join(dir, 'kosong.wav'), Buffer.alloc(0));
    fs.writeFileSync(path.join(dir, 'rusak.ogg'), Buffer.from('OggS?????'));
    const a = probeAudio(path.join(dir, 'a.wav'));
    expect(a.ok && a.seconds).toBeCloseTo(2, 2);
    expect(probeAudio(path.join(dir, 'kosong.wav'))).toMatchObject({ ok: false, reason: 'file kosong' });
    expect(probeAudio(path.join(dir, 'rusak.ogg')).ok).toBe(false);
    expect(probeAudio(path.join(dir, 'tidakada.wav'))).toMatchObject({ ok: false, reason: 'tidak ditemukan' });
    const real = probeAudio(path.join(ROOT_DIR, 'assets', gc.lines[0].audio));
    expect(real.ok && real.seconds).toBeGreaterThan(0);
  });
});

describe('Reload kalimat', () => {
  function liveGame() {
    const root = tmp();
    const configDir = path.join(root, 'config');
    fs.cpSync(DEFAULT_CONFIG_DIR, configDir, { recursive: true });
    const g = loadConfig({ configDir, checkAudio: false });
    const clock = new VirtualClock();
    const store = new Store(':memory:');
    const game = new Game({ gc: g, store, clock, seed: 'reload', newSessionId: () => 'sesi-reload' });
    const sent: ServerToDisplay[] = [];
    game.on('display', (m: ServerToDisplay) => sent.push(m));
    game.on('error', (e) => {
      throw e;
    });
    const file = path.join(configDir, 'lines.json');
    return { game, clock, store, sent, file, original: fs.readFileSync(file, 'utf8') };
  }

  it('membaca lines.json baru tanpa restart dan tanpa memutus sesi', () => {
    const t = liveGame();
    t.game.startSession();
    chat(t.game, viewer('a'), 'mid');
    t.clock.advance(10_000);
    const lines = JSON.parse(t.original);
    lines.push(line('idle.baru.01', 'idle', { audio: lines[0].audio }));
    fs.writeFileSync(t.file, JSON.stringify(lines));
    const r = t.game.reloadLines();
    expect(r).toMatchObject({ lines: 677, added: 1, removed: 0 });
    const upd = t.sent.filter((m) => m.type === 'lines.update');
    expect(upd).toHaveLength(1);
    expect((upd[0] as Extract<ServerToDisplay, { type: 'lines.update' }>).lines.map((l) => l.id)).toContain('idle.baru.01');
    const sel = (t.game as unknown as { selector: LineSelector }).selector;
    expect(sel.pool('idle').map((l) => l.id)).toContain('idle.baru.01');
    expect(sel.pool('react.pro').map((l) => l.id)).not.toContain('react.pro.02');
    // Sesi tetap berjalan: giliran yang sedang jalan selesai, giliran berikutnya bisa mulai.
    expect(t.game.snapshot().session?.id).toBe('sesi-reload');
    chat(t.game, viewer('b'), 'gold');
    t.clock.advance(120_000);
    expect(t.sent.filter((m) => m.type === 'turn.result').length).toBeGreaterThanOrEqual(2);
    t.store.close();
  });

  it('file rusak ditolak, kalimat lama tetap dipakai', () => {
    const t = liveGame();
    t.game.startSession();
    for (const bad of ['{ ini bukan json', '{"bukan":"array"}', '[]']) {
      fs.writeFileSync(t.file, bad);
      expect(() => t.game.reloadLines()).toThrow(/lines\.json/);
      expect((t.game as unknown as { selector: LineSelector }).selector.pool('idle').length).toBeGreaterThan(0);
    }
    expect(t.sent.some((m) => m.type === 'lines.update')).toBe(false);
    expect(t.game.snapshot().session?.id).toBe('sesi-reload');
    t.store.close();
  });

  it('POST /api/lines/reload', async () => {
    const t = makeGame();
    const srv = await createServer(t.game, t.sim, { host: '127.0.0.1', port: 0, snapshotThrottleMs: 10 });
    try {
      const res = await fetch(`http://127.0.0.1:${srv.port}/api/lines/reload`, { method: 'POST' });
      expect(res.status).toBe(200);
      expect(await res.json()).toMatchObject({ lines: 676, added: 0, removed: 0 });
      const boot = await (await fetch(`http://127.0.0.1:${srv.port}/api/display/bootstrap`)).json();
      expect(boot.lines).toHaveLength(676);
    } finally {
      await srv.close();
      t.store.close();
    }
  });
});
