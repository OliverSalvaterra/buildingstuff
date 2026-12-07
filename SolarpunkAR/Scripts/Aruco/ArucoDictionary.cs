// ArUco DICT_4X4_50, extracted from OpenCV (cv2.aruco.DICT_4X4_50). Bits are the inner 4x4 cells,
// row-major from the top-left, most significant bit first, 1 = white. Max correctable bits = 1.
namespace SolarpunkAR
{
    public static class ArucoDictionary
    {
        public static readonly int[] Codes =
        {
            46386, 3994, 13101, 39238, 21662, 31181, 40494, 50418, 65242, 53078,
            63889, 4519, 3767, 10767, 9393, 9790, 18021, 26112, 27742, 30383,
            34443, 45099, 52437, 56706, 65095, 38001, 44260, 42324, 8483, 13423,
            17429, 22450, 40655, 61643, 2222, 2345, 6261, 1279, 3574, 7258,
            5912, 10792, 12940, 14514, 9448, 12011, 11583, 19300, 20526, 20499
        };

        /// <summary>Rotate a 4x4 bit grid 90 degrees clockwise: new[r][c] = old[3-c][r].</summary>
        public static int Rotate90(int code)
        {
            int outc = 0;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                {
                    int b = (code >> (15 - (4 * (3 - c) + r))) & 1;
                    outc = (outc << 1) | b;
                }
            return outc;
        }

        /// <summary>Mirror rows (r -> 3-r). Used to recognise a vertically flipped camera image.</summary>
        public static int FlipRows(int code)
        {
            int outc = 0;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    outc = (outc << 1) | ((code >> (15 - (4 * (3 - r) + c))) & 1);
            return outc;
        }

        static int PopCount(int x)
        {
            int n = 0;
            while (x != 0) { x &= x - 1; n++; }
            return n;
        }

        /// <summary>Find the marker id. rot = clockwise quarter turns applied to the sampled grid to reach the canonical marker.</summary>
        public static bool TryDecode(int code, out int id, out int rot, out int hamming)
        {
            id = -1; rot = 0; hamming = 99;
            int c = code;
            for (int r = 0; r < 4; r++)
            {
                for (int i = 0; i < Codes.Length; i++)
                {
                    int hd = PopCount(c ^ Codes[i]);
                    if (hd <= 1 && hd < hamming) { hamming = hd; id = i; rot = r; }
                }
                c = Rotate90(c);
            }
            return id >= 0;
        }
    }
}
