using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace ConversorDeArquivos
{
    /// <summary>PNG para ICO (multi-tamanho) e ICO para PNG (maior imagem do ícone).</summary>
    static class IcoCodec
    {
        static readonly int[] Sizes = { 256, 128, 64, 48, 32, 24, 16 };

        // ---------------------------------------------------------------- PNG -> ICO
        public static void PngToIco(string input, string output)
        {
            using (Bitmap src = LoadDetached(input))
            {
                var images = new List<byte[]>();
                foreach (int s in Sizes)
                {
                    using (Bitmap b = RenderSquare(src, s))
                        images.Add(s >= 256 ? EncodePng(b) : EncodeDib(b));
                }

                using (var fs = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                using (var w = new BinaryWriter(fs))
                {
                    w.Write((ushort)0);              // reservado
                    w.Write((ushort)1);              // tipo 1 = ícone
                    w.Write((ushort)Sizes.Length);
                    int offset = 6 + 16 * Sizes.Length;
                    for (int i = 0; i < Sizes.Length; i++)
                    {
                        int s = Sizes[i];
                        w.Write((byte)(s >= 256 ? 0 : s));
                        w.Write((byte)(s >= 256 ? 0 : s));
                        w.Write((byte)0);            // cores na paleta
                        w.Write((byte)0);            // reservado
                        w.Write((ushort)1);          // planos
                        w.Write((ushort)32);         // bits por pixel
                        w.Write(images[i].Length);
                        w.Write(offset);
                        offset += images[i].Length;
                    }
                    foreach (byte[] img in images) w.Write(img);
                }
            }
        }

        static Bitmap LoadDetached(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            using (var ms = new MemoryStream(data))
            using (var img = Image.FromStream(ms))
            {
                var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
                }
                return bmp;
            }
        }

        /// <summary>Redimensiona mantendo a proporção, centralizado num quadrado transparente.</summary>
        static Bitmap RenderSquare(Bitmap src, int size)
        {
            var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            float scale = Math.Min((float)size / src.Width, (float)size / src.Height);
            float w = Math.Max(1f, src.Width * scale), h = Math.Max(1f, src.Height * scale);
            var rect = new RectangleF((size - w) / 2f, (size - h) / 2f, w, h);
            using (Graphics g = Graphics.FromImage(dst))
            using (var attr = new ImageAttributes())
            {
                g.Clear(Color.Transparent);
                g.CompositingMode = CompositingMode.SourceOver;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                attr.SetWrapMode(WrapMode.TileFlipXY);
                PointF[] dest = { rect.Location, new PointF(rect.Right, rect.Top), new PointF(rect.Left, rect.Bottom) };
                g.DrawImage(src, dest, new RectangleF(0, 0, src.Width, src.Height), GraphicsUnit.Pixel, attr);
            }
            return dst;
        }

        static byte[] EncodePng(Bitmap b)
        {
            using (var ms = new MemoryStream())
            {
                b.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        static byte[] ReadBgra(Bitmap b)
        {
            var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var buf = new byte[b.Width * b.Height * 4];
                for (int y = 0; y < b.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buf, y * b.Width * 4, b.Width * 4);
                return buf;
            }
            finally { b.UnlockBits(data); }
        }

        /// <summary>Entrada BMP 32 bits (BGRA, de baixo para cima) + máscara AND, formato clássico de ícone.</summary>
        static byte[] EncodeDib(Bitmap b)
        {
            int w = b.Width, h = b.Height;
            byte[] px = ReadBgra(b);
            int maskStride = ((w + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(40); bw.Write(w); bw.Write(h * 2);
                bw.Write((ushort)1); bw.Write((ushort)32);
                bw.Write(0); bw.Write(w * h * 4 + maskStride * h);
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
                for (int y = h - 1; y >= 0; y--) bw.Write(px, y * w * 4, w * 4);
                for (int y = h - 1; y >= 0; y--)
                {
                    var row = new byte[maskStride];
                    for (int x = 0; x < w; x++)
                        if (px[(y * w + x) * 4 + 3] == 0) row[x >> 3] |= (byte)(0x80 >> (x & 7));
                    bw.Write(row);
                }
                return ms.ToArray();
            }
        }

        // ---------------------------------------------------------------- ICO -> PNG
        public static void IcoToPng(string input, string output)
        {
            byte[] d = File.ReadAllBytes(input);
            if (d.Length < 6) throw new Exception(L.T("Arquivo .ico inválido.", "Invalid .ico file."));
            int type = BitConverter.ToUInt16(d, 2), count = BitConverter.ToUInt16(d, 4);
            if ((type != 1 && type != 2) || count == 0 || 6 + 16 * count > d.Length)
                throw new Exception(L.T("Arquivo .ico inválido.", "Invalid .ico file."));

            int best = -1; long bestScore = -1;
            for (int i = 0; i < count; i++)
            {
                int e = 6 + 16 * i;
                int w = d[e] == 0 ? 256 : d[e], h = d[e + 1] == 0 ? 256 : d[e + 1];
                int bpp = BitConverter.ToUInt16(d, e + 6);
                int size = BitConverter.ToInt32(d, e + 8), off = BitConverter.ToInt32(d, e + 12);
                if (off < 0 || size <= 0 || (long)off + size > d.Length) continue;
                // PNG embutido pode ser maior que 256: lê o tamanho real do cabeçalho IHDR
                if (IsPng(d, off) && size > 24)
                {
                    w = BigEndian(d, off + 16); h = BigEndian(d, off + 20); bpp = 32;
                }
                long score = (long)w * h * 64 + bpp;
                if (score > bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) throw new Exception(L.T("Nenhuma imagem válida dentro do .ico.", "No valid image inside the .ico."));

            int be = 6 + 16 * best;
            int bsize = BitConverter.ToInt32(d, be + 8), boff = BitConverter.ToInt32(d, be + 12);
            if (IsPng(d, boff))
            {
                using (var fs = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                    fs.Write(d, boff, bsize);
                return;
            }
            int dirH = d[be + 1] == 0 ? 256 : d[be + 1];
            using (Bitmap bmp = DecodeDib(d, boff, dirH))
            using (var fs = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                bmp.Save(fs, ImageFormat.Png);
        }

        static bool IsPng(byte[] d, int off)
        {
            return off + 8 <= d.Length && d[off] == 0x89 && d[off + 1] == (byte)'P' && d[off + 2] == (byte)'N' && d[off + 3] == (byte)'G';
        }

        static int BigEndian(byte[] d, int o)
        {
            return (d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3];
        }

        static Bitmap DecodeDib(byte[] d, int off, int dirH)
        {
            int hs = BitConverter.ToInt32(d, off);
            int w = BitConverter.ToInt32(d, off + 4);
            int rawH = BitConverter.ToInt32(d, off + 8);
            int bpp = BitConverter.ToUInt16(d, off + 14);
            int comp = BitConverter.ToInt32(d, off + 16);
            int clrUsed = hs >= 36 ? BitConverter.ToInt32(d, off + 32) : 0;
            bool bottomUp = rawH > 0;
            int h = Math.Abs(rawH) / 2;
            if (h <= 0) h = dirH;
            if (w <= 0 || h <= 0 || w > 4096 || h > 4096) throw new Exception(L.T("Imagem do ícone com tamanho inválido.", "Icon image has an invalid size."));
            if (comp != 0 && comp != 3) throw new Exception(L.T("Compressão de ícone não suportada.", "Unsupported icon compression."));

            int palCount = bpp <= 8 ? (clrUsed > 0 ? clrUsed : 1 << bpp) : 0;
            int palOff = off + hs + (comp == 3 && hs == 40 ? 12 : 0);
            int pixOff = palOff + palCount * 4;
            int stride = ((w * bpp + 31) / 32) * 4;
            int maskOff = pixOff + stride * h;
            int maskStride = ((w + 31) / 32) * 4;
            bool hasMask = maskOff + maskStride * h <= d.Length;

            var outPx = new byte[w * h * 4];
            bool anyAlpha = false;
            for (int y = 0; y < h; y++)
            {
                int row = pixOff + (bottomUp ? (h - 1 - y) : y) * stride;
                for (int x = 0; x < w; x++)
                {
                    byte b = 0, g = 0, r = 0, a = 255;
                    int idx = -1;
                    switch (bpp)
                    {
                        case 32:
                            b = d[row + x * 4]; g = d[row + x * 4 + 1]; r = d[row + x * 4 + 2]; a = d[row + x * 4 + 3];
                            if (a != 0) anyAlpha = true;
                            break;
                        case 24:
                            b = d[row + x * 3]; g = d[row + x * 3 + 1]; r = d[row + x * 3 + 2];
                            break;
                        case 16:
                            int v = BitConverter.ToUInt16(d, row + x * 2);
                            r = (byte)(((v >> 10) & 31) * 255 / 31); g = (byte)(((v >> 5) & 31) * 255 / 31); b = (byte)((v & 31) * 255 / 31);
                            break;
                        case 8: idx = d[row + x]; break;
                        case 4: idx = (d[row + (x >> 1)] >> ((x & 1) == 0 ? 4 : 0)) & 15; break;
                        case 1: idx = (d[row + (x >> 3)] >> (7 - (x & 7))) & 1; break;
                        default: throw new Exception(L.T("Profundidade de cor não suportada: ", "Unsupported color depth: ") + bpp + " bits.");
                    }
                    if (idx >= 0 && idx < palCount)
                    {
                        int p = palOff + idx * 4;
                        b = d[p]; g = d[p + 1]; r = d[p + 2];
                    }
                    int o = (y * w + x) * 4;
                    outPx[o] = b; outPx[o + 1] = g; outPx[o + 2] = r; outPx[o + 3] = a;
                }
            }

            // Sem canal alfa útil: usa a máscara AND para a transparência
            if ((bpp < 32 || !anyAlpha) && hasMask)
            {
                for (int y = 0; y < h; y++)
                {
                    int row = maskOff + (bottomUp ? (h - 1 - y) : y) * maskStride;
                    for (int x = 0; x < w; x++)
                    {
                        bool transparent = ((d[row + (x >> 3)] >> (7 - (x & 7))) & 1) == 1;
                        outPx[(y * w + x) * 4 + 3] = transparent ? (byte)0 : (byte)255;
                    }
                }
            }
            else if (bpp == 32 && !anyAlpha)
            {
                for (int i = 3; i < outPx.Length; i += 4) outPx[i] = 255;
            }

            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(outPx, y * w * 4, IntPtr.Add(data.Scan0, y * data.Stride), w * 4);
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }
    }
}
