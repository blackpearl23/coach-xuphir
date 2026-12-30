using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Scene uji model (Assets/Scenes/CoachTest.unity), tidak tersambung ke Game Server.
    /// Panel Coach: tombol setiap state animasi, ekspresi, reaksi tier, tengok/condong/angguk/Ngamuk, suara uji.
    /// Panel Pemain: dropdown 10 avatar, tombol setiap animasi dan ekspresi, dan "simulasi giliran" per tier
    /// (masuk dari pintu → duduk → gugup → reaksi → keluar) memakai PlayerAvatarPool + PlayerStage yang sama
    /// dengan giliran sungguhan.
    /// Panel Ruangan (bila PrefabCatalog.room terisi, mis. ScoutRoom dari scout_room.glb): tombol tiap shot kamera,
    /// buka/tutup pintu, event (Normal/Ngamuk/Happy Hour), nyalakan plakat Draft Board, isi Wall of Legend
    /// (folder simpan terpisah "WallOfLegend-CoachTest"), dan simulasi giliran 1/2 pemain di ruangan.
    /// </summary>
    public sealed class CoachTestBench : MonoBehaviour
    {
        [Tooltip("Prefab Coach. Kosong = slot coach di PrefabCatalog, lalu placeholder.")]
        public CoachViewBase coachPrefab;

        private CoachViewBase coach;
        private CoachAnimator anim;
        private FaceController face;
        private AudioSource voice;
        private SfxPlayer sfx;
        private RectTransform audioPanel;
        private Image meterVoice;
        private Image meterSfx;
        private Text meterText;
        private float peakVoice = -80f, peakSfx = -80f;
        private readonly float[] meterBuf = new float[256];
        private Camera cam;
        private Text info;
        private CanvasScaler scaler;
        private bool ngamuk;
        private int cameraMode;
        private Transform door;
        private Transform card;
        private bool lookDoor;
        private bool lookCard;
        private bool leanOn;

        // Pemain
        private RoomView stageRoom;
        private PlayerAvatarPool pool;
        private PlayerStage stage;
        private AvatarPortraitRenderer portraits;
        private AvatarController shown;
        private string selectedId;
        private int turnCounter;
        private Coroutine simulated;
        private RectTransform coachPanel;
        private RectTransform playerPanel;

        // Ruangan
        private RectTransform roomPanel;
        private RoomView room;
        private CameraDirector director;
        private CoachViewBase roomCoach;
        private PlayerStage roomStage;
        private BootstrapData fakeData;
        private int legendCounter;
        private readonly CardViewBase[] roomCards = new CardViewBase[2];
        private int cardCounter;
        private Coroutine portraitBatch;
        private Color benchAmbient;
        private int panel;
        public const string TestWallFolder = "WallOfLegend-CoachTest";

        private static readonly string[] CameraNames = { "Coach dekat", "Lebar", "Pemain" };

        private void Start()
        {
            BuildStage();
            BuildPlayers();
            BuildUi();
            // Studio potret tidak boleh terlihat kamera uji.
            cam.cullingMask &= ~AvatarPortraitRenderer.Mask;
        }

        private void BuildStage()
        {
            benchAmbient = RenderSettings.ambientLight;
            cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
                cam.gameObject.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Ink;
            cam.fieldOfView = 40;
            if (cam.GetComponent<AspectLetterbox>() == null) cam.gameObject.AddComponent<AspectLetterbox>();

            Light key = null;
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) { key = l; break; }
            if (key == null) key = new GameObject("Directional Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(40, 160, 0);
            var rig = gameObject.AddComponent<LightingRig>();
            rig.key = key;
            rig.cam = cam;

            // Meja dan kursi dengan jarak sama seperti ruangan (tepi meja 0,475 m di depan pinggul Coach).
            var stageRoot = new GameObject("Stage").transform;
            Mats.Primitive(PrimitiveType.Cube, "Floor", stageRoot, new Vector3(0, -0.01f, 1), new Vector3(7, 0.02f, 7), Palette.Hex("#3A3F4B"));
            Mats.Primitive(PrimitiveType.Cube, "DeskTop", stageRoot, new Vector3(0, 0.78f, 0.9f), new Vector3(2.0f, 0.06f, 0.85f), Palette.Hex("#7A5638"));
            Mats.Primitive(PrimitiveType.Cube, "DeskFront", stageRoot, new Vector3(0, 0.4f, 1.3f), new Vector3(2.0f, 0.75f, 0.05f), Palette.Hex("#5A3E2B"));
            Mats.Primitive(PrimitiveType.Cube, "Seat", stageRoot, new Vector3(0, 0.5f, -0.15f), new Vector3(0.6f, 0.1f, 0.55f), Palette.Hex("#8B1E2D"));
            Mats.Primitive(PrimitiveType.Cube, "Back", stageRoot, new Vector3(0, 1.15f, -0.4f), new Vector3(0.62f, 1.2f, 0.1f), Palette.Hex("#8B1E2D"));
            door = new GameObject("DoorTarget").transform;
            door.position = new Vector3(-2.6f, 1.1f, 3.15f);
            Mats.Primitive(PrimitiveType.Cube, "Door", stageRoot, door.position, new Vector3(0.1f, 2.2f, 1.4f), Palette.Hex("#6B4A2F"));
            card = new GameObject("CardTarget").transform;
            card.position = new Vector3(0, 1.35f, 2.2f);

            var prefab = coachPrefab;
            if (prefab == null)
            {
                var catalog = PrefabCatalog.Load();
                if (catalog != null) prefab = catalog.coach;
            }
            coach = prefab != null ? Instantiate(prefab) : PlaceholderFactory.BuildCoach();
            coach.name = "Coach";
            // Prefab Coach berisi Model dengan offset -0,30 m (z lokal); kembalikan supaya pinggul di titik 0.
            coach.transform.SetPositionAndRotation(new Vector3(0, 0, 0.30f), Quaternion.identity);
            anim = coach.GetComponentInChildren<CoachAnimator>();
            face = coach.GetComponentInChildren<FaceController>();

            var vgo = new GameObject("SuaraUji");
            vgo.transform.SetParent(coach.Head, false);
            voice = vgo.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0;
            voice.clip = SyntheticSpeech(3.2f);
            voice.outputAudioMixerGroup = AudioMix.Group(AudioMix.VoiceGroup);
            coach.SetVoiceSource(voice);
            // SFX lewat AudioMixer yang sama dengan game (grup SFX, ducking saat suara uji Coach diputar).
            AudioMix.SetVolumes(1, 1, 1);
            sfx = gameObject.AddComponent<SfxPlayer>();
            sfx.voiceActive = () => voice != null && voice.isPlaying;
            Frame();
        }

        /// <summary>Kursi pemain di depan meja (menghadap Coach), pintu di kiri, dan anchor RoomView mini untuk PlayerStage.</summary>
        private void BuildPlayers()
        {
            var root = new GameObject("PlayerStage").transform;
            stageRoom = root.gameObject.AddComponent<RoomView>();
            var seatPos = new Vector3(0.75f, 0, 2.05f);
            var facing = Quaternion.LookRotation(new Vector3(-seatPos.x, 0, 0.3f - seatPos.z));
            var chair = new GameObject("PlayerChair").transform;
            chair.SetParent(root, false);
            chair.SetPositionAndRotation(seatPos, facing);
            Mats.Primitive(PrimitiveType.Cube, "Seat", chair, new Vector3(0, PlaceholderFactory.PlayerSeatTop - 0.04f, 0), new Vector3(0.5f, 0.08f, 0.5f), Palette.Hex("#4B5563"));
            Mats.Primitive(PrimitiveType.Cube, "Back", chair, new Vector3(0, 0.75f, -0.24f), new Vector3(0.5f, 0.6f, 0.06f), Palette.Hex("#4B5563"));

            Transform A(string n, Vector3 p, Quaternion? r = null)
            {
                var t = new GameObject(n).transform;
                t.SetParent(root, false);
                t.SetPositionAndRotation(p, r ?? Quaternion.identity);
                return t;
            }
            stageRoom.seats = new[] { A("Seat0", seatPos, facing) };
            stageRoom.approachPoints = new[] { A("Approach0", new Vector3(-0.4f, 0, 2.75f)) };
            stageRoom.outsidePoint = A("Outside", new Vector3(-3.6f, 0, 2.85f));
            stageRoom.insidePoint = A("Inside", new Vector3(-2.0f, 0, 2.85f));
            stageRoom.exitApproachPoints = new[] { A("ExitApproach0", new Vector3(1.3f, 0, 2.7f)) };
            stageRoom.exitJoinPoint = A("ExitJoin", new Vector3(0.2f, 0, 3.45f));
            stageRoom.exitInsidePoint = A("ExitInside", new Vector3(-2.0f, 0, 3.45f));
            stageRoom.exitOutsidePoint = A("ExitOutside", new Vector3(-3.6f, 0, 3.45f));
            stageRoom.boardApproachPoints = new[] { A("BoardApproach0", new Vector3(1.6f, 0, 1.9f)) };
            stageRoom.boardSideSpots = new[] { A("BoardSide0", new Vector3(1.7f, 0, 0.6f), Quaternion.Euler(0, 210, 0)) };

            portraits = AvatarPortraitRenderer.Create(transform, AvatarCatalog.Load());
            portraits.Warmup();
            pool = root.gameObject.AddComponent<PlayerAvatarPool>();
            pool.Build(AvatarCatalog.Load(), PrefabCatalog.Load() != null ? PrefabCatalog.Load().playerAvatar : null, null);
            stage = root.gameObject.AddComponent<PlayerStage>();
            stage.room = stageRoom;
            stage.pool = pool;
            stage.forceAvatar = _ => selectedId;
            selectedId = pool.Capacity > 0 ? pool.Items[0].Id : null;
        }

        private void Frame()
        {
            switch (cameraMode)
            {
                case 1:
                    cam.transform.position = new Vector3(0.9f, 1.5f, 3.9f);
                    cam.transform.rotation = Quaternion.LookRotation(new Vector3(0, 0.95f, 0.2f) - cam.transform.position);
                    break;
                case 2:
                    // Pemain: dari samping depan, pintu dan kursi terlihat.
                    cam.transform.position = new Vector3(2.7f, 1.75f, 0.6f);
                    cam.transform.rotation = Quaternion.LookRotation(new Vector3(-0.2f, 0.95f, 2.6f) - cam.transform.position);
                    break;
                default:
                    var target = coach.Head.position + new Vector3(0, -0.15f, 0);
                    cam.transform.position = new Vector3(0.25f, 1.45f, 2.3f);
                    cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position);
                    break;
            }
        }

        /// <summary>Bingkai 1080×1920 selalu muat di layar: layar lebih lebar dari 9:16 → ikut tinggi, sebaliknya ikut lebar.</summary>
        private void FitScaler()
        {
            if (scaler == null || Screen.height <= 0) return;
            scaler.matchWidthOrHeight = (float)Screen.width / Screen.height > 1080f / 1920f ? 1f : 0f;
        }

        private void Update()
        {
            FitScaler();
            UpdateMeters();
            if (coach == null) return;
            if (lookDoor) coach.LookAt(door.position);
            else if (lookCard) coach.LookAt(card.position);
            if (info == null) return;
            var state = anim != null ? $"{anim.State} ({anim.StateTime:0.0} dtk)" : coach.Current.ToString();
            var f = face != null ? $"{face.Shown} (dasar {face.Base}){(face.Blinking ? " kedip" : "")}" : "-";
            var p = "-";
            var current = shown != null && pool.IsActive(shown) ? shown : stage.Avatar(0);
            if (current != null && current.View is BlockyPlayerView bp && bp.animator != null)
                p = $"{bp.AvatarId} {bp.animator.State} {(bp.face != null ? bp.face.Shown.ToString() : "")}";
            info.text = "Scene uji model, TIDAK tersambung ke server. Simulasi: buka Scenes/Main.unity\n" +
                        $"Coach: {state}  wajah {f}\n" +
                        $"Pemain: {p}   aktif {pool.ActiveCount}/{pool.maxActive} (maks {pool.MaxActiveSeen}, pool {pool.Capacity})";
        }

        // --- UI ------------------------------------------------------------------------------------

        private void BuildUi()
        {
            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
                es.AddComponent<StandaloneInputModule>();
            }
            var cgo = new GameObject("CoachTestUI", typeof(RectTransform));
            var canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            FitScaler();
            cgo.AddComponent<GraphicRaycaster>();
            var root = Ui.Centered((RectTransform)cgo.transform, "Frame", 0, 0, 1080, 1920);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = Vector2.zero;

            info = Ui.Label(root, "Info", 30, 24, 1020, 150, "", 28, TextAnchor.UpperLeft, Color.white, FontStyle.Bold);
            Ui.Outline(info);

            Button(root, "PanelToggle", 30, 1080, 498, 60, "Panel: Coach / Pemain / Ruangan / Audio", () => ShowPanel((panel + 1) % 4));
            Button(root, "CameraToggle", 552, 1080, 498, 60, "Kamera", () =>
            {
                if (panel >= 2) return;
                cameraMode = (cameraMode + 1) % CameraNames.Length;
                Frame();
            });

            coachPanel = Ui.Rect(root, "CoachPanel", 0, 0, 1080, 1920);
            playerPanel = Ui.Rect(root, "PlayerPanel", 0, 0, 1080, 1920);
            roomPanel = Ui.Rect(root, "RoomPanel", 0, 0, 1080, 1920);
            audioPanel = Ui.Rect(root, "AudioPanel", 0, 0, 1080, 1920);
            BuildCoachPanel(coachPanel);
            BuildPlayerPanel(playerPanel);
            BuildRoomPanel(roomPanel);
            BuildAudioPanel(audioPanel);
            playerPanel.gameObject.SetActive(false);
            roomPanel.gameObject.SetActive(false);
            audioPanel.gameObject.SetActive(false);
        }

        private void ShowPanel(int next)
        {
            var catalog = PrefabCatalog.Load();
            if (next >= 2 && (catalog == null || catalog.room == null))
            {
                Debug.LogWarning("[CoachXuphir] PrefabCatalog.room kosong: jalankan Coach Xuphir → Ruangan → Buat Prefab ScoutRoom.");
                next = 0;
            }
            panel = next;
            coachPanel.gameObject.SetActive(panel == 0);
            playerPanel.gameObject.SetActive(panel == 1);
            roomPanel.gameObject.SetActive(panel == 2);
            audioPanel.gameObject.SetActive(panel == 3);
            // CinemachineBrain (dibuat CameraDirector) hanya aktif di panel Ruangan dan Audio.
            if (cam.GetComponent("CinemachineBrain") is Behaviour brain) brain.enabled = panel >= 2;
            if (panel >= 2)
            {
                EnsureRoom();
                director.enabled = true;
                var rig = GetComponent<LightingRig>();
                if (room.fx != null) rig.UseRoom(room.fx);
                director.Cut(Shot.Wide, 0);
                director.Snap();
                return;
            }
            if (director != null) director.enabled = false;
            if (room != null)
            {
                var rig = GetComponent<LightingRig>();
                rig.UseRoom(null);
                rig.keyIntensity = 1.15f;
                if (rig.key != null) rig.key.transform.rotation = Quaternion.Euler(40, 160, 0);
                rig.ApplyNow();
            }
            cameraMode = panel == 1 ? 2 : 0;
            Frame();
        }

        private void BuildCoachPanel(RectTransform root)
        {
            var y = 1150f;
            y = Row(root, "State", y, Enum.GetNames(typeof(CoachState)), i =>
            {
                var s = (CoachState)i;
                if (anim != null) anim.Play(s);
                else coach.Play(GestureFor(s));
            });
            y = Row(root, "Ekspresi", y, Enum.GetNames(typeof(CoachExpression)), i => coach.SetExpression((CoachExpression)i, 3f));
            y = Row(root, "Tier", y, CoachReactions.Tiers, i => coach.React(CoachReactions.ForTier(CoachReactions.Tiers[i])));
            Row(root, "Lain", y, new[] { "Lihat pintu", "Lihat kartu", "Condong", "Angguk", "Ngamuk", "Suara uji", "Kedip" }, i =>
            {
                switch (i)
                {
                    case 0:
                        lookDoor = !lookDoor;
                        lookCard = false;
                        if (!lookDoor) coach.LookAt(null);
                        break;
                    case 1:
                        lookCard = !lookCard;
                        lookDoor = false;
                        if (!lookCard) coach.LookAt(null);
                        break;
                    case 2:
                        leanOn = !leanOn;
                        coach.Lean(leanOn ? 1 : 0);
                        break;
                    case 3:
                        coach.Nod();
                        break;
                    case 4:
                        ngamuk = !ngamuk;
                        coach.SetBaseExpression(ngamuk ? CoachExpression.Marah : CoachExpression.Normal);
                        GetComponent<LightingRig>().SetMood(ngamuk ? Mood.Ngamuk : Mood.Normal);
                        break;
                    case 5:
                        voice.Stop();
                        voice.Play();
                        if (anim != null) anim.Play(CoachState.Bicara);
                        break;
                    case 6:
                        if (face != null) face.blink = !face.blink;
                        break;
                }
            });
        }

        private void BuildPlayerPanel(RectTransform root)
        {
            var y = 1150f;
            Ui.Label(root, "AvatarTitle", 30, y, 1020, 40, "Avatar", 28, TextAnchor.MiddleLeft, Palette.Accent, FontStyle.Bold);
            y += 44;
            var ids = new List<string>();
            foreach (var it in pool.Items) ids.Add(it.Id);
            Dropdown(root, 30, y, 506, 64, ids, i =>
            {
                selectedId = ids[i];
                ShowSelected();
            });
            Button(root, "Show", 544, y, 250, 64, "Munculkan", ShowSelected);
            Button(root, "Clear", 800, y, 250, 64, "Kosongkan", () =>
            {
                StopSimulated();
                stage.ClearAll();
                shown = null;
            });
            y += 84;
            y = Row(root, "Animasi", y, Enum.GetNames(typeof(PlayerState)), i => PlayState((PlayerState)i));
            y = Row(root, "Ekspresi pemain", y, Enum.GetNames(typeof(PlayerExpression)), i =>
            {
                var v = Current();
                if (v != null) v.SetExpression((PlayerExpression)i, 3f);
            });
            Row(root, "Simulasi giliran (masuk → duduk → gugup → reaksi → keluar)", y, CoachReactions.Tiers, i =>
            {
                StopSimulated();
                simulated = StartCoroutine(SimulateTurn(CoachReactions.Tiers[i]));
            });
        }

        // --- Ruangan -------------------------------------------------------------------------------

        /// <summary>Ruangan dari PrefabCatalog, jauh dari panggung uji (z +40) supaya cahayanya tidak bercampur.</summary>
        private void EnsureRoom()
        {
            if (room != null) return;
            var prefab = PrefabCatalog.Load().room;
            // Dibuat dalam induk nonaktif supaya folder simpan Wall of Legend uji sudah terpasang sebelum Awake.
            var holder = new GameObject("RoomHolder");
            holder.SetActive(false);
            room = Instantiate(prefab, holder.transform);
            room.name = "Room";
            if (room.wallOfLegend != null) room.wallOfLegend.saveFolder = TestWallFolder;
            room.transform.SetParent(null, false);
            room.transform.position = new Vector3(0, 0, 40);
            Destroy(holder);
            room.gameObject.SetActive(true);

            var prefabCoach = coachPrefab != null ? coachPrefab : PrefabCatalog.Load().coach;
            roomCoach = prefabCoach != null ? Instantiate(prefabCoach) : PlaceholderFactory.BuildCoach();
            roomCoach.name = "CoachRuangan";
            roomCoach.transform.SetParent(room.coachSpot, false);
            if (room.coachSeatHeight > 0) roomCoach.SetSeatHeight(room.coachSeatHeight);

            director = gameObject.AddComponent<CameraDirector>();
            director.cam = cam;
            director.room = room;
            director.coachFocus = roomCoach.Head;
            RoomPostProcessing.Enable(cam, room);

            fakeData = BootstrapData.Defaults();
            fakeData.Teams.Clear();
            for (var i = 1; i <= 9; i++)
                fakeData.Teams.Add(new TeamInfo { Id = "uji" + i, Name = "UJI" + i, Color = "#" + ColorUtility.ToHtmlStringRGB(Color.HSVToRGB(i / 9f, 0.6f, 0.85f)), Plaque = i });
            if (room.draftBoard != null) room.draftBoard.SetTeams(fakeData.Teams, null, null, null);

            // Kartu glb (atau kartu cadangan) + perender kartu Legend, sama seperti GameRoot.
            var catalog = PrefabCatalog.Load();
            for (var i = 0; i < 2; i++)
            {
                CardViewBase c;
                if (catalog != null && catalog.card != null)
                {
                    c = Instantiate(catalog.card, room.transform);
                    c.gameObject.SetActive(false);
                }
                else c = CardView.Create(room.transform, "Card" + i);
                c.portraits = portraits;
                c.portraitSlot = i;
                roomCards[i] = c;
            }
            if (catalog != null && catalog.card is PlayerCardView glbCard && room.wallOfLegend != null)
                room.wallOfLegend.cardRenderer = LegendCardRenderer.Create(transform, glbCard, portraits);

            roomStage = room.gameObject.AddComponent<PlayerStage>();
            roomStage.room = room;
            roomStage.pool = pool;
            roomStage.forceAvatar = _ => selectedId;
        }

        // --- Panel Audio: tiap SFX, reveal + suara per tier, meter level grup --------------------------------

        private void BuildAudioPanel(RectTransform root)
        {
            Ui.Label(root, "MeterTitle", 30, 180, 1020, 40, "Meter level (RMS sumber + gain grup mixer)", 28, TextAnchor.MiddleLeft, Palette.Accent, FontStyle.Bold);
            Ui.Label(root, "VoiceLabel", 30, 226, 120, 40, "Voice", 26, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
            meterVoice = Ui.Bar(root, "VoiceMeter", 160, 236, 880, 22, new Color(1, 1, 1, 0.12f), Palette.Hex("#5BD1FF"));
            Ui.Label(root, "SfxLabel", 30, 270, 120, 40, "SFX", 26, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
            meterSfx = Ui.Bar(root, "SfxMeter", 160, 280, 880, 22, new Color(1, 1, 1, 0.12f), Palette.Hex("#FFC93A"));
            meterText = Ui.Label(root, "MeterText", 30, 312, 1020, 80, "", 22, TextAnchor.UpperLeft, Color.white, FontStyle.Normal);
            Ui.Outline(meterText);

            var lib = SfxLibrary.Load();
            var ids = new List<string>();
            if (lib != null) foreach (var e in lib.entries) ids.Add(e.id);
            var y = 1150f;
            Ui.Label(root, "SfxTitle", 30, y, 1020, 40, $"Putar SFX ({ids.Count} id; abu-abu = placeholder tanpa klip)", 28, TextAnchor.MiddleLeft, Palette.Accent, FontStyle.Bold);
            y += 44;
            const int perRow = 6;
            const float w = 165, h = 52, gap = 6;
            for (var i = 0; i < ids.Count; i++)
            {
                var id = ids[i];
                var x = 30 + (i % perRow) * (w + gap);
                var yy = y + (i / perRow) * (h + gap);
                Button(root, "Sfx_" + id, x, yy, w, h, id, () =>
                {
                    var ok = sfx.Play(id);
                    Debug.Log($"[CoachXuphir] SFX {id}: {(ok ? "diputar" : sfx.Has(id) ? "cooldown" : "klip kosong (dilewati)")}");
                });
                if (lib.Find(id) == null || lib.Find(id).ClipCount == 0) root.Find("Sfx_" + id).GetComponent<Image>().color = new Color(0.25f, 0.25f, 0.28f, 0.9f);
            }
            y += ((ids.Count + perRow - 1) / perRow) * (h + gap) + 14;
            y = Row(root, "Reveal + suara per tier (CardRevealSequence 6 dtk)", y, SfxId.Tiers, i => { EnsureRoom(); ShowCard(SfxId.Tiers[i], true); });
            Row(root, "Lain", y, new[] { "Fake-out (Rookie)", "Suara Coach (uji duck)", "Gift kecil / besar", "Stop semua" }, i =>
            {
                switch (i)
                {
                    case 0: ShowFakeOut(); break;
                    case 1:
                        voice.Stop();
                        voice.Play();
                        sfx.PlayAt(SfxId.CardSpin, 0.3f);
                        break;
                    case 2:
                        sfx.Play(SfxId.GiftSmall);
                        sfx.PlayAt(SfxId.GiftBig, 0.8f);
                        break;
                    case 3:
                        sfx.StopAll();
                        voice.Stop();
                        break;
                }
            });
        }

        /// <summary>Kartu Rookie yang pasti fake-out (glow emas lalu padam + fakeout_fail).</summary>
        private void ShowFakeOut()
        {
            EnsureRoom();
            if (roomCards[0] != null) roomCards[0].forceFakeOut = true;
            ShowCard("rookie", true);
        }

        private void UpdateMeters()
        {
            if (audioPanel == null || !audioPanel.gameObject.activeSelf || meterVoice == null) return;
            var v = -80f;
            if (voice != null && voice.isPlaying)
            {
                voice.GetOutputData(meterBuf, 0);
                var sum = 0f;
                for (var i = 0; i < meterBuf.Length; i++) sum += meterBuf[i] * meterBuf[i];
                v = AudioMix.ToDb(Mathf.Sqrt(sum / meterBuf.Length)) + AudioMix.GroupDb(AudioMix.VoiceParam);
            }
            var s = sfx != null ? sfx.LevelDb() + AudioMix.GroupDb(AudioMix.SfxParam) : -80f;
            if (s < -79f) s = -80f;
            peakVoice = Mathf.Max(v, peakVoice - Time.deltaTime * 20f);
            peakSfx = Mathf.Max(s, peakSfx - Time.deltaTime * 20f);
            meterVoice.fillAmount = Mathf.InverseLerp(-60f, 0f, peakVoice);
            meterSfx.fillAmount = Mathf.InverseLerp(-60f, 0f, peakSfx);
            meterText.text = $"Voice {peakVoice:0} dB · SFX {peakSfx:0} dB (grup SFX {AudioMix.GroupDb(AudioMix.SfxParam):0} dB, ducking {(sfx != null && sfx.library != null && sfx.library.mixerDucks ? "Duck Volume mixer" : "kode")})\n" +
                             $"SFX aktif {sfx?.Active}/{sfx?.SourceCount} (maks {sfx?.MaxActive}), diputar {sfx?.PlayCount}, cooldown {sfx?.SkippedCooldown}, kosong {sfx?.SkippedEmpty}, terakhir {sfx?.LastId}";
        }

        private static readonly string[] ShotLabels = { "Wide", "Door", "Coach", "Card", "Wall" };

        private void BuildRoomPanel(RectTransform root)
        {
            var y = 1150f;
            y = Row(root, "Shot kamera", y, ShotLabels, i =>
            {
                var s = (Shot)Enum.Parse(typeof(Shot), ShotLabels[i]);
                director.Cut(s, 0.6f, s == Shot.Door ? roomStage.Follow(0) : null);
            });
            y = Row(root, "Pintu dan event", y, new[] { "Buka pintu", "Tutup pintu", "Normal", "Coach Ngamuk", "Happy Hour" }, i =>
            {
                switch (i)
                {
                    case 0: room.SetDoor(true); break;
                    case 1: room.SetDoor(false); break;
                    default:
                        var mood = i == 3 ? Mood.Ngamuk : i == 4 ? Mood.HappyHour : Mood.Normal;
                        if (room.fx != null) room.fx.SetMood(mood);
                        roomCoach.SetBaseExpression(mood == Mood.Ngamuk ? CoachExpression.Marah : CoachExpression.Normal);
                        break;
                }
            });
            y = Row(root, "Kartu dan potret avatar (avatar = pilihan di panel Pemain)", y, new[] { "Kartu acak", "Kartu Legend", "Render potret (280 PNG)" }, i =>
            {
                switch (i)
                {
                    case 0: ShowCard(CardTierStyle.Tiers[UnityEngine.Random.Range(0, CardTierStyle.Tiers.Length)]); break;
                    case 1: ShowCard("legend"); break;
                    case 2:
                        if (portraitBatch == null) portraitBatch = StartCoroutine(RenderAllPortraits());
                        break;
                }
            });
            y = Row(root, "Draft Board, Wall of Legend, pemain", y, new[] { "Draft tim acak", "Isi Wall of Legend", "Kosongkan Wall", "Giliran 1 pemain", "Double Scout" }, i =>
            {
                switch (i)
                {
                    case 0:
                    {
                        var team = fakeData.Teams[UnityEngine.Random.Range(0, fakeData.Teams.Count)];
                        room.draftBoard.Flash(team.Id);
                        director.Cut(Shot.Wide);
                        Debug.Log($"[CoachXuphir] Uji: {team.Name} draft → Plaque_{room.draftBoard.PlaqueOf(team.Id) + 1:00}");
                        break;
                    }
                    case 1:
                        AddTestLegend();
                        break;
                    case 2:
                        room.wallOfLegend.Clear(true);
                        break;
                    case 3:
                    case 4:
                        StopSimulated();
                        simulated = StartCoroutine(RoomTurn(i == 4 ? 2 : 1));
                        break;
                }
            });
            Row(root, "Langkah kaki dan pintu (footstep_wood per kaki menapak, door_open/door_close)", y,
                new[] { "Jalan masuk", "Jalan keluar lesu", "Buka pintu", "Tutup pintu", "Double Scout jalan bersamaan" }, i =>
                {
                    switch (i)
                    {
                        case 2: room.SetDoor(true); break;
                        case 3: room.SetDoor(false); break;
                        default:
                            StopSimulated();
                            simulated = StartCoroutine(WalkTest(i == 4 ? 2 : 1, i == 1));
                            break;
                    }
                });
        }

        /// <summary>
        /// Uji langkah kaki: avatar masuk lewat pintu (pintu dibuka lebih awal) sampai duduk. <paramref name="sadExit"/>:
        /// setelah duduk langsung keluar Lesu (langkah lebih lambat, −4 dB). Dua pemain: masuk bersamaan lalu keluar
        /// (satu Lesu, satu biasa), langkah keduanya terdengar (cooldown per avatar).
        /// </summary>
        private IEnumerator WalkTest(int count, bool sadExit)
        {
            var seatedBefore = roomStage.SeatedCount;
            var needEnter = sadExit && count == 1 ? seatedBefore == 0 : true;
            if (needEnter)
            {
                roomStage.ClearAll();
                var players = new List<TurnPlayer>();
                for (var i = 0; i < count; i++)
                {
                    var p = FakePlayer();
                    p.Slot = i;
                    players.Add(p);
                }
                roomStage.BeginTurn(players, 4.4f, "uji langkah ");
                director.Cut(Shot.Door, 0.6f, roomStage.Follow(0));
                var t0 = Time.time;
                while (roomStage.SeatedCount < count && Time.time - t0 < 10f)
                {
                    var f = roomStage.Follow(0);
                    if (f != null) director.FollowDoorTarget(f);
                    yield return null;
                }
                Debug.Log($"[CoachXuphir] Uji langkah: masuk {count} avatar, langkah {AvatarFootsteps.Steps} (berbunyi {AvatarFootsteps.Played}), " +
                          $"saat duduk {AvatarFootsteps.WhileSeated}, menunggu pintu {roomStage.HeldAtDoor} frame.");
            }
            if (sadExit || count > 1)
            {
                var exitedBefore = roomStage.Exited;
                yield return Tween.Wait(0.8f);
                director.Cut(Shot.Wide);
                if (count == 1) roomStage.ExitAll(PlayerExit.Lesu);
                else
                {
                    roomStage.React(0, "rookie", 2.4f);
                    roomStage.React(1, "pro", 2.4f);
                }
                var t1 = Time.time;
                while (roomStage.Exited < exitedBefore + count && Time.time - t1 < 14f) yield return null;
                Debug.Log($"[CoachXuphir] Uji langkah: keluar, langkah {AvatarFootsteps.Steps} (berbunyi {AvatarFootsteps.Played}), " +
                          $"saat duduk {AvatarFootsteps.WhileSeated}, tidak sinkron {AvatarFootsteps.OutOfSync}.");
            }
            simulated = null;
        }

        private void AddTestLegend()
        {
            legendCounter++;
            var item = pool.Find(selectedId);
            var legend = new LegendEntry
            {
                Id = DateTime.UtcNow.Ticks / 10000 + legendCounter,
                UserId = "uji-legend-" + legendCounter,
                Name = "Legend Uji " + legendCounter,
                Role = item?.Role ?? "jungle",
                Ovr = 95,
                Team = fakeData.Teams[legendCounter % fakeData.Teams.Count].Id,
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };
            foreach (var id in PlayerCardView.StatOrder)
                legend.Stats.Add(new KeyValuePair<string, int>(id, UnityEngine.Random.Range(90, 100)));
            // Kartu Legend memakai avatar yang dipilih di panel Pemain.
            if (item != null) portraits.Remember(legend.UserId, item.Id);
            room.wallOfLegend.Add(legend, fakeData, true);
            director.Cut(Shot.Wall);
        }

        /// <summary>Kartu tier tertentu dengan avatar pilihan: reveal lengkap di Marker_CardReveal, lalu cap tim.</summary>
        private void ShowCard(string tier, bool withSound = false)
        {
            var c = roomCards[0];
            if (c == null) return;
            cardCounter++;
            var item = pool.Find(selectedId);
            var role = item?.Role ?? "jungle";
            var player = new TurnPlayer { Slot = 0, UserId = "uji-kartu-" + cardCounter, Name = cardCounter % 3 == 0 ? "NamaPenontonPanjangSekali" + cardCounter : "Penonton " + cardCounter, Role = role };
            var range = fakeData.Tiers.Find(t => t.Id == tier);
            var ovr = range != null ? UnityEngine.Random.Range(range.OvrMin, range.OvrMax + 1) : 70;
            var card = new CardData { Slot = 0, UserId = player.UserId, Role = role, Tier = tier, Ovr = ovr };
            foreach (var id in PlayerCardView.StatOrder)
                card.Stats.Add(new KeyValuePair<string, int>(id, Mathf.Clamp(ovr + UnityEngine.Random.Range(-9, 10), 30, 99)));
            card.Signature = new Signature { Stat = PlayerCardView.StatOrder[cardCounter % 6] };
            c.transform.SetPositionAndRotation(room.cardAnchor.position, room.cardAnchor.rotation);
            c.transform.localScale = Vector3.one;
            if (roomCards[1] != null) roomCards[1].Hide(0);
            portraits.BeginTurn();
            c.Prepare(player, fakeData);
            c.SetAvatar(selectedId);
            // Panjang reveal sama dengan game (jendela reveal 7,5 dtk × 0,9); kartu ke samping di 4,6 dtk.
            c.sideTarget = room.cardResultAnchor;
            c.BeginReveal(card, fakeData, 6.75f, withSound ? sfx : null);
            director.Cut(Shot.Card, 0.6f, c.transform);
            var tl = c.Timeline;
            if (tl != null && !tl.DarkSystem) StartCoroutine(After(tl.ToSide, () => director.Cut(Shot.Wide, 0.9f)));
            StartCoroutine(StampLater(c, (tl != null ? tl.End : 6f) + 0.6f, withSound));
            Debug.Log($"[CoachXuphir] Uji kartu {tier}{(tl != null && tl.FakeOut ? " (fake-out)" : "")}: flip {tl?.Flip:0.00} dtk, stat {tl?.StatsStart:0.00}, " +
                      $"cap tier {tl?.TierStamp:0.00}, ke samping {tl?.ToSide:0.00}, selesai {tl?.End:0.00} (skala {tl?.Scale:0.00}).");
        }

        private IEnumerator After(float seconds, Action action)
        {
            yield return Tween.Wait(seconds);
            action();
        }

        private IEnumerator StampLater(CardViewBase c, float seconds, bool withSound)
        {
            yield return Tween.Wait(seconds);
            if (c.Timeline != null && c.Timeline.DarkSystem) yield break; // Dark System di-poke, tanpa tim.
            var team = fakeData.Teams[UnityEngine.Random.Range(0, fakeData.Teams.Count)];
            c.ApplyResult(new TurnResultData { Slot = 0, Team = team.Id, Outcome = "starter", Text = "" }, fakeData, withSound ? sfx : null);
            Debug.Log($"[CoachXuphir] Uji kartu: potret {portraits.LastMs:0.0} ms, {portraits.TurnRenders} render giliran ini (maks {portraits.MaxTurnRenders}).");
        }

        /// <summary>Folder hasil tombol Render potret: unity/Screenshots/portraits (di build: di samping folder Data).</summary>
        public static string PortraitFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots", "portraits"));

        /// <summary>10 avatar × 4 ekspresi × 7 tier → PNG 512² di <see cref="PortraitFolder"/>. 4 render per frame.</summary>
        private IEnumerator RenderAllPortraits()
        {
            var catalog = AvatarCatalog.Load();
            if (catalog == null)
            {
                portraitBatch = null;
                yield break;
            }
            Directory.CreateDirectory(PortraitFolder);
            var rt = portraits.PortraitTexture(0);
            var n = 0;
            var ms = 0f;
            var expressions = (PlayerExpression[])Enum.GetValues(typeof(PlayerExpression));
            foreach (var e in catalog.avatars)
            foreach (var x in expressions)
            foreach (var tier in CardTierStyle.Tiers)
            {
                if (!portraits.RenderInto(rt, e.id, x, tier, false)) continue;
                ms += portraits.LastMs;
                var tex = AvatarPortraitRenderer.ReadBack(rt);
                File.WriteAllBytes(Path.Combine(PortraitFolder, $"{e.id}_{x.ToString().ToLowerInvariant()}_{tier}.png"), tex.EncodeToPNG());
                Destroy(tex);
                if (++n % 4 == 0) yield return null;
            }
            portraits.Invalidate(0);
            Debug.Log($"[CoachXuphir] Render potret: {n} PNG di {PortraitFolder} (rata-rata {(n > 0 ? ms / n : 0):0.00} ms per potret).");
            portraitBatch = null;
        }

        /// <summary>Giliran di ruangan asli: masuk lewat pintu (shot Door), duduk/berdiri, Coach, kartu, reaksi, keluar.</summary>
        private IEnumerator RoomTurn(int count)
        {
            roomStage.ClearAll();
            var players = new List<TurnPlayer>();
            for (var i = 0; i < count; i++)
            {
                var p = FakePlayer();
                p.Slot = i;
                players.Add(p);
            }
            roomStage.BeginTurn(players, 4.4f, "uji ");
            director.Cut(Shot.Door, 0.6f, roomStage.Follow(0));
            var t = 0f;
            while (t < 4.8f)
            {
                var f = roomStage.Follow(0);
                if (f != null)
                {
                    director.FollowDoorTarget(f);
                    roomCoach.LookAt(f.position + Vector3.up * 1.2f);
                }
                t += Time.deltaTime;
                yield return null;
            }
            roomCoach.LookAt(null);
            director.Cut(Shot.Coach);
            roomCoach.Play(CoachGesture.Talk);
            roomStage.Nervous();
            yield return Tween.Wait(3f);
            director.Cut(Shot.Card, 0.6f, room.cardAnchor);
            yield return Tween.Wait(2.5f);
            director.Cut(Shot.Wide);
            const float outro = 9f;
            for (var i = 0; i < count; i++)
            {
                var tier = i == 0 ? "legend" : "rookie";
                if (i == 0) roomCoach.React(CoachReactions.ForTier(tier));
                roomStage.React(i, tier, outro);
            }
            yield return Tween.Wait(outro);
            roomStage.ExitAll(null);
            simulated = null;
        }

        private PlayerAvatarViewBase Current()
        {
            if (shown != null && pool.IsActive(shown)) return shown.View;
            var a = stage.Avatar(0);
            return a != null ? a.View : null;
        }

        private TurnPlayer FakePlayer()
        {
            turnCounter++;
            var item = pool.Find(selectedId);
            return new TurnPlayer
            {
                Slot = 0,
                UserId = "uji-" + turnCounter,
                Name = "Penonton Uji " + turnCounter,
                Role = item?.Role ?? "jungle",
                RequestedRole = item?.Role ?? "jungle",
            };
        }

        /// <summary>Munculkan avatar terpilih langsung di kursi (untuk mencoba animasi dan ekspresi).</summary>
        private void ShowSelected()
        {
            StopSimulated();
            stage.ClearAll();
            shown = null;
            if (selectedId == null) return;
            if (!pool.TryAcquire(FakePlayer(), 0, out var a, selectedId, "uji ")) return;
            shown = a;
            a.Teleport(stageRoom.Seat(0), stageRoom.SeatFacing(0));
            a.View.Play(AvatarGesture.Sit);
            if (cameraMode != 2)
            {
                cameraMode = 2;
                Frame();
            }
        }

        private void PlayState(PlayerState s)
        {
            var v = Current();
            if (v == null)
            {
                ShowSelected();
                v = Current();
                if (v == null) return;
            }
            if (v is BlockyPlayerView bp && bp.animator != null)
            {
                bp.animator.Play(s);
                // Jalan di tempat supaya langkah kaki terlihat.
                bp.animator.MoveSpeed = s == PlayerState.JalanMasuk ? 1.4f : 0;
            }
            else
            {
                foreach (AvatarGesture g in Enum.GetValues(typeof(AvatarGesture)))
                    if (BlockyPlayerView.StateFor(g) == s) { v.Play(g); break; }
            }
        }

        /// <summary>Satu giliran lengkap seperti di Main (30 dtk diperpendek): masuk, duduk, gugup, reaksi tier, keluar.</summary>
        private IEnumerator SimulateTurn(string tier)
        {
            if (shown != null)
            {
                pool.Release(shown);
                shown = null;
            }
            if (cameraMode != 2)
            {
                cameraMode = 2;
                Frame();
            }
            var players = new List<TurnPlayer> { FakePlayer() };
            stage.BeginTurn(players, 4.4f, "uji ");
            coach.LookAt(stageRoom.insidePoint.position + Vector3.up * 1.2f);
            var t = 0f;
            while (t < 4.6f)
            {
                var f = stage.Follow(0);
                if (f != null) coach.LookAt(f.position + Vector3.up * 1.2f);
                t += Time.deltaTime;
                yield return null;
            }
            coach.LookAt(null);
            coach.Play(CoachGesture.Talk);
            stage.Nervous();
            yield return Tween.Wait(3f);
            coach.Lean(1);
            coach.LookAt(card.position);
            yield return Tween.Wait(2.5f);
            coach.Lean(0);
            coach.LookAt(null);
            coach.React(CoachReactions.ForTier(tier));
            const float outro = 9f;
            stage.React(0, tier, outro);
            yield return Tween.Wait(outro);
            stage.ExitAll(null);
            simulated = null;
        }

        private void StopSimulated()
        {
            if (simulated != null) StopCoroutine(simulated);
            simulated = null;
        }

        // --- Kontrol UI ----------------------------------------------------------------------------

        private float Row(RectTransform root, string title, float y, string[] labels, Action<int> onClick)
        {
            Ui.Label(root, title + "Title", 30, y, 1020, 40, title, 28, TextAnchor.MiddleLeft, Palette.Accent, FontStyle.Bold);
            y += 44;
            const int perRow = 4;
            const float w = 250, h = 64, gap = 6;
            for (var i = 0; i < labels.Length; i++)
            {
                var x = 30 + (i % perRow) * (w + gap);
                var yy = y + (i / perRow) * (h + gap);
                var index = i;
                Button(root, labels[i], x, yy, w, h, labels[i], () => onClick(index));
            }
            return y + ((labels.Length + perRow - 1) / perRow) * (h + gap) + 14;
        }

        private static void Button(RectTransform root, string name, float x, float y, float w, float h, string label, Action onClick)
        {
            var bg = Ui.Panel(root, name, x, y, w, h, Palette.PanelBg);
            // Ui.Panel mematikan raycastTarget (panel HUD); tombol butuh raycast supaya bisa diklik.
            bg.raycastTarget = true;
            var b = bg.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => onClick());
            Ui.Label(bg.transform, "Text", 6, 0, w - 12, h, label, 26, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
        }

        private static void Dropdown(RectTransform root, float x, float y, float w, float h, List<string> options, Action<int> onChange)
        {
            var go = DefaultControls.CreateDropdown(new DefaultControls.Resources());
            go.name = "AvatarDropdown";
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            foreach (var text in go.GetComponentsInChildren<Text>(true))
            {
                text.font = Ui.Font;
                text.fontSize = 28;
                text.color = Color.black;
            }
            var template = go.transform.Find("Template") as RectTransform;
            if (template != null) template.sizeDelta = new Vector2(0, 520);
            var item = go.transform.Find("Template/Viewport/Content/Item") as RectTransform;
            if (item != null) item.sizeDelta = new Vector2(item.sizeDelta.x, 52);
            var content = go.transform.Find("Template/Viewport/Content") as RectTransform;
            if (content != null) content.sizeDelta = new Vector2(content.sizeDelta.x, 56);
            var dd = go.GetComponent<Dropdown>();
            dd.ClearOptions();
            dd.AddOptions(options.Count > 0 ? options : new List<string> { "(AvatarCatalog kosong)" });
            dd.onValueChanged.AddListener(i =>
            {
                if (i >= 0 && i < options.Count) onChange(i);
            });
        }

        private static CoachGesture GestureFor(CoachState s)
        {
            foreach (CoachGesture g in Enum.GetValues(typeof(CoachGesture)))
                if (BlockyCoachView.StateFor(g) == s) return g;
            return CoachGesture.Idle;
        }

        /// <summary>Suara uji: dengung 130 Hz dengan selubung suku kata ~4,5 Hz dan jeda acak.</summary>
        public static AudioClip SyntheticSpeech(float seconds)
        {
            const int rate = 48000;
            var n = (int)(seconds * rate);
            var data = new float[n];
            var rng = new System.Random(7);
            var syllable = 0f;
            var syllableLen = 0.22f;
            var gap = false;
            var phase = 0.0;
            for (var i = 0; i < n; i++)
            {
                var t = i / (float)rate;
                if (t >= syllable + syllableLen)
                {
                    syllable = t;
                    gap = rng.NextDouble() < 0.18;
                    syllableLen = 0.12f + (float)rng.NextDouble() * 0.2f;
                }
                var k = Mathf.Clamp01((t - syllable) / syllableLen);
                var env = gap ? 0 : Mathf.Sin(k * Mathf.PI);
                phase += 2 * Math.PI * 130 / rate;
                var s = Math.Sin(phase) * 0.6 + Math.Sin(phase * 2) * 0.25 + Math.Sin(phase * 3) * 0.12;
                data[i] = (float)(s * env * 0.5);
            }
            var clip = AudioClip.Create("SuaraUji", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
