// JSON data exported from the Rhino/Python pipeline: per-hotspot info (building_info_unity.json) and the
// research knowledge base (knowledge_base.json). Both live in Resources/SolarpunkAR.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SolarpunkAR
{
    [Serializable]
    public class HotspotItem
    {
        public string id, layer, title, system, summary, spec, reference;
        public string[] topics;
        public float[] bboxMin, bboxMax;
    }

    [Serializable] public class HotspotFile { public HotspotItem[] items; }

    [Serializable]
    public class KbLink { public string title, source, url, kind; }

    [Serializable]
    public class KbPhoto { public string caption, credit, url, page, resource; }

    [Serializable]
    public class KbTopic
    {
        public string key, title, blurb;
        public KbLink[] links;
        public KbPhoto[] photos;
    }

    [Serializable] public class KbFile { public KbTopic[] topics; }

    public static class KnowledgeBase
    {
        static Dictionary<string, HotspotItem> items;
        static Dictionary<string, KbTopic> topics;

        public static void Load()
        {
            if (items != null) return;
            items = new Dictionary<string, HotspotItem>();
            topics = new Dictionary<string, KbTopic>();
            var hf = Resources.Load<TextAsset>("SolarpunkAR/building_info_unity");
            if (hf != null)
            {
                var f = JsonUtility.FromJson<HotspotFile>(hf.text);
                if (f != null && f.items != null) foreach (var it in f.items) items[it.id] = it;
            }
            else Debug.LogWarning("[SolarpunkAR] building_info_unity.json missing from Resources/SolarpunkAR");
            var kf = Resources.Load<TextAsset>("SolarpunkAR/knowledge_base");
            if (kf != null)
            {
                var f = JsonUtility.FromJson<KbFile>(kf.text);
                if (f != null && f.topics != null) foreach (var t in f.topics) topics[t.key] = t;
            }
            else Debug.LogWarning("[SolarpunkAR] knowledge_base.json missing from Resources/SolarpunkAR");
        }

        public static HotspotItem Item(string id) { Load(); HotspotItem v; return items.TryGetValue(id, out v) ? v : null; }
        public static KbTopic Topic(string key) { Load(); KbTopic v; return topics.TryGetValue(key, out v) ? v : null; }
        public static IEnumerable<HotspotItem> AllItems() { Load(); return items.Values; }
    }
}
