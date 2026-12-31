using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir.Promo
{
    /// <summary>
    /// Sutradara video promo VT 5 (scene PromoVT5). Membangun ruangan, Coach, Sarjana, kartu, dan overlay
    /// sendiri — tanpa Game Server — lalu memutar docs/vt/vt5/vt5_timeline.json detik demi detik:
    /// kamera, aksi karakter/prop, teks layar, subtitle, dan audio yang sudah dicampur per sampel.
    /// Data dipaksa dari timeline (username, kartu Rookie 52 → Prospect 61, tim DEWI), tidak acak.
    ///
    /// Saat direkam (env XUPHIR_PROMO_WAIT=1) sutradara menunggu <see cref="Roll"/> dari PromoVT5Recorder
    /// supaya frame pertama rekaman = detik 0; jam promo = nomor frame / fps (Recorder mengunci frame rate).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class PromoDirector : MonoBehaviour
    {
        public static PromoDirector Instance { get; private set; }

        [Header("Timeline")]
        [Tooltip("Kosong = <repo>/docs/vt/vt5/vt5_timeline.json")]
        public string timelinePath;
        [Tooltip("A, B, atau C (env XUPHIR_PROMO_HOOK menimpa).")]
        public string hook = "A";

        [Header("Aset (diisi menu Coach Xuphir → Promo VT5 → Bangun scene)")]
        public GameObject sarjanaPrefab;
        public GameObject sarjana2Prefab;
        public GameObject togaPrefab;
        public GameObject ijazahPrefab;
        public GameObject amplopPrefab;
        public GameObject moneyPrefab;
        public Texture2D faceOrangDalam;
        public Texture2D faceOrangDalamBicara;

        public PromoTimeline Timeline { get; private set; }
        public PromoAudioMix Mix { get; private set; }
        public PromoOverlay Overlay { get; private set; }
        public bool Ready { get; private set; }
        public bool Rolling { get; private set; }
        public bool Finished { get; private set; }
        public int Frame { get; private set; }
        public float T { get; private set; }
        public int TotalFrames => Mathf.RoundToInt(Timeline != null ? Timeline.Duration * Timeline.Fps : 1800);
        public string FailReason { get; private set; }
        public readonly List<string> Log = new List<string>();

        public bool WaitForRoll => Environment.GetEnvironmentVariable("XUPHIR_PROMO_WAIT") == "1";

        // dunia
        private RoomView room;
        private CoachViewBase coach;
        private BlockyCoachView blockyCoach;
        private PromoPose coachPose;
        private PropAttach coachProps;
        private Camera cam;
        private CameraDirector shots;
        private BootstrapData data;
        private PlayerCardView card;
        private AvatarPortraitRenderer portraits;
        private AudioSource audioSource;
        private Light bannerLight;
        private Texture2D crackTex;
        private GameObject crackQuad;

        private sealed class Actor
        {
            public string Id;
            public GameObject Go;
            public BlockyPlayerView View;
            public PromoPose Pose;
            public PropAttach Props;
            public Walk Walk;
        }

        private sealed class Walk
        {
            public List<Vector3> Points;
            public float From, Until;
            public Quaternion? EndFacing;
            public float Length;
        }

        private Actor sarjana, sarjana2;
        private List<IDictionary<string, object>> actions;
        private int nextAction;
        private int rollFrame;
        private Texture2D faceNormal, faceBicara;
        private readonly List<(Transform t, Vector3 v, Vector3 spin, float until)> money = new List<(Transform, Vector3, Vector3, float)>();
        private readonly List<(Transform t, float from, float until, Vector3 start)> sweat = new List<(Transform, float, float, Vector3)>();
        private (float from, float until, Vector3 a, Quaternion ra, Vector3 b, Quaternion rb, Vector3 sa, Vector3 sb)? cardFly;
        private float bannerGlowFrom = -1, bannerGlowUntil = -1;
        private float swayUntil = -1;
        private float neonUntil = -1;
        private float baseSwayAmp, baseSwayPeriod;
        private bool cardInHand;
        private float cardInHandUntil, crackAt = -1;
        private readonly Dictionary<string, (Vector3 pos, Quaternion rot, float fov)> poseCache = new Dictionary<string, (Vector3, Quaternion, float)>();

        private void Awake()
        {
            Instance = this;
            Application.runInBackground = true;
            var envHook = Environment.GetEnvironmentVariable("XUPHIR_PROMO_HOOK");
            if (!string.IsNullOrEmpty(envHook)) hook = envHook;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private IEnumerator Start()
        {
            var repo = PromoTimeline.DefaultRepoRoot();
            var path = string.IsNullOrEmpty(timelinePath) ? PromoTimeline.DefaultPath(repo) : timelinePath;
            try
            {
                Timeline = PromoTimeline.Load(path, hook, repo);
            }
            catch (Exception e)
            {
                Fail($"timeline tidak terbaca ({path}): {e.Message}");
                yield break;
            }
            Debug.Log($"[Promo] {Timeline.Shots.Count} shot, hook {Timeline.Hook} ({Timeline.HookLabel}), {path}");
            data = BootstrapData.Defaults();
            LoadTeams(Path.Combine(repo, "config", "teams.json"));
            BuildWorld();
            actions = Timeline.AllActions();
            Overlay = PromoOverlay.Create(transform, Timeline);

            Mix = BuildMixPlan();
            yield return Mix.Load();
            Mix.Build();
            foreach (var err in Mix.Errors) Note("AUDIO: " + err);
            Overlay.BuildSubtitles(Timeline, id => Timeline.Voices.TryGetValue(id, out var v) ? Mix.Length(Timeline.Resolve(v.File)) : 0);
            foreach (var v in Overlay.SafeViolations) Note("AREA AMAN: " + v);
            Note($"audio: {Mix.MeasuredLufs:0.00} LUFS, puncak {Mix.PeakDbfs:0.00} dBFS, gain {Mix.AppliedGainDb:+0.0;-0.0} dB");
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.clip = Mix.ToClip();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0;
            audioSource.volume = 1;
            audioSource.mute = Environment.GetEnvironmentVariable("XUPHIR_PROMO_MUTE") == "1";
            WriteDebug();

            // Kartu di tangan Coach (hook C) harus sudah terbuka di frame 0: putar reveal sebelum rekaman.
            if (NeedsCardInHand())
            {
                ShowCardInstant("rookie");
                var t0 = Time.realtimeSinceStartup;
                while (card.Busy && Time.realtimeSinceStartup - t0 < 6f) yield return null;
            }
            ApplyFrameZeroState();
            Ready = true;
            Debug.Log("[Promo] siap" + (WaitForRoll ? ", menunggu Roll() dari perekam" : ""));
            if (!WaitForRoll) Roll();
        }

        private void Fail(string why)
        {
            FailReason = why;
            Note("GAGAL: " + why);
            Debug.LogError("[Promo] " + why);
        }

        private void Note(string s)
        {
            Log.Add(s);
            Debug.Log("[Promo] " + s);
        }

        /// <summary>Mulai detik 0 di frame ini (audio ikut mulai di frame yang sama).</summary>
        public void Roll()
        {
            if (!Ready || Rolling) return;
            Rolling = true;
            rollFrame = Time.frameCount;
            Frame = 0;
            T = 0;
            audioSource.Play();
            Step(0);
        }

        // ---- Dunia --------------------------------------------------------------------------------

        private void LoadTeams(string file)
        {
            try
            {
                var o = Json.Parse(File.ReadAllText(file)).AsObj();
                foreach (var x in o.Arr("teams"))
                {
                    var d = x.AsObj();
                    data.Teams.Add(new TeamInfo { Id = d.Str("id"), Name = d.Str("name"), Color = d.Str("color"), Rival = d.Str("rival"), Plaque = d.Int("plaque") });
                }
            }
            catch (Exception e)
            {
                Note("teams.json tidak terbaca: " + e.Message);
            }
        }

        private void BuildWorld()
        {
            var catalog = PrefabCatalog.Load();
            room = catalog != null && catalog.room != null ? Instantiate(catalog.room) : PlaceholderFactory.BuildRoom();
            room.name = "Room";
            coach = catalog != null && catalog.coach != null ? Instantiate(catalog.coach) : PlaceholderFactory.BuildCoach();
            coach.name = "Coach";
            coach.transform.SetParent(room.coachSpot, false);
            coach.transform.localPosition = Vector3.zero;
            coach.transform.localRotation = Quaternion.identity;
            if (room.coachSeatHeight > 0) coach.SetSeatHeight(room.coachSeatHeight);
            blockyCoach = coach as BlockyCoachView;
            coachPose = coach.gameObject.AddComponent<PromoPose>();
            coachPose.Init();
            coachPose.Clock = () => T;
            coachProps = coach.gameObject.AddComponent<PropAttach>();
            coachProps.handPosition = new Vector3(0, -0.25f, 0.09f);
            coachProps.ijazahPrefab = ijazahPrefab;
            coachProps.amplopPrefab = amplopPrefab;
            if (blockyCoach != null && blockyCoach.face != null)
            {
                faceNormal = blockyCoach.face.normal;
                faceBicara = blockyCoach.face.bicara;
            }

            cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Ink;
            shots = cam.gameObject.AddComponent<CameraDirector>();
            shots.cam = cam;
            shots.room = room;
            shots.enabled = false; // kamera promo digerakkan sutradara, bukan CameraDirector
            shots.coachFocus = coach.Head;

            Light key = null;
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) { key = l; break; }
            if (key == null)
            {
                key = new GameObject("Directional Light").AddComponent<Light>();
                key.type = LightType.Directional;
                key.transform.rotation = Quaternion.Euler(50, -30, 0);
            }
            var lighting = gameObject.AddComponent<LightingRig>();
            lighting.key = key;
            lighting.cam = cam;
            if (room.fx != null) lighting.UseRoom(room.fx);
            RoomPostProcessing.Enable(cam, room);

            portraits = AvatarPortraitRenderer.Create(transform, AvatarCatalog.Load());
            portraits.Warmup();
            cam.cullingMask &= ~AvatarPortraitRenderer.Mask;
            if (catalog != null && catalog.card is PlayerCardView glbCard)
            {
                card = Instantiate(glbCard, room.transform);
                card.name = "PromoCard";
                card.portraits = portraits;
                card.portraitSlot = 0;
                card.gameObject.SetActive(false);
            }
            else Note("PrefabCatalog tidak punya kartu glb (PlayerCardView); shot kartu kosong.");

            if (room.draftBoard != null) room.draftBoard.SetTeams(data.Teams, null, data.AssetsBase, null);
            if (room.banner != null)
            {
                baseSwayAmp = room.banner.amplitude;
                baseSwayPeriod = room.banner.period;
                var b = BannerBounds();
                bannerLight = new GameObject("PromoBannerGlow").AddComponent<Light>();
                bannerLight.type = LightType.Point;
                bannerLight.color = new Color(1f, 0.35f, 0.25f);
                bannerLight.range = 2.6f;
                bannerLight.intensity = 0;
                bannerLight.transform.position = b.center + Inward(b.center, Vector3.forward) * 0.55f;
                Note($"banner {b.center} ukuran {b.size}, renderer {(room.banner.GetComponentInChildren<Renderer>() != null ? room.banner.GetComponentInChildren<Renderer>().name : "-")}");
            }

            sarjana = SpawnActor("sarjana", sarjanaPrefab, Timeline.Avatar, true, HandProp.Ijazah);
            sarjana2 = SpawnActor("sarjana2", sarjana2Prefab, Timeline.Avatar2, true, HandProp.None);
            if (sarjana2 != null) sarjana2.Go.SetActive(false);
        }

        private Actor SpawnActor(string id, GameObject prefab, string avatarId, bool hat, HandProp hand)
        {
            var catalog = AvatarCatalog.Load();
            AvatarCatalog.Entry entry = null;
            if (catalog != null) foreach (var e in catalog.avatars) if (e != null && e.id == avatarId) entry = e;
            GameObject go;
            if (prefab != null) go = Instantiate(prefab, room.transform);
            else if (entry != null && entry.prefab != null) go = Instantiate(entry.prefab.gameObject, room.transform);
            else
            {
                Note($"avatar {avatarId} tidak ditemukan");
                return null;
            }
            go.name = "Promo_" + id;
            var view = go.GetComponent<BlockyPlayerView>();
            if (view != null && view.face != null && entry != null)
            {
                if (entry.faceNormal != null) view.face.normal = entry.faceNormal;
                if (entry.faceSenang != null) view.face.senang = entry.faceSenang;
                if (entry.faceKecewa != null) view.face.kecewa = entry.faceKecewa;
                if (entry.faceKaget != null) view.face.kaget = entry.faceKaget;
            }
            if (view != null && room.playerSeatHeight > 0) view.SetSeatHeight(room.playerSeatHeight);
            var props = go.GetComponent<PropAttach>();
            if (props == null)
            {
                props = go.AddComponent<PropAttach>();
                props.togaPrefab = togaPrefab;
                props.ijazahPrefab = ijazahPrefab;
                props.amplopPrefab = amplopPrefab;
                props.hat = hat;
                props.hand = hand;
            }
            props.FindBones();
            var pose = go.AddComponent<PromoPose>();
            pose.Init();
            pose.Clock = () => T;
            return new Actor { Id = id, Go = go, View = view, Pose = pose, Props = props };
        }

        private Bounds BannerBounds()
        {
            var r = room.banner != null ? room.banner.GetComponentInChildren<Renderer>() : null;
            return r != null ? r.bounds : new Bounds(new Vector3(-1.2f, 2.3f, -2.45f), new Vector3(1.4f, 0.4f, 0.02f));
        }

        // ---- Rencana audio ------------------------------------------------------------------------

        private PromoAudioMix BuildMixPlan()
        {
            var tl = Timeline;
            var mix = new PromoAudioMix
            {
                Duration = tl.Duration,
                MusicFile = tl.Resolve(tl.MusicFile),
                MusicPoints = tl.MusicPoints,
                TargetLufs = tl.TargetLufs,
                PeakDb = tl.PeakDb,
                VoiceGainDb = tl.VoiceGainDb,
                SfxGainDb = tl.SfxGainDb,
                MusicGainDb = tl.MusicGainDb,
                DuckDb = tl.DuckDb,
                DuckAttack = tl.DuckAttack,
                DuckRelease = tl.DuckRelease,
            };
            foreach (var (cue, v) in tl.AllVoices())
                mix.Events.Add(new PromoAudioMix.Event { Kind = "voice", Id = v.Id, File = tl.Resolve(v.File), At = cue.At, GainDb = cue.GainDb, Speaker = v.Speaker });
            foreach (var s in tl.Shots)
                foreach (var c in s.Sfx) AddSfx(mix, c.Id, c.At, c.GainDb);
            // Suara kartu: cue reveal dihitung dari CardRevealTimeline yang sama dengan animasi kartu.
            foreach (var a in tl.AllActions())
            {
                if (a.Str("do") != "card.reveal" || !a.Bool("sfx", true)) continue;
                var cd = tl.Card(a.Str("card"));
                if (cd == null) continue;
                var at = (float)a.Num("at");
                var revealTl = CardRevealTimeline.For(cd.Tier, false, (float)a.Num("seconds", 5));
                var stats = new List<int>();
                foreach (var id in PlayerCardView.StatOrder) stats.Add(cd.Stat(id));
                var cues = new List<RevealCue>();
                revealTl.Cues(stats, cues);
                foreach (var c in cues) AddSfx(mix, c.Id, at + c.Time, 0);
            }
            // Langkah kaki: model kecil animator (fase langkah, bobot jalan, duduk) disimulasikan per frame.
            foreach (var step in PredictFootsteps())
            {
                if (tl.FootstepFiles.Count == 0) break;
                var file = tl.FootstepFiles[step.index % tl.FootstepFiles.Count];
                mix.Events.Add(new PromoAudioMix.Event { Kind = "footstep", Id = "footstep", File = tl.Resolve(file), At = step.at, GainDb = tl.FootstepGainDb });
            }
            return mix;
        }

        private void AddSfx(PromoAudioMix mix, string id, float at, float gainDb)
        {
            if (id == null) return;
            if (!Timeline.SfxFiles.TryGetValue(id, out var file))
            {
                Note($"SFX \"{id}\" tidak ada di tabel sfx timeline");
                return;
            }
            mix.Events.Add(new PromoAudioMix.Event { Kind = "sfx", Id = id, File = Timeline.Resolve(file), At = at, GainDb = gainDb });
        }

        private List<(float at, int index)> PredictFootsteps()
        {
            var steps = new List<(float, int)>();
            if (sarjana?.View == null || sarjana.View.animator == null) return steps;
            var anim = sarjana.View.animator;
            var fps = Timeline.Fps;
            var dt = 1f / fps;
            double phase = anim.WalkPhase;
            var lastStep = (int)Math.Floor(phase / Math.PI);
            float walkW = 0, sit = 0;
            var seated = false;
            var sad = false;
            var n = 0;
            var walks = new List<(float from, float until, float speed, bool sad)>();
            var seatEvents = new List<(float at, bool seated, bool sad)>();
            var pos = Vector3.zero;
            foreach (var a in actions)
            {
                var who = a.Str("do");
                var at = (float)a.Num("at");
                if (who == "sarjana.place") seatEvents.Add((at, a.Bool("sit"), false));
                else if (who == "sarjana.sit") seatEvents.Add((at, true, false));
                else if (who == "sarjana.stand") seatEvents.Add((at, false, a.Bool("sad")));
                else if (who == "sarjana.walk")
                {
                    var len = WalkLength(a);
                    var until = (float)a.Num("until", at + 1);
                    walks.Add((at, until, len / Mathf.Max(0.05f, until - at), a.Bool("sad")));
                }
            }
            var total = TotalFrames;
            for (var f = 0; f < total; f++)
            {
                var t = f / (float)fps;
                foreach (var e in seatEvents)
                    if (Mathf.Abs(e.at - t) < dt * 0.5f || e.at > t - dt && e.at <= t)
                    {
                        seated = e.seated;
                        sad = e.sad;
                    }
                float speed = 0;
                foreach (var w in walks)
                    if (t >= w.from && t < w.until)
                    {
                        speed = w.speed;
                        seated = false;
                    }
                var target = seated ? 1f : 0f;
                var secs = target < sit && sad ? anim.sadStandSeconds : anim.sitSeconds;
                sit = Mathf.MoveTowards(sit, target, dt / Mathf.Max(0.05f, secs));
                var moving = speed > 0.05f;
                walkW = Mathf.MoveTowards(walkW, moving ? 1 : 0, dt * 6);
                phase += dt * speed / Mathf.Max(0.05f, anim.stride) * Math.PI;
                var step = (int)Math.Floor(phase / Math.PI);
                if (step != lastStep)
                {
                    lastStep = step;
                    var walking = speed > 0.05f && walkW > 0.5f && sit < 0.1f;
                    if (walking) steps.Add((t, n++));
                }
            }
            return steps;
        }

        // ---- Kondisi frame 0 dan aksi -------------------------------------------------------------

        private bool NeedsCardInHand()
        {
            foreach (var a in actions) if (a.Str("do") == "card.inHand") return true;
            return false;
        }

        private void ApplyFrameZeroState()
        {
            room.SetDoor(false, 0);
            if (sarjana2 != null) sarjana2.Go.SetActive(false);
            nextAction = 0;
        }

        private void Update()
        {
            if (!Rolling || Finished) return;
            Frame = Time.frameCount - rollFrame;
            if (Frame >= TotalFrames)
            {
                Finished = true;
                if (audioSource != null) audioSource.Stop();
                Debug.Log($"[Promo] selesai: {Frame} frame");
                return;
            }
            Step(Frame / (float)Timeline.Fps);
        }

        private void Step(float t)
        {
            T = t;
            while (nextAction < actions.Count && (float)actions[nextAction].Num("at") <= t + 1e-4f)
            {
                var a = actions[nextAction++];
                try
                {
                    Do(a, t);
                }
                catch (Exception e)
                {
                    Note($"aksi {a.Str("do")} @ {a.Num("at"):0.00}: {e.Message}");
                }
            }
            UpdateWalks(t);
            UpdateFx(t);
            if (blockyCoach != null) coach.SetTalkLevel(Mix.TalkLevel("coach", t));
            Overlay.Apply(t);
        }

        private void LateUpdate()
        {
            if (Timeline == null || room == null) return;
            UpdateCamera(T);
            UpdateCardInHand(T);
        }

        private Actor ActorOf(string id) => id == "sarjana2" ? sarjana2 : id == "sarjana" ? sarjana : null;

        private void Do(IDictionary<string, object> a, float t)
        {
            var what = a.Str("do") ?? "";
            var at = (float)a.Num("at");
            var until = (float)a.Num("until", -1);
            var dot = what.IndexOf('.');
            var subject = dot > 0 ? what.Substring(0, dot) : what;
            var verb = dot > 0 ? what.Substring(dot + 1) : "";
            switch (what)
            {
                case "reset":
                    ResetScene();
                    return;
                case "coach.expression":
                {
                    var e = ParseEnum(a.Str("value"), CoachExpression.Normal);
                    coach.SetBaseExpression(e);
                    coach.SetExpression(e, 0);
                    return;
                }
                case "coach.face":
                    SetOrangDalamFace(a.Str("value") == "orangdalam");
                    return;
                case "coach.gesture":
                    coach.Play(ParseEnum(a.Str("value"), CoachGesture.Idle));
                    return;
                case "coach.pose":
                {
                    var v = a.Str("value");
                    Func<Vector3> aim = null;
                    if (v == "pointBanner")
                    {
                        var b = BannerBounds().center;
                        aim = () => b;
                        SetCoachStanding(true, until);
                    }
                    if (v == "holdCard") aim = () => card != null ? card.transform.position + Vector3.down * 0.25f : coachPose.HeadPos;
                    if (v == "read") StartCoroutine(HoldMapForReading());
                    coachPose.Play(v, until, aim);
                    return;
                }
                case "coach.nod":
                    coach.Nod();
                    coachPose.Nod();
                    return;
                case "coach.look":
                {
                    var target = a.Str("target");
                    coach.LookAt(LookPoint(target));
                    return;
                }
                case "prop.attach":
                {
                    var actor = ActorOf(a.Str("who"));
                    if (actor == null) return;
                    actor.Props.SetHat(true);
                    actor.Props.SetHandProp(ParseEnum(a.Str("prop"), HandProp.Ijazah));
                    return;
                }
                case "prop.drop":
                    ActorOf(a.Str("who"))?.Props.DropDiploma();
                    return;
                case "prop.give":
                {
                    var kind = ParseEnum(a.Str("prop"), HandProp.Ijazah);
                    var from = a.Str("from") == "coach" ? coachProps : ActorOf(a.Str("from"))?.Props;
                    var to = a.Str("to") == "coach" ? coachProps : ActorOf(a.Str("to"))?.Props;
                    from?.GiveTo(to, kind);
                    return;
                }
                case "prop.open":
                    coachProps.OpenDiploma();
                    return;
                case "prop.close":
                    coachProps.CloseDiploma();
                    return;
                case "prop.toDesk":
                {
                    var map = coachProps.Prop(HandProp.Ijazah);
                    if (map == null) return;
                    var spot = room.coachSpot;
                    var p = spot.position + spot.forward * 0.62f + spot.right * 0.25f;
                    p.y = DeskTopY() + 0.03f;
                    map.SetParent(room.transform, true);
                    map.SetPositionAndRotation(p, Quaternion.LookRotation(Vector3.up, spot.forward) * Quaternion.Euler(0, 0, 0));
                    return;
                }
                case "prop.swap":
                    ActorOf(a.Str("who"))?.Props.SwapHandProp(ParseEnum(a.Str("to"), HandProp.Amplop), (float)a.Num("seconds", 1));
                    return;
                case "prop.hide":
                {
                    var kind = ParseEnum(a.Str("prop"), HandProp.Amplop);
                    var p = coachProps.Prop(kind) ?? sarjana?.Props.Prop(kind);
                    if (p != null) p.gameObject.SetActive(false);
                    return;
                }
                case "card.reveal":
                    RevealCard(a.Str("card"), (float)a.Num("seconds", 5));
                    return;
                case "card.hide":
                    cardFly = null;
                    if (card != null) card.Hide(0);
                    if (crackQuad != null) crackQuad.SetActive(false);
                    cardInHand = false;
                    return;
                case "card.inHand":
                    cardInHand = true;
                    cardInHandUntil = until;
                    crackAt = (float)a.Num("crackAt", -1);
                    if (card != null) card.gameObject.SetActive(true);
                    return;
                case "card.fly":
                {
                    if (card == null) return;
                    var target = BoardPoint(a.Str("to"));
                    var b = room.draftBoard != null ? room.draftBoard.transform : room.transform;
                    var face = Quaternion.LookRotation(-b.forward, Vector3.up);
                    var normal = Inward(target, b.forward);
                    cardFly = (at, Mathf.Max(at + 0.2f, until), card.transform.position, card.transform.rotation,
                        target + normal * 0.08f, card.transform.rotation, card.transform.localScale, card.transform.localScale * 0.55f);
                    return;
                }
                case "board.flash":
                    room.draftBoard?.Flash(a.Str("team", Timeline.Team));
                    return;
                case "room.door":
                    room.SetDoor(a.Bool("open"), a.NumOrNull("seconds") is double s ? (float)s : -1f);
                    return;
                case "room.bannerSway":
                    if (room.banner != null)
                    {
                        room.banner.amplitude = (float)a.Num("amplitude", baseSwayAmp);
                        room.banner.period = (float)a.Num("period", baseSwayPeriod);
                        swayUntil = until;
                    }
                    return;
                case "room.bannerGlow":
                    bannerGlowFrom = at;
                    bannerGlowUntil = until;
                    return;
                case "room.neonBlink":
                    neonUntil = at + (float)a.Num("seconds", 0.2);
                    SetNeon(false);
                    return;
                case "fx.money":
                    Money(a.Str("where"));
                    return;
                case "fx.flash":
                    Overlay.Flash(at, (float)a.Num("seconds", 0.25));
                    return;
            }

            var actor2 = ActorOf(subject);
            if (actor2 == null)
            {
                Note($"aksi tidak dikenal: {what}");
                return;
            }
            switch (verb)
            {
                case "place":
                    Place(actor2, a.Str("where"), a.Bool("sit"));
                    return;
                case "walk":
                    StartWalk(actor2, a, at);
                    return;
                case "sit":
                    actor2.Walk = null;
                    actor2.View?.SetMoveSpeed(0);
                    actor2.View?.SetStanding(false);
                    actor2.View?.Play(AvatarGesture.Sit);
                    actor2.Go.transform.SetPositionAndRotation(room.Seat(0), room.SeatFacing(0));
                    return;
                case "stand":
                    actor2.View?.SetStanding(true);
                    actor2.View?.Play(a.Bool("sad") ? AvatarGesture.Sad : AvatarGesture.Idle);
                    return;
                case "expression":
                    actor2.View?.SetExpression(ParseEnum(a.Str("value"), PlayerExpression.Normal), 0);
                    return;
                case "pose":
                {
                    var v = a.Str("value");
                    Func<Vector3> aim = null;
                    if (v == "offer") aim = () => coachPose.Chest + Vector3.up * 0.05f;
                    actor2.Pose.Play(v, until, aim);
                    return;
                }
                case "sweat":
                    Sweat(actor2, at);
                    return;
                case "hide":
                    actor2.Go.SetActive(false);
                    return;
            }
            Note($"aksi tidak dikenal: {what}");
        }

        private static T ParseEnum<T>(string s, T def) where T : struct
            => !string.IsNullOrEmpty(s) && Enum.TryParse<T>(s, true, out var v) ? v : def;

        private void ResetScene()
        {
            if (sarjana != null)
            {
                sarjana.Go.SetActive(true);
                sarjana.Pose.Clear();
                sarjana.Props.ResetDrop();
                sarjana.Walk = null;
                sarjana.View?.SetMoveSpeed(0);
            }
            coachPose.Clear();
            SetCoachStanding(false, -1);
            SetOrangDalamFace(false);
            coach.ResetExpression();
            coach.LookAt(null);
            if (card != null) card.Hide(0);
            cardInHand = false;
            cardFly = null;
            if (crackQuad != null) crackQuad.SetActive(false);
            if (room.banner != null)
            {
                room.banner.amplitude = baseSwayAmp;
                room.banner.period = baseSwayPeriod;
            }
            room.SetDoor(false, 0);
        }

        private void SetCoachStanding(bool standing, float until)
        {
            if (blockyCoach == null || blockyCoach.animator == null) return;
            blockyCoach.animator.seated = !standing;
            standUntil = standing ? until : -1;
        }

        private float standUntil = -1;

        private void SetOrangDalamFace(bool on)
        {
            if (blockyCoach == null || blockyCoach.face == null) return;
            if (on && faceOrangDalam != null)
            {
                blockyCoach.face.normal = faceOrangDalam;
                blockyCoach.face.bicara = faceOrangDalamBicara != null ? faceOrangDalamBicara : faceOrangDalam;
            }
            else
            {
                blockyCoach.face.normal = faceNormal;
                blockyCoach.face.bicara = faceBicara;
            }
            blockyCoach.face.SetBaseExpression(CoachExpression.Normal);
            blockyCoach.face.SetExpression(CoachExpression.Normal, 0);
        }

        private IEnumerator HoldMapForReading()
        {
            yield return null;
            var map = coachProps.Prop(HandProp.Ijazah);
            var body = coachPose.Bones[PromoPose.Body];
            if (map == null || body == null) yield break;
            // Map terbuka di depan dada Coach, sampul ke arah penonton.
            var fwd = coach.transform.forward;
            var p = body.position + fwd * 0.42f + Vector3.up * 0.25f;
            map.SetParent(body, true);
            map.SetPositionAndRotation(p, Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(-12, 180, 0));
        }

        private float DeskTopY()
        {
            if (Physics.Raycast(room.coachSpot.position + room.coachSpot.forward * 0.6f + Vector3.up * 2f, Vector3.down, out var hit, 3f)) return hit.point.y;
            return 0.92f;
        }

        private Vector3? LookPoint(string target)
        {
            switch (target)
            {
                case "camera": return cam.transform.position;
                case "sarjana": return sarjana != null ? sarjana.Pose.HeadPos + Vector3.up * 0.2f : (Vector3?)null;
                case "door": return room.insidePoint != null ? room.insidePoint.position + Vector3.up * 1.2f : (Vector3?)null;
                case "banner": return BannerBounds().center;
                default: return null;
            }
        }

        // ---- Avatar --------------------------------------------------------------------------------

        private void Place(Actor actor, string where, bool sit)
        {
            actor.Go.SetActive(true);
            actor.Walk = null;
            actor.View?.SetMoveSpeed(0);
            var tr = actor.Go.transform;
            switch (where)
            {
                case "seat":
                    tr.SetPositionAndRotation(room.Seat(0), room.SeatFacing(0));
                    actor.View?.SetStanding(!sit);
                    actor.View?.Play(sit ? AvatarGesture.Sit : AvatarGesture.Idle);
                    break;
                case "outside":
                {
                    var from = room.outsidePoint != null ? room.outsidePoint.position : room.Seat(0) + Vector3.right * 2;
                    var to = room.insidePoint != null ? room.insidePoint.position : room.Seat(0);
                    tr.SetPositionAndRotation(from, Quaternion.LookRotation(Vector3.ProjectOnPlane(to - from, Vector3.up), Vector3.up));
                    actor.View?.SetStanding(true);
                    actor.View?.Play(AvatarGesture.Idle);
                    break;
                }
                case "doorway":
                {
                    var o = room.outsidePoint != null ? room.outsidePoint.position : Vector3.zero;
                    var i = room.insidePoint != null ? room.insidePoint.position : Vector3.zero;
                    var p = room.Doorway ?? Vector3.Lerp(o, i, 0.5f);
                    p = Vector3.Lerp(p, o, 0.35f);
                    tr.SetPositionAndRotation(p, Quaternion.LookRotation(Vector3.ProjectOnPlane(i - o, Vector3.up), Vector3.up));
                    actor.View?.SetStanding(true);
                    actor.View?.Play(AvatarGesture.Idle);
                    break;
                }
            }
        }

        private float WalkLength(IDictionary<string, object> a)
        {
            var pts = WalkPoints(a, sarjana != null ? sarjana.Go.transform.position : Vector3.zero, out _);
            return RoomView.Length(pts[0], pts);
        }

        private List<Vector3> WalkPoints(IDictionary<string, object> a, Vector3 start, out Quaternion? endFacing)
        {
            endFacing = null;
            var path = a.Str("path", "enter");
            var pts = new List<Vector3>();
            switch (path)
            {
                case "enter":
                {
                    var p = room.EnterPath(0);
                    pts.Add(room.outsidePoint != null ? room.outsidePoint.position : p[0]);
                    pts.AddRange(p);
                    endFacing = room.SeatFacing(0);
                    break;
                }
                case "leave":
                {
                    var seat = room.Seat(0);
                    var toward = room.insidePoint != null ? room.insidePoint.position : seat + Vector3.right;
                    var dir = Vector3.ProjectOnPlane(toward - seat, Vector3.up).normalized;
                    pts.Add(seat);
                    pts.Add(seat + dir * (float)a.Num("meters", 0.6));
                    break;
                }
                case "back":
                {
                    var seat = room.Seat(0);
                    var toward = room.insidePoint != null ? room.insidePoint.position : seat + Vector3.right;
                    var dir = Vector3.ProjectOnPlane(toward - seat, Vector3.up).normalized;
                    pts.Add(seat + dir * 0.55f);
                    pts.Add(seat + dir * 0.12f);
                    var coachDir = Vector3.ProjectOnPlane(room.coachSpot.position - seat, Vector3.up);
                    endFacing = Quaternion.LookRotation(coachDir, Vector3.up);
                    break;
                }
            }
            return pts;
        }

        private void StartWalk(Actor actor, IDictionary<string, object> a, float at)
        {
            var pts = WalkPoints(a, actor.Go.transform.position, out var facing);
            if (pts.Count < 2) return;
            var w = new Walk { Points = pts, From = at, Until = (float)a.Num("until", at + 2), EndFacing = facing };
            w.Length = RoomView.Length(pts[0], pts);
            actor.Walk = w;
            actor.Go.SetActive(true);
            actor.View?.SetStanding(true);
            actor.View?.Play(a.Bool("sad") ? AvatarGesture.Sad : AvatarGesture.Walk);
        }

        private void UpdateWalks(float t)
        {
            foreach (var actor in new[] { sarjana, sarjana2 })
            {
                var w = actor?.Walk;
                if (w == null) continue;
                var tr = actor.Go.transform;
                var dur = Mathf.Max(0.05f, w.Until - w.From);
                var k = Mathf.Clamp01((t - w.From) / dur);
                var d = k * w.Length;
                var pos = w.Points[0];
                var dir = tr.forward;
                for (var i = 1; i < w.Points.Count; i++)
                {
                    var seg = Vector3.Distance(w.Points[i - 1], w.Points[i]);
                    if (d <= seg || i == w.Points.Count - 1)
                    {
                        var u = seg > 1e-4f ? Mathf.Clamp01(d / seg) : 1;
                        pos = Vector3.Lerp(w.Points[i - 1], w.Points[i], u);
                        var flat = Vector3.ProjectOnPlane(w.Points[i] - w.Points[i - 1], Vector3.up);
                        if (flat.sqrMagnitude > 1e-6f) dir = flat.normalized;
                        break;
                    }
                    d -= seg;
                }
                var look = Quaternion.LookRotation(dir, Vector3.up);
                tr.SetPositionAndRotation(pos, Quaternion.Slerp(tr.rotation, look, 0.35f));
                actor.View?.SetMoveSpeed(k < 1 ? w.Length / dur : 0);
                if (k >= 1)
                {
                    if (w.EndFacing.HasValue) tr.rotation = w.EndFacing.Value;
                    actor.View?.SetMoveSpeed(0);
                    actor.View?.Play(AvatarGesture.Idle);
                    actor.Walk = null;
                }
            }
        }

        private void Sweat(Actor actor, float at)
        {
            var head = actor.Pose.Bones[PromoPose.Head];
            if (head == null) return;
            var drop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(drop.GetComponent<Collider>());
            drop.name = "Sweat";
            drop.transform.SetParent(head, false);
            var start = new Vector3(0.16f, 0.36f, 0.27f);
            drop.transform.localPosition = start;
            drop.transform.localScale = new Vector3(0.05f, 0.07f, 0.05f);
            drop.GetComponent<Renderer>().sharedMaterial = Mats.Lit(new Color(0.55f, 0.85f, 1f), new Color(0.2f, 0.4f, 0.6f), "Sweat");
            sweat.Add((drop.transform, at, at + 0.9f, start));
        }

        // ---- Kartu ---------------------------------------------------------------------------------

        private TurnPlayer Player() => new TurnPlayer { Slot = 0, UserId = Timeline.UserId, Name = Timeline.Username, Role = Timeline.Role, RequestedRole = Timeline.Role };

        private void RevealCard(string key, float seconds)
        {
            var cd = Timeline.Card(key);
            if (card == null || cd == null) return;
            cardInHand = false;
            cardFly = null;
            var anchor = room.cardAnchor;
            card.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
            card.transform.localScale = Vector3.one;
            card.Prepare(Player(), data);
            card.SetAvatar(Timeline.Avatar);
            card.forceFakeOut = false;
            card.sideTarget = null;
            card.BeginReveal(cd, data, seconds, null);
        }

        private void ShowCardInstant(string key)
        {
            // Reveal singkat sebelum rekaman dimulai; frame 0 sudah menampilkan kartu terbuka.
            RevealCard(key, 3f);
        }

        private void UpdateCardInHand(float t)
        {
            if (card == null || !cardInHand) return;
            if (cardInHandUntil > 0 && t >= cardInHandUntil)
            {
                cardInHand = false;
                card.Hide(0);
                if (crackQuad != null) crackQuad.SetActive(false);
                return;
            }
            var head = coachPose.HeadPos;
            var right = coach.transform.right;
            var fwd = coach.transform.forward;
            // Dipegang di depan dada, sisi kanan layar (kanan Coach = kiri layar karena Coach menghadap kamera).
            var p = head + fwd * 0.9f - right * 0.12f + Vector3.up * 0.16f;
            card.transform.SetPositionAndRotation(p, room.cardAnchor.rotation * Quaternion.Euler(0, 0, -8 + 2 * Mathf.Sin(t * 20) * (t < 0.6f ? 1 : 0)));
            card.transform.localScale = Vector3.one * 0.42f;
            if (!cardLogged && Rolling)
            {
                cardLogged = true;
                Note($"kartu di tangan: pos {card.transform.position} viewport {cam.WorldToViewportPoint(card.transform.position)} aktif {card.gameObject.activeInHierarchy} renderer {card.GetComponentsInChildren<Renderer>().Length}");
            }
            if (crackAt >= 0 && t >= crackAt)
            {
                if (crackQuad == null) BuildCrack();
                crackQuad.SetActive(true);
                var toCam = (cam.transform.position - card.transform.position).normalized;
                crackQuad.transform.SetPositionAndRotation(card.transform.position + toCam * 0.02f, Quaternion.LookRotation(-toCam, Vector3.up));
                var k = Mathf.Clamp01((t - crackAt) / 0.12f);
                crackQuad.transform.localScale = new Vector3(0.31f, 0.46f, 1) * Mathf.Lerp(0.6f, 1f, k);
            }
        }

        private bool cardLogged;

        private void BuildCrack()
        {
            const int w = 62, h = 92;
            crackTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            var rng = new System.Random(52);
            void Line(int x0, int y0, int x1, int y1)
            {
                var steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
                for (var i = 0; i <= steps; i++)
                {
                    var x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, i / (float)Mathf.Max(1, steps)));
                    var y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, i / (float)Mathf.Max(1, steps)));
                    for (var dx = 0; dx <= 1; dx++)
                        if (x + dx >= 0 && x + dx < w && y >= 0 && y < h) px[y * w + x + dx] = new Color32(20, 16, 14, 255);
                }
            }
            int cx = 34, cy = 52;
            for (var arm = 0; arm < 7; arm++)
            {
                var ang = arm / 7f * Mathf.PI * 2 + (float)rng.NextDouble() * 0.5f;
                int x = cx, y = cy;
                for (var seg = 0; seg < 4; seg++)
                {
                    ang += ((float)rng.NextDouble() - 0.5f) * 0.9f;
                    var len = 6 + rng.Next(8);
                    var nx = x + Mathf.RoundToInt(Mathf.Cos(ang) * len);
                    var ny = y + Mathf.RoundToInt(Mathf.Sin(ang) * len);
                    Line(x, y, nx, ny);
                    x = nx;
                    y = ny;
                }
            }
            crackTex.SetPixels32(px);
            crackTex.Apply();
            crackQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            crackQuad.name = "CardCrack";
            Destroy(crackQuad.GetComponent<Collider>());
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            var mat = new Material(shader) { mainTexture = crackTex };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", crackTex);
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1);
                mat.SetFloat("_Blend", 0);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3100;
            }
            crackQuad.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private Vector3 BoardPoint(string spec)
        {
            var team = spec != null && spec.StartsWith("board:") ? spec.Substring(6) : Timeline.Team;
            return room.draftBoard != null ? room.draftBoard.SlotPosition(team) : room.transform.position;
        }

        // ---- Efek ----------------------------------------------------------------------------------

        private void Money(string where)
        {
            var origin = where == "card" && card != null
                ? card.transform.position + Vector3.up * 0.55f
                : coachPose.HeadPos + Vector3.up * 0.65f;
            var rng = new System.Random(where == "card" ? 61 : 47);
            var bill = moneyPrefab != null ? PropAttach.FindDeep(moneyPrefab.transform, "Bill") : null;
            var coin = moneyPrefab != null ? PropAttach.FindDeep(moneyPrefab.transform, "Coin") : null;
            for (var i = 0; i < 20; i++)
            {
                var isCoin = i % 3 == 2;
                GameObject go;
                var src = isCoin ? coin : bill;
                if (src != null) go = Instantiate(src.gameObject);
                else
                {
                    go = GameObject.CreatePrimitive(isCoin ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                    Destroy(go.GetComponent<Collider>());
                    go.transform.localScale = isCoin ? new Vector3(0.08f, 0.01f, 0.08f) : new Vector3(0.16f, 0.01f, 0.08f);
                    go.GetComponent<Renderer>().sharedMaterial = Mats.Lit(isCoin ? new Color(1f, 0.8f, 0.2f) : new Color(0.3f, 0.7f, 0.32f), default, "Money");
                }
                go.name = isCoin ? "Coin" : "Bill";
                go.transform.position = origin + new Vector3((float)rng.NextDouble() - 0.5f, 0, (float)rng.NextDouble() - 0.5f) * 0.12f;
                go.transform.rotation = Quaternion.Euler(rng.Next(360), rng.Next(360), rng.Next(360));
                var ang = (float)rng.NextDouble() * Mathf.PI * 2;
                var up = 1.6f + (float)rng.NextDouble() * 1.4f;
                var side = 0.5f + (float)rng.NextDouble() * 0.9f;
                var v = new Vector3(Mathf.Cos(ang) * side, up, Mathf.Sin(ang) * side * 0.6f);
                var spin = new Vector3(rng.Next(-720, 720), rng.Next(-720, 720), rng.Next(-720, 720));
                money.Add((go.transform, v, spin, T + 1.3f));
            }
        }

        private void UpdateFx(float t)
        {
            var dt = 1f / Timeline.Fps;
            for (var i = money.Count - 1; i >= 0; i--)
            {
                var (tr, v, spin, until) = money[i];
                if (tr == null || t >= until)
                {
                    if (tr != null) Destroy(tr.gameObject);
                    money.RemoveAt(i);
                    continue;
                }
                v += Vector3.down * 4.5f * dt;
                v *= 0.985f;
                tr.position += v * dt;
                tr.rotation *= Quaternion.Euler(spin * dt);
                var left = until - t;
                if (left < 0.25f) tr.localScale *= 0.9f;
                money[i] = (tr, v, spin, until);
            }
            for (var i = sweat.Count - 1; i >= 0; i--)
            {
                var (tr, from, until, start) = sweat[i];
                if (tr == null || t >= until)
                {
                    if (tr != null) Destroy(tr.gameObject);
                    sweat.RemoveAt(i);
                    continue;
                }
                var k = (t - from) / (until - from);
                tr.localPosition = start + Vector3.down * 0.3f * k * k;
                tr.localScale = new Vector3(0.05f, 0.07f, 0.05f) * (1 - 0.4f * k);
            }
            if (cardFly is var fly && fly.HasValue && card != null)
            {
                var f = fly.Value;
                var k = Mathf.Clamp01((t - f.from) / (f.until - f.from));
                var e = Ease.InOutCubic(k);
                var arc = Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.35f;
                card.transform.position = Vector3.Lerp(f.a, f.b, e) + arc;
                card.transform.rotation = Quaternion.Slerp(f.ra, f.rb, e) * Quaternion.Euler(0, 0, 360 * e);
                card.transform.localScale = Vector3.Lerp(f.sa, f.sb, e);
            }
            if (room.banner != null && swayUntil > 0 && t >= swayUntil)
            {
                room.banner.amplitude = baseSwayAmp;
                room.banner.period = baseSwayPeriod;
                swayUntil = -1;
            }
            if (neonUntil > 0 && t >= neonUntil)
            {
                SetNeon(true);
                neonUntil = -1;
            }
            if (bannerLight != null)
            {
                var on = bannerGlowFrom >= 0 && t >= bannerGlowFrom && (bannerGlowUntil < 0 || t < bannerGlowUntil);
                var k = on ? Mathf.Clamp01((t - bannerGlowFrom) / 0.35f) : 0;
                var flicker = on && t - bannerGlowFrom < 0.5f ? (Mathf.Sin((t - bannerGlowFrom) * 60) > 0 ? 1f : 0.35f) : 1f;
                bannerLight.intensity = 3.2f * k * flicker;
            }
            if (standUntil > 0 && t >= standUntil) SetCoachStanding(false, -1);
        }

        private void SetNeon(bool on)
        {
            if (room.fx == null || room.fx.neon == null) return;
            foreach (var r in room.fx.neon) if (r != null) r.enabled = on;
        }

        // ---- Kamera --------------------------------------------------------------------------------

        private void UpdateCamera(float t)
        {
            var shot = Timeline.ShotAt(t);
            if (shot == null) return;
            var spec = shot.Camera;
            var move = shot.CameraMove;
            var marker = shot.CameraMarker;
            Pose(marker, out var pos, out var rot, out var fov, spec, shot);
            var local = t - shot.Start;
            var len = Mathf.Max(0.05f, shot.End - shot.Start);
            switch (move)
            {
                case "zoomShake":
                {
                    var zoom = (float)(spec?.Num("zoom", 1.4) ?? 1.4) * (1 + 0.06f * local / len);
                    fov = Zoom(fov, zoom);
                    var amp = (float)(spec?.Num("shake", 0.6) ?? 0.6);
                    var sx = (Mathf.PerlinNoise(t * 9f, 0.3f) - 0.5f) * 2 * amp;
                    var sy = (Mathf.PerlinNoise(0.7f, t * 9f) - 0.5f) * 2 * amp;
                    rot *= Quaternion.Euler(sx, sy, sx * 0.4f);
                    break;
                }
                case "whip":
                case "pan":
                {
                    var from = spec?.Str("from") ?? "Coach";
                    Pose(from, out var p0, out var r0, out var f0, null, shot);
                    var dur = (float)(spec?.Num("duration", move == "whip" ? 0.22 : 2.0) ?? 1);
                    var k = Mathf.Clamp01(local / dur);
                    var e = move == "whip" ? Ease.InOutCubic(k) : Mathf.SmoothStep(0, 1, k);
                    // Whip: sedikit lewat lalu kembali (overshoot), kesan kamera disentak.
                    var over = move == "whip" && k >= 1 ? Mathf.Exp(-(local - dur) * 18) * Mathf.Sin((local - dur) * 40) * 1.5f : 0;
                    pos = Vector3.Lerp(p0, pos, e);
                    rot = Quaternion.Slerp(r0, rot, e) * Quaternion.Euler(0, over, 0);
                    fov = Mathf.Lerp(f0, fov, e);
                    break;
                }
                case "panTo":
                {
                    var target = spec?.Str("target");
                    Pose(target, out var p1, out var r1, out var f1, spec, shot);
                    var from = (float)(spec?.Num("from", shot.Start) ?? shot.Start);
                    var dur = (float)(spec?.Num("duration", 1) ?? 1);
                    var e = Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - from) / dur));
                    pos = Vector3.Lerp(pos, p1, e);
                    rot = Quaternion.Slerp(rot, r1, e);
                    fov = Mathf.Lerp(fov, f1, e);
                    break;
                }
                case "dolly":
                {
                    var dist = (float)(spec?.Num("dolly", 0.5) ?? 0.5);
                    var e = Mathf.SmoothStep(0, 1, local / len);
                    pos += rot * Vector3.forward * Mathf.Lerp(-dist * 0.4f, dist * 0.6f, e);
                    break;
                }
            }
            cam.transform.SetPositionAndRotation(pos, rot);
            cam.fieldOfView = fov;
            if (shot.N != lastCamShot)
            {
                lastCamShot = shot.N;
                Note($"kamera shot {shot.N} ({marker}/{move}) pos {pos} arah {rot * Vector3.forward} fov {fov:0.0}");
            }
        }

        private int lastCamShot = -1;

        /// <summary>Normal dinding (±axis datar) yang mengarah ke dalam ruangan, dari titik di dinding.</summary>
        private Vector3 Inward(Vector3 onWall, Vector3 axis)
        {
            axis = Vector3.ProjectOnPlane(axis, Vector3.up);
            if (axis.sqrMagnitude < 1e-4f) axis = Vector3.forward;
            axis.Normalize();
            shots.ShotPose(Shot.Wide, out var wide, out _, out _);
            return Vector3.Dot(axis, wide - onWall) >= 0 ? axis : -axis;
        }

        private Bounds BoardBounds()
        {
            var b = new Bounds(room.draftBoard != null ? room.draftBoard.transform.position : Vector3.zero, Vector3.zero);
            var first = true;
            if (room.draftBoard != null)
                foreach (var r in room.draftBoard.GetComponentsInChildren<Renderer>())
                {
                    if (first) { b = r.bounds; first = false; }
                    else b.Encapsulate(r.bounds);
                }
            return b;
        }

        private Bounds roomBounds;
        private bool roomBoundsReady;

        /// <summary>Jaga kamera tetap di dalam ruangan (bounds renderer ruangan, menyusut 0,35 m).</summary>
        private Vector3 RoomClamp(Vector3 p)
        {
            if (!roomBoundsReady)
            {
                roomBoundsReady = true;
                var first = true;
                foreach (var r in room.GetComponentsInChildren<Renderer>())
                {
                    if (first) { roomBounds = r.bounds; first = false; }
                    else roomBounds.Encapsulate(r.bounds);
                }
                roomBounds.Expand(-0.7f);
            }
            if (roomBounds.size == Vector3.zero) return p;
            return new Vector3(Mathf.Clamp(p.x, roomBounds.min.x, roomBounds.max.x), p.y, Mathf.Clamp(p.z, roomBounds.min.z, roomBounds.max.z));
        }

        private static float Zoom(float fov, float zoom) => 2 * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / Mathf.Max(0.1f, zoom)) * Mathf.Rad2Deg;

        private void Pose(string marker, out Vector3 pos, out Quaternion rot, out float fov, IDictionary<string, object> spec, PromoTimeline.Shot shot)
        {
            fov = 50;
            switch (marker)
            {
                case "Coach":
                    shots.ShotPose(Shot.Coach, out pos, out rot, out fov);
                    return;
                case "Wide":
                    shots.ShotPose(Shot.Wide, out pos, out rot, out fov);
                    return;
                case "Wall":
                    shots.ShotPose(Shot.Wall, out pos, out rot, out fov);
                    return;
                case "Card":
                    shots.Cut(Shot.Card, 1f, card != null ? card.transform : room.cardAnchor);
                    shots.ShotPose(Shot.Card, out pos, out rot, out fov);
                    // Sedikit mendongak: kartu turun di frame, memberi ruang teks di atasnya.
                    rot = rot * Quaternion.Euler(-(float)(spec?.Num("tilt", 4) ?? 4), 0, 0);
                    return;
                case "Door":
                {
                    var follow = spec?.Str("target");
                    var a = ActorOf(follow);
                    shots.Cut(Shot.Door, 1f, a != null && a.Go.activeInHierarchy ? a.Go.transform : null);
                    shots.ShotPose(Shot.Door, out pos, out rot, out fov);
                    if (a != null && a.Go.activeInHierarchy)
                    {
                        // Avatar yang lewat terlalu dekat: kamera mundur supaya tidak menabrak.
                        var head = a.Go.transform.position + Vector3.up * 1.1f;
                        var away = Vector3.ProjectOnPlane(pos - head, Vector3.up);
                        var min = (float)(spec?.Num("minDistance", 1.9) ?? 1.9);
                        if (away.magnitude < min)
                        {
                            var dirAway = away.sqrMagnitude > 1e-4f ? away.normalized : -(rot * Vector3.forward);
                            pos = RoomClamp(head + dirAway * min + Vector3.up * (pos.y - head.y));
                        }
                        rot = Quaternion.LookRotation(head + Vector3.down * 0.15f - pos, Vector3.up);
                    }
                    return;
                }
                case "banner":
                {
                    var b = BannerBounds();
                    fov = 40;
                    var aspect = Mathf.Max(0.1f, cam.aspect);
                    var half = Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * aspect);
                    var zoom = (float)(spec?.Num("zoom", 1.0) ?? 1);
                    var d = b.size.x * 0.5f / 0.94f / Mathf.Tan(half) / Mathf.Max(0.2f, zoom);
                    var normal = Inward(b.center, Vector3.forward);
                    var target = b.center + Vector3.down * 0.05f;
                    pos = target + normal * d + Vector3.down * 0.15f;
                    rot = Quaternion.LookRotation(target - pos, Vector3.up);
                    return;
                }
                case "bannerCoach":
                {
                    // Dari pose rig Coach: mundur + naik, lalu menoleh ke tengah Coach–banner (keduanya masuk frame).
                    var b = BannerBounds();
                    var head = coachPose.HeadPos;
                    shots.ShotPose(Shot.Coach, out var rigPos, out var rigRot, out _);
                    var back = Vector3.ProjectOnPlane(rigRot * Vector3.forward, Vector3.up).normalized;
                    var toBanner = Vector3.ProjectOnPlane(b.center - head, back);
                    toBanner.y = 0;
                    pos = rigPos - back * (float)(spec?.Num("distance", 1.3) ?? 1.3) + Vector3.up * 0.35f + toBanner * 0.35f;
                    var mid = Vector3.Lerp(head, b.center, (float)(spec?.Num("bias", 0.5) ?? 0.5));
                    rot = Quaternion.LookRotation(mid - pos, Vector3.up);
                    fov = 50;
                    return;
                }
                case "sarjanaFace":
                {
                    var a = sarjana;
                    var head = a != null ? a.Pose.HeadPos + Vector3.up * 0.22f : Vector3.up * 1.5f;
                    var fwd = a != null ? a.Go.transform.forward : Vector3.forward;
                    var side = a != null ? a.Go.transform.right : Vector3.right;
                    pos = head + fwd * (float)(spec?.Num("distance", 1.75) ?? 1.75) + side * 0.25f + Vector3.up * 0.05f;
                    rot = Quaternion.LookRotation(head + Vector3.down * 0.12f - pos, Vector3.up);
                    fov = 42;
                    return;
                }
                default:
                    if (marker != null && marker.StartsWith("board"))
                    {
                        var bb = BoardBounds();
                        var board = room.draftBoard != null ? room.draftBoard.transform : room.transform;
                        var slot = marker.Contains(":");
                        var target = slot ? BoardPoint(marker) : bb.center + Vector3.up * bb.extents.y * 0.35f;
                        var normal = Inward(bb.center, board.forward);
                        if (slot)
                        {
                            pos = target + normal * (float)(spec?.Num("distance", 2.7) ?? 2.7) + Vector3.up * 0.1f;
                            fov = 40;
                        }
                        else
                        {
                            fov = 48;
                            var aspect = Mathf.Max(0.1f, cam.aspect);
                            var half = Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * aspect);
                            var d = Mathf.Max(bb.size.x, bb.size.z) * 0.5f / 0.9f / Mathf.Tan(half);
                            pos = target + normal * d;
                        }
                        rot = Quaternion.LookRotation(target - pos, Vector3.up);
                        return;
                    }
                    shots.ShotPose(Shot.Wide, out pos, out rot, out fov);
                    return;
            }
        }

        // ---- Laporan -------------------------------------------------------------------------------

        private void WriteDebug()
        {
            var dir = Environment.GetEnvironmentVariable("XUPHIR_PROMO_OUT");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);
            var tag = "VT5_hook" + Timeline.Hook;
            Mix.WriteWav(Path.Combine(dir, tag + "_mix.wav"));
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append($"  \"hook\": \"{Timeline.Hook}\",\n");
            sb.Append($"  \"lufs\": {Mix.MeasuredLufs.ToString("0.00", CultureInfo.InvariantCulture)},\n");
            sb.Append($"  \"peakDbfs\": {Mix.PeakDbfs.ToString("0.00", CultureInfo.InvariantCulture)},\n");
            sb.Append("  \"events\": [\n");
            for (var i = 0; i < Mix.Events.Count; i++)
            {
                var e = Mix.Events[i];
                sb.Append($"    {{\"kind\": \"{e.Kind}\", \"id\": \"{e.Id}\", \"at\": {e.At.ToString("0.000", CultureInfo.InvariantCulture)}, \"length\": {e.Length.ToString("0.000", CultureInfo.InvariantCulture)}, \"file\": \"{e.File?.Replace("\\", "/")}\"}}{(i < Mix.Events.Count - 1 ? "," : "")}\n");
            }
            sb.Append("  ],\n  \"shots\": [\n");
            for (var i = 0; i < Timeline.Shots.Count; i++)
            {
                var s = Timeline.Shots[i];
                sb.Append($"    {{\"n\": {s.N}, \"start\": {s.Start.ToString("0.00", CultureInfo.InvariantCulture)}, \"end\": {s.End.ToString("0.00", CultureInfo.InvariantCulture)}}}{(i < Timeline.Shots.Count - 1 ? "," : "")}\n");
            }
            sb.Append("  ],\n  \"notes\": [\n");
            for (var i = 0; i < Log.Count; i++)
                sb.Append($"    \"{Log[i].Replace("\\", "/").Replace("\"", "'")}\"{(i < Log.Count - 1 ? "," : "")}\n");
            sb.Append("  ]\n}\n");
            File.WriteAllText(Path.Combine(dir, tag + "_report.json"), sb.ToString());
        }
    }
}
