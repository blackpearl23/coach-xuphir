using System.Collections;
using UnityEngine;

namespace CoachXuphir.Promo
{
    public enum HandProp
    {
        None,
        Ijazah,
        Amplop,
    }

    /// <summary>
    /// Prop VT 5 di tulang avatar blocky: topi toga di "head", map ijazah / amplop di "arm_lower_R"
    /// (offset dari Assets/Props/BACA-DULU.txt, bisa diatur di Inspector). Rumbai toga berayun mengikuti
    /// gerak kepala; map bisa dibuka/ditutup/dijatuhkan; prop di tangan bisa ditukar (tangan masuk saku dulu).
    /// Berjalan setelah animator (LateUpdate urutan 600) supaya pose tangan saat tukar prop tidak tertimpa.
    /// </summary>
    [DefaultExecutionOrder(600)]
    public sealed class PropAttach : MonoBehaviour
    {
        [Header("Tulang (kosong = cari dari nama)")]
        public Transform head;
        public Transform handR;
        public Transform armUpperR;

        [Header("Prefab prop (.glb)")]
        public GameObject togaPrefab;
        public GameObject ijazahPrefab;
        public GameObject amplopPrefab;

        [Header("Topi toga")]
        public bool hat;
        public Vector3 togaPosition = new Vector3(0, 0.50f, 0);
        public Vector3 togaEuler = Vector3.zero;
        [Range(0, 30)] public float tasselSwing = 12f;

        [Header("Prop di tangan kanan")]
        public HandProp hand = HandProp.None;
        public Vector3 handPosition = new Vector3(0, -0.25f, 0.09f);
        public Vector3 handEuler = Vector3.zero;
        public Vector3 amplopEuler = new Vector3(0, 0, 0);

        [Header("Map ijazah")]
        [Tooltip("Rotasi Y CoverHinge saat terbuka (BACA-DULU: -150; tanda bisa terbalik setelah import glTFast).")]
        public float openAngle = -150f;
        public float openSeconds = 0.4f;

        public Transform Toga { get; private set; }
        public Transform Ijazah { get; private set; }
        public Transform Amplop { get; private set; }
        public Transform Tassel { get; private set; }
        public Transform Hinge { get; private set; }
        public bool DiplomaOpen => hingeTarget > 0.5f;
        public bool Dropped { get; private set; }
        /// <summary>0..1: tangan kanan sedang masuk saku (dipakai saat tukar prop).</summary>
        public float PocketWeight { get; private set; }

        private float hinge;       // 0 tertutup, 1 terbuka
        private float hingeTarget;
        private float tasselAngle, tasselVel;
        private Vector3 lastHeadPos;
        private Quaternion lastHeadRot;
        private bool headInit;
        private Coroutine swap;
        private Rigidbody dropBody;
        private GameObject dropFloor;

        private void Awake() => FindBones();

        public void FindBones()
        {
            if (head == null) head = FindDeep(transform, "head");
            if (handR == null) handR = FindDeep(transform, "arm_lower_R");
            if (armUpperR == null) armUpperR = FindDeep(transform, "arm_upper_R");
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                var r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        private void Start()
        {
            SetHat(hat);
            SetHandProp(hand);
        }

        // ---- Pasang / lepas ------------------------------------------------------------------

        public void SetHat(bool on)
        {
            hat = on;
            if (on && Toga == null && togaPrefab != null && head != null)
            {
                Toga = Spawn(togaPrefab, head, togaPosition, Quaternion.Euler(togaEuler), "Prop_TopiToga");
                Tassel = FindDeep(Toga, "Tassel");
            }
            if (Toga != null) Toga.gameObject.SetActive(on);
        }

        public void SetHandProp(HandProp kind)
        {
            hand = kind;
            if (kind == HandProp.Ijazah) EnsureIjazah();
            if (kind == HandProp.Amplop) EnsureAmplop();
            if (Ijazah != null && !Dropped)
            {
                var mine = Ijazah.parent == handR || Ijazah.parent == null;
                if (kind == HandProp.Ijazah) Hold(Ijazah, handR, handPosition, Quaternion.Euler(handEuler));
                else if (mine && Ijazah.parent == handR) Ijazah.gameObject.SetActive(false);
            }
            if (Amplop != null)
            {
                if (kind == HandProp.Amplop) Hold(Amplop, handR, handPosition, Quaternion.Euler(amplopEuler));
                else if (Amplop.parent == handR) Amplop.gameObject.SetActive(false);
            }
        }

        private void EnsureIjazah()
        {
            if (Ijazah != null || ijazahPrefab == null) return;
            Ijazah = Spawn(ijazahPrefab, handR, handPosition, Quaternion.Euler(handEuler), "Prop_MapIjazah");
            Hinge = FindDeep(Ijazah, "CoverHinge");
        }

        private void EnsureAmplop()
        {
            if (Amplop != null || amplopPrefab == null) return;
            Amplop = Spawn(amplopPrefab, handR, handPosition, Quaternion.Euler(amplopEuler), "Prop_Amplop");
        }

        public Transform Prop(HandProp kind)
        {
            if (kind == HandProp.Ijazah) EnsureIjazah();
            if (kind == HandProp.Amplop) EnsureAmplop();
            return kind == HandProp.Ijazah ? Ijazah : kind == HandProp.Amplop ? Amplop : null;
        }

        /// <summary>Taruh prop di transform lain (tangan orang lain, meja) dengan pose lokal.</summary>
        public static void Hold(Transform prop, Transform parent, Vector3 localPos, Quaternion localRot)
        {
            if (prop == null) return;
            prop.SetParent(parent, false);
            prop.localPosition = localPos;
            prop.localRotation = localRot;
            prop.gameObject.SetActive(true);
        }

        /// <summary>Serahkan prop ke PropAttach lain (misal Sarjana → Coach); prop pindah ke tangan kanan penerima.</summary>
        public void GiveTo(PropAttach other, HandProp kind)
        {
            var p = Prop(kind);
            if (p == null || other == null) return;
            if (kind == HandProp.Ijazah)
            {
                other.Ijazah = p;
                other.Hinge = Hinge;
                other.hinge = hinge;
                other.hingeTarget = hingeTarget;
                Ijazah = null;
                Hinge = null;
            }
            else
            {
                other.Amplop = p;
                Amplop = null;
            }
            if (hand == kind) hand = HandProp.None;
            other.hand = kind;
            Hold(p, other.handR, other.handPosition, Quaternion.Euler(kind == HandProp.Amplop ? other.amplopEuler : other.handEuler));
        }

        private static Transform Spawn(GameObject prefab, Transform parent, Vector3 pos, Quaternion rot, string name)
        {
            var go = Instantiate(prefab, parent, false);
            go.name = name;
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    foreach (var id in m.GetTexturePropertyNameIDs())
                    {
                        var tex = m.GetTexture(id);
                        if (tex != null) tex.filterMode = FilterMode.Point;
                    }
                }
            }
            return go.transform;
        }

        // ---- Map ijazah ----------------------------------------------------------------------

        public void OpenDiploma() => hingeTarget = 1;

        public void CloseDiploma() => hingeTarget = 0;

        /// <summary>Map lepas dari tangan dan jatuh ke lantai (Rigidbody sementara 1 detik, lalu diam).</summary>
        public void DropDiploma()
        {
            if (Ijazah == null || Dropped) return;
            Dropped = true;
            if (hand == HandProp.Ijazah) hand = HandProp.None;
            var world = Ijazah.position;
            var rot = Ijazah.rotation;
            Ijazah.SetParent(transform.parent, true);
            Ijazah.SetPositionAndRotation(world, rot);
            var col = Ijazah.gameObject.GetComponent<BoxCollider>();
            if (col == null)
            {
                col = Ijazah.gameObject.AddComponent<BoxCollider>();
                col.size = new Vector3(0.30f, 0.40f, 0.05f);
            }
            // Lantai: collider ruangan kalau ada di bawah map, kalau tidak bidang sementara di kaki avatar.
            if (!Physics.Raycast(world + Vector3.up * 0.1f, Vector3.down, 3f))
            {
                dropFloor = new GameObject("PromoDropFloor");
                dropFloor.transform.position = new Vector3(world.x, transform.position.y - 0.05f, world.z);
                var bc = dropFloor.AddComponent<BoxCollider>();
                bc.size = new Vector3(4, 0.1f, 4);
            }
            dropBody = Ijazah.gameObject.AddComponent<Rigidbody>();
            dropBody.mass = 0.3f;
            dropBody.interpolation = RigidbodyInterpolation.None;
            dropBody.linearVelocity = transform.forward * 0.35f + Vector3.up * 0.25f;
            dropBody.angularVelocity = new Vector3(2.2f, 0.4f, 1.1f);
            StartCoroutine(SettleDrop(1.0f));
        }

        private IEnumerator SettleDrop(float seconds)
        {
            var t0 = Time.time;
            while (Time.time - t0 < seconds) yield return null;
            if (dropBody != null)
            {
                dropBody.isKinematic = true;
                Destroy(dropBody);
            }
            if (dropFloor != null) Destroy(dropFloor);
        }

        /// <summary>Kembalikan map yang jatuh ke tangan (dipakai saat timeline mundur ke "30 detik sebelumnya").</summary>
        public void ResetDrop()
        {
            StopAllCoroutines();
            swap = null;
            PocketWeight = 0;
            if (dropBody != null) Destroy(dropBody);
            if (dropFloor != null) Destroy(dropFloor);
            if (Ijazah != null)
            {
                var c = Ijazah.GetComponent<BoxCollider>();
                if (c != null) Destroy(c);
            }
            Dropped = false;
            hinge = hingeTarget = 0;
        }

        // ---- Tukar prop ----------------------------------------------------------------------

        /// <summary>Tangan masuk saku (prop lama hilang), keluar membawa prop baru.</summary>
        public void SwapHandProp(HandProp to, float seconds = 1.0f)
        {
            if (swap != null) StopCoroutine(swap);
            swap = StartCoroutine(SwapRoutine(to, seconds));
        }

        private IEnumerator SwapRoutine(HandProp to, float seconds)
        {
            var t0 = Time.time;
            var swapped = false;
            while (true)
            {
                var k = (Time.time - t0) / Mathf.Max(0.05f, seconds);
                if (k >= 1) break;
                PocketWeight = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI);
                if (!swapped && k >= 0.5f)
                {
                    swapped = true;
                    SetHandProp(to);
                }
                yield return null;
            }
            if (!swapped) SetHandProp(to);
            PocketWeight = 0;
            swap = null;
        }

        // ---- Loop ----------------------------------------------------------------------------

        private void LateUpdate()
        {
            var dt = Mathf.Max(1e-4f, Time.deltaTime);

            if (Hinge != null)
            {
                hinge = Mathf.MoveTowards(hinge, hingeTarget, dt / Mathf.Max(0.05f, openSeconds));
                Hinge.localRotation = Quaternion.Euler(0, openAngle * Ease.InOutCubic(hinge), 0);
            }

            // Tangan ke saku: lengan atas turun ke samping pinggul, lengan bawah menekuk ke belakang.
            if (PocketWeight > 0.001f && armUpperR != null && handR != null)
            {
                armUpperR.localRotation = Quaternion.Slerp(armUpperR.localRotation, armUpperR.localRotation * Quaternion.Euler(18, 0, -14), PocketWeight);
                handR.localRotation = Quaternion.Slerp(handR.localRotation, handR.localRotation * Quaternion.Euler(-28, 0, 0), PocketWeight);
            }

            // Rumbai: pegas yang didorong percepatan dan putaran kepala, ±tasselSwing derajat.
            if (Tassel != null && head != null && Toga != null && Toga.gameObject.activeInHierarchy)
            {
                if (!headInit)
                {
                    lastHeadPos = head.position;
                    lastHeadRot = head.rotation;
                    headInit = true;
                }
                var vel = (head.position - lastHeadPos) / dt;
                var local = head.InverseTransformDirection(vel);
                var turn = Quaternion.Inverse(lastHeadRot) * head.rotation;
                turn.ToAngleAxis(out var ang, out var axis);
                if (ang > 180) ang -= 360;
                var push = -local.x * 40f - axis.z * ang / dt * 0.08f;
                lastHeadPos = head.position;
                lastHeadRot = head.rotation;
                var idle = Mathf.Sin(Time.time * 2.1f) * 2.5f;
                tasselVel += (push - (tasselAngle - idle) * 60f - tasselVel * 7f) * dt;
                tasselAngle = Mathf.Clamp(tasselAngle + tasselVel * dt, -tasselSwing, tasselSwing);
                Tassel.localRotation = Quaternion.Euler(0, 0, tasselAngle);
            }
        }
    }
}
