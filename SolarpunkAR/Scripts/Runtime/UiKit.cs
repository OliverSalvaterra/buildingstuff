// Minimal world-space UI toolkit built from uGUI primitives (legacy Text, so no TextMeshPro import step is needed).
// Buttons are "poke" buttons: a BoxCollider on the UI layer that a fingertip presses (see FingerInteractor).
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SolarpunkAR
{
    public class PokeButton : MonoBehaviour
    {
        public Action onPress;
        public Image background;
        public Color normal = new Color(0.16f, 0.2f, 0.18f, 1f);
        public Color hover = new Color(0.28f, 0.36f, 0.3f, 1f);
        public Color pressed = new Color(0.52f, 0.25f, 0.18f, 1f);
        float lastPress = -10f;
        bool hovered;

        public void SetHover(bool h)
        {
            if (h == hovered) return;
            hovered = h;
            if (background != null && Time.time - lastPress > 0.25f) background.color = h ? hover : normal;
        }

        public void Press()
        {
            if (Time.time - lastPress < 0.45f) return;
            lastPress = Time.time;
            if (background != null && isActiveAndEnabled) StartCoroutine(Flash());
            if (onPress != null) onPress();
        }

        IEnumerator Flash()
        {
            background.color = pressed;
            yield return new WaitForSeconds(0.2f);
            background.color = hovered ? hover : normal;
        }
    }

    public static class UiKit
    {
        static Font font;
        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static readonly Color Ink = new Color(0.94f, 0.93f, 0.88f, 1f);
        public static readonly Color Muted = new Color(0.72f, 0.74f, 0.68f, 1f);
        public static readonly Color PanelBg = new Color(0.06f, 0.08f, 0.07f, 0.93f);
        public static readonly Color Terracotta = new Color(176 / 255f, 96 / 255f, 70 / 255f, 1f);
        public static readonly Color Ochre = new Color(215 / 255f, 184 / 255f, 146 / 255f, 1f);
        public static readonly Color Sage = new Color(169 / 255f, 170 / 255f, 145 / 255f, 1f);
        public static readonly Color Plum = new Color(126 / 255f, 51 / 255f, 75 / 255f, 1f);

        public static Canvas MakeCanvas(string name, float width, float height, float metresPerPixel)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(width, height);
            rt.pivot = new Vector2(0.5f, 0.5f);
            go.transform.localScale = Vector3.one * metresPerPixel;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f;
            // blocker collider: lets the interactor know a fingertip is on a panel
            go.layer = HotspotRegistry.UILayer;
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(width, height, 60f);
            return c;
        }

        /// <summary>Rect positioned from the parent's top-left corner, in canvas pixels (y down).</summary>
        public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = HotspotRegistry.UILayer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static Image Panel(Transform parent, string name, float x, float y, float w, float h, Color c)
        {
            var img = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(Transform parent, string name, string text, float x, float y, float w, float h, int size, Color col,
                                 FontStyle style = FontStyle.Normal, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            var t = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = col;
            t.fontStyle = style;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.lineSpacing = 1.05f;
            return t;
        }

        public static PokeButton Button(Transform parent, string name, string label, float x, float y, float w, float h, int size, Action onPress)
        {
            var img = Panel(parent, name, x, y, w, h, new Color(0.16f, 0.2f, 0.18f, 1f));
            var go = img.gameObject;
            var b = go.AddComponent<PokeButton>();
            b.background = img;
            b.onPress = onPress;
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(w, h, 40f);
            bc.center = new Vector3(w / 2f, -h / 2f, 0f);
            Label(go.transform, "Text", label, 8, 0, w - 16, h, size, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            return b;
        }

        public static void SetButtonLabel(PokeButton b, string text)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }
    }
}
