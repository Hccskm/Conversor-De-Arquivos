using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace ConversorDeArquivos
{
    /// <summary>WEBP para PNG e PNG para WEBP usando a libwebp (embutida no executável).</summary>
    static class Webp
    {
        const string Lib = "webpconv";
        const int WEBP_DEMUX_ABI_VERSION = 0x0107;
        const int MODE_BGRA = 3;

        [StructLayout(LayoutKind.Sequential)]
        struct WebPData { public IntPtr bytes; public UIntPtr size; }

        [StructLayout(LayoutKind.Sequential)]
        struct WebPAnimDecoderOptions
        {
            public int color_mode, use_threads;
            public uint p0, p1, p2, p3, p4, p5, p6;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WebPAnimInfo
        {
            public uint canvas_width, canvas_height, loop_count, bgcolor, frame_count;
            public uint p0, p1, p2, p3;
        }

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int WebPAnimDecoderOptionsInitInternal(ref WebPAnimDecoderOptions opts, int abi);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr WebPAnimDecoderNewInternal(ref WebPData data, ref WebPAnimDecoderOptions opts, int abi);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int WebPAnimDecoderGetInfo(IntPtr dec, out WebPAnimInfo info);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern int WebPAnimDecoderGetNext(IntPtr dec, out IntPtr buf, out int timestamp);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern void WebPAnimDecoderDelete(IntPtr dec);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern UIntPtr WebPEncodeBGRA(IntPtr bgra, int width, int height, int stride, float quality, out IntPtr output);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern UIntPtr WebPEncodeLosslessBGRA(IntPtr bgra, int width, int height, int stride, out IntPtr output);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        static extern void WebPFree(IntPtr p);

        static bool loaded;

        static void Ensure()
        {
            if (loaded) return;
            Embedded.LoadNative("webpconv.dll");
            loaded = true;
        }

        // ---------------------------------------------------------------- WEBP -> PNG
        public static void WebpToPng(string input, string output)
        {
            Ensure();
            byte[] data = File.ReadAllBytes(input);
            GCHandle h = GCHandle.Alloc(data, GCHandleType.Pinned);
            IntPtr dec = IntPtr.Zero;
            try
            {
                var wd = new WebPData { bytes = h.AddrOfPinnedObject(), size = new UIntPtr((ulong)data.Length) };
                var opts = new WebPAnimDecoderOptions();
                if (WebPAnimDecoderOptionsInitInternal(ref opts, WEBP_DEMUX_ABI_VERSION) == 0)
                    throw new Exception(L.T("Versão da libwebp incompatível.", "Incompatible libwebp version."));
                opts.color_mode = MODE_BGRA;
                opts.use_threads = 0;
                dec = WebPAnimDecoderNewInternal(ref wd, ref opts, WEBP_DEMUX_ABI_VERSION);
                if (dec == IntPtr.Zero) throw new Exception(L.T("Arquivo WEBP inválido ou corrompido.", "Invalid or corrupted WEBP file."));
                WebPAnimInfo info;
                if (WebPAnimDecoderGetInfo(dec, out info) == 0) throw new Exception(L.T("Não foi possível ler o WEBP.", "Could not read the WEBP file."));
                IntPtr buf; int ts;
                // WEBP animado: usa o primeiro quadro (PNG não tem animação)
                if (WebPAnimDecoderGetNext(dec, out buf, out ts) == 0) throw new Exception(L.T("Não foi possível decodificar o WEBP.", "Could not decode the WEBP file."));

                int w = (int)info.canvas_width, hh = (int)info.canvas_height;
                using (var bmp = new Bitmap(w, hh, PixelFormat.Format32bppArgb))
                {
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, hh), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        var row = new byte[w * 4];
                        for (int y = 0; y < hh; y++)
                        {
                            Marshal.Copy(IntPtr.Add(buf, y * w * 4), row, 0, row.Length);
                            Marshal.Copy(row, 0, IntPtr.Add(bd.Scan0, y * bd.Stride), row.Length);
                        }
                    }
                    finally { bmp.UnlockBits(bd); }
                    using (var fs = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                        bmp.Save(fs, ImageFormat.Png);
                }
            }
            finally
            {
                if (dec != IntPtr.Zero) WebPAnimDecoderDelete(dec);
                h.Free();
            }
        }

        // ---------------------------------------------------------------- PNG -> WEBP
        /// <summary>
        /// Gera as versões com perda (qualidade 90) e sem perda e fica com a menor:
        /// fotos tendem a ficar com perda, logos/prints ficam sem perda (idênticos ao PNG).
        /// </summary>
        public static void PngToWebp(string input, string output)
        {
            Ensure();
            using (Bitmap src = LoadArgb(input))
            {
                if (src.Width > 16383 || src.Height > 16383)
                    throw new Exception(L.T("Imagem grande demais para WEBP (máximo 16383 x 16383 pixels).", "Image too large for WEBP (maximum 16383 x 16383 pixels)."));
                BitmapData bd = src.LockBits(new Rectangle(0, 0, src.Width, src.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    byte[] lossy = Encode(bd, false);
                    byte[] lossless = Encode(bd, true);
                    byte[] best = lossless != null && (lossy == null || lossless.Length <= lossy.Length * 1.1) ? lossless : lossy;
                    if (best == null) throw new Exception(L.T("A libwebp não conseguiu codificar a imagem.", "libwebp could not encode the image."));
                    using (var fs = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                        fs.Write(best, 0, best.Length);
                }
                finally { src.UnlockBits(bd); }
            }
        }

        static byte[] Encode(BitmapData bd, bool lossless)
        {
            IntPtr outp;
            UIntPtr size = lossless
                ? WebPEncodeLosslessBGRA(bd.Scan0, bd.Width, bd.Height, bd.Stride, out outp)
                : WebPEncodeBGRA(bd.Scan0, bd.Width, bd.Height, bd.Stride, 90f, out outp);
            if (outp == IntPtr.Zero) return null;
            try
            {
                ulong n = size.ToUInt64();
                if (n == 0 || n > int.MaxValue) return null;
                var result = new byte[(int)n];
                Marshal.Copy(outp, result, 0, result.Length);
                return result;
            }
            finally { WebPFree(outp); }
        }

        static Bitmap LoadArgb(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            using (var ms = new MemoryStream(data))
            using (Image img = Image.FromStream(ms))
            {
                var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
                }
                return bmp;
            }
        }
    }
}
