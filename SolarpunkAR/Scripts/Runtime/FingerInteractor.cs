// Hover / touch / point interaction with hotspots and poke buttons.
//  - Hover: index fingertip within ~1.5 cm of a hotspot for 0.25 s -> highlight + name tag.
//  - Touch: fingertip inside the hotspot (0.2 s), or hovering 1.2 s -> full info panel.
//  - Point: index extended, other fingers curled -> ray from the finger; aim at a hotspot for 0.9 s (or pinch with the other hand) -> panel.
//  - Poke: fingertip enters a UI button collider -> press.
// In the Editor without a headset, the mouse stands in for the finger (hover = move, click = open).
using UnityEngine;
using UnityEngine.UI;

namespace SolarpunkAR
{
    public class FingerInteractor : MonoBehaviour
    {
        public HandInput hands;
        public HotspotRegistry registry;
        public InfoPanel panel;
        public Transform head;
        public Material highlightMaterial, cursorMaterial, rayMaterial;
        public float hoverRadius = 0.015f, hoverDwell = 0.25f, touchDwell = 0.2f, openDwell = 1.2f, pointDwell = 0.9f;
        public bool interactionEnabled = true;

        class Tracker
        {
            public Hotspot hover; public float hoverT, insideT, pointT;
            public PokeButton button;
            public Transform cursor; public LineRenderer ray;
        }
        readonly Tracker L = new Tracker(), R = new Tracker();
        readonly Collider[] buf = new Collider[64];
        readonly RaycastHit[] hits = new RaycastHit[64];
        Transform highlight; Canvas tagCanvas; Text tagText;
        Hotspot shown;

        void Start()
        {
            highlight = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            highlight.name = "HotspotHighlight";
            Destroy(highlight.GetComponent<Collider>());
            if (highlightMaterial != null) highlight.GetComponent<Renderer>().sharedMaterial = highlightMaterial;
            highlight.gameObject.SetActive(false);
            tagCanvas = UiKit.MakeCanvas("HoverTag", 420, 64, 0.0004f);
            Destroy(tagCanvas.GetComponent<BoxCollider>());
            UiKit.Panel(tagCanvas.transform, "Bg", 0, 0, 420, 64, new Color(0.06f, 0.08f, 0.07f, 0.85f));
            tagText = UiKit.Label(tagCanvas.transform, "Text", "", 12, 0, 396, 64, 24, UiKit.Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            tagCanvas.gameObject.SetActive(false);
            MakeVisuals(L); MakeVisuals(R);
        }

        void MakeVisuals(Tracker t)
        {
            t.cursor = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
            t.cursor.name = "FingertipCursor";
            Destroy(t.cursor.GetComponent<Collider>());
            t.cursor.localScale = Vector3.one * 0.008f;
            if (cursorMaterial != null) t.cursor.GetComponent<Renderer>().sharedMaterial = cursorMaterial;
            t.cursor.gameObject.SetActive(false);
            var go = new GameObject("PointerRay");
            t.ray = go.AddComponent<LineRenderer>();
            t.ray.positionCount = 2; t.ray.widthMultiplier = 0.003f; t.ray.useWorldSpace = true;
            if (rayMaterial != null) t.ray.sharedMaterial = rayMaterial;
            t.ray.enabled = false;
        }

        void Update()
        {
            bool anyHand = hands != null && (hands.left.tracked || hands.right.tracked);
            if (hands != null)
            {
                Step(hands.left, L, hands.right);
                Step(hands.right, R, hands.left);
            }
#if UNITY_EDITOR
            if (!anyHand) MouseStep();
#endif
            Hotspot best = L.hover != null ? L.hover : R.hover;
            UpdateHighlight(best);
        }

        void Step(HandState h, Tracker t, HandState other)
        {
            if (!h.tracked || !interactionEnabled)
            {
                t.cursor.gameObject.SetActive(false); t.ray.enabled = false;
                if (t.button != null) { t.button.SetHover(false); t.button = null; }
                t.hover = null; t.hoverT = t.insideT = t.pointT = 0;
                return;
            }
            t.cursor.gameObject.SetActive(true);
            t.cursor.position = h.indexTip;

            // ---- poke buttons / panels first
            int n = Physics.OverlapSphereNonAlloc(h.indexTip, 0.008f, buf, 1 << HotspotRegistry.UILayer, QueryTriggerInteraction.Collide);
            PokeButton btn = null; bool onPanel = n > 0;
            for (int i = 0; i < n; i++) { var b = buf[i].GetComponent<PokeButton>(); if (b != null && b.isActiveAndEnabled) { btn = b; break; } }
            if (btn != t.button)
            {
                if (t.button != null) t.button.SetHover(false);
                if (btn != null) { btn.SetHover(true); btn.Press(); }
                t.button = btn;
            }
            if (onPanel) { t.ray.enabled = false; t.hover = null; return; }

            // ---- direct hover / touch
            n = Physics.OverlapSphereNonAlloc(h.indexTip, hoverRadius, buf, 1 << HotspotRegistry.HotspotLayer, QueryTriggerInteraction.Collide);
            Hotspot hs = HotspotRegistry.Smallest(buf, n);
            bool viaRay = false;
            Vector3 rayEnd = Vector3.zero;
            if (hs == null && h.pointing)
            {
                hs = RayPick(h.indexTip, h.pointDir, out rayEnd);
                viaRay = true;
            }
            t.ray.enabled = h.pointing;
            if (h.pointing)
            {
                t.ray.SetPosition(0, h.indexTip);
                t.ray.SetPosition(1, hs != null && viaRay ? rayEnd : h.indexTip + h.pointDir * 0.6f);
            }
            if (hs != t.hover) { t.hover = hs; t.hoverT = t.insideT = t.pointT = 0; }
            if (hs == null) return;
            t.hoverT += Time.deltaTime;
            if (viaRay)
            {
                t.pointT += Time.deltaTime;
                if ((t.pointT > pointDwell || (other.tracked && other.pinching)) && panel.Current != hs) Open(hs);
            }
            else
            {
                bool inside = (hs.box.ClosestPoint(h.indexTip) - h.indexTip).sqrMagnitude < 1e-8f;
                t.insideT = inside ? t.insideT + Time.deltaTime : 0;
                if ((t.insideT > touchDwell || t.hoverT > openDwell) && panel.Current != hs) Open(hs);
            }
        }

        Hotspot RayPick(Vector3 o, Vector3 d, out Vector3 end)
        {
            end = o + d * 0.6f;
            int n = Physics.RaycastNonAlloc(o, d, hits, 3f, 1 << HotspotRegistry.HotspotLayer, QueryTriggerInteraction.Collide);
            if (n == 0) return null;
            float first = float.MaxValue;
            for (int i = 0; i < n; i++) first = Mathf.Min(first, hits[i].distance);
            Hotspot best = null; float bv = float.MaxValue; float bd = 0;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].distance > first + 0.06f) continue;
                var h = hits[i].collider.GetComponent<Hotspot>();
                if (h == null || h.item == null) continue;
                float v = h.Volume;
                if (v < bv) { bv = v; best = h; bd = hits[i].distance; }
            }
            if (best != null) end = o + d * Mathf.Max(bd, 0.02f);
            return best;
        }

        void Open(Hotspot hs)
        {
            panel.Show(hs, head);
            shown = hs;
        }

        void UpdateHighlight(Hotspot h)
        {
            if (h == null) { highlight.gameObject.SetActive(false); tagCanvas.gameObject.SetActive(false); return; }
            highlight.gameObject.SetActive(true);
            highlight.position = h.box.bounds.center;
            highlight.rotation = h.transform.rotation;
            highlight.localScale = Vector3.Scale(h.box.size, h.transform.lossyScale) * 1.02f;
            tagCanvas.gameObject.SetActive(true);
            tagText.text = h.item != null ? h.item.title : h.id;
            var top = h.box.bounds.center + Vector3.up * (h.box.bounds.extents.y + 0.03f);
            tagCanvas.transform.position = top;
            if (head != null) tagCanvas.transform.rotation = Quaternion.LookRotation(top - head.position, Vector3.up);
        }

#if UNITY_EDITOR
        void MouseStep()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 mp; bool click;
#if ENABLE_INPUT_SYSTEM
            var m = UnityEngine.InputSystem.Mouse.current;
            if (m == null) return;
            var mv = m.position.ReadValue(); mp = new Vector3(mv.x, mv.y, 0); click = m.leftButton.wasPressedThisFrame;
#else
            mp = Input.mousePosition; click = Input.GetMouseButtonDown(0);
#endif
            var ray = cam.ScreenPointToRay(mp);
            if (Physics.Raycast(ray, out RaycastHit uiHit, 5f, 1 << HotspotRegistry.UILayer, QueryTriggerInteraction.Collide))
            {
                var b = uiHit.collider.GetComponent<PokeButton>();
                if (b != null && click) b.Press();
                L.hover = null;
                return;
            }
            Vector3 end;
            var h = RayPick(ray.origin, ray.direction, out end);
            L.hover = h;
            if (h != null && click) Open(h);
        }
#endif
    }
}
