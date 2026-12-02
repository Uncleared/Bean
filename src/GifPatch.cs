using System;
using System.Collections.Generic;
using System.Drawing;

namespace Bean
{
    // An independent local colour table lets a new scene use a different set
    // of colours. Unchanged pixels inside the rectangle retain their decoded RGB.
    sealed class GifPatch
    {
        public readonly byte[] Indices;
        public readonly List<int> Colors = new List<int>(256);
        public int TransparentIndex = -1;

        GifPatch(int length) { Indices = new byte[length]; }

        public static GifPatch Create(int[] source, bool[] changed, int stride, Rectangle rect, int changedCount, int limit, bool dither, AdaptivePalette palette)
        {
            var patch = new GifPatch(rect.Width * rect.Height);
            bool masked = changedCount < patch.Indices.Length;
            int budget = masked ? limit - 1 : limit;
            var exact = new Dictionary<int, byte>();
            bool fits = true;
            for (int y = 0; y < rect.Height && fits; y++)
            {
                for (int x = 0; x < rect.Width; x++)
                {
                    int pos = (rect.Y + y) * stride + rect.X + x;
                    if (!changed[pos]) continue;
                    int rgb = source[pos];
                    byte index;
                    if (!exact.TryGetValue(rgb, out index))
                    {
                        if (exact.Count == budget) { fits = false; break; }
                        index = (byte)exact.Count;
                        exact.Add(rgb, index); patch.Colors.Add(rgb);
                    }
                    patch.Indices[y * rect.Width + x] = index;
                }
            }
            if (!fits)
            {
                patch.Colors.Clear();
                palette.Build(source, changed, stride, rect, budget, patch.Colors);
                patch.Quantize(source, stride, rect, dither, changed);
            }
            if (masked)
            {
                patch.TransparentIndex = patch.Colors.Count;
                int marker = 0;
                while (patch.Colors.Contains(marker)) marker++;
                patch.Colors.Add(marker);
                for (int y = 0; y < rect.Height; y++)
                    for (int x = 0; x < rect.Width; x++)
                        if (!changed[(rect.Y + y) * stride + rect.X + x])
                            patch.Indices[y * rect.Width + x] = (byte)patch.TransparentIndex;
            }
            return patch;
        }

        struct Error
        {
            public int R, G, B;
            public void Add(int r, int g, int b, int weight) { R += weight * r; G += weight * g; B += weight * b; }
        }
        static int Correct(int channel, int error)
        { return Math.Max(0, Math.Min(255, channel + error / 16)); }

        int Nearest(int r, int g, int b, short[] cache)
        {
            int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
            if (cache[key] != 0) return cache[key] - 1;
            // Search once per occupied RGB bin, using its centre for scan-order stability.
            r = (r & 248) + 4; g = (g & 248) + 4; b = (b & 248) + 4;
            int best = 0, minimum = int.MaxValue;
            for (int i = 0; i < Colors.Count; i++)
            {
                int rgb = Colors[i];
                int dr = r - (rgb >> 16), dg = g - ((rgb >> 8) & 255), db = b - (rgb & 255);
                int distance = 3 * dr * dr + 5 * dg * dg + 2 * db * db;
                if (distance < minimum) { minimum = distance; best = i; }
            }
            cache[key] = (short)(best + 1); return best;
        }

        void Quantize(int[] source, int stride, Rectangle rect, bool dither, bool[] changed)
        {
            var cache = new short[32768];
            var row = new Error[rect.Width + 2]; var next = new Error[row.Length];
            for (int y = 0; y < rect.Height; y++)
            {
                for (int x = 0; x < rect.Width; x++)
                {
                    int pos = (rect.Y + y) * stride + rect.X + x;
                    if (!changed[pos]) continue;
                    int rgb = source[pos], r = rgb >> 16, g = (rgb >> 8) & 255, b = rgb & 255;
                    int n = x + 1;
                    if (dither) { r = Correct(r, row[n].R); g = Correct(g, row[n].G); b = Correct(b, row[n].B); }
                    int index = Nearest(r, g, b, cache);
                    Indices[y * rect.Width + x] = (byte)index;
                    if (!dither) continue;
                    int mapped = Colors[index];
                    r -= mapped >> 16; g -= (mapped >> 8) & 255; b -= mapped & 255;
                    row[n + 1].Add(r, g, b, 7);
                    next[n - 1].Add(r, g, b, 3); next[n].Add(r, g, b, 5); next[n + 1].Add(r, g, b, 1);
                }
                if (dither)
                {
                    var swap = row; row = next; next = swap;
                    Array.Clear(next, 0, next.Length);
                }
            }
        }
    }
}
