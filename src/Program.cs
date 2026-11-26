using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ConversorDeArquivos
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            L.Load();
            // Modo linha de comando (usado para testes): Conversor.exe --cli <arquivo>
            if (args.Length >= 2 && args[0] == "--cli")
            {
                Fmt? f = Formats.FromPath(args[1]);
                if (f == null) { Console.Error.WriteLine(L.T("Formato não suportado.", "Unsupported format.")); return 2; }
                Fmt to = Formats.Targets(f.Value)[0];
                if (args.Length >= 3) to = (Fmt)Enum.Parse(typeof(Fmt), args[2], true);
                try
                {
                    using (var c = new Converter(f.Value, to))
                        Console.WriteLine(c.Convert(args[1], null));
                    return 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
            }

            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                try { SetProcessDPIAware(); } catch { }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new MainForm();
            if (args.Length >= 2 && args[0] == "--render")
            {
                // Gera um PNG da tela (teste visual)
                form.RenderPreview(args[1], args.Length >= 3 ? args[2] : null);
                return 0;
            }
            if (args.Length >= 1 && System.IO.File.Exists(args[0])) form.LoadFiles(args);
            Application.Run(form);
            return 0;
        }
    }
}
