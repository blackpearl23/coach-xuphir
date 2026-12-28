using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Titik ganti aset. Simpan aset ini di <c>Assets/CoachXuphir/Resources/CoachXuphir/PrefabCatalog.asset</c>
    /// (menu: Coach Xuphir → Buat Prefab Placeholder membuatnya otomatis). Slot yang kosong memakai
    /// placeholder kode. Untuk memakai model 3D asli, isi slot dengan prefab yang punya komponen
    /// turunan kelas dasar di bawah.
    /// </summary>
    [CreateAssetMenu(menuName = "Coach Xuphir/Prefab Catalog", fileName = "PrefabCatalog")]
    public sealed class PrefabCatalog : ScriptableObject
    {
        public const string ResourcePath = "CoachXuphir/PrefabCatalog";

        [Tooltip("Ruang Scouting: prefab dengan RoomView (anchor pintu, kursi, kartu, Draft Board, Wall of Legend, shot kamera).")]
        public RoomView room;

        [Tooltip("Coach Xuphir: prefab dengan CoachViewBase (PlaceholderCoachView atau AnimatorCoachView).")]
        public CoachViewBase coach;

        [Tooltip("Avatar penonton: prefab dengan PlayerAvatarViewBase (PlaceholderAvatarView atau AnimatorAvatarView).")]
        public PlayerAvatarViewBase playerAvatar;

        [Tooltip("Kartu pemain (opsional): prefab dengan CardViewBase. Kosong = kartu bawaan.")]
        public CardViewBase card;

        [Tooltip("Musik latar (opsional, royalty-free). Di-duck -8 dB saat Coach bicara.")]
        public AudioClip music;

        public static PrefabCatalog Load() => Resources.Load<PrefabCatalog>(ResourcePath);
    }
}
