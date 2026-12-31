import { ROLES, type Viewer } from '@xuphir/shared';
import type { Game } from '../game.js';
import { rngFrom, type Rng } from '../core/hash.js';
import type { TimerHandle } from '../core/clock.js';

const ADJ = ['santuy', 'bucin', 'gacor', 'mager', 'sultan', 'galau', 'receh', 'kalem', 'nolep', 'ambis', 'baper', 'kepo'];
const NOUN = ['seblak', 'cilok', 'bakso', 'tahu', 'boba', 'martabak', 'cimol', 'gorengan', 'rendang', 'kopi', 'mie', 'telur'];
const FILLER = ['halo coach', 'wkwk', 'mantap', 'gas', 'coach galak amat', 'aku dulu dong', 'keren', 'up up', 'semangat'];

/**
 * Simulator Operator Panel: penonton palsu yang mengirim komentar, gift, dan like lewat jalur
 * yang sama dengan Event Bridge (`game.ingest`).
 */
export class Simulator {
  private rng: Rng;
  private storm: { rate: number; timer: TimerHandle | null } = { rate: 0, timer: null };
  private auto: { rate: number; timer: TimerHandle | null } = { rate: 0, timer: null };
  private pool: Viewer[] = [];
  sent = 0;

  constructor(
    private readonly game: Game,
    seed = 'sim',
    poolSize = 400,
  ) {
    this.rng = rngFrom(seed);
    for (let i = 0; i < poolSize; i++) this.pool.push(this.makeViewer(i));
  }

  private makeViewer(i: number): Viewer {
    const a = ADJ[i % ADJ.length];
    const n = NOUN[Math.floor(i / ADJ.length) % NOUN.length];
    const uniqueId = `sim_${a}${n}${i}`;
    return { userId: `sim-${i}`, uniqueId, nickname: `${a[0].toUpperCase()}${a.slice(1)} ${n} ${i}`, avatarUrl: undefined };
  }

  /** Penonton palsu berdasarkan nama (dibuat bila belum ada) atau acak dari pool. */
  viewer(name?: string): Viewer {
    if (!name) return this.pool[Math.floor(this.rng() * this.pool.length)];
    const uniqueId = name.trim().replace(/^@/, '');
    const found = this.pool.find((v) => v.uniqueId === uniqueId);
    if (found) return found;
    const v: Viewer = { userId: `sim-u-${uniqueId.toLowerCase()}`, uniqueId, nickname: uniqueId };
    this.pool.push(v);
    return v;
  }

  comment(text: string, user?: string): void {
    this.sent++;
    this.game.ingest({ kind: 'chat', viewer: this.viewer(user), text });
  }

  gift(coins: number, user?: string): void {
    this.sent++;
    this.game.ingest({ kind: 'gift', viewer: this.viewer(user), coins, giftName: coins >= 99 ? 'Sim Big' : 'Sim Small' });
  }

  like(count: number, user?: string): void {
    this.sent++;
    this.game.ingest({ kind: 'like', viewer: this.viewer(user), count });
  }

  randomComment(): string {
    const r = this.rng();
    const teams = this.game.gc.teams;
    if (r < 0.15) return FILLER[Math.floor(this.rng() * FILLER.length)];
    if (r < 0.25) return `${this.rng() < 0.5 ? 'scout' : 'all'} dong coach`;
    if (r < 0.35) return `pengen masuk ${this.teamWord(teams[Math.floor(this.rng() * teams.length)])}`;
    const kw = this.game.gc.keywords.roles[ROLES[Math.floor(this.rng() * ROLES.length)]];
    const word = kw[Math.floor(this.rng() * kw.length)];
    if (r < 0.5) return `${word} ${this.teamWord(teams[Math.floor(this.rng() * teams.length)])}`;
    return this.rng() < 0.5 ? word.toUpperCase() : `aku ${word} coach`;
  }

  /**
   * Nama tim seperti yang diketik penonton: keyword parodi atau alias, dengan huruf besar/kecil acak;
   * alias panjang kadang dipisah spasi ("alter ego").
   */
  private teamWord(t: { keyword: string; aliases: string[] }): string {
    const pick = this.rng();
    if (pick < 0.4 || t.aliases.length === 0) return t.keyword;
    let w = t.aliases[Math.floor(this.rng() * t.aliases.length)];
    if (w.length >= 6 && this.rng() < 0.4) {
      const cut = 2 + Math.floor(this.rng() * (w.length - 3));
      w = `${w.slice(0, cut)} ${w.slice(cut)}`;
    }
    const c = this.rng();
    return c < 0.33 ? w.toUpperCase() : c < 0.5 ? w[0].toUpperCase() + w.slice(1) : w;
  }

  /** Mode badai: `rate` komentar keyword per detik (uji beban). 0 = berhenti. */
  setStorm(rate: number): void {
    this.game.clock.clearTimeout(this.storm.timer);
    this.storm = { rate: Math.max(0, rate), timer: null };
    if (this.storm.rate > 0) this.tickStorm();
  }

  private tickStorm(): void {
    for (let i = 0; i < this.storm.rate; i++) this.comment(this.randomComment());
    this.storm.timer = this.game.clock.setTimeout(() => this.tickStorm(), 1000);
  }

  /**
   * Lalu lintas "live" realistis: `rate` komentar per menit, plus like dan sesekali gift.
   * 0 = berhenti.
   */
  setAuto(rate: number): void {
    this.game.clock.clearTimeout(this.auto.timer);
    this.auto = { rate: Math.max(0, rate), timer: null };
    if (this.auto.rate > 0) this.tickAuto();
  }

  private tickAuto(): void {
    // Satu tick per detik; jumlah komentar per detik diundi supaya rata-ratanya = rate/60.
    const perSec = this.auto.rate / 60;
    let n = Math.floor(perSec);
    if (this.rng() < perSec - n) n++;
    for (let i = 0; i < n; i++) this.comment(this.randomComment());
    if (this.rng() < 0.5) this.like(1 + Math.floor(this.rng() * 30));
    if (this.rng() < 0.01) this.gift(this.rng() < 0.2 ? 99 + Math.floor(this.rng() * 400) : 1 + Math.floor(this.rng() * 30));
    if (this.rng() < 0.02) this.game.ingest({ kind: 'viewers', count: 30 + Math.floor(this.rng() * 70) });
    this.auto.timer = this.game.clock.setTimeout(() => this.tickAuto(), 1000);
  }

  rates(): { stormRate: number; autoRate: number } {
    return { stormRate: this.storm.rate, autoRate: this.auto.rate };
  }

  stopAll(): void {
    this.setStorm(0);
    this.setAuto(0);
  }
}
