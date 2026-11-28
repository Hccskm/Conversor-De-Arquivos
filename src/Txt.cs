using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ConversorDeArquivos
{
    /// <summary>
    /// Texto desenhado com o motor nativo do Windows (GDI/ClearType, via TextRenderer), que fica bem
    /// mais nítido que o DrawString do GDI+. Recebe coordenadas lógicas e converte para pixels reais.
    /// </summary>
    static class Txt
    {
        const TextFormatFlags Base = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        public const TextFormatFlags Center = Base | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
        public const TextFormatFlags Left = Base | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
        public const TextFormatFlags Right = Base | TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
        public const TextFormatFlags Ellipsis = TextFormatFlags.EndEllipsis;

        static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

        /// <summary>Fonte em pixels reais (tamanho inteiro, para o hinting ficar nítido).</summary>
        public static Font Device(Font logical, float k)
        {
            float px = (float)Math.Round(logical.Size * k);
            string key = logical.FontFamily.Name + "|" + logical.Style + "|" + px;
            Font f;
            if (!cache.TryGetValue(key, out f))
            {
                f = new Font(logical.FontFamily, px, logical.Style, GraphicsUnit.Pixel);
                cache[key] = f;
            }
            return f;
        }

        static Rectangle ToDevice(Graphics g, RectangleF r)
        {
            PointF[] pts = { r.Location, new PointF(r.Right, r.Bottom) };
            using (var m = g.Transform) m.TransformPoints(pts);
            return Rectangle.FromLTRB((int)Math.Round(pts[0].X), (int)Math.Round(pts[0].Y),
                                      (int)Math.Round(pts[1].X), (int)Math.Round(pts[1].Y));
        }

        /// <summary>Desenha texto num retângulo lógico (a escala vem da transformação do Graphics).</summary>
        public static void Draw(Graphics g, string text, Font logical, Color color, RectangleF r, float k, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, text, Device(logical, k), ToDevice(g, r), color, flags);
        }

        /// <summary>Largura do texto em unidades lógicas.</summary>
        public static float Width(string text, Font logical, float k)
        {
            return TextRenderer.MeasureText(text, Device(logical, k), Size.Empty, Base).Width / k;
        }
    }
}
