// Self-contained ArUco (DICT_4X4_50) detector: adaptive threshold -> connected components -> convex hull ->
// quad fit -> edge-line corner refinement -> perspective bit sampling -> dictionary decode.
// Pure C#, no Unity calls, so it can run on a worker thread. Image coordinates: x right, y down, pixel centres at integers.
using System;
using System.Collections.Generic;

namespace SolarpunkAR
{
    public struct MarkerDetection
    {
        public int id;
        /// <summary>Canonical corners TL, TR, BR, BL of the printed marker, in pixels (y down).</summary>
        public double[] cx, cy;
        public bool mirrored;
        public int hamming;
    }

    public class ArucoDetector
    {
        public int ThresholdC = 7;          // dark if pixel < local mean - C
        public int MinComponentPixels = 120;
        public double MaxComponentFraction = 0.3;

        int[] integral = new int[0];
        int[] labels = new int[0];
        byte[] binary = new byte[0];
        int[] parent = new int[1 << 16];

        public List<MarkerDetection> Detect(byte[] g, int W, int H)
        {
            var results = new List<MarkerDetection>();
            int N = W * H;
            if (binary.Length < N) { binary = new byte[N]; labels = new int[N]; }
            if (integral.Length < (W + 1) * (H + 1)) integral = new int[(W + 1) * (H + 1)];

            // ---- integral image + adaptive threshold
            int W1 = W + 1;
            for (int x = 0; x <= W; x++) integral[x] = 0;
            for (int y = 0; y < H; y++)
            {
                int rowSum = 0, o = (y + 1) * W1, po = y * W1, go = y * W;
                integral[o] = 0;
                for (int x = 0; x < W; x++)
                {
                    rowSum += g[go + x];
                    integral[o + x + 1] = integral[po + x + 1] + rowSum;
                }
            }
            int win = Math.Max(7, (W / 40) | 1), r = win / 2;
            for (int y = 0; y < H; y++)
            {
                int y0 = Math.Max(0, y - r), y1 = Math.Min(H, y + r + 1);
                for (int x = 0; x < W; x++)
                {
                    int x0 = Math.Max(0, x - r), x1 = Math.Min(W, x + r + 1);
                    int area = (y1 - y0) * (x1 - x0);
                    int s = integral[y1 * W1 + x1] - integral[y0 * W1 + x1] - integral[y1 * W1 + x0] + integral[y0 * W1 + x0];
                    binary[y * W + x] = (byte)((long)g[y * W + x] * area < (long)s - (long)ThresholdC * area ? 1 : 0);
                }
            }

            // ---- two-pass union-find labelling (4-connectivity)
            int next = 1; parent[0] = 0;
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (binary[i] == 0) { labels[i] = 0; continue; }
                    int left = x > 0 ? labels[i - 1] : 0;
                    int up = y > 0 ? labels[i - W] : 0;
                    if (left == 0 && up == 0)
                    {
                        if (next >= parent.Length) Array.Resize(ref parent, parent.Length * 2);
                        parent[next] = next; labels[i] = next; next++;
                    }
                    else if (left != 0 && up != 0)
                    {
                        int a = Find(left), b = Find(up);
                        if (a != b) { if (a < b) parent[b] = a; else parent[a] = b; }
                        labels[i] = Math.Min(a, b);
                    }
                    else labels[i] = left != 0 ? left : up;
                }
            }
            int[] count = new int[next], minX = new int[next], maxX = new int[next], minY = new int[next], maxY = new int[next];
            for (int k = 0; k < next; k++) { minX[k] = int.MaxValue; minY[k] = int.MaxValue; maxX[k] = -1; maxY[k] = -1; }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (labels[i] == 0) continue;
                    int L = Find(labels[i]); labels[i] = L;
                    count[L]++;
                    if (x < minX[L]) minX[L] = x; if (x > maxX[L]) maxX[L] = x;
                    if (y < minY[L]) minY[L] = y; if (y > maxY[L]) maxY[L] = y;
                }

            // ---- candidates
            int maxPix = (int)(MaxComponentFraction * N);
            var bx = new List<double>(); var by = new List<double>();
            for (int L = 1; L < next; L++)
            {
                if (count[L] < MinComponentPixels || count[L] > maxPix) continue;
                int bw = maxX[L] - minX[L] + 1, bh = maxY[L] - minY[L] + 1;
                if (bw < 12 || bh < 12 || bw > 4 * bh || bh > 4 * bw) continue;
                bx.Clear(); by.Clear();
                for (int y = minY[L]; y <= maxY[L]; y++)
                    for (int x = minX[L]; x <= maxX[L]; x++)
                    {
                        int i = y * W + x;
                        if (labels[i] != L) continue;
                        bool edge = x == 0 || y == 0 || x == W - 1 || y == H - 1 ||
                                    labels[i - 1] != L || labels[i + 1] != L || labels[i - W] != L || labels[i + W] != L;
                        if (edge) { bx.Add(x); by.Add(y); }
                    }
                if (bx.Count < 16) continue;
                var hull = ConvexHull(bx, by);
                if (hull.Count < 4) continue;
                double[] qx, qy;
                if (!QuadFromHull(hull, bx, by, out qx, out qy)) continue;
                double minSide = double.MaxValue;
                for (int k = 0; k < 4; k++) minSide = Math.Min(minSide, Dist(qx[k], qy[k], qx[(k + 1) % 4], qy[(k + 1) % 4]));
                if (minSide < 10) continue;
                if (!HullFits(hull, bx, by, qx, qy, Math.Max(1.5, 0.05 * Math.Sqrt(bw * bh)))) continue;
                RefineCorners(qx, qy, bx, by);
                MarkerDetection det;
                if (Sample(g, W, H, qx, qy, out det)) results.Add(det);
            }
            return results;
        }

        int Find(int a)
        {
            while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; }
            return a;
        }

        static double Dist(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

        static List<int> ConvexHull(List<double> xs, List<double> ys)
        {
            int n = xs.Count;
            var idx = new int[n];
            for (int i = 0; i < n; i++) idx[i] = i;
            Array.Sort(idx, (a, b) => xs[a] != xs[b] ? xs[a].CompareTo(xs[b]) : ys[a].CompareTo(ys[b]));
            var h = new List<int>();
            Func<int, int, int, double> cross = (o, a, b) => (xs[a] - xs[o]) * (ys[b] - ys[o]) - (ys[a] - ys[o]) * (xs[b] - xs[o]);
            for (int k = 0; k < n; k++)
            {
                int p = idx[k];
                while (h.Count >= 2 && cross(h[h.Count - 2], h[h.Count - 1], p) <= 0) h.RemoveAt(h.Count - 1);
                h.Add(p);
            }
            int lower = h.Count + 1;
            for (int k = n - 2; k >= 0; k--)
            {
                int p = idx[k];
                while (h.Count >= lower && cross(h[h.Count - 2], h[h.Count - 1], p) <= 0) h.RemoveAt(h.Count - 1);
                h.Add(p);
            }
            if (h.Count > 1) h.RemoveAt(h.Count - 1);
            return h;
        }

        static bool QuadFromHull(List<int> hull, List<double> xs, List<double> ys, out double[] qx, out double[] qy)
        {
            qx = new double[4]; qy = new double[4];
            double cx = 0, cy = 0;
            foreach (int i in hull) { cx += xs[i]; cy += ys[i]; }
            cx /= hull.Count; cy /= hull.Count;
            int i0 = hull[0]; double best = -1;
            foreach (int i in hull) { double d = (xs[i] - cx) * (xs[i] - cx) + (ys[i] - cy) * (ys[i] - cy); if (d > best) { best = d; i0 = i; } }
            int i2 = i0; best = -1;
            foreach (int i in hull) { double d = (xs[i] - xs[i0]) * (xs[i] - xs[i0]) + (ys[i] - ys[i0]) * (ys[i] - ys[i0]); if (d > best) { best = d; i2 = i; } }
            double dx = xs[i2] - xs[i0], dy = ys[i2] - ys[i0], len = Math.Sqrt(dx * dx + dy * dy) + 1e-9;
            double nx = -dy / len, ny = dx / len;
            int i1 = i0, i3 = i0; double smax = double.MinValue, smin = double.MaxValue;
            foreach (int i in hull)
            {
                double s = (xs[i] - xs[i0]) * nx + (ys[i] - ys[i0]) * ny;
                if (s > smax) { smax = s; i1 = i; }
                if (s < smin) { smin = s; i3 = i; }
            }
            if (smax < 3 || -smin < 3) return false;
            qx[0] = xs[i0]; qy[0] = ys[i0]; qx[1] = xs[i1]; qy[1] = ys[i1];
            qx[2] = xs[i2]; qy[2] = ys[i2]; qx[3] = xs[i3]; qy[3] = ys[i3];
            double area = 0;
            for (int k = 0; k < 4; k++) area += qx[k] * qy[(k + 1) % 4] - qx[(k + 1) % 4] * qy[k];
            if (area < 0)
            {   // make the order clockwise on screen (y down): swap 1 and 3
                double t = qx[1]; qx[1] = qx[3]; qx[3] = t; t = qy[1]; qy[1] = qy[3]; qy[3] = t;
            }
            return true;
        }

        static double DistToSegment(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, L2 = dx * dx + dy * dy;
            double t = L2 > 0 ? ((px - ax) * dx + (py - ay) * dy) / L2 : 0;
            t = Math.Max(0, Math.Min(1, t));
            return Dist(px, py, ax + t * dx, ay + t * dy);
        }

        static bool HullFits(List<int> hull, List<double> xs, List<double> ys, double[] qx, double[] qy, double tol)
        {
            var d = new double[hull.Count];
            for (int h = 0; h < hull.Count; h++)
            {
                int i = hull[h]; double m = double.MaxValue;
                for (int k = 0; k < 4; k++) m = Math.Min(m, DistToSegment(xs[i], ys[i], qx[k], qy[k], qx[(k + 1) % 4], qy[(k + 1) % 4]));
                d[h] = m;
            }
            Array.Sort(d);
            return d[(int)(0.9 * (d.Length - 1))] <= tol;
        }

        /// <summary>Fit a line to the boundary pixels along each edge, shift it half a pixel outwards, intersect neighbours.</summary>
        static void RefineCorners(double[] qx, double[] qy, List<double> xs, List<double> ys)
        {
            double ccx = (qx[0] + qx[1] + qx[2] + qx[3]) / 4, ccy = (qy[0] + qy[1] + qy[2] + qy[3]) / 4;
            var lmx = new double[4]; var lmy = new double[4]; var ldx = new double[4]; var ldy = new double[4];
            for (int k = 0; k < 4; k++)
            {
                double ax = qx[k], ay = qy[k], bx = qx[(k + 1) % 4], by = qy[(k + 1) % 4];
                double ex = bx - ax, ey = by - ay, L = Math.Sqrt(ex * ex + ey * ey);
                double ux = ex / L, uy = ey / L, nx = -uy, ny = ux;
                double sx = 0, sy = 0; int n = 0;
                var px = new List<double>(); var py = new List<double>();
                for (int i = 0; i < xs.Count; i++)
                {
                    double rx = xs[i] - ax, ry = ys[i] - ay;
                    double t = (rx * ux + ry * uy) / L, dist = rx * nx + ry * ny;
                    if (t > 0.12 && t < 0.88 && Math.Abs(dist) < 2.5) { px.Add(xs[i]); py.Add(ys[i]); sx += xs[i]; sy += ys[i]; n++; }
                }
                if (n < 6) return;
                double mx = sx / n, my = sy / n, sxx = 0, sxy = 0, syy = 0;
                for (int i = 0; i < n; i++) { double a = px[i] - mx, b = py[i] - my; sxx += a * a; sxy += a * b; syy += b * b; }
                double th = 0.5 * Math.Atan2(2 * sxy, sxx - syy);
                double dx = Math.Cos(th), dy = Math.Sin(th);
                double onx = -dy, ony = dx;
                if ((mx - ccx) * onx + (my - ccy) * ony < 0) { onx = -onx; ony = -ony; }
                lmx[k] = mx + onx * 0.5; lmy[k] = my + ony * 0.5; ldx[k] = dx; ldy[k] = dy;
            }
            var ox = new double[4]; var oy = new double[4];
            for (int k = 0; k < 4; k++)
            {
                int a = (k + 3) % 4, b = k;
                double det = ldx[a] * (-ldy[b]) - (-ldx[b]) * ldy[a];
                if (Math.Abs(det) < 1e-6) return;
                double rx = lmx[b] - lmx[a], ry = lmy[b] - lmy[a];
                double t = (rx * (-ldy[b]) - (-ldx[b]) * ry) / det;
                ox[k] = lmx[a] + ldx[a] * t; oy[k] = lmy[a] + ldy[a] * t;
                if (Dist(ox[k], oy[k], qx[k], qy[k]) > 4.0) return;
            }
            for (int k = 0; k < 4; k++) { qx[k] = ox[k]; qy[k] = oy[k]; }
        }

        /// <summary>Homography mapping the unit grid (0..6, 0..6) onto the quad.</summary>
        static double[] Homography4(double[] qx, double[] qy)
        {
            double[] sx = { 0, 6, 6, 0 }, sy = { 0, 0, 6, 6 };
            var A = new double[8, 9];
            for (int k = 0; k < 4; k++)
            {
                double x = sx[k], y = sy[k], u = qx[k], v = qy[k];
                int r0 = 2 * k, r1 = 2 * k + 1;
                A[r0, 0] = x; A[r0, 1] = y; A[r0, 2] = 1; A[r0, 6] = -u * x; A[r0, 7] = -u * y; A[r0, 8] = u;
                A[r1, 3] = x; A[r1, 4] = y; A[r1, 5] = 1; A[r1, 6] = -v * x; A[r1, 7] = -v * y; A[r1, 8] = v;
            }
            var h = PlanarPose.SolveAugmented(A, 8);
            if (h == null) return null;
            return new[] { h[0], h[1], h[2], h[3], h[4], h[5], h[6], h[7], 1.0 };
        }

        static double Bilinear(byte[] g, int W, int H, double x, double y)
        {
            if (x < 0) x = 0; if (y < 0) y = 0;
            if (x > W - 1.001) x = W - 1.001; if (y > H - 1.001) y = H - 1.001;
            int x0 = (int)x, y0 = (int)y; double fx = x - x0, fy = y - y0;
            int i = y0 * W + x0;
            return g[i] * (1 - fx) * (1 - fy) + g[i + 1] * fx * (1 - fy) + g[i + W] * (1 - fx) * fy + g[i + W + 1] * fx * fy;
        }

        static bool Sample(byte[] g, int W, int H, double[] qx, double[] qy, out MarkerDetection det)
        {
            det = default;
            var Hm = Homography4(qx, qy);
            if (Hm == null) return false;
            var vals = new double[36];
            double lo = 1e9, hi = -1e9;
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < 6; c++)
                {
                    double acc = 0;
                    for (int sy = -1; sy <= 1; sy++)
                        for (int sx = -1; sx <= 1; sx++)
                        {
                            double X = c + 0.5 + 0.25 * sx, Y = r + 0.5 + 0.25 * sy;
                            double w = Hm[6] * X + Hm[7] * Y + Hm[8];
                            double u = (Hm[0] * X + Hm[1] * Y + Hm[2]) / w, v = (Hm[3] * X + Hm[4] * Y + Hm[5]) / w;
                            acc += Bilinear(g, W, H, u, v);
                        }
                    double m = acc / 9.0;
                    vals[r * 6 + c] = m;
                    if (m < lo) lo = m; if (m > hi) hi = m;
                }
            if (hi - lo < 25) return false;
            double th = (lo + hi) / 2;
            int whiteBorder = 0;
            for (int k = 0; k < 6; k++)
            {
                if (vals[k] > th) whiteBorder++;
                if (vals[30 + k] > th) whiteBorder++;
            }
            for (int k = 1; k < 5; k++)
            {
                if (vals[k * 6] > th) whiteBorder++;
                if (vals[k * 6 + 5] > th) whiteBorder++;
            }
            if (whiteBorder > 1) return false;
            int code = 0;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    code = (code << 1) | (vals[(r + 1) * 6 + c + 1] > th ? 1 : 0);
            int id, rot, hd; bool mirrored = false;
            if (!ArucoDictionary.TryDecode(code, out id, out rot, out hd))
            {
                if (!ArucoDictionary.TryDecode(ArucoDictionary.FlipRows(code), out id, out rot, out hd)) return false;
                mirrored = true;
            }
            det.id = id; det.mirrored = mirrored; det.hamming = hd;
            det.cx = new double[4]; det.cy = new double[4];
            for (int k = 0; k < 4; k++)
            {
                int src = ((k - rot) % 4 + 4) % 4;
                det.cx[k] = qx[src]; det.cy[k] = qy[src];
            }
            return true;
        }
    }
}
