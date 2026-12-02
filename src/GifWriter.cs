using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace Bean
{
    sealed class GifWriter : IFrames
    {
        readonly BinaryWriter file;
        readonly Size size;
        readonly int[] pixels, smoothed;
        readonly bool[] changed;
        readonly int colorLimit;
        readonly bool dither;
        readonly GifLzw lzw = new GifLzw();
        readonly int motionTolerance, paletteTolerance, smoothingTolerance;
        readonly AdaptivePalette palette = new AdaptivePalette();
        long priorDelayOffset = -1;
        int priorDelay;

        public GifWriter(string path, Size size, int colorLimit = 256, bool dither = true, GifOptimization optimization = GifOptimization.FullDetail)
        {
            if (colorLimit != 64 && colorLimit != 128 && colorLimit != 256) throw new ArgumentOutOfRangeException("colorLimit");
            this.size = size; this.colorLimit = colorLimit; this.dither = dither;
            switch (optimization)
            {
                case GifOptimization.Light: motionTolerance = 2; paletteTolerance = 5; break;
                case GifOptimization.Balanced: motionTolerance = 3; paletteTolerance = 6; break;
                case GifOptimization.Strong: motionTolerance = 5; paletteTolerance = 9; smoothingTolerance = 24; break;
                case GifOptimization.Smallest:
                    motionTolerance = 8; paletteTolerance = 13; smoothingTolerance = 40; break;
                case GifOptimization.FullDetail: break;
                default: throw new ArgumentOutOfRangeException("optimization");
            }
            pixels = new int[size.Width * size.Height]; changed = new bool[pixels.Length];
            if (smoothingTolerance > 0) smoothed = new int[pixels.Length];
            file = new BinaryWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), Encoding.ASCII);
            try
            {
                file.Write(Encoding.ASCII.GetBytes("GIF89a"));
                file.Write((ushort)size.Width); file.Write((ushort)size.Height);
                // Minimal global table; colour images carry their own optimized tables.
                file.Write(new byte[] { 0xf0, 0, 0, 0, 0, 0, 255, 255, 255 });
                file.Write(new byte[] { 0x21, 0xff, 11 });
                file.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                file.Write(new byte[] { 3, 1, 0, 0, 0 });
            }
            catch { file.Dispose(); throw; }
        }

        bool Changed(int oldRgb, int rgb)
        {
            if (oldRgb == rgb) return false;
            if (motionTolerance == 0) return true;
            return Math.Abs((oldRgb >> 16) - (rgb >> 16)) > motionTolerance ||
                   Math.Abs(((oldRgb >> 8) & 255) - ((rgb >> 8) & 255)) > motionTolerance ||
                   Math.Abs((oldRgb & 255) - (rgb & 255)) > motionTolerance;
        }

        unsafe Rectangle ReadChanges(Bitmap frame, out int count)
        {
            bool first = priorDelayOffset < 0;
            int left = size.Width, top = size.Height, right = -1, bottom = -1;
            count = 0;
            var bits = frame.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                if (smoothed != null) GifSmoothing.Copy(bits.Scan0, bits.Stride, size, smoothed, smoothingTolerance);
                for (int y = 0; y < size.Height; y++)
                {
                    int* row = (int*)((byte*)bits.Scan0 + y * bits.Stride);
                    for (int x = 0; x < size.Width; x++)
                    {
                        int pos = y * size.Width + x, rgb = smoothed == null ? row[x] & 0xffffff : smoothed[pos];
                        // Keep the last accepted source value so slow fades accumulate.
                        changed[pos] = first || Changed(pixels[pos], rgb);
                        if (!changed[pos]) continue;
                        pixels[pos] = rgb; count++;
                        left = Math.Min(left, x); right = Math.Max(right, x);
                        top = Math.Min(top, y); bottom = y;
                    }
                }
            }
            finally { frame.UnlockBits(bits); }
            return count == 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        unsafe void FillOpaquePatch(Bitmap frame, Rectangle rect)
        {
            var bits = frame.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < rect.Height; y++)
                {
                    int* row = (int*)((byte*)bits.Scan0 + y * bits.Stride);
                    int pos = (rect.Y + y) * size.Width + rect.X;
                    for (int x = 0; x < rect.Width; x++, pos++)
                    {
                        pixels[pos] = smoothed == null ? row[x] & 0xffffff : smoothed[pos];
                        changed[pos] = true;
                    }
                }
            }
            finally { frame.UnlockBits(bits); }
        }

        public void Write(Bitmap frame, long time, long duration)
        {
            long delay = Math.Max(1, (time + duration + 50000) / 100000 - (time + 50000) / 100000);
            int count;
            Rectangle rect = ReadChanges(frame, out count);
            if (count == 0)
            {
                int extra = (int)Math.Min(65535 - priorDelay, delay);
                long end = file.BaseStream.Position;
                file.BaseStream.Position = priorDelayOffset;
                file.Write((ushort)(priorDelay += extra)); file.BaseStream.Position = end;
                delay -= extra;
            }
            else
            {
                int area = rect.Width * rect.Height;
                // In busy scenes a speckled transparency mask costs bits and consumes
                // a palette entry. A dense opaque rectangle can keep all 256 colours.
                if (paletteTolerance > 0 && count < area && count * (smoothed == null ? 4 : 2) >= area)
                {
                    FillOpaquePatch(frame, rect);
                    count = area;
                }
                var patch = GifPatch.Create(pixels, changed, size.Width, rect, count, colorLimit, dither, palette);
                WritePatch(rect, patch, (int)Math.Min(delay, 65535));
                delay -= priorDelay;
            }
            while (delay > 0)
            {
                WriteControl((int)Math.Min(delay, 65535), 0);
                // One transparent pixel extends a hold beyond the 16-bit GIF delay.
                file.Write(new byte[] { 0x2c, 0,0, 0,0, 1,0, 1,0, 0, 2,2,0x44,1,0 });
                delay -= priorDelay;
            }
        }
        void WriteControl(int delay, int transparentIndex)
        {
            file.Write(new byte[] { 0x21, 0xf9, 4, (byte)(transparentIndex < 0 ? 4 : 5) });
            priorDelayOffset = file.BaseStream.Position; priorDelay = delay;
            file.Write((ushort)delay); file.Write((byte)Math.Max(0, transparentIndex)); file.Write((byte)0);
        }

        void WritePatch(Rectangle rect, GifPatch patch, int delay)
        {
            int tableBits = 0;
            while ((2 << tableBits) < patch.Colors.Count) tableBits++;
            int minimumWidth = Math.Max(2, tableBits + 1);
            byte[] data = lzw.Compress(patch, minimumWidth, 0);
            if (paletteTolerance > 0 && patch.Colors.Count > 1 && patch.Indices.Length >= 16)
            {
                byte[] candidate = lzw.Compress(patch, minimumWidth, paletteTolerance);
                if (candidate.Length < data.Length) data = candidate;
            }
            WriteControl(delay, patch.TransparentIndex);
            file.Write((byte)0x2c);
            file.Write((ushort)rect.X); file.Write((ushort)rect.Y);
            file.Write((ushort)rect.Width); file.Write((ushort)rect.Height);
            file.Write((byte)(0x80 | tableBits));
            for (int i = 0; i < (2 << tableBits); i++)
            {
                int rgb = i < patch.Colors.Count ? patch.Colors[i] : 0;
                file.Write((byte)(rgb >> 16)); file.Write((byte)(rgb >> 8)); file.Write((byte)rgb);
            }
            file.Write((byte)minimumWidth);
            for (int offset = 0; offset < data.Length; offset += 255)
            {
                int length = Math.Min(255, data.Length - offset);
                file.Write((byte)length); file.Write(data, offset, length);
            }
            file.Write((byte)0);
        }
        public void Finish() { file.Write((byte)0x3b); file.Flush(); }
        public void Dispose() { file.Dispose(); }
    }
}
