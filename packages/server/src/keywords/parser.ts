import { ROLES, type RequestedRole } from '@xuphir/shared';
import type { KeywordsConfig, Team } from '../config/schema.js';

export interface ParsedComment {
  /** null = tidak ada keyword role (atau scout). */
  role: RequestedRole | null;
  team: string | null;
  /**
   * Hanya untuk operator: teks yang terbaca bila tim dikenali lewat alias atau nama yang ditulis
   * terpisah spasi (mis. "btr", "alter ego"). Tidak diisi bila penonton mengetik keyword parodi apa adanya.
   * Jangan pernah dikirim ke Unity atau tampilan publik.
   */
  alias?: string;
}

/** Kata yang digabung dari beberapa kata ("alter ego" → "alterego") hanya dicocokkan bila hasilnya ≥ ini. */
export const MIN_JOINED_LENGTH = 6;
/** Maksimal kata yang digabung untuk satu nama tim. */
const MAX_JOIN = 3;

/**
 * Keyword tidak peka huruf besar/kecil dan harus berupa kata utuh. Kalau ada beberapa keyword
 * role, yang pertama di komentar yang dipakai; sama untuk keyword tim.
 *
 * Tim dikenali dari keyword parodi (`keyword`) dan, bila alias aktif, dari `aliases`. Nama panjang
 * yang ditulis terpisah spasi ikut cocok: beberapa kata berurutan digabung lalu dicocokkan, asal hasil
 * gabungannya minimal {@link MIN_JOINED_LENGTH} huruf (supaya "a e" tidak terbaca "ae").
 */
export class KeywordParser {
  private readonly roleMap = new Map<string, RequestedRole>();
  /** Keyword parodi → id tim. */
  private readonly teamMap = new Map<string, string>();
  /** Alias → id tim. */
  private readonly aliasMap = new Map<string, string>();
  /** Saklar darurat `aliases.enabled`; bisa diubah saat berjalan dari Operator Panel. */
  aliasesEnabled: boolean;

  constructor(keywords: KeywordsConfig, teams: Team[], aliasesEnabled = true) {
    for (const r of ROLES) for (const k of keywords.roles[r]) this.roleMap.set(k.toLowerCase(), r);
    for (const k of keywords.scout) this.roleMap.set(k.toLowerCase(), 'scout');
    for (const t of teams) {
      this.teamMap.set(t.keyword.toLowerCase(), t.id);
      for (const a of t.aliases) this.aliasMap.set(a.toLowerCase(), t.id);
    }
    this.aliasesEnabled = aliasesEnabled;
  }

  /** Lowercase, NFKC, buang tanda baca/emoji: sisa kata dari huruf dan angka saja. */
  static tokenize(text: string): string[] {
    return text.toLowerCase().normalize('NFKC').split(/[^\p{L}\p{N}]+/u).filter(Boolean);
  }

  private teamOf(word: string): { id: string; isAlias: boolean } | null {
    const id = this.teamMap.get(word);
    if (id) return { id, isAlias: false };
    const a = this.aliasesEnabled ? this.aliasMap.get(word) : undefined;
    return a ? { id: a, isAlias: true } : null;
  }

  /** Tim yang dimulai di kata ke-i: gabungan terpanjang dulu, lalu kata tunggal. */
  private teamAt(tokens: string[], i: number): { id: string; alias?: string } | null {
    for (let n = Math.min(MAX_JOIN, tokens.length - i); n >= 2; n--) {
      const parts = tokens.slice(i, i + n);
      const joined = parts.join('');
      if (joined.length < MIN_JOINED_LENGTH) continue;
      const hit = this.teamOf(joined);
      if (hit) return { id: hit.id, alias: parts.join(' ') };
    }
    const hit = this.teamOf(tokens[i]);
    if (!hit) return null;
    return hit.isAlias ? { id: hit.id, alias: tokens[i] } : { id: hit.id };
  }

  parse(text: string): ParsedComment {
    let role: RequestedRole | null = null;
    let team: { id: string; alias?: string } | null = null;
    const tokens = KeywordParser.tokenize(text);
    for (let i = 0; i < tokens.length; i++) {
      const tok = tokens[i];
      if (role === null && this.roleMap.has(tok)) role = this.roleMap.get(tok)!;
      if (team === null) team = this.teamAt(tokens, i);
      if (role !== null && team !== null) break;
    }
    // Keyword tim saja: role diundi seperti `scout`.
    if (role === null && team !== null) role = 'scout';
    const out: ParsedComment = { role, team: team?.id ?? null };
    if (team?.alias) out.alias = team.alias;
    return out;
  }
}
