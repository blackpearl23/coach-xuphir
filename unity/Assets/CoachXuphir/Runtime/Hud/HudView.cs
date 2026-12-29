using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;
using UnityEngine.UI;

namespace CoachXuphir
{
    /// <summary>
    /// Overlay layar mengikuti zona aman TikTok (PRD), dalam koordinat 1080×1920:
    /// <list type="bullet">
    /// <item>0–180 px: kosong (UI TikTok).</item>
    /// <item>Atas-tengah: judul "SCOUT XUPHIR", event aktif, bar energi.</item>
    /// <item>Kanan atas: antrian (jumlah + 5 nama teratas, tanda Priority).</item>
    /// <item>Kiri tengah: Session Top 3.</item>
    /// <item>Tengah: Coach, bubble dialog, kartu (3D).</item>
    /// <item>Bawah ±35% (y ≥ 1248): kosong (komentar dan tombol gift TikTok).</item>
    /// </list>
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        private const float W = HudLayout.Width;
        private const float H = HudLayout.Height;

        private RectTransform frame;
        private CanvasScaler scaler;

        private Text title;
        private readonly List<(Image bg, Text text)> eventChips = new List<(Image, Text)>();
        private Image energyFill;
        private Text energyText;
        private Text sessionText;

        private Text queueHeader;
        private readonly List<(GameObject root, Text name, Text role, Image lane, Text laneText)> queueRows = new List<(GameObject, Text, Text, Image, Text)>();

        private readonly List<(GameObject root, Text name, Text role, Text ovr)> topRows = new List<(GameObject, Text, Text, Text)>();
        private Text topEmpty;

        private CanvasGroup bubble;
        private Text bubbleHeader;
        private Text bubbleText;
        private float bubbleUntil;

        private CanvasGroup banner;
        private Image bannerBg;
        private Text bannerText;
        private Text bannerSub;
        private float bannerUntil;

        private CanvasGroup toast;
        private Text toastText;
        private float toastUntil;

        private Text status;
        private Text debug;
        private GameObject safeOverlay;

        private readonly Dictionary<string, double?> eventEnds = new Dictionary<string, double?>();
        private BootstrapData data = BootstrapData.Defaults();

        public bool DebugVisible
        {
            get => debug != null && debug.enabled;
            set
            {
                if (debug != null) debug.enabled = value;
                if (safeOverlay != null) safeOverlay.SetActive(value);
            }
        }

        public static HudView Create(Transform parent)
        {
            var go = new GameObject("HUD", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var hud = go.AddComponent<HudView>();
            hud.scaler = go.AddComponent<CanvasScaler>();
            hud.scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            hud.scaler.referenceResolution = new Vector2(W, H);
            hud.Build((RectTransform)go.transform);
            return hud;
        }

        public void SetBootstrap(BootstrapData b) => data = b ?? BootstrapData.Defaults();

        private void Build(RectTransform root)
        {
            // Bingkai 1080×1920 di tengah layar; CanvasScaler menyesuaikan skala bila jendela bukan 9:16.
            frame = Ui.Centered(root, "SafeFrame", 0, 0, W, H);
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.anchoredPosition = Vector2.zero;
            var f = frame.transform;

            // --- Atas-tengah: judul, event, energi -------------------------------------------------
            var tz = HudLayout.Title;
            Ui.Panel(f, "TitleBg", tz.X, tz.Y, tz.W, 190, Palette.PanelBg);
            title = Ui.Label(f, "Title", tz.X, tz.Y + 4, tz.W, 78, "SCOUT XUPHIR", 66, TextAnchor.MiddleCenter, Palette.Accent, FontStyle.Bold);
            Ui.Outline(title, new Color(0, 0, 0, 0.9f), 3);
            for (var i = 0; i < 3; i++)
            {
                var bg = Ui.Panel(f, "Event" + i, 0, 272, 250, 44, Palette.Accent);
                var t = Ui.Label(bg.transform, "Text", 6, 0, 238, 44, "", 26, TextAnchor.MiddleCenter, Palette.Ink, FontStyle.Bold, bestFit: true);
                bg.gameObject.SetActive(false);
                eventChips.Add((bg, t));
            }
            Ui.Label(f, "EnergyLabel", 174, 324, 180, 40, "ENERGI", 28, TextAnchor.MiddleLeft, Palette.TextDim, FontStyle.Bold);
            energyFill = Ui.Bar(f, "Energy", 300, 333, 480, 22, new Color(1, 1, 1, 0.12f), Palette.Accent);
            energyText = Ui.Label(f, "EnergyPct", 790, 324, 120, 40, "0%", 30, TextAnchor.MiddleRight, Palette.TextMain, FontStyle.Bold);
            sessionText = Ui.Label(f, "Session", 150, 384, 780, 36, "", 26, TextAnchor.MiddleCenter, Palette.TextDim);
            Ui.Outline(sessionText);

            // --- Kanan atas: antrian ---------------------------------------------------------------
            var qz = HudLayout.Queue;
            float qx = qz.X, qy = qz.Y, qw = qz.W;
            Ui.Panel(f, "QueueBg", qx, qy, qw, qz.H, Palette.PanelBg);
            queueHeader = Ui.Label(f, "QueueHeader", qx + 16, qy + 6, qw - 32, 48, "ANTRIAN  0", 32, TextAnchor.MiddleLeft, Palette.Accent, FontStyle.Bold);
            for (var i = 0; i < 5; i++)
            {
                var y = qy + 58 + i * 50;
                var row = Ui.Rect(f, "QueueRow" + i, qx + 12, y, qw - 24, 46);
                var name = Ui.Label(row, "Name", 4, 0, 168, 46, "", 28, TextAnchor.MiddleLeft, Palette.TextMain, FontStyle.Bold, bestFit: true);
                var role = Ui.Label(row, "Role", 172, 0, 56, 46, "", 22, TextAnchor.MiddleCenter, Palette.TextDim, FontStyle.Bold, bestFit: true);
                var lane = Ui.Panel(row, "Lane", 232, 9, 62, 28, Palette.Accent);
                var laneText = Ui.Label(lane.transform, "Text", 0, 0, 62, 28, "", 16, TextAnchor.MiddleCenter, Palette.Ink, FontStyle.Bold, bestFit: true);
                row.gameObject.SetActive(false);
                queueRows.Add((row.gameObject, name, role, lane, laneText));
            }

            // --- Kiri tengah: Session Top 3 ---------------------------------------------------------
            var topz = HudLayout.Top3;
            float tx = topz.X, ty = topz.Y, tw = topz.W;
            Ui.Panel(f, "TopBg", tx, ty, tw, topz.H, Palette.PanelBg);
            Ui.Label(f, "TopHeader", tx + 16, ty + 6, tw - 32, 50, "TOP 3 SESI", 32, TextAnchor.MiddleLeft, Palette.Accent, FontStyle.Bold);
            topEmpty = Ui.Label(f, "TopEmpty", tx + 16, ty + 60, tw - 32, 74, "Belum ada kartu", 26, TextAnchor.MiddleLeft, Palette.TextDim);
            for (var i = 0; i < 3; i++)
            {
                var y = ty + 60 + i * 74;
                var row = Ui.Rect(f, "TopRow" + i, tx + 12, y, tw - 24, 70);
                Ui.Label(row, "Rank", 0, 0, 40, 70, (i + 1).ToString(), 40, TextAnchor.MiddleCenter, Palette.TextDim, FontStyle.Bold);
                var name = Ui.Label(row, "Name", 46, 4, 210, 38, "", 28, TextAnchor.MiddleLeft, Palette.TextMain, FontStyle.Bold, bestFit: true);
                var role = Ui.Label(row, "Role", 46, 40, 210, 28, "", 22, TextAnchor.MiddleLeft, Palette.TextDim);
                var ovr = Ui.Label(row, "Ovr", 256, 0, 90, 70, "", 46, TextAnchor.MiddleRight, Color.white, FontStyle.Bold);
                Ui.Outline(ovr);
                row.gameObject.SetActive(false);
                topRows.Add((row.gameObject, name, role, ovr));
            }

            // --- Tengah: banner hasil draft; bubble dialog di area kursi ------------------------------
            var bz = HudLayout.Banner;
            var bannerRt = Ui.Rect(f, "Banner", bz.X, bz.Y, bz.W, bz.H);
            banner = bannerRt.gameObject.AddComponent<CanvasGroup>();
            bannerBg = Ui.Fill(bannerRt, "Bg", Palette.PanelBg);
            bannerText = Ui.Label(bannerRt, "Text", 20, 2, 960, 56, "", 48, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, bestFit: true);
            Ui.Outline(bannerText, new Color(0, 0, 0, 0.9f), 3);
            bannerSub = Ui.Label(bannerRt, "Sub", 20, 58, 960, 36, "", 26, TextAnchor.MiddleCenter, Palette.TextMain, FontStyle.Italic, bestFit: true);
            banner.alpha = 0;

            var bub = HudLayout.Bubble;
            var bh = bub.H;
            var bubbleRt = Ui.Rect(f, "Bubble", bub.X, bub.Y, bub.W, bh);
            bubble = bubbleRt.gameObject.AddComponent<CanvasGroup>();
            Ui.Fill(bubbleRt, "Bg", new Color(0.97f, 0.96f, 0.92f, 0.96f));
            Ui.Panel(bubbleRt, "Accent", 0, 0, 10, bh, Palette.Accent);
            bubbleHeader = Ui.Label(bubbleRt, "Header", 30, 6, 900, 36, "", 28, TextAnchor.MiddleLeft, Palette.Hex("#9A5B00"), FontStyle.Bold);
            bubbleText = Ui.Label(bubbleRt, "Text", 30, 42, 910, bh - 48, "", 38, TextAnchor.UpperLeft, Palette.Ink, FontStyle.Bold, bestFit: true);
            bubble.alpha = 0;

            // --- Toast gift (di bawah judul, kiri) ---------------------------------------------------
            var toz = HudLayout.Toast;
            var toastRt = Ui.Rect(f, "Toast", toz.X, toz.Y, toz.W, toz.H);
            toast = toastRt.gameObject.AddComponent<CanvasGroup>();
            Ui.Fill(toastRt, "Bg", Palette.Accent.WithAlpha(0.95f));
            toastText = Ui.Label(toastRt, "Text", 16, 0, 568, 74, "", 32, TextAnchor.MiddleLeft, Palette.Ink, FontStyle.Bold, bestFit: true);
            toast.alpha = 0;

            // --- Status koneksi dan debug (zona bawah: hanya untuk operator) -------------------------
            var sz = HudLayout.Status;
            status = Ui.Label(f, "Status", sz.X, sz.Y, sz.W, sz.H, "", 26, TextAnchor.MiddleLeft, Palette.Hex("#FF8A65"), FontStyle.Bold, bestFit: true);
            Ui.Outline(status);
            debug = Ui.Label(f, "Debug", 20, 1460, 700, 380, "", 24, TextAnchor.LowerLeft, Color.white);
            Ui.Outline(debug);
            debug.enabled = false;

            // --- Overlay zona aman TikTok (F1): dua kotak cyan, anak SafeFrame supaya selalu di dalam 1080×1920.
            safeOverlay = Ui.Rect(f, "SafeZoneOverlay", 0, 0, W, H).gameObject;
            var cyan = new Color(0f, 0.9f, 1f, 0.9f);
            Outline(safeOverlay.transform, "TopReserved", 0, 0, W, HudLayout.TopReserved, cyan, 4);
            Outline(safeOverlay.transform, "BottomReserved", 0, HudLayout.BottomReservedFrom, W, H - HudLayout.BottomReservedFrom, cyan, 4);
            Ui.Label(safeOverlay.transform, "TopLabel", 12, 8, 600, 34, "UI TikTok (atas 0–180)", 24, TextAnchor.UpperLeft, cyan, FontStyle.Bold);
            Ui.Label(safeOverlay.transform, "BottomLabel", 12, HudLayout.BottomReservedFrom + 8, 800, 34,
                $"UI TikTok: komentar & tombol (y ≥ {HudLayout.BottomReservedFrom:0})", 24, TextAnchor.UpperLeft, cyan, FontStyle.Bold);
            foreach (var g in safeOverlay.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            safeOverlay.SetActive(false);
        }

        /// <summary>Garis tepi kotak (tanpa isi), koordinat kiri atas seperti tabel zona aman.</summary>
        private static void Outline(Transform parent, string name, float x, float y, float w, float h, Color color, float t)
        {
            var box = Ui.Rect(parent, name, x, y, w, h);
            Ui.Panel(box, "Top", 0, 0, w, t, color);
            Ui.Panel(box, "Bottom", 0, h - t, w, t, color);
            Ui.Panel(box, "Left", 0, 0, t, h, color);
            Ui.Panel(box, "Right", w - t, 0, t, h, color);
        }

        // ------------------------------------------------------------------------------------------

        public void SetStatus(string text) => status.text = text ?? "";

        public void SetDebug(string text)
        {
            if (debug.enabled) debug.text = text;
        }

        public void SetSession(bool active, string text = null)
            => sessionText.text = active ? "" : text ?? "Menunggu operator memulai sesi…";

        public void SetEnergy(int percent)
        {
            energyFill.fillAmount = Mathf.Clamp01(percent / 100f);
            energyText.text = percent + "%";
        }

        public void SetQueue(QueueUpdateMsg q)
        {
            queueHeader.text = "ANTRIAN  " + q.Length;
            for (var i = 0; i < queueRows.Count; i++)
            {
                var row = queueRows[i];
                if (i >= q.Top.Count)
                {
                    row.root.SetActive(false);
                    continue;
                }
                var item = q.Top[i];
                row.root.SetActive(true);
                row.name.text = Ui.Clip(item.Name, 16);
                row.role.text = Palette.RoleShort(item.Role);
                row.role.color = Palette.Role(item.Role);
                var lane = Palette.LaneLabel(item.Lane);
                row.lane.gameObject.SetActive(lane.Length > 0);
                row.lane.color = Palette.LaneColor(item.Lane);
                row.laneText.text = lane;
            }
        }

        public void SetTop3(LeaderboardMsg lb)
        {
            topEmpty.enabled = lb.Top3.Count == 0;
            for (var i = 0; i < topRows.Count; i++)
            {
                var row = topRows[i];
                if (i >= lb.Top3.Count)
                {
                    row.root.SetActive(false);
                    continue;
                }
                var e = lb.Top3[i];
                row.root.SetActive(true);
                row.name.text = Ui.Clip(e.Name, 18);
                row.role.text = data.RoleLabel(e.Role) + " · " + data.TierLabel(e.Tier);
                row.role.color = Palette.Role(e.Role);
                row.ovr.text = e.Ovr.ToString();
                row.ovr.color = Palette.TierAccent(e.Tier);
            }
        }

        public void EventStarted(string name, double? endsAt)
        {
            if (name == null) return;
            eventEnds[name] = endsAt;
            RefreshEvents(Time.realtimeSinceStartupAsDouble);
        }

        public void EventEnded(string name)
        {
            if (name == null) return;
            eventEnds.Remove(name);
            RefreshEvents(Time.realtimeSinceStartupAsDouble);
        }

        public void ClearEvents()
        {
            eventEnds.Clear();
            RefreshEvents(Time.realtimeSinceStartupAsDouble);
        }

        public bool EventActive(string name) => eventEnds.ContainsKey(name);

        private void RefreshEvents(double now)
        {
            var i = 0;
            foreach (var kv in eventEnds)
            {
                if (i >= eventChips.Count) break;
                // Musim Baru hanya tanda singkat; event tanpa durasi lain tetap tampil tanpa hitung mundur.
                var label = data.EventLabel(kv.Key).ToUpperInvariant();
                if (kv.Value.HasValue)
                {
                    var left = Mathf.Max(0, (float)(kv.Value.Value - now));
                    label += $"  {(int)left / 60}:{(int)left % 60:00}";
                }
                var chip = eventChips[i];
                chip.bg.gameObject.SetActive(true);
                chip.bg.color = kv.Key == "ngamuk" ? Palette.AmbientNgamuk : kv.Key == "happyhour" ? Palette.AmbientHappyHour : Palette.Accent;
                chip.text.text = label;
                i++;
            }
            var count = i;
            for (; i < eventChips.Count; i++) eventChips[i].bg.gameObject.SetActive(false);
            // Susun chip di tengah.
            const float chipW = 250, gap = 12;
            var total = count * chipW + Mathf.Max(0, count - 1) * gap;
            for (var c = 0; c < count; c++)
            {
                var rt = eventChips[c].bg.rectTransform;
                rt.anchoredPosition = new Vector2(W / 2 - total / 2 + c * (chipW + gap), -272);
            }
            title.rectTransform.anchoredPosition = new Vector2(150, count > 0 ? -186 : -206);
        }

        public void ShowBubble(string header, string text, float seconds)
        {
            bubbleHeader.text = header ?? "";
            bubbleText.text = text ?? "";
            bubbleUntil = Time.time + Mathf.Max(1.5f, seconds);
        }

        public void HideBubble() => bubbleUntil = 0;

        public void ShowBanner(string text, string sub, Color color, float seconds)
        {
            bannerText.text = text ?? "";
            bannerText.color = color;
            bannerSub.text = sub ?? "";
            bannerBg.color = Color.Lerp(Palette.PanelBg, color.WithAlpha(0.75f), 0.25f);
            bannerUntil = Time.time + seconds;
        }

        public void HideBanner() => bannerUntil = 0;

        public void ShowToast(string text, float seconds = 3f)
        {
            toastText.text = text;
            toastUntil = Time.time + seconds;
        }

        private float lastEventRefresh;

        private void Update()
        {
            // Jendela bukan 9:16: cocokkan sisi yang lebih sempit supaya bingkai 1080×1920 utuh terlihat.
            var aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : W / H;
            scaler.matchWidthOrHeight = aspect > W / H ? 1f : 0f;

            Fade(bubble, Time.time < bubbleUntil, 6f);
            Fade(banner, Time.time < bannerUntil, 5f);
            Fade(toast, Time.time < toastUntil, 5f);
            if (eventEnds.Count > 0 && Time.time - lastEventRefresh > 0.25f)
            {
                lastEventRefresh = Time.time;
                RefreshEvents(Time.realtimeSinceStartupAsDouble);
            }
        }

        private static void Fade(CanvasGroup g, bool visible, float speed)
            => g.alpha = Mathf.MoveTowards(g.alpha, visible ? 1 : 0, speed * Time.deltaTime);
    }
}
