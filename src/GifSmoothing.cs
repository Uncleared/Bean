using System;
using System.Drawing;

namespace Bean
{
    // Uniform tiles compress well both spatially and over time. Split detailed tiles
    // down to individual pixels so a high-contrast edge keeps its original position.
    static class GifSmoothing
    {
        public static unsafe void Copy(IntPtr scan, int stride, Size size, int[] result, int tolerance)
        {
            for (int y = 0; y < size.Height; y += 16)
                for (int x = 0; x < size.Width; x += 16)
                    CopyTile((byte*)scan, stride, size, result, x, y, 16, tolerance);
        }

        static unsafe void CopyTile(byte* scan, int stride, Size size, int[] result, int x, int y, int side, int tolerance)
        {
            int right = Math.Min(x + side, size.Width), bottom = Math.Min(y + side, size.Height);
            if (right <= x || bottom <= y) return;
            int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
            int sumR = 0, sumG = 0, sumB = 0;
            for (int j = y; j < bottom; j++)
            {
                int* row = (int*)(scan + j * stride);
                for (int i = x; i < right; i++)
                {
                    int rgb = row[i], r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
                    minR = Math.Min(minR, r); maxR = Math.Max(maxR, r);
                    minG = Math.Min(minG, g); maxG = Math.Max(maxG, g);
                    minB = Math.Min(minB, b); maxB = Math.Max(maxB, b);
                    if (maxR - minR > tolerance || maxG - minG > tolerance || maxB - minB > tolerance)
                    {
                        if (side == 2)
                        {
                            for (int v = y; v < bottom; v++)
                                for (int u = x; u < right; u++)
                                    result[v * size.Width + u] = ((int*)(scan + v * stride))[u] & 0xffffff;
                        }
                        else
                        {
                            int half = side / 2;
                            CopyTile(scan, stride, size, result, x, y, half, tolerance);
                            CopyTile(scan, stride, size, result, x + half, y, half, tolerance);
                            CopyTile(scan, stride, size, result, x, y + half, half, tolerance);
                            CopyTile(scan, stride, size, result, x + half, y + half, half, tolerance);
                        }
                        return;
                    }
                    sumR += r; sumG += g; sumB += b;
                }
            }
            int n = (right - x) * (bottom - y);
            int mean = (((sumR + n / 2) / n) << 16) | (((sumG + n / 2) / n) << 8) | ((sumB + n / 2) / n);
            for (int j = y; j < bottom; j++)
                for (int i = x; i < right; i++) result[j * size.Width + i] = mean;
        }
    }
}
