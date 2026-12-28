// Kriteria: komentar jungle/roam/gold/exp/mid/all/scout (dan alias) masuk antrian dengan benar;
// satu orang maksimal 5 kartu per sesi.
import { describe, expect, it } from 'vitest';
import { ROLES } from '@xuphir/shared';
import { loadConfig } from '../src/config/loader.js';
import { KeywordParser } from '../src/keywords/parser.js';
import { chat, makeGame, viewer } from './helpers.js';

const gc = loadConfig({ checkAudio: false });
const parser = new KeywordParser(gc.keywords, gc.teams);

describe('parser keyword', () => {
  it.each([
    ['jungle', 'jungle'],
    ['jg', 'jungle'],
    ['roam', 'roam'],
    ['roamer', 'roam'],
    ['gold', 'gold'],
    ['mm', 'gold'],
    ['exp', 'exp'],
    ['explane', 'exp'],
    ['mid', 'mid'],
    ['midlane', 'mid'],
    ['all', 'scout'],
    ['scout', 'scout'],
  ])('"%s" -> %s', (kw, role) => {
    expect(parser.parse(kw).role).toBe(role);
  });

  it('tidak peka huruf besar/kecil dan boleh di mana saja dalam komentar', () => {
    expect(parser.parse('JUNGLE')).toEqual({ role: 'jungle', team: null });
    expect(parser.parse('halo coach aku Mid nih!!!')).toEqual({ role: 'mid', team: null });
    expect(parser.parse('#gold')).toEqual({ role: 'gold', team: null });
    expect(parser.parse('gas,roam,coach')).toEqual({ role: 'roam', team: null });
  });

  it('harus kata utuh', () => {
    expect(parser.parse('expert banget')).toEqual({ role: null, team: null });
    expect(parser.parse('golden hour')).toEqual({ role: null, team: null });
    expect(parser.parse('middle')).toEqual({ role: null, team: null });
    expect(parser.parse('scouting')).toEqual({ role: null, team: null });
    expect(parser.parse('eposs')).toEqual({ role: null, team: null });
  });

  it('beberapa keyword role: yang pertama dipakai; begitu juga tim', () => {
    expect(parser.parse('gold atau mid ya').role).toBe('gold');
    expect(parser.parse('mid gold').role).toBe('mid');
    expect(parser.parse('scout jungle').role).toBe('scout');
    expect(parser.parse('jungle dewi epos').team).toBe('dewi');
  });

  it('keyword tim sendiri = scout; digabung dengan role', () => {
    expect(parser.parse('epos')).toEqual({ role: 'scout', team: 'epos' });
    expect(parser.parse('jungle epos')).toEqual({ role: 'jungle', team: 'epos' });
    expect(parser.parse('LIKUID mm')).toEqual({ role: 'gold', team: 'likuid' });
    for (const t of gc.teams) expect(parser.parse(`mau ke ${t.keyword}`).team).toBe(t.id);
  });

  it('komentar tanpa keyword diabaikan', () => {
    expect(parser.parse('halo coach')).toEqual({ role: null, team: null });
    expect(parser.parse('')).toEqual({ role: null, team: null });
  });
});

describe('antrian dari komentar', () => {
  it('setiap keyword dan alias masuk antrian dengan role yang benar', () => {
    const { game } = makeGame();
    game.startSession();
    game.pause(); // supaya entri tetap di antrian untuk diperiksa
    const cases: [string, string][] = [
      ['jungle', 'jungle'], ['jg', 'jungle'], ['roam', 'roam'], ['roamer', 'roam'], ['gold', 'gold'],
      ['mm', 'gold'], ['exp', 'exp'], ['explane', 'exp'], ['mid', 'mid'], ['midlane', 'mid'],
      ['all', 'scout'], ['scout', 'scout'], ['jungle epos', 'jungle'],
    ];
    cases.forEach(([text], i) => chat(game, viewer(`u${i}`), text));
    const items = game.queue.list();
    expect(items.map((e) => e.role)).toEqual(cases.map(([, r]) => r));
    expect(items.every((e) => e.lane === 0)).toBe(true);
    expect(items[items.length - 1].team).toBe('epos');
  });

  it('satu entri per penonton: komentar berikutnya diabaikan sampai gilirannya selesai', () => {
    const { game, clock } = makeGame();
    game.startSession();
    const a = viewer('a');
    chat(game, a, 'jungle'); // langsung jadi giliran berjalan
    chat(game, a, 'mid');
    expect(game.queue.length).toBe(0);
    expect(game.current?.slots[0].player.role).toBe('jungle');
    chat(game, viewer('b'), 'gold');
    chat(game, viewer('b'), 'exp');
    expect(game.queue.list().map((e) => e.role)).toEqual(['gold']);
    clock.advance(20_000); // giliran a selesai
    chat(game, a, 'mid');
    expect(game.queue.find(a.userId)?.role).toBe('mid');
  });

  it('maksimal 5 kartu per orang per sesi; all/scout memakai slot sisa; role yang sudah dipakai diabaikan', () => {
    const { game, clock } = makeGame();
    game.startSession();
    const a = viewer('a');
    const roles: string[] = [];
    const turn = (text: string) => {
      chat(game, a, text);
      if (game.current) roles.push(game.current.slots[0].card.role);
      clock.advance(20_000);
    };
    turn('jungle');
    turn('jungle'); // role sudah dipakai: diabaikan
    expect(roles).toEqual(['jungle']);
    turn('gold');
    turn('scout');
    turn('all');
    turn('scout');
    expect(roles).toHaveLength(5);
    expect([...roles].sort()).toEqual([...ROLES].sort());

    // Slot habis: semua komentar keyword diabaikan.
    const before = game.history.length;
    for (const text of ['jungle', 'scout', 'all', 'epos', 'mid dewi']) {
      chat(game, a, text);
      expect(game.current).toBeNull();
      expect(game.queue.length).toBe(0);
    }
    clock.advance(20_000);
    expect(game.history.length).toBe(before);
    expect(game.history.flatMap((h) => h.players).filter((p) => p.userId === a.userId)).toHaveLength(5);
  });

  it('Coach sesekali menyindir penonton yang kehabisan slot (coach.say limit)', () => {
    const t = makeGame({ overrides: { dialog: { limitTauntChance: 1, limitTauntPerUserMs: 0 } } });
    t.game.startSession();
    const a = viewer('a');
    for (let i = 0; i < 5; i++) {
      chat(t.game, a, 'scout');
      t.clock.advance(20_000);
    }
    chat(t.game, a, 'scout');
    const says = t.of('coach.say').filter((m) => m.reason === 'limit');
    expect(says).toHaveLength(1);
    expect(says[0].lineId.startsWith('limit.')).toBe(true);
  });

  it('slot role direset di sesi berikutnya', () => {
    const { game, clock } = makeGame();
    game.startSession();
    const a = viewer('a');
    for (let i = 0; i < 5; i++) {
      chat(game, a, 'scout');
      clock.advance(20_000);
    }
    chat(game, a, 'scout');
    expect(game.current).toBeNull();
    game.endSession();
    game.startSession();
    chat(game, a, 'jungle');
    expect(game.current?.slots[0].card.role).toBe('jungle');
  });
});
