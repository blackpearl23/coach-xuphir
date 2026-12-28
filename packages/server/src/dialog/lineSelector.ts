import type { Line } from '../config/schema.js';
import { pickWeighted, type Rng } from '../core/hash.js';

export interface SelectOptions {
  /** Kalimat "pedas" boleh dipilih (Coach Ngamuk aktif DAN allowSpicy menyala). */
  spicy: boolean;
}

/**
 * Pemilihan kalimat: acak berbobot, kalimat yang sudah diputar tidak terulang sebelum
 * `cooldownTurns` giliran lewat. Kalimat `pedas` hanya saat `spicy`.
 * Kalau semua kalimat di kategori masih cooldown, dipilih yang paling lama tidak diputar.
 */
export class LineSelector {
  private readonly byCat = new Map<string, Line[]>();
  private readonly lastTurn = new Map<string, number>();
  private readonly lastPlay = new Map<string, number>();
  private plays = 0;
  turn = 0;

  constructor(
    lines: Line[],
    private readonly rng: Rng,
  ) {
    for (const l of lines) {
      const arr = this.byCat.get(l.category) ?? [];
      arr.push(l);
      this.byCat.set(l.category, arr);
    }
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
    this.turn = 0;
    this.plays = 0;
  }

  select(category: string, opts: SelectOptions): Line | null {
    const all = this.byCat.get(category);
    if (!all) return null;
    const allowed = all.filter((l) => l.mode === 'aman' || opts.spicy);
    if (!allowed.length) return null;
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
