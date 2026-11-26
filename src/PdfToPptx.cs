using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ConversorDeArquivos
{
    /// <summary>
    /// PDF para PPTX sem precisar do PowerPoint: cada página do PDF é renderizada (pdfium)
    /// e vira um slide com a imagem da página, no tamanho da página.
    /// </summary>
    static class PdfToPptx
    {
        const string Lib = "pdfium";
        const int FPDF_ANNOT = 0x01;
        const int LongSidePx = 2200;

        [DllImport(Lib)] static extern void FPDF_InitLibrary();
        [DllImport(Lib)] static extern IntPtr FPDF_LoadMemDocument(IntPtr data, int size, string password);
        [DllImport(Lib)] static extern uint FPDF_GetLastError();
        [DllImport(Lib)] static extern int FPDF_GetPageCount(IntPtr doc);
        [DllImport(Lib)] static extern IntPtr FPDF_LoadPage(IntPtr doc, int index);
        [DllImport(Lib)] static extern float FPDF_GetPageWidthF(IntPtr page);
        [DllImport(Lib)] static extern float FPDF_GetPageHeightF(IntPtr page);
        [DllImport(Lib)] static extern void FPDF_ClosePage(IntPtr page);
        [DllImport(Lib)] static extern void FPDF_CloseDocument(IntPtr doc);
        [DllImport(Lib)] static extern IntPtr FPDFBitmap_Create(int width, int height, int alpha);
        [DllImport(Lib)] static extern void FPDFBitmap_FillRect(IntPtr bmp, int left, int top, int width, int height, uint color);
        [DllImport(Lib)] static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bmp);
        [DllImport(Lib)] static extern int FPDFBitmap_GetStride(IntPtr bmp);
        [DllImport(Lib)] static extern void FPDFBitmap_Destroy(IntPtr bmp);
        [DllImport(Lib)] static extern void FPDF_RenderPageBitmap(IntPtr bmp, IntPtr page, int x, int y, int w, int h, int rotate, int flags);

        static bool initialized;

        class SlideImage
        {
            public byte[] Data;
            public string Ext;
            public double WidthPt, HeightPt;
        }

        public static void Convert(string input, string output, Action<double> progress)
        {
            if (!initialized)
            {
                Embedded.LoadNative("pdfium.dll");
                FPDF_InitLibrary();
                initialized = true;
            }

            byte[] pdf = File.ReadAllBytes(input);
            IntPtr mem = Marshal.AllocHGlobal(pdf.Length);
            IntPtr doc = IntPtr.Zero;
            var slides = new List<SlideImage>();
            try
            {
                Marshal.Copy(pdf, 0, mem, pdf.Length);
                doc = FPDF_LoadMemDocument(mem, pdf.Length, null);
                if (doc == IntPtr.Zero)
                {
                    uint err = FPDF_GetLastError();
                    if (err == 4) throw new Exception(L.T("O PDF está protegido por senha.", "The PDF is password protected."));
                    throw new Exception(L.T("Não foi possível abrir o PDF (erro ", "Could not open the PDF (error ") + err + ").");
                }
                int count = FPDF_GetPageCount(doc);
                if (count <= 0) throw new Exception(L.T("O PDF não tem páginas.", "The PDF has no pages."));
                for (int i = 0; i < count; i++)
                {
                    slides.Add(RenderPage(doc, i));
                    progress((i + 1.0) / (count + 1.0));
                }
            }
            finally
            {
                if (doc != IntPtr.Zero) FPDF_CloseDocument(doc);
                Marshal.FreeHGlobal(mem);
            }
            WritePptx(output, slides, Path.GetFileNameWithoutExtension(input));
            progress(1.0);
        }

        static SlideImage RenderPage(IntPtr doc, int index)
        {
            IntPtr page = FPDF_LoadPage(doc, index);
            if (page == IntPtr.Zero) throw new Exception(L.T("Não foi possível ler a página ", "Could not read page ") + (index + 1) + ".");
            try
            {
                double wPt = FPDF_GetPageWidthF(page), hPt = FPDF_GetPageHeightF(page);
                if (wPt <= 0 || hPt <= 0) { wPt = 612; hPt = 792; }
                double scale = LongSidePx / Math.Max(wPt, hPt);
                int w = Math.Max(1, (int)Math.Round(wPt * scale)), h = Math.Max(1, (int)Math.Round(hPt * scale));

                IntPtr fb = FPDFBitmap_Create(w, h, 0);
                if (fb == IntPtr.Zero) throw new Exception(L.T("Memória insuficiente para renderizar a página ", "Not enough memory to render page ") + (index + 1) + ".");
                try
                {
                    FPDFBitmap_FillRect(fb, 0, 0, w, h, 0xFFFFFFFF);
                    FPDF_RenderPageBitmap(fb, page, 0, 0, w, h, 0, FPDF_ANNOT);
                    IntPtr buf = FPDFBitmap_GetBuffer(fb);
                    int stride = FPDFBitmap_GetStride(fb);
                    using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                    {
                        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                        try
                        {
                            var src = new byte[w * 4];
                            var dst = new byte[w * 3];
                            for (int y = 0; y < h; y++)
                            {
                                Marshal.Copy(IntPtr.Add(buf, y * stride), src, 0, src.Length);
                                for (int x = 0, s = 0, d = 0; x < w; x++, s += 4, d += 3)
                                {
                                    dst[d] = src[s]; dst[d + 1] = src[s + 1]; dst[d + 2] = src[s + 2];
                                }
                                Marshal.Copy(dst, 0, IntPtr.Add(bd.Scan0, y * bd.Stride), dst.Length);
                            }
                        }
                        finally { bmp.UnlockBits(bd); }

                        // PNG para páginas com texto/gráficos (nítido), JPEG para páginas com foto (menor)
                        byte[] png = Save(bmp, ImageFormat.Png, null);
                        byte[] jpg = Save(bmp, ImageFormat.Jpeg, 92L);
                        bool usePng = png.Length <= jpg.Length * 1.3;
                        return new SlideImage { Data = usePng ? png : jpg, Ext = usePng ? "png" : "jpeg", WidthPt = wPt, HeightPt = hPt };
                    }
                }
                finally { FPDFBitmap_Destroy(fb); }
            }
            finally { FPDF_ClosePage(page); }
        }

        static byte[] Save(Bitmap bmp, ImageFormat fmt, long? quality)
        {
            using (var ms = new MemoryStream())
            {
                if (quality.HasValue)
                {
                    ImageCodecInfo codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == fmt.Guid);
                    using (var ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality.Value);
                        bmp.Save(ms, codec, ep);
                    }
                }
                else bmp.Save(ms, fmt);
                return ms.ToArray();
            }
        }

        // ---------------------------------------------------------------- montagem do .pptx
        static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static readonly XNamespace PR = "http://schemas.openxmlformats.org/package/2006/relationships";
        static readonly XNamespace CT = "http://schemas.openxmlformats.org/package/2006/content-types";
        const string SlideRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
        const string SlideCT = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
        const long EmuPerPt = 12700;
        const long MinEmu = 914400, MaxEmu = 51206400;   // limites do PowerPoint: 1 a 56 polegadas

        static void WritePptx(string output, List<SlideImage> slides, string title)
        {
            // tamanho do slide = tamanho da primeira página (ajustado aos limites do PowerPoint)
            double sw = slides[0].WidthPt * EmuPerPt, sh = slides[0].HeightPt * EmuPerPt;
            double f = 1;
            if (Math.Max(sw, sh) > MaxEmu) f = MaxEmu / Math.Max(sw, sh);
            if (Math.Min(sw, sh) * f < MinEmu) f = MinEmu / Math.Min(sw, sh);
            long cx = Math.Min(MaxEmu, (long)(sw * f)), cy = Math.Min(MaxEmu, (long)(sh * f));

            byte[] baseBytes;
            using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream("base.pptx"))
            using (var ms = new MemoryStream())
            {
                rs.CopyTo(ms);
                baseBytes = ms.ToArray();
            }

            using (var fs = new FileStream(output, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                fs.Write(baseBytes, 0, baseBytes.Length);
                fs.Position = 0;
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Update))
                {
                    XDocument pres = ReadXml(zip, "ppt/presentation.xml");
                    XDocument presRels = ReadXml(zip, "ppt/_rels/presentation.xml.rels");
                    XDocument types = ReadXml(zip, "[Content_Types].xml");

                    XElement sldSz = pres.Root.Element(P + "sldSz");
                    sldSz.SetAttributeValue("cx", cx);
                    sldSz.SetAttributeValue("cy", cy);
                    sldSz.SetAttributeValue("type", null);

                    var sldIdLst = new XElement(P + "sldIdLst");
                    pres.Root.Element(P + "sldMasterIdLst").AddAfterSelf(sldIdLst);

                    bool hasPng = types.Root.Elements(CT + "Default").Any(e => (string)e.Attribute("Extension") == "png");
                    if (!hasPng)
                        types.Root.AddFirst(new XElement(CT + "Default", new XAttribute("Extension", "png"), new XAttribute("ContentType", "image/png")));

                    for (int i = 0; i < slides.Count; i++)
                    {
                        int n = i + 1;
                        SlideImage s = slides[i];
                        string rid = "rIdS" + n;
                        WriteBytes(zip, "ppt/media/pagina" + n + "." + s.Ext, s.Data);

                        // imagem ajustada ao slide, centralizada
                        double pw = s.WidthPt * EmuPerPt, ph = s.HeightPt * EmuPerPt;
                        double fit = Math.Min(cx / pw, cy / ph);
                        long iw = (long)(pw * fit), ih = (long)(ph * fit);
                        long ox = (cx - iw) / 2, oy = (cy - ih) / 2;

                        WriteText(zip, "ppt/slides/slide" + n + ".xml", SlideXml(n, ox, oy, iw, ih));
                        WriteText(zip, "ppt/slides/_rels/slide" + n + ".xml.rels",
                            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout7.xml\"/>" +
                            "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/pagina" + n + "." + s.Ext + "\"/>" +
                            "</Relationships>");

                        presRels.Root.Add(new XElement(PR + "Relationship",
                            new XAttribute("Id", rid), new XAttribute("Type", SlideRelType),
                            new XAttribute("Target", "slides/slide" + n + ".xml")));
                        sldIdLst.Add(new XElement(P + "sldId", new XAttribute("id", 255 + n), new XAttribute(R + "id", rid)));
                        types.Root.Add(new XElement(CT + "Override",
                            new XAttribute("PartName", "/ppt/slides/slide" + n + ".xml"), new XAttribute("ContentType", SlideCT)));
                    }

                    WriteXml(zip, "ppt/presentation.xml", pres);
                    WriteXml(zip, "ppt/_rels/presentation.xml.rels", presRels);
                    WriteXml(zip, "[Content_Types].xml", types);

                    // metadados: título e datas atuais
                    ZipArchiveEntry core = zip.GetEntry("docProps/core.xml");
                    if (core != null)
                    {
                        string xml;
                        using (var sr = new StreamReader(core.Open(), Encoding.UTF8)) xml = sr.ReadToEnd();
                        string now = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
                        xml = Regex.Replace(xml, "(<dcterms:(created|modified)[^>]*>)[^<]*(</dcterms:)", "${1}" + now + "${3}");
                        xml = xml.Replace("<dc:title/>", "<dc:title>" + System.Security.SecurityElement.Escape(title) + "</dc:title>");
                        WriteText(zip, "docProps/core.xml", xml);
                    }
                }
            }
        }

        static string SlideXml(int n, long x, long y, long w, long h)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                   "<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">" +
                   "<p:cSld><p:spTree>" +
                   "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>" +
                   "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>" +
                   "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"" + L.T("Página ", "Page ") + n + "\"/><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>" +
                   "<p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>" +
                   "<p:spPr><a:xfrm><a:off x=\"" + x + "\" y=\"" + y + "\"/><a:ext cx=\"" + w + "\" cy=\"" + h + "\"/></a:xfrm>" +
                   "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>" +
                   "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>";
        }

        static XDocument ReadXml(ZipArchive zip, string name)
        {
            using (Stream s = zip.GetEntry(name).Open()) return XDocument.Load(s);
        }

        static void WriteXml(ZipArchive zip, string name, XDocument doc)
        {
            ZipArchiveEntry old = zip.GetEntry(name);
            if (old != null) old.Delete();
            using (Stream s = zip.CreateEntry(name, CompressionLevel.Optimal).Open())
            using (var w = new StreamWriter(s, new UTF8Encoding(false)))
                doc.Save(w, SaveOptions.DisableFormatting);
        }

        static void WriteText(ZipArchive zip, string name, string text)
        {
            ZipArchiveEntry old = zip.GetEntry(name);
            if (old != null) old.Delete();
            using (Stream s = zip.CreateEntry(name, CompressionLevel.Optimal).Open())
            {
                byte[] b = new UTF8Encoding(false).GetBytes(text);
                s.Write(b, 0, b.Length);
            }
        }

        static void WriteBytes(ZipArchive zip, string name, byte[] data)
        {
            using (Stream s = zip.CreateEntry(name, CompressionLevel.NoCompression).Open())
                s.Write(data, 0, data.Length);
        }
    }
}
