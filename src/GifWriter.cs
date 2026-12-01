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
        readonly byte[] palette = new byte[768];
        byte[] current, previous;
        long priorDelayOffset = -1;
        int priorDelay;

        public GifWriter(string path, Size size)
        {
            this.size = size;
            current = new byte[size.Width * size.Height];
            previous = new byte[current.Length];
            for (int i = 0; i < 256; i++)
            {
                if (i >= 210)
                    palette[i * 3] = palette[i * 3 + 1] = palette[i * 3 + 2] = (byte)((i - 210) * 255 / 45);
                else
                {
                    palette[i * 3] = (byte)((i / 35) * 255 / 5);
                    palette[i * 3 + 1] = (byte)((i / 5 % 7) * 255 / 6);
                    palette[i * 3 + 2] = (byte)((i % 5) * 255 / 4);
                }
            }
            file = new BinaryWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), Encoding.ASCII);
            try
            {
                file.Write(Encoding.ASCII.GetBytes("GIF89a"));
                file.Write((ushort)size.Width); file.Write((ushort)size.Height);
                file.Write(new byte[] { 0xf7, 0, 0 }); file.Write(palette);
                file.Write(new byte[] { 0x21, 0xff, 11 });
                file.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                file.Write(new byte[] { 3, 1, 0, 0, 0 });
            }
            catch { file.Dispose(); throw; }
        }

        unsafe Rectangle Quantize(Bitmap frame)
        {
            var bits = frame.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            int left = size.Width, top = size.Height, right = -1, bottom = -1;
            try
            {
                for (int y = 0; y < size.Height; y++)
                {
                    byte* pixel = (byte*)bits.Scan0 + bits.Stride * y;
                    for (int x = 0; x < size.Width; x++, pixel += 4)
                    {
                        int b = pixel[0], g = pixel[1], r = pixel[2];
                        int index = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 10
                            ? 210 + (g * 45 + 127) / 255
                            : ((r * 5 + 127) / 255 * 7 + (g * 6 + 127) / 255) * 5 + (b * 4 + 127) / 255;
                        int pos = y * size.Width + x;
                        current[pos] = (byte)index;
                        if (current[pos] == previous[pos]) continue;
                        left = Math.Min(left, x); right = Math.Max(right, x);
                        top = Math.Min(top, y); bottom = y;
                    }
                }
            }
            finally { frame.UnlockBits(bits); }
            if (priorDelayOffset < 0) return new Rectangle(Point.Empty, size);
            return right < left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        public void Write(Bitmap frame, long time, long duration)
        {
            Rectangle changed = Quantize(frame);
            long delay = Math.Max(1, (time + duration + 50000) / 100000 - (time + 50000) / 100000);
            if (changed.IsEmpty)
            {
                int extra = (int)Math.Min(65535 - priorDelay, delay);
                long end = file.BaseStream.Position;
                file.BaseStream.Position = priorDelayOffset;
                file.Write((ushort)(priorDelay += extra));
                file.BaseStream.Position = end;
                delay -= extra;
                changed = new Rectangle(0, 0, 1, 1);
            }
            while (delay > 0)
            {
                priorDelay = (int)Math.Min(delay, 65535);
                file.Write(new byte[] { 0x21, 0xf9, 4, 4 });
                priorDelayOffset = file.BaseStream.Position;
                file.Write((ushort)priorDelay); file.Write((ushort)0);
                WritePatch(changed);
                delay -= priorDelay;
                changed = new Rectangle(0, 0, 1, 1);
            }
            byte[] swap = current; current = previous; previous = swap;
        }

        void WritePatch(Rectangle rect)
        {
            // GDI+ supplies the LZW encoder. Only the changed rectangle is compressed.
            using (var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format8bppIndexed))
            using (var memory = new MemoryStream())
            {
                var colors = bitmap.Palette;
                for (int i = 0; i < 256; i++) colors.Entries[i] = Color.FromArgb(palette[i * 3], palette[i * 3 + 1], palette[i * 3 + 2]);
                bitmap.Palette = colors;
                var bits = bitmap.LockBits(new Rectangle(0, 0, rect.Width, rect.Height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
                try
                {
                    for (int y = 0; y < rect.Height; y++)
                        System.Runtime.InteropServices.Marshal.Copy(current, (rect.Y + y) * size.Width + rect.X,
                            IntPtr.Add(bits.Scan0, y * bits.Stride), rect.Width);
                }
                finally { bitmap.UnlockBits(bits); }
                bitmap.Save(memory, ImageFormat.Gif);
                byte[] gif = memory.GetBuffer();
                int globalLength = (gif[10] & 128) == 0 ? 0 : 3 << ((gif[10] & 7) + 1);
                int p = 13 + globalLength;
                while (gif[p] == 0x21)
                {
                    p += 2;
                    while (gif[p] != 0) p += 1 + gif[p];
                    p++;
                }
                if (gif[p] != 0x2c) throw new InvalidDataException("Windows returned an invalid GIF frame.");
                int flags = gif[p + 9];
                int paletteOffset = (flags & 128) == 0 ? 13 : p + 10;
                int paletteBits = ((flags & 128) == 0 ? gif[10] : flags) & 7;
                int paletteLength = 3 << (paletteBits + 1);
                bool same = paletteLength == palette.Length;
                for (int i = 0; same && i < paletteLength; i++) same = gif[paletteOffset + i] == palette[i];
                file.Write((byte)0x2c);
                file.Write((ushort)rect.X); file.Write((ushort)rect.Y);
                file.Write((ushort)rect.Width); file.Write((ushort)rect.Height);
                file.Write((byte)((flags & 0x40) | (same ? 0 : 128 | paletteBits)));
                if (!same) file.Write(gif, paletteOffset, paletteLength);
                int start = p + 10 + ((flags & 128) == 0 ? 0 : paletteLength);
                int end = start + 1;
                while (gif[end] != 0) end += gif[end] + 1;
                file.Write(gif, start, end + 1 - start);
            }
        }
        public void Finish() { file.Write((byte)0x3b); file.Flush(); }
        public void Dispose() { file.Dispose(); }
    }
}