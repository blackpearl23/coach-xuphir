import { describe, expect, it } from 'vitest';
import { DEFAULT_SERVER, normalizeServer, normalizeUser, parseArgs } from '../src/options.js';

describe('opsi bridge', () => {
  it('username dari argumen, @, atau URL LIVE', () => {
    expect(normalizeUser('@budi_ml')).toBe('budi_ml');
    expect(normalizeUser('https://www.tiktok.com/@budi_ml/live')).toBe('budi_ml');
    expect(parseArgs(['--user', '@a'], {}).user).toBe('a');
    expect(parseArgs(['b'], {}).user).toBe('b');
    expect(parseArgs([], { TIKTOK_USERNAME: 'c' }).user).toBe('c');
    expect(parseArgs(['--user=d'], { TIKTOK_USERNAME: 'c' }).user).toBe('d');
  });

  it('alamat server dilengkapi ke /ws/bridge', () => {
    expect(parseArgs([], {}).server).toBe(DEFAULT_SERVER);
    expect(normalizeServer('192.168.1.5:7420')).toBe('ws://192.168.1.5:7420/ws/bridge');
    expect(normalizeServer('http://localhost:7506')).toBe('ws://localhost:7506/ws/bridge');
    expect(normalizeServer('ws://h:1/ws/bridge')).toBe('ws://h:1/ws/bridge');
  });

  it('api key, dry-run, verbose', () => {
    const o = parseArgs(['-u', 'x', '--dry-run', '-v', '--api-key', ' k '], {});
    expect(o).toMatchObject({ dryRun: true, verbose: true, apiKey: 'k' });
    expect(parseArgs([], { EULER_API_KEY: '' }).apiKey).toBeUndefined();
  });
});
