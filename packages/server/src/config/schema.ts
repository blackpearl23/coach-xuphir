import { z } from 'zod';
import { EVENT_IDS, ROLES, STATS, TIER_IDS } from '@xuphir/shared';

const tierId = z.enum(TIER_IDS);
const statId = z.enum(STATS);
const eventId = z.enum(EVENT_IDS);

const statWeights = z.object(Object.fromEntries(STATS.map((s) => [s, z.number().int().min(0)])) as Record<
  (typeof STATS)[number],
  z.ZodNumber
>);

export const configSchema = z.object({
  server: z.object({
    host: z.string(),
    port: z.number().int(),
    dbPath: z.string(),
    audioBase: z.string(),
  }),
  turn: z.object({
    durationMs: z.number().int().positive(),
    introAtMs: z.number().int().nonnegative(),
    revealAtMs: z.number().int().nonnegative(),
    resultAtMs: z.number().int().nonnegative(),
    doneTimeoutMs: z.number().int().positive(),
    idleMinMs: z.number().int().positive(),
    idleMaxMs: z.number().int().positive(),
  }),
  queue: z.object({ p0ExpiryMs: z.number().int().positive(), topN: z.number().int().positive() }),
  card: z.object({
    jitter: z.number().min(0).max(0.5),
    statNoise: z.number().min(0),
    profileStrength: z.number().min(0),
    statMin: z.number().int(),
    statMax: z.number().int(),
    highStatLine: z.number().int(),
    lowStatLine: z.number().int(),
    tiers: z
      .array(
        z.object({
          id: tierId,
          label: z.string(),
          chance: z.number().positive(),
          ovrMin: z.number().int(),
          ovrMax: z.number().int(),
        }),
      )
      .length(TIER_IDS.length),
    weights: z.object(Object.fromEntries(ROLES.map((r) => [r, statWeights])) as Record<
      (typeof ROLES)[number],
      typeof statWeights
    >),
  }),
  draft: z.object({
    risingTrialChance: z.number().min(0).max(1),
    legendTargetWinChance: z.number().min(0).max(1),
    legendBiddersMin: z.number().int().min(2),
    legendBiddersMax: z.number().int().min(2),
    gifterCoins: z.number().nonnegative(),
    gifterLikes: z.number().nonnegative(),
  }),
  gift: z.object({ giftBoostEnabled: z.boolean(), thanksMinIntervalMs: z.number().int().nonnegative() }),
  energy: z.object({ threshold: z.number().int().positive() }),
  /** Volume grup AudioMixer di Unity (0..1, dikalikan dengan level dasar mixer). Diubah lewat Operator Panel. */
  audio: z
    .object({ voiceVolume: z.number().min(0).max(1), sfxVolume: z.number().min(0).max(1), musicVolume: z.number().min(0).max(1) })
    .default({ voiceVolume: 1, sfxVolume: 1, musicVolume: 1 }),
  /** Tampilan ruangan di Unity (dikirim lewat /api/display/bootstrap, tidak memengaruhi logika game). */
  room: z.object({ bannerSway: z.boolean().default(true) }).default({ bannerSway: true }),
  /** Saklar darurat alias tim di parser komentar (nilai awal; bisa diubah dari Operator Panel). */
  aliases: z.object({ enabled: z.boolean().default(true) }).default({ enabled: true }),
  events: z.object({
    happyhour: z.object({ durationMs: z.number().int().positive(), eventBoost: z.number().min(0).max(0.2) }),
    ngamuk: z.object({ durationMs: z.number().int().positive() }),
    draftday: z.object({ durationMs: z.number().int().positive() }),
    double: z.object({ durationMs: z.number().int().positive() }),
    energyPool: z.array(eventId.exclude(['musimbaru'])).min(1),
  }),
  dialog: z.object({
    allowSpicy: z.boolean(),
    limitTauntChance: z.number().min(0).max(1),
    limitTauntPerUserMs: z.number().int().nonnegative(),
    /**
     * Kalimat khusus Mode Orang Dalam: id → kategori tujuan. Kalimat ini dikeluarkan dari kategori aslinya di
     * lines.json (tidak pernah dipilih di pool biasa) dan hanya dipilih lewat kategori tujuan. Teksnya tidak diubah.
     */
    orangDalamOnly: z.record(z.string(), z.string()).default({}),
  }),
  legend: z.object({ wallSize: z.number().int().positive() }),
  moderation: z.object({ badwordsFile: z.string(), maskChar: z.string().length(1) }),
  monitor: z.object({ recentEvents: z.number().int().positive() }),
});

export const teamBonusSchema = z.discriminatedUnion('type', [
  z.object({ type: z.literal('gifter'), multiplier: z.number().positive() }),
  z.object({
    type: z.literal('statHigh'),
    stats: z.array(statId).min(1),
    threshold: z.number(),
    multiplier: z.number().positive(),
    tiers: z.array(tierId).optional(),
  }),
  z.object({ type: z.literal('scoutRole'), multiplier: z.number().positive() }),
]);

export const teamSchema = z.object({
  id: z.string().regex(/^[a-z0-9]+$/),
  name: z.string(),
  keyword: z.string().regex(/^[\p{L}\p{N}]+$/u),
  /**
   * Alias yang juga dibaca dari komentar (singkatan/nama panjang). Hanya untuk input: yang tampil ke penonton
   * selalu `name`. Satu kata tanpa spasi; varian berspasi ("alter ego") dicocokkan otomatis oleh parser.
   */
  aliases: z.array(z.string().regex(/^[\p{L}\p{N}]+$/u)).default([]),
  identity: z.string(),
  color: z.string(),
  logo: z.string().nullable(),
  /** Nomor plakat Draft Board di ruangan Unity (1..9). Hanya tampilan, tidak dipakai logika draft. */
  plaque: z.number().int().min(1).max(9).optional(),
  rival: z.string(),
  minTierForTarget: tierId,
  tierWeights: z.object({
    prospect: z.number().min(0),
    rising: z.number().min(0),
    pro: z.number().min(0),
    mpl: z.number().min(0),
    legend: z.number().min(0),
  }),
  bonuses: z.array(teamBonusSchema),
});
export const teamsFileSchema = z.object({ teams: z.array(teamSchema).min(2) });

export const giftsSchema = z.object({
  smallMinCoins: z.number().int().positive(),
  bigMinCoins: z.number().int().positive(),
  maxBoost: z.number().min(0).max(0.05),
  boostTable: z.array(z.object({ minCoins: z.number().int().positive(), boost: z.number().min(0) })),
  fx: z.array(z.object({ minCoins: z.number().int().positive(), size: z.enum(['small', 'medium', 'big']) })).min(1),
});

export const keywordsSchema = z.object({
  roles: z.object(Object.fromEntries(ROLES.map((r) => [r, z.array(z.string()).min(1)])) as Record<
    (typeof ROLES)[number],
    z.ZodArray<z.ZodString>
  >),
  scout: z.array(z.string()).min(1),
});

export const lineSchema = z.object({
  id: z.string(),
  category: z.string(),
  text: z.string(),
  audio: z.string(),
  weight: z.number().positive(),
  cooldownTurns: z.number().int().nonnegative(),
  mode: z.enum(['aman', 'pedas']),
});
export const linesSchema = z.array(lineSchema);

export type Config = z.infer<typeof configSchema>;
export type Team = z.infer<typeof teamSchema>;
export type TeamBonus = z.infer<typeof teamBonusSchema>;
export type GiftsConfig = z.infer<typeof giftsSchema>;
export type KeywordsConfig = z.infer<typeof keywordsSchema>;
export type Line = z.infer<typeof lineSchema>;

export interface GameConfig {
  config: Config;
  teams: Team[];
  gifts: GiftsConfig;
  keywords: KeywordsConfig;
  lines: Line[];
  badwords: string[];
  /** Peringatan non-fatal (misal bank kalimat kurang dari jumlah minimal PRD). */
  warnings: string[];
  rootDir: string;
  configDir: string;
  /** File audio kalimat dicek saat load (false di test). Tombol "Reload kalimat" mengikuti nilai ini. */
  audioChecked: boolean;
}
