// The printed board: US Letter sheet, 2 columns x 3 rows of DICT_4X4_50 markers, ids 0..5 row-major from the top-left.
// Board frame (metres): origin at the centre of the marker grid (= centre of the sheet), X to the right,
// Z towards the top edge of the sheet, Y out of the paper. In Unity this is a normal left-handed frame
// (X right, Y up, Z forward) when the sheet lies flat on a table with its top edge pointing away from you.
using System;

namespace SolarpunkAR
{
    [Serializable]
    public class BoardLayout
    {
        public int columns = 2;
        public int rows = 3;
        public int firstId = 0;
        /// <summary>Measured black-square side of one marker, in metres. Measure your print and update.</summary>
        public float markerSize = 0.070f;
        public float gap = 0.014f;

        public int Count => columns * rows;
        public float GridWidth => columns * markerSize + (columns - 1) * gap;
        public float GridHeight => rows * markerSize + (rows - 1) * gap;

        public bool Contains(int id) => id >= firstId && id < firstId + Count;

        /// <summary>Board-plane (X, Z) of the marker's canonical corners TL, TR, BR, BL.</summary>
        public void Corners(int id, double[] X, double[] Z, int offset)
        {
            int k = id - firstId, r = k / columns, c = k % columns;
            double x0 = -GridWidth / 2.0 + c * (markerSize + gap);
            double z0 = GridHeight / 2.0 - r * (markerSize + gap);
            double s = markerSize;
            X[offset + 0] = x0;     Z[offset + 0] = z0;
            X[offset + 1] = x0 + s; Z[offset + 1] = z0;
            X[offset + 2] = x0 + s; Z[offset + 2] = z0 - s;
            X[offset + 3] = x0;     Z[offset + 3] = z0 - s;
        }
    }
}
