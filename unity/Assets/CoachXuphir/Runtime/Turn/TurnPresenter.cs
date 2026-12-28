using System;
using System.Collections;
using System.Collections.Generic;
using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Menerjemahkan timeline giliran (TurnSequencer) menjadi adegan:
    /// <list type="number">
    /// <item>0–5 dtk: pintu terbuka, avatar jalan masuk dan duduk; kamera dari arah pintu lalu wide.</item>
    /// <item>5–9 dtk: komentar Coach (bubble + suara intro), close-up Coach.</item>
    /// <item>9–15 dtk: kartu berputar, frame tier menyala, stat terisi, OVR terakhir; shot kartu.</item>
    /// <item>15–20 dtk: reaksi Coach + hasil draft + logo tim, avatar bereaksi, Draft Board menyala.</item>
    /// <item>turn.done: Pro ke atas berdiri di samping Draft Board, lainnya jalan keluar sambil avatar
    /// berikutnya masuk.</item>
    /// </list>
    /// </summary>
    public sealed class TurnPresenter : MonoBehaviour, ITurnPresenter
    {
        public RoomView room;
        public CoachViewBase coach;
        public CameraDirector director;
        public HudView hud;
        public CoachVoice voice;
        public Sfx sfx;
        public ImageCache images;
        public CardViewBase[] cards = new CardViewBase[2];
        public Func<PlayerAvatarViewBase> avatarFactory;
        public Func<BootstrapData> data;
        public int maxStanding = 3;

        private readonly Dictionary<int, AvatarController> seated = new Dictionary<int, AvatarController>();
        private readonly List<AvatarController> standing = new List<AvatarController>();
        private readonly List<Coroutine> routines = new List<Coroutine>();
        private TurnStartMsg turn;
        private CardRevealMsg revealed;
        private bool introStarted;
        private bool resultRunning;
        private float doorCloseAt;
        private Transform lookFollow;

        public bool IsBusy
        {
            get
            {
                if (resultRunning) return true;
                foreach (var c in cards) if (c != null && c.Busy) return true;
                // Coach masih membicarakan pemain ini (reaksi/komentar tim): tahan turn.done supaya avatar
                // berikutnya tidak masuk dan kamera tidak pindah di tengah kalimat. TurnSequencer tetap
                // memaksa turn.done sebelum timeout server.
                if (turn != null && voice != null && voice.Scheduler.HoldsTurn(turn.TurnId, CoachVoice.Now)) return true;
                return false;
            }
        }

        public int Standing => standing.Count;
        /// <summary>Jumlah reaksi hasil kartu yang dimainkan Coach (untuk test dan overlay debug).</summary>
        public int ReactionCount { get; private set; }
        public string LastReactionTier { get; private set; }
        public int Seated => seated.Count;

        private BootstrapData Data => data?.Invoke() ?? BootstrapData.Defaults();

        // ------------------------------------------------------------------------------------------

        public void BeginTurn(TurnStartMsg msg, TurnTimeline tl)
        {
            StopRoutines();
            turn = msg;
            revealed = null;
            introStarted = false;
            resultRunning = false;
            seated.Clear();
            hud.HideBanner();
            coach.Play(CoachGesture.Idle);
            coach.Lean(0);
            coach.ResetExpression();

            var enter = (float)tl.EnterLength;
            UseDoor(enter * 0.85f);
            sfx.Play(SfxKind.Door, 0.7f);

            var split = msg.Players.Count > 1;
            director.cardSpan = split ? 1.25f : 0.62f;
            foreach (var p in msg.Players)
            {
                var slot = Mathf.Clamp(p.Slot, 0, 1);
                var avatar = SpawnAvatar(p);
                seated[slot] = avatar;
                var delay = slot * 0.4f;
                routines.Add(StartCoroutine(EnterRoutine(avatar, slot, delay, enter * 0.8f - delay)));

                var card = cards[slot];
                if (card == null) continue;
                var anchor = split ? room.cardSplitAnchors[slot] : room.cardAnchor;
                card.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
                card.transform.localScale = Vector3.one * (split ? 0.82f : 1f);
                card.Prepare(p, Data, images);
            }
            if (!split && cards[1] != null) cards[1].Hide(0);

            var first = seated.TryGetValue(0, out var a0) ? a0.transform : null;
            // Coach menoleh ke pintu dan mengikuti avatar yang berjalan masuk.
            lookFollow = first;
            if (first == null && room.insidePoint != null) coach.LookAt(room.insidePoint.position + Vector3.up * 1.2f);
            director.Cut(Shot.Door, 0.4f, first);
            routines.Add(StartCoroutine(After(enter * 0.62f, () => director.Cut(Shot.Wide, 1.0f))));
        }

        public void Intro(TurnStartMsg msg, TurnTimeline tl)
        {
            introStarted = true;
            director.Cut(Shot.Coach, 0.8f);
            lookFollow = null;
            coach.LookAt(null);
            coach.Play(CoachGesture.Talk);
            coach.ResetExpression();
            foreach (var a in seated.Values)
                if (a.View.Current == AvatarGesture.Sit) a.View.Play(AvatarGesture.Nervous);

            var d = Data;
            for (var i = 0; i < msg.Players.Count; i++)
            {
                var p = msg.Players[i];
                var header = $"{p.Name}  ·  {d.RoleLabel(p.Role)}";
                if (string.IsNullOrEmpty(p.IntroLineId))
                {
                    if (i == 0) hud.ShowBubble(header, "Coba saya lihat dulu kemampuanmu...", (float)(tl.RevealAt - tl.IntroAt));
                    continue;
                }
                voice.Say(new VoiceRequest
                {
                    LineId = p.IntroLineId,
                    Priority = VoicePriority.Turn,
                    TurnId = msg.TurnId,
                    Header = header,
                    // Pemain kedua (Double Scout) hanya disapa bila masih sempat sebelum reveal.
                    FinishBy = i == 0 ? double.NaN : tl.RevealAt + 0.8,
                    MaxWait = 8,
                });
            }
        }

        public void Reveal(CardRevealMsg msg, TurnTimeline tl)
        {
            revealed = msg;
            var split = msg.Cards.Count > 1;
            director.Cut(Shot.Card, 0.6f, split ? room.cardAnchor : cards[0]?.transform);
            var length = (float)tl.RevealLength * 0.9f;
            var d = Data;
            CardData best = null;
            foreach (var c in msg.Cards)
            {
                var card = cards[Mathf.Clamp(c.Slot, 0, 1)];
                if (card != null) card.BeginReveal(c, d, length, sfx);
                if (best == null || Palette.TierRank(c.Tier) > Palette.TierRank(best.Tier)) best = c;
                var avatar = seated.TryGetValue(c.Slot, out var a) ? a : null;
                if (avatar != null) avatar.Tier = c.Tier;
            }
            if (best == null) return;

            // Coach condong ke depan menatap kartu, lalu bereaksi sekilas saat OVR muncul.
            lookFollow = null;
            coach.Lean(1);
            var cardPos = split ? room.cardAnchor.position : cards[0] != null ? cards[0].transform.position : room.cardAnchor.position;
            coach.LookAt(cardPos);
            routines.Add(StartCoroutine(After(length * 0.8f, () =>
            {
                if (coach.HasFace) coach.SetExpression(CoachReactions.PreviewExpression(best.Tier));
                else coach.Play(PreviewGesture(best.Tier));
            })));

            // Komentar stat ekstrem (≥ 90 / ≤ 40) bila masih muat sebelum hasil draft.
            if (!string.IsNullOrEmpty(best.StatLineId))
            {
                voice.Say(new VoiceRequest
                {
                    LineId = best.StatLineId,
                    Priority = VoicePriority.Turn,
                    TurnId = msg.TurnId,
                    Header = best.Signature != null ? best.Signature.Label : null,
                    FinishBy = tl.ResultAt + 0.3,
                    MaxWait = tl.RevealLength,
                });
            }
        }

        public void Result(TurnResultMsg msg, TurnTimeline tl)
        {
            routines.Add(StartCoroutine(ResultRoutine(msg, tl)));
        }

        public void Finish(int turnId)
        {
            StopRoutines();
            resultRunning = false;
            foreach (var c in cards) if (c != null) c.Hide(0.45f);
            foreach (var kv in seated)
            {
                var a = kv.Value;
                if (a == null) continue;
                if (Palette.TierRank(a.Tier) >= Palette.TierRank("pro")) StandByBoard(a);
                else Leave(a, 3.2f);
            }
            seated.Clear();
            turn = null;
            lookFollow = null;
            coach.LookAt(null);
            coach.Lean(0);
            coach.Play(CoachGesture.Idle);
        }

        public void Abort(int turnId)
        {
            StopRoutines();
            resultRunning = false;
            voice.CancelTurn(turnId);
            foreach (var c in cards) if (c != null) c.Hide(0.25f);
            foreach (var a in seated.Values)
            {
                if (a == null) continue;
                a.View.Play(AvatarGesture.Sad);
                Leave(a, 3f);
            }
            seated.Clear();
            turn = null;
            hud.HideBubble();
            hud.ShowBanner("Giliran dilewati", "", Palette.TextDim, 2f);
            director.Cut(Shot.Wide, 0.8f);
            lookFollow = null;
            coach.LookAt(null);
            coach.Lean(0);
            coach.Play(CoachGesture.ShakeHead);
        }

        /// <summary>Musim Baru / sesi berakhir: kosongkan pemain yang berdiri di Draft Board.</summary>
        public void ClearStanding()
        {
            foreach (var a in standing.ToArray()) if (a != null) Leave(a, 3.5f);
            standing.Clear();
        }

        // ------------------------------------------------------------------------------------------

        private IEnumerator ResultRoutine(TurnResultMsg msg, TurnTimeline tl)
        {
            resultRunning = true;
            var d = Data;
            var outro = (float)tl.OutroLength;
            TurnResultData best = null;
            string bestTier = null;
            foreach (var r in msg.Results)
            {
                var tier = TierOf(r.Slot);
                if (best == null || Palette.TierRank(tier) > Palette.TierRank(bestTier))
                {
                    best = r;
                    bestTier = tier;
                }
            }
            if (best == null)
            {
                resultRunning = false;
                yield break;
            }

            director.Cut(Shot.Wide, 0.8f);
            coach.Lean(0);
            coach.LookAt(null);
            coach.React(CoachReactions.ForTier(bestTier));
            ReactionCount++;
            LastReactionTier = bestTier;

            // Suara: reaksi tier, lalu satu kalimat tim (rival > tolak > tim) bila masih muat.
            if (!string.IsNullOrEmpty(best.ReactLineId))
                voice.Say(new VoiceRequest { LineId = best.ReactLineId, Priority = VoicePriority.Turn, TurnId = msg.TurnId, Header = Header(best), MaxWait = 10 });
            var second = best.RivalLineId ?? best.RejectLineId ?? best.TeamLineId;
            if (!string.IsNullOrEmpty(second))
                voice.Say(new VoiceRequest { LineId = second, Priority = VoicePriority.Turn, TurnId = msg.TurnId, Header = Header(best), FinishBy = tl.End + 2.5, MaxWait = 8 });

            // Banner hasil draft. Teks kalimat tim tetap tampil walau suaranya tidak sempat diputar.
            var split = msg.Results.Count > 1;
            var team = d.Team(best.Team);
            var color = team != null ? Palette.Hex(team.Color, Palette.Accent) : Palette.TierAccent(bestTier);
            var sub = split ? Other(msg, best)?.Text : d.Line(second)?.Text;
            hud.ShowBanner(best.Text, sub, color, outro + 1.5f);

            foreach (var r in msg.Results)
            {
                var slot = Mathf.Clamp(r.Slot, 0, 1);
                var card = cards[slot];
                if (card != null) card.ApplyResult(r, d, sfx);
                if (r.Contenders.Count > 1)
                {
                    room.draftBoard.Contest(r.Contenders, outro * 0.35f);
                    var winner = r.Team;
                    routines.Add(StartCoroutine(After(outro * 0.35f, () => room.draftBoard.Flash(winner))));
                }
                else if (r.Team != null)
                {
                    room.draftBoard.Flash(r.Team);
                }
                if (seated.TryGetValue(slot, out var avatar) && avatar != null)
                {
                    var rank = Palette.TierRank(TierOf(slot));
                    avatar.View.Play(rank >= Palette.TierRank("rising") ? AvatarGesture.Celebrate
                        : rank <= Palette.TierRank("rookie") ? AvatarGesture.Sad
                        : AvatarGesture.Idle);
                }
            }

            // Kartu tunggal bergeser ke samping supaya Coach dan Draft Board terlihat.
            if (!split && cards[0] != null && room.cardResultAnchor != null)
            {
                var t = cards[0].transform;
                var fromPos = t.position;
                var fromRot = t.rotation;
                var to = room.cardResultAnchor;
                routines.Add(StartCoroutine(Tween.Run(0.6f, k =>
                {
                    t.SetPositionAndRotation(Vector3.LerpUnclamped(fromPos, to.position, k), Quaternion.SlerpUnclamped(fromRot, to.rotation, k));
                    t.localScale = Vector3.one * Mathf.Lerp(1f, 0.72f, k);
                })));
            }

            if (bestTier == "legend")
            {
                yield return Tween.Wait(outro * 0.4f);
                director.Cut(Shot.Wall, 0.9f);
                yield return Tween.Wait(outro * 0.45f);
            }
            else
            {
                yield return Tween.Wait(outro * 0.85f);
            }
            resultRunning = false;
        }

        private AvatarController SpawnAvatar(TurnPlayer p)
        {
            var view = avatarFactory();
            var d = Data;
            view.transform.SetParent(transform, false);
            view.SetJersey(Palette.Role(p.Role));
            var tag = Nametag.Create(view.NametagAnchor, p.Name, d.RoleLabel(p.Role), Palette.Role(p.Role), p.AvatarUrl, images);
            var avatar = AvatarController.Create(view, tag, p.UserId);
            var inside = room.insidePoint.position;
            var outside = room.outsidePoint.position;
            avatar.Teleport(outside, Quaternion.LookRotation(new Vector3(inside.x - outside.x, 0, inside.z - outside.z)));
            view.Play(AvatarGesture.Idle);
            return avatar;
        }

        private IEnumerator EnterRoutine(AvatarController avatar, int slot, float delay, float duration)
        {
            if (delay > 0) yield return Tween.Wait(delay);
            if (avatar == null) yield break;
            var done = false;
            avatar.WalkPath(room.EnterPath(slot), Mathf.Max(1f, duration), room.SeatFacing(slot), () => done = true);
            while (!done && avatar != null) yield return null;
            if (avatar != null) avatar.View.Play(introStarted ? AvatarGesture.Nervous : AvatarGesture.Sit);
        }

        private void StandByBoard(AvatarController a)
        {
            if (standing.Count >= maxStanding && room.standSpots.Length > 0)
            {
                var oldest = standing[0];
                standing.RemoveAt(0);
                if (oldest != null) Leave(oldest, 3.5f);
            }
            var used = new HashSet<Transform>();
            foreach (var s in standing) if (s != null && SpotOf(s) != null) used.Add(SpotOf(s));
            Transform spot = null;
            foreach (var s in room.standSpots)
                if (s != null && !used.Contains(s)) { spot = s; break; }
            if (spot == null)
            {
                Leave(a, 3.2f);
                return;
            }
            standing.Add(a);
            spots[a] = spot;
            a.View.Play(AvatarGesture.Celebrate);
            var path = new List<Vector3> { room.Approach(0), spot.position };
            a.WalkPath(path, 2.6f, spot.rotation, () => a.View.Play(AvatarGesture.Idle));
        }

        private readonly Dictionary<AvatarController, Transform> spots = new Dictionary<AvatarController, Transform>();

        private Transform SpotOf(AvatarController a) => spots.TryGetValue(a, out var s) ? s : null;

        private void Leave(AvatarController a, float seconds)
        {
            if (a == null || a.Leaving) return;
            spots.Remove(a);
            standing.Remove(a);
            UseDoor(seconds + 0.3f);
            a.Leave(room.ExitPath(a.transform.position), seconds);
        }

        private void UseDoor(float seconds)
        {
            room.SetDoor(true);
            doorCloseAt = Mathf.Max(doorCloseAt, Time.time + seconds);
        }

        private void Update()
        {
            if (room != null && room.DoorOpen && Time.time > doorCloseAt) room.SetDoor(false);
            if (lookFollow != null) coach.LookAt(lookFollow.position + Vector3.up * 1.2f);
        }

        private string TierOf(int slot)
        {
            if (revealed != null)
                foreach (var c in revealed.Cards)
                    if (c.Slot == slot) return c.Tier;
            return null;
        }

        private string Header(TurnResultData r)
        {
            var p = turn?.Players.Find(x => x.Slot == r.Slot);
            return p != null ? p.Name : null;
        }

        private static TurnResultData Other(TurnResultMsg msg, TurnResultData best)
        {
            foreach (var r in msg.Results) if (r != best) return r;
            return null;
        }

        private static CoachGesture PreviewGesture(string tier)
        {
            switch (tier)
            {
                case "legend":
                case "mpl": return CoachGesture.Surprised;
                case "darksystem": return CoachGesture.Facepalm;
                case "rookie": return CoachGesture.ShakeHead;
                default: return CoachGesture.Talk;
            }
        }

        /// <summary>Gestur hasil per tier; sumbernya tabel <see cref="CoachReactions"/>.</summary>
        public static CoachGesture ResultGesture(string tier) => CoachReactions.ForTier(tier).Gesture;

        private IEnumerator After(float seconds, Action action)
        {
            yield return Tween.Wait(seconds);
            action();
        }

        private void StopRoutines()
        {
            foreach (var r in routines) if (r != null) StopCoroutine(r);
            routines.Clear();
        }
    }
}
