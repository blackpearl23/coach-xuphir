// Membuat fixture protokol untuk test Unity: satu contoh nyata dari setiap tipe pesan display
// yang dikirim Game Server, ditambah giliran Double Scout dan kartu Legend.
//
//   npm run fixture:display -w @xuphir/server
//
// Hasil: unity/Assets/CoachXuphir/Tests/Editor/Fixtures/display-messages.json
import fs from 'node:fs';
import path from 'node:path';
import type { ServerToDisplay, Viewer } from '@xuphir/shared';
import { loadConfig, ROOT_DIR } from '../src/config/loader.js';
import { Store } from '../src/db/store.js';
import { Game } from '../src/game.js';
import { VirtualClock } from '../src/core/clock.js';

const OUT = path.join(ROOT_DIR, 'unity/Assets/CoachXuphir/Tests/Editor/Fixtures/display-messages.json');

const gc = loadConfig({ checkAudio: false, overrides: { gift: { giftBoostEnabled: true }, dialog: { limitTauntChance: 1 } } });
const clock = new VirtualClock();
const store = new Store(':memory:');
const game = new Game({ gc, store, clock, seed: 'fixture', newSessionId: () => 'fixture-session' });
const sent: ServerToDisplay[] = [];
game.on('display', (m: ServerToDisplay) => sent.push(m));
game.on('error', (e) => {
  throw e;
});

const v = (id: string, extra: Partial<Viewer> = {}): Viewer => ({ userId: `uid-${id}`, uniqueId: id, nickname: `Pemain ${id}`, ...extra });
const chat = (viewer: Viewer, text: string) => game.ingest({ kind: 'chat', viewer, text });
const turns = (n: number) => clock.advance(gc.config.turn.durationMs * n + 50);

game.startSession();
chat(v('budi', { avatarUrl: 'https://example.invalid/budi.jpg' }), 'jungle epos');
turns(1);
// Gift kecil dan besar (fx.gift + coach.say gift + antrean berprioritas).
chat(v('sari'), 'mid');
game.ingest({ kind: 'gift', viewer: v('sari'), coins: 5 });
game.ingest({ kind: 'gift', viewer: v('raja'), coins: 199 });
turns(2);
// Limit: 5 role habis lalu minta lagi.
for (const role of ['jungle', 'roam', 'gold', 'exp', 'mid']) {
  chat(v('rakus'), role);
  turns(1);
}
clock.advance(30_000);
chat(v('rakus'), 'scout');
// Skip giliran yang sedang berjalan.
chat(v('skipme'), 'gold');
clock.advance(3_000);
game.skip();
clock.advance(1_000);
// Operator menggeser slider volume SFX.
game.updateSettings({ sfxVolume: 0.6 });
// Bar energi penuh -> event acak; event manual; Double Scout (split).
game.ingest({ kind: 'like', viewer: v('fans'), count: gc.config.energy.threshold });
game.startEvent('double', 'operator');
chat(v('pengisi'), 'mid');
chat(v('kiri'), 'exp');
chat(v('kanan'), 'roam');
turns(2);
game.endEvent('double');
game.startEvent('musimbaru', 'operator');
// Cari kartu Legend (3%): banyak penonton berbeda.
for (let i = 0; i < 400 && !sent.some((m) => m.type === 'legend.add'); i++) {
  chat(v(`calon${i}`), 'scout');
  turns(1);
}
// Antrean kosong -> idle filler.
clock.advance(60_000);
// Operator menekan "Reload kalimat" (lines.update), lalu Akhiri sesi (coach.say season).
game.reloadLines();
game.endSession();

const byType = new Map<string, ServerToDisplay>();
for (const m of sent) if (!byType.has(m.type)) byType.set(m.type, m);
const split = sent.find((m) => m.type === 'turn.start' && m.split);
const legendTurn = (() => {
  const legend = sent.find((m) => m.type === 'legend.add');
  if (!legend || legend.type !== 'legend.add') return [];
  const reveal = sent.find((m) => m.type === 'card.reveal' && m.cards.some((c) => c.tier === 'legend'));
  const result = reveal && sent.find((m) => m.type === 'turn.result' && m.turnId === (reveal as { turnId: number }).turnId);
  return [reveal, result, legend].filter(Boolean);
})();
const coachReasons = ['idle', 'gift', 'limit', 'season'].map((r) => sent.find((m) => m.type === 'coach.say' && m.reason === r)).filter(Boolean);

// Varian penting selain contoh pertama: antrean/Top 3 yang terisi, semua event (termasuk Musim Baru).
const variants = [
  sent.find((m) => m.type === 'queue.update' && m.top.length >= 2),
  sent.find((m) => m.type === 'leaderboard.update' && m.top3.length > 0),
  ...sent.filter((m) => m.type === 'event.start' || m.type === 'event.end'),
].filter(Boolean);

// lines.update membawa semua kalimat; tiga contoh cukup untuk test parser.
const linesUpdate = byType.get('lines.update');
if (linesUpdate?.type === 'lines.update') byType.set('lines.update', { ...linesUpdate, lines: linesUpdate.lines.slice(0, 3) });

const out = {
  generatedBy: 'packages/server/scripts/display-fixture.ts',
  messages: [...new Set([...byType.values(), ...variants, ...(split ? [split] : []), ...legendTurn, ...coachReasons])],
};
fs.mkdirSync(path.dirname(OUT), { recursive: true });
fs.writeFileSync(OUT, JSON.stringify(out, null, 2) + '\n');
const types = [...new Set(out.messages.map((m) => (m as ServerToDisplay).type))].sort();
console.log(`${out.messages.length} pesan, ${types.length} tipe: ${types.join(', ')}`);
console.log(`split: ${split ? 'ya' : 'TIDAK'}, legend: ${legendTurn.length ? 'ya' : 'TIDAK'}, coach.say: ${coachReasons.map((m) => (m as { reason: string }).reason).join('/')}`);
console.log(`-> ${path.relative(ROOT_DIR, OUT)}`);
store.close();
