using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ConversorDeArquivos
{
    /// <summary>
    /// DOCX para PDF, PDF para DOCX e PPTX para PDF. Usa o Microsoft Word / PowerPoint
    /// (automação COM) e, se não estiverem instalados ou falharem, o LibreOffice em modo headless.
    /// Precisa rodar numa thread STA.
    /// </summary>
    sealed class Office : IDisposable
    {
        object word, ppt;
        bool wordUnavailable, pptUnavailable;
        bool filterRegistered;

        const int ppSaveAsPDF = 32;
        const int ppAlertsNone = 1;

        const int wdExportFormatPDF = 17;
        const int wdFormatDocumentDefault = 16;
        const int wdDoNotSaveChanges = 0;
        const int wdAlertsNone = 0;

        public void Convert(string input, string output, bool toPdf)
        {
            string wordError = null;
            if (!wordUnavailable)
            {
                try
                {
                    WordConvert(input, output, toPdf);
                    return;
                }
                catch (AppMissingException) { wordUnavailable = true; }
                catch (Exception ex)
                {
                    wordError = Unwrap(ex).Message;
                    ReleaseWord(); // se o Word travou, tenta uma instância nova no próximo arquivo
                }
            }

            string soffice = FindSoffice();
            if (soffice != null)
            {
                try { if (File.Exists(output)) File.Delete(output); } catch { }
                LibreConvert(soffice, input, output, toPdf);
                return;
            }
            if (wordError != null) throw new Exception(L.T("O Word não conseguiu converter: ", "Word could not convert the file: ") + wordError);
            throw new Exception(L.T("Para converter entre DOCX e PDF é preciso ter o Microsoft Word ou o LibreOffice instalado.", "Converting between DOCX and PDF requires Microsoft Word or LibreOffice to be installed."));
        }

        // ------------------------------------------------------------------ PowerPoint
        public void PowerPointToPdf(string input, string output)
        {
            string pptError = null;
            if (!pptUnavailable)
            {
                try
                {
                    PptConvert(input, output);
                    return;
                }
                catch (AppMissingException) { pptUnavailable = true; }
                catch (Exception ex)
                {
                    pptError = Unwrap(ex).Message;
                    ReleasePpt();
                }
            }

            string soffice = FindSoffice();
            if (soffice != null)
            {
                try { if (File.Exists(output)) File.Delete(output); } catch { }
                LibreConvert(soffice, input, output, true);
                return;
            }
            if (pptError != null) throw new Exception(L.T("O PowerPoint não conseguiu converter: ", "PowerPoint could not convert the file: ") + pptError);
            throw new Exception(L.T("Para converter PPTX em PDF é preciso ter o Microsoft PowerPoint ou o LibreOffice instalado.", "Converting PPTX to PDF requires Microsoft PowerPoint or LibreOffice to be installed."));
        }

        void PptConvert(string input, string output)
        {
            if (ppt == null)
            {
                Type t = Type.GetTypeFromProgID("PowerPoint.Application");
                if (t == null) throw new AppMissingException();
                RegisterFilter();
                ppt = Activator.CreateInstance(t);
                try { Set(ppt, "DisplayAlerts", ppAlertsNone); } catch { }
            }
            object list = null, pres = null;
            try
            {
                list = Get(ppt, "Presentations");
                // ReadOnly = msoTrue, Untitled = msoFalse, WithWindow = msoFalse (abre sem janela)
                pres = Call(list, "Open", new[] { "FileName", "ReadOnly", "Untitled", "WithWindow" }, input, -1, 0, 0);
                Call(pres, "SaveAs", new[] { "FileName", "FileFormat" }, output, ppSaveAsPDF);
            }
            finally
            {
                if (pres != null)
                {
                    try { Call(pres, "Close", new string[0]); } catch { }
                    Marshal.ReleaseComObject(pres);
                }
                if (list != null) Marshal.ReleaseComObject(list);
            }
        }

        void ReleasePpt()
        {
            if (ppt == null) return;
            try
            {
                // O PowerPoint é instância única: só fecha se o usuário não tiver nenhuma apresentação aberta
                object list = Get(ppt, "Presentations");
                int open = System.Convert.ToInt32(Get(list, "Count"));
                Marshal.ReleaseComObject(list);
                if (open == 0) Call(ppt, "Quit", new string[0]);
            }
            catch { }
            try { Marshal.FinalReleaseComObject(ppt); } catch { }
            ppt = null;
        }

        void RegisterFilter()
        {
            if (!filterRegistered) { MessageFilter.Register(); filterRegistered = true; }
        }

        // ------------------------------------------------------------------ Word
        class AppMissingException : Exception { }

        void EnsureWord()
        {
            if (word != null) return;
            Type t = Type.GetTypeFromProgID("Word.Application");
            if (t == null) throw new AppMissingException();
            RegisterFilter();
            word = Activator.CreateInstance(t);
            Set(word, "Visible", false);
            Set(word, "DisplayAlerts", wdAlertsNone);
            try { Set(word, "ScreenUpdating", false); } catch { }
        }

        void WordConvert(string input, string output, bool toPdf)
        {
            EnsureWord();
            RegistryKey optKey = null;
            object prevWarn = null;
            if (!toPdf)
            {
                // Evita o aviso "O Word converterá o PDF em um documento editável..." (restaurado no final)
                try
                {
                    string ver = System.Convert.ToString(Get(word, "Version"));
                    optKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Office\" + ver + @"\Word\Options");
                    prevWarn = optKey.GetValue("DisableConvertPdfWarning");
                    optKey.SetValue("DisableConvertPdfWarning", 1, RegistryValueKind.DWord);
                }
                catch { optKey = null; }
            }

            object docs = null, doc = null;
            try
            {
                docs = Get(word, "Documents");
                doc = Call(docs, "Open",
                    new[] { "FileName", "ConfirmConversions", "ReadOnly", "AddToRecentFiles", "Visible" },
                    input, false, true, false, false);
                if (toPdf)
                {
                    Call(doc, "ExportAsFixedFormat",
                        new[] { "OutputFileName", "ExportFormat", "OpenAfterExport", "OptimizeFor", "CreateBookmarks", "DocStructureTags" },
                        output, wdExportFormatPDF, false, 0, 1, true);
                }
                else
                {
                    try
                    {
                        Call(doc, "SaveAs2", new[] { "FileName", "FileFormat", "AddToRecentFiles" }, output, wdFormatDocumentDefault, false);
                    }
                    catch (Exception first)
                    {
                        // Word 2007 não tem SaveAs2
                        try { Call(doc, "SaveAs", new[] { "FileName", "FileFormat", "AddToRecentFiles" }, output, wdFormatDocumentDefault, false); }
                        catch { throw first; }
                    }
                }
            }
            finally
            {
                if (doc != null)
                {
                    try { Call(doc, "Close", new[] { "SaveChanges" }, wdDoNotSaveChanges); } catch { }
                    Marshal.ReleaseComObject(doc);
                }
                if (docs != null) Marshal.ReleaseComObject(docs);
                if (optKey != null)
                {
                    try
                    {
                        if (prevWarn == null) optKey.DeleteValue("DisableConvertPdfWarning", false);
                        else optKey.SetValue("DisableConvertPdfWarning", prevWarn);
                    }
                    catch { }
                    optKey.Close();
                }
            }
        }

        void ReleaseWord()
        {
            if (word == null) return;
            try
            {
                // Só fecha o Word se não houver nenhum outro documento aberto nele
                object docs = Get(word, "Documents");
                int open = System.Convert.ToInt32(Get(docs, "Count"));
                Marshal.ReleaseComObject(docs);
                if (open == 0) Call(word, "Quit", new[] { "SaveChanges" }, wdDoNotSaveChanges);
            }
            catch { }
            try { Marshal.FinalReleaseComObject(word); } catch { }
            word = null;
        }

        public void Dispose()
        {
            ReleaseWord();
            ReleasePpt();
            if (filterRegistered) { MessageFilter.Revoke(); filterRegistered = false; }
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        static object Get(object o, string name)
        {
            return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null);
        }

        static void Set(object o, string name, object value)
        {
            o.GetType().InvokeMember(name, BindingFlags.SetProperty, null, o, new[] { value });
        }

        static object Call(object o, string name, string[] names, params object[] args)
        {
            return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args, null, null, names);
        }

        static Exception Unwrap(Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            return ex;
        }

        // ------------------------------------------------------------------ LibreOffice
        static string FindSoffice()
        {
            var roots = new List<string>();
            foreach (string v in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" })
            {
                string r = Environment.GetEnvironmentVariable(v);
                if (!string.IsNullOrEmpty(r) && !roots.Contains(r)) roots.Add(r);
            }
            var candidates = new List<string>();
            foreach (string r in roots)
            {
                candidates.Add(Path.Combine(r, @"LibreOffice\program\soffice.com"));
                candidates.Add(Path.Combine(r, @"LibreOffice\program\soffice.exe"));
            }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\soffice.exe"))
                {
                    string p = k == null ? null : k.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(p))
                    {
                        candidates.Insert(0, p);
                        candidates.Insert(0, Path.ChangeExtension(p, ".com"));
                    }
                }
            }
            catch { }
            return candidates.FirstOrDefault(File.Exists);
        }

        static void LibreConvert(string soffice, string input, string output, bool toPdf)
        {
            string outDir = Path.Combine(Path.GetTempPath(), "conversor_lo_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outDir);
            try
            {
                string profile = new Uri(Path.Combine(Path.GetTempPath(), "conversor_lo_perfil")).AbsoluteUri;
                string args = "\"-env:UserInstallation=" + profile + "\" --headless --norestore --nolockcheck --nodefault " +
                              (toPdf ? "--convert-to pdf " : "--infilter=\"writer_pdf_import\" --convert-to docx:\"MS Word 2007 XML\" ") +
                              "--outdir \"" + outDir + "\" \"" + input + "\"";
                var psi = new ProcessStartInfo(soffice, args) { UseShellExecute = false, CreateNoWindow = true };
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(10 * 60 * 1000))
                    {
                        try { p.Kill(); } catch { }
                        throw new Exception(L.T("O LibreOffice demorou demais para converter.", "LibreOffice took too long to convert."));
                    }
                }
                string produced = Directory.GetFiles(outDir).FirstOrDefault();
                if (produced == null) throw new Exception(L.T("O LibreOffice não gerou o arquivo de saída.", "LibreOffice did not create the output file."));
                File.Move(produced, output);
            }
            finally
            {
                try { Directory.Delete(outDir, true); } catch { }
            }
        }
    }

    // Repete chamadas COM recusadas enquanto o Word está ocupado (RPC_E_CALL_REJECTED)
    [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOleMessageFilter
    {
        [PreserveSig] int HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo);
        [PreserveSig] int RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType);
        [PreserveSig] int MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType);
    }

    sealed class MessageFilter : IOleMessageFilter
    {
        [DllImport("ole32.dll")]
        static extern int CoRegisterMessageFilter(IOleMessageFilter newFilter, out IOleMessageFilter oldFilter);

        public static void Register()
        {
            try { IOleMessageFilter old; CoRegisterMessageFilter(new MessageFilter(), out old); } catch { }
        }

        public static void Revoke()
        {
            try { IOleMessageFilter old; CoRegisterMessageFilter(null, out old); } catch { }
        }

        int IOleMessageFilter.HandleInComingCall(int dwCallType, IntPtr hTaskCaller, int dwTickCount, IntPtr lpInterfaceInfo) { return 0; }

        int IOleMessageFilter.RetryRejectedCall(IntPtr hTaskCallee, int dwTickCount, int dwRejectType)
        {
            if (dwRejectType == 2 && dwTickCount < 120000) return 150; // tenta de novo em 150 ms
            return -1;
        }

        int IOleMessageFilter.MessagePending(IntPtr hTaskCallee, int dwTickCount, int dwPendingType) { return 2; }
    }
}
