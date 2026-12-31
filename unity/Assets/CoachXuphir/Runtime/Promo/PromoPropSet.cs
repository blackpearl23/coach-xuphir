using UnityEngine;

namespace CoachXuphir.Promo
{
    /// <summary>Referensi prop glb (topi toga, map ijazah, amplop) untuk panel uji; dibuat menu Promo VT5.</summary>
    [CreateAssetMenu(menuName = "Coach Xuphir/Promo Prop Set")]
    public sealed class PromoPropSet : ScriptableObject
    {
        public const string ResourcePath = "CoachXuphir/PromoProps";
        public GameObject toga;
        public GameObject ijazah;
        public GameObject amplop;

        public static PromoPropSet Load() => Resources.Load<PromoPropSet>(ResourcePath);
    }
}
