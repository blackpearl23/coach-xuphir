import { useEffect, useRef, useState } from 'react';
import type { OperatorSnapshot } from '@xuphir/shared';

export async function post<T = unknown>(url: string, body?: unknown): Promise<T> {
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const data = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error(data.error ?? `HTTP ${res.status}`);
  return data as T;
}

export interface Live {
  snap: OperatorSnapshot | null;
  connected: boolean;
  /** Selisih jam server - jam lokal, untuk hitung mundur. */
  offset: number;
}

/** Snapshot state dari /ws/operator, tersambung ulang otomatis. */
export function useLive(): Live {
  const [live, setLive] = useState<Live>({ snap: null, connected: false, offset: 0 });
  const retry = useRef(0);

  useEffect(() => {
    let ws: WebSocket | null = null;
    let timer: ReturnType<typeof setTimeout> | null = null;
    let closed = false;
    const connect = () => {
      const proto = location.protocol === 'https:' ? 'wss' : 'ws';
      ws = new WebSocket(`${proto}://${location.host}/ws/operator`);
      ws.onopen = () => {
        retry.current = 0;
        setLive((l) => ({ ...l, connected: true }));
      };
      ws.onmessage = (ev) => {
        const m = JSON.parse(ev.data);
        if (m.type === 'snapshot') setLive({ snap: m.data, connected: true, offset: m.data.now - Date.now() });
      };
      ws.onclose = () => {
        setLive((l) => ({ ...l, connected: false }));
        if (closed) return;
        const wait = Math.min(5000, 500 * 2 ** retry.current++);
        timer = setTimeout(connect, wait);
      };
    };
    connect();
    return () => {
      closed = true;
      if (timer) clearTimeout(timer);
      ws?.close();
    };
  }, []);

  return live;
}

/** Jam yang berdetak (untuk progress giliran dan hitung mundur event). */
export function useNow(intervalMs = 250): number {
  const [now, setNow] = useState(Date.now());
  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), intervalMs);
    return () => clearInterval(id);
  }, [intervalMs]);
  return now;
}
