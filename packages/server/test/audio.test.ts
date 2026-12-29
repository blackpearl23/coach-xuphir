// Volume audio Unity dari Operator Panel: divalidasi, dikirim ke display, dan bertahan setelah restart.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { describe, expect, it } from 'vitest';
import { makeGame } from './helpers.js';

describe('volume audio', () => {
  it('default dari config, dikirim saat display tersambung', () => {
    const t = makeGame();
    expect(t.game.snapshot().config).toMatchObject({ voiceVolume: 1, sfxVolume: 1, musicVolume: 1 });
    expect(t.game.displayHello()).toContainEqual({ type: 'audio.volume', voice: 1, sfx: 1, music: 1 });
  });

  it('perubahan dari panel diteruskan ke display dan tidak menyentuh pengaturan permainan', () => {
    const t = makeGame();
    const before = { ...t.game.snapshot().config };
    t.game.updateSettings({ sfxVolume: 0.4, musicVolume: 0.25 });
    expect(t.of('audio.volume')).toHaveLength(1);
    expect(t.of('audio.volume')[0]).toMatchObject({ voice: 1, sfx: 0.4, music: 0.25 });
    const after = t.game.snapshot().config;
    expect(after).toMatchObject({ ...before, sfxVolume: 0.4, musicVolume: 0.25 });
    t.game.updateSettings({ energyThreshold: 50 });
    expect(t.of('audio.volume')).toHaveLength(1);
  });

  it('nilai di luar 0..1 ditolak', () => {
    const t = makeGame();
    expect(() => t.game.updateSettings({ voiceVolume: 1.5 })).toThrow();
    expect(() => t.game.updateSettings({ sfxVolume: -0.1 })).toThrow();
    expect(t.game.snapshot().config.voiceVolume).toBe(1);
  });

  it('tersimpan di database dan dimuat lagi setelah restart', () => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'xuphir-audio-'));
    const dbFile = path.join(dir, 'test.db');
    const a = makeGame({ dbFile });
    a.game.updateSettings({ voiceVolume: 0.8, sfxVolume: 0.5, musicVolume: 0.3 });
    a.store.close();
    const b = makeGame({ dbFile });
    expect(b.game.snapshot().config).toMatchObject({ voiceVolume: 0.8, sfxVolume: 0.5, musicVolume: 0.3 });
    expect(b.game.displayHello()).toContainEqual({ type: 'audio.volume', voice: 0.8, sfx: 0.5, music: 0.3 });
    b.store.close();
    fs.rmSync(dir, { recursive: true, force: true });
  });
});
