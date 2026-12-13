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
        bool delayDirty;
        int[] savedPixels;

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
                priorDelay += extra;
                delayDirty = true;
                delay -= extra;
            }
            else
            {
                WritePatch(rect, ChoosePatch(frame, rect, count), (int)Math.Min(delay, 65535));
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
        // A static screen can repeat for thousands of samples. Patch the delay
        // once per hold, just before writing the next frame or the trailer.
        void FlushDelay()
        {
            if (!delayDirty) return;
            long end = file.BaseStream.Position;
            file.BaseStream.Position = priorDelayOffset;
            file.Write((ushort)priorDelay);
            file.BaseStream.Position = end;
            delayDirty = false;
        }

        void WriteControl(int delay, int transparentIndex)
        {
            FlushDelay();
            file.Write(new byte[] { 0x21, 0xf9, 4, (byte)(transparentIndex < 0 ? 4 : 5) });
            priorDelayOffset = file.BaseStream.Position; priorDelay = delay;
            file.Write((ushort)delay); file.Write((byte)Math.Max(0, transparentIndex)); file.Write((byte)0);
        }

        struct EncodedPatch
        {
            public GifPatch Patch;
            public byte[] Data;
            public int TableBits;
            public int MinimumWidth { get { return Math.Max(2, TableBits + 1); } }
            // The descriptor and terminator are the same size for both candidates.
            public int ByteCount { get { return 3 * (2 << TableBits) + Data.Length + (Data.Length + 254) / 255; } }
        }

        bool HasLongRuns(Rectangle rect, int count)
        {
            // A transparency mask compresses best when the changes are clustered.
            // Quit as soon as the average horizontal run cannot reach six pixels.
            int remainingRuns = count / 6;
            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                bool previous = false;
                int end = y * size.Width + rect.Right;
                for (int pos = end - rect.Width; pos < end; pos++)
                {
                    if (changed[pos] && !previous && --remainingRuns < 0) return false;
                    previous = changed[pos];
                }
            }
            return true;
        }

        void CopyRectangle(int[] source, int[] destination, Rectangle rect)
        {
            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                int offset = y * size.Width + rect.Left;
                Array.Copy(source, offset, destination, offset, rect.Width);
            }
        }

        EncodedPatch ChoosePatch(Bitmap frame, Rectangle rect, int count)
        {
            int area = rect.Width * rect.Height;
            if (paletteTolerance == 0 || count == area || count * (smoothed == null ? 4 : 2) < area)
                return EncodePatch(rect, count);

            // Busy scenes usually benefit from all 256 colours and no mask.
            // Also try transparency when it could preserve a large static background.
            bool compare = count * 4 < area * 3 && HasLongRuns(rect, count);
            EncodedPatch masked = default(EncodedPatch);
            if (compare)
            {
                masked = EncodePatch(rect, count);
                if (savedPixels == null) savedPixels = new int[pixels.Length];
                CopyRectangle(pixels, savedPixels, rect);
            }
            FillOpaquePatch(frame, rect);
            EncodedPatch opaque = EncodePatch(rect, area);
            if (!compare || opaque.ByteCount <= masked.ByteCount) return opaque;

            // Keep the accepted source values for pixels the decoder will retain.
            // ReadChanges rebuilds the change mask on the next frame.
            CopyRectangle(savedPixels, pixels, rect);
            return masked;
        }

        EncodedPatch EncodePatch(Rectangle rect, int count)
        {
            var patch = GifPatch.Create(pixels, changed, size.Width, rect, count, colorLimit, dither, palette);
            int tableBits = 0;
            while ((2 << tableBits) < patch.Colors.Count) tableBits++;
            var encoded = new EncodedPatch { Patch = patch, TableBits = tableBits };
            byte[] data = lzw.Compress(patch, encoded.MinimumWidth, 0);
            if (paletteTolerance > 0 && patch.Colors.Count > 1 && patch.Indices.Length >= 16)
            {
                byte[] candidate = lzw.Compress(patch, encoded.MinimumWidth, paletteTolerance);
                if (candidate.Length < data.Length) data = candidate;
            }
            encoded.Data = lzw.LiteralsIfSmaller(patch.Indices, encoded.MinimumWidth, data);
            return encoded;
        }

        void WritePatch(Rectangle rect, EncodedPatch encoded, int delay)
        {
            GifPatch patch = encoded.Patch;
            int tableBits = encoded.TableBits;
            byte[] data = encoded.Data;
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
            file.Write((byte)encoded.MinimumWidth);
            for (int offset = 0; offset < data.Length; offset += 255)
            {
                int length = Math.Min(255, data.Length - offset);
                file.Write((byte)length); file.Write(data, offset, length);
            }
            file.Write((byte)0);
        }
        public void Finish() { FlushDelay(); file.Write((byte)0x3b); file.Flush(); }
        public void Dispose() { file.Dispose(); }
    }
}
