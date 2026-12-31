// Laporan validasi lines.json + file audio kalimat.
//   npm run check:lines              cek config/ (exit 1 bila ada entri rusak atau audio hilang/rusak)
//   npm run check:lines -- --all     tampilkan semua kalimat yang audionya bermasalah (bukan hanya contoh)
import path from 'node:path';
import { DEFAULT_CONFIG_DIR, loadConfig, loadLines } from '../src/config/loader.js';
import { usedCategories } from '../src/dialog/categories.js';

const all = process.argv.includes('--all');
const gc = loadConfig({ checkAudio: false });
const teamIds = gc.teams.map((t) => t.id);
const { check, warnings } = loadLines(DEFAULT_CONFIG_DIR, gc.config, teamIds, true);
const used = usedCategories(teamIds);
const special = gc.config.dialog.orangDalamOnly;
const show = <T>(xs: T[]) => (all ? xs : xs.slice(0, 20));

console.log(`lines.json: ${check.lines.length} kalimat valid, ${check.invalid.length} entri dibuang`);
for (const x of check.invalid) console.log(`  DIBUANG ${x}`);

const audioDir = path.resolve(gc.rootDir, gc.config.server.audioBase);
console.log(`\nAudio (${path.relative(gc.rootDir, audioDir) || '.'}/): ${check.audio.ok} terbaca, ${check.audio.missing.length} hilang, ${check.audio.broken.length} rusak; total ${(check.audio.totalSeconds / 60).toFixed(1)} menit`);
for (const m of show(check.audio.missing)) console.log(`  HILANG ${m.id}: ${m.audio}`);
for (const b of show(check.audio.broken)) console.log(`  RUSAK  ${b.id}: ${b.audio} (${b.reason})`);
if (!all && check.audio.missing.length + check.audio.broken.length > 40) console.log('  … (pakai --all untuk daftar lengkap)');

console.log('\nKalimat per kategori (total / pedas · momen pemakaian):');
const w = Math.max(...check.counts.map(([c]) => c.length));
for (const [cat, n, pedas] of check.counts) {
  const moved = Object.entries(special).filter(([id]) => check.lines.find((l) => l.id === id)?.category === cat);
  const into = Object.entries(special).filter(([, to]) => to === cat).length;
  const note = used.get(cat) ?? 'TIDAK DIPAKAI KODE';
  const extra = [
    moved.length ? `${moved.map(([id, to]) => `${id} → ${to}`).join(', ')}` : '',
    into ? `+${into} kalimat khusus dari kategori lain` : '',
  ].filter(Boolean);
  console.log(`  ${cat.padEnd(w)}  ${String(n).padStart(3)} / ${String(pedas).padStart(2)}  · ${note}${extra.length ? ` (${extra.join('; ')})` : ''}`);
}
console.log(`\nKategori tidak dipakai kode: ${check.unused.length ? check.unused.join(', ') : '(tidak ada)'}`);
console.log(`Kategori dipakai kode tapi kosong: ${check.empty.length ? check.empty.join(', ') : '(tidak ada)'}`);
for (const s of check.special) console.log(`  ${s}`);

console.log(`\nPeringatan server (${warnings.length}):`);
for (const x of warnings) console.log(`  - ${x}`);

const bad = check.invalid.length + check.audio.missing.length + check.audio.broken.length + check.special.length;
console.log(bad ? `\nHASIL: ADA MASALAH (${bad})` : '\nHASIL: OK — semua kalimat valid dan punya audio yang terbaca');
process.exit(bad ? 1 : 0);
