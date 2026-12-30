// Argumen baris perintah + variabel lingkungan untuk Event Bridge.

export interface BridgeOptions {
  user: string;
  server: string;
  apiKey?: string;
  dryRun: boolean;
  verbose: boolean;
  help: boolean;
}

export const DEFAULT_SERVER = 'ws://127.0.0.1:7420/ws/bridge';

export const USAGE = `Event Bridge TikTok LIVE → Game Server Coach Xuphir

  npm run bridge -- --user <username_tiktok> [opsi]

Opsi (atau variabel lingkungan):
  --user, -u <nama>     akun TikTok yang sedang LIVE, tanpa/dengan @     (TIKTOK_USERNAME)
  --server <ws url>     Game Server (default ${DEFAULT_SERVER})        (XUPHIR_BRIDGE_URL)
  --api-key <key>       API key Euler Stream (sign server), opsional     (EULER_API_KEY)
  --dry-run             tampilkan event saja, tidak dikirim ke server
  --verbose, -v         tampilkan setiap event yang dikirim
  --help, -h

Jalankan Game Server dulu (npm run dev), lalu bridge ini. Status tampil di Operator Panel (tiktok connected).`;

export function normalizeUser(u: string | undefined): string {
  let s = (u ?? '').trim();
  const m = s.match(/tiktok\.com\/@([^/?#]+)/i);
  if (m) s = m[1];
  return s.replace(/^@/, '');
}

export function normalizeServer(s: string | undefined): string {
  let url = (s ?? '').trim() || DEFAULT_SERVER;
  if (/^https?:\/\//i.test(url)) url = url.replace(/^http/i, 'ws');
  else if (!/^wss?:\/\//i.test(url)) url = `ws://${url}`;
  // Hanya host:port → tambahkan jalur bridge.
  if (!/\/ws\/bridge\/?$/.test(url)) url = url.replace(/\/+$/, '') + '/ws/bridge';
  return url;
}

export function parseArgs(argv: string[], env: Record<string, string | undefined>): BridgeOptions {
  let user = env.TIKTOK_USERNAME;
  let server = env.XUPHIR_BRIDGE_URL;
  let apiKey = env.EULER_API_KEY;
  let dryRun = false;
  let verbose = false;
  let help = false;
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    const next = () => argv[++i];
    if (a === '--user' || a === '-u') user = next();
    else if (a.startsWith('--user=')) user = a.slice(7);
    else if (a === '--server') server = next();
    else if (a.startsWith('--server=')) server = a.slice(9);
    else if (a === '--api-key') apiKey = next();
    else if (a.startsWith('--api-key=')) apiKey = a.slice(10);
    else if (a === '--dry-run') dryRun = true;
    else if (a === '--verbose' || a === '-v') verbose = true;
    else if (a === '--help' || a === '-h') help = true;
    else if (!a.startsWith('-') && !user) user = a;
  }
  return {
    user: normalizeUser(user),
    server: normalizeServer(server),
    apiKey: apiKey?.trim() || undefined,
    dryRun,
    verbose,
    help,
  };
}
