using System;
using System.Drawing;

namespace Bean
{
    static class GifSmoothing
    {
        // A symmetric, pixel-centred filter preserves a linear gradient. Reject
        // high-contrast neighbours so thin lettering and outlines stay distinct.
        public static unsafe void Copy(IntPtr scan, int stride, Size size, int[] result, int tolerance)
        {
            for (int y = 0; y < size.Height; y++)
            {
                int* row = (int*)((byte*)scan + y * stride);
                int* above = y == 0 ? row : (int*)((byte*)row - stride);
                int* below = y + 1 == size.Height ? row : (int*)((byte*)row + stride);
                for (int x = 0; x < size.Width; x++)
                {
                    int center = row[x] & 0xffffff;
                    int left = Neighbour(center, row[Math.Max(0, x - 1)], tolerance);
                    int right = Neighbour(center, row[Math.Min(size.Width - 1, x + 1)], tolerance);
                    int up = Neighbour(center, above[x], tolerance);
                    int down = Neighbour(center, below[x], tolerance);
                    // Sum red and blue in separate 16-bit lanes, and green on its own.
                    int rb = 4 * (center & 0xff00ff) + (left & 0xff00ff) + (right & 0xff00ff)
                        + (up & 0xff00ff) + (down & 0xff00ff) + 0x040004;
                    int g = 4 * (center & 0xff00) + (left & 0xff00) + (right & 0xff00)
                        + (up & 0xff00) + (down & 0xff00) + 0x0400;
                    result[y * size.Width + x] = ((rb >> 3) & 0xff00ff) | ((g >> 3) & 0xff00);
                }
            }
        }

        static int Neighbour(int center, int other, int tolerance)
        {
            other &= 0xffffff;
            if (Math.Abs((center >> 16) - (other >> 16)) > tolerance ||
                Math.Abs(((center >> 8) & 255) - ((other >> 8) & 255)) > tolerance ||
                Math.Abs((center & 255) - (other & 255)) > tolerance) return center;
            return other;
        }
    }
}
