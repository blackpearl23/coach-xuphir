// Kriteria: satu giliran selesai dalam 20 ± 1 detik dan animasi tidak pernah terpotong
// (sisi server: timeline 0/9/15/20 dtk, menunggu turn.done dari Unity dengan timeout 30 dtk).
import { describe, expect, it } from 'vitest';
import { chat, makeGame, viewer } from './helpers.js';

describe('timeline giliran', () => {
  it('tanpa klien display: turn.start 0 dtk, card.reveal 9 dtk, turn.result 15 dtk, giliran berikutnya 20 dtk', () => {
    const t = makeGame();
    t.game.startSession();
    chat(t.game, viewer('a'), 'jungle');
    chat(t.game, viewer('b'), 'gold');
    t.clock.advance(60_000);
    const starts = t.of('turn.start');
    expect(starts.map((m) => m.t)).toEqual([0, 20_000]);
    expect(t.of('card.reveal').map((m) => m.t)).toEqual([9_000, 29_000]);
    expect(t.of('turn.result').map((m) => m.t)).toEqual([15_000, 35_000]);
    for (const h of t.game.history) expect(h.endedAt - h.startedAt).toBe(20_000);
  });

  it('urutan pesan dan isinya sesuai protokol', () => {
    const t = makeGame();
    t.game.startSession();
    chat(t.game, viewer('a', 'Andi'), 'jungle epos');
    t.clock.advance(20_000);
    const seq = t.sent.map((s) => s.msg.type).filter((x) => ['turn.start', 'card.reveal', 'turn.result'].includes(x));
    expect(seq).toEqual(['turn.start', 'card.reveal', 'turn.result']);
    const start = t.of('turn.start')[0];
    expect(start.players[0]).toMatchObject({ userId: 'uid-a', name: 'Andi', role: 'jungle', requestedRole: 'jungle', lane: 0 });
    expect(start.players[0].introLineId).toMatch(/^intro\.jungle\./);
    const card = t.of('card.reveal')[0].cards[0];
    expect(Object.keys(card.stats)).toHaveLength(6);
    expect(card.signature.label).toMatch(/^[A-Za-z ]+ \d+$/);
    const res = t.of('turn.result')[0].results[0];
    expect(res.targetTeam).toBe('epos');
    expect(res.reactLineId).toMatch(new RegExp(`^react\\.${card.tier}\\.`));
  });

  it('dengan Unity tersambung: server menunggu turn.done sebelum lanjut (animasi tidak dipotong)', () => {
    const t = makeGame();
    t.game.displayClients = 1;
    t.game.startSession();
    chat(t.game, viewer('a'), 'mid');
    chat(t.game, viewer('b'), 'mid');
    t.clock.advance(20_000);
    expect(t.game.current?.id).toBe(1); // belum ada turn.done: tetap menunggu
    t.clock.advance(500);
    t.game.turnDone(1);
    expect(t.game.current?.id).toBe(2);
    expect(t.of('turn.start').map((m) => m.t)).toEqual([0, 20_500]);
  });

  it('turn.done tidak datang: lanjut setelah timeout 30 dtk dari turn.start', () => {
    const t = makeGame();
    t.game.displayClients = 1;
    t.game.startSession();
    chat(t.game, viewer('a'), 'mid');
    chat(t.game, viewer('b'), 'mid');
    t.clock.advance(29_999);
    expect(t.game.current?.id).toBe(1);
    t.clock.advance(1);
    expect(t.game.current?.id).toBe(2);
    expect(t.game.history[0]).toMatchObject({ timedOut: true });
  });

  it('turn.done terlalu awal tidak memotong reveal dan hasil', () => {
    const t = makeGame();
    t.game.displayClients = 1;
    t.game.startSession();
    chat(t.game, viewer('a'), 'mid');
    t.clock.advance(5_000);
    t.game.turnDone(1);
    t.game.turnDone(999); // id salah diabaikan
    expect(t.game.current?.id).toBe(1);
    t.clock.advance(10_000);
    expect(t.of('card.reveal')).toHaveLength(1);
    expect(t.of('turn.result')).toHaveLength(1);
    expect(t.game.current).toBeNull();
  });

  it('Unity yang membalas di 19,5–20,5 dtk: setiap giliran 20 ± 1 dtk', () => {
    const t = makeGame();
    t.game.displayClients = 1;
    let k = 0;
    t.game.on('display', (m) => {
      if (m.type === 'turn.start') {
        const delay = 19_500 + ((k++ * 137) % 1001);
        t.clock.setTimeout(() => t.game.turnDone(m.turnId), delay);
      }
    });
    t.game.startSession();
    for (let i = 0; i < 30; i++) chat(t.game, viewer(`u${i}`), 'scout');
    t.clock.advance(30 * 21_000);
    expect(t.game.history).toHaveLength(30);
    for (const h of t.game.history) {
      const d = h.endedAt - h.startedAt;
      expect(d).toBeGreaterThanOrEqual(19_000);
      expect(d).toBeLessThanOrEqual(21_000);
    }
  });

  it('antrian kosong: idle filler setiap 20–30 dtk', () => {
    const t = makeGame();
    t.game.startSession();
    t.clock.advance(5 * 60_000);
    const idles = t.of('coach.say').filter((m) => m.reason === 'idle');
    expect(idles.length).toBeGreaterThanOrEqual(10);
    expect(idles.length).toBeLessThanOrEqual(15);
    for (let i = 1; i < idles.length; i++) {
      const gap = idles[i].t - idles[i - 1].t;
      expect(gap).toBeGreaterThanOrEqual(20_000);
      expect(gap).toBeLessThanOrEqual(30_000);
    }
    // Komentar masuk: giliran langsung mulai, idle berhenti selama ada giliran.
    chat(t.game, viewer('a'), 'mid');
    expect(t.game.current).not.toBeNull();
  });

  it('durasi giliran bisa diubah dari panel (timeline ikut diskalakan)', () => {
    const t = makeGame();
    t.game.updateSettings({ turnDurationMs: 10_000 });
    t.game.startSession();
    chat(t.game, viewer('a'), 'mid');
    chat(t.game, viewer('b'), 'mid');
    t.clock.advance(10_000);
    expect(t.of('card.reveal')[0].t).toBe(4_500);
    expect(t.of('turn.result')[0].t).toBe(7_500);
    expect(t.of('turn.start').map((m) => m.t)).toEqual([0, 10_000]);
  });
});

describe('timeline config.yaml (30 dtk)', () => {
  it('turn.start 0, card.reveal 13,5, turn.result 21, giliran berikutnya 30 dtk', () => {
    const t = makeGame({ turn: 'config' });
    expect(t.game.gc.config.turn).toMatchObject({ durationMs: 30_000, introAtMs: 5_500, revealAtMs: 13_500, resultAtMs: 21_000, doneTimeoutMs: 45_000 });
    t.game.startSession();
    chat(t.game, viewer('a'), 'jungle');
    chat(t.game, viewer('b'), 'gold');
    t.clock.advance(90_000);
    expect(t.of('turn.start').map((m) => m.t)).toEqual([0, 30_000]);
    expect(t.of('turn.start')[0].durationMs).toBe(30_000);
    expect(t.of('card.reveal').map((m) => m.t)).toEqual([13_500, 43_500]);
    expect(t.of('turn.result').map((m) => m.t)).toEqual([21_000, 51_000]);
  });

  it('setiap jendela muat kalimat Coach terpanjang di kategorinya', async () => {
    const fs = await import('node:fs');
    const path = await import('node:path');
    const { ROOT_DIR } = await import('../src/config/loader.js');
    const t = makeGame({ turn: 'config' });
    const tt = t.game.gc.config.turn;
    const seconds = (audio: string) => {
      const b = fs.readFileSync(path.resolve(ROOT_DIR, t.game.gc.config.server.audioBase, audio));
      const byteRate = b.readUInt32LE(28);
      for (let i = 12; i + 8 <= b.length; i += 8 + b.readUInt32LE(i + 4)) {
        if (b.toString('ascii', i, i + 4) === 'data') return b.readUInt32LE(i + 4) / byteRate;
      }
      throw new Error('chunk data tidak ada: ' + audio);
    };
    const longest = (prefix: string) =>
      Math.max(...t.game.gc.lines.filter((l) => l.category.startsWith(prefix)).map((l) => seconds(l.audio)));
    // Intro: dari komentar sampai kartu dibuka.
    expect(longest('intro.')).toBeLessThanOrEqual((tt.revealAtMs - tt.introAtMs) / 1000);
    // Hasil: reaksi tier dan komentar tim masing-masing selesai sebelum giliran berakhir.
    expect(longest('react.')).toBeLessThanOrEqual((tt.durationMs - tt.resultAtMs) / 1000);
    expect(longest('team.')).toBeLessThanOrEqual((tt.durationMs - tt.resultAtMs) / 1000);
  });
});
