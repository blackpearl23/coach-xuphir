import { randomUUID } from 'node:crypto';
import { EventEmitter } from 'node:events';
import {
  ROLES,
  STATS,
  type CardData,
  type EventId,
  type InboundEvent,
  type LeaderEntry,
  type LegendEntry,
  type LogItem,
  type OperatorSnapshot,
  type QueueLane,
  type RequestedRole,
  type Role,
  type ServerToDisplay,
  type TurnPlayer,
  type TurnResultData,
  type Viewer,
} from '@xuphir/shared';
import type { GameConfig } from './config/schema.js';
import { CardGenerator, type Card } from './card/generator.js';
import { Drafter, type DraftResult } from './draft/draft.js';
import { KeywordParser } from './keywords/parser.js';
import { CATEGORY } from './dialog/categories.js';
import { loadLines } from './config/loader.js';
import { ScoutQueue, type QueueEntry } from './queue/queue.js';
import { LineSelector } from './dialog/lineSelector.js';
import { Moderation } from './moderation/moderation.js';
import type { Store } from './db/store.js';
import { rngFrom, type Rng } from './core/hash.js';
import type { Clock, TimerHandle } from './core/clock.js';

export type DisplayMessage = ServerToDisplay;

export interface RuntimeSettings {
  giftBoostEnabled: boolean;
  energyThreshold: number;
  turnDurationMs: number;
  allowSpicy: boolean;
  /** Volume grup mixer Unity 0..1 (tidak memengaruhi logika permainan; disimpan di Store). */
  voiceVolume: number;
  sfxVolume: number;
  musicVolume: number;
  /** Saklar darurat alias tim di parser komentar. */
  aliasesEnabled: boolean;
}

const AUDIO_KEYS = ['voiceVolume', 'sfxVolume', 'musicVolume'] as const;

interface ViewerState {
  used: Set<Role>;
  coins: number;
  likes: number;
  lastLimitTaunt: number;
}

interface SessionState {
  id: string;
  startedAt: number;
  users: Map<string, ViewerState>;
  top3: (LeaderEntry & { at: number })[];
  totals: { totalComments: number; totalLikes: number; totalCoins: number; scoutCount: number; peakViewers: number };
  turnNumber: number;
  rng: Rng;
}

interface TurnSlot {
  entry: QueueEntry;
  player: TurnPlayer;
  card: Card;
  cardData: CardData;
  draft: DraftResult;
  result: TurnResultData;
}

export interface CurrentTurn {
  id: number;
  number: number;
  startedAt: number;
  durationMs: number;
  slots: TurnSlot[];
  timers: TimerHandle[];
  revealed: boolean;
  resultApplied: boolean;
  doneReceived: boolean;
  waitingDone: boolean;
}

export interface TurnRecord {
  id: number;
  startedAt: number;
  endedAt: number;
  skipped: boolean;
  timedOut: boolean;
  players: { userId: string; role: Role; tier: Card['tier']; ovr: number; stats: Card['stats'] }[];
}

export interface GameDeps {
  gc: GameConfig;
  store: Store;
  clock: Clock;
  /** Seed untuk semua undian non-kartu (pemilihan kalimat, idle, event energi). */
  seed?: string;
  newSessionId?: () => string;
}

const MINUTE = 60_000;
const HOUR = 3_600_000;

export class Game extends EventEmitter {
  readonly gc: GameConfig;
  readonly store: Store;
  readonly clock: Clock;
  readonly cards: CardGenerator;
  readonly drafter: Drafter;
  readonly parser: KeywordParser;
  readonly queue: ScoutQueue;
  readonly moderation: Moderation;
  selector: LineSelector;
  settings: RuntimeSettings;

  session: SessionState | null = null;
  paused = false;
  current: CurrentTurn | null = null;
  energyLikes = 0;
  errors = 0;
  viewers = 0;
  displayClients = 0;
  bridgeConnected = false;
  /** Riwayat giliran sesi berjalan (untuk monitor dan test). */
  history: TurnRecord[] = [];

  private readonly seed: string;
  private readonly newSessionId: () => string;
  private activeEvents = new Map<EventId, { endsAt: number; timer: TimerHandle }>();
  private idleTimer: TimerHandle | null = null;
  private recent: LogItem[] = [];
  private chatTimes: number[] = [];
  private coinTimes: [number, number][] = [];
  private lastThanks = -Infinity;
  private lastEnergyPercent = -1;

  constructor(deps: GameDeps) {
    super();
    this.gc = deps.gc;
    this.store = deps.store;
    this.clock = deps.clock;
    this.seed = deps.seed ?? randomUUID();
    this.newSessionId = deps.newSessionId ?? randomUUID;
    const cfg = this.gc.config;
    this.cards = new CardGenerator(cfg);
    this.drafter = new Drafter(cfg, this.gc.teams);
    this.parser = new KeywordParser(this.gc.keywords, this.gc.teams, cfg.aliases.enabled);
    this.queue = new ScoutQueue(cfg.queue.p0ExpiryMs);
    this.moderation = new Moderation(this.store, this.gc.badwords, cfg.moderation.maskChar);
    this.selector = new LineSelector(this.gc.lines, rngFrom(`${this.seed}:lines`), { orangDalamOnly: cfg.dialog.orangDalamOnly });
    this.settings = {
      giftBoostEnabled: cfg.gift.giftBoostEnabled,
      energyThreshold: cfg.energy.threshold,
      turnDurationMs: cfg.turn.durationMs,
      allowSpicy: cfg.dialog.allowSpicy,
      ...cfg.audio,
      aliasesEnabled: cfg.aliases.enabled,
    };
    const saved = this.store.getSetting<Partial<Record<(typeof AUDIO_KEYS)[number], number>>>('audio');
    for (const k of AUDIO_KEYS) {
      const v = saved?.[k];
      if (typeof v === 'number' && v >= 0 && v <= 1) this.settings[k] = v;
    }
  }

  // -------------------------------------------------------------------------
  // Util
  // -------------------------------------------------------------------------

  private now(): number {
    return this.clock.now();
  }

  private display(msg: DisplayMessage): void {
    this.emit('display', msg);
  }

  private changed(): void {
    this.emit('changed');
  }

  private note(type: string, summary: string, payload: unknown = {}): void {
    const t = this.now();
    this.recent.push({ t, type, summary });
    if (this.recent.length > this.gc.config.monitor.recentEvents) this.recent.shift();
    this.store.log(this.session?.id ?? null, t, type, payload);
  }

  /** Semua callback timer dibungkus supaya satu error tidak menghentikan siaran. */
  private safe(fn: () => void): () => void {
    return () => {
      try {
        fn();
      } catch (err) {
        this.fail(err);
      }
    };
  }

  private fail(err: unknown): void {
    this.errors++;
    this.note('error', String((err as Error)?.message ?? err));
    this.emit('error', err);
  }

  private timer(fn: () => void, ms: number): TimerHandle {
    return this.clock.setTimeout(this.safe(fn), ms);
  }

  private get spicy(): boolean {
    return this.settings.allowSpicy && this.activeEvents.has('ngamuk');
  }

  private lineId(categories: string[]): string | null {
    return this.selector.selectFirst(categories, { spicy: this.spicy })?.id ?? null;
  }

  private viewerState(userId: string): ViewerState {
    const s = this.session!;
    let v = s.users.get(userId);
    if (!v) {
      v = { used: new Set(), coins: 0, likes: 0, lastLimitTaunt: -Infinity };
      s.users.set(userId, v);
    }
    return v;
  }

  private inCurrentTurn(userId: string): boolean {
    return !!this.current?.slots.some((s) => s.entry.viewer.userId === userId);
  }

  isEventActive(e: EventId): boolean {
    return this.activeEvents.has(e);
  }

  giftBoostFor(coins: number): number {
    const g = this.gc.gifts;
    let b = 0;
    for (const row of g.boostTable) if (coins >= row.minCoins) b = Math.max(b, row.boost);
    return Math.min(b, g.maxBoost);
  }

  giftLane(coins: number): QueueLane {
    return coins >= this.gc.gifts.bigMinCoins ? 2 : 1;
  }

  private fxSize(coins: number): 'small' | 'medium' | 'big' {
    let size: 'small' | 'medium' | 'big' = this.gc.gifts.fx[0].size;
    for (const f of this.gc.gifts.fx) if (coins >= f.minCoins) size = f.size;
    return size;
  }

  // -------------------------------------------------------------------------
  // Sesi
  // -------------------------------------------------------------------------

  startSession(): string {
    if (this.session) throw new Error('Sesi sudah berjalan');
    const id = this.newSessionId();
    const now = this.now();
    this.session = {
      id,
      startedAt: now,
      users: new Map(),
      top3: [],
      totals: { totalComments: 0, totalLikes: 0, totalCoins: 0, scoutCount: 0, peakViewers: this.viewers },
      turnNumber: 0,
      rng: rngFrom(`${this.seed}:${id}`),
    };
    this.history = [];
    this.queue.clear();
    this.selector.reset();
    this.energyLikes = 0;
    this.lastEnergyPercent = -1;
    this.paused = false;
    this.store.startSession(id, now);
    this.note('session', 'Sesi dimulai', { id });
    this.display({ type: 'session.start', sessionId: id });
    this.emitQueue();
    this.emitLeaderboard();
    this.emitEnergy(true);
    this.kick();
    this.changed();
    return id;
  }

  endSession(): void {
    const s = this.session;
    if (!s) throw new Error('Tidak ada sesi berjalan');
    if (this.current) this.abortTurn(false);
    for (const e of [...this.activeEvents.keys()]) this.endEvent(e);
    this.clock.clearTimeout(this.idleTimer);
    this.idleTimer = null;
    this.queue.clear();
    // Penutup musim/sesi: Coach pamit (event.musimbaru.end), lalu sesi ditutup.
    const farewell = this.lineId([CATEGORY.seasonEnd]);
    if (farewell) this.display({ type: 'coach.say', lineId: farewell, reason: 'season' });
    this.note('session', 'Sesi diakhiri', { id: s.id, ...s.totals });
    this.store.updateSession(s.id, s.totals, this.now());
    this.store.flush();
    this.display({ type: 'session.end', sessionId: s.id });
    this.session = null;
    this.emitQueue();
    this.changed();
  }

  // -------------------------------------------------------------------------
  // Event masuk (bridge / simulator)
  // -------------------------------------------------------------------------

  ingest(ev: InboundEvent): void {
    try {
      this.handle(ev);
    } catch (err) {
      this.fail(err);
    }
  }

  private handle(ev: InboundEvent): void {
    if (ev.kind === 'viewers') {
      this.viewers = ev.count;
      if (this.session) this.session.totals.peakViewers = Math.max(this.session.totals.peakViewers, ev.count);
      return;
    }
    const s = this.session;
    if (!s) return;
    const v = ev.viewer;
    if (!v?.userId) throw new Error(`event ${ev.kind} tanpa userId`);
    if (this.moderation.isBanned(v)) {
      this.note('banned', `@${v.uniqueId} diabaikan (ban)`, { kind: ev.kind, userId: v.userId });
      return;
    }
    const now = this.now();
    switch (ev.kind) {
      case 'chat': {
        s.totals.totalComments++;
        this.chatTimes.push(now);
        const parsed = this.parser.parse(ev.text ?? '');
        this.store.log(s.id, now, 'chat', { userId: v.userId, uniqueId: v.uniqueId, text: ev.text, parsed });
        if (parsed.role) this.request(v, parsed.role, parsed.team, 0, 0, parsed.alias);
        break;
      }
      case 'gift': {
        const coins = Math.max(0, Math.floor(ev.coins));
        if (!coins) return;
        s.totals.totalCoins += coins;
        this.coinTimes.push([now, coins]);
        this.viewerState(v.userId).coins += coins;
        const name = this.moderation.cleanName(v.nickname || v.uniqueId);
        const lane = this.giftLane(coins);
        this.note('gift', `${name} gift ${coins} koin`, { userId: v.userId, coins, giftName: ev.giftName });
        this.display({ type: 'fx.gift', name, coins, size: this.fxSize(coins) });
        if (now - this.lastThanks >= this.gc.config.gift.thanksMinIntervalMs) {
          const id = this.lineId([lane === 2 ? CATEGORY.giftBig : CATEGORY.giftSmall]);
          if (id) {
            this.lastThanks = now;
            this.display({ type: 'coach.say', lineId: id, reason: 'gift' });
          }
        }
        const entry = this.queue.find(v.userId);
        if (entry) {
          entry.giftCoins += coins;
          this.queue.promote(v.userId, lane);
          this.emitQueue();
          this.changed();
        } else if (!this.inCurrentTurn(v.userId)) {
          // Gift tanpa komentar keyword: masuk antrian sebagai `scout`.
          this.request(v, 'scout', null, lane, coins);
        }
        break;
      }
      case 'like': {
        const n = Math.max(0, Math.floor(ev.count));
        s.totals.totalLikes += n;
        this.viewerState(v.userId).likes += n;
        this.store.log(s.id, now, 'like', { userId: v.userId, count: n });
        this.addEnergy(n);
        break;
      }
      case 'follow':
        this.note('follow', `${v.nickname || v.uniqueId} follow`, { userId: v.userId });
        break;
    }
  }

  /** Permintaan scout dari komentar atau gift. */
  private request(v: Viewer, role: RequestedRole, team: string | null, lane: QueueLane = 0, giftCoins = 0, teamAlias?: string): void {
    const s = this.session!;
    // Satu entri per penonton; komentar berikutnya diabaikan sampai gilirannya selesai.
    if (this.queue.has(v.userId) || this.inCurrentTurn(v.userId)) return;
    const vs = this.viewerState(v.userId);
    if (vs.used.size >= ROLES.length) {
      this.tauntLimit(v, vs);
      return;
    }
    if (role !== 'scout' && vs.used.has(role)) return; // role ini sudah dipakai di sesi ini
    const name = this.moderation.cleanName(v.nickname || v.uniqueId);
    const entry = this.queue.add({ viewer: v, name, role, team, lane, enqueuedAt: this.now(), giftCoins, ...(teamAlias ? { teamAlias } : {}) });
    if (!entry) return;
    // Log operator: keyword yang terbaca, mis. "BTR -> BEGITRON" (alias tidak pernah dikirim ke Unity).
    const teamName = team ? (this.gc.teams.find((t) => t.id === team)?.name ?? team) : '';
    const teamText = team ? ' ' + (teamAlias ? `${teamAlias.toUpperCase()} -> ${teamName}` : teamName) : '';
    this.note('queue', `${name} masuk antrian (${role}${teamText}, P${lane})`, {
      userId: v.userId,
      role,
      team,
      ...(teamAlias ? { teamAlias } : {}),
      lane,
      sessionId: s.id,
    });
    this.emitQueue();
    this.kick();
    this.changed();
  }

  private tauntLimit(v: Viewer, vs: ViewerState): void {
    const now = this.now();
    const d = this.gc.config.dialog;
    if (now - vs.lastLimitTaunt < d.limitTauntPerUserMs) return;
    vs.lastLimitTaunt = now;
    if (this.session!.rng() >= d.limitTauntChance) return;
    const id = this.lineId([CATEGORY.limit]);
    if (id) this.display({ type: 'coach.say', lineId: id, reason: 'limit' });
    this.note('limit', `${v.nickname || v.uniqueId} sudah 5 role`, { userId: v.userId });
  }

  // -------------------------------------------------------------------------
  // Giliran
  // -------------------------------------------------------------------------

  /** Mulai giliran berikutnya bila memungkinkan, atau jadwalkan idle filler. */
  kick(): void {
    if (!this.session || this.paused || this.current) return;
    const now = this.now();
    const expired = this.queue.expire(now);
    if (expired.length) {
      this.note('expire', `${expired.length} entri P0 kedaluwarsa`, { users: expired.map((e) => e.viewer.userId) });
      this.emitQueue();
    }
    const first = this.queue.next(now);
    if (!first) {
      this.scheduleIdle();
      return;
    }
    const entries = [first];
    if (this.activeEvents.has('double')) {
      const second = this.queue.next(now);
      if (second) entries.push(second);
    }
    this.startTurn(entries);
  }

  private scheduleIdle(): void {
    if (this.idleTimer || !this.session) return;
    const t = this.gc.config.turn;
    const delay = t.idleMinMs + Math.floor(this.session.rng() * (t.idleMaxMs - t.idleMinMs + 1));
    this.idleTimer = this.timer(() => {
      this.idleTimer = null;
      if (!this.session || this.current) return;
      if (this.queue.length === 0) {
        const id = this.lineId([CATEGORY.idle]);
        if (id) this.display({ type: 'coach.say', lineId: id, reason: 'idle' });
        this.scheduleIdle();
      } else this.kick();
    }, delay);
  }

  private drawScoutRole(userId: string, used: Set<Role>): Role {
    const free = ROLES.filter((r) => !used.has(r));
    const rng = rngFrom(`scout:${this.session!.id}:${userId}:${used.size}`);
    return free[Math.floor(rng() * free.length)];
  }

  private startTurn(entries: QueueEntry[]): void {
    const s = this.session!;
    this.clock.clearTimeout(this.idleTimer);
    this.idleTimer = null;
    this.selector.advanceTurn();
    s.turnNumber++;
    const turnId = s.turnNumber;
    const cfg = this.gc.config;
    const eventBoost = this.activeEvents.has('happyhour') ? cfg.events.happyhour.eventBoost : 0;
    const draftDay = this.activeEvents.has('draftday');

    const slots: TurnSlot[] = [];
    entries.forEach((entry, slot) => {
      const vs = this.viewerState(entry.viewer.userId);
      const role = entry.role === 'scout' ? this.drawScoutRole(entry.viewer.userId, vs.used) : entry.role;
      vs.used.add(role);
      const giftBoost = this.settings.giftBoostEnabled ? this.giftBoostFor(entry.giftCoins) : 0;
      const card = this.cards.generate({ userId: entry.viewer.userId, role, sessionId: s.id, giftBoost, eventBoost });
      const draft = this.drafter.draft({
        card,
        requestedRole: entry.role,
        targetTeam: entry.team,
        viewerCoins: vs.coins,
        viewerLikes: vs.likes,
        draftDay,
        seed: String(turnId),
      });

      let statLine: string | null = null;
      if (card.signature.value >= cfg.card.highStatLine) statLine = this.lineId([CATEGORY.statHigh(card.signature.stat)]);
      else {
        let low: (typeof STATS)[number] = STATS[0];
        for (const k of STATS) if (card.stats[k] < card.stats[low]) low = k;
        if (card.stats[low] <= cfg.card.lowStatLine) statLine = this.lineId([CATEGORY.statLow(low)]);
      }

      const player: TurnPlayer = {
        slot,
        userId: entry.viewer.userId,
        name: entry.name,
        avatarUrl: entry.viewer.avatarUrl,
        role,
        requestedRole: entry.role,
        lane: entry.lane,
        introLineId: this.lineId(entry.role === 'scout' ? [CATEGORY.introScout, CATEGORY.intro(role)] : [CATEGORY.intro(role)]),
      };
      const cardData: CardData = {
        slot,
        userId: card.userId,
        role,
        stats: card.stats,
        ovr: card.ovr,
        tier: card.tier,
        signature: card.signature,
        boosted: card.boosted,
        giftBoost: card.giftBoost,
        eventBoost: card.eventBoost,
        statLineId: statLine,
      };
      const result: TurnResultData = {
        slot,
        userId: card.userId,
        outcome: draft.outcome,
        team: draft.team,
        contenders: draft.contenders,
        text: draft.text,
        targetTeam: draft.targetTeam,
        targetRejected: draft.targetRejected,
        reactLineId: this.lineId([CATEGORY.react(card.tier)]),
        teamLineId: draft.team ? this.lineId([CATEGORY.team(draft.team)]) : null,
        rejectLineId: draft.targetRejected && draft.targetTeam ? this.lineId([CATEGORY.teamReject(draft.targetTeam)]) : null,
        rivalLineId: draft.rivalClash ? this.lineId([CATEGORY.rival]) : null,
      };
      slots.push({ entry, player, card, cardData, draft, result });
    });

    const t = cfg.turn;
    const durationMs = this.settings.turnDurationMs;
    // Titik reveal/result (dan timeout turn.done) diskalakan bila operator mengubah durasi giliran.
    const k = durationMs / t.durationMs;
    const cur: CurrentTurn = {
      id: turnId,
      number: turnId,
      startedAt: this.now(),
      durationMs,
      slots,
      timers: [],
      revealed: false,
      resultApplied: false,
      doneReceived: false,
      waitingDone: false,
    };
    this.current = cur;
    this.display({ type: 'turn.start', turnId, split: slots.length > 1, durationMs, players: slots.map((x) => x.player) });
    this.note(
      'turn',
      `Giliran #${turnId}: ${slots.map((x) => `${x.player.name} (${x.player.role})`).join(' + ')}`,
      { turnId, players: slots.map((x) => ({ userId: x.player.userId, role: x.player.role, lane: x.player.lane })) },
    );
    this.emitQueue();

    cur.timers.push(this.timer(() => this.reveal(cur), Math.round(t.revealAtMs * k)));
    cur.timers.push(this.timer(() => this.applyResult(cur), Math.round(t.resultAtMs * k)));
    cur.timers.push(this.timer(() => this.onTurnTimeline(cur), durationMs));
    this.changed();
  }

  private reveal(cur: CurrentTurn): void {
    if (this.current !== cur || cur.revealed) return;
    cur.revealed = true;
    this.display({ type: 'card.reveal', turnId: cur.id, cards: cur.slots.map((x) => x.cardData) });
  }

  private applyResult(cur: CurrentTurn): void {
    if (this.current !== cur || cur.resultApplied) return;
    this.reveal(cur);
    cur.resultApplied = true;
    const s = this.session!;
    this.display({ type: 'turn.result', turnId: cur.id, results: cur.slots.map((x) => x.result) });
    let boardChanged = false;
    for (const x of cur.slots) {
      s.totals.scoutCount++;
      this.store.log(s.id, this.now(), 'scout', {
        turnId: cur.id,
        userId: x.card.userId,
        role: x.card.role,
        tier: x.card.tier,
        ovr: x.card.ovr,
        stats: x.card.stats,
        u: x.card.u,
        boosted: x.card.boosted,
        team: x.draft.team,
        outcome: x.draft.outcome,
      });
      if (this.updateTop3(x)) boardChanged = true;
      if (x.card.tier === 'legend') {
        const legend: LegendEntry = this.store.addLegend({
          userId: x.card.userId,
          name: x.player.name,
          avatarUrl: x.player.avatarUrl ?? null,
          role: x.card.role,
          stats: x.card.stats,
          ovr: x.card.ovr,
          team: x.draft.team,
          sessionId: s.id,
          createdAt: this.now(),
        });
        this.display({ type: 'legend.add', legend });
        this.note('legend', `LEGEND! ${x.player.name} OVR ${x.card.ovr} → ${this.drafter.name(x.draft.team)}`, { legendId: legend.id });
      }
    }
    if (boardChanged) this.emitLeaderboard();
    if (cur.doneReceived) this.finishTurn(cur, false);
    this.changed();
  }

  private updateTop3(x: TurnSlot): boolean {
    const s = this.session!;
    const e = { userId: x.card.userId, name: x.player.name, role: x.card.role, ovr: x.card.ovr, tier: x.card.tier, at: this.now() };
    const next = [...s.top3, e].sort((a, b) => b.ovr - a.ovr || a.at - b.at).slice(0, 3);
    const changed = next.includes(e);
    s.top3 = next;
    return changed;
  }

  /** Akhir durasi giliran: selesai, atau tunggu turn.done dari Unity (timeout dihitung dari turn.start). */
  private onTurnTimeline(cur: CurrentTurn): void {
    if (this.current !== cur) return;
    this.applyResult(cur);
    if (this.current !== cur) return;
    if (this.displayClients > 0 && !cur.doneReceived) {
      cur.waitingDone = true;
      const t = this.gc.config.turn;
      const timeoutMs = (t.doneTimeoutMs * cur.durationMs) / t.durationMs;
      const left = Math.max(0, timeoutMs - (this.now() - cur.startedAt));
      cur.timers.push(
        this.timer(() => {
          if (this.current !== cur) return;
          this.note('timeout', `turn.done #${cur.id} tidak datang, lanjut`, { turnId: cur.id });
          this.finishTurn(cur, true);
        }, left),
      );
      return;
    }
    this.finishTurn(cur, false);
  }

  /** Balasan Unity di akhir animasi giliran. */
  turnDone(turnId: number): void {
    const cur = this.current;
    if (!cur || cur.id !== turnId) return;
    cur.doneReceived = true;
    // Balasan sebelum hasil dikirim: hasil tetap dikirim dulu di timeline-nya, baru lanjut
    // (lihat applyResult). Setelah hasil keluar: lanjut sekarang.
    if (cur.resultApplied) this.finishTurn(cur, false);
  }

  private finishTurn(cur: CurrentTurn, timedOut: boolean, skipped = false): void {
    if (this.current !== cur) return;
    for (const h of cur.timers) this.clock.clearTimeout(h);
    this.current = null;
    this.history.push({
      id: cur.id,
      startedAt: cur.startedAt,
      endedAt: this.now(),
      skipped,
      timedOut,
      players: cur.slots.map((x) => ({ userId: x.card.userId, role: x.card.role, tier: x.card.tier, ovr: x.card.ovr, stats: x.card.stats })),
    });
    if (this.history.length > 5000) this.history.shift();
    if (this.session) this.store.updateSession(this.session.id, this.session.totals);
    this.kick();
    this.changed();
  }

  /** Hentikan giliran berjalan. Bila hasil belum keluar, slot role penonton dikembalikan. */
  private abortTurn(kickNext: boolean): void {
    const cur = this.current;
    if (!cur) return;
    if (!cur.resultApplied && this.session) {
      for (const x of cur.slots) this.viewerState(x.card.userId).used.delete(x.card.role);
    }
    this.display({ type: 'turn.skip', turnId: cur.id });
    this.note('skip', `Giliran #${cur.id} di-skip`, { turnId: cur.id });
    if (kickNext) this.finishTurn(cur, false, true);
    else {
      for (const h of cur.timers) this.clock.clearTimeout(h);
      this.current = null;
    }
  }

  // -------------------------------------------------------------------------
  // Operator
  // -------------------------------------------------------------------------

  pause(): void {
    this.paused = true;
    this.note('operator', 'Antrian di-pause');
    this.changed();
  }

  resume(): void {
    this.paused = false;
    this.note('operator', 'Antrian dilanjutkan');
    this.kick();
    this.changed();
  }

  skip(): boolean {
    if (!this.current) return false;
    this.abortTurn(true);
    return true;
  }

  removeEntry(id: string): boolean {
    const e = this.queue.remove(id);
    if (e) {
      this.note('operator', `${e.name} dihapus dari antrian`);
      this.emitQueue();
      this.changed();
    }
    return !!e;
  }

  moveEntryToTop(id: string): boolean {
    const e = this.queue.moveToTop(id);
    if (e) {
      this.note('operator', `${e.name} dipindah ke atas`);
      this.emitQueue();
      this.changed();
    }
    return !!e;
  }

  ban(user: string): string {
    const key = this.moderation.ban(user);
    // Buang entri antrian milik penonton yang di-ban.
    for (const e of this.queue.list()) if (this.moderation.isBanned(e.viewer)) this.queue.remove(e.id);
    this.note('operator', `@${key} di-ban`);
    this.emitQueue();
    this.changed();
    return key;
  }

  unban(user: string): void {
    this.moderation.unban(user);
    this.note('operator', `@${user} di-unban`);
    this.changed();
  }

  /**
   * Tombol "Reload kalimat": baca ulang lines.json dan cek audio tanpa restart dan tanpa memutus sesi.
   * File yang bukan JSON ditolak (kalimat lama tetap dipakai); entri rusak dibuang dan dilaporkan.
   * Unity menerima tabel kalimat baru lewat `lines.update`.
   */
  reloadLines(): { lines: number; warnings: string[]; added: number; removed: number } {
    const res = loadLines(this.gc.configDir, this.gc.config, this.gc.teams.map((t) => t.id), this.gc.audioChecked);
    if (!res.lines.length) {
      throw new Error(`lines.json tidak berisi kalimat valid (${res.check.invalid.slice(0, 3).join('; ') || 'kosong'}), kalimat lama tetap dipakai`);
    }
    const before = new Set(this.gc.lines.map((l) => l.id));
    const after = new Set(res.lines.map((l) => l.id));
    const added = [...after].filter((id) => !before.has(id)).length;
    const removed = [...before].filter((id) => !after.has(id)).length;
    this.gc.lines = res.lines;
    this.gc.warnings = res.warnings;
    this.selector.setLines(res.lines);
    this.display({ type: 'lines.update', lines: this.displayLines() });
    this.note('operator', `Kalimat dimuat ulang: ${res.lines.length} kalimat (+${added}/-${removed}), ${res.warnings.length} peringatan`, {
      lines: res.lines.length,
      added,
      removed,
      warnings: res.warnings,
    });
    this.changed();
    return { lines: res.lines.length, warnings: res.warnings, added, removed };
  }

  /** Tabel kalimat untuk Unity (bootstrap dan `lines.update`). */
  displayLines(): { id: string; category: string; text: string; audio: string }[] {
    return this.gc.lines.map((l) => ({ id: l.id, category: l.category, text: l.text, audio: l.audio }));
  }

  updateSettings(p: Partial<RuntimeSettings>): RuntimeSettings {
    if (p.giftBoostEnabled !== undefined) this.settings.giftBoostEnabled = !!p.giftBoostEnabled;
    if (p.allowSpicy !== undefined) this.settings.allowSpicy = !!p.allowSpicy;
    if (p.aliasesEnabled !== undefined) {
      this.settings.aliasesEnabled = !!p.aliasesEnabled;
      this.parser.aliasesEnabled = this.settings.aliasesEnabled;
    }
    if (p.energyThreshold !== undefined) {
      const n = Math.floor(Number(p.energyThreshold));
      if (!(n > 0)) throw new Error('energyThreshold harus > 0');
      this.settings.energyThreshold = n;
      this.emitEnergy(true);
    }
    if (p.turnDurationMs !== undefined) {
      const n = Math.floor(Number(p.turnDurationMs));
      if (!(n >= 5000 && n <= 120000)) throw new Error('turnDurationMs harus 5000–120000');
      this.settings.turnDurationMs = n;
    }
    let audio = false;
    for (const k of AUDIO_KEYS) {
      if (p[k] === undefined) continue;
      const n = Number(p[k]);
      if (!(n >= 0 && n <= 1)) throw new Error(`${k} harus 0–1`);
      this.settings[k] = Math.round(n * 100) / 100;
      audio = true;
    }
    if (audio) {
      this.store.setSetting('audio', { voiceVolume: this.settings.voiceVolume, sfxVolume: this.settings.sfxVolume, musicVolume: this.settings.musicVolume });
      this.display(this.audioMsg());
    }
    this.note('operator', `Konfigurasi diubah: ${JSON.stringify(p)}`);
    this.changed();
    return { ...this.settings };
  }

  // -------------------------------------------------------------------------
  // Energi dan event
  // -------------------------------------------------------------------------

  private addEnergy(n: number): void {
    this.energyLikes += n;
    if (this.energyLikes >= this.settings.energyThreshold) {
      this.energyLikes = 0;
      const pool = this.gc.config.events.energyPool.filter((e) => !this.activeEvents.has(e));
      if (pool.length) this.startEvent(pool[Math.floor(this.session!.rng() * pool.length)], 'energy');
      this.emitEnergy(true);
    } else this.emitEnergy(false);
  }

  startEvent(name: EventId, source: 'energy' | 'operator' = 'operator'): void {
    if (!this.session) throw new Error('Tidak ada sesi berjalan');
    const lineId = this.lineId([CATEGORY.eventStart(name)]);
    if (name === 'musimbaru') {
      this.session.top3 = [];
      this.display({ type: 'event.start', name, durationMs: null, lineId });
      this.emitLeaderboard();
      this.note('event', `Musim Baru (${source}): Top 3 direset`, { name, source });
      this.changed();
      return;
    }
    const durationMs = this.gc.config.events[name].durationMs;
    const existing = this.activeEvents.get(name);
    if (existing) this.clock.clearTimeout(existing.timer);
    const timer = this.timer(() => this.endEvent(name), durationMs);
    this.activeEvents.set(name, { endsAt: this.now() + durationMs, timer });
    this.display({ type: 'event.start', name, durationMs, lineId });
    this.note('event', `Event ${name} mulai (${source})`, { name, source, durationMs });
    if (name === 'double') this.kick();
    this.changed();
  }

  endEvent(name: EventId): void {
    const e = this.activeEvents.get(name);
    if (!e) return;
    this.clock.clearTimeout(e.timer);
    this.activeEvents.delete(name);
    this.display({ type: 'event.end', name, lineId: this.lineId([CATEGORY.eventEnd(name)]) });
    this.note('event', `Event ${name} selesai`, { name });
    this.changed();
  }

  // -------------------------------------------------------------------------
  // Pesan state
  // -------------------------------------------------------------------------

  private emitQueue(): void {
    this.display({ type: 'queue.update', length: this.queue.length, top: this.queue.view(this.gc.config.queue.topN) });
  }

  private emitLeaderboard(): void {
    this.display({ type: 'leaderboard.update', top3: this.top3() });
  }

  private emitEnergy(force: boolean): void {
    const p = this.energyPercent();
    if (!force && p === this.lastEnergyPercent) return;
    this.lastEnergyPercent = p;
    this.display({ type: 'energy.update', percent: p });
  }

  energyPercent(): number {
    return Math.min(100, Math.floor((this.energyLikes / this.settings.energyThreshold) * 100));
  }

  top3(): LeaderEntry[] {
    return (this.session?.top3 ?? []).map(({ at: _at, ...rest }) => rest);
  }

  legends(): LegendEntry[] {
    return this.store.recentLegends(this.gc.config.legend.wallSize);
  }

  private audioMsg(): ServerToDisplay {
    return { type: 'audio.volume', voice: this.settings.voiceVolume, sfx: this.settings.sfxVolume, music: this.settings.musicVolume };
  }

  /** Pesan awal untuk klien display yang baru tersambung. */
  displayHello(): ServerToDisplay[] {
    const msgs: ServerToDisplay[] = [];
    if (this.session) msgs.push({ type: 'session.start', sessionId: this.session.id });
    msgs.push({ type: 'queue.update', length: this.queue.length, top: this.queue.view(this.gc.config.queue.topN) });
    msgs.push({ type: 'leaderboard.update', top3: this.top3() });
    msgs.push({ type: 'energy.update', percent: this.energyPercent() });
    msgs.push(this.audioMsg());
    for (const [name, e] of this.activeEvents) {
      msgs.push({ type: 'event.start', name, durationMs: Math.max(0, e.endsAt - this.now()), lineId: null });
    }
    for (const legend of [...this.legends()].reverse()) msgs.push({ type: 'legend.add', legend });
    return msgs;
  }

  snapshot(): OperatorSnapshot {
    const now = this.now();
    while (this.chatTimes.length && now - this.chatTimes[0] > MINUTE) this.chatTimes.shift();
    while (this.coinTimes.length && now - this.coinTimes[0][0] > HOUR) this.coinTimes.shift();
    const cur = this.current;
    return {
      session: this.session ? { id: this.session.id, startedAt: this.session.startedAt } : null,
      paused: this.paused,
      turn: cur
        ? {
            id: cur.id,
            number: cur.number,
            startedAt: cur.startedAt,
            durationMs: cur.durationMs,
            players: cur.slots.map((x) => x.player),
            cards: cur.revealed ? cur.slots.map((x) => x.cardData) : null,
            results: cur.resultApplied ? cur.slots.map((x) => x.result) : null,
          }
        : null,
      queue: { length: this.queue.length, items: this.queue.operatorView(50) },
      top3: this.top3(),
      energy: { likes: this.energyLikes, threshold: this.settings.energyThreshold, percent: this.energyPercent() },
      activeEvents: [...this.activeEvents].map(([name, e]) => ({ name, endsAt: e.endsAt })),
      monitor: {
        tiktok: this.bridgeConnected ? 'connected' : 'disconnected',
        displayClients: this.displayClients,
        commentsPerMinute: this.chatTimes.length,
        coinsPerHour: this.coinTimes.reduce((a, [, c]) => a + c, 0),
        turnNumber: this.session?.turnNumber ?? 0,
        viewers: this.viewers,
        errors: this.errors,
        recent: [...this.recent].reverse(),
      },
      config: { ...this.settings },
      sim: { stormRate: 0, autoRate: 0 },
      legends: this.legends(),
      bans: this.moderation.list(),
      warnings: this.gc.warnings,
      teams: this.gc.teams.map((t) => ({ id: t.id, name: t.name, color: t.color, keyword: t.keyword, aliases: [...t.aliases] })),
      now,
    };
  }
}
