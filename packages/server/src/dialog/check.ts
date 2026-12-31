import path from 'node:path';
import { lineSchema, type Line } from '../config/schema.js';
import { probeAudio } from './audio.js';
import { usedCategories } from './categories.js';

export interface LinesCheck {
  /** Kalimat valid (yang dipakai game). */
  lines: Line[];
  /** Entri yang dibuang: field kurang/salah, mode bukan aman/pedas, id ganda. */
  invalid: string[];
  /** Jumlah kalimat per kategori (urut nama). */
  counts: [category: string, total: number, pedas: number][];
  audio: {
    checked: boolean;
    ok: number;
    totalSeconds: number;
    missing: { id: string; audio: string }[];
    broken: { id: string; audio: string; reason: string }[];
  };
  /** Kategori di lines.json yang tidak dipakai kode mana pun. */
  unused: string[];
  /** Kategori yang dipakai kode tetapi tidak punya kalimat. */
  empty: string[];
  /** Masalah di `dialog.orangDalamOnly` (id tidak ada, dsb.). */
  special: string[];
}

export interface CheckOptions {
  teamIds: readonly string[];
  /** Folder dasar path audio; null = audio tidak dicek. */
  audioDir: string | null;
  /** `dialog.orangDalamOnly`: id kalimat → kategori khusus Mode Orang Dalam. */
  orangDalamOnly?: Record<string, string>;
}

/**
 * Validasi lines.json tanpa melempar error: entri yang rusak dibuang dan dilaporkan, sisanya tetap dipakai.
 * Dipakai saat server start, tombol "Reload kalimat", dan `npm run check:lines`.
 */
export function checkLines(raw: unknown, opts: CheckOptions): LinesCheck {
  const invalid: string[] = [];
  const lines: Line[] = [];
  if (!Array.isArray(raw)) {
    invalid.push('lines.json harus berupa array');
  } else {
    const ids = new Set<string>();
    raw.forEach((entry, i) => {
      const r = lineSchema.safeParse(entry);
      const label = typeof entry?.id === 'string' ? `"${entry.id}"` : `#${i}`;
      if (!r.success) {
        invalid.push(`${label}: ${r.error.issues.map((x) => `${x.path.join('.') || '(entri)'} ${x.message}`).join('; ')}`);
        return;
      }
      if (ids.has(r.data.id)) {
        invalid.push(`${label}: id ganda (entri ke-${i + 1} dibuang)`);
        return;
      }
      ids.add(r.data.id);
      lines.push(r.data);
    });
  }

  const byCat = new Map<string, [number, number]>();
  for (const l of lines) {
    const c = byCat.get(l.category) ?? [0, 0];
    c[0]++;
    if (l.mode === 'pedas') c[1]++;
    byCat.set(l.category, c);
  }
  const counts = [...byCat].sort(([a], [b]) => a.localeCompare(b)).map(([k, [n, p]]) => [k, n, p] as [string, number, number]);

  const audio: LinesCheck['audio'] = { checked: opts.audioDir !== null, ok: 0, totalSeconds: 0, missing: [], broken: [] };
  if (opts.audioDir) {
    for (const l of lines) {
      const r = probeAudio(path.join(opts.audioDir, l.audio));
      if (r.ok) {
        audio.ok++;
        audio.totalSeconds += r.seconds;
      } else if (r.reason === 'tidak ditemukan') audio.missing.push({ id: l.id, audio: l.audio });
      else audio.broken.push({ id: l.id, audio: l.audio, reason: r.reason });
    }
  }

  const used = usedCategories(opts.teamIds);
  const unused = counts.map(([c]) => c).filter((c) => !used.has(c));
  const empty = [...used.keys()].filter((c) => !byCat.has(c) && !Object.values(opts.orangDalamOnly ?? {}).includes(c));
  const special: string[] = [];
  const ids = new Set(lines.map((l) => l.id));
  for (const [id, cat] of Object.entries(opts.orangDalamOnly ?? {})) {
    if (!ids.has(id)) special.push(`dialog.orangDalamOnly: kalimat "${id}" tidak ada di lines.json`);
    if (!used.has(cat)) special.push(`dialog.orangDalamOnly: kategori "${cat}" untuk "${id}" tidak dikenal Dialog Engine`);
  }
  return { lines, invalid, counts, audio, unused, empty, special };
}

/** Ringkasan untuk warning server (satu baris per masalah, contoh dibatasi). */
export function checkWarnings(c: LinesCheck): string[] {
  const w: string[] = [];
  const sample = <T>(xs: T[], f: (x: T) => string) => xs.slice(0, 5).map(f).join(', ') + (xs.length > 5 ? `, … (+${xs.length - 5})` : '');
  if (c.invalid.length) w.push(`lines.json: ${c.invalid.length} entri dibuang: ${sample(c.invalid, (x) => x)}`);
  if (c.audio.missing.length) w.push(`lines.json: ${c.audio.missing.length} file audio tidak ditemukan: ${sample(c.audio.missing, (x) => x.audio)}`);
  if (c.audio.broken.length) w.push(`lines.json: ${c.audio.broken.length} file audio rusak: ${sample(c.audio.broken, (x) => `${x.audio} (${x.reason})`)}`);
  if (c.unused.length) w.push(`lines.json: kategori tidak dipakai kode: ${c.unused.join(', ')}`);
  w.push(...c.special);
  return w;
}
