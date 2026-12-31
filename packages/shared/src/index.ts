// Tipe dan protokol bersama: Game Server, Operator Panel, dan (nanti) Event Bridge / Unity.

export const ROLES = ['jungle', 'roam', 'gold', 'exp', 'mid'] as const;
export type Role = (typeof ROLES)[number];
/** Role yang diminta penonton. `scout` = diundi dari slot role yang tersisa. */
export type RequestedRole = Role | 'scout';

export const ROLE_LABELS: Record<Role, string> = {
  jungle: 'Jungler',
  roam: 'Roamer',
  gold: 'Gold Lane',
  exp: 'EXP Lane',
  mid: 'Mid Lane',
};

export const STATS = ['mekanik', 'makro', 'rotasi', 'teamfight', 'mental', 'heropool'] as const;
export type StatId = (typeof STATS)[number];
export const STAT_LABELS: Record<StatId, string> = {
  mekanik: 'Mekanik',
  makro: 'Makro',
  rotasi: 'Rotasi',
  teamfight: 'Teamfight',
  mental: 'Mental',
  heropool: 'Hero Pool',
};
export type Stats = Record<StatId, number>;

/** Urutan dari terendah ke tertinggi. Id sama dengan slug kategori `react.<tier>` di lines.json. */
export const TIER_IDS = ['darksystem', 'rookie', 'prospect', 'rising', 'pro', 'mpl', 'legend'] as const;
export type TierId = (typeof TIER_IDS)[number];

export const EVENT_IDS = ['happyhour', 'ngamuk', 'draftday', 'double', 'musimbaru'] as const;
export type EventId = (typeof EVENT_IDS)[number];
export const EVENT_LABELS: Record<EventId, string> = {
  happyhour: 'Happy Hour Legend',
  ngamuk: 'Coach Ngamuk',
  draftday: 'Draft Day',
  double: 'Double Scout',
  musimbaru: 'Musim Baru',
};

/** 2 = Langsung (gift besar), 1 = Priority (gift kecil), 0 = Normal (komentar). */
export type QueueLane = 0 | 1 | 2;

export interface Viewer {
  /** userId TikTok (stabil). Dipakai untuk hash kartu. */
  userId: string;
  /** username (@...), bisa berubah. */
  uniqueId: string;
  nickname: string;
  avatarUrl?: string;
}

// ---------------------------------------------------------------------------
// Event masuk (dari Event Bridge atau simulator), format internal ternormalisasi
// ---------------------------------------------------------------------------

export type InboundEvent =
  | { kind: 'chat'; viewer: Viewer; text: string }
  | { kind: 'gift'; viewer: Viewer; coins: number; giftName?: string }
  | { kind: 'like'; viewer: Viewer; count: number }
  | { kind: 'follow'; viewer: Viewer }
  | { kind: 'viewers'; count: number };

// ---------------------------------------------------------------------------
// Pesan WebSocket server -> Unity (display)
// ---------------------------------------------------------------------------

export type DraftOutcome = 'poke' | 'fail' | 'academy' | 'trial' | 'bench' | 'starter' | 'bidding';

export interface TurnPlayer {
  /** 0 = kiri/tunggal, 1 = kanan (Double Scout). */
  slot: number;
  userId: string;
  name: string;
  avatarUrl?: string;
  role: Role;
  requestedRole: RequestedRole;
  lane: QueueLane;
  introLineId: string | null;
}

export interface CardData {
  slot: number;
  userId: string;
  role: Role;
  stats: Stats;
  ovr: number;
  tier: TierId;
  signature: { stat: StatId; value: number; label: string };
  boosted: boolean;
  giftBoost: number;
  eventBoost: number;
  /** stat.high.* atau stat.low.* (bila ada stat >= 90 / <= 40). */
  statLineId: string | null;
}

export interface TurnResultData {
  slot: number;
  userId: string;
  outcome: DraftOutcome;
  team: string | null;
  /** Untuk Legend (bidding war) atau Draft Day: semua tim yang berebut, termasuk pemenang. */
  contenders: string[];
  text: string;
  targetTeam: string | null;
  targetRejected: boolean;
  reactLineId: string | null;
  teamLineId: string | null;
  rejectLineId: string | null;
  rivalLineId: string | null;
}

export interface QueueItemView {
  id: string;
  userId: string;
  name: string;
  role: RequestedRole;
  team: string | null;
  lane: QueueLane;
  /**
   * Khusus Operator Panel: teks alias yang terbaca (mis. "btr") bila tim incaran dikenali lewat alias.
   * Tidak pernah ada di `queue.update` untuk Unity.
   */
  teamAlias?: string;
}

export interface LeaderEntry {
  userId: string;
  name: string;
  role: Role;
  ovr: number;
  tier: TierId;
}

export interface LegendEntry {
  id: number;
  userId: string;
  name: string;
  avatarUrl: string | null;
  role: Role;
  stats: Stats;
  ovr: number;
  team: string | null;
  sessionId: string;
  createdAt: number;
}

export type ServerToDisplay =
  | { type: 'turn.start'; turnId: number; split: boolean; durationMs: number; players: TurnPlayer[] }
  | { type: 'card.reveal'; turnId: number; cards: CardData[] }
  | { type: 'turn.result'; turnId: number; results: TurnResultData[] }
  /** Operator men-skip giliran: Unity menghentikan giliran ini. */
  | { type: 'turn.skip'; turnId: number }
  | { type: 'queue.update'; length: number; top: QueueItemView[] }
  | { type: 'leaderboard.update'; top3: LeaderEntry[] }
  | { type: 'legend.add'; legend: LegendEntry }
  | { type: 'energy.update'; percent: number }
  | { type: 'event.start'; name: EventId; durationMs: number | null; lineId: string | null }
  | { type: 'event.end'; name: EventId; lineId: string | null }
  | { type: 'fx.gift'; name: string; coins: number; size: 'small' | 'medium' | 'big' }
  /** `season` = Coach pamit saat sesi/musim ditutup (event.musimbaru.end). */
  | { type: 'coach.say'; lineId: string; reason: 'idle' | 'gift' | 'limit' | 'season' }
  /** Tabel kalimat baru setelah "Reload kalimat" di Operator Panel (sama dengan `lines` di bootstrap). */
  | { type: 'lines.update'; lines: { id: string; category: string; text: string; audio: string }[] }
  /** Volume grup mixer Unity (0..1) dari Operator Panel; juga dikirim saat display tersambung. */
  | { type: 'audio.volume'; voice: number; sfx: number; music: number }
  | { type: 'session.start'; sessionId: string }
  | { type: 'session.end'; sessionId: string };

export type DisplayToServer = { type: 'turn.done'; turnId: number };

// ---------------------------------------------------------------------------
// Operator
// ---------------------------------------------------------------------------

export interface LogItem {
  t: number;
  type: string;
  summary: string;
}

export interface OperatorSnapshot {
  session: { id: string; startedAt: number } | null;
  paused: boolean;
  turn: {
    id: number;
    number: number;
    startedAt: number;
    durationMs: number;
    players: TurnPlayer[];
    /** Terisi setelah card.reveal. */
    cards: CardData[] | null;
    /** Terisi setelah turn.result. */
    results: TurnResultData[] | null;
  } | null;
  queue: { length: number; items: QueueItemView[] };
  top3: LeaderEntry[];
  energy: { likes: number; threshold: number; percent: number };
  activeEvents: { name: EventId; endsAt: number | null }[];
  monitor: {
    tiktok: 'connected' | 'disconnected';
    displayClients: number;
    commentsPerMinute: number;
    coinsPerHour: number;
    turnNumber: number;
    viewers: number;
    errors: number;
    recent: LogItem[];
  };
  config: {
    giftBoostEnabled: boolean;
    energyThreshold: number;
    turnDurationMs: number;
    allowSpicy: boolean;
    voiceVolume: number;
    sfxVolume: number;
    musicVolume: number;
    /** Saklar darurat alias tim (`aliases.enabled` di config.yaml). */
    aliasesEnabled: boolean;
  };
  sim: { stormRate: number; autoRate: number };
  legends: LegendEntry[];
  bans: string[];
  warnings: string[];
  /** `keyword` dan `aliases` hanya untuk operator (read-only), tidak dikirim ke Unity. */
  teams: { id: string; name: string; color: string; keyword: string; aliases: string[] }[];
  now: number;
}
