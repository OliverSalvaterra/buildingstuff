// Finds the printed ArUco sheet in the Quest passthrough camera (Meta MRUK PassthroughCameraAccess) and reports
// a stable world pose for it. Detection runs on a worker thread; pose maths runs on the main thread using the
// camera pose cached with each frame, so head motion during processing does not bias the result.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
#if SOLARPUNK_MRUK
using Meta.XR;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace SolarpunkAR
{
    public class MarkerAnchor : MonoBehaviour
    {
        public BoardLayout board = new BoardLayout();
        [Tooltip("Good frames averaged before the model is locked to the sheet.")]
        public int samplesToLock = 15;
        [Tooltip("Max spread of those samples (metres) for the lock to be accepted.")]
        public float maxSpread = 0.008f;
        [Tooltip("Max reprojection error (normalised image units, ~pixels/focal length).")]
        public float maxRms = 0.004f;
        public float detectInterval = 0.08f;

        public event Action<Pose> Locked;
        public string Status { get; private set; } = "Starting camera...";
        public int MarkersSeen { get; private set; }
        public int SampleCount => samples.Count;
        public bool Searching { get; private set; }
        public bool HasLock { get; private set; }
        public Pose LockedPose { get; private set; }

        const string CameraPermission = "horizonos.permission.HEADSET_CAMERA";
        readonly ArucoDetector detector = new ArucoDetector();
        readonly List<Pose> samples = new List<Pose>();
        readonly List<float> sampleTimes = new List<float>();
        Task<List<MarkerDetection>> job;
        Pose jobPose; int jobW, jobH; bool jobFlip;
        bool flipRows = true;          // Unity textures are bottom-up; the detector wants top-down. Auto-corrected below.
        int mirroredStreak;
        float nextDetect;
        byte[] gray = new byte[0];
        Color32[] colors = new Color32[0];

#if SOLARPUNK_MRUK
        PassthroughCameraAccess pca;
#endif

        void Start()
        {
            RequestPermissionThenStart();
            BeginSearch();
        }

        void RequestPermissionThenStart()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(CameraPermission))
            {
                var cb = new PermissionCallbacks();
                cb.PermissionGranted += _ => StartCamera();
                cb.PermissionDenied += _ => Status = "Camera permission denied. Allow it in Settings > Apps > Solarpunk AR > Permissions.";
                cb.PermissionDeniedAndDontAskAgain += _ => Status = "Camera permission denied. Allow it in Settings > Apps > Solarpunk AR > Permissions.";
                Permission.RequestUserPermission(CameraPermission, cb);
                Status = "Waiting for camera permission...";
                return;
            }
#endif
            StartCamera();
        }

        void StartCamera()
        {
#if SOLARPUNK_MRUK
            if (pca != null) return;
            var go = new GameObject("PassthroughCameraAccess");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            pca = go.AddComponent<PassthroughCameraAccess>();
            pca.CameraPosition = PassthroughCameraAccess.CameraPositionType.Left;
            pca.RequestedResolution = new Vector2Int(1280, 960);
            go.SetActive(true);
            Status = "Look at the printed marker sheet";
#else
            Status = "MRUK not installed: run Solarpunk AR > 1. Install packages";
#endif
        }

        public void BeginSearch()
        {
            samples.Clear(); sampleTimes.Clear();
            Searching = true;
            HasLock = false;
#if SOLARPUNK_MRUK
            if (pca != null) pca.enabled = true;
#endif
        }

        public void StopSearch()
        {
            Searching = false;
#if SOLARPUNK_MRUK
            if (pca != null) pca.enabled = false;
#endif
        }

        /// <summary>Lock without the camera (Editor testing).</summary>
        public void ForceLock(Pose p)
        {
            LockedPose = p; HasLock = true; Searching = false;
            Status = "Locked (simulated)";
            if (Locked != null) Locked(p);
        }

#if SOLARPUNK_MRUK
        void Update()
        {
            if (!Searching || pca == null || !pca.enabled) return;
            if (!pca.IsPlaying) { Status = "Starting camera..."; return; }
            if (job != null)
            {
                if (!job.IsCompleted) return;
                List<MarkerDetection> result = null;
                if (job.Status == TaskStatus.RanToCompletion) result = job.Result;
                else if (job.Exception != null) Debug.LogException(job.Exception);
                job = null;
                if (result != null) HandleResult(result);
            }
            if (Time.time < nextDetect || !pca.IsUpdatedThisFrame) return;
            nextDetect = Time.time + detectInterval;

            var res = pca.CurrentResolution;
            int W = res.x, H = res.y;
            if (W <= 0 || H <= 0) return;
            var native = pca.GetColors();
            if (!native.IsCreated || native.Length < W * H) return;
            if (colors.Length != native.Length) colors = new Color32[native.Length];
            native.CopyTo(colors);
            if (gray.Length != W * H) gray = new byte[W * H];
            jobPose = pca.GetCameraPose(); jobW = W; jobH = H; jobFlip = flipRows;
            var cols = colors; var g = gray; bool flip = jobFlip;
            job = Task.Run(() =>
            {
                for (int y = 0; y < H; y++)
                {
                    int src = (flip ? (H - 1 - y) : y) * W, dst = y * W;
                    for (int x = 0; x < W; x++)
                    {
                        var c = cols[src + x];
                        g[dst + x] = (byte)((c.r * 77 + c.g * 150 + c.b * 29) >> 8);
                    }
                }
                return detector.Detect(g, W, H);
            });
        }

        void HandleResult(List<MarkerDetection> dets)
        {
            int normal = 0, mirrored = 0;
            foreach (var d in dets) { if (!board.Contains(d.id)) continue; if (d.mirrored) mirrored++; else normal++; }
            MarkersSeen = normal;
            if (mirrored >= 2 && mirrored > normal)
            {
                if (++mirroredStreak >= 2) { flipRows = !flipRows; mirroredStreak = 0; samples.Clear(); sampleTimes.Clear(); }
                Status = "Adjusting camera orientation...";
                return;
            }
            mirroredStreak = 0;
            if (normal < 2) { Status = normal == 1 ? "Found 1 marker - show more of the sheet" : "Look at the printed marker sheet"; return; }

            int n = normal * 4;
            var X = new double[n]; var Z = new double[n]; var xn = new double[n]; var yn = new double[n];
            int k = 0;
            var inv = Quaternion.Inverse(jobPose.rotation);
            foreach (var d in dets)
            {
                if (d.mirrored || !board.Contains(d.id)) continue;
                board.Corners(d.id, X, Z, k);
                for (int c = 0; c < 4; c++)
                {
                    var vp = new Vector2((float)((d.cx[c] + 0.5) / jobW), (float)(1.0 - (d.cy[c] + 0.5) / jobH));
                    Ray ray = pca.ViewportPointToRay(vp, jobPose);
                    Vector3 dl = inv * ray.direction;
                    if (dl.z <= 1e-4f) return;
                    xn[k + c] = dl.x / dl.z; yn[k + c] = dl.y / dl.z;
                }
                k += 4;
            }
            double[] R, t; double rms;
            if (!PlanarPose.Solve(X, Z, xn, yn, n, out R, out t, out rms)) { Status = "Hold still..."; return; }
            // the printed side must face the camera
            if (R[3] * t[0] + R[4] * t[1] + R[5] * t[2] > 0) { Status = "Hold still..."; return; }
            if (rms > maxRms) { Status = $"Hold still... (fit {rms * 1000:F1})"; return; }

            var colX = new Vector3((float)R[0], (float)R[1], (float)R[2]);
            var colY = new Vector3((float)R[3], (float)R[4], (float)R[5]);
            var colZ = new Vector3((float)R[6], (float)R[7], (float)R[8]);
            var tc = new Vector3((float)t[0], (float)t[1], (float)t[2]);
            var pose = new Pose(jobPose.position + jobPose.rotation * tc, jobPose.rotation * Quaternion.LookRotation(colZ, colY));
            samples.Add(pose); sampleTimes.Add(Time.time);
            while (sampleTimes.Count > 0 && Time.time - sampleTimes[0] > 5f) { sampleTimes.RemoveAt(0); samples.RemoveAt(0); }
            Status = $"Aligning... {samples.Count}/{samplesToLock}  ({normal} markers)";
            if (samples.Count >= samplesToLock) TryLock();
        }

        void TryLock()
        {
            Vector3 mean = Vector3.zero;
            foreach (var s in samples) mean += s.position;
            mean /= samples.Count;
            float spread = 0;
            foreach (var s in samples) spread = Mathf.Max(spread, Vector3.Distance(s.position, mean));
            if (spread > maxSpread) { samples.RemoveAt(0); sampleTimes.RemoveAt(0); Status = "Hold still..."; return; }
            Quaternion q0 = samples[samples.Count - 1].rotation;
            Vector4 acc = Vector4.zero;
            foreach (var s in samples)
            {
                var q = s.rotation;
                if (Quaternion.Dot(q, q0) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                acc += new Vector4(q.x, q.y, q.z, q.w);
            }
            acc.Normalize();
            var avg = new Quaternion(acc.x, acc.y, acc.z, acc.w);
            LockedPose = new Pose(mean, avg);
            HasLock = true;
            StopSearch();
            Status = "Locked";
            if (Locked != null) Locked(LockedPose);
        }
#endif
    }
}
