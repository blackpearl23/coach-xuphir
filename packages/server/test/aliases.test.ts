// Kriteria: alias tim incaran (teams.json → aliases) dibaca dari komentar tanpa peka huruf besar/kecil,
// kata utuh, termasuk varian berspasi; saklar aliases.enabled; alias tidak pernah sampai ke Unity/publik.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { describe, expect, it } from 'vitest';
import { ConfigError, loadConfig } from '../src/config/loader.js';
import { KeywordParser } from '../src/keywords/parser.js';
import { chat, makeGame, viewer } from './helpers.js';

const gc = loadConfig({ checkAudio: false });
const parser = new KeywordParser(gc.keywords, gc.teams, true);

describe('alias tim incaran', () => {
  it('teams.json memuat alias yang diminta; keyword utama tetap nama parodi', () => {
    const map = Object.fromEntries(gc.teams.map((t) => [t.id, { keyword: t.keyword, name: t.name, aliases: t.aliases }]));
    expect(map).toMatchObject({
      epos: { keyword: 'epos', name: 'EPOS', aliases: ['evos'] },
      ppq: { keyword: 'ppq', name: 'PPQ', aliases: ['rrq'] },
      onik: { keyword: 'onik', name: 'ONIK', aliases: ['onic'] },
      napi: { keyword: 'napi', name: 'NAPI', aliases: ['navi'] },
      begitron: { keyword: 'begitron', name: 'BEGITRON', aliases: ['btr', 'bigetron'] },
      dewi: { keyword: 'dewi', name: 'DEWI', aliases: ['dewa', 'dewaunited'] },
      gikpam: { keyword: 'gikpam', name: 'GIKPAM', aliases: ['geek', 'geekfam'] },
      alterboge: { keyword: 'alterboge', name: 'ALTERBOGE', aliases: ['ae', 'alterego'] },
      likuid: { keyword: 'likuid', name: 'LIKUID', aliases: ['tlid', 'liquid'] },
    });
  });

  it.each([
    ['gold evos', 'gold', 'epos'],
    ['mid RRQ', 'mid', 'ppq'],
    ['jungle Onic', 'jungle', 'onik'],
    ['exp TLID', 'exp', 'likuid'],
    ['roam geek', 'roam', 'gikpam'],
    ['mm NAVI', 'gold', 'napi'],
    ['scout btr', 'scout', 'begitron'],
    ['gold AE', 'gold', 'alterboge'],
    ['gold ae', 'gold', 'alterboge'],
    ['gold Ae', 'gold', 'alterboge'],
    ['mid dewa', 'mid', 'dewi'],
    ['exp alter ego', 'exp', 'alterboge'],
    ['jungle Geek Fam', 'jungle', 'gikpam'],
    ['roam Liquid', 'roam', 'likuid'],
    ['mid dewa united', 'mid', 'dewi'],
    ['mainnya dewa', 'scout', 'dewi'],
    ['gold bigetron!!!', 'gold', 'begitron'],
    ['🔥evos🔥 jungle', 'jungle', 'epos'],
    ['exp,alterego', 'exp', 'alterboge'],
    ['DewaUnited mid', 'mid', 'dewi'],
  ])('"%s" -> role %s, tim %s', (text, role, team) => {
    const p = parser.parse(text);
    expect(p.role).toBe(role);
    expect(p.team).toBe(team);
  });

  it('alias yang terbaca dicatat untuk operator (huruf kecil); keyword parodi tidak', () => {
    expect(parser.parse('scout BTR').alias).toBe('btr');
    expect(parser.parse('exp Alter Ego').alias).toBe('alter ego');
    expect(parser.parse('gold epos').alias).toBeUndefined();
    expect(parser.parse('gold EPOS')).toEqual({ role: 'gold', team: 'epos' });
  });

  it.each(['aerial', 'dewasa', 'subtract', 'evosnya', 'navigasi', 'geeky', 'rrqq', 'liquidity', 'a e', 'onicc'])(
    'bukan kata utuh: "%s" -> tidak ada tim',
    (text) => {
      expect(parser.parse(text).team).toBeNull();
      expect(parser.parse(`gold ${text}`).team).toBeNull();
    },
  );

  it('beberapa tim dalam satu komentar: aturan lama, yang disebut pertama', () => {
    expect(parser.parse('jungle btr atau evos').team).toBe('begitron');
    expect(parser.parse('jungle epos btr').team).toBe('epos');
    expect(parser.parse('mid ae dewi').team).toBe('alterboge');
  });

  it('keyword role tetap sama dan tidak berbenturan dengan alias', () => {
    const roleWords = new Set([...Object.values(gc.keywords.roles).flat(), ...gc.keywords.scout]);
    for (const t of gc.teams) for (const a of t.aliases) expect(roleWords.has(a)).toBe(false);
    expect(parser.parse('mid lane').role).toBe('mid');
    expect(parser.parse('roamer ae').role).toBe('roam');
  });

  it('aliases.enabled = false: hanya nama parodi yang terbaca', () => {
    const off = new KeywordParser(gc.keywords, gc.teams, false);
    for (const text of ['gold evos', 'mid RRQ', 'scout btr', 'gold ae', 'mid dewa', 'exp alter ego', 'mid dewa united']) {
      expect(off.parse(text).team).toBeNull();
    }
    expect(off.parse('gold evos').role).toBe('gold');
    expect(off.parse('gold epos')).toEqual({ role: 'gold', team: 'epos' });
    expect(off.parse('jungle begitron').team).toBe('begitron');
    const { game } = makeGame({ overrides: { aliases: { enabled: false } } });
    expect(game.snapshot().config.aliasesEnabled).toBe(false);
    expect(game.parser.parse('gold evos').team).toBeNull();
  });

  it('saklar bisa diubah dari Operator Panel saat berjalan', () => {
    const { game } = makeGame();
    expect(game.snapshot().config.aliasesEnabled).toBe(true);
    game.updateSettings({ aliasesEnabled: false });
    expect(game.parser.parse('gold btr').team).toBeNull();
    game.updateSettings({ aliasesEnabled: true });
    expect(game.parser.parse('gold btr').team).toBe('begitron');
  });

  it('alias bentrok dengan keyword role/tim lain: server menolak start', () => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'xuphir-alias-'));
    const src = path.resolve(import.meta.dirname, '../../../config');
    for (const f of fs.readdirSync(src)) fs.copyFileSync(path.join(src, f), path.join(dir, f));
    const teams = JSON.parse(fs.readFileSync(path.join(dir, 'teams.json'), 'utf8'));
    teams.teams[0].aliases.push('mm');
    fs.writeFileSync(path.join(dir, 'teams.json'), JSON.stringify(teams));
    expect(() => loadConfig({ configDir: dir, checkAudio: false })).toThrow(ConfigError);
    expect(() => loadConfig({ configDir: dir, checkAudio: false })).toThrow(/"mm"/);
    teams.teams[0].aliases = ['ppq'];
    fs.writeFileSync(path.join(dir, 'teams.json'), JSON.stringify(teams));
    expect(() => loadConfig({ configDir: dir, checkAudio: false })).toThrow(/"ppq"/);
    fs.rmSync(dir, { recursive: true, force: true });
  });
});

describe('alias di antrian dan tampilan', () => {
  it('operator melihat "BTR -> BEGITRON"; Unity hanya menerima id tim (tanpa alias)', () => {
    const t = makeGame();
    t.game.startSession();
    t.game.pause();
    chat(t.game, viewer('a'), 'scout BTR');
    chat(t.game, viewer('b'), 'exp alter ego');
    chat(t.game, viewer('c'), 'gold epos');
    const items = t.game.snapshot().queue.items;
    expect(items.map((e) => [e.team, e.teamAlias])).toEqual([
      ['begitron', 'btr'],
      ['alterboge', 'alter ego'],
      ['epos', undefined],
    ]);
    const recent = t.game.snapshot().monitor.recent.map((r) => r.summary).join('\n');
    expect(recent).toContain('BTR -> BEGITRON');
    expect(recent).toContain('ALTER EGO -> ALTERBOGE');
    expect(recent).toMatch(/gold EPOS/);

    const updates = t.of('queue.update');
    expect(updates.length).toBeGreaterThan(0);
    for (const u of updates) for (const e of u.top) expect('teamAlias' in e).toBe(false);
  });

  it('simulasi dengan komentar alias: tidak ada alias atau nama asli di pesan untuk Unity', () => {
    const t = makeGame({ seed: 'alias-sim' });
    t.game.startSession();
    t.sim.setAuto(60);
    t.clock.advance(5 * 60_000);
    t.sim.stopAll();
    expect(t.game.history.length).toBeGreaterThan(5);
    const json = JSON.stringify(t.sent.map((s) => s.msg));
    // Tim incaran tetap sampai ke Unity, tapi sebagai id tim parodi.
    expect(json).toMatch(new RegExp(`"targetTeam":"(${gc.teams.map((x) => x.id).join('|')})"`));
    expect(json).not.toContain('teamAlias');
    const aliases = gc.teams.flatMap((x) => x.aliases);
    for (const a of aliases) expect(json).not.toMatch(new RegExp(`"${a}"`, 'i'));
    // Antrean dari simulasi benar-benar memakai alias.
    const logged = t.store.db.prepare("SELECT payload FROM event_log WHERE type = 'queue'").all() as { payload: string }[];
    expect(logged.some((r) => r.payload.includes('teamAlias'))).toBe(true);
  });
});
