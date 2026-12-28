using System;
using System.Collections.Generic;

namespace CoachXuphir.Core
{
    public enum VoicePriority
    {
        /// <summary>Idle filler: hanya bila tidak ada giliran dan suara sedang kosong.</summary>
        Idle = 0,
        /// <summary>Terima kasih gift, sindiran limit, event: menunggu sebentar bila suara sibuk.</summary>
        Ambient = 1,
        /// <summary>Kalimat giliran: memotong Idle/Ambient, antre di belakang kalimat giliran lain.</summary>
        Turn = 2,
    }

    public sealed class VoiceRequest
    {
        public string LineId;
        public VoicePriority Priority;
        /// <summary>Kalimat hanya dimulai bila selesai sebelum waktu ini (absolut, detik). NaN = bebas.</summary>
        public double FinishBy = double.NaN;
        /// <summary>Kalimat di antrean dibuang bila menunggu lebih lama dari ini (detik).</summary>
        public double MaxWait = 6;
        /// <summary>Id giliran, untuk membuang kalimat giliran yang sudah lewat.</summary>
        public int TurnId;
        /// <summary>Teks tambahan untuk bubble (misal nama penonton).</summary>
        public string Header;
        internal double QueuedAt;
    }

    /// <summary>
    /// Mengatur satu suara Coach: siapa yang bicara, siapa yang antre, dan apakah kalimat
    /// masih muat di jendela timeline. Panjang klip diambil dari <see cref="ClipLength"/>
    /// (null = belum termuat, dipakai perkiraan <see cref="DefaultLength"/>).
    /// </summary>
    public sealed class VoiceScheduler
    {
        private readonly List<VoiceRequest> queue = new List<VoiceRequest>();

        public Func<string, double?> ClipLength = _ => null;
        public double DefaultLength = 4.0;

        public VoiceRequest Current { get; private set; }
        public double CurrentEndsAt { get; private set; } = double.NegativeInfinity;
        public int QueueCount => queue.Count;
        public int Dropped { get; private set; }

        public double LengthOf(string lineId) => (lineId != null ? ClipLength(lineId) : null) ?? DefaultLength;

        public bool IsSpeaking(double now) => Current != null && now < CurrentEndsAt;

        public bool IsSpeakingTurn(double now) => IsSpeaking(now) && Current.Priority == VoicePriority.Turn;

        /// <summary>
        /// Coach masih membicarakan giliran ini: kalimatnya sedang diputar, atau masih antre dan masih bisa
        /// diputar (belum lewat MaxWait, masih muat sebelum FinishBy). Dipakai supaya turn.done (dan avatar
        /// berikutnya masuk) menunggu Coach selesai bicara.
        /// </summary>
        public bool HoldsTurn(int turnId, double now)
        {
            if (IsSpeaking(now) && Current.Priority == VoicePriority.Turn && Current.TurnId == turnId) return true;
            foreach (var q in queue)
            {
                if (q.Priority != VoicePriority.Turn || q.TurnId != turnId) continue;
                if (now - q.QueuedAt > q.MaxWait) continue;
                if (!double.IsNaN(q.FinishBy) && now + LengthOf(q.LineId) > q.FinishBy) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Ajukan kalimat. Mengembalikan kalimat yang harus mulai diputar sekarang
        /// (bisa kalimat ini), atau null bila diantrekan/dibuang.
        /// </summary>
        public VoiceRequest Request(VoiceRequest req, double now)
        {
            if (req == null || string.IsNullOrEmpty(req.LineId)) return null;
            req.QueuedAt = now;
            var speaking = IsSpeaking(now);
            if (!speaking && queue.Count == 0) return TryStart(req, now) ? req : null;

            switch (req.Priority)
            {
                case VoicePriority.Idle:
                    Dropped++;
                    return null;
                case VoicePriority.Ambient:
                    if (speaking && Current.Priority == VoicePriority.Idle) return TryStart(req, now) ? req : null;
                    queue.Add(req);
                    return null;
                default:
                    if (speaking && Current.Priority != VoicePriority.Turn)
                    {
                        // Kalimat giliran memotong kalimat lain dan didahulukan dari antrean ambient.
                        return TryStart(req, now) ? req : null;
                    }
                    var at = queue.FindIndex(q => q.Priority != VoicePriority.Turn);
                    if (at < 0) queue.Add(req);
                    else queue.Insert(at, req);
                    return null;
            }
        }

        /// <summary>Panggil tiap frame. Mengembalikan kalimat berikutnya yang harus diputar, atau null.</summary>
        public VoiceRequest Tick(double now)
        {
            if (IsSpeaking(now)) return null;
            if (Current != null) Current = null;
            while (queue.Count > 0)
            {
                var next = queue[0];
                queue.RemoveAt(0);
                if (now - next.QueuedAt > next.MaxWait) { Dropped++; continue; }
                if (TryStart(next, now)) return next;
            }
            return null;
        }

        /// <summary>Panjang klip baru diketahui setelah dimuat: koreksi waktu selesai.</summary>
        public void UpdateCurrentLength(string lineId, double startedAt, double length)
        {
            if (Current != null && Current.LineId == lineId) CurrentEndsAt = startedAt + length;
        }

        /// <summary>Hentikan kalimat sekarang (operator skip, koneksi putus).</summary>
        public void Stop(bool clearQueue)
        {
            Current = null;
            CurrentEndsAt = double.NegativeInfinity;
            if (clearQueue) queue.Clear();
        }

        /// <summary>Buang kalimat giliran tertentu dari antrean (dan hentikan bila sedang diputar).</summary>
        public bool CancelTurn(int turnId)
        {
            queue.RemoveAll(q => q.Priority == VoicePriority.Turn && q.TurnId == turnId);
            if (Current != null && Current.Priority == VoicePriority.Turn && Current.TurnId == turnId)
            {
                Stop(false);
                return true;
            }
            return false;
        }

        private bool TryStart(VoiceRequest req, double now)
        {
            var len = LengthOf(req.LineId);
            if (!double.IsNaN(req.FinishBy) && now + len > req.FinishBy)
            {
                Dropped++;
                return false;
            }
            Current = req;
            CurrentEndsAt = now + len;
            return true;
        }
    }
}
