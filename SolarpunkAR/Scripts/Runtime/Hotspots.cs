// Invisible trigger volumes for every tagged element of the model. They come from the "HS__<id>" nodes that
// the exporter writes into the GLB (so they line up with the geometry whatever axis conversion the importer uses),
// with a fallback to the JSON bounding boxes (Rhino -> Unity: (x, y, z) -> (-x, z, -y)).
using System.Collections.Generic;
using UnityEngine;

namespace SolarpunkAR
{
    public class Hotspot : MonoBehaviour
    {
        public string id;
        public HotspotItem item;
        public BoxCollider box;
        public float Volume
        {
            get { var s = Vector3.Scale(box.size, transform.lossyScale); return Mathf.Abs(s.x * s.y * s.z); }
        }
    }

    public class HotspotRegistry : MonoBehaviour
    {
        public const int HotspotLayer = 30;
        public const int UILayer = 29;
        public float minWorldSize = 0.03f;            // keep small items touchable at tabletop scale
        public readonly List<Hotspot> all = new List<Hotspot>();

        public void Build(Transform modelRoot)
        {
            KnowledgeBase.Load();
            all.Clear();
            var nodes = new List<Transform>();
            Collect(modelRoot, nodes);
            if (nodes.Count > 0)
            {
                foreach (var t in nodes) Add(t.gameObject, t.name.Substring(4));
            }
            else
            {
                var holder = new GameObject("Hotspots (from JSON)").transform;
                holder.SetParent(modelRoot, false);
                foreach (var it in KnowledgeBase.AllItems())
                {
                    if (it.bboxMin == null || it.bboxMax == null || it.bboxMin.Length < 3) continue;
                    Vector3 a = new Vector3(-it.bboxMin[0], it.bboxMin[2], -it.bboxMin[1]);
                    Vector3 b = new Vector3(-it.bboxMax[0], it.bboxMax[2], -it.bboxMax[1]);
                    var go = new GameObject("HS__" + it.id);
                    go.transform.SetParent(holder, false);
                    go.transform.localPosition = (a + b) * 0.5f;
                    var s = b - a;
                    go.transform.localScale = new Vector3(Mathf.Max(Mathf.Abs(s.x), 0.05f), Mathf.Max(Mathf.Abs(s.y), 0.05f), Mathf.Max(Mathf.Abs(s.z), 0.05f));
                    Add(go, it.id);
                }
            }
            RefreshSizes();
            Debug.Log($"[SolarpunkAR] {all.Count} hotspots ready");
        }

        static void Collect(Transform t, List<Transform> outList)
        {
            if (t.name.StartsWith("HS__")) outList.Add(t);
            for (int i = 0; i < t.childCount; i++) Collect(t.GetChild(i), outList);
        }

        void Add(GameObject go, string id)
        {
            go.layer = HotspotLayer;
            var h = go.GetComponent<Hotspot>();
            if (h == null) h = go.AddComponent<Hotspot>();
            h.id = id;
            h.item = KnowledgeBase.Item(id);
            h.box = go.GetComponent<BoxCollider>();
            if (h.box == null) h.box = go.AddComponent<BoxCollider>();
            h.box.isTrigger = true;
            h.box.size = Vector3.one;
            all.Add(h);
        }

        /// <summary>Call after the model is scaled: grows tiny volumes so they stay at least minWorldSize.</summary>
        public void RefreshSizes()
        {
            foreach (var h in all)
            {
                var ls = h.transform.lossyScale;
                h.box.size = new Vector3(
                    Mathf.Max(1f, minWorldSize / Mathf.Max(Mathf.Abs(ls.x), 1e-6f)),
                    Mathf.Max(1f, minWorldSize / Mathf.Max(Mathf.Abs(ls.y), 1e-6f)),
                    Mathf.Max(1f, minWorldSize / Mathf.Max(Mathf.Abs(ls.z), 1e-6f)));
            }
            Physics.SyncTransforms();
        }

        /// <summary>Smallest hotspot among colliders (the most specific item).</summary>
        public static Hotspot Smallest(Collider[] cols, int n)
        {
            Hotspot best = null; float bv = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = cols[i].GetComponent<Hotspot>();
                if (h == null || h.item == null) continue;
                float v = h.Volume;
                if (v < bv) { bv = v; best = h; }
            }
            return best;
        }
    }
}
