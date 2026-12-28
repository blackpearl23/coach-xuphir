using System;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Scene uji Coach (Assets/Scenes/CoachTest.unity): meja + kursi + Coach dan tombol untuk memicu setiap
    /// state animasi, setiap ekspresi, dan reaksi setiap tier, plus tengok/condong/angguk/Ngamuk dan suara uji
    /// sintetis untuk lip flap. Tidak tersambung ke Game Server (GameRoot tidak dibuat di scene ini).
    /// </summary>
    public sealed class CoachTestBench : MonoBehaviour
    {
        [Tooltip("Prefab Coach. Kosong = slot coach di PrefabCatalog, lalu placeholder.")]
        public CoachViewBase coachPrefab;

        private CoachViewBase coach;
        private CoachAnimator anim;
        private FaceController face;
        private AudioSource voice;
        private Camera cam;
        private Text info;
        private CanvasScaler scaler;
        private bool ngamuk;
        private bool closeUp = true;
        private Transform door;
        private Transform card;
        private bool lookDoor;
        private bool lookCard;

        private void Start()
        {
            BuildStage();
            BuildUi();
        }

        private void BuildStage()
        {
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
            var stage = new GameObject("Stage").transform;
            Mats.Primitive(PrimitiveType.Cube, "Floor", stage, new Vector3(0, -0.01f, 0), new Vector3(6, 0.02f, 6), Palette.Hex("#3A3F4B"));
            Mats.Primitive(PrimitiveType.Cube, "DeskTop", stage, new Vector3(0, 0.78f, 0.9f), new Vector3(2.0f, 0.06f, 0.85f), Palette.Hex("#7A5638"));
            Mats.Primitive(PrimitiveType.Cube, "DeskFront", stage, new Vector3(0, 0.4f, 1.3f), new Vector3(2.0f, 0.75f, 0.05f), Palette.Hex("#5A3E2B"));
            Mats.Primitive(PrimitiveType.Cube, "Seat", stage, new Vector3(0, 0.5f, -0.15f), new Vector3(0.6f, 0.1f, 0.55f), Palette.Hex("#8B1E2D"));
            Mats.Primitive(PrimitiveType.Cube, "Back", stage, new Vector3(0, 1.15f, -0.4f), new Vector3(0.62f, 1.2f, 0.1f), Palette.Hex("#8B1E2D"));
            door = new GameObject("DoorTarget").transform;
            door.position = new Vector3(-2.5f, 1.3f, 1.2f);
            Mats.Primitive(PrimitiveType.Cube, "Door", stage, door.position, new Vector3(0.1f, 2.1f, 0.9f), Palette.Hex("#6B4A2F"));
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
            coach.SetVoiceSource(voice);
            Frame();
        }

        private void Frame()
        {
            var target = coach.Head.position + new Vector3(0, -0.15f, 0);
            cam.transform.position = closeUp ? new Vector3(0.25f, 1.45f, 2.3f) : new Vector3(0.9f, 1.5f, 3.9f);
            if (!closeUp) target = new Vector3(0, 0.95f, 0.2f);
            cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position);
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
            if (coach == null) return;
            if (lookDoor) coach.LookAt(door.position);
            else if (lookCard) coach.LookAt(card.position);
            if (info != null)
            {
                var state = anim != null ? $"{anim.State} ({anim.StateTime:0.0} dtk)" : coach.Current.ToString();
                var f = face != null ? $"{face.Shown} (aktif {face.Active}, dasar {face.Base}){(face.Blinking ? " kedip" : "")}  level {face.Level:0.00}" : "-";
                info.text = $"Scene uji model, TIDAK tersambung ke server. Simulasi: buka Scenes/Main.unity\nState: {state}\nWajah: {f}";
            }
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

            info = Ui.Label(root, "Info", 30, 24, 1020, 150, "", 30, TextAnchor.UpperLeft, Color.white, FontStyle.Bold);
            Ui.Outline(info);

            var y = 1150f;
            y = Row(root, "State", y, Enum.GetNames(typeof(CoachState)), i =>
            {
                var s = (CoachState)i;
                if (anim != null) anim.Play(s);
                else coach.Play(GestureFor(s));
            });
            y = Row(root, "Ekspresi", y, Enum.GetNames(typeof(CoachExpression)), i => coach.SetExpression((CoachExpression)i, 3f));
            y = Row(root, "Tier", y, CoachReactions.Tiers, i => coach.React(CoachReactions.ForTier(CoachReactions.Tiers[i])));
            Row(root, "Lain", y, new[] { "Lihat pintu", "Lihat kartu", "Condong", "Angguk", "Ngamuk", "Suara uji", "Kedip", "Kamera" }, i =>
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
                    case 7:
                        closeUp = !closeUp;
                        Frame();
                        break;
                }
            });
        }

        private bool leanOn;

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
                var bg = Ui.Panel(root, labels[i], x, yy, w, h, Palette.PanelBg);
                var b = bg.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                var index = i;
                b.onClick.AddListener(() => onClick(index));
                Ui.Label(bg.transform, "Text", 6, 0, w - 12, h, labels[i], 26, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            }
            return y + ((labels.Length + perRow - 1) / perRow) * (h + gap) + 14;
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
