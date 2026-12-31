import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import YAML from 'yaml';
import { EVENT_IDS, ROLES, STATS, TIER_IDS } from '@xuphir/shared';
import {
  configSchema,
  giftsSchema,
  keywordsSchema,
  teamsFileSchema,
  type Config,
  type GameConfig,
  type Line,
} from './schema.js';
import { checkLines, checkWarnings, type LinesCheck } from '../dialog/check.js';

const here = path.dirname(fileURLToPath(import.meta.url));
export const ROOT_DIR = path.resolve(here, '../../../..');
export const DEFAULT_CONFIG_DIR = path.join(ROOT_DIR, 'config');

export class ConfigError extends Error {}

function readJson(file: string): unknown {
  let text: string;
  try {
    text = fs.readFileSync(file, 'utf8');
  } catch (err) {
    throw new ConfigError(`${path.basename(file)} tidak bisa dibaca: ${(err as Error).message}`);
  }
  try {
    return JSON.parse(text);
  } catch (err) {
    throw new ConfigError(`${path.basename(file)} bukan JSON yang valid: ${(err as Error).message}`);
  }
}

function parse<T>(schema: { safeParse(v: unknown): { success: true; data: T } | { success: false; error: { issues: { path: (string | number)[]; message: string }[] } } }, value: unknown, file: string): T {
  const r = schema.safeParse(value);
  if (!r.success) {
    const msg = r.error.issues.map((i) => `  ${i.path.join('.') || '(root)'}: ${i.message}`).join('\n');
    throw new ConfigError(`${file} tidak valid:\n${msg}`);
  }
  return r.data;
}

/** Jumlah minimal kalimat per kategori menurut PRD. */
export function minimumLineCounts(teamIds: string[]): Record<string, number> {
  const m: Record<string, number> = {};
  for (const r of ROLES) m[`intro.${r}`] = 15;
  for (const t of TIER_IDS) m[`react.${t}`] = 15;
  for (const s of STATS) {
    m[`stat.high.${s}`] = 5;
    m[`stat.low.${s}`] = 5;
  }
  for (const t of teamIds) {
    m[`team.${t}`] = 5;
    m[`team.${t}.reject`] = 1;
  }
  m['rival'] = 10;
  m['gift.small'] = 10;
  m['gift.big'] = 10;
  m['idle'] = 25;
  m['limit'] = 8;
  return m;
}

export function validateLines(lines: Line[], teamIds: string[], audioDir: string | null): string[] {
  const warnings: string[] = [];
  const ids = new Set<string>();
  for (const l of lines) {
    if (ids.has(l.id)) throw new ConfigError(`lines.json: id ganda "${l.id}"`);
    ids.add(l.id);
  }
  const total = new Map<string, number>();
  const aman = new Map<string, number>();
  for (const l of lines) {
    total.set(l.category, (total.get(l.category) ?? 0) + 1);
    if (l.mode === 'aman') aman.set(l.category, (aman.get(l.category) ?? 0) + 1);
  }
  for (const [cat, min] of Object.entries(minimumLineCounts(teamIds))) {
    const n = total.get(cat) ?? 0;
    if (n < min) warnings.push(`lines.json: kategori "${cat}" berisi ${n} kalimat, minimal PRD ${min}`);
    else if ((aman.get(cat) ?? 0) === 0) warnings.push(`lines.json: kategori "${cat}" tidak punya kalimat mode "aman"`);
  }
  for (const e of EVENT_IDS) {
    const n = (total.get(`event.${e}.start`) ?? 0) + (total.get(`event.${e}.end`) ?? 0);
    if (n < 4) warnings.push(`lines.json: event "${e}" berisi ${n} kalimat (start+end), minimal PRD 4`);
  }
  if (audioDir) {
    // File audio hilang/rusak dilaporkan oleh checkLines (dialog/check.ts).
    const nonOgg = lines.filter((l) => !l.audio.endsWith('.ogg')).length;
    if (nonOgg) warnings.push(`lines.json: ${nonOgg} audio bukan .ogg (PRD: .ogg 48 kHz)`);
  }
  return warnings;
}

function semanticChecks(cfg: Config, gc: Omit<GameConfig, 'warnings' | 'audioChecked'>): void {
  const sum = cfg.card.tiers.reduce((a, t) => a + t.chance, 0);
  if (Math.abs(sum - 1) > 1e-9) throw new ConfigError(`config.yaml: total peluang tier = ${sum}, harus 1`);
  cfg.card.tiers.forEach((t, i) => {
    if (t.id !== TIER_IDS[i]) throw new ConfigError(`config.yaml: urutan tier ke-${i} harus "${TIER_IDS[i]}"`);
    if (t.ovrMin > t.ovrMax) throw new ConfigError(`config.yaml: rentang OVR tier ${t.id} terbalik`);
  });
  for (const r of ROLES) {
    const w = STATS.reduce((a, s) => a + cfg.card.weights[r][s], 0);
    if (w !== 100) throw new ConfigError(`config.yaml: total bobot role ${r} = ${w}, harus 100`);
  }
  const tt = cfg.turn;
  if (!(tt.introAtMs < tt.revealAtMs && tt.revealAtMs < tt.resultAtMs && tt.resultAtMs <= tt.durationMs)) {
    throw new ConfigError('config.yaml: harus introAtMs < revealAtMs < resultAtMs <= durationMs');
  }
  if (tt.doneTimeoutMs < tt.durationMs) throw new ConfigError('config.yaml: doneTimeoutMs harus >= durationMs');
  if (cfg.turn.idleMinMs > cfg.turn.idleMaxMs) throw new ConfigError('config.yaml: idleMinMs > idleMaxMs');
  if (cfg.draft.legendBiddersMin > cfg.draft.legendBiddersMax) throw new ConfigError('config.yaml: legendBiddersMin > Max');

  const teamIds = new Set(gc.teams.map((t) => t.id));
  if (teamIds.size !== gc.teams.length) throw new ConfigError('teams.json: id tim ganda');
  for (const t of gc.teams) {
    if (!teamIds.has(t.rival)) throw new ConfigError(`teams.json: rival "${t.rival}" untuk ${t.id} tidak ada`);
  }
  // Keyword tidak boleh bentrok antara role, scout, dan tim.
  const seen = new Map<string, string>();
  const claim = (kw: string, owner: string) => {
    const k = kw.toLowerCase();
    if (seen.has(k)) throw new ConfigError(`keyword "${k}" dipakai ganda (${seen.get(k)} dan ${owner})`);
    seen.set(k, owner);
  };
  for (const r of ROLES) gc.keywords.roles[r].forEach((k) => claim(k, `role ${r}`));
  gc.keywords.scout.forEach((k) => claim(k, 'scout'));
  gc.teams.forEach((t) => claim(t.keyword, `tim ${t.id}`));
  gc.teams.forEach((t) => t.aliases.forEach((a) => claim(a, `alias tim ${t.id}`)));

  if (gc.gifts.bigMinCoins <= gc.gifts.smallMinCoins) throw new ConfigError('gifts.json: bigMinCoins harus > smallMinCoins');
}

/**
 * Baca dan cek lines.json (dipakai saat start dan tombol "Reload kalimat"). Entri rusak dibuang, audio hilang/rusak
 * hanya jadi warning. Melempar ConfigError hanya bila file tidak bisa dibaca sebagai JSON.
 */
export function loadLines(
  configDir: string,
  config: Config,
  teamIds: string[],
  checkAudio = true,
): { lines: Line[]; check: LinesCheck; warnings: string[] } {
  const rootDir = path.dirname(configDir);
  const audioDir = checkAudio ? path.resolve(rootDir, config.server.audioBase) : null;
  const check = checkLines(readJson(path.join(configDir, 'lines.json')), {
    teamIds,
    audioDir,
    orangDalamOnly: config.dialog.orangDalamOnly,
  });
  const warnings = [...checkWarnings(check), ...validateLines(check.lines, teamIds, audioDir)];
  return { lines: check.lines, check, warnings };
}

export interface LoadOptions {
  configDir?: string;
  /** Override sebagian config.yaml (dipakai test). */
  overrides?: DeepPartial<Config>;
  /** Cek file audio ada (default true). */
  checkAudio?: boolean;
}

export type DeepPartial<T> = { [K in keyof T]?: T[K] extends object ? (T[K] extends unknown[] ? T[K] : DeepPartial<T[K]>) : T[K] };

function deepMerge<T>(base: T, over: unknown): T {
  if (!over || typeof over !== 'object' || Array.isArray(over)) return (over as T) ?? base;
  const out: Record<string, unknown> = { ...(base as Record<string, unknown>) };
  for (const [k, v] of Object.entries(over)) {
    out[k] = v && typeof v === 'object' && !Array.isArray(v) ? deepMerge(out[k], v) : v;
  }
  return out as T;
}

export function loadConfig(opts: LoadOptions = {}): GameConfig {
  const configDir = opts.configDir ?? DEFAULT_CONFIG_DIR;
  const rootDir = path.dirname(configDir);
  const file = (f: string) => path.join(configDir, f);

  const rawCfg = YAML.parse(fs.readFileSync(file('config.yaml'), 'utf8'));
  const config = parse<Config>(configSchema, deepMerge(rawCfg, opts.overrides), 'config.yaml');
  const teams = parse(teamsFileSchema, readJson(file('teams.json')), 'teams.json').teams;
  const gifts = parse(giftsSchema, readJson(file('gifts.json')), 'gifts.json');
  const keywords = parse(keywordsSchema, readJson(file('keywords.json')), 'keywords.json');
  const linesFile = loadLines(configDir, config, teams.map((t) => t.id), opts.checkAudio !== false);
  const lines = linesFile.lines;

  const bwPath = path.resolve(configDir, config.moderation.badwordsFile);
  const badwords = fs.existsSync(bwPath)
    ? fs
        .readFileSync(bwPath, 'utf8')
        .split(/\r?\n/)
        .map((l) => l.trim().toLowerCase())
        .filter((l) => l && !l.startsWith('#'))
    : [];

  const base = { config, teams, gifts, keywords, lines, badwords, rootDir, configDir };
  semanticChecks(config, base);
  const warnings = linesFile.warnings;
  if (config.gift.giftBoostEnabled) warnings.push('giftBoostEnabled = true: pastikan aturan LIVE TikTok sudah dicek');
  return { ...base, warnings, audioChecked: opts.checkAudio !== false };
}
