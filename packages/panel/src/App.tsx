import { useEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react';
import {
  EVENT_IDS,
  EVENT_LABELS,
  ROLE_LABELS,
  STATS,
  STAT_LABELS,
  type CardData,
  type EventId,
  type OperatorSnapshot,
  type QueueLane,
  type TierId,
  type TurnResultData,
} from '@xuphir/shared';
import { post, useLive, useNow } from './api';

const TIER_LABEL: Record<TierId, string> = {
  darksystem: 'Dark System',
  rookie: 'Rookie',
  prospect: 'Prospect',
  rising: 'Rising Star',
  pro: 'Pro',
  mpl: 'MPL Ready',
  legend: 'Legend',
};

const EVENT_LABEL: Record<EventId, string> = EVENT_LABELS;

const LANE_LABEL: Record<QueueLane, string> = { 2: 'Langsung', 1: 'Priority', 0: 'Normal' };

type Lines = Record<string, { text: string; mode: 'aman' | 'pedas' }>;

const mmss = (ms: number) => {
  const s = Math.max(0, Math.round(ms / 1000));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
};
const clock = (t: number) => new Date(t).toLocaleTimeString('id-ID', { hour12: false });

export function App() {
  const { snap, connected, offset } = useLive();
  const now = useNow() + offset;
  const [toast, setToast] = useState<{ text: string; bad: boolean } | null>(null);
  const [lines, setLines] = useState<Lines>({});

  const fetchLines = () =>
    fetch('/api/lines')
      .then((r) => r.json())
      .then(setLines)
      .catch(() => {});
  useEffect(() => {
    void fetchLines();
  }, []);

  const reloadLines = async () => {
    try {
      const r = await post<{ lines: number; added: number; removed: number; warnings: string[] }>('/api/lines/reload');
      await fetchLines();
      setToast({ text: `Kalimat dimuat ulang: ${r.lines} (+${r.added}/-${r.removed}), ${r.warnings.length} peringatan`, bad: false });
    } catch (e) {
      setToast({ text: `Reload kalimat gagal, kalimat lama tetap dipakai: ${(e as Error).message}`, bad: true });
    }
  };

  useEffect(() => {
    if (!toast) return;
    const id = setTimeout(() => setToast(null), 3500);
    return () => clearTimeout(id);
  }, [toast]);

  const act = async (url: string, body?: unknown, ok?: string) => {
    try {
      await post(url, body);
      if (ok) setToast({ text: ok, bad: false });
    } catch (e) {
      setToast({ text: (e as Error).message, bad: true });
    }
  };

  if (!snap) {
    return (
      <div className="boot">
        <p>{connected ? 'Memuat state…' : 'Menyambung ke Game Server…'}</p>
        <p className="muted">Pastikan server berjalan: npm run dev</p>
      </div>
    );
  }

  const teamName = (id: string | null) => snap.teams.find((t) => t.id === id)?.name ?? id ?? '';

  return (
    <div className="app">
      <Header snap={snap} connected={connected} now={now} act={act} />
      {toast && <div className={`toast ${toast.bad ? 'bad' : ''}`}>{toast.text}</div>}
      <main className="grid">
        <div className="col">
          <TurnPanel snap={snap} now={now} act={act} lines={lines} teamName={teamName} />
          <QueuePanel snap={snap} act={act} />
        </div>
        <div className="col">
          <EventsPanel snap={snap} now={now} act={act} />
          <SimulatorPanel snap={snap} act={act} />
          <ConfigPanel snap={snap} act={act} />
        </div>
        <div className="col">
          <MonitorPanel snap={snap} />
          <ModerationPanel snap={snap} act={act} />
          <BoardsPanel snap={snap} teamName={teamName} />
          <Panel title="Kalimat Coach & peringatan" note={snap.warnings.length ? String(snap.warnings.length) : undefined}>
            <p className="muted small">
              {Object.keys(lines).length} kalimat. Ubah lines.json atau file audio lalu klik Reload: dibaca ulang tanpa restart dan tanpa
              memutus sesi.
            </p>
            <button onClick={() => void reloadLines()}>Reload kalimat</button>
            {snap.warnings.length > 0 && (
              <details>
                <summary>Lihat peringatan</summary>
                <ul className="warnings">
                  {snap.warnings.map((w) => (
                    <li key={w}>{w}</li>
                  ))}
                </ul>
              </details>
            )}
          </Panel>
        </div>
      </main>
    </div>
  );
}

type Act = (url: string, body?: unknown, ok?: string) => Promise<void>;

function Panel({ title, note, children, actions }: { title: string; note?: ReactNode; children: ReactNode; actions?: ReactNode }) {
  return (
    <section className="panel">
      <header>
        <h2>{title}</h2>
        {note !== undefined && <span className="note">{note}</span>}
        {actions && <div className="actions">{actions}</div>}
      </header>
      {children}
    </section>
  );
}

function Header({ snap, connected, now, act }: { snap: OperatorSnapshot; connected: boolean; now: number; act: Act }) {
  const live = !!snap.session;
  return (
    <header className="top">
      <div className="brand">
        <strong>Coach Xuphir</strong>
        <span>Operator</span>
      </div>
      <div className="status">
        <Dot on={connected} label={connected ? 'Server' : 'Server terputus'} />
        <Dot on={snap.monitor.tiktok === 'connected'} label="TikTok" />
        <Dot on={snap.monitor.displayClients > 0} label={`Unity${snap.monitor.displayClients > 1 ? ` ×${snap.monitor.displayClients}` : ''}`} />
        {snap.monitor.errors > 0 && <span className="pill bad">{snap.monitor.errors} error</span>}
      </div>
      <div className="session">
        {live ? (
          <>
            <span className="pill live">LIVE {mmss(now - snap.session!.startedAt)}</span>
            <button
              className="danger"
              onClick={() => {
                if (confirm('Akhiri sesi? Antrian dan Top 3 sesi akan dikosongkan.')) void act('/api/session/end', undefined, 'Sesi diakhiri');
              }}
            >
              Akhiri sesi
            </button>
          </>
        ) : (
          <button className="primary" onClick={() => act('/api/session/start', undefined, 'Sesi dimulai')}>
            Mulai sesi
          </button>
        )}
      </div>
    </header>
  );
}

function Dot({ on, label }: { on: boolean; label: string }) {
  return (
    <span className={`dot ${on ? 'on' : ''}`}>
      <i />
      {label}
    </span>
  );
}

function TierChip({ tier }: { tier: TierId }) {
  return <span className={`tier t-${tier}`}>{TIER_LABEL[tier]}</span>;
}

function TurnPanel({
  snap,
  now,
  act,
  lines,
  teamName,
}: {
  snap: OperatorSnapshot;
  now: number;
  act: Act;
  lines: Lines;
  teamName: (id: string | null) => string;
}) {
  const t = snap.turn;
  const elapsed = t ? now - t.startedAt : 0;
  const pct = t ? Math.min(100, (elapsed / t.durationMs) * 100) : 0;
  const line = (id: string | null | undefined) =>
    id ? (
      <p className={`line ${lines[id]?.mode === 'pedas' ? 'spicy' : ''}`}>
        <span>{id}</span>
        {lines[id]?.text}
      </p>
    ) : null;

  return (
    <Panel
      title="Giliran"
      note={t ? `#${t.number}` : undefined}
      actions={
        <>
          {snap.paused ? (
            <button className="primary" onClick={() => act('/api/queue/resume')} disabled={!snap.session}>
              Lanjut
            </button>
          ) : (
            <button onClick={() => act('/api/queue/pause')} disabled={!snap.session}>
              Pause
            </button>
          )}
          <button onClick={() => act('/api/queue/skip', undefined, 'Giliran di-skip')} disabled={!t}>
            Skip
          </button>
        </>
      }
    >
      {snap.paused && <p className="banner">Antrian di-pause. Giliran yang berjalan tetap selesai.</p>}
      {!t ? (
        <p className="empty">{snap.session ? 'Tidak ada giliran. Coach memutar idle filler.' : 'Sesi belum dimulai.'}</p>
      ) : (
        <>
          <div className="progress">
            <div style={{ width: `${pct}%` }} />
            <span>
              {(elapsed / 1000).toFixed(1)} / {t.durationMs / 1000} dtk
              {elapsed > t.durationMs && ' · menunggu Unity'}
            </span>
          </div>
          <div className={`turn-players ${t.players.length > 1 ? 'split' : ''}`}>
            {t.players.map((p) => {
              const card = t.cards?.find((c) => c.slot === p.slot);
              const res = t.results?.find((r) => r.slot === p.slot);
              return (
                <div key={p.slot} className="player">
                  <div className="who">
                    <strong>{p.name}</strong>
                    <span className="muted">
                      {ROLE_LABELS[p.role]}
                      {p.requestedRole === 'scout' && ' (acak)'} · {LANE_LABEL[p.lane]}
                    </span>
                  </div>
                  {line(p.introLineId)}
                  {card ? <CardView card={card} /> : <p className="muted small">Kartu muncul di detik ke-9…</p>}
                  {card && line(card.statLineId)}
                  {res && <ResultView res={res} teamName={teamName} line={line} />}
                </div>
              );
            })}
          </div>
        </>
      )}
    </Panel>
  );
}

function CardView({ card }: { card: CardData }) {
  return (
    <div className={`card c-${card.tier}`}>
      <div className="card-head">
        <span className="ovr">{card.ovr}</span>
        <TierChip tier={card.tier} />
        {card.boosted && <span className="pill">BOOSTED</span>}
        {card.eventBoost > 0 && <span className="pill">Happy Hour</span>}
      </div>
      <ul className="stats">
        {STATS.map((s) => (
          <li key={s} className={s === card.signature.stat ? 'sig' : ''}>
            <span>{STAT_LABELS[s]}</span>
            <i style={{ width: `${card.stats[s]}%` }} />
            <b>{card.stats[s]}</b>
          </li>
        ))}
      </ul>
    </div>
  );
}

function ResultView({
  res,
  teamName,
  line,
}: {
  res: TurnResultData;
  teamName: (id: string | null) => string;
  line: (id: string | null) => ReactNode;
}) {
  return (
    <div className="result">
      <p className="result-text">{res.text}</p>
      {res.contenders.length > 0 && <p className="muted small">Berebut: {res.contenders.map(teamName).join(', ')}</p>}
      {res.targetTeam && (
        <p className="muted small">
          Incaran: {teamName(res.targetTeam)} {res.targetRejected ? '(menolak)' : res.team === res.targetTeam ? '(ambil)' : ''}
        </p>
      )}
      {line(res.rejectLineId)}
      {line(res.reactLineId)}
      {line(res.rivalLineId)}
      {line(res.teamLineId)}
    </div>
  );
}

function QueuePanel({ snap, act }: { snap: OperatorSnapshot; act: Act }) {
  return (
    <Panel title="Antrian" note={snap.queue.length}>
      {snap.queue.items.length === 0 ? (
        <p className="empty">Antrian kosong.</p>
      ) : (
        <ol className="queue">
          {snap.queue.items.map((e, i) => (
            <li key={e.id} className={`lane-${e.lane}`}>
              <span className="pos">{i + 1}</span>
              <span className="lane">{LANE_LABEL[e.lane]}</span>
              <span className="name">{e.name}</span>
              <span className="muted">
                {e.role === 'scout' ? 'acak' : ROLE_LABELS[e.role]}
                {e.team &&
                  ` · ${e.teamAlias ? `${e.teamAlias.toUpperCase()} -> ` : ''}${snap.teams.find((t) => t.id === e.team)?.name ?? e.team}`}
              </span>
              <span className="row-actions">
                <button className="ghost" title="Pindahkan ke atas" onClick={() => act(`/api/queue/${e.id}/top`)} disabled={i === 0}>
                  Ke atas
                </button>
                <button className="ghost" title="Hapus dari antrian" onClick={() => act(`/api/queue/${e.id}/remove`)}>
                  Hapus
                </button>
              </span>
            </li>
          ))}
        </ol>
      )}
      {snap.queue.length > snap.queue.items.length && <p className="muted small">+{snap.queue.length - snap.queue.items.length} lainnya</p>}
    </Panel>
  );
}

function EventsPanel({ snap, now, act }: { snap: OperatorSnapshot; now: number; act: Act }) {
  const active = new Map(snap.activeEvents.map((e) => [e.name, e.endsAt]));
  return (
    <Panel title="Event">
      <div className="energy">
        <div className="energy-bar">
          <div style={{ width: `${snap.energy.percent}%` }} />
        </div>
        <span>
          Energi {snap.energy.percent}% · {snap.energy.likes.toLocaleString('id-ID')} / {snap.energy.threshold.toLocaleString('id-ID')} like
        </span>
      </div>
      <div className="event-grid">
        {EVENT_IDS.map((name) => {
          const endsAt = active.get(name);
          return (
            <button
              key={name}
              className={`event ${endsAt ? 'active' : ''}`}
              disabled={!snap.session}
              onClick={() => act(`/api/events/${name}/start`, undefined, `${EVENT_LABEL[name]} dimulai`)}
            >
              <strong>{EVENT_LABEL[name]}</strong>
              <span>{endsAt ? `sisa ${mmss(endsAt - now)}` : name === 'musimbaru' ? 'reset Top 3' : 'mulai'}</span>
            </button>
          );
        })}
      </div>
    </Panel>
  );
}

function SimulatorPanel({ snap, act }: { snap: OperatorSnapshot; act: Act }) {
  const [user, setUser] = useState('');
  const [text, setText] = useState('jungle');
  const [coins, setCoins] = useState(1);
  const [likes, setLikes] = useState(100);
  const [storm, setStorm] = useState(50);
  const [auto, setAuto] = useState(40);
  const u = user.trim() || undefined;
  const off = !snap.session;

  const send = (e: FormEvent) => {
    e.preventDefault();
    void act('/api/sim/comment', { user: u, text });
  };

  return (
    <Panel title="Simulator" note={off ? 'mulai sesi dulu' : undefined}>
      <form className="sim" onSubmit={send}>
        <label>
          Username
          <input value={user} onChange={(e) => setUser(e.target.value)} placeholder="acak" />
        </label>
        <label className="grow">
          Komentar
          <input value={text} onChange={(e) => setText(e.target.value)} />
        </label>
        <button className="primary" disabled={off}>
          Kirim
        </button>
      </form>
      <div className="chips">
        {['jungle', 'roam', 'gold', 'exp', 'mid', 'scout', 'jungle epos', 'mid onik', 'likuid'].map((k) => (
          <button key={k} className="chip" disabled={off} onClick={() => act('/api/sim/comment', { user: u, text: k })}>
            {k}
          </button>
        ))}
      </div>
      <div className="sim-row">
        <label>
          Gift (koin)
          <select value={coins} onChange={(e) => setCoins(Number(e.target.value))}>
            {[1, 5, 10, 30, 99, 299, 999].map((c) => (
              <option key={c} value={c}>
                {c} {c >= 99 ? '· besar' : '· kecil'}
              </option>
            ))}
          </select>
        </label>
        <button disabled={off} onClick={() => act('/api/sim/gift', { user: u, coins })}>
          Kirim gift
        </button>
        <label>
          Like
          <input type="number" min={1} value={likes} onChange={(e) => setLikes(Number(e.target.value))} />
        </label>
        <button disabled={off} onClick={() => act('/api/sim/like', { user: u, count: likes })}>
          Kirim like
        </button>
      </div>
      <div className="sim-row">
        <label>
          Lalu lintas live (komentar/menit)
          <input type="number" min={0} value={auto} onChange={(e) => setAuto(Number(e.target.value))} />
        </label>
        {snap.sim.autoRate > 0 ? (
          <button className="active" onClick={() => act('/api/sim/auto', { rate: 0 })}>
            Stop ({snap.sim.autoRate}/mnt)
          </button>
        ) : (
          <button disabled={off} onClick={() => act('/api/sim/auto', { rate: auto })}>
            Jalankan
          </button>
        )}
      </div>
      <div className="sim-row">
        <label>
          Mode badai (komentar/detik)
          <input type="number" min={0} value={storm} onChange={(e) => setStorm(Number(e.target.value))} />
        </label>
        {snap.sim.stormRate > 0 ? (
          <button className="danger" onClick={() => act('/api/sim/storm', { rate: 0 })}>
            Stop badai ({snap.sim.stormRate}/dtk)
          </button>
        ) : (
          <button disabled={off} onClick={() => act('/api/sim/storm', { rate: storm })}>
            Mulai badai
          </button>
        )}
      </div>
    </Panel>
  );
}

function ConfigPanel({ snap, act }: { snap: OperatorSnapshot; act: Act }) {
  const c = snap.config;
  const [threshold, setThreshold] = useState(c.energyThreshold);
  const [duration, setDuration] = useState(c.turnDurationMs / 1000);
  useEffect(() => setThreshold(c.energyThreshold), [c.energyThreshold]);
  useEffect(() => setDuration(c.turnDurationMs / 1000), [c.turnDurationMs]);
  return (
    <Panel title="Konfigurasi">
      <label className="toggle">
        <input type="checkbox" checked={c.giftBoostEnabled} onChange={(e) => act('/api/config', { giftBoostEnabled: e.target.checked })} />
        <span>
          giftBoostEnabled
          <small>Gift menaikkan peluang tier (maks +0,05). Biarkan mati sampai aturan TikTok dicek.</small>
        </span>
      </label>
      <label className="toggle">
        <input type="checkbox" checked={c.allowSpicy} onChange={(e) => act('/api/config', { allowSpicy: e.target.checked })} />
        <span>
          allowSpicy
          <small>Kalimat pedas hanya saat Coach Ngamuk. Mati = tidak pernah muncul.</small>
        </span>
      </label>
      <label className="toggle">
        <input type="checkbox" checked={c.aliasesEnabled} onChange={(e) => act('/api/config', { aliasesEnabled: e.target.checked })} />
        <span>
          aliases.enabled
          <small>Saklar darurat alias tim (mis. btr → BEGITRON). Mati = hanya nama parodi yang terbaca. Berlaku sampai server restart.</small>
        </span>
      </label>
      <h3>Alias tim incaran</h3>
      <p className="muted small">Hanya dibaca dari komentar. Yang tampil ke penonton selalu nama parodi.</p>
      <table className="aliases">
        <tbody>
          {snap.teams.map((t) => (
            <tr key={t.id} className={c.aliasesEnabled ? '' : 'muted'}>
              <th>{t.name}</th>
              <td>
                <code>{t.keyword}</code>
                {t.aliases.map((a) => (
                  <code key={a}>{a}</code>
                ))}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <form
        className="sim-row"
        onSubmit={(e) => {
          e.preventDefault();
          void act('/api/config', { energyThreshold: threshold, turnDurationMs: Math.round(duration * 1000) }, 'Konfigurasi disimpan');
        }}
      >
        <label>
          Ambang energi (like)
          <input type="number" min={1} value={threshold} onChange={(e) => setThreshold(Number(e.target.value))} />
        </label>
        <label>
          Durasi giliran (dtk)
          <input type="number" min={5} max={120} value={duration} onChange={(e) => setDuration(Number(e.target.value))} />
        </label>
        <button>Simpan</button>
      </form>
      <h3 className="sub">Volume audio (Unity)</h3>
      <VolumeSlider label="Voice (suara Coach)" field="voiceVolume" value={c.voiceVolume} act={act} />
      <VolumeSlider label="SFX" field="sfxVolume" value={c.sfxVolume} act={act} />
      <VolumeSlider label="Music" field="musicVolume" value={c.musicVolume} act={act} />
      <p className="muted small">Dikalikan dengan level dasar mixer (SFX −6 dB di bawah Voice). Tersimpan di database server.</p>
    </Panel>
  );
}

function VolumeSlider({ label, field, value, act }: { label: string; field: 'voiceVolume' | 'sfxVolume' | 'musicVolume'; value: number; act: Act }) {
  const [v, setV] = useState(Math.round(value * 100));
  const timer = useRef<number | undefined>(undefined);
  const dragging = useRef(false);
  useEffect(() => {
    if (!dragging.current) setV(Math.round(value * 100));
  }, [value]);
  const send = (n: number) => {
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => {
      dragging.current = false;
      void act('/api/config', { [field]: n / 100 });
    }, 150);
  };
  return (
    <label className="volume">
      <span>{label}</span>
      <input
        type="range"
        min={0}
        max={100}
        value={v}
        onChange={(e) => {
          const n = Number(e.target.value);
          dragging.current = true;
          setV(n);
          send(n);
        }}
      />
      <output>{v}%</output>
    </label>
  );
}

function MonitorPanel({ snap }: { snap: OperatorSnapshot }) {
  const m = snap.monitor;
  return (
    <Panel title="Monitor">
      <dl className="stats-grid">
        <div>
          <dt>Komentar/menit</dt>
          <dd>{m.commentsPerMinute}</dd>
        </div>
        <div>
          <dt>Koin/jam</dt>
          <dd>{m.coinsPerHour.toLocaleString('id-ID')}</dd>
        </div>
        <div>
          <dt>Giliran ke</dt>
          <dd>{m.turnNumber}</dd>
        </div>
        <div>
          <dt>Penonton</dt>
          <dd>{m.viewers}</dd>
        </div>
      </dl>
      <h3>20 event terakhir</h3>
      <ul className="log">
        {m.recent.map((r, i) => (
          <li key={`${r.t}-${i}`} className={`log-${r.type}`}>
            <time>{clock(r.t)}</time>
            <span className="type">{r.type}</span>
            <span>{r.summary}</span>
          </li>
        ))}
      </ul>
    </Panel>
  );
}

function ModerationPanel({ snap, act }: { snap: OperatorSnapshot; act: Act }) {
  const [user, setUser] = useState('');
  return (
    <Panel title="Moderasi" note={`${snap.bans.length} di-ban`}>
      <form
        className="sim"
        onSubmit={(e) => {
          e.preventDefault();
          if (!user.trim()) return;
          void act('/api/bans', { user }, `@${user.replace(/^@/, '')} di-ban`).then(() => setUser(''));
        }}
      >
        <label className="grow">
          Username atau userId
          <input value={user} onChange={(e) => setUser(e.target.value)} placeholder="@username" />
        </label>
        <button className="danger">Ban</button>
      </form>
      {snap.bans.length > 0 && (
        <ul className="bans">
          {snap.bans.map((b) => (
            <li key={b}>
              @{b}
              <button className="ghost" onClick={() => act(`/api/bans/${encodeURIComponent(b)}/remove`)}>
                Unban
              </button>
            </li>
          ))}
        </ul>
      )}
      <p className="muted small">Nama tampilan dengan kata kasar disamarkan otomatis (config/badwords.txt).</p>
    </Panel>
  );
}

function BoardsPanel({ snap, teamName }: { snap: OperatorSnapshot; teamName: (id: string | null) => string }) {
  const legends = useMemo(() => snap.legends.slice(0, 10), [snap.legends]);
  return (
    <Panel title="Top 3 sesi & Wall of Legend">
      {snap.top3.length === 0 ? (
        <p className="empty">Belum ada kartu di sesi ini.</p>
      ) : (
        <ol className="top3">
          {snap.top3.map((e, i) => (
            <li key={`${e.userId}-${e.role}`}>
              <span className="pos">{i + 1}</span>
              <span className="name">{e.name}</span>
              <span className="muted">{ROLE_LABELS[e.role]}</span>
              <TierChip tier={e.tier} />
              <b>{e.ovr}</b>
            </li>
          ))}
        </ol>
      )}
      <h3>Wall of Legend · {snap.legends.length}</h3>
      {legends.length === 0 ? (
        <p className="empty">Belum ada Legend.</p>
      ) : (
        <ul className="legends">
          {legends.map((l) => (
            <li key={l.id}>
              <span className="name">{l.name}</span>
              <span className="muted">
                {ROLE_LABELS[l.role]} · {teamName(l.team)}
              </span>
              <b>{l.ovr}</b>
            </li>
          ))}
        </ul>
      )}
    </Panel>
  );
}
