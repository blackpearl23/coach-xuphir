import { ROLES, type RequestedRole } from '@xuphir/shared';
import type { KeywordsConfig, Team } from '../config/schema.js';

export interface ParsedComment {
  /** null = tidak ada keyword role (atau scout). */
  role: RequestedRole | null;
  team: string | null;
}

/**
 * Keyword tidak peka huruf besar/kecil dan harus berupa kata utuh. Kalau ada beberapa keyword
 * role, yang pertama di komentar yang dipakai; sama untuk keyword tim.
 */
export class KeywordParser {
  private readonly roleMap = new Map<string, RequestedRole>();
  private readonly teamMap = new Map<string, string>();

  constructor(keywords: KeywordsConfig, teams: Team[]) {
    for (const r of ROLES) for (const k of keywords.roles[r]) this.roleMap.set(k.toLowerCase(), r);
    for (const k of keywords.scout) this.roleMap.set(k.toLowerCase(), 'scout');
    for (const t of teams) this.teamMap.set(t.keyword.toLowerCase(), t.id);
  }

  static tokenize(text: string): string[] {
    return text.toLowerCase().normalize('NFKC').split(/[^\p{L}\p{N}]+/u).filter(Boolean);
  }

  parse(text: string): ParsedComment {
    let role: RequestedRole | null = null;
    let team: string | null = null;
    for (const tok of KeywordParser.tokenize(text)) {
      if (role === null && this.roleMap.has(tok)) role = this.roleMap.get(tok)!;
      if (team === null && this.teamMap.has(tok)) team = this.teamMap.get(tok)!;
      if (role !== null && team !== null) break;
    }
    // Keyword tim saja: role diundi seperti `scout`.
    if (role === null && team !== null) role = 'scout';
    return { role, team };
  }
}
