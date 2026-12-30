import { describe, expect, it } from 'vitest';
import { isStreakInProgress, mapChat, mapFollow, mapGift, mapLike, mapViewers, toViewer } from '../src/map.js';

const user = { id: '7001', displayId: 'budi_ml', nickname: 'Budi', avatarThumb: { urlList: ['https://p16.tiktokcdn.com/a.webp'] } };

describe('map TikTok → InboundEvent', () => {
  it('viewer: userId stabil, uniqueId = @username, nickname, avatar', () => {
    expect(toViewer(user)).toEqual({ userId: '7001', uniqueId: 'budi_ml', nickname: 'Budi', avatarUrl: 'https://p16.tiktokcdn.com/a.webp' });
    expect(toViewer({ id: '5', uniqueId: '@lama' })).toEqual({ userId: '5', uniqueId: 'lama', nickname: 'lama' });
    expect(toViewer({ id: '' })).toBeNull();
    expect(toViewer({ id: '0' })).toBeNull();
    expect(toViewer(undefined)).toBeNull();
  });

  it('chat', () => {
    expect(mapChat({ user, content: '  !mid ke ONIC ' })).toEqual({ kind: 'chat', viewer: toViewer(user), text: '!mid ke ONIC' });
    expect(mapChat({ user, content: '   ' })).toBeNull();
    expect(mapChat({ content: 'tanpa user' })).toBeNull();
  });

  it('gift biasa: harga × jumlah', () => {
    expect(mapGift({ user, repeatCount: 1, repeatEnd: 0, gift: { name: 'Mawar', diamondCount: 1, type: 2 } })).toEqual({
      kind: 'gift',
      viewer: toViewer(user),
      coins: 1,
      giftName: 'Mawar',
    });
  });

  it('gift combo: hanya event terakhir yang dihitung (tidak dobel)', () => {
    const base = { user, gift: { name: 'Rose', diamondCount: 1, type: 1 } };
    const streak = [1, 2, 3, 4, 5].map((n) => ({ ...base, repeatCount: n, repeatEnd: 0 }));
    for (const g of streak) {
      expect(isStreakInProgress(g)).toBe(true);
      expect(mapGift(g)).toBeNull();
    }
    expect(mapGift({ ...base, repeatCount: 5, repeatEnd: 1 })).toMatchObject({ kind: 'gift', coins: 5 });
  });

  it('gift memakai extendedGiftInfo bila data gift kosong', () => {
    expect(mapGift({ user, giftId: 5655, repeatCount: 2, repeatEnd: 1, extendedGiftInfo: { name: 'Galaxy', diamond_count: 1000, type: 2 } })).toMatchObject({
      coins: 2000,
      giftName: 'Galaxy',
    });
    expect(mapGift({ user, giftId: 1, repeatCount: 1, repeatEnd: 1 })).toBeNull();
  });

  it('like, follow, penonton', () => {
    expect(mapLike({ user, count: 15 })).toEqual({ kind: 'like', viewer: toViewer(user), count: 15 });
    expect(mapLike({ user, count: 0 })).toBeNull();
    expect(mapFollow({ user })).toEqual({ kind: 'follow', viewer: toViewer(user) });
    expect(mapViewers({ total: '128' })).toEqual({ kind: 'viewers', count: 128 });
    expect(mapViewers({ totalUser: 40 })).toEqual({ kind: 'viewers', count: 40 });
    expect(mapViewers({})).toBeNull();
  });
});
