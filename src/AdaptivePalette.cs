using System;
using System.Collections.Generic;
using System.Drawing;

namespace Bean
{
    // Split the RGB histogram where a split reduces weighted squared colour error most.
    // Bins index the search; palette entries use averages of the original 8-bit channels.
    sealed class AdaptivePalette
    {
        struct Sum
        {
            public int N, R, G, B;
            public void Add(Sum s) { N += s.N; R += s.R; G += s.G; B += s.B; }
            public double Energy()
            { return (3.0 * R * R + 5.0 * G * G + 2.0 * B * B) / N; }
            public int Mean()
            { return (((R + N / 2) / N) << 16) | (((G + N / 2) / N) << 8) | ((B + N / 2) / N); }
        }
        struct Box
        {
            public int Start, End, Shift, Cut;
            public Sum Total;
            public double Gain;
        }

        readonly Sum[] bins = new Sum[32768], slices = new Sum[96];
        readonly int[] keys = new int[32768];
        readonly Box[] boxes = new Box[256];

        public void Build(int[] pixels, bool[] changed, int stride, Rectangle area, int limit, List<int> colors)
        {
            int used = 0;
            for (int y = 0; y < area.Height; y++)
            {
                int end = (y + area.Y) * stride + area.Right;
                for (int pos = end - area.Width; pos < end; pos++)
                {
                    if (!changed[pos]) continue;
                    int rgb = pixels[pos], r = rgb >> 16, g = (rgb >> 8) & 255, b = rgb & 255;
                    int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                    if (bins[key].N++ == 0) keys[used++] = key;
                    bins[key].R += r; bins[key].G += g; bins[key].B += b;
                }
            }
            boxes[0] = Measure(0, used);
            int count = 1;
            while (count < limit)
            {
                int best = 0;
                for (int i = 1; i < count; i++) if (boxes[i].Gain > boxes[best].Gain) best = i;
                Box box = boxes[best];
                if (box.Gain <= 0) break;
                int mid = box.Start;
                for (int i = box.Start; i < box.End; i++)
                {
                    if (((keys[i] >> box.Shift) & 31) > box.Cut) continue;
                    int tmp = keys[mid]; keys[mid++] = keys[i]; keys[i] = tmp;
                }
                boxes[best] = Measure(box.Start, mid);
                boxes[count++] = Measure(mid, box.End);
            }
            for (int i = 0; i < count; i++) colors.Add(boxes[i].Total.Mean());
            for (int i = 0; i < used; i++) bins[keys[i]] = new Sum();
        }

        Box Measure(int start, int end)
        {
            Box box = new Box { Start = start, End = end };
            Array.Clear(slices, 0, slices.Length);
            for (int i = start; i < end; i++)
            {
                int key = keys[i]; Sum v = bins[key];
                slices[key & 31].Add(v); slices[32 + ((key >> 5) & 31)].Add(v); slices[64 + (key >> 10)].Add(v);
                box.Total.Add(v);
            }
            double baseEnergy = box.Total.Energy();
            for (int axis = 0; axis < 3; axis++)
            {
                var left = new Sum();
                for (int cut = 0; cut < 31; cut++)
                {
                    var part = slices[axis * 32 + cut];
                    if (part.N == 0) continue;
                    left.Add(part);
                    var right = new Sum { N = box.Total.N - left.N, R = box.Total.R - left.R,
                        G = box.Total.G - left.G, B = box.Total.B - left.B };
                    if (right.N == 0) break;
                    double gain = left.Energy() + right.Energy() - baseEnergy;
                    if (gain > box.Gain) { box.Gain = gain; box.Shift = axis * 5; box.Cut = cut; }
                }
            }
            return box;
        }
    }
}
