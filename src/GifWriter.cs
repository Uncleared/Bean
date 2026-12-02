using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Bean
{
    sealed class GifWriter : IFrames
    {
        readonly BinaryWriter file;
        readonly Size size;
        readonly int[] pixels;
        readonly bool[] changed;
        readonly int colorLimit;
        readonly bool dither;
        readonly AdaptivePalette palette = new AdaptivePalette();
        long priorDelayOffset = -1;
        int priorDelay;

        public GifWriter(string path, Size size, int colorLimit = 256, bool dither = true)
        {
            if (colorLimit != 64 && colorLimit != 128 && colorLimit != 256) throw new ArgumentOutOfRangeException("colorLimit");
            this.size = size; this.colorLimit = colorLimit; this.dither = dither;
            pixels = new int[size.Width * size.Height]; changed = new bool[pixels.Length];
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

        unsafe Rectangle ReadChanges(Bitmap frame, out int count)
        {
            bool first = priorDelayOffset < 0;
            int left = size.Width, top = size.Height, right = -1, bottom = -1;
            count = 0;
            var bits = frame.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < size.Height; y++)
                {
                    int* row = (int*)((byte*)bits.Scan0 + y * bits.Stride);
                    for (int x = 0; x < size.Width; x++)
                    {
                        int pos = y * size.Width + x, rgb = row[x] & 0xffffff;
                        changed[pos] = first || pixels[pos] != rgb;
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
            using (var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format8bppIndexed))
            using (var memory = new MemoryStream())
            {
                var colors = bitmap.Palette;
                for (int i = 0; i < patch.Colors.Count; i++) colors.Entries[i] = Color.FromArgb(unchecked((int)0xff000000) | patch.Colors[i]);
                bitmap.Palette = colors;
                var bits = bitmap.LockBits(new Rectangle(Point.Empty, rect.Size), ImageLockMode.WriteOnly, bitmap.PixelFormat);
                try
                {
                    for (int y = 0; y < rect.Height; y++)
                        Marshal.Copy(patch.Indices, y * rect.Width, IntPtr.Add(bits.Scan0, y * bits.Stride), rect.Width);
                }
                finally { bitmap.UnlockBits(bits); }
                // Reuse GDI+'s LZW compression; extract only this image's palette and payload.
                bitmap.Save(memory, ImageFormat.Gif);
                byte[] gif = memory.GetBuffer();
                int globalLength = (gif[10] & 128) == 0 ? 0 : 3 << ((gif[10] & 7) + 1);
                int p = 13 + globalLength;
                while (gif[p] == 0x21)
                {
                    p += 2; while (gif[p] != 0) p += 1 + gif[p]; p++;
                }
                if (gif[p] != 0x2c) throw new InvalidDataException("Windows returned an invalid GIF frame.");
                int flags = gif[p + 9];
                int table = (flags & 128) == 0 ? 13 : p + 10;
                int originalBits = ((flags & 128) == 0 ? gif[10] : flags) & 7;
                int tableBits = 0;
                while ((2 << tableBits) < patch.Colors.Count) tableBits++;
                // The indexed GDI+ encoder preserves index order. Verify before trimming its padding.
                for (int i = 0; i < patch.Colors.Count; i++)
                {
                    int offset = table + i * 3;
                    if (i >= (2 << originalBits) || (gif[offset] << 16 | gif[offset + 1] << 8 | gif[offset + 2]) != patch.Colors[i])
                        throw new InvalidDataException("Windows changed the indexed GIF palette.");
                }
                WriteControl(delay, patch.TransparentIndex);
                file.Write((byte)0x2c);
                file.Write((ushort)rect.X); file.Write((ushort)rect.Y);
                file.Write((ushort)rect.Width); file.Write((ushort)rect.Height);
                file.Write((byte)(0x80 | (flags & 0x40) | tableBits));
                file.Write(gif, table, 3 * (2 << tableBits));
                int start = p + 10 + ((flags & 128) == 0 ? 0 : 3 * (2 << originalBits));
                int end = start + 1;
                while (gif[end] != 0) end += gif[end] + 1;
                file.Write(gif, start, end + 1 - start);
            }
        }
        public void Finish() { file.Write((byte)0x3b); file.Flush(); }
        public void Dispose() { file.Dispose(); }
    }
}
