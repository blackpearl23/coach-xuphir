// Cek manual distribusi tier: `npx tsx scripts/distribution.ts [jumlah] [giftBoost] [eventBoost]`
import { ROLES } from '@xuphir/shared';
import { loadConfig } from '../src/config/loader.js';
import { CardGenerator, computeOvr } from '../src/card/generator.js';

const N = Number(process.argv[2] ?? 100_000);
const giftBoost = Number(process.argv[3] ?? 0);
const eventBoost = Number(process.argv[4] ?? 0);
const gc = loadConfig({ checkAudio: false });
const gen = new CardGenerator(gc.config);
const count: Record<string, number> = {};
let ovrMismatch = 0;
const t0 = Date.now();
for (let i = 0; i < N; i++) {
  const c = gen.generate({ userId: `user-${i}`, role: ROLES[i % ROLES.length], sessionId: `sess-${i % 97}`, giftBoost, eventBoost });
  count[c.tier] = (count[c.tier] ?? 0) + 1;
  if (computeOvr(c.stats, gc.config.card.weights[c.role]) !== c.ovr) ovrMismatch++;
}
console.log(`${N} kartu dalam ${Date.now() - t0} ms (giftBoost ${giftBoost}, eventBoost ${eventBoost})`);
console.table(
  gc.config.card.tiers.map((t) => ({
    tier: t.label,
    target: `${(t.chance * 100).toFixed(2)}%`,
    hasil: `${(((count[t.id] ?? 0) / N) * 100).toFixed(2)}%`,
    selisih: `${((((count[t.id] ?? 0) / N) - t.chance) * 100).toFixed(2)} pp`,
  })),
);
console.log(`OVR tidak cocok dengan rumus: ${ovrMismatch}`);
