import type { QueueItemView, QueueLane, RequestedRole, Viewer } from '@xuphir/shared';

export interface QueueEntry {
  id: string;
  viewer: Viewer;
  /** Nama tampilan setelah filter kata kasar. */
  name: string;
  role: RequestedRole;
  team: string | null;
  /** Alias yang terbaca untuk tim incaran (mis. "btr"); hanya untuk log/operator. */
  teamAlias?: string;
  lane: QueueLane;
  enqueuedAt: number;
  /** Total koin gift selama mengantri (untuk giftBoost). */
  giftCoins: number;
}

/**
 * Antrian tiga lapis. P2 (gift besar) > P1 (gift kecil) > P0 (komentar), FIFO di dalam lapis.
 * Satu penonton maksimal satu entri.
 */
export class ScoutQueue {
  private lanes: [QueueEntry[], QueueEntry[], QueueEntry[]] = [[], [], []];
  private seq = 0;

  constructor(private p0ExpiryMs: number) {}

  setExpiry(ms: number): void {
    this.p0ExpiryMs = ms;
  }

  get length(): number {
    return this.lanes[0].length + this.lanes[1].length + this.lanes[2].length;
  }

  has(userId: string): boolean {
    return this.find(userId) !== undefined;
  }

  find(userId: string): QueueEntry | undefined {
    for (const l of this.lanes) {
      const e = l.find((x) => x.viewer.userId === userId);
      if (e) return e;
    }
    return undefined;
  }

  add(e: Omit<QueueEntry, 'id' | 'giftCoins'> & { giftCoins?: number }): QueueEntry | null {
    if (this.has(e.viewer.userId)) return null;
    const entry: QueueEntry = { ...e, giftCoins: e.giftCoins ?? 0, id: `q${++this.seq}` };
    this.lanes[entry.lane].push(entry);
    return entry;
  }

  /** Naik ke lapis yang lebih tinggi (tidak pernah turun), role yang diminta tetap. */
  promote(userId: string, lane: QueueLane): QueueEntry | undefined {
    const e = this.find(userId);
    if (!e || lane <= e.lane) return e;
    this.lanes[e.lane].splice(this.lanes[e.lane].indexOf(e), 1);
    e.lane = lane;
    // P0 yang naik tidak lagi kedaluwarsa karena umur antrian lamanya.
    this.lanes[lane].push(e);
    return e;
  }

  remove(id: string): QueueEntry | undefined {
    for (const l of this.lanes) {
      const i = l.findIndex((x) => x.id === id);
      if (i >= 0) return l.splice(i, 1)[0];
    }
    return undefined;
  }

  removeUser(userId: string): QueueEntry | undefined {
    const e = this.find(userId);
    return e ? this.remove(e.id) : undefined;
  }

  /** Operator: pindahkan entri ke paling atas antrian (lapis tertinggi yang terisi, posisi depan). */
  moveToTop(id: string): QueueEntry | undefined {
    const e = this.remove(id);
    if (!e) return undefined;
    const top = (this.lanes[2].length ? 2 : this.lanes[1].length ? 1 : e.lane) as QueueLane;
    e.lane = Math.max(e.lane, top) as QueueLane;
    this.lanes[e.lane].unshift(e);
    return e;
  }

  /** Buang entri P0 yang kedaluwarsa. Mengembalikan entri yang dibuang. */
  expire(now: number): QueueEntry[] {
    const keep: QueueEntry[] = [];
    const gone: QueueEntry[] = [];
    for (const e of this.lanes[0]) (now - e.enqueuedAt >= this.p0ExpiryMs ? gone : keep).push(e);
    this.lanes[0] = keep;
    return gone;
  }

  next(now: number): QueueEntry | undefined {
    this.expire(now);
    for (const lane of [2, 1, 0] as const) {
      const e = this.lanes[lane].shift();
      if (e) return e;
    }
    return undefined;
  }

  list(): QueueEntry[] {
    return [...this.lanes[2], ...this.lanes[1], ...this.lanes[0]];
  }

  /** Tampilan antrian untuk Unity/publik: tanpa alias. */
  view(limit = Infinity): QueueItemView[] {
    return this.list()
      .slice(0, limit)
      .map((e) => ({ id: e.id, userId: e.viewer.userId, name: e.name, role: e.role, team: e.team, lane: e.lane }));
  }

  /** Tampilan antrian untuk Operator Panel: ditambah alias yang terbaca. */
  operatorView(limit = Infinity): QueueItemView[] {
    return this.list()
      .slice(0, limit)
      .map((e) => {
        const v: QueueItemView = { id: e.id, userId: e.viewer.userId, name: e.name, role: e.role, team: e.team, lane: e.lane };
        if (e.teamAlias) v.teamAlias = e.teamAlias;
        return v;
      });
  }

  clear(): void {
    this.lanes = [[], [], []];
  }
}
