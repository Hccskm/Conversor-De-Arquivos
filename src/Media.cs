using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace ConversorDeArquivos
{
    /// <summary>GIF para MP4 e MP4 para GIF usando o ffmpeg que vai embutido no executável.</summary>
    static class Media
    {
        static string ffmpegPath;
        static readonly object Lock = new object();

        const string GifScale = "scale='if(gte(iw,ih),min(720,iw),-2)':'if(gte(iw,ih),-2,min(720,ih))':flags=lanczos";

        public static void GifToMp4(string input, string output, Action<double> progress)
        {
            string args = "-hide_banner -nostdin -y -i " + Q(input) +
                          " -map 0:v:0 -an -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2:flags=lanczos,format=yuv420p\"" +
                          " -c:v libx264 -preset medium -crf 18 -movflags +faststart " + Q(output);
            Run(args, progress);
        }

        /// <summary>
        /// Codifica quadros BGR (24 bits) enviados pela entrada padrão do ffmpeg como MP4 (H.264).
        /// "writer" escreve os quadros no stream; o ffmpeg lê enquanto eles chegam.
        /// </summary>
        public static void RawBgrToMp4(int width, int height, int fps, string output, Action<Stream> writer)
        {
            string args = "-hide_banner -y -f rawvideo -pix_fmt bgr24 -video_size " + width + "x" + height +
                          " -framerate " + fps + " -i pipe:0" +
                          " -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2:flags=lanczos,format=yuv420p\"" +
                          " -c:v libx264 -preset medium -crf 18 -movflags +faststart " + Q(output);
            Run(args, null, writer);
        }

        public static void Mp4ToGif(string input, string output, Action<double> progress)
        {
            // Duas passadas: 1) paleta otimizada de 256 cores, 2) GIF com dithering usando essa paleta
            string pal = Path.Combine(Path.GetTempPath(), "conversor_pal_" + Guid.NewGuid().ToString("N") + ".raw");
            try
            {
                string a1 = "-hide_banner -nostdin -y -i " + Q(input) +
                            " -map 0:v:0 -an -vf \"fps=20," + GifScale + ",palettegen=stats_mode=diff\"" +
                            " -frames:v 1 -f rawvideo -pix_fmt rgba " + Q(pal);
                Run(a1, p => progress(p * 0.4));

                string a2 = "-hide_banner -nostdin -y -i " + Q(input) +
                            " -f rawvideo -pix_fmt rgba -video_size 16x16 -i " + Q(pal) +
                            " -filter_complex \"[0:v:0]fps=20," + GifScale + "[v];[v][1:v]paletteuse=dither=sierra2_4a:diff_mode=rectangle\"" +
                            " -an -loop 0 -f gif " + Q(output);
                Run(a2, p => progress(0.4 + p * 0.6));
            }
            finally
            {
                try { if (File.Exists(pal)) File.Delete(pal); } catch { }
            }
        }

        static string Q(string path) { return "\"" + path + "\""; }

        static string FfmpegExe
        {
            get
            {
                lock (Lock)
                {
                    if (ffmpegPath == null) ffmpegPath = ExtractFfmpeg();
                    return ffmpegPath;
                }
            }
        }

        static string ExtractFfmpeg()
        {
            string over = Environment.GetEnvironmentVariable("CONVERSOR_FFMPEG");
            if (!string.IsNullOrEmpty(over)) return over;
            return Embedded.Extract("ffmpeg.exe");
        }

        static void Run(string args, Action<double> progress, Action<Stream> stdin = null)
        {
            var psi = new ProcessStartInfo(FfmpegExe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = false,
                RedirectStandardInput = stdin != null,
                StandardErrorEncoding = Encoding.UTF8
            };
            var tail = new Queue<string>();
            double duration = -1;
            using (Process p = Process.Start(psi))
            {
                // stderr é lido numa thread própria para o ffmpeg nunca travar esperando
                var reader = new System.Threading.Thread(() =>
                {
                    string line;
                    while ((line = p.StandardError.ReadLine()) != null)
                    {
                        if (line.Trim().Length == 0) continue;
                        lock (tail)
                        {
                            tail.Enqueue(line);
                            if (tail.Count > 12) tail.Dequeue();
                        }
                        int di = line.IndexOf("Duration: ", StringComparison.Ordinal);
                        if (di >= 0 && duration < 0)
                        {
                            double t = ParseTime(line.Substring(di + 10));
                            if (t > 0) duration = t;
                        }
                        int ti = line.LastIndexOf("time=", StringComparison.Ordinal);
                        if (ti >= 0 && duration > 0 && progress != null)
                        {
                            double t = ParseTime(line.Substring(ti + 5));
                            if (t >= 0) progress(Math.Min(1.0, t / duration));
                        }
                    }
                }) { IsBackground = true };
                reader.Start();

                Exception writeError = null;
                if (stdin != null)
                {
                    try
                    {
                        using (Stream input = p.StandardInput.BaseStream) stdin(input);
                    }
                    catch (IOException ex) { writeError = ex; }   // o ffmpeg fechou a entrada (erro abaixo)
                }
                p.WaitForExit();
                reader.Join(5000);
                if (p.ExitCode != 0 || writeError != null)
                {
                    string log;
                    lock (tail) log = string.Join("\n", tail.ToArray());
                    throw new Exception(L.T("o ffmpeg falhou (código ", "ffmpeg failed (code ") + p.ExitCode + ").\n\n" + log);
                }
            }
            if (progress != null) progress(1.0);
        }

        static double ParseTime(string s)
        {
            // formato HH:MM:SS.xx
            int end = 0;
            while (end < s.Length && (char.IsDigit(s[end]) || s[end] == ':' || s[end] == '.')) end++;
            string[] parts = s.Substring(0, end).Split(':');
            if (parts.Length != 3) return -1;
            double h, m, sec;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out h)) return -1;
            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out m)) return -1;
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out sec)) return -1;
            return h * 3600 + m * 60 + sec;
        }
    }
}
