using System;

namespace CoachXuphir.Core
{
    /// <summary>
    /// Titik waktu satu giliran (detik, jam lokal Unity). Patokan 20 detik dari PRD:
    /// masuk 0–5, komentar 5–9, reveal 9–15, reaksi + draft 15–20. Semua titik ikut
    /// diskalakan bila operator mengubah durasi giliran, sama seperti di server.
    /// </summary>
    public readonly struct TurnTimeline
    {
        /// <summary>Bila server lama tidak mengirim introAtMs: komentar coach di 1/4 durasi giliran.</summary>
        public const double IntroFraction = 5.0 / 20.0;
        /// <summary>Kirim turn.done paling lambat sekian detik sebelum timeout server.</summary>
        public const double DeadlineMargin = 1.5;

        public readonly double Start;
        public readonly double Scale;
        public readonly double Duration;
        public readonly double IntroAt;
        public readonly double RevealAt;
        public readonly double ResultAt;
        public readonly double End;
        public readonly double Deadline;

        public TurnTimeline(double start, double durationMs, TurnTiming timing)
        {
            timing ??= new TurnTiming();
            Start = start;
            Duration = Math.Max(1, durationMs) / 1000.0;
            Scale = durationMs / Math.Max(1, timing.DurationMs);
            IntroAt = timing.IntroAtMs > 0
                ? start + timing.IntroAtMs * Scale / 1000.0
                : start + Duration * IntroFraction;
            RevealAt = start + timing.RevealAtMs * Scale / 1000.0;
            ResultAt = start + timing.ResultAtMs * Scale / 1000.0;
            End = start + Duration;
            // Timeout server dihitung dari turn.start dan ikut diskalakan dengan durasi giliran.
            Deadline = Math.Max(End, start + timing.DoneTimeoutMs * Scale / 1000.0 - DeadlineMargin);
        }

        /// <summary>Panjang segmen reaksi + draft (config: 9 detik).</summary>
        public double OutroLength => End - ResultAt;
        /// <summary>Panjang segmen reveal (config: 7,5 detik).</summary>
        public double RevealLength => ResultAt - RevealAt;
        /// <summary>Panjang segmen masuk ruangan (config: 5,5 detik).</summary>
        public double EnterLength => IntroAt - Start;
    }

    public enum TurnPhase
    {
        None,
        Entering,
        Intro,
        Revealing,
        Result,
    }

    /// <summary>Lapisan tampilan yang menjalankan animasi. Diimplementasikan di Unity (TurnPresenter).</summary>
    public interface ITurnPresenter
    {
        /// <summary>Detik 0: pintu terbuka, avatar masuk.</summary>
        void BeginTurn(TurnStartMsg msg, TurnTimeline timeline);
        /// <summary>Detik 5: komentar coach.</summary>
        void Intro(TurnStartMsg msg, TurnTimeline timeline);
        /// <summary>card.reveal: kartu berputar, stat terisi, OVR terakhir.</summary>
        void Reveal(CardRevealMsg msg, TurnTimeline timeline);
        /// <summary>turn.result: reaksi coach, hasil draft, reaksi avatar.</summary>
        void Result(TurnResultMsg msg, TurnTimeline timeline);
        /// <summary>turn.done terkirim. Avatar keluar / berdiri di Draft Board sambil giliran berikutnya masuk.</summary>
        void Finish(int turnId);
        /// <summary>Giliran dibatalkan (turn.skip atau koneksi putus).</summary>
        void Abort(int turnId);
        /// <summary>Masih ada animasi atau suara giliran yang tidak boleh terpotong.</summary>
        bool IsBusy { get; }
    }

    /// <summary>
    /// Mesin status giliran di sisi Unity, tanpa dependensi Unity sehingga bisa dites.
    /// Pesan server menggerakkan reveal dan hasil; jam lokal menggerakkan komentar coach
    /// dan kapan <c>turn.done</c> dibalas: setelah durasi giliran lewat dan animasi selesai,
    /// paling lambat <see cref="TurnTimeline.Deadline"/> supaya server tidak sampai timeout.
    /// </summary>
    public sealed class TurnSequencer
    {
        private readonly ITurnPresenter presenter;
        private readonly Action<int> sendDone;
        private TurnStartMsg turn;
        private TurnTimeline timeline;
        private bool introPlayed;
        private bool revealed;
        private double resultAt = double.NaN;

        public TurnTiming Timing = new TurnTiming();
        /// <summary>Jeda minimum antara turn.result tiba dan turn.done (detik).</summary>
        public double MinOutro = 1.0;

        public TurnSequencer(ITurnPresenter presenter, Action<int> sendDone)
        {
            this.presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
            this.sendDone = sendDone ?? throw new ArgumentNullException(nameof(sendDone));
        }

        public TurnPhase Phase { get; private set; } = TurnPhase.None;
        public int? ActiveTurnId => turn?.TurnId;
        public TurnTimeline Timeline => timeline;
        public int DoneSent { get; private set; }
        public int ForcedDone { get; private set; }

        public void OnTurnStart(TurnStartMsg msg, double now)
        {
            if (msg == null) return;
            if (turn != null)
            {
                // Server sudah lanjut (timeout atau skip yang tidak sampai): tutup giliran lama dengan rapi.
                presenter.Finish(turn.TurnId);
                Clear();
            }
            turn = msg;
            timeline = new TurnTimeline(now, msg.DurationMs, Timing);
            Phase = TurnPhase.Entering;
            presenter.BeginTurn(msg, timeline);
        }

        public void OnCardReveal(CardRevealMsg msg, double now)
        {
            if (turn == null || msg == null || msg.TurnId != turn.TurnId || revealed) return;
            EnsureIntro();
            revealed = true;
            Phase = TurnPhase.Revealing;
            presenter.Reveal(msg, timeline);
        }

        public void OnTurnResult(TurnResultMsg msg, double now)
        {
            if (turn == null || msg == null || msg.TurnId != turn.TurnId || !double.IsNaN(resultAt)) return;
            EnsureIntro();
            resultAt = now;
            Phase = TurnPhase.Result;
            presenter.Result(msg, timeline);
        }

        public void OnTurnSkip(int turnId)
        {
            if (turn == null || turn.TurnId != turnId) return;
            presenter.Abort(turnId);
            Clear();
        }

        /// <summary>Koneksi putus: giliran lokal dihentikan tanpa turn.done.</summary>
        public void OnDisconnected()
        {
            if (turn == null) return;
            presenter.Abort(turn.TurnId);
            Clear();
        }

        public void Tick(double now)
        {
            if (turn == null) return;
            if (!introPlayed && now >= timeline.IntroAt) EnsureIntro();
            if (double.IsNaN(resultAt)) return;

            var earliest = Math.Max(timeline.End, resultAt + MinOutro);
            var ready = now >= earliest && !presenter.IsBusy;
            var forced = now >= Math.Max(timeline.Deadline, resultAt + MinOutro);
            if (!ready && !forced) return;

            var id = turn.TurnId;
            if (!ready) ForcedDone++;
            DoneSent++;
            sendDone(id);
            presenter.Finish(id);
            Clear();
        }

        private void EnsureIntro()
        {
            if (introPlayed || turn == null) return;
            introPlayed = true;
            if (Phase == TurnPhase.Entering) Phase = TurnPhase.Intro;
            presenter.Intro(turn, timeline);
        }

        private void Clear()
        {
            turn = null;
            introPlayed = false;
            revealed = false;
            resultAt = double.NaN;
            Phase = TurnPhase.None;
        }
    }
}
