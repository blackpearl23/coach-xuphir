import type { Viewer } from '@xuphir/shared';
import type { Store } from '../db/store.js';

const LEET: Record<string, string> = { '0': 'o', '1': 'i', '!': 'i', '3': 'e', '4': 'a', '@': 'a', '5': 's', $: 's', '7': 't' };

/** Normalisasi per karakter: panjang string tidak berubah, jadi indeks cocok dengan nama asli. */
function normalizeSameLength(s: string): string {
  let out = '';
  for (const ch of s) {
    const lower = ch.toLowerCase();
    const c = lower.length === ch.length ? lower : ch;
    out += c.length === 1 && LEET[c] ? LEET[c] : c;
  }
  return out;
}

function escapeRe(s: string): string {
  return s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

export class Moderation {
  private bans = new Set<string>();
  private readonly patterns: RegExp[];

  constructor(
    private readonly store: Store,
    badwords: string[],
    private readonly maskChar: string,
  ) {
    for (const b of store.listBans()) this.bans.add(b);
    // Kata pendek (< 5 huruf) hanya sebagai kata utuh supaya "Asuransi" tidak ikut kena.
    this.patterns = badwords.map((w) =>
      w.length < 5 ? new RegExp(`(?<![\\p{L}\\p{N}])${escapeRe(w)}(?![\\p{L}\\p{N}])`, 'gu') : new RegExp(escapeRe(w), 'gu'),
    );
  }

  private static key(s: string): string {
    return s.trim().replace(/^@/, '').toLowerCase();
  }

  /** Ban berdasarkan username (uniqueId) atau userId. Disimpan permanen di SQLite. */
  ban(user: string): string {
    const k = Moderation.key(user);
    if (!k) throw new Error('username kosong');
    this.bans.add(k);
    this.store.addBan(k);
    return k;
  }

  unban(user: string): void {
    const k = Moderation.key(user);
    this.bans.delete(k);
    this.store.removeBan(k);
  }

  isBanned(v: Viewer): boolean {
    return this.bans.has(Moderation.key(v.uniqueId)) || this.bans.has(Moderation.key(v.userId));
  }

  list(): string[] {
    return [...this.bans].sort();
  }

  /** Samarkan kata kasar di nama tampilan. */
  cleanName(name: string): string {
    const norm = normalizeSameLength(name);
    const chars = name.split('');
    for (const re of this.patterns) {
      re.lastIndex = 0;
      for (const m of norm.matchAll(re)) {
        for (let i = m.index!; i < m.index! + m[0].length; i++) chars[i] = this.maskChar;
      }
    }
    return chars.join('');
  }
}
