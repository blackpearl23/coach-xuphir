// Ubah event tiktok-live-connector menjadi InboundEvent (format internal Game Server).
// Fungsi murni tanpa koneksi: diuji di test/map.test.ts.
import type { InboundEvent, Viewer } from '@xuphir/shared';

/** Bagian User TikTok yang dipakai (proto `User` dari tiktok-live-proto). */
export interface TikTokUser {
  id?: string;
  /** @username (yang tampil di profil). */
  displayId?: string;
  /** Nama lama untuk username di sebagian versi protokol. */
  uniqueId?: string;
  nickname?: string;
  avatarThumb?: { urlList?: string[] } | undefined;
}

export interface TikTokChat {
  user?: TikTokUser;
  content?: string;
}

export interface TikTokGift {
  user?: TikTokUser;
  giftId?: string | number;
  repeatCount?: number;
  /** 1 = combo/streak selesai. */
  repeatEnd?: number;
  groupId?: string;
  gift?: { name?: string; diamondCount?: number; type?: number; combo?: boolean };
  extendedGiftInfo?: { name?: string; diamond_count?: number; type?: number };
}

export interface TikTokLike {
  user?: TikTokUser;
  count?: number;
}

export interface TikTokSocial {
  user?: TikTokUser;
}

export interface TikTokRoomUser {
  total?: string | number;
  totalUser?: string | number;
}

export function toViewer(u: TikTokUser | undefined): Viewer | null {
  if (!u) return null;
  const userId = String(u.id ?? '').trim();
  if (!userId || userId === '0') return null;
  const uniqueId = String(u.displayId || u.uniqueId || userId).replace(/^@/, '');
  const nickname = (u.nickname ?? '').trim() || uniqueId;
  const avatarUrl = u.avatarThumb?.urlList?.find((x) => typeof x === 'string' && x.startsWith('http'));
  return avatarUrl ? { userId, uniqueId, nickname, avatarUrl } : { userId, uniqueId, nickname };
}

export function mapChat(m: TikTokChat): InboundEvent | null {
  const viewer = toViewer(m.user);
  const text = (m.content ?? '').trim();
  if (!viewer || !text) return null;
  return { kind: 'chat', viewer, text };
}

/** Gift yang bisa di-combo (type 1): TikTok mengirim event tiap tambahan; hanya yang terakhir (repeatEnd) dihitung. */
export function isStreakInProgress(m: TikTokGift): boolean {
  const type = m.gift?.type ?? m.extendedGiftInfo?.type;
  return type === 1 && !m.repeatEnd;
}

/** Satu gift (atau satu combo selesai) → koin = harga per gift × jumlah. Combo yang masih berjalan → null. */
export function mapGift(m: TikTokGift): InboundEvent | null {
  const viewer = toViewer(m.user);
  if (!viewer || isStreakInProgress(m)) return null;
  const each = m.gift?.diamondCount ?? m.extendedGiftInfo?.diamond_count ?? 0;
  const count = Math.max(1, Math.floor(m.repeatCount ?? 1));
  const coins = Math.max(0, Math.floor(each)) * count;
  if (!coins) return null;
  const giftName = m.gift?.name || m.extendedGiftInfo?.name || (m.giftId != null ? `gift ${m.giftId}` : undefined);
  return giftName ? { kind: 'gift', viewer, coins, giftName } : { kind: 'gift', viewer, coins };
}

export function mapLike(m: TikTokLike): InboundEvent | null {
  const viewer = toViewer(m.user);
  const count = Math.floor(m.count ?? 0);
  if (!viewer || count <= 0) return null;
  return { kind: 'like', viewer, count };
}

export function mapFollow(m: TikTokSocial): InboundEvent | null {
  const viewer = toViewer(m.user);
  return viewer ? { kind: 'follow', viewer } : null;
}

export function mapViewers(m: TikTokRoomUser): InboundEvent | null {
  const n = Number(m.total ?? m.totalUser ?? NaN);
  if (!Number.isFinite(n) || n < 0) return null;
  return { kind: 'viewers', count: Math.floor(n) };
}
