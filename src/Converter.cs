using System;
using System.IO;

namespace ConversorDeArquivos
{
    /// <summary>Converte arquivos de um formato para o par correspondente. Usar numa thread STA.</summary>
    sealed class Converter : IDisposable
    {
        readonly Fmt src, dst;
        Office office;

        public Converter(Fmt src, Fmt dst)
        {
            if (!Formats.CanConvert(src, dst)) throw new ArgumentException(L.T("Conversão não suportada.", "Unsupported conversion."));
            this.src = src;
            this.dst = dst;
        }

        /// <summary>Converte um arquivo e devolve o caminho do arquivo gerado.</summary>
        public string Convert(string input, Action<double> progress)
        {
            if (!File.Exists(input)) throw new FileNotFoundException(L.T("Arquivo não encontrado.", "File not found."), input);
            string output = Formats.FreeOutputPath(input, dst);
            Action<double> prog = progress ?? (p => { });
            try
            {
                switch (src)
                {
                    case Fmt.PNG:
                        if (dst == Fmt.WEBP) Webp.PngToWebp(input, output);
                        else IcoCodec.PngToIco(input, output);
                        break;
                    case Fmt.ICO: IcoCodec.IcoToPng(input, output); break;
                    case Fmt.WEBP:
                        if (dst == Fmt.MP4) Webp.WebpToMp4(input, output, prog);
                        else Webp.WebpToPng(input, output);
                        break;
                    case Fmt.GIF: Media.GifToMp4(input, output, prog); break;
                    case Fmt.MP4: Media.Mp4ToGif(input, output, prog); break;
                    case Fmt.DOCX: Off.Convert(Path.GetFullPath(input), output, true); break;
                    case Fmt.PPTX: Off.PowerPointToPdf(Path.GetFullPath(input), output); break;
                    case Fmt.PDF:
                        if (dst == Fmt.PPTX) PdfToPptx.Convert(input, output, prog);
                        else Off.Convert(Path.GetFullPath(input), output, false);
                        break;
                }
            }
            catch
            {
                try { if (File.Exists(output)) File.Delete(output); } catch { }
                throw;
            }
            if (!File.Exists(output) || new FileInfo(output).Length == 0)
                throw new Exception(L.T("O arquivo de saída não foi gerado.", "The output file was not created."));
            return output;
        }

        Office Off
        {
            get { return office ?? (office = new Office()); }
        }

        public void Dispose()
        {
            if (office != null) { office.Dispose(); office = null; }
        }
    }
}
