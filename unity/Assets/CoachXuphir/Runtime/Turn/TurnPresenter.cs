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
    /// <item>0–5,5 dtk: pintu terbuka, avatar dari pool jalan masuk dan duduk; kamera dari arah pintu lalu wide.</item>
    /// <item>5,5–13,5 dtk: komentar Coach (bubble + suara intro), close-up Coach; avatar gugup.</item>
    /// <item>13,5–21 dtk: kartu berputar, frame tier menyala, stat terisi, OVR terakhir; shot kartu.</item>
    /// <item>21–30 dtk: reaksi Coach + hasil draft + logo tim, avatar bereaksi lalu keluar (Selebrasi singgah
    /// di samping Draft Board); avatar berikutnya boleh masuk saat ia keluar.</item>
    /// </list>
    /// Angka detik di atas dari timeline bootstrap (config server), diskalakan bila durasi giliran diubah.
    /// </summary>
    public sealed class TurnPresenter : MonoBehaviour, ITurnPresenter
    {
        public RoomView room;
        public CoachViewBase coach;
        public CameraDirector director;
        public HudView hud;
        public CoachVoice voice;
        public SfxPlayer sfx;
        public AvatarPortraitRenderer portraits;
        public CardViewBase[] cards = new CardViewBase[2];
        public PlayerStage stage;
        public Func<BootstrapData> data;

        private readonly List<Coroutine> routines = new List<Coroutine>();
        private TurnStartMsg turn;
        private CardRevealMsg revealed;
        private bool resultRunning;
        private bool followFirst;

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

        /// <summary>Jumlah reaksi hasil kartu yang dimainkan Coach (untuk test dan overlay debug).</summary>
        public int ReactionCount { get; private set; }
        public string LastReactionTier { get; private set; }
        public int Seated => stage != null ? stage.SeatedCount : 0;

        private BootstrapData Data => data?.Invoke() ?? BootstrapData.Defaults();

        // ------------------------------------------------------------------------------------------

        public void BeginTurn(TurnStartMsg msg, TurnTimeline tl)
        {
            StopRoutines();
            turn = msg;
            revealed = null;
            resultRunning = false;
            hud.HideBanner();
            coach.Play(CoachGesture.Idle);
            coach.Lean(0);
            coach.ResetExpression();

            if (portraits != null) portraits.BeginTurn();
            var enter = (float)tl.EnterLength;
            stage.BeginTurn(msg.Players, enter * 0.8f, $"giliran {msg.TurnId} ");

            var split = msg.Players.Count > 1;
            director.cardSpan = split ? 1.25f : 0.62f;
            foreach (var p in msg.Players)
            {
                var slot = Mathf.Clamp(p.Slot, 0, 1);
                var card = cards[slot];
                if (card == null) continue;
                var anchor = split ? room.cardSplitAnchors[slot] : room.cardAnchor;
                card.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
                card.transform.localScale = Vector3.one * (split ? 0.82f : 1f);
                card.Prepare(p, Data);
            }
            if (!split && cards[1] != null) cards[1].Hide(0);

            // Coach menoleh ke pintu lalu mengikuti avatar yang berjalan masuk (avatar keluar dari pool sesaat lagi).
            followFirst = true;
            if (room.insidePoint != null) coach.LookAt(room.insidePoint.position + Vector3.up * 1.2f);
            director.Cut(Shot.Door, 0.4f, stage.Follow(0));
            routines.Add(StartCoroutine(After(enter * 0.62f, () => director.Cut(Shot.Wide, 1.0f))));
        }

        public void Intro(TurnStartMsg msg, TurnTimeline tl)
        {
            director.Cut(Shot.Coach, 0.8f);
            followFirst = false;
            coach.LookAt(null);
            coach.Play(CoachGesture.Talk);
            coach.ResetExpression();
            stage.Nervous();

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
                if (card != null)
                {
                    AssignAvatar(card, Mathf.Clamp(c.Slot, 0, 1), c.UserId, c.Role);
                    // Kartu tunggal bergeser ke samping di 4,6 dtk timeline reveal (Double Scout tetap berdampingan).
                    card.sideTarget = split ? null : room.cardResultAnchor;
                    card.BeginReveal(c, d, length, sfx);
                }
                if (best == null || Palette.TierRank(c.Tier) > Palette.TierRank(best.Tier)) best = c;
                stage.SetTier(Mathf.Clamp(c.Slot, 0, 1), c.Tier);
            }
            if (best == null) return;

            // Kamera mundur ke wide saat kartu ke samping (waktu dari timeline kartu yang sama dengan animasi + SFX).
            var lead = cards[Mathf.Clamp(best.Slot, 0, 1)];
            var tl0 = lead != null ? lead.Timeline : null;
            if (!split && tl0 != null && !tl0.DarkSystem && lead.sideTarget != null)
                routines.Add(StartCoroutine(After(tl0.ToSide, () => director.Cut(Shot.Wide, 0.9f))));

            // Coach condong ke depan menatap kartu, lalu bereaksi sekilas saat OVR muncul.
            followFirst = false;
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
            // Yang belum keluar (hasil terpotong) keluar sesuai reaksinya.
            stage.ExitAll(null);
            turn = null;
            followFirst = false;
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
            stage.ExitAll(PlayerExit.Lesu);
            turn = null;
            hud.HideBubble();
            hud.ShowBanner("Giliran dilewati", "", Palette.TextDim, 2f);
            director.Cut(Shot.Wide, 0.8f);
            followFirst = false;
            coach.LookAt(null);
            coach.Lean(0);
            coach.Play(CoachGesture.ShakeHead);
        }

        /// <summary>Musim Baru / sesi berakhir: avatar yang masih di ruangan keluar.</summary>
        public void ClearStanding()
        {
            if (turn == null) stage.ExitAll(null);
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
                if (card != null)
                {
                    // Pool baru mendapat avatar setelah reveal (antrian penuh): potret ikut avatar yang benar-benar masuk.
                    AssignAvatar(card, slot, turn?.Players.Find(x => x.Slot == r.Slot)?.UserId, null);
                    card.ApplyResult(r, d, sfx);
                }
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
                // Reaksi avatar (PlayerReactions), lalu keluar di tengah fase hasil.
                stage.React(slot, TierOf(slot), outro);
            }

            // Kartu tunggal bergeser ke samping supaya Coach dan Draft Board terlihat (bila belum di timeline reveal).
            if (!split && cards[0] != null && room.cardResultAnchor != null && !cards[0].MovedToSide && !(cards[0] is PlayerCardView pc && pc.Shattered))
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

        private void Update()
        {
            if (!followFirst || stage == null) return;
            var first = stage.Follow(0);
            if (first == null) return;
            coach.LookAt(first.position + Vector3.up * 1.2f);
            director.FollowDoorTarget(first);
        }

        /// <summary>
        /// Potret kartu memakai avatar yang SAMA dengan yang dipakai pool di ruangan (id + ekspresi saat ini); bila
        /// avatar belum masuk, pilihan AvatarSelector untuk penonton ini.
        /// </summary>
        private void AssignAvatar(CardViewBase card, int slot, string userId, string role)
        {
            var a = stage != null ? stage.Avatar(slot) : null;
            if (a != null)
            {
                var expr = a.View is BlockyPlayerView b && b.face != null ? b.face.Shown : PlayerExpression.Normal;
                card.SetAvatar(a.View.AvatarId, expr);
                portraits?.Remember(userId, a.View.AvatarId);
                return;
            }
            if (card.AvatarId != null || portraits == null || role == null) return;
            card.SetAvatar(portraits.AvatarFor(userId, role));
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
