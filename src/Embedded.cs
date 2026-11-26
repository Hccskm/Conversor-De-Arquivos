using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ConversorDeArquivos
{
    /// <summary>
    /// Extrai os binários embutidos (ffmpeg, pdfium, libwebp) para %LOCALAPPDATA%\ConversorDeArquivos
    /// uma única vez por versão e carrega as DLLs nativas.
    /// </summary>
    static class Embedded
    {
        static readonly object Lock = new object();

        public static bool IsWindows
        {
            get { return Environment.OSVersion.Platform == PlatformID.Win32NT; }
        }

        /// <summary>Extrai "fileName.gz" para uma pasta própria e devolve o caminho completo de fileName.</summary>
        public static string Extract(string fileName)
        {
            lock (Lock)
            {
                using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(fileName + ".gz"))
                {
                    if (rs == null) throw new Exception(L.T("Componente embutido não encontrado: ", "Embedded component not found: ") + fileName);
                    string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConversorDeArquivos");
                    string dir = Path.Combine(root, Path.GetFileNameWithoutExtension(fileName) + "_" + rs.Length.ToString("x"));
                    Directory.CreateDirectory(dir);
                    string target = Path.Combine(dir, fileName);
                    if (File.Exists(target)) return target;
                    string tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (var gz = new GZipStream(rs, CompressionMode.Decompress))
                    using (FileStream fs = File.Create(tmp))
                        gz.CopyTo(fs);
                    try { File.Move(tmp, target); }
                    catch
                    {
                        if (!File.Exists(target)) throw;
                        try { File.Delete(tmp); } catch { }
                    }
                    return target;
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryW(string path);

        /// <summary>Garante que a DLL nativa está carregada (no Windows). Em outros sistemas usa a do sistema.</summary>
        public static void LoadNative(string dllName)
        {
            if (!IsWindows) return;
            string path = Extract(dllName);
            if (LoadLibraryW(path) == IntPtr.Zero)
                throw new Exception(L.T("Não foi possível carregar ", "Could not load ") + dllName + L.T(" (erro ", " (error ") + Marshal.GetLastWin32Error() + ").");
        }
    }
}
