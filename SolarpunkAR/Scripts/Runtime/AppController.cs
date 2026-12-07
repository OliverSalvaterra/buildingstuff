// Ties it together: status HUD while searching, locks the model to the sheet, scale presets, context/detail
// toggles, re-align, and the about panel. The model's Rhino origin (building centre at grade) sits on the
// centre of the marker grid; the building's south face points to the sheet's bottom edge (towards you).
using UnityEngine;
using UnityEngine.UI;

namespace SolarpunkAR
{
    public class AppController : MonoBehaviour
    {
        public MarkerAnchor anchor;
        public HotspotRegistry registry;
        public FingerInteractor interactor;
        public InfoPanel panel;
        public Transform head;
        [Tooltip("Parent of the imported model. Positioned on the sheet when locked.")]
        public Transform modelAnchor;
        [Tooltip("Child of modelAnchor that carries the scale (and the 180 deg turn so south faces you).")]
        public Transform modelScaler;
        public Color ambient = new Color(0.42f, 0.43f, 0.45f, 1f);
        public bool simulateInEditor = true;

        static readonly int[] ScaleDenominators = { 500, 300, 200, 100, 50 };
        int scaleIndex = 2;
        bool cityOn = true, detailOn = true;
        Canvas hud; Text hudText;
        Canvas controls; Text scaleLabel, statusLabel; PokeButton cityBtn, detailBtn;

        void Awake()
        {
            Shader.SetGlobalColor("_SP_Ambient", ambient);
        }

        void Start()
        {
            KnowledgeBase.Load();
            if (modelAnchor != null) modelAnchor.gameObject.SetActive(false);
            if (registry != null && modelScaler != null) registry.Build(modelScaler);
            BuildHud();
            BuildControls();
            if (anchor != null) anchor.Locked += OnLocked;
            ApplyScale();
#if UNITY_EDITOR
            if (simulateInEditor && !UnityEngine.XR.XRSettings.isDeviceActive) Invoke(nameof(SimulateLock), 1.0f);
#endif
        }

#if UNITY_EDITOR
        void SimulateLock()
        {
            var cam = Camera.main != null ? Camera.main.transform : head;
            if (cam == null) return;
            Vector3 f = cam.forward; f.y = 0; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; f.Normalize();
            var p = cam.position + f * 0.55f - Vector3.up * 0.45f;
            anchor.ForceLock(new Pose(p, Quaternion.LookRotation(f, Vector3.up)));
        }
#endif

        void BuildHud()
        {
            hud = UiKit.MakeCanvas("StatusHUD", 760, 120, 0.0005f);
            Destroy(hud.GetComponent<BoxCollider>());
            UiKit.Panel(hud.transform, "Bg", 0, 0, 760, 120, new Color(0.06f, 0.08f, 0.07f, 0.8f));
            hudText = UiKit.Label(hud.transform, "Text", "", 20, 0, 720, 120, 26, UiKit.Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        void BuildControls()
        {
            controls = UiKit.MakeCanvas("ControlPanel", 560, 250, 0.0005f);
            var r = controls.transform;
            UiKit.Panel(r, "Bg", 0, 0, 560, 250, UiKit.PanelBg);
            UiKit.Panel(r, "Accent", 0, 0, 560, 8, UiKit.Terracotta);
            UiKit.Label(r, "Title", "Solarpunk Tower  ·  AR", 18, 14, 380, 34, 22, UiKit.Ink, FontStyle.Bold);
            statusLabel = UiKit.Label(r, "Status", "", 18, 48, 524, 26, 15, UiKit.Muted);
            UiKit.Button(r, "Realign", "Re-align", 18, 84, 160, 64, 20, Realign);
            UiKit.Button(r, "Smaller", "-", 196, 84, 64, 64, 30, () => { scaleIndex = Mathf.Max(0, scaleIndex - 1); ApplyScale(); });
            scaleLabel = UiKit.Label(r, "Scale", "", 264, 84, 96, 64, 22, UiKit.Ochre, FontStyle.Bold, TextAnchor.MiddleCenter);
            UiKit.Button(r, "Bigger", "+", 364, 84, 64, 64, 30, () => { scaleIndex = Mathf.Min(ScaleDenominators.Length - 1, scaleIndex + 1); ApplyScale(); });
            UiKit.Button(r, "Help", "?", 446, 84, 96, 64, 26, () => panel.ShowTopicOnly("about_ar", head));
            cityBtn = UiKit.Button(r, "City", "", 18, 164, 252, 64, 18, () => { cityOn = !cityOn; ApplyToggles(); });
            detailBtn = UiKit.Button(r, "Detail", "", 290, 164, 252, 64, 18, () => { detailOn = !detailOn; ApplyToggles(); });
            controls.gameObject.SetActive(false);
            ApplyToggles();
        }

        void Update()
        {
            if (head == null) return;
            bool locked = anchor != null && anchor.HasLock;
            hud.gameObject.SetActive(!locked);
            if (!locked)
            {
                Vector3 f = head.forward; f.y = Mathf.Clamp(f.y, -0.3f, 0.3f); f.Normalize();
                var target = head.position + f * 0.6f - Vector3.up * 0.12f;
                hud.transform.position = Vector3.Lerp(hud.transform.position, target, 1f - Mathf.Exp(-6f * Time.deltaTime));
                hud.transform.rotation = Quaternion.LookRotation(hud.transform.position - head.position, Vector3.up);
                hudText.text = anchor != null ? anchor.Status : "No MarkerAnchor in scene";
            }
            if (statusLabel != null && anchor != null)
                statusLabel.text = anchor.Searching ? anchor.Status : "Touch, hover or point at anything to learn more";
        }

        void OnLocked(Pose p)
        {
            modelAnchor.SetPositionAndRotation(p.position + p.up * 0.001f, p.rotation);
            modelAnchor.gameObject.SetActive(true);
            ApplyScale();
            // control panel: front-left of the sheet, tilted towards you
            controls.transform.position = p.position + p.rotation * new Vector3(-0.2f, 0.07f, -0.17f);
            controls.transform.rotation = p.rotation * Quaternion.Euler(35f, 0f, 0f);
            controls.gameObject.SetActive(true);
        }

        void Realign()
        {
            panel.Hide();
            anchor.BeginSearch();
        }

        void ApplyScale()
        {
            float s = 1f / ScaleDenominators[scaleIndex];
            if (modelScaler != null)
            {
                modelScaler.localScale = Vector3.one * s;
                modelScaler.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            if (scaleLabel != null) scaleLabel.text = "1:" + ScaleDenominators[scaleIndex];
            if (registry != null) registry.RefreshSizes();
        }

        void ApplyToggles()
        {
            SetLayers(new[] { "90_", "91_", "92_", "93_" }, cityOn);
            SetLayers(new[] { "23_", "26_", "50_", "13_", "55_" }, detailOn);
            if (cityBtn != null) UiKit.SetButtonLabel(cityBtn, cityOn ? "City + park: ON" : "City + park: OFF");
            if (detailBtn != null) UiKit.SetButtonLabel(detailBtn, detailOn ? "Fine plants: ON" : "Fine plants: OFF");
        }

        void SetLayers(string[] prefixes, bool on)
        {
            if (modelScaler == null) return;
            SetLayersRec(modelScaler, prefixes, on, 0);
        }

        static void SetLayersRec(Transform t, string[] prefixes, bool on, int depth)
        {
            if (depth > 4) return;
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                bool match = false;
                foreach (var p in prefixes) if (c.name.StartsWith(p)) { match = true; break; }
                if (match) c.gameObject.SetActive(on);
                else SetLayersRec(c, prefixes, on, depth + 1);
            }
        }
    }
}
