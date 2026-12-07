// Planar board pose from normalised camera coordinates (Unity camera frame: x right, y up, z forward).
// Board points are (X, Z) on the sheet: X to the right, Z towards the top edge; the sheet normal is board +Y.
// Homography (DLT, Hartley-normalised) -> rotation/translation -> Levenberg-Marquardt refinement of reprojection error.
using System;

namespace SolarpunkAR
{
    public static class PlanarPose
    {
        /// <summary>Gaussian elimination with partial pivoting on an n x (n+1) augmented matrix.</summary>
        public static double[] SolveAugmented(double[,] A, int n)
        {
            for (int c = 0; c < n; c++)
            {
                int piv = c; double best = Math.Abs(A[c, c]);
                for (int r = c + 1; r < n; r++) if (Math.Abs(A[r, c]) > best) { best = Math.Abs(A[r, c]); piv = r; }
                if (best < 1e-12) return null;
                if (piv != c)
                    for (int k = c; k <= n; k++) { double t = A[c, k]; A[c, k] = A[piv, k]; A[piv, k] = t; }
                for (int r = c + 1; r < n; r++)
                {
                    double f = A[r, c] / A[c, c];
                    if (f == 0) continue;
                    for (int k = c; k <= n; k++) A[r, k] -= f * A[c, k];
                }
            }
            var x = new double[n];
            for (int r = n - 1; r >= 0; r--)
            {
                double s = A[r, n];
                for (int k = r + 1; k < n; k++) s -= A[r, k] * x[k];
                x[r] = s / A[r, r];
            }
            return x;
        }

        static double[] NormTransform(double[] u, double[] v, int n)
        {
            double mu = 0, mv = 0;
            for (int i = 0; i < n; i++) { mu += u[i]; mv += v[i]; }
            mu /= n; mv /= n;
            double d = 0;
            for (int i = 0; i < n; i++) d += Math.Sqrt((u[i] - mu) * (u[i] - mu) + (v[i] - mv) * (v[i] - mv));
            double s = Math.Sqrt(2) / (d / n + 1e-12);
            return new[] { s, mu, mv };      // x' = s (x - m)
        }

        /// <summary>Homography H (row-major 3x3) with [xn, yn, 1] ~ H [X, Z, 1].</summary>
        public static double[] Homography(double[] X, double[] Z, double[] xn, double[] yn, int n)
        {
            var Tp = NormTransform(X, Z, n); var Tq = NormTransform(xn, yn, n);
            var ATA = new double[8, 9];
            var row = new double[8];
            for (int i = 0; i < n; i++)
            {
                double x = Tp[0] * (X[i] - Tp[1]), y = Tp[0] * (Z[i] - Tp[2]);
                double u = Tq[0] * (xn[i] - Tq[1]), v = Tq[0] * (yn[i] - Tq[2]);
                for (int pass = 0; pass < 2; pass++)
                {
                    double b;
                    if (pass == 0) { row[0] = x; row[1] = y; row[2] = 1; row[3] = 0; row[4] = 0; row[5] = 0; row[6] = -u * x; row[7] = -u * y; b = u; }
                    else { row[0] = 0; row[1] = 0; row[2] = 0; row[3] = x; row[4] = y; row[5] = 1; row[6] = -v * x; row[7] = -v * y; b = v; }
                    for (int a = 0; a < 8; a++)
                    {
                        for (int c = 0; c < 8; c++) ATA[a, c] += row[a] * row[c];
                        ATA[a, 8] += row[a] * b;
                    }
                }
            }
            var h = SolveAugmented(ATA, 8);
            if (h == null) return null;
            // Hn = [h0 h1 h2; h3 h4 h5; h6 h7 1];  H = inv(Tq) * Hn * Tp
            double[] Hn = { h[0], h[1], h[2], h[3], h[4], h[5], h[6], h[7], 1 };
            double sp = Tp[0], px = Tp[1], pz = Tp[2];
            double[] TpM = { sp, 0, -sp * px, 0, sp, -sp * pz, 0, 0, 1 };
            double sq = Tq[0], qx = Tq[1], qy = Tq[2];
            double[] TqInv = { 1 / sq, 0, qx, 0, 1 / sq, qy, 0, 0, 1 };
            return Mul3(TqInv, Mul3(Hn, TpM));
        }

        static double[] Mul3(double[] a, double[] b)
        {
            var r = new double[9];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    r[i * 3 + j] = a[i * 3] * b[j] + a[i * 3 + 1] * b[3 + j] + a[i * 3 + 2] * b[6 + j];
            return r;
        }

        /// <summary>R is column-major: R[0..2] = board X axis, R[3..5] = board Y (normal), R[6..8] = board Z, all in camera coords.</summary>
        public static bool FromHomography(double[] Hm, out double[] R, out double[] t)
        {
            R = new double[9]; t = new double[3];
            double h1x = Hm[0], h1y = Hm[3], h1z = Hm[6];
            double h2x = Hm[1], h2y = Hm[4], h2z = Hm[7];
            double h3x = Hm[2], h3y = Hm[5], h3z = Hm[8];
            double n1 = Math.Sqrt(h1x * h1x + h1y * h1y + h1z * h1z), n2 = Math.Sqrt(h2x * h2x + h2y * h2y + h2z * h2z);
            if (n1 < 1e-12 || n2 < 1e-12) return false;
            double lam = 2.0 / (n1 + n2);
            if (h3z * lam < 0) lam = -lam;
            t[0] = h3x * lam; t[1] = h3y * lam; t[2] = h3z * lam;
            double xx = h1x * lam, xy = h1y * lam, xz = h1z * lam;
            double nx = Math.Sqrt(xx * xx + xy * xy + xz * xz); xx /= nx; xy /= nx; xz /= nx;
            double zx = h2x * lam, zy = h2y * lam, zz = h2z * lam;
            double d = zx * xx + zy * xy + zz * xz; zx -= d * xx; zy -= d * xy; zz -= d * xz;
            double nz = Math.Sqrt(zx * zx + zy * zy + zz * zz); zx /= nz; zy /= nz; zz /= nz;
            // y = z cross x
            double yx = zy * xz - zz * xy, yy = zz * xx - zx * xz, yz = zx * xy - zy * xx;
            R[0] = xx; R[1] = xy; R[2] = xz; R[3] = yx; R[4] = yy; R[5] = yz; R[6] = zx; R[7] = zy; R[8] = zz;
            return true;
        }

        static void Project(double[] R, double[] t, double X, double Z, out double u, out double v)
        {
            double cx = R[0] * X + R[6] * Z + t[0], cy = R[1] * X + R[7] * Z + t[1], cz = R[2] * X + R[8] * Z + t[2];
            u = cx / cz; v = cy / cz;
        }

        static double[] Rodrigues(double wx, double wy, double wz)
        {
            double th = Math.Sqrt(wx * wx + wy * wy + wz * wz);
            if (th < 1e-15) return new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
            double kx = wx / th, ky = wy / th, kz = wz / th, s = Math.Sin(th), c = 1 - Math.Cos(th);
            // row-major rotation matrix
            return new[]
            {
                1 + c * (-kz * kz - ky * ky), -s * kz + c * kx * ky, s * ky + c * kx * kz,
                s * kz + c * kx * ky, 1 + c * (-kz * kz - kx * kx), -s * kx + c * ky * kz,
                -s * ky + c * kx * kz, s * kx + c * ky * kz, 1 + c * (-ky * ky - kx * kx)
            };
        }

        static double[] RotateCols(double[] M, double[] Rc)
        {   // Rc column-major (3 columns); returns M * Rc in column-major
            var o = new double[9];
            for (int col = 0; col < 3; col++)
                for (int i = 0; i < 3; i++)
                    o[col * 3 + i] = M[i * 3] * Rc[col * 3] + M[i * 3 + 1] * Rc[col * 3 + 1] + M[i * 3 + 2] * Rc[col * 3 + 2];
            return o;
        }

        static double Residuals(double[] R, double[] t, double[] X, double[] Z, double[] xn, double[] yn, int n, double[] res)
        {
            double e = 0;
            for (int i = 0; i < n; i++)
            {
                double u, v; Project(R, t, X[i], Z[i], out u, out v);
                res[2 * i] = u - xn[i]; res[2 * i + 1] = v - yn[i];
                e += res[2 * i] * res[2 * i] + res[2 * i + 1] * res[2 * i + 1];
            }
            return e;
        }

        /// <summary>Levenberg-Marquardt on 6 parameters (rotation increment, translation). Returns RMS in normalised units.</summary>
        public static double Refine(double[] R, double[] t, double[] X, double[] Z, double[] xn, double[] yn, int n, int iters = 12)
        {
            int m = 2 * n;
            var r = new double[m]; var r2 = new double[m]; var J = new double[m, 6];
            double e = Residuals(R, t, X, Z, xn, yn, n, r);
            double lam = 1e-3, eps = 1e-6;
            for (int it = 0; it < iters; it++)
            {
                for (int k = 0; k < 6; k++)
                {
                    double[] Rk = R, tk = (double[])t.Clone();
                    if (k < 3) Rk = RotateCols(Rodrigues(k == 0 ? eps : 0, k == 1 ? eps : 0, k == 2 ? eps : 0), R);
                    else tk[k - 3] += eps;
                    Residuals(Rk, tk, X, Z, xn, yn, n, r2);
                    for (int i = 0; i < m; i++) J[i, k] = (r2[i] - r[i]) / eps;
                }
                var A = new double[6, 6]; var g = new double[6];
                for (int a = 0; a < 6; a++)
                {
                    for (int b = 0; b < 6; b++) { double s = 0; for (int i = 0; i < m; i++) s += J[i, a] * J[i, b]; A[a, b] = s; }
                    double sg = 0; for (int i = 0; i < m; i++) sg += J[i, a] * r[i]; g[a] = sg;
                }
                bool improved = false;
                while (!improved)
                {
                    var Aug = new double[6, 7];
                    for (int a = 0; a < 6; a++)
                    {
                        for (int b = 0; b < 6; b++) Aug[a, b] = A[a, b] + (a == b ? lam * (A[a, a] + 1e-12) : 0);
                        Aug[a, 6] = -g[a];
                    }
                    var dx = SolveAugmented(Aug, 6);
                    if (dx == null) return Math.Sqrt(e / n);
                    var Rn = RotateCols(Rodrigues(dx[0], dx[1], dx[2]), R);
                    var tn = new[] { t[0] + dx[3], t[1] + dx[4], t[2] + dx[5] };
                    double en = Residuals(Rn, tn, X, Z, xn, yn, n, r2);
                    if (en < e)
                    {
                        Array.Copy(Rn, R, 9); Array.Copy(tn, t, 3); Array.Copy(r2, r, m); e = en;
                        lam = Math.Max(lam * 0.3, 1e-7); improved = true;
                    }
                    else
                    {
                        lam *= 10;
                        if (lam > 1e6) return Math.Sqrt(e / n);
                    }
                }
            }
            return Math.Sqrt(e / n);
        }

        /// <summary>Full solve. Returns false if degenerate. rms in normalised image units (~pixels / focal length).</summary>
        public static bool Solve(double[] X, double[] Z, double[] xn, double[] yn, int n, out double[] R, out double[] t, out double rms)
        {
            R = null; t = null; rms = double.MaxValue;
            if (n < 4) return false;
            var Hm = Homography(X, Z, xn, yn, n);
            if (Hm == null) return false;
            if (!FromHomography(Hm, out R, out t)) return false;
            rms = Refine(R, t, X, Z, xn, yn, n);
            return t[2] > 0;
        }
    }
}
