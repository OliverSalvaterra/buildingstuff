# Solarpunk Tower: Rhino to Quest 3S AR pipeline (handoff for Claude Code)

## Context
- **Who it's for:** a design-school solarpunk project.
- **The building:** a procedurally generated model made in Python (numpy), exported to GLB and OBJ.
- **The goal:** a Unity 6 + Meta Quest 3S passthrough AR app that places the model on a printed letter-size ArUco sheet. Hovering over, touching or pointing at hotspots shows info panels with research links and photos.
- **Owner:** Oliver. He has 6-DOF ABB arm experience, uses Windows, and has Unity installed (`~/unity` is an empty folder intended for the project).

## Reference docs (Claude Docs artifacts)
- Research report: https://claude.ai/artifact/Lsm9qm1ggXSWjFxwmbj6RZ ("Solarpunk & Regenerative Architecture: State of the Field 2026")
- Pipeline report: https://claude.ai/artifact/4JnAeY8oFFFpfqmZwD4MHE ("Rhino to Quest 3S: VR + AR Pipeline")
  - It covers the pipeline stages, the board spec and the interaction states.
  - The implementation below follows it, with one change: an in-house C# ArUco detector replaces paid OpenCV for Unity.

## Bundle layout (this zip)
```
tower/   model generator: lib.py lib2.py lib3.py build3.py export3.py render.py (+ build2.py = v2)
         out/ renders (render_*.png), Solarpunk_Tower.glb (full), Solarpunk_Tower_Quest.glb, building_info*.json
ar/      proto.py (Python reference detector + pose solver), test2.py (synthetic validation), codes.npy
unity/   SolarpunkAR/ (Unity Assets folder, IN PROGRESS), knowledge_base.json
HANDOFF.md
```

## Model (done, v3)
- **Build commands:**
  - Full model: `python3 build3.py > build3.log` (about 2.9M tris) writes `out/scene.pkl`.
  - Quest model: `LOD=quest python3 build3.py` (about 1.43M tris) writes `out/scene_quest.pkl`.
  - Always redirect the output to a file; piping into `head` raises BrokenPipe.
- **Export:**
  - `python3 export3.py full` writes the GLB, the OBJ zip for Rhino (import OBJ groups as layers) and `building_info.json`.
  - `python3 export3.py quest` writes `Solarpunk_Tower_Quest.glb` (with empty `HS__<id>` hotspot nodes under a "Hotspots" node) and `building_info_unity.json` (JsonUtility-friendly, with `topics`).
- **Render:** `PKL=scene.pkl python3 render.py <view>` (the painter's renderer needs about 7 GB RAM; context layers use coarse subdivision).
- **Coordinates:**
  - Rhino Z-up, metres, origin at the building centre at grade (built on a 0..36 grid, shifted by -18).
  - GLB: (x, z, -y). glTFast in Unity gives (-x, z, -y).
- **v3 features:**
  - Thick printed corner piers (4.6 m) with bubble windows.
  - Giant central printed tree (trunk radius 1.3 m) rising through 6 m-radius slab voids, with 12 branches carrying the roof slab and about 240 epiphytes.
  - Helical stair plus twin moving walkways around the tree (about 10°, landing bridges on L2, L3 and L4).
  - Railings at the voids: printed planter curb, glass and timber rail.
  - Reception desk and seating nooks.
  - Owner's office on tower floor 34.5: 12 windows, desk, shelves, rug, coffers, planters.
  - Arched printed observatory doors.
  - City context (40 generic buildings, streets, cars, lights) and a park (layers 90–93).
- **Layers:**
  - Detail/heavy layers: 23 (moss), 26 (climbers), 50 (ledge plants), 13 (column fruit), 55 (epiphytes).
  - Context layers: 90–93.
- **Known gaps:**
  - The Quest model is still heavy (1.4M tris). Consider decimating, or default to Detail off.
  - The GLB has no normals; the Unity flat shader (below) does not need them.

## AR algorithm (validated in Python, ar/proto.py)
- **Detector steps:**
  1. Adaptive threshold (window W/40, C=7).
  2. Union-find components.
  3. Boundary pixels, then convex hull.
  4. Fit a quad with the farthest-point method.
  5. Refine edge lines (PCA, shifted +0.5 px outward).
  6. Sample a 6x6 grid through the homography and decode against DICT_4X4_50 (Hamming ≤1, 4 rotations).
  7. Canonical corner k = quad[(k - rot) mod 4]. This was a bug fix: `(k+rot)` was wrong.
- **Mirrored codes:** when a code only decodes after flipping the rows, the image is mirrored, so toggle the row flip.
- **Pose:**
  1. Board points (X, Z): X right, Z toward the sheet's top, normal +Y. This is a left-handed frame, which matches Unity.
  2. Normalised Unity camera coords: xn = dl.x/dl.z, yn = dl.y/dl.z, where dl is the camera-local ray from `PassthroughCameraAccess.ViewportPointToRay(viewport, cachedPose)`. Viewport = ((u+0.5)/W, 1-(v+0.5)/H).
  3. Hartley-normalised DLT homography, then R = [x, y=z×x, z], then LM refinement over 6 parameters.
  4. Reject if colY·t > 0 (normal facing away) or rms > 0.004.
  5. World pose = camPose ∘ (t, LookRotation(colZ, colY)).
  6. Lock after 15 samples with spread < 8 mm; average the quaternions.
- **Synthetic result:** pose error 0.4–2 mm and about 0.1°; corners match OpenCV within 1.8 px.
- **Board:** US Letter, 2×3 markers, IDs 0–5 row-major from the top-left, 70 mm markers, 14 mm gap, centred. The marker PDF still needs generating (TODO 3).

## Unity project status (unity/SolarpunkAR, NOT compiled yet; no C# compiler was available)
**Written:**
- `Scripts/Aruco/`: ArucoDictionary.cs, ArucoDetector.cs, PlanarPose.cs, BoardLayout.cs. These are pure C# ports of proto.py and can run on a worker thread.
- `Scripts/Runtime/`:
  - DataModels.cs: loads `Resources/SolarpunkAR/building_info_unity.json` and `knowledge_base.json`.
  - Hotspots.cs: builds trigger BoxColliders on layer 30 from the `HS__` nodes, falling back to JSON bboxes; minimum world size 3 cm; picks the smallest volume.
  - UiKit.cs: world-space uGUI built with legacy Text and the LegacyRuntime.ttf font; PokeButton is a collider on UI layer 29.
  - InfoPanel.cs: title, summary, spec, topic tabs, 5 links (`Application.OpenURL`) and 3 photos (Resources renders or Wikimedia `Special:FilePath?width=1024` downloaded with UnityWebRequestTexture), plus an enlarge view.
  - HandInput.cs: Unity XR Hands joints converted through the rig's TrackingSpace; pointing and pinch heuristics; behind `#if SOLARPUNK_XRHANDS`.
  - FingerInteractor.cs:
    - hover 0.25 s highlights the item and shows a tag;
    - touching inside for 0.2 s, or hovering 1.2 s, opens the panel;
    - pointing with a ray for 0.9 s, or pinching with the other hand, opens it too;
    - in the Editor, the mouse stands in for the finger.
  - MarkerAnchor.cs: MRUK `Meta.XR.PassthroughCameraAccess` (Left camera, 1280×960) behind `#if SOLARPUNK_MRUK`. It requests the camera permission `horizonos.permission.HEADSET_CAMERA`, runs detection with `GetColors()` and `Task.Run`, and fires a `Locked` event.
  - AppController.cs:
    - status HUD and control panel (Re-align, scale 1:500–1:50 with 1:200 as default, City and Detail toggles, Help);
    - model rotated 180° about Y so the south face points toward the user;
    - simulated lock in the Editor;
    - sets the global `_SP_Ambient`.

**TODO (in order):**
1. **Shaders** (`Shaders/`): URP `SolarpunkAR/FlatLit`, plus a Transparent variant.
   - Flat normals from `cross(ddy(wpos), ddx(wpos))`, flipped to face the camera.
   - Lighting: `GetMainLight()` plus the global `_SP_Ambient`.
   - Stereo macros: UNITY_VERTEX_INPUT_INSTANCE_ID, UNITY_VERTEX_OUTPUT_STEREO, UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX.
   - Write alpha=1 on opaque surfaces so passthrough works.
   - Also an Unlit transparent shader for the highlight, cursor and ray materials.
2. **Editor scripts** (`Editor/`):
   - Menu **"1. Install packages":** `Client.AddAndRemove` with com.meta.xr.mrutilitykit, com.unity.xr.hands, com.unity.cloud.gltfast, com.unity.xr.openxr and com.unity.xr.management (no versions, so it takes the latest).
   - **[InitializeOnLoad] define setter:** look up types by reflection and set SOLARPUNK_MRUK (Meta.XR.PassthroughCameraAccess), SOLARPUNK_XRHANDS (UnityEngine.XR.Hands.XRHandSubsystem), SOLARPUNK_OVR (OVRCameraRig) and SOLARPUNK_URP. Apply them to Android and Standalone, and only when they change.
   - Menu **"2. Configure project":**
     - Target: switch to Android, IL2CPP, ARM64, minSdk 32, Vulkan only, Linear colour, force Internet permission, ASTC.
     - XR settings (by reflection): enable the OpenXR loader for Android, and enable the Meta XR Feature, Meta Quest Support, Hand Tracking Subsystem and Oculus Touch profile.
     - OVRProjectConfig (by reflection): handTrackingSupport = ControllersAndHands, and passthrough supported.
     - URP: HDR off.
     - Then tell the user to run Meta > Tools > Project Setup Tool > Fix All.
   - Menu **"3. Build scene":**
     - Rig: instantiate OVRCameraRig (FindAssets) and set `OVRManager.isInsightPassthroughEnabled = true`.
     - Set any serialized property containing "PassthroughCameraAccess" to true.
     - Add an OVRPassthroughLayer with Underlay.
     - CenterEye camera: clear colour (0,0,0,0) and post-processing off.
     - Add a directional light.
     - Add a SolarpunkAR object with MarkerAnchor, HotspotRegistry, HandInput (trackingSpace = TrackingSpace), FingerInteractor, InfoPanel and AppController (head = CenterEyeAnchor).
     - Build ModelAnchor > ModelScaler > the instance of `Model/Solarpunk_Tower_Quest.glb`, unpacked, with materials remapped to FlatLit from `baseColorFactor` (transparent when alpha < 1).
     - Save `Scenes/SolarpunkAR.unity` and add it to Build Settings.
   - Menu **"4. Build & Run":** `BuildPipeline.BuildPlayer` with AutoRunPlayer to `Builds/SolarpunkAR.apk`.
   - **IPostGenerateGradleAndroidProject:** inject into `src/main/AndroidManifest.xml` the HEADSET_CAMERA, INTERNET and com.oculus.permission.HAND_TRACKING permissions, plus the features oculus.software.handtracking (required=false) and com.oculus.feature.PASSTHROUGH.
3. **Marker sheet:** generate a vector PDF with reportlab:
   - markers drawn from codes.npy, plus a 100 mm check bar;
   - text: "print at 100%, measure the marker, enter the size in MarkerAnchor.board.markerSize".
4. **Copy assets into `Assets/SolarpunkAR/`:**
   - `Model/Solarpunk_Tower_Quest.glb`
   - `Resources/SolarpunkAR/building_info_unity.json` and `knowledge_base.json`
   - the renders, downsized to about 1024 px, into `Resources/SolarpunkAR/Photos/render_*.png` (the names are referenced in knowledge_base.json)
5. **Compile:** fix any compile errors (the code is untested), then test in the Editor (simulated lock plus mouse), then on the Quest 3S.
   - Check the image row orientation (auto-flip exists), the hotspot alignment with the geometry, and the frame rate. If the frame rate is low, default Detail to off and enable fixed foveated rendering.
6. **Optional follow-ups:** VR walkthrough mode with the named views from `building_info.json`, Depth API hand occlusion, and a spatial anchor for persistence.

## User setup steps (for the README)
1. Unity Hub → New project → Unity 6 → **Universal 3D** template.
2. Copy `SolarpunkAR/` into `Assets/`.
3. Run the menus Solarpunk AR 1 → 2 → 3 in order.
4. Run Meta Project Setup Tool > Fix All.
5. Enable Developer Mode on the headset, connect it by USB-C, then run menu 4 (Build & Run).
6. Print the sheet at 100%, put it on a table, and look at it.

## Key API facts verified (Dec 2026)
- **MRUK v209 `Meta.XR.PassthroughCameraAccess`:**
  - Fields: CameraPosition (Left/Right), RequestedResolution.
  - Properties: CurrentResolution, Intrinsics {FocalLength, PrincipalPoint, SensorResolution, LensOffset}, IsPlaying, IsUpdatedThisFrame, Timestamp.
  - Methods: GetColors() → NativeArray<Color32>, GetCameraPose(), ViewportPointToRay(Vector2, Pose?), WorldToViewportPoint.
  - Requirements: Horizon OS v74+; the HEADSET_CAMERA permission must be in the manifest.
- **Meta XR Core / MRUK 209.0** (Nov 2026) install from the Unity registry by name (`com.meta.xr.mrutilitykit`).
- **Docs:**
  - https://developers.meta.com/horizon/documentation/unity/unity-pca-documentation
  - Samples: github.com/oculus-samples/Unity-PassthroughCameraApiSamples

## Research references used in the knowledge base
- **Robotics:**
  - Four Growers GR-200 (Beckhoff 2026): https://www.beckhoff.com/en-au/company/applications-and-references/farm-to-fleet-engineering-the-future-of-robotic-greenhouse-harvesting.html
  - Rail-guided 6-DOF tomato harvester: Agriculture 16(8):847, doi:10.3390/agriculture16080847
  - Droukas 2023: doi:10.1007/s10846-022-01793-z
  - arXiv 2304.09617
  - Flora robotica: arXiv 1709.04291
  - COMPAS FAB
  - FarmBot (FAO)
- **Printed concrete and bioreceptive surfaces:**
  - Buswell 2018: doi:10.1016/j.cemconres.2018.05.006
  - Veeger 2023 (HERON 68(1))
  - Cruz & Beckett 2016
  - Gan 2022 (Biomimetics 7(2):44)
- **Trees as structure:**
  - Ludwig 2012 (Baubotanik)
  - TUM Baubotanik Tower
  - Well & Ludwig 2020: doi:10.1016/j.foar.2019.11.001
  - MycoTree
- **Plants and greenhouses:**
  - Bosco Verticale (Boeri; AIPH; CTBUH 2015)
  - Agrivoltaics: Energy Advances 2025 (d4ya00492b); Sollazzo 2025; Belloni 2024
  - Rooftop greenhouses: Nadal 2017; Muñoz-Liesa; ICTA-ICP
- **ArUco:**
  - Garrido-Jurado 2014: doi:10.1016/j.patcog.2014.01.005
  - Romero-Ramirez 2018: doi:10.1016/j.imavis.2018.05.004
- **Palette:** Luc Schuiten's Strasbourg 2100 panorama (via the Hauser & Wirth page the user supplied).
- **Photos:** Wikimedia Commons files listed in knowledge_base.json. Credits are given there, and licences need checking on each file page before publishing.
