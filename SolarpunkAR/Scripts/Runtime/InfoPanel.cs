// The pop-up shown when a hotspot is touched or pointed at: title, summary, spec, research topics with
// tappable links (open in the Quest browser) and reference photos (bundled renders + Wikimedia Commons images).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace SolarpunkAR
{
    public class InfoPanel : MonoBehaviour
    {
        const float W = 640, H = 1090, MPP = 0.00042f;
        const int MaxLinks = 5, MaxPhotos = 3;
        Canvas canvas;
        Image accent;
        Text title, system, summary, spec, blurb, refsHeader, photosHeader;
        readonly List<PokeButton> tabs = new List<PokeButton>();
        readonly List<PokeButton> linkRows = new List<PokeButton>();
        readonly List<Text> linkTitles = new List<Text>(), linkSources = new List<Text>();
        readonly List<RawImage> thumbs = new List<RawImage>();
        readonly List<Text> thumbCaps = new List<Text>();
        readonly List<PokeButton> thumbButtons = new List<PokeButton>();
        GameObject bigView; RawImage bigImage; Text bigCaption;
        Hotspot current;
        KbTopic[] currentTopics;
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;
        public Hotspot Current => current;

        void Build()
        {
            canvas = UiKit.MakeCanvas("InfoPanel", W, H, MPP);
            var root = canvas.transform;
            root.SetParent(transform, false);
            var bg = UiKit.Panel(root, "Background", 0, 0, W, H, UiKit.PanelBg);
            accent = UiKit.Panel(root, "Accent", 0, 0, W, 10, UiKit.Terracotta);
            title = UiKit.Label(root, "Title", "", 24, 22, 540, 80, 32, UiKit.Ink, FontStyle.Bold);
            UiKit.Button(root, "Close", "X", 580, 18, 44, 44, 22, Hide);
            system = UiKit.Label(root, "System", "", 24, 100, 592, 30, 18, UiKit.Ochre, FontStyle.Bold);
            summary = UiKit.Label(root, "Summary", "", 24, 134, 592, 206, 19, UiKit.Ink);
            spec = UiKit.Label(root, "Spec", "", 24, 342, 592, 58, 16, UiKit.Muted, FontStyle.Italic);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                var t = UiKit.Button(root, "Tab" + i, "", 24 + i * 200, 404, 190, 40, 15, () => ShowTopic(k));
                tabs.Add(t);
            }
            blurb = UiKit.Label(root, "Blurb", "", 24, 452, 592, 112, 16, UiKit.Ink);
            refsHeader = UiKit.Label(root, "RefsHeader", "Research, studies & articles  (tap to open)", 24, 568, 592, 26, 17, UiKit.Ochre, FontStyle.Bold);
            for (int i = 0; i < MaxLinks; i++)
            {
                int k = i;
                var row = UiKit.Button(root, "Link" + i, "", 24, 598 + i * 56, 592, 52, 14, () => OpenLink(k));
                var lbl = row.GetComponentInChildren<Text>();
                lbl.gameObject.SetActive(false);
                linkTitles.Add(UiKit.Label(row.transform, "Title", "", 12, 4, 568, 26, 15, UiKit.Ink, FontStyle.Bold));
                linkSources.Add(UiKit.Label(row.transform, "Source", "", 12, 29, 568, 20, 13, UiKit.Muted));
                linkRows.Add(row);
            }
            photosHeader = UiKit.Label(root, "PhotosHeader", "Reference photos  (tap to enlarge)", 24, 882, 592, 24, 17, UiKit.Ochre, FontStyle.Bold);
            for (int i = 0; i < MaxPhotos; i++)
            {
                int k = i;
                var b = UiKit.Button(root, "Photo" + i, "", 24 + i * 200, 910, 190, 127, 12, () => Enlarge(k));
                b.GetComponentInChildren<Text>().gameObject.SetActive(false);
                var raw = UiKit.Rect(b.transform, "Image", 3, 3, 184, 121).gameObject.AddComponent<RawImage>();
                raw.raycastTarget = false;
                thumbs.Add(raw);
                thumbButtons.Add(b);
                thumbCaps.Add(UiKit.Label(root, "Caption" + i, "", 24 + i * 200, 1040, 190, 46, 11, UiKit.Muted));
            }
            bigView = UiKit.Panel(root, "BigView", 0, 0, W, H, new Color(0, 0, 0, 0.96f)).gameObject;
            bigImage = UiKit.Rect(bigView.transform, "BigImage", 20, 150, 600, 400).gameObject.AddComponent<RawImage>();
            bigImage.raycastTarget = false;
            bigCaption = UiKit.Label(bigView.transform, "BigCaption", "", 20, 560, 600, 120, 17, UiKit.Ink);
            UiKit.Button(bigView.transform, "Back", "Back", 220, 700, 200, 56, 20, () => bigView.SetActive(false));
            bigView.SetActive(false);
            canvas.gameObject.SetActive(false);
        }

        static Color SystemColor(string sys)
        {
            sys = (sys ?? "").ToLowerInvariant();
            if (sys.Contains("robot")) return UiKit.Plum;
            if (sys.Contains("energy")) return new Color(0.25f, 0.36f, 0.6f, 1f);
            if (sys.Contains("plant") || sys.Contains("food")) return new Color(0.36f, 0.55f, 0.3f, 1f);
            if (sys.Contains("structure") || sys.Contains("material")) return UiKit.Sage;
            return UiKit.Terracotta;
        }

        public void Show(Hotspot h, Transform head)
        {
            if (canvas == null) Build();
            if (h == null || h.item == null) return;
            current = h;
            var it = h.item;
            title.text = it.title;
            system.text = (it.system ?? "").ToUpperInvariant();
            accent.color = SystemColor(it.system);
            system.color = Color.Lerp(SystemColor(it.system), Color.white, 0.35f);
            summary.text = it.summary;
            spec.text = string.IsNullOrEmpty(it.spec) ? "" : "Spec: " + it.spec + (string.IsNullOrEmpty(it.reference) ? "" : "\nRef: " + it.reference);
            var ts = new List<KbTopic>();
            if (it.topics != null) foreach (var k in it.topics) { var t = KnowledgeBase.Topic(k); if (t != null) ts.Add(t); }
            currentTopics = ts.ToArray();
            for (int i = 0; i < tabs.Count; i++)
            {
                bool on = i < currentTopics.Length;
                tabs[i].gameObject.SetActive(on && currentTopics.Length > 1);
                if (on) UiKit.SetButtonLabel(tabs[i], currentTopics[i].title);
            }
            ShowTopic(0);
            bigView.SetActive(false);
            Place(h, head);
            canvas.gameObject.SetActive(true);
        }

        void Place(Hotspot h, Transform head)
        {
            Vector3 target = h.box.bounds.center;
            Vector3 hp = head != null ? head.position : Vector3.zero;
            Vector3 toT = target - hp; toT.y = 0;
            if (toT.sqrMagnitude < 1e-4f) toT = head != null ? head.forward : Vector3.forward;
            toT.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toT);
            float d = Mathf.Clamp(Vector3.Distance(hp, target), 0.35f, 0.65f);
            Vector3 pos = hp + toT * d + right * 0.28f;
            pos.y = Mathf.Clamp(target.y + 0.08f, hp.y - 0.35f, hp.y + 0.1f);
            canvas.transform.position = pos;
            canvas.transform.rotation = Quaternion.LookRotation(pos - hp, Vector3.up);
        }

        void ShowTopic(int k)
        {
            KbTopic t = (currentTopics != null && k < currentTopics.Length) ? currentTopics[k] : null;
            for (int i = 0; i < tabs.Count; i++)
                if (tabs[i].background != null) tabs[i].background.color = i == k ? new Color(0.32f, 0.22f, 0.16f, 1f) : tabs[i].normal;
            blurb.text = t != null ? "<b>" + t.title + ".</b> " + t.blurb : "";
            int nl = t != null && t.links != null ? Mathf.Min(t.links.Length, MaxLinks) : 0;
            refsHeader.gameObject.SetActive(nl > 0);
            for (int i = 0; i < MaxLinks; i++)
            {
                bool on = i < nl;
                linkRows[i].gameObject.SetActive(on);
                if (!on) continue;
                var l = t.links[i];
                linkTitles[i].text = l.title;
                linkSources[i].text = (string.IsNullOrEmpty(l.kind) ? "" : l.kind.ToUpperInvariant() + "  ·  ") + l.source + "   (open)";
            }
            int np = t != null && t.photos != null ? Mathf.Min(t.photos.Length, MaxPhotos) : 0;
            photosHeader.gameObject.SetActive(np > 0);
            for (int i = 0; i < MaxPhotos; i++)
            {
                bool on = i < np;
                thumbButtons[i].gameObject.SetActive(on);
                thumbCaps[i].gameObject.SetActive(on);
                if (!on) continue;
                var p = t.photos[i];
                thumbCaps[i].text = p.caption;
                LoadPhoto(p, thumbs[i]);
            }
            activeTopic = t;
        }

        KbTopic activeTopic;

        void OpenLink(int i)
        {
            if (activeTopic == null || activeTopic.links == null || i >= activeTopic.links.Length) return;
            var url = activeTopic.links[i].url;
            if (!string.IsNullOrEmpty(url)) Application.OpenURL(url);
        }

        void Enlarge(int i)
        {
            if (activeTopic == null || activeTopic.photos == null || i >= activeTopic.photos.Length) return;
            var p = activeTopic.photos[i];
            bigCaption.text = "<b>" + p.caption + "</b>\n" + p.credit + (string.IsNullOrEmpty(p.page) ? "" : "\n" + p.page);
            bigImage.texture = thumbs[i].texture;
            FitAspect(bigImage, 600, 400);
            bigView.SetActive(true);
        }

        static void FitAspect(RawImage img, float maxW, float maxH)
        {
            var tex = img.texture;
            if (tex == null) return;
            float a = (float)tex.width / Mathf.Max(1, tex.height);
            float w = maxW, h = maxW / a;
            if (h > maxH) { h = maxH; w = maxH * a; }
            img.rectTransform.sizeDelta = new Vector2(w, h);
        }

        void LoadPhoto(KbPhoto p, RawImage target)
        {
            target.texture = null;
            target.color = new Color(1, 1, 1, 0.15f);
            if (!string.IsNullOrEmpty(p.resource))
            {
                var tex = Resources.Load<Texture2D>(p.resource);
                if (tex != null) { target.texture = tex; target.color = Color.white; FitAspect(target, 184, 121); return; }
            }
            if (string.IsNullOrEmpty(p.url)) return;
            Texture2D cached;
            if (cache.TryGetValue(p.url, out cached)) { target.texture = cached; target.color = Color.white; FitAspect(target, 184, 121); return; }
            StartCoroutine(Download(p.url, target));
        }

        IEnumerator Download(string url, RawImage target)
        {
            using (var req = UnityWebRequestTexture.GetTexture(url))
            {
                try { req.SetRequestHeader("User-Agent", "SolarpunkAR/1.0 (design school AR prototype)"); } catch (Exception) { }
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[SolarpunkAR] photo failed: " + url + " " + req.error); yield break; }
                var tex = DownloadHandlerTexture.GetContent(req);
                cache[url] = tex;
                if (target != null) { target.texture = tex; target.color = Color.white; FitAspect(target, 184, 121); }
            }
        }

        public void Hide()
        {
            if (canvas != null) canvas.gameObject.SetActive(false);
            current = null;
        }

        public void ShowTopicOnly(string topicKey, Transform head)
        {
            var t = KnowledgeBase.Topic(topicKey);
            if (t == null) return;
            if (canvas == null) Build();
            current = null;
            title.text = t.title; system.text = "ABOUT"; accent.color = UiKit.Terracotta; summary.text = t.blurb; spec.text = "";
            currentTopics = new[] { t };
            foreach (var tab in tabs) tab.gameObject.SetActive(false);
            ShowTopic(0);
            blurb.text = "";
            bigView.SetActive(false);
            Vector3 hp = head != null ? head.position : Vector3.zero;
            Vector3 f = head != null ? head.forward : Vector3.forward; f.y = 0; f.Normalize();
            var pos = hp + f * 0.5f - Vector3.up * 0.1f;
            canvas.transform.position = pos;
            canvas.transform.rotation = Quaternion.LookRotation(pos - hp, Vector3.up);
            canvas.gameObject.SetActive(true);
        }
    }
}
