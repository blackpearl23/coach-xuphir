// Sambungan ke Game Server (ws://<host>:7420/ws/bridge): kirim InboundEvent dan status TikTok.
// Putus → sambung lagi otomatis (jeda naik sampai 10 dtk); event selama putus ditahan di antrean terbatas.
import WebSocket from 'ws';
import type { InboundEvent } from '@xuphir/shared';

export type BridgeMessage = InboundEvent | { kind: 'status'; connected: boolean };

export interface ServerLinkOptions {
  url: string;
  /** Maksimum event ditahan selama server putus (yang paling lama dibuang). */
  maxQueue?: number;
  log?: (msg: string) => void;
  /** Untuk uji: pabrik WebSocket. */
  createSocket?: (url: string) => WebSocket;
}

export class ServerLink {
  private ws: WebSocket | null = null;
  private queue: BridgeMessage[] = [];
  private retryMs = 500;
  private timer: NodeJS.Timeout | null = null;
  private closed = false;
  private tiktokConnected = false;
  dropped = 0;
  sent = 0;

  constructor(private readonly opts: ServerLinkOptions) {}

  get connected(): boolean {
    return this.ws?.readyState === WebSocket.OPEN;
  }

  get queued(): number {
    return this.queue.length;
  }

  start(): void {
    this.closed = false;
    this.open();
  }

  /** Status TikTok diingat dan dikirim ulang tiap tersambung ke server (Operator Panel: tiktok connected/disconnected). */
  setTikTokConnected(connected: boolean): void {
    this.tiktokConnected = connected;
    this.sendNow({ kind: 'status', connected });
  }

  send(ev: InboundEvent): void {
    if (this.connected) {
      this.sendNow(ev);
      return;
    }
    const max = this.opts.maxQueue ?? 500;
    this.queue.push(ev);
    while (this.queue.length > max) {
      this.queue.shift();
      this.dropped++;
    }
  }

  async stop(): Promise<void> {
    this.closed = true;
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
    const ws = this.ws;
    this.ws = null;
    if (!ws) return;
    if (ws.readyState === WebSocket.OPEN) {
      ws.send(JSON.stringify({ kind: 'status', connected: false } satisfies BridgeMessage));
    }
    await new Promise<void>((resolve) => {
      if (ws.readyState === WebSocket.CLOSED) return resolve();
      ws.once('close', () => resolve());
      ws.close();
      setTimeout(resolve, 1000).unref();
    });
  }

  private log(msg: string): void {
    this.opts.log?.(msg);
  }

  private sendNow(m: BridgeMessage): void {
    if (!this.connected) return;
    this.ws!.send(JSON.stringify(m));
    if (m.kind !== 'status') this.sent++;
  }

  private open(): void {
    if (this.closed) return;
    const ws = this.opts.createSocket ? this.opts.createSocket(this.opts.url) : new WebSocket(this.opts.url);
    this.ws = ws;
    ws.on('open', () => {
      this.retryMs = 500;
      this.log(`Game Server tersambung (${this.opts.url})`);
      this.sendNow({ kind: 'status', connected: this.tiktokConnected });
      const pending = this.queue;
      this.queue = [];
      for (const m of pending) this.sendNow(m);
      if (pending.length) this.log(`${pending.length} event tertahan dikirim`);
    });
    ws.on('error', (e) => this.log(`Game Server: ${(e as Error).message}`));
    ws.on('close', () => {
      if (this.ws === ws) this.ws = null;
      if (this.closed) return;
      this.log(`Game Server putus, coba lagi ${Math.round(this.retryMs / 100) / 10} dtk`);
      this.timer = setTimeout(() => this.open(), this.retryMs);
      this.retryMs = Math.min(10_000, this.retryMs * 2);
    });
  }
}
