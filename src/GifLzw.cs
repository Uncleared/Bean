using System;
using System.Collections.Generic;
using System.IO;

namespace Bean
{
    enum GifOptimization { FullDetail, Light, Balanced, Strong, Smallest }

    // GIF dictionary codes are at most 12 bits. Each child extends its parent
    // phrase by a single palette index. The optional colour match reuses an
    // existing phrase when the exact extension is missing.
    sealed class GifLzw
    {
        const int Capacity = 4096;
        readonly Dictionary<int, int> phrases = new Dictionary<int, int>(Capacity);
        readonly int[] firstChild = new int[Capacity], sibling = new int[Capacity];
        readonly byte[] suffix = new byte[Capacity];
        readonly MemoryStream bytes = new MemoryStream();
        int clear, width, next, bits, pending;

        public byte[] Compress(GifPatch patch, int minimumWidth, int tolerance)
        {
            bytes.SetLength(0); pending = bits = 0;
            clear = 1 << minimumWidth;
            Reset(minimumWidth);
            Put(clear);
            int prefix = patch.Indices[0];
            for (int i = 1; i < patch.Indices.Length; i++)
            {
                byte symbol = patch.Indices[i];
                int key = (prefix << 8) | symbol;
                int match;
                if (phrases.TryGetValue(key, out match))
                { prefix = match; continue; }
                if (tolerance > 0 && symbol != patch.TransparentIndex)
                {
                    match = SimilarChild(prefix, symbol, patch, tolerance);
                    if (match != 0) { prefix = match; continue; }
                }

                PutPhrase(prefix);
                if (next < Capacity)
                {
                    phrases.Add(key, next);
                    suffix[next] = symbol;
                    sibling[next] = firstChild[prefix];
                    firstChild[prefix] = next++;
                }
                else { Put(clear); Reset(minimumWidth); }
                prefix = symbol;
            }
            PutPhrase(prefix);
            Put(clear + 1); // end of information
            if (bits > 0) bytes.WriteByte((byte)pending);
            return bytes.ToArray();
        }
        // Random indices can grow the dictionary faster than they reuse it.
        // Clear just before the first width increase to bound the exact bit cost.
        public byte[] LiteralsIfSmaller(byte[] indices, int minimumWidth, byte[] compressed)
        {
            int clearCode = 1 << minimumWidth;
            int run = clearCode - 2;
            int codes = indices.Length + (indices.Length + run - 1) / run + 1;
            int literalBytes = (codes * (minimumWidth + 1) + 7) / 8;
            if (literalBytes >= compressed.Length) return compressed;

            bytes.SetLength(0); pending = bits = 0;
            width = minimumWidth + 1;
            for (int start = 0; start < indices.Length; start += run)
            {
                Put(clearCode);
                int end = Math.Min(start + run, indices.Length);
                for (int i = start; i < end; i++) Put(indices[i]);
            }
            Put(clearCode + 1);
            if (bits > 0) bytes.WriteByte((byte)pending);
            return bytes.ToArray();
        }

        int SimilarChild(int prefix, int symbol, GifPatch patch, int tolerance)
        {
            int rgb = patch.Colors[symbol], best = 0, distance = 10 * tolerance * tolerance + 1;
            for (int child = firstChild[prefix]; child != 0; child = sibling[child])
            {
                int alternative = suffix[child];
                if (alternative == patch.TransparentIndex) continue;
                int other = patch.Colors[alternative];
                int r = (rgb >> 16) - (other >> 16);
                int g = ((rgb >> 8) & 255) - ((other >> 8) & 255);
                int b = (rgb & 255) - (other & 255);
                int error = 3 * r * r + 5 * g * g + 2 * b * b;
                if (error < distance) { distance = error; best = child; }
            }
            return best;
        }
        void Reset(int minimumWidth)
        {
            phrases.Clear(); Array.Clear(firstChild, 0, firstChild.Length);
            next = clear + 2; width = minimumWidth + 1;
        }
        void PutPhrase(int code)
        {
            Put(code);
            // The decoder adds an entry after reading a phrase, one step behind
            // the encoder. Increase width for the following code, including EOF.
            if (width < 12 && next == (1 << width)) width++;
        }
        void Put(int code)
        {
            pending |= code << bits; bits += width;
            while (bits >= 8) { bytes.WriteByte((byte)pending); pending >>= 8; bits -= 8; }
        }
    }
}
