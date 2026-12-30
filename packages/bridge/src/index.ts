// Event Bridge TikTok LIVE → Game Server.
//
//   npm run bridge -- --user <username_tiktok>
//
// Tersambung ke LIVE lewat tiktok-live-connector (tidak resmi), mengubah chat/gift/like/follow/penonton menjadi
// InboundEvent, lalu mengirimnya ke ws://127.0.0.1:7420/ws/bridge. Logika game tetap di Game Server.
import {
  ControlEvent,
  SignatureRateLimitError,
  TikTokLiveConnection,
  UserOfflineError,
  WebcastEvent,
} from 'tiktok-live-connector';
import type { InboundEvent } from '@xuphir/shared';
import { ServerLink } from './link.js';
import { mapChat, mapFollow, mapGift, mapLike, mapViewers } from './map.js';
import { parseArgs, USAGE } from './options.js';

const opts = parseArgs(process.argv.slice(2), process.env);
if (opts.help || !opts.user) {
  console.log(USAGE);
  process.exit(opts.help ? 0 : 1);
}

const stamp = () => new Date().toLocaleTimeString('id-ID', { hour12: false });
const log = (msg: string) => console.log(`[bridge ${stamp()}] ${msg}`);

const link = opts.dryRun ? null : new ServerLink({ url: opts.server, log });
const counts: Record<InboundEvent['kind'], number> = { chat: 0, gift: 0, like: 0, follow: 0, viewers: 0 };

function forward(ev: InboundEvent | null): void {
  if (!ev) return;
  counts[ev.kind]++;
  if (opts.dryRun || opts.verbose) {
    if (ev.kind === 'viewers') log(`penonton ${ev.count}`);
    else if (ev.kind === 'chat') log(`chat @${ev.viewer.uniqueId}: ${ev.text}`);
    else if (ev.kind === 'gift') log(`gift @${ev.viewer.uniqueId}: ${ev.coins} koin (${ev.giftName ?? '?'})`);
    else if (ev.kind === 'like') log(`like @${ev.viewer.uniqueId} ×${ev.count}`);
    else log(`follow @${ev.viewer.uniqueId}`);
  }
  link?.send(ev);
}

const tiktok = new TikTokLiveConnection(opts.user, {
  ...(opts.apiKey ? { apiKey: opts.apiKey } : {}),
  enableExtendedGiftInfo: true,
  // Pesan awal (chat lama sebelum bridge tersambung) tidak diteruskan: bisa memicu request basi.
  processInitialData: false,
});

tiktok.on(WebcastEvent.CHAT, (m) => forward(mapChat(m)));
tiktok.on(WebcastEvent.GIFT, (m) => forward(mapGift(m as Parameters<typeof mapGift>[0])));
tiktok.on(WebcastEvent.LIKE, (m) => forward(mapLike(m)));
tiktok.on(WebcastEvent.FOLLOW, (m) => forward(mapFollow(m)));
tiktok.on(WebcastEvent.ROOM_USER, (m) => forward(mapViewers(m)));

let stopping = false;
let retry: NodeJS.Timeout | null = null;
let failures = 0;

function scheduleConnect(ms: number, why: string): void {
  if (stopping || retry) return;
  log(`${why}; coba lagi ${Math.round(ms / 1000)} dtk`);
  retry = setTimeout(() => {
    retry = null;
    void connect();
  }, ms);
}

async function connect(): Promise<void> {
  if (stopping) return;
  try {
    const state = await tiktok.connect();
    failures = 0;
    log(`TikTok LIVE @${opts.user} tersambung (room ${state.roomId})`);
    link?.setTikTokConnected(true);
  } catch (e) {
    link?.setTikTokConnected(false);
    failures++;
    if (e instanceof UserOfflineError) return scheduleConnect(30_000, `@${opts.user} sedang tidak LIVE`);
    if (e instanceof SignatureRateLimitError) return scheduleConnect(60_000, 'batas sign server tercapai (isi EULER_API_KEY untuk kuota lebih besar)');
    const msg = e instanceof Error ? e.message : String(e);
    scheduleConnect(Math.min(60_000, 5_000 * failures), `gagal tersambung ke TikTok: ${msg}`);
  }
}

tiktok.on(ControlEvent.DISCONNECTED, ({ code, reason }) => {
  link?.setTikTokConnected(false);
  if (!stopping) scheduleConnect(5_000, `TikTok putus (${code}${reason ? ` ${reason}` : ''})`);
});
tiktok.on(WebcastEvent.STREAM_END, () => {
  link?.setTikTokConnected(false);
  scheduleConnect(30_000, 'LIVE selesai');
});
tiktok.on(ControlEvent.ERROR, (e) => log(`TikTok error: ${e?.message ?? e}`));

const report = setInterval(() => {
  const server = link ? `server ${link.connected ? 'ok' : 'putus'}, tertahan ${link.queued}, dibuang ${link.dropped}` : 'dry-run';
  log(`1 mnt: chat ${counts.chat}, gift ${counts.gift}, like ${counts.like}, follow ${counts.follow}; ${server}`);
  for (const k of Object.keys(counts) as (keyof typeof counts)[]) counts[k] = 0;
}, 60_000);

async function shutdown(): Promise<void> {
  if (stopping) return;
  stopping = true;
  clearInterval(report);
  if (retry) clearTimeout(retry);
  log('berhenti');
  try {
    await tiktok.disconnect();
  } catch {
    /* sudah putus */
  }
  await link?.stop();
  process.exit(0);
}
process.on('SIGINT', () => void shutdown());
process.on('SIGTERM', () => void shutdown());

log(`@${opts.user} → ${opts.dryRun ? 'dry-run (hanya ditampilkan, tidak dikirim)' : opts.server}`);
link?.start();
void connect();
