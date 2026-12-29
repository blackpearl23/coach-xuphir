using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    // ---------------------------------------------------------------------------------------------
    // Kontrak tampilan. Logika giliran (TurnPresenter) hanya bicara dengan kelas-kelas dasar ini,
    // jadi kapsul placeholder bisa diganti model 3D asli tanpa mengubah kode giliran:
    //   1. Buat prefab model (rig Humanoid + Animator Controller).
    //   2. Tambahkan AnimatorCoachView / AnimatorAvatarView (atau turunan sendiri dari kelas dasar ini).
    //   3. Isi anchor (kepala, bubble, nametag) di Inspector.
    //   4. Masukkan prefab ke PrefabCatalog (Resources/CoachXuphir/PrefabCatalog).
    // ---------------------------------------------------------------------------------------------

    // CoachGesture dan CoachExpression ada di Core/CoachReactions.cs (dipakai juga oleh tabel reaksi tier).

    /// <summary>Animasi minimal avatar pemain dari PRD (jalan masuk/keluar = Walk).</summary>
    public enum AvatarGesture
    {
        Idle,
        Walk,
        Sit,
        Nervous,
        Celebrate,
        Sad,
        /// <summary>Kaget: lengan naik setengah, badan mundur (Legend, sebelum selebrasi).</summary>
        Surprised,
    }

    /// <summary>Tampilan Coach Xuphir. Posisi diatur oleh scene (RoomView.coachSpot), bukan oleh view.</summary>
    public abstract class CoachViewBase : MonoBehaviour
    {
        [Tooltip("Titik kepala: target kamera close-up dan sumber suara.")]
        [SerializeField] protected Transform headAnchor;

        public Transform Head => headAnchor != null ? headAnchor : transform;

        public void SetHeadAnchor(Transform anchor) => headAnchor = anchor;

        public CoachGesture Current { get; protected set; }

        public abstract void Play(CoachGesture gesture);

        /// <summary>0..1 dari amplitudo audio, untuk lip flap.</summary>
        public abstract void SetTalkLevel(float level);

        // --- Opsional: model dengan wajah/tulang (BlockyCoachView). Default tidak melakukan apa-apa. ---

        /// <summary>Punya wajah yang bisa berganti ekspresi (kalau tidak, ekspresi diwakili gestur).</summary>
        public virtual bool HasFace => false;

        /// <summary>Reaksi hasil kartu (gestur + ekspresi). Default: hanya gestur.</summary>
        public virtual void React(CoachReaction reaction) => Play(reaction.Gesture);

        /// <summary>Ekspresi sementara; <paramref name="seconds"/> ≤ 0 = sampai diganti.</summary>
        public virtual void SetExpression(CoachExpression expression, float seconds = 0) { }

        /// <summary>Hapus ekspresi sementara, kembali ke ekspresi dasar.</summary>
        public virtual void ResetExpression() { }

        /// <summary>Ekspresi dasar saat tidak ada ekspresi sementara (Coach Ngamuk → Marah).</summary>
        public virtual void SetBaseExpression(CoachExpression expression) { }

        /// <summary>Menoleh ke titik dunia (pintu, kartu); null = kembali menghadap kamera.</summary>
        public virtual void LookAt(Vector3? worldTarget) { }

        /// <summary>Condong ke depan 0..1 (menatap kartu saat reveal).</summary>
        public virtual void Lean(float amount) { }

        /// <summary>Anggukan kecil sekali.</summary>
        public virtual void Nod() { }

        /// <summary>AudioSource suara Coach, untuk lip flap dari amplitudo.</summary>
        public virtual void SetVoiceSource(AudioSource source) { }

        /// <summary>Tinggi dudukan kursi Coach di ruangan (m); ≤ 0 = bawaan model.</summary>
        public virtual void SetSeatHeight(float seatTop) { }
    }

    /// <summary>
    /// Tampilan avatar penonton. Perpindahan posisi (jalan, duduk di kursi) diatur AvatarController;
    /// view cukup memutar animasi yang sesuai dan mewarnai jersey.
    /// </summary>
    public abstract class PlayerAvatarViewBase : MonoBehaviour
    {
        [Tooltip("Titik di atas kepala untuk nametag.")]
        [SerializeField] protected Transform nametagAnchor;

        public Transform NametagAnchor => nametagAnchor != null ? nametagAnchor : transform;

        public void SetNametagAnchor(Transform anchor) => nametagAnchor = anchor;

        public AvatarGesture Current { get; protected set; }

        public abstract void SetJersey(Color color);

        public abstract void Play(AvatarGesture gesture);

        /// <summary>Kecepatan jalan (m/s) untuk blend animasi jalan.</summary>
        public virtual void SetMoveSpeed(float metersPerSecond) { }

        // --- Opsional: model dengan wajah/tulang (BlockyPlayerView). Default tidak melakukan apa-apa. ---

        /// <summary>Id avatar di AvatarCatalog (misal "jungle_a"); placeholder memakai nama objek.</summary>
        public virtual string AvatarId => name;

        public virtual bool HasFace => false;

        /// <summary>Ekspresi; <paramref name="seconds"/> ≤ 0 = tetap sampai diganti.</summary>
        public virtual void SetExpression(PlayerExpression expression, float seconds = 0) { }

        /// <summary>Reaksi hasil kartu. Default: gestur saja (selebrasi / lesu / diam).</summary>
        public virtual void React(PlayerReaction reaction)
        {
            Play(reaction.Exit == PlayerExit.Selebrasi ? AvatarGesture.Celebrate
                : reaction.Exit == PlayerExit.Lesu ? AvatarGesture.Sad
                : AvatarGesture.Sit);
        }

        /// <summary>Tinggi dudukan kursi ruangan (m); ≤ 0 = bawaan model.</summary>
        public virtual void SetSeatHeight(float seatTop) { }

        /// <summary>Slot tanpa kursi: duduk/gugup dimainkan sambil berdiri.</summary>
        public virtual void SetStanding(bool standing) { }

        /// <summary>Dipanggil saat kembali ke pool: pose, ekspresi, dan kecepatan dikembalikan ke awal.</summary>
        public virtual void ResetForPool()
        {
            SetMoveSpeed(0);
            Play(AvatarGesture.Idle);
        }
    }
}
