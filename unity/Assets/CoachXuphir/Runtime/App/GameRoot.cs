using System.Text;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Titik masuk klien Unity. Dibuat otomatis saat scene dimuat (scene apa pun), membangun ruangan,
    /// Coach, kartu, HUD, dan audio, lalu menyambung ke Game Server. Semua logika game ada di server;
    /// Unity hanya menampilkan perintah server dan membalas <c>turn.done</c>.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameRoot : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            if (FindAnyObjectByType<GameRoot>() != null) return;
            if (FindAnyObjectByType<CoachTestBench>() != null) return; // scene uji Coach, tanpa Game Server
            if (FindAnyObjectByType<Promo.PromoDirector>() != null) return; // scene video promo, tanpa Game Server
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-noAutoStart") >= 0) return;
            new GameObject("CoachXuphir").AddComponent<GameRoot>();
        }

        public ClientSettings Settings { get; private set; }
        public DisplayConnection Connection { get; private set; }
        public TurnSequencer Sequencer { get; private set; }
        public TurnPresenter Presenter { get; private set; }
        /// <summary>Pool 10 avatar pemain (maks 2 aktif).</summary>
        public PlayerAvatarPool Avatars { get; private set; }
        public PlayerStage Stage { get; private set; }
        public HudView Hud { get; private set; }

        private BootstrapData data = BootstrapData.Defaults();
        private bool bootstrapped;
        private RoomView room;
        private CoachViewBase coach;
        private Camera cam;
        private CameraDirector director;
        private LightingRig lighting;
        private CoachVoice voice;
        private AudioLibrary audioLibrary;
        private ImageCache images;
        private AvatarPortraitRenderer portraits;
        private SfxPlayer sfx;
        private int lastEnergy;
        private float lastEventStart = -99f;
        private GiftFx giftFx;
        private PrefabCatalog catalog;
        private bool sessionActive;
        private string lastError;
        private float musimBaruUntil;
        private float fps = 60;
        private int queueLength;
        private float lastTurnActiveAt;
        private string sessionHint;

        private void Awake()
        {
            Settings = ClientSettings.Load();
            Application.targetFrameRate = Settings.targetFps;
            QualitySettings.vSyncCount = 0;
            Application.runInBackground = true;
            ScreenSetup.Apply(Settings);
            BuildWorld();
            Connection = new DisplayConnection(Settings.server);
            Connection.Start();
            Hud.SetStatus("Menyambung ke Game Server " + Connection.HttpBase + " …");
            Hud.DebugVisible = Settings.showDebug;
            Debug.Log($"[CoachXuphir] display client → {Connection.WsUri}");
        }

        private void BuildWorld()
        {
            catalog = PrefabCatalog.Load();

            room = catalog != null && catalog.room != null ? Instantiate(catalog.room) : PlaceholderFactory.BuildRoom();
            room.name = "Room";
            coach = catalog != null && catalog.coach != null ? Instantiate(catalog.coach) : PlaceholderFactory.BuildCoach();
            coach.name = "Coach";
            coach.transform.SetParent(room.coachSpot, false);
            coach.transform.localPosition = Vector3.zero;
            coach.transform.localRotation = Quaternion.identity;
            if (room.coachSeatHeight > 0) coach.SetSeatHeight(room.coachSeatHeight);

            cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            cam.fieldOfView = 50;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Ink;
            if (cam.GetComponent<AspectLetterbox>() == null) cam.gameObject.AddComponent<AspectLetterbox>();
            director = cam.gameObject.AddComponent<CameraDirector>();
            director.cam = cam;
            director.room = room;
            director.Cut(Shot.Wide, 0);

            Light key = null;
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { key = l; break; }
            if (key == null)
            {
                key = new GameObject("Directional Light").AddComponent<Light>();
                key.type = LightType.Directional;
                key.transform.rotation = Quaternion.Euler(50, -30, 0);
            }
            lighting = gameObject.AddComponent<LightingRig>();
            lighting.key = key;
            lighting.cam = cam;
            if (room.fx != null) lighting.UseRoom(room.fx);
            RoomPostProcessing.Enable(cam, room);

            Hud = HudView.Create(transform);
            images = gameObject.AddComponent<ImageCache>();
            audioLibrary = gameObject.AddComponent<AudioLibrary>();
            // AudioMixer Master > Voice, SFX (−6 dB), Music; slider awal dari display.json, lalu dari Operator Panel.
            AudioMix.SetVolumes(Settings.voiceVolume, Settings.sfxVolume, Settings.musicVolume);
            sfx = gameObject.AddComponent<SfxPlayer>();
            giftFx = gameObject.AddComponent<GiftFx>();
            giftFx.cam = cam;

            var voiceGo = new GameObject("CoachVoice");
            voiceGo.transform.SetParent(coach.Head, false);
            var source = voiceGo.AddComponent<AudioSource>();
            source.outputAudioMixerGroup = AudioMix.Group(AudioMix.VoiceGroup);
            source.playOnAwake = false;
            source.spatialBlend = 0; // 2D: loudness tetap (sudah dinormalisasi -16 LUFS).
            voiceGo.SetActive(false);
            voice = voiceGo.AddComponent<CoachVoice>();
            voice.source = source;
            voice.coach = coach;
            voice.library = audioLibrary;
            voice.bootstrap = () => data;
            // Ducking: sidechain Duck Volume di mixer; tanpa itu, CoachVoice/SfxPlayer men-duck dari kode.
            var mixerDucks = AudioMix.Mixer != null && sfx.library != null && sfx.library.mixerDucks;
            voice.duckDb = mixerDucks ? 0f : AudioMix.MusicDuckDb;
            sfx.voiceActive = () => voice.source != null && voice.source.isPlaying;
            if (catalog != null && catalog.music != null)
            {
                var music = gameObject.AddComponent<AudioSource>();
                music.clip = catalog.music;
                music.loop = true;
                music.volume = voice.musicVolume;
                music.outputAudioMixerGroup = AudioMix.Group(AudioMix.MusicGroup);
                music.spatialBlend = 0;
                music.Play();
                voice.music = music;
            }
            voiceGo.SetActive(true);
            coach.SetVoiceSource(source);
            director.coachFocus = coach.Head;
            voice.LineStarted += (req, text, seconds) =>
            {
                Hud.ShowBubble(req.Header ?? "Coach Xuphir", text, seconds + 1.2f);
                if (req.Priority != VoicePriority.Turn && Sequencer.ActiveTurnId == null && coach.Current == CoachGesture.Idle)
                    coach.Play(CoachGesture.Talk);
            };

            Presenter = gameObject.AddComponent<TurnPresenter>();
            Presenter.room = room;
            Presenter.coach = coach;
            Presenter.director = director;
            Presenter.hud = Hud;
            Presenter.voice = voice;
            Presenter.sfx = sfx;
            // Studio potret avatar (layer Portrait, tidak terlihat kamera utama) untuk kartu dan Wall of Legend.
            portraits = AvatarPortraitRenderer.Create(transform, AvatarCatalog.Load());
            portraits.Warmup();
            cam.cullingMask &= ~AvatarPortraitRenderer.Mask;
            Presenter.portraits = portraits;
            Presenter.data = () => data;
            // Semua avatar dibuat sekali di sini (nonaktif); giliran hanya mengambil dan mengembalikan.
            var poolRoot = new GameObject("PlayerAvatars");
            poolRoot.transform.SetParent(room.transform, false);
            Avatars = poolRoot.AddComponent<PlayerAvatarPool>();
            Avatars.Build(AvatarCatalog.Load(), catalog != null ? catalog.playerAvatar : null, () => data);
            Stage = poolRoot.AddComponent<PlayerStage>();
            Stage.room = room;
            Stage.pool = Avatars;
            Presenter.stage = Stage;
            for (var i = 0; i < 2; i++)
            {
                CardViewBase card;
                if (catalog != null && catalog.card != null)
                {
                    card = Instantiate(catalog.card, room.transform);
                    card.gameObject.SetActive(false);
                }
                else
                {
                    card = CardView.Create(room.transform, "Card" + i);
                }
                card.portraits = portraits;
                card.portraitSlot = i;
                Presenter.cards[i] = card;
            }
            if (catalog != null && catalog.card is PlayerCardView glbCard && room.wallOfLegend != null)
                room.wallOfLegend.cardRenderer = LegendCardRenderer.Create(transform, glbCard, portraits);
            Sequencer = new TurnSequencer(Presenter, id => Connection.SendTurnDone(id));
        }

        private void Update()
        {
            // Script dikompilasi ulang saat Play (Unity: "Recompile And Continue Playing"): field non-serialisasi
            // jadi null dan Awake tidak dipanggil lagi. Koneksi WebSocket lama sudah mati, jadi hentikan Play.
            if (Connection == null || Sequencer == null)
            {
                StopAfterScriptReload();
                return;
            }
            var now = Time.realtimeSinceStartupAsDouble;
            var budget = 200;
            while (budget-- > 0 && Connection.TryDequeue(out var e)) Handle(e, now);
            Sequencer.Tick(now);

            if (musimBaruUntil > 0 && Time.time > musimBaruUntil)
            {
                musimBaruUntil = 0;
                Hud.EventEnded("musimbaru");
            }

            // Antrian kosong dan tidak ada giliran: Coach duduk santai; ada antrian lagi: tegak.
            if (Sequencer.ActiveTurnId != null) lastTurnActiveAt = Time.time;
            else if (queueLength == 0 && coach.Current == CoachGesture.Idle && Time.time - lastTurnActiveAt > 2.5f)
                coach.Play(CoachGesture.SitRelaxed);
            else if (queueLength > 0 && coach.Current == CoachGesture.SitRelaxed)
                coach.Play(CoachGesture.Idle);

            fps = Mathf.Lerp(fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            HandleKeys();
            if (Hud.DebugVisible) Hud.SetDebug(DebugText());
        }

        private void Handle(ConnectionEvent e, double now)
        {
            switch (e.Kind)
            {
                case ConnectionEventKind.Bootstrap:
                    data = e.Bootstrap;
                    Hud.SetBootstrap(data);
                    Sequencer.Timing = data.Turn;
                    audioLibrary.Configure(data, Connection);
                    if (!bootstrapped) room.draftBoard.SetTeams(data.Teams, Connection, data.AssetsBase, images);
                    if (room.banner != null) room.banner.SetSway(data.BannerSway);
                    bootstrapped = true;
                    break;
                case ConnectionEventKind.Connected:
                    lastError = null;
                    Hud.ClearEvents();
                    UpdateMood();
                    sessionActive = false;
                    Hud.SetSession(false);
                    // Server mengirim session.start tepat setelah tersambung bila sesi sudah jalan; kalau tidak,
                    // petunjuk ini tetap tampil sampai sesi dimulai.
                    sessionHint = $"Tersambung ke {Connection.HttpBase}, tapi sesi belum dimulai. Buka Operator Panel " +
                                  $"{Connection.HttpBase} → Mulai sesi, atau jalankan: npm run sim:1h -- --realtime";
                    Hud.SetStatus(sessionHint);
                    Debug.Log($"[CoachXuphir] WS connected to {Connection.WsUri}");
                    break;
                case ConnectionEventKind.Disconnected:
                    Sequencer.OnDisconnected();
                    voice.StopAll();
                    sessionActive = false;
                    Hud.SetStatus($"Terputus dari Game Server, menyambung ulang dalam {e.RetryIn:0.#} dtk…");
                    Debug.LogWarning($"[CoachXuphir] WS disconnected, retry in {e.RetryIn:0.#}s");
                    break;
                case ConnectionEventKind.Retrying:
                    Hud.SetStatus($"Game Server tidak terjangkau ({Connection.HttpBase}): {e.Text}. Coba lagi dalam {e.RetryIn:0.#} dtk. " +
                                  "Jalankan npm run dev atau npm run sim:1h -- --realtime.");
                    Debug.LogWarning($"[CoachXuphir] WS connect to {Connection.WsUri} failed ({e.Text}), retry in {e.RetryIn:0.#}s");
                    break;
                case ConnectionEventKind.Error:
                    lastError = e.Text;
                    break;
                case ConnectionEventKind.Message:
                    if (Settings.logMessages) Debug.Log($"[CoachXuphir] WS ← {e.Message.Type}");
                    Dispatch(e.Message, now);
                    break;
            }
        }

        private void Dispatch(DisplayMessage m, double now)
        {
            switch (m)
            {
                case TurnStartMsg ts:
                    Sequencer.OnTurnStart(ts, now);
                    break;
                case CardRevealMsg cr:
                    Sequencer.OnCardReveal(cr, now);
                    break;
                case TurnResultMsg tr:
                    Sequencer.OnTurnResult(tr, now);
                    break;
                case TurnSkipMsg sk:
                    Sequencer.OnTurnSkip(sk.TurnId);
                    break;
                case QueueUpdateMsg q:
                    Hud.SetQueue(q);
                    queueLength = q.Length;
                    break;
                case LeaderboardMsg lb:
                    Hud.SetTop3(lb);
                    break;
                case LegendAddMsg la:
                    room.wallOfLegend.Add(la.Legend, data, Sequencer.ActiveTurnId != null);
                    break;
                case EnergyMsg en:
                    // Server mengosongkan bar begitu penuh (event acak dimulai), jadi "penuh" terlihat sebagai turun ke 0.
                    if (en.Percent == 0 && lastEnergy > 0 && (lastEnergy >= 80 || Time.time - lastEventStart < 1f)) sfx.Play(SfxId.EnergyFull);
                    lastEnergy = en.Percent;
                    Hud.SetEnergy(en.Percent);
                    break;
                case AudioVolumeMsg av:
                    AudioMix.SetVolumes(av.Voice, av.Sfx, av.Music);
                    break;
                case EventStartMsg es:
                    OnEventStart(es, now);
                    break;
                case EventEndMsg ee:
                    Hud.EventEnded(ee.Name);
                    UpdateMood();
                    SayAmbient(ee.LineId, now);
                    break;
                case FxGiftMsg fx:
                    giftFx.Burst(fx.Size);
                    sfx.Play(fx.Size == "big" ? SfxId.GiftBig : SfxId.GiftSmall, fx.Size == "medium" ? 1.2f : 1f);
                    Hud.ShowToast($"{Ui.Clip(fx.Name, 20)} kirim {fx.Coins} koin!", fx.Size == "big" ? 4f : 3f);
                    if (Sequencer.Phase == TurnPhase.None || Sequencer.Phase == TurnPhase.Entering) coach.Play(CoachGesture.Surprised);
                    break;
                case CoachSayMsg say:
                    OnCoachSay(say, now);
                    break;
                case LinesUpdateMsg lu:
                    if (data != null) audioLibrary.UpdateLines(lu.Lines);
                    Debug.Log($"[CoachXuphir] kalimat dimuat ulang: {lu.Lines.Count}");
                    break;
                case SessionMsg s:
                    sessionActive = s.Started;
                    if (s.Started) Hud.SetStatus("");
                    Hud.SetSession(s.Started, s.Started ? null : "Sesi selesai. Makasih sudah nonton!");
                    room.draftBoard.ResetPicks();
                    if (!s.Started) Presenter.ClearStanding();
                    break;
            }
        }

        private void OnEventStart(EventStartMsg es, double now)
        {
            lastEventStart = Time.time;
            if (es.Name == "musimbaru")
            {
                // Musim Baru tanpa durasi: tanda sebentar, Top 3 direset lewat leaderboard.update.
                Hud.EventStarted(es.Name, null);
                musimBaruUntil = Time.time + 6f;
                Presenter.ClearStanding();
                room.draftBoard.ResetPicks();
            }
            else
            {
                Hud.EventStarted(es.Name, es.DurationMs.HasValue ? now + es.DurationMs.Value / 1000.0 : (double?)null);
            }
            UpdateMood();
            SayAmbient(es.LineId, now);
        }

        private void OnCoachSay(CoachSayMsg say, double now)
        {
            if (say.Reason == "idle")
            {
                if (Sequencer.ActiveTurnId != null) return;
                coach.Play(CoachGesture.SitRelaxed);
                voice.Say(new VoiceRequest { LineId = say.LineId, Priority = VoicePriority.Idle, Header = "Coach Xuphir" });
                return;
            }
            if (say.Reason == "limit") coach.Play(CoachGesture.ShakeHead);
            SayAmbient(say.LineId, now);
        }

        /// <summary>
        /// Kalimat di luar giliran (terima kasih gift, limit, event). Saat giliran berjalan, kalimat
        /// hanya dimulai bila selesai sebelum titik timeline berikutnya, supaya tidak menggeser suara giliran.
        /// </summary>
        private void SayAmbient(string lineId, double now)
        {
            if (string.IsNullOrEmpty(lineId)) return;
            var req = new VoiceRequest { LineId = lineId, Priority = VoicePriority.Ambient, Header = "Coach Xuphir", MaxWait = 6 };
            if (Sequencer.ActiveTurnId != null)
            {
                var tl = Sequencer.Timeline;
                req.FinishBy = now < tl.IntroAt ? tl.IntroAt : now < tl.ResultAt ? tl.ResultAt : double.NaN;
            }
            voice.Say(req);
        }

        private void UpdateMood()
        {
            var ngamuk = Hud.EventActive("ngamuk");
            lighting.SetMood(ngamuk ? Mood.Ngamuk : Hud.EventActive("happyhour") ? Mood.HappyHour : Mood.Normal);
            coach.SetBaseExpression(ngamuk ? CoachExpression.Marah : CoachExpression.Normal);
        }

        private void HandleKeys()
        {
            // Input Manager lama + Input System aktif bersamaan (Active Input Handling: Both).
            try
            {
                if (Input.GetKeyDown(KeyCode.F1)) Hud.DebugVisible = !Hud.DebugVisible;
            }
            catch (System.InvalidOperationException)
            {
                // Proyek di-set ke Input System saja: hotkey debug tidak tersedia, gunakan -debug.
            }
        }

        private string DebugText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"FPS {fps:0}   target {Application.targetFrameRate}");
            var ws = Connection.State == ConnectionState.Connected ? "<color=#4ADE80>●</color> WS tersambung"
                : Connection.State == ConnectionState.Connecting ? "<color=#FACC15>●</color> WS menyambung"
                : "<color=#F87171>●</color> WS terputus";
            sb.AppendLine($"{ws}  {Connection.WsUri}  reconnect {Connection.Reconnects}");
            var lastAgo = Connection.LastMessageType != null ? (System.DateTime.UtcNow - Connection.LastMessageAt).TotalSeconds : -1;
            sb.AppendLine($"Pesan masuk {Connection.MessagesReceived}  keluar {Connection.MessagesSent}" +
                          (lastAgo >= 0 ? $"  terakhir {Connection.LastMessageType} {lastAgo:0.0} dtk lalu" : "  belum ada pesan"));
            sb.AppendLine($"Antrian {queueLength}   Coach {coach.Current}");
            sb.AppendLine($"Sesi {(sessionActive ? "aktif" : "-")}   giliran {Sequencer.ActiveTurnId?.ToString() ?? "-"} ({Sequencer.Phase})");
            sb.AppendLine($"turn.done {Sequencer.DoneSent}  (dipaksa deadline {Sequencer.ForcedDone})");
            sb.AppendLine($"Suara: antre {voice.Scheduler.QueueCount}  dibuang {voice.Scheduler.Dropped}");
            sb.AppendLine($"Audio {audioLibrary.Loaded}/{audioLibrary.Total}  gagal {audioLibrary.Failed}");
            sb.AppendLine($"Avatar aktif {Avatars.ActiveCount}/{Avatars.maxActive} (maks {Avatars.MaxActiveSeen}, pool {Avatars.Capacity}" +
                          $"{(Avatars.UsesCatalog ? "" : " placeholder")})  duduk {Presenter.Seated}  menunggu {Stage.Waiting}   Legend {room.wallOfLegend.Count}");
            sb.AppendLine($"Kamera {director.Current}   Mood {lighting.Current}");
            if (portraits != null)
                sb.AppendLine($"Potret avatar {portraits.LastMs:0.0} ms (maks {portraits.MaxMs:0.0})  giliran ini {portraits.TurnRenders}x (maks {portraits.MaxTurnRenders}x, per kartu maks {portraits.MaxCardRenders}x)  total {portraits.RenderCount}  RT {portraits.AllocatedTextures}");
            if (sfx != null)
                sb.AppendLine($"SFX aktif {sfx.Active}/{sfx.SourceCount} (maks {sfx.MaxActive})  diputar {sfx.PlayCount}  cooldown {sfx.SkippedCooldown}  dicuri {sfx.Stolen}  " +
                              $"mixer {(AudioMix.Mixer != null ? "ya" : "tidak")}  vol V/S/M {AudioMix.Voice:0.00}/{AudioMix.Sfx:0.00}/{AudioMix.Music:0.00}");
            if (!string.IsNullOrEmpty(lastError)) sb.AppendLine("Error terakhir: " + lastError);
            sb.Append("F1: sembunyikan");
            return sb.ToString();
        }

        private void StopAfterScriptReload()
        {
            enabled = false;
            Debug.LogWarning("[CoachXuphir] Script dikompilasi ulang saat Play; klien display dihentikan. Tekan Play lagi.");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        private void OnDestroy()
        {
            Connection?.Dispose();
        }
    }
}
