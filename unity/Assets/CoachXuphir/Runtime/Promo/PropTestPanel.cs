using System.Collections.Generic;
using UnityEngine;

namespace CoachXuphir.Promo
{
    /// <summary>
    /// Panel uji prop di scene CoachTest (IMGUI, pojok kanan atas): pasang/lepas topi toga, ijazah ke tangan,
    /// buka/tutup ijazah, jatuhkan, tukar ke amplop. Menempel otomatis bila scene punya CoachTestBench;
    /// sasaran = avatar pemain yang sedang tampil (atau Coach), bisa diganti dengan tombol "Sasaran".
    /// </summary>
    public sealed class PropTestPanel : MonoBehaviour
    {
        private PromoPropSet set;
        private readonly List<Transform> targets = new List<Transform>();
        private int index;
        private Rect window = new Rect(0, 0, 250, 0);
        private bool open = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoAttach()
        {
            if (FindAnyObjectByType<CoachTestBench>() == null || FindAnyObjectByType<PropTestPanel>() != null) return;
            if (PromoPropSet.Load() == null) return;
            new GameObject("PropTestPanel").AddComponent<PropTestPanel>();
        }

        private void Awake() => set = PromoPropSet.Load();

        private void Refresh()
        {
            targets.Clear();
            foreach (var v in FindObjectsByType<PlayerAvatarViewBase>())
                if (v.isActiveAndEnabled) targets.Add(v.transform);
            foreach (var c in FindObjectsByType<CoachViewBase>())
                if (c.isActiveAndEnabled) targets.Add(c.transform);
            if (index >= targets.Count) index = 0;
        }

        private PropAttach Target()
        {
            if (targets.Count == 0 || targets[index] == null) Refresh();
            if (targets.Count == 0) return null;
            var t = targets[index];
            var p = t.GetComponent<PropAttach>();
            if (p == null)
            {
                p = t.gameObject.AddComponent<PropAttach>();
                p.togaPrefab = set != null ? set.toga : null;
                p.ijazahPrefab = set != null ? set.ijazah : null;
                p.amplopPrefab = set != null ? set.amplop : null;
                p.FindBones();
            }
            return p;
        }

        private void OnGUI()
        {
            window.x = Screen.width - window.width - 12;
            window.y = 12;
            window = GUILayout.Window(91305, window, Draw, "Uji prop VT5");
        }

        private void Draw(int id)
        {
            if (GUILayout.Button(open ? "Sembunyikan" : "Tampilkan")) open = !open;
            if (!open) return;
            var p = Target();
            GUILayout.Label(p != null ? "Sasaran: " + p.name : "Tidak ada avatar");
            if (GUILayout.Button("Sasaran berikutnya"))
            {
                Refresh();
                if (targets.Count > 0) index = (index + 1) % targets.Count;
            }
            if (p == null) return;
            if (GUILayout.Button(p.hat ? "Lepas topi toga" : "Pasang topi toga")) p.SetHat(!p.hat);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Ijazah")) p.SetHandProp(HandProp.Ijazah);
            if (GUILayout.Button("Amplop")) p.SetHandProp(HandProp.Amplop);
            if (GUILayout.Button("Kosong")) p.SetHandProp(HandProp.None);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Buka ijazah")) p.OpenDiploma();
            if (GUILayout.Button("Tutup")) p.CloseDiploma();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Jatuhkan")) p.DropDiploma();
            if (GUILayout.Button("Ambil lagi")) { p.ResetDrop(); p.SetHandProp(HandProp.Ijazah); }
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Tukar ke amplop (saku)")) p.SwapHandProp(HandProp.Amplop, 1.1f);
            if (GUILayout.Button("Tukar ke ijazah")) p.SwapHandProp(HandProp.Ijazah, 1.1f);
        }
    }
}
