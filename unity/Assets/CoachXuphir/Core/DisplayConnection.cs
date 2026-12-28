using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CoachXuphir.Core
{
    public enum ConnectionState
    {
        Connecting,
        Connected,
        Disconnected,
    }

    public enum ConnectionEventKind
    {
        /// <summary>Bootstrap berhasil diambil (dikirim sebelum Connected).</summary>
        Bootstrap,
        Connected,
        Disconnected,
        Message,
        /// <summary>Pesan rusak atau error jaringan, untuk log.</summary>
        Error,
        /// <summary>Percobaan sambung gagal (belum pernah tersambung); <see cref="ConnectionEvent.RetryIn"/> berisi jeda.</summary>
        Retrying,
    }

    public sealed class ConnectionEvent
    {
        public ConnectionEventKind Kind;
        public DisplayMessage Message;
        public BootstrapData Bootstrap;
        public string Text;
        /// <summary>Disconnected/Retrying: detik sampai percobaan berikutnya.</summary>
        public double RetryIn;
    }

    /// <summary>
    /// Klien display ke Game Server: ambil GET /api/display/bootstrap, lalu WebSocket ke
    /// /ws/display. Tersambung ulang otomatis dengan backoff. Semua kerja jaringan di thread
    /// latar; thread utama Unity mengambil event lewat <see cref="TryDequeue"/>.
    /// </summary>
    public sealed class DisplayConnection : IDisposable
    {
        private readonly ConcurrentQueue<ConnectionEvent> events = new ConcurrentQueue<ConnectionEvent>();
        private readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
        private readonly SemaphoreSlim outboxSignal = new SemaphoreSlim(0);
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        private Task loop;

        public readonly Uri HttpBase;
        public readonly Uri WsUri;
        public readonly Backoff Backoff = new Backoff();

        public volatile ConnectionState State = ConnectionState.Disconnected;
        public long MessagesReceived;
        /// <summary>Tipe pesan terakhir yang diterima (untuk overlay debug).</summary>
        public volatile string LastMessageType;
        /// <summary>Waktu (UTC) pesan terakhir diterima.</summary>
        public DateTime LastMessageAt;
        public long MessagesSent;
        public int Reconnects;

        /// <param name="server">Alamat server, misal "http://127.0.0.1:7420" atau "ws://127.0.0.1:7420".</param>
        public DisplayConnection(string server)
        {
            HttpBase = NormalizeHttp(server);
            var ws = new UriBuilder(HttpBase) { Scheme = HttpBase.Scheme == "https" ? "wss" : "ws", Path = "/ws/display" };
            WsUri = ws.Uri;
        }

        public static Uri NormalizeHttp(string server)
        {
            var s = string.IsNullOrWhiteSpace(server) ? "http://127.0.0.1:7420" : server.Trim();
            if (!s.Contains("://")) s = "http://" + s;
            var u = new UriBuilder(s);
            if (u.Scheme == "ws") u.Scheme = "http";
            else if (u.Scheme == "wss") u.Scheme = "https";
            u.Path = "/";
            u.Query = "";
            return u.Uri;
        }

        public Uri Asset(string assetsBase, string relative)
        {
            var b = string.IsNullOrEmpty(assetsBase) ? "/media/" : assetsBase;
            if (!b.EndsWith("/")) b += "/";
            return new Uri(HttpBase, b + relative.TrimStart('/'));
        }

        public void Start()
        {
            if (loop != null) return;
            loop = Task.Run(() => RunAsync(cts.Token));
        }

        public bool TryDequeue(out ConnectionEvent e) => events.TryDequeue(out e);

        public void Send(string json)
        {
            outbox.Enqueue(json);
            outboxSignal.Release();
        }

        public void SendTurnDone(int turnId) => Send(Protocol.TurnDone(turnId));

        public void Dispose()
        {
            cts.Cancel();
            try { loop?.Wait(2000); } catch { /* sudah berhenti */ }
            http.Dispose();
            cts.Dispose();
        }

        private async Task RunAsync(CancellationToken ct)
        {
            string error = null;
            while (!ct.IsCancellationRequested)
            {
                State = ConnectionState.Connecting;
                try
                {
                    var json = await http.GetStringAsync(new Uri(HttpBase, "/api/display/bootstrap")).ConfigureAwait(false);
                    events.Enqueue(new ConnectionEvent { Kind = ConnectionEventKind.Bootstrap, Bootstrap = BootstrapData.Parse(json) });

                    using (var ws = new ClientWebSocket())
                    {
                        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
                        await ws.ConnectAsync(WsUri, ct).ConfigureAwait(false);
                        // Pesan yang tertunda saat putus tidak berlaku lagi (turnId lama).
                        while (outbox.TryDequeue(out _)) { }
                        State = ConnectionState.Connected;
                        Backoff.Reset();
                        events.Enqueue(new ConnectionEvent { Kind = ConnectionEventKind.Connected });

                        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            var sender = SendLoop(ws, linked.Token);
                            try { await ReceiveLoop(ws, ct).ConfigureAwait(false); }
                            finally
                            {
                                linked.Cancel();
                                try { await sender.ConfigureAwait(false); } catch { /* dibatalkan */ }
                            }
                        }
                        if (ws.State == WebSocketState.Open)
                        {
                            try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None).ConfigureAwait(false); }
                            catch { /* abaikan */ }
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception e)
                {
                    error = e.GetBaseException().Message;
                    events.Enqueue(new ConnectionEvent { Kind = ConnectionEventKind.Error, Text = error });
                }

                var wasConnected = State == ConnectionState.Connected;
                State = ConnectionState.Disconnected;
                if (ct.IsCancellationRequested) break;
                var delay = Backoff.Next();
                events.Enqueue(new ConnectionEvent
                {
                    Kind = wasConnected ? ConnectionEventKind.Disconnected : ConnectionEventKind.Retrying,
                    RetryIn = delay,
                    Text = error,
                });
                error = null;
                Reconnects++;
                try { await Task.Delay(TimeSpan.FromSeconds(delay), ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
            State = ConnectionState.Disconnected;
        }

        private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken ct)
        {
            var buffer = new byte[64 * 1024];
            using (var ms = new MemoryStream())
            {
                while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    ms.SetLength(0);
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                        if (r.MessageType == WebSocketMessageType.Close) return;
                        ms.Write(buffer, 0, r.Count);
                        if (ms.Length > 8 * 1024 * 1024) throw new InvalidDataException("pesan terlalu besar");
                    } while (!r.EndOfMessage);
                    if (r.MessageType != WebSocketMessageType.Text) continue;
                    var text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                    Interlocked.Increment(ref MessagesReceived);
                    try
                    {
                        var msg = Protocol.Parse(text);
                        LastMessageType = msg.Type;
                        LastMessageAt = DateTime.UtcNow;
                        events.Enqueue(new ConnectionEvent { Kind = ConnectionEventKind.Message, Message = msg, Text = text });
                    }
                    catch (Exception e)
                    {
                        events.Enqueue(new ConnectionEvent { Kind = ConnectionEventKind.Error, Text = "pesan rusak: " + e.Message });
                    }
                }
            }
        }

        private async Task SendLoop(ClientWebSocket ws, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await outboxSignal.WaitAsync(ct).ConfigureAwait(false);
                while (outbox.TryDequeue(out var json))
                {
                    var bytes = Encoding.UTF8.GetBytes(json);
                    await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
                    Interlocked.Increment(ref MessagesSent);
                }
            }
        }
    }

    /// <summary>Jeda sambung ulang: 0,5 → 1 → 2 → 4 → 5 detik (maks).</summary>
    public sealed class Backoff
    {
        public double Initial = 0.5;
        public double Max = 5;
        private double next;

        public Backoff() { Reset(); }

        public void Reset() => next = Initial;

        public double Next()
        {
            var d = next;
            next = Math.Min(Max, next * 2);
            return d;
        }
    }
}
