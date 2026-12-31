import type { Line } from '../config/schema.js';
import { pickWeighted, type Rng } from '../core/hash.js';

export interface SelectOptions {
  /** Kalimat "pedas" boleh dipilih (Coach Ngamuk aktif DAN allowSpicy menyala). */
  spicy: boolean;
}

export interface SelectorOptions {
  /**
   * `dialog.orangDalamOnly`: id kalimat → kategori Mode Orang Dalam. Kalimat ini keluar dari kategori aslinya
   * dan hanya bisa dipilih lewat kategori tujuan.
   */
  orangDalamOnly?: Record<string, string>;
}

/**
 * Pemilihan kalimat: acak berbobot, kalimat yang sudah diputar tidak terulang sebelum
 * `cooldownTurns` giliran lewat. Kalimat `pedas` hanya saat `spicy`.
 * Kalau semua kalimat di kategori masih cooldown, dipilih yang paling lama tidak diputar.
 * Kalimat yang sama tidak pernah dipilih dua kali berturut-turut dalam satu kategori (kecuali kategori
 * itu hanya punya satu kalimat yang boleh dipilih).
 */
export class LineSelector {
  private byCat = new Map<string, Line[]>();
  private readonly lastTurn = new Map<string, number>();
  private readonly lastPlay = new Map<string, number>();
  /** Kalimat terakhir per kategori (untuk aturan "tidak dua kali berturut-turut"). */
  private readonly lastInCat = new Map<string, string>();
  private plays = 0;
  turn = 0;

  constructor(
    lines: Line[],
    private readonly rng: Rng,
    private readonly opts: SelectorOptions = {},
  ) {
    this.setLines(lines);
  }

  /** Ganti bank kalimat (tombol "Reload kalimat"). Riwayat cooldown per id tetap berlaku. */
  setLines(lines: Line[]): void {
    const special = this.opts.orangDalamOnly ?? {};
    const byCat = new Map<string, Line[]>();
    for (const l of lines) {
      const cat = special[l.id] ?? l.category;
      const arr = byCat.get(cat) ?? [];
      arr.push(l);
      byCat.set(cat, arr);
    }
    this.byCat = byCat;
  }

  /** Kategori yang dipakai pemilih untuk kalimat ini (memperhitungkan `orangDalamOnly`). */
  categoryOf(line: Line): string {
    return this.opts.orangDalamOnly?.[line.id] ?? line.category;
  }

  /** Kalimat yang bisa dipilih di satu kategori (sebelum filter pedas/cooldown). */
  pool(category: string): readonly Line[] {
    return this.byCat.get(category) ?? [];
  }

  has(category: string): boolean {
    return (this.byCat.get(category)?.length ?? 0) > 0;
  }

  /** Dipanggil sekali di awal setiap giliran. */
  advanceTurn(): void {
    this.turn++;
  }

  reset(): void {
    this.lastTurn.clear();
    this.lastPlay.clear();
    this.lastInCat.clear();
    this.turn = 0;
    this.plays = 0;
  }

  select(category: string, opts: SelectOptions): Line | null {
    const all = this.byCat.get(category);
    if (!all) return null;
    let allowed = all.filter((l) => l.mode === 'aman' || opts.spicy);
    if (!allowed.length) return null;
    const prev = this.lastInCat.get(category);
    if (allowed.length > 1 && prev !== undefined) allowed = allowed.filter((l) => l.id !== prev);
    const ready = allowed.filter((l) => {
      const last = this.lastTurn.get(l.id);
      return last === undefined || this.turn - last >= l.cooldownTurns;
    });
    let chosen: Line;
    if (ready.length) chosen = pickWeighted(this.rng, ready, (l) => l.weight)!;
    else {
      chosen = allowed.reduce((a, b) => ((this.lastPlay.get(a.id) ?? -1) <= (this.lastPlay.get(b.id) ?? -1) ? a : b));
    }
    this.lastTurn.set(chosen.id, this.turn);
    this.lastPlay.set(chosen.id, ++this.plays);
    this.lastInCat.set(category, chosen.id);
    return chosen;
  }

  /** Pilih dari kategori pertama yang punya kalimat. */
  selectFirst(categories: string[], opts: SelectOptions): Line | null {
    for (const c of categories) {
      const l = this.select(c, opts);
      if (l) return l;
    }
    return null;
  }
}
