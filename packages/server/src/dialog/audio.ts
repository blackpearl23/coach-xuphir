import fs from 'node:fs';

/** Hasil pemeriksaan satu file audio. `seconds` terisi bila file terbaca. */
export type AudioProbe = { ok: true; seconds: number } | { ok: false; reason: string };

/**
 * Baca durasi file audio dari header-nya tanpa decoder: WAV (RIFF `fmt ` + `data`) dan Ogg (Vorbis/Opus,
 * granule position halaman terakhir). Format lain dianggap rusak.
 */
export function probeAudio(file: string): AudioProbe {
  let buf: Buffer;
  try {
    buf = fs.readFileSync(file);
  } catch {
    return { ok: false, reason: 'tidak ditemukan' };
  }
  if (buf.length === 0) return { ok: false, reason: 'file kosong' };
  try {
    const tag = buf.toString('latin1', 0, 4);
    if (tag === 'RIFF' && buf.toString('latin1', 8, 12) === 'WAVE') return probeWav(buf);
    if (tag === 'OggS') return probeOgg(buf);
    return { ok: false, reason: 'format tidak dikenal (bukan WAV/Ogg)' };
  } catch (err) {
    return { ok: false, reason: `header rusak: ${(err as Error).message}` };
  }
}

function probeWav(buf: Buffer): AudioProbe {
  let byteRate = 0;
  let dataBytes = -1;
  let off = 12;
  while (off + 8 <= buf.length) {
    const id = buf.toString('latin1', off, off + 4);
    const size = buf.readUInt32LE(off + 4);
    const body = off + 8;
    if (id === 'fmt ') byteRate = buf.readUInt32LE(body + 8);
    else if (id === 'data') {
      // Ukuran 0/0xFFFFFFFF (stream) atau melebihi file: pakai sisa file.
      dataBytes = size > 0 && size !== 0xffffffff ? Math.min(size, buf.length - body) : buf.length - body;
      break;
    }
    off = body + size + (size & 1);
  }
  if (!byteRate) return { ok: false, reason: 'chunk fmt tidak ada' };
  if (dataBytes <= 0) return { ok: false, reason: 'chunk data kosong' };
  const seconds = dataBytes / byteRate;
  return seconds > 0 ? { ok: true, seconds } : { ok: false, reason: 'durasi 0' };
}

function probeOgg(buf: Buffer): AudioProbe {
  // Sample rate dari header identifikasi di halaman pertama.
  let rate = 0;
  const vorbis = buf.indexOf('\x01vorbis', 0, 'latin1');
  if (vorbis >= 0 && vorbis < 512) rate = buf.readUInt32LE(vorbis + 12);
  else if (buf.indexOf('OpusHead', 0, 'latin1') >= 0) rate = 48000; // granule Opus selalu 48 kHz
  if (!rate) return { ok: false, reason: 'header Vorbis/Opus tidak ada' };
  const last = buf.lastIndexOf('OggS', buf.length - 27, 'latin1');
  if (last < 0) return { ok: false, reason: 'halaman Ogg tidak ada' };
  const granule = Number(buf.readBigInt64LE(last + 6));
  const seconds = granule / rate;
  return seconds > 0 ? { ok: true, seconds } : { ok: false, reason: 'durasi 0' };
}
