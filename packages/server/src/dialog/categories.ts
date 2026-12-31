import { EVENT_IDS, ROLES, STATS, TIER_IDS } from '@xuphir/shared';

/**
 * Semua kategori lines.json yang dipakai Dialog Engine, dengan momen pemakaiannya. Satu sumber untuk
 * game.ts (lewat {@link CATEGORY}) dan `npm run check:lines` (laporan kategori yang tidak dipakai).
 * Test memastikan setiap kategori yang diminta game saat simulasi ada di daftar ini.
 */
export const CATEGORY = {
  intro: (role: string) => `intro.${role}`,
  introScout: 'intro.scout',
  react: (tier: string) => `react.${tier}`,
  statHigh: (stat: string) => `stat.high.${stat}`,
  statLow: (stat: string) => `stat.low.${stat}`,
  team: (team: string) => `team.${team}`,
  teamReject: (team: string) => `team.${team}.reject`,
  rival: 'rival',
  giftSmall: 'gift.small',
  giftBig: 'gift.big',
  idle: 'idle',
  limit: 'limit',
  eventStart: (e: string) => `event.${e}.start`,
  eventEnd: (e: string) => `event.${e}.end`,
  /** Diputar saat sesi/musim ditutup (Akhiri sesi di Operator Panel). */
  seasonEnd: 'event.musimbaru.end',
} as const;

/**
 * Kategori Mode Orang Dalam: sudah dikenali Dialog Engine (bisa dipilih), tetapi pemicunya belum ada.
 * Logika pemicu dikerjakan terpisah.
 */
export const ORANG_DALAM_CATEGORIES = ['mode.orang.dalam.naik', 'mode.orang.dalam.high', 'mode.orang.dalam.draft'] as const;

/** Kategori yang dipakai kode → momen pemakaiannya. */
export function usedCategories(teamIds: readonly string[]): Map<string, string> {
  const m = new Map<string, string>();
  for (const r of ROLES) m.set(CATEGORY.intro(r), `intro giliran role ${r}`);
  m.set(CATEGORY.introScout, 'intro giliran all/scout');
  for (const t of TIER_IDS) m.set(CATEGORY.react(t), `reaksi kartu tier ${t}`);
  for (const s of STATS) {
    m.set(CATEGORY.statHigh(s), `komentar stat ${s} tinggi`);
    m.set(CATEGORY.statLow(s), `komentar stat ${s} rendah`);
  }
  for (const t of teamIds) {
    m.set(CATEGORY.team(t), `hasil draft ke ${t}`);
    m.set(CATEGORY.teamReject(t), `${t} menolak tim incaran`);
  }
  m.set(CATEGORY.rival, 'rival berebut');
  m.set(CATEGORY.giftSmall, 'terima kasih gift kecil');
  m.set(CATEGORY.giftBig, 'terima kasih gift besar');
  m.set(CATEGORY.idle, 'antrian kosong');
  m.set(CATEGORY.limit, 'penonton kehabisan slot role');
  for (const e of EVENT_IDS) {
    m.set(CATEGORY.eventStart(e), `event ${e} mulai`);
    if (e !== 'musimbaru') m.set(CATEGORY.eventEnd(e), `event ${e} selesai`);
  }
  m.set(CATEGORY.seasonEnd, 'sesi/musim ditutup (Akhiri sesi)');
  for (const c of ORANG_DALAM_CATEGORIES) m.set(c, 'Mode Orang Dalam (terdaftar, pemicu belum dibuat)');
  return m;
}
