import fs from 'node:fs';
import path from 'node:path';
import Database from 'better-sqlite3';
import type { LegendEntry, Role, Stats } from '@xuphir/shared';

export interface SessionTotals {
  totalComments: number;
  totalLikes: number;
  totalCoins: number;
  scoutCount: number;
  peakViewers: number;
}

const SCHEMA = `
CREATE TABLE IF NOT EXISTS sessions (
  id TEXT PRIMARY KEY,
  started_at INTEGER NOT NULL,
  ended_at INTEGER,
  total_comments INTEGER NOT NULL DEFAULT 0,
  total_likes INTEGER NOT NULL DEFAULT 0,
  total_coins INTEGER NOT NULL DEFAULT 0,
  scout_count INTEGER NOT NULL DEFAULT 0,
  peak_viewers INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS legends (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  user_id TEXT NOT NULL,
  name TEXT NOT NULL,
  avatar_url TEXT,
  role TEXT NOT NULL,
  mekanik INTEGER NOT NULL, makro INTEGER NOT NULL, rotasi INTEGER NOT NULL,
  teamfight INTEGER NOT NULL, mental INTEGER NOT NULL, heropool INTEGER NOT NULL,
  ovr INTEGER NOT NULL,
  team TEXT,
  session_id TEXT NOT NULL,
  created_at INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS legends_created ON legends(created_at DESC);
CREATE TABLE IF NOT EXISTS event_log (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  session_id TEXT,
  t INTEGER NOT NULL,
  type TEXT NOT NULL,
  payload TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS event_log_session ON event_log(session_id, t);
CREATE TABLE IF NOT EXISTS bans (
  key TEXT PRIMARY KEY,
  created_at INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS settings (
  key TEXT PRIMARY KEY,
  value TEXT NOT NULL
);
`;

type LegendRow = {
  id: number;
  user_id: string;
  name: string;
  avatar_url: string | null;
  role: string;
  mekanik: number;
  makro: number;
  rotasi: number;
  teamfight: number;
  mental: number;
  heropool: number;
  ovr: number;
  team: string | null;
  session_id: string;
  created_at: number;
};

export class Store {
  readonly db: Database.Database;
  private readonly stmt;
  private pendingLog: [string | null, number, string, string][] = [];

  /** `:memory:` untuk test, atau path file. */
  constructor(file: string) {
    if (file !== ':memory:') fs.mkdirSync(path.dirname(file), { recursive: true });
    this.db = new Database(file);
    this.db.pragma('journal_mode = WAL');
    this.db.pragma('synchronous = NORMAL');
    this.db.exec(SCHEMA);
    this.stmt = {
      startSession: this.db.prepare('INSERT INTO sessions (id, started_at) VALUES (?, ?)'),
      updateSession: this.db.prepare(
        `UPDATE sessions SET ended_at = COALESCE(@endedAt, ended_at), total_comments = @totalComments,
         total_likes = @totalLikes, total_coins = @totalCoins, scout_count = @scoutCount, peak_viewers = @peakViewers
         WHERE id = @id`,
      ),
      getSession: this.db.prepare('SELECT * FROM sessions WHERE id = ?'),
      addLegend: this.db.prepare(
        `INSERT INTO legends (user_id, name, avatar_url, role, mekanik, makro, rotasi, teamfight, mental, heropool, ovr, team, session_id, created_at)
         VALUES (@userId, @name, @avatarUrl, @role, @mekanik, @makro, @rotasi, @teamfight, @mental, @heropool, @ovr, @team, @sessionId, @createdAt)`,
      ),
      recentLegends: this.db.prepare('SELECT * FROM legends ORDER BY created_at DESC, id DESC LIMIT ?'),
      countLegends: this.db.prepare('SELECT COUNT(*) AS n FROM legends'),
      log: this.db.prepare('INSERT INTO event_log (session_id, t, type, payload) VALUES (?, ?, ?, ?)'),
      listBans: this.db.prepare('SELECT key FROM bans ORDER BY key'),
      addBan: this.db.prepare('INSERT OR IGNORE INTO bans (key, created_at) VALUES (?, ?)'),
      removeBan: this.db.prepare('DELETE FROM bans WHERE key = ?'),
      getSetting: this.db.prepare('SELECT value FROM settings WHERE key = ?'),
      setSetting: this.db.prepare('INSERT INTO settings (key, value) VALUES (?, ?) ON CONFLICT(key) DO UPDATE SET value = excluded.value'),
    };
  }

  startSession(id: string, at: number): void {
    this.stmt.startSession.run(id, at);
  }

  updateSession(id: string, totals: SessionTotals, endedAt: number | null = null): void {
    this.stmt.updateSession.run({ id, endedAt, ...totals });
  }

  getSession(id: string): Record<string, unknown> | undefined {
    return this.stmt.getSession.get(id) as Record<string, unknown> | undefined;
  }

  addLegend(l: Omit<LegendEntry, 'id'>): LegendEntry {
    const info = this.stmt.addLegend.run({
      userId: l.userId,
      name: l.name,
      avatarUrl: l.avatarUrl,
      role: l.role,
      ...l.stats,
      ovr: l.ovr,
      team: l.team,
      sessionId: l.sessionId,
      createdAt: l.createdAt,
    });
    return { ...l, id: Number(info.lastInsertRowid) };
  }

  recentLegends(limit: number): LegendEntry[] {
    return (this.stmt.recentLegends.all(limit) as LegendRow[]).map((r) => ({
      id: r.id,
      userId: r.user_id,
      name: r.name,
      avatarUrl: r.avatar_url,
      role: r.role as Role,
      stats: {
        mekanik: r.mekanik,
        makro: r.makro,
        rotasi: r.rotasi,
        teamfight: r.teamfight,
        mental: r.mental,
        heropool: r.heropool,
      } satisfies Stats,
      ovr: r.ovr,
      team: r.team,
      sessionId: r.session_id,
      createdAt: r.created_at,
    }));
  }

  countLegends(): number {
    return (this.stmt.countLegends.get() as { n: number }).n;
  }

  /** Event log ditampung lalu ditulis dalam satu transaksi (aman untuk mode badai). */
  log(sessionId: string | null, t: number, type: string, payload: unknown): void {
    this.pendingLog.push([sessionId, t, type, JSON.stringify(payload)]);
    if (this.pendingLog.length >= 200) this.flush();
  }

  flush(): void {
    if (!this.pendingLog.length) return;
    const rows = this.pendingLog;
    this.pendingLog = [];
    this.db.transaction(() => {
      for (const r of rows) this.stmt.log.run(...r);
    })();
  }

  countLog(sessionId: string, type?: string): number {
    this.flush();
    const sql = type
      ? 'SELECT COUNT(*) AS n FROM event_log WHERE session_id = ? AND type = ?'
      : 'SELECT COUNT(*) AS n FROM event_log WHERE session_id = ?';
    const args = type ? [sessionId, type] : [sessionId];
    return (this.db.prepare(sql).get(...args) as { n: number }).n;
  }

  listBans(): string[] {
    return (this.stmt.listBans.all() as { key: string }[]).map((r) => r.key);
  }
  addBan(key: string): void {
    this.stmt.addBan.run(key, Date.now());
  }
  removeBan(key: string): void {
    this.stmt.removeBan.run(key);
  }

  /** Pengaturan operator yang bertahan setelah restart (JSON per key). */
  getSetting<T>(key: string): T | undefined {
    const row = this.stmt.getSetting.get(key) as { value: string } | undefined;
    if (!row) return undefined;
    try {
      return JSON.parse(row.value) as T;
    } catch {
      return undefined;
    }
  }
  setSetting(key: string, value: unknown): void {
    this.stmt.setSetting.run(key, JSON.stringify(value));
  }

  close(): void {
    this.flush();
    this.db.close();
  }
}
