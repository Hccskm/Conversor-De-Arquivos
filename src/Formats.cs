using System;
using System.IO;
using System.Linq;

namespace ConversorDeArquivos
{
    enum Fmt { PNG, ICO, WEBP, GIF, MP4, DOCX, PPTX, PDF }

    static class Formats
    {
        public static readonly Fmt[] All = { Fmt.PNG, Fmt.ICO, Fmt.WEBP, Fmt.GIF, Fmt.MP4, Fmt.DOCX, Fmt.PPTX, Fmt.PDF };

        /// <summary>Destinos possíveis para cada origem (o primeiro é o padrão).</summary>
        public static Fmt[] Targets(Fmt f)
        {
            switch (f)
            {
                case Fmt.PNG: return new[] { Fmt.ICO, Fmt.WEBP };
                case Fmt.ICO: return new[] { Fmt.PNG };
                case Fmt.WEBP: return new[] { Fmt.PNG };
                case Fmt.GIF: return new[] { Fmt.MP4 };
                case Fmt.MP4: return new[] { Fmt.GIF };
                case Fmt.DOCX: return new[] { Fmt.PDF };
                case Fmt.PPTX: return new[] { Fmt.PDF };
                default: return new[] { Fmt.DOCX, Fmt.PPTX };
            }
        }

        /// <summary>Origens que podem gerar o formato dado (o primeiro é o padrão).</summary>
        public static Fmt[] Sources(Fmt target)
        {
            return All.Where(s => Targets(s).Contains(target)).ToArray();
        }

        public static bool CanConvert(Fmt src, Fmt dst)
        {
            return Targets(src).Contains(dst);
        }

        public static string Desc(Fmt f)
        {
            switch (f)
            {
                case Fmt.PNG: return "Imagem";
                case Fmt.ICO: return "Ícone";
                case Fmt.WEBP: return "Imagem";
                case Fmt.GIF: return "Animação";
                case Fmt.MP4: return "Vídeo";
                case Fmt.DOCX: return "Word";
                case Fmt.PPTX: return "PowerPoint";
                default: return "Documento";
            }
        }

        public static string[] Exts(Fmt f)
        {
            switch (f)
            {
                case Fmt.PNG: return new[] { ".png" };
                case Fmt.ICO: return new[] { ".ico" };
                case Fmt.WEBP: return new[] { ".webp" };
                case Fmt.GIF: return new[] { ".gif" };
                case Fmt.MP4: return new[] { ".mp4", ".m4v", ".mov" };
                case Fmt.DOCX: return new[] { ".docx", ".doc" };
                case Fmt.PPTX: return new[] { ".pptx", ".ppt" };
                default: return new[] { ".pdf" };
            }
        }

        public static string OutExt(Fmt f)
        {
            return "." + f.ToString().ToLowerInvariant();
        }

        public static Fmt? FromPath(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            foreach (Fmt f in All)
                if (Exts(f).Contains(ext)) return f;
            return null;
        }

        public static string DialogFilter(Fmt f)
        {
            string pat = string.Join(";", Exts(f).Select(e => "*" + e).ToArray());
            return f + " - " + Desc(f) + " (" + pat + ")|" + pat + "|Todos os arquivos (*.*)|*.*";
        }

        /// <summary>Filtro com todos os formatos suportados (quando a origem ainda não foi escolhida).</summary>
        public static string DialogFilterAll()
        {
            string pat = string.Join(";", All.SelectMany(f => Exts(f)).Select(e => "*" + e).ToArray());
            string each = string.Join("|", All.Select(f => DialogFilter(f).Split('|')[0] + "|" + DialogFilter(f).Split('|')[1]).ToArray());
            return "Todos os formatos suportados|" + pat + "|" + each + "|Todos os arquivos (*.*)|*.*";
        }

        /// <summary>Mesma pasta e nome da entrada, nova extensão; nunca sobrescreve ("nome (1).ext").</summary>
        public static string FreeOutputPath(string input, Fmt target)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(input));
            string name = Path.GetFileNameWithoutExtension(input);
            string ext = OutExt(target);
            string p = Path.Combine(dir, name + ext);
            int i = 1;
            while (File.Exists(p))
            {
                p = Path.Combine(dir, name + " (" + i + ")" + ext);
                i++;
            }
            return p;
        }
    }
}
