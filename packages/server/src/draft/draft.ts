import { TIER_IDS, type DraftOutcome, type RequestedRole, type TierId } from '@xuphir/shared';
import type { Config, Team } from '../config/schema.js';
import { pickWeighted, rngFrom, type Rng } from '../core/hash.js';
import type { Card } from '../card/generator.js';

export interface DraftContext {
  card: Card;
  requestedRole: RequestedRole;
  targetTeam: string | null;
  /** Total koin dan like penonton di sesi ini (untuk bonus PPQ). */
  viewerCoins: number;
  viewerLikes: number;
  draftDay: boolean;
  /** Seed tambahan (misal nomor giliran) agar undian bisa direplay. */
  seed: string;
}

export interface DraftResult {
  outcome: DraftOutcome;
  team: string | null;
  contenders: string[];
  text: string;
  targetTeam: string | null;
  /** Tim incaran menolak (tier tidak cukup) atau ikut menyindir (Dark System). */
  targetRejected: boolean;
  /** Bidding war / perebutan berisi pasangan rival. */
  rivalClash: boolean;
}

export const tierRank = (t: TierId) => TIER_IDS.indexOf(t);

type DraftTier = 'prospect' | 'rising' | 'pro' | 'mpl' | 'legend';

export class Drafter {
  private readonly byId: Map<string, Team>;
  constructor(
    private readonly cfg: Config,
    private readonly teams: Team[],
  ) {
    this.byId = new Map(teams.map((t) => [t.id, t]));
  }

  team(id: string): Team | undefined {
    return this.byId.get(id);
  }

  name(id: string | null): string {
    return id ? (this.byId.get(id)?.name ?? id.toUpperCase()) : '';
  }

  /** Bobot undian tim untuk kartu ini (bobot tier x semua bonus yang berlaku). */
  weight(team: Team, ctx: DraftContext): number {
    const tier = ctx.card.tier as DraftTier;
    let w = team.tierWeights[tier] ?? 0;
    if (w <= 0) return 0;
    for (const b of team.bonuses) {
      if (b.type === 'gifter') {
        if (ctx.viewerCoins >= this.cfg.draft.gifterCoins || ctx.viewerLikes >= this.cfg.draft.gifterLikes) w *= b.multiplier;
      } else if (b.type === 'scoutRole') {
        if (ctx.requestedRole === 'scout') w *= b.multiplier;
      } else if (b.type === 'statHigh') {
        if (b.tiers && !b.tiers.includes(ctx.card.tier)) continue;
        if (b.stats.some((s) => ctx.card.stats[s] >= b.threshold)) w *= b.multiplier;
      }
    }
    return w;
  }

  accepts(team: Team, tier: TierId): boolean {
    return tierRank(tier) >= tierRank(team.minTierForTarget);
  }

  private isRivalPair(ids: string[]): boolean {
    for (const a of ids) {
      const ta = this.byId.get(a);
      if (ta && ids.includes(ta.rival) && ta.rival !== a) return true;
    }
    return false;
  }

  /** Ambil n tim berbeda secara berbobot, tanpa pengembalian. */
  private drawMany(rng: Rng, pool: Team[], n: number, ctx: DraftContext): Team[] {
    const left = [...pool];
    const out: Team[] = [];
    while (out.length < n && left.length) {
      // Kalau semua bobot 0 (misal semua tim tidak suka tier ini), pakai bobot rata.
      const anyW = left.some((t) => this.weight(t, ctx) > 0);
      const t = pickWeighted(rng, left, (x) => (anyW ? this.weight(x, ctx) : 1))!;
      out.push(t);
      left.splice(left.indexOf(t), 1);
    }
    return out;
  }

  draft(ctx: DraftContext): DraftResult {
    const { card } = ctx;
    const rng = rngFrom(`draft:${card.sessionId}:${card.userId}:${card.role}:${ctx.seed}`);
    const target = ctx.targetTeam ? this.byId.get(ctx.targetTeam) ?? null : null;
    const base = { targetTeam: target?.id ?? null, targetRejected: false, rivalClash: false };

    if (card.tier === 'darksystem') {
      return { ...base, outcome: 'poke', team: null, contenders: [], text: 'Poke nih dasar Dark System', targetRejected: !!target };
    }
    if (card.tier === 'rookie') {
      return { ...base, outcome: 'fail', team: null, contenders: [], text: 'Coba lagi musim depan', targetRejected: !!target };
    }

    let pool = [...this.teams];
    let rejected = false;
    let forced: Team | null = null;
    if (target) {
      if (this.accepts(target, card.tier)) forced = target;
      else {
        rejected = true;
        pool = pool.filter((t) => t.id !== target.id);
      }
    }

    if (card.tier === 'legend') {
      const d = this.cfg.draft;
      const n = d.legendBiddersMin + Math.floor(rng() * (d.legendBiddersMax - d.legendBiddersMin + 1));
      let bidders: Team[];
      let winner: Team;
      if (forced) {
        const others = this.drawMany(rng, pool.filter((t) => t.id !== forced!.id), n - 1, ctx);
        bidders = [forced, ...others];
        winner = rng() < d.legendTargetWinChance || !others.length ? forced : pickWeighted(rng, others, (t) => this.weight(t, ctx) || 1)!;
      } else {
        bidders = this.drawMany(rng, pool, n, ctx);
        winner = pickWeighted(rng, bidders, (t) => this.weight(t, ctx) || 1)!;
      }
      const ids = bidders.map((t) => t.id);
      return {
        ...base,
        targetRejected: rejected,
        outcome: 'bidding',
        team: winner.id,
        contenders: ids,
        text: `BIDDING WAR! ${winner.name} menang`,
        rivalClash: this.isRivalPair(ids),
      };
    }

    // Draft Day: Pro dan MPL Ready langsung diperebutkan 2 tim.
    let team: Team;
    let contenders: string[] = [];
    if (ctx.draftDay && (card.tier === 'pro' || card.tier === 'mpl')) {
      const two = forced ? [forced, ...this.drawMany(rng, pool.filter((t) => t.id !== forced!.id), 1, ctx)] : this.drawMany(rng, pool, 2, ctx);
      team = forced ?? pickWeighted(rng, two, (t) => this.weight(t, ctx) || 1)!;
      contenders = two.map((t) => t.id);
    } else {
      team = forced ?? this.drawMany(rng, pool, 1, ctx)[0];
    }

    let outcome: DraftOutcome;
    let text: string;
    switch (card.tier) {
      case 'prospect':
        outcome = 'academy';
        text = `Masuk Akademi ${team.name}`;
        break;
      case 'rising':
        if (rng() < this.cfg.draft.risingTrialChance) {
          outcome = 'trial';
          text = `Trial di ${team.name}`;
        } else {
          outcome = 'academy';
          text = `Masuk Akademi ${team.name}`;
        }
        break;
      case 'pro':
        outcome = 'bench';
        text = `DRAFTED — ${team.name} (bench)`;
        break;
      default:
        outcome = 'starter';
        text = `DRAFTED — ${team.name} (starter)`;
    }
    return {
      ...base,
      targetRejected: rejected,
      outcome,
      team: team.id,
      contenders,
      text,
      rivalClash: contenders.length > 1 && this.isRivalPair(contenders),
    };
  }
}
