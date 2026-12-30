using CoachXuphir.Core;
using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Wajah avatar pemain: mengganti tekstur material PlayerFace (faces/face_*.png) sesuai ekspresi.
    /// Ditulis lewat MaterialPropertyBlock, jadi material tidak diduplikasi per avatar.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFace : MonoBehaviour
    {
        [Header("Tekstur (faces/face_*.png)")]
        public Texture2D normal;
        public Texture2D senang;
        public Texture2D kecewa;
        public Texture2D kaget;

        [Header("Renderer")]
        [Tooltip("Renderer yang memakai material PlayerFace. Kosong = dicari dari nama material.")]
        public Renderer faceRenderer;
        public int faceMaterialIndex = -1;

        /// <summary>Ekspresi tetap (sampai diganti).</summary>
        public PlayerExpression Base { get; private set; } = PlayerExpression.Normal;
        /// <summary>Ekspresi yang sedang tampil (sementara atau dasar).</summary>
        public PlayerExpression Shown { get; private set; } = PlayerExpression.Normal;

        private PlayerExpression? temp;
        private float tempUntil;
        private MaterialPropertyBlock block;
        private bool found;

        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTex = Shader.PropertyToID("_MainTex");

        public Texture2D Texture(PlayerExpression e)
        {
            switch (e)
            {
                case PlayerExpression.Senang: return senang != null ? senang : normal;
                case PlayerExpression.Kecewa: return kecewa != null ? kecewa : normal;
                case PlayerExpression.Kaget: return kaget != null ? kaget : normal;
                default: return normal;
            }
        }

        /// <summary>Tekstur yang sedang terpasang di renderer wajah (untuk test).</summary>
        public Texture CurrentTexture
        {
            get
            {
                if (!FindRenderer()) return null;
                block ??= new MaterialPropertyBlock();
                faceRenderer.GetPropertyBlock(block, faceMaterialIndex);
                var t = block.GetTexture(BaseMap);
                return t != null ? t : faceRenderer.sharedMaterials[faceMaterialIndex].GetTexture(BaseMap);
            }
        }

        /// <summary><paramref name="seconds"/> ≤ 0: ekspresi tetap; &gt; 0: sementara lalu kembali ke ekspresi tetap.</summary>
        public void SetExpression(PlayerExpression e, float seconds = 0)
        {
            if (seconds > 0)
            {
                temp = e;
                tempUntil = Time.time + seconds;
            }
            else
            {
                Base = e;
                temp = null;
            }
            Apply();
        }

        public void ResetExpression()
        {
            Base = PlayerExpression.Normal;
            temp = null;
            Apply();
        }

        private void OnEnable() => Apply();

        private void Update()
        {
            if (temp.HasValue && Time.time >= tempUntil)
            {
                temp = null;
                Apply();
            }
        }

        private void Apply()
        {
            Shown = temp ?? Base;
            if (!FindRenderer()) return;
            var tex = Texture(Shown);
            if (tex == null) return;
            block ??= new MaterialPropertyBlock();
            faceRenderer.GetPropertyBlock(block, faceMaterialIndex);
            block.SetTexture(BaseMap, tex);
            block.SetTexture(MainTex, tex);
            faceRenderer.SetPropertyBlock(block, faceMaterialIndex);
        }

        private bool FindRenderer()
        {
            if (found || (faceRenderer != null && faceMaterialIndex >= 0 && faceMaterialIndex < faceRenderer.sharedMaterials.Length))
                return found = true;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.IndexOf("Face", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        faceRenderer = r;
                        faceMaterialIndex = i;
                        return found = true;
                    }
            }
            return false;
        }
    }
}
