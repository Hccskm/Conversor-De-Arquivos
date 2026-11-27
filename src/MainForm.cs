using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ConversorDeArquivos
{
    sealed class MainForm : Form
    {
        // ------------------------------------------------------------------ layout (unidades lógicas a 96 dpi)
        const float W = 720, H = 470;
        static readonly RectangleF CardL = new RectangleF(134, 52, 156, 168);
        static readonly RectangleF CardR = new RectangleF(430, 52, 156, 168);
        static readonly PointF SwapC = new PointF(360, 124);
        const float SwapR = 21;
        static readonly RectangleF DdL = new RectangleF(134, 238, 156, 38);
        static readonly RectangleF DdR = new RectangleF(430, 238, 156, 38);
        static readonly RectangleF Btn = new RectangleF(255, 306, 210, 46);
        const float StatusY = 374;

        // ------------------------------------------------------------------ cores
        static readonly Color Bg = Color.FromArgb(28, 26, 27);
        static readonly Color Red = Color.FromArgb(224, 70, 79);
        static readonly Color TextMain = Color.FromArgb(243, 241, 243);
        static readonly Color TextDim = Color.FromArgb(142, 139, 142);
        static readonly Color TextFaint = Color.FromArgb(96, 93, 96);
        static readonly Color OkColor = Color.FromArgb(132, 214, 160);
        static readonly Color ErrColor = Color.FromArgb(240, 110, 118);

        enum Hit { None, CardL, ChevL, CardR, Swap, DdL, DdR, Btn, Link, LangPt, LangEn }

        readonly float k;
        Fmt? src, dst;                 // null = nada escolhido ainda (tela inicial)
        List<string> files = new List<string>();
        volatile bool busy;
        double progress = -1;           // -1 = indeterminado
        string status;
        Color statusColor;
        string lastOutput;
        RectangleF linkRect = RectangleF.Empty;
        Hit hover = Hit.None;
        bool dragOver;
        int menuSide = -1;              // -1 nenhum, 0 esquerda, 1 direita

        float swapAngle, swapFrom;
        int swapStart;
        bool swapAnimating;
        float phase;
        int lastTick;

        readonly System.Windows.Forms.Timer anim = new System.Windows.Forms.Timer { Interval = 15 };
        readonly ToolStripDropDown menu;
        readonly FormatList menuList;

        readonly Font fLabel, fSub, fDd, fDdDesc, fTo, fBtn, fStatus, fLink, fFoot, fLang;

        static string DefaultHint
        {
            get { return L.T("Clique no card da esquerda ou arraste arquivos para a janela", "Click the left card or drag files onto the window"); }
        }

        static string WindowTitle
        {
            get { return L.T("Conversor de Arquivos", "File Converter"); }
        }

        // seletor de idioma no canto superior direito
        static readonly RectangleF LangBox = new RectangleF(W - 88, 12, 74, 26);
        static readonly RectangleF LangPtR = new RectangleF(W - 85, 15, 33, 20);
        static readonly RectangleF LangEnR = new RectangleF(W - 50, 15, 33, 20);

        public MainForm()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            // DPI lido da tela (e não da janela): chamar CreateGraphics() aqui criaria a janela antes
            // de definir StartPosition, e o Windows a abriria na posição padrão (canto da tela)
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = Math.Max(1f, g.DpiX / 96f);

            Text = WindowTitle;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            ClientSize = new Size((int)Math.Round(W * k), (int)Math.Round(H * k));
            AllowDrop = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            fLabel = MakeFont("Segoe UI", 20f, FontStyle.Bold);
            fSub = MakeFont("Segoe UI", 11.5f, FontStyle.Regular);
            fDd = MakeFont("Segoe UI Semibold", 13.5f, FontStyle.Regular);
            fDdDesc = MakeFont("Segoe UI", 12.5f, FontStyle.Regular);
            fTo = MakeFont("Segoe UI Semibold", 10f, FontStyle.Regular);
            fBtn = MakeFont("Segoe UI Semibold", 15f, FontStyle.Regular);
            fStatus = MakeFont("Segoe UI", 12.5f, FontStyle.Regular);
            fLink = MakeFont("Segoe UI", 12.5f, FontStyle.Underline);
            fFoot = MakeFont("Segoe UI", 11f, FontStyle.Regular);
            fLang = MakeFont("Segoe UI Semibold", 10.5f, FontStyle.Regular);

            menuList = new FormatList
            {
                K = k,
                MainFont = MakeFont("Segoe UI Semibold", 13.5f * k, FontStyle.Regular),
                DescFont = MakeFont("Segoe UI", 12.5f * k, FontStyle.Regular),
                Size = new Size((int)Math.Round(DdL.Width * k), (int)Math.Round((34 * Formats.All.Length + 10) * k))
            };
            var host = new ToolStripControlHost(menuList)
            {
                AutoSize = false,
                Size = menuList.Size,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            menu = new ToolStripDropDown { Padding = Padding.Empty, AutoSize = true, BackColor = FormatList.Bg };
            menu.Items.Add(host);
            menu.Closed += (s, e) => { menuSide = -1; Invalidate(); };
            menuList.Picked += f =>
            {
                bool left = menuSide == 0;
                menu.Close();
                if (left) SetSource(f); else SetTarget(f);
            };

            anim.Tick += OnAnimTick;
            SetStatus(DefaultHint, TextDim);
        }

        static Font MakeFont(string family, float px, FontStyle style)
        {
            try
            {
                var f = new Font(family, px, style, GraphicsUnit.Pixel);
                if (f.Name == family || family.StartsWith(f.Name)) return f;
                f.Dispose();
            }
            catch { }
            FontStyle st = style;
            if (family.EndsWith("Semibold")) st |= FontStyle.Bold;
            return new Font(FontFamily.GenericSansSerif, px, st, GraphicsUnit.Pixel);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CenterToScreen();   // centraliza no monitor onde está o mouse
        }

        // ------------------------------------------------------------------ barra de título escura (Windows 10/11)
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4);
                int caption = ColorTranslator.ToWin32(Bg);
                DwmSetWindowAttribute(Handle, 35, ref caption, 4);
                int text = ColorTranslator.ToWin32(Color.FromArgb(220, 218, 220));
                DwmSetWindowAttribute(Handle, 36, ref text, 4);
            }
            catch { }
        }

        // ------------------------------------------------------------------ estado
        public void LoadFiles(IEnumerable<string> paths)
        {
            if (busy) return;
            List<string> list = paths.Where(File.Exists).Select(Path.GetFullPath).Distinct().ToList();
            Fmt? first = null;
            foreach (string p in list) { first = Formats.FromPath(p); if (first != null) break; }
            if (first == null)
            {
                SetStatus(L.T("Formato não suportado. Use PNG, ICO, WEBP, GIF, MP4, DOCX, PPTX ou PDF.", "Unsupported format. Use PNG, ICO, WEBP, GIF, MP4, DOCX, PPTX or PDF."), ErrColor);
                return;
            }
            src = first.Value;
            if (dst == null || !Formats.CanConvert(src.Value, dst.Value)) dst = Formats.Targets(src.Value)[0];
            files = list.Where(p => Formats.FromPath(p) == src).ToList();
            lastOutput = null;
            int skipped = list.Count - files.Count;
            string msg = files.Count == 1 ? L.T("Pronto para converter: ", "Ready to convert: ") + Path.GetFileName(files[0])
                                          : files.Count + L.T(" arquivos prontos para converter", " files ready to convert");
            if (skipped > 0) msg += " (" + skipped + L.T(" ignorado(s), formato diferente)", " skipped, different format)");
            SetStatus(msg, TextDim);
        }

        void SetSource(Fmt f)
        {
            if (busy || f == src) return;
            src = f;
            if (dst == null || !Formats.CanConvert(f, dst.Value)) dst = Formats.Targets(f)[0];
            ClearIfMismatch();
        }

        void SetTarget(Fmt f)
        {
            if (busy || f == dst) return;
            dst = f;
            if (src == null || !Formats.CanConvert(src.Value, f)) src = Formats.Sources(f)[0];
            ClearIfMismatch();
        }

        void ClearIfMismatch()
        {
            if (files.Count > 0 && files.Any(p => Formats.FromPath(p) != src))
            {
                files.Clear();
                lastOutput = null;
                SetStatus(DefaultHint, TextDim);
            }
            Invalidate();
        }

        void DoSwap()
        {
            if (busy) return;
            Fmt? t = src; src = dst; dst = t;
            ClearIfMismatch();
            swapFrom = swapAngle % 360f;
            swapStart = Environment.TickCount;
            swapAnimating = true;
            StartAnim();
        }

        void SetStatus(string text, Color color)
        {
            status = text;
            statusColor = color;
            Invalidate();
        }

        void PickFiles()
        {
            if (busy) return;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = src == null ? L.T("Escolher arquivo(s)", "Choose file(s)") : L.T("Escolher arquivo(s) ", "Choose file(s) ") + src;
                dlg.Filter = src == null ? Formats.DialogFilterAll() : Formats.DialogFilter(src.Value);
                dlg.Multiselect = true;
                if (files.Count > 0) dlg.InitialDirectory = Path.GetDirectoryName(files[0]);
                if (dlg.ShowDialog(this) == DialogResult.OK) LoadFiles(dlg.FileNames);
            }
        }

        void ShowMenu(bool left)
        {
            if (busy) return;
            menuSide = left ? 0 : 1;
            RectangleF dd = left ? DdL : DdR;
            menuList.Current = left ? src : dst;
            // na lista de destino, os formatos que não saem da origem atual ficam apagados
            menuList.Highlight = left || src == null ? null : Formats.Targets(src.Value);
            menuList.ResetHover();
            Invalidate();
            menu.Show(this, new Point((int)Math.Round(dd.X * k), (int)Math.Round((dd.Bottom + 6) * k)));
        }

        void SetLanguage(bool english)
        {
            if (busy || L.En == english) return;
            L.Set(english);
            Text = WindowTitle;
            if (lastOutput != null)
                SetStatus(L.T("Pronto! Salvo como ", "Done! Saved as ") + Path.GetFileName(lastOutput), OkColor);
            else if (files.Count > 0)
                SetStatus(files.Count == 1 ? L.T("Pronto para converter: ", "Ready to convert: ") + Path.GetFileName(files[0])
                                           : files.Count + L.T(" arquivos prontos para converter", " files ready to convert"), TextDim);
            else SetStatus(DefaultHint, TextDim);
            Invalidate();
        }

        void OpenFolder()
        {
            if (lastOutput == null) return;
            try { Process.Start("explorer.exe", "/select,\"" + lastOutput + "\""); } catch { }
        }

        // ------------------------------------------------------------------ conversão
        void StartConvert()
        {
            if (busy || files.Count == 0 || src == null || dst == null) return;
            busy = true;
            progress = -1;
            lastOutput = null;
            List<string> job = files.ToList();
            Fmt s = src.Value, d = dst.Value;
            SetStatus(job.Count == 1 ? L.T("Convertendo ", "Converting ") + Path.GetFileName(job[0]) + "..." : L.T("Convertendo 1 de ", "Converting 1 of ") + job.Count + "...", TextDim);
            StartAnim();
            var th = new Thread(() => Work(job, s, d)) { IsBackground = true, Name = "Conversao" };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }

        void Work(List<string> job, Fmt s, Fmt d)
        {
            var outputs = new List<string>();
            var errors = new List<string>();
            try
            {
                using (var conv = new Converter(s, d))
                {
                    for (int i = 0; i < job.Count; i++)
                    {
                        int idx = i;
                        if (job.Count > 1) Ui(() => SetStatus(L.T("Convertendo ", "Converting ") + (idx + 1) + L.T(" de ", " of ") + job.Count + "...", TextDim));
                        try
                        {
                            outputs.Add(conv.Convert(job[i], p => { progress = (idx + p) / job.Count; }));
                        }
                        catch (Exception ex)
                        {
                            errors.Add(Path.GetFileName(job[i]) + ": " + Inner(ex).Message);
                        }
                    }
                }
            }
            catch (Exception ex) { errors.Add(Inner(ex).Message); }
            Ui(() => Finish(outputs, errors));
        }

        static Exception Inner(Exception ex)
        {
            while (ex is System.Reflection.TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            return ex;
        }

        void Ui(Action a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { }
        }

        void Finish(List<string> outputs, List<string> errors)
        {
            busy = false;
            progress = -1;
            if (outputs.Count > 0) lastOutput = outputs[outputs.Count - 1];
            if (errors.Count == 0)
            {
                SetStatus(outputs.Count == 1 ? L.T("Pronto! Salvo como ", "Done! Saved as ") + Path.GetFileName(lastOutput)
                                             : L.T("Pronto! ", "Done! ") + outputs.Count + L.T(" arquivos convertidos.", " files converted."), OkColor);
            }
            else
            {
                SetStatus(outputs.Count > 0 ? outputs.Count + L.T(" convertido(s), ", " converted, ") + errors.Count + L.T(" com erro.", " failed.")
                                            : L.T("Não foi possível converter.", "Could not convert."), ErrColor);
                MessageBox.Show(this, string.Join("\n\n", errors.ToArray()), L.T("Erro na conversão", "Conversion error"),
                                MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing &&
                MessageBox.Show(this, L.T("Uma conversão está em andamento. Fechar mesmo assim?", "A conversion is in progress. Close anyway?"), WindowTitle,
                                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                e.Cancel = true;
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ animação
        void StartAnim()
        {
            lastTick = Environment.TickCount;
            if (!anim.Enabled) anim.Start();
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            int now = Environment.TickCount;
            float dt = (now - lastTick) / 1000f;
            lastTick = now;
            phase += dt;
            if (swapAnimating)
            {
                float t = (now - swapStart) / 340f;
                if (t >= 1f) { t = 1f; swapAnimating = false; }
                float ease = 1f - (float)Math.Pow(1 - t, 3);
                swapAngle = swapFrom + 180f * ease;
            }
            if (!busy && !swapAnimating) anim.Stop();
            Invalidate();
        }

        // ------------------------------------------------------------------ mouse / teclado / arrastar
        Hit HitTest(PointF p)
        {
            if (busy) return Hit.None;
            if (LangPtR.Contains(p)) return Hit.LangPt;
            if (LangEnR.Contains(p)) return Hit.LangEn;
            RectangleF chev = new RectangleF(CardL.Right - 34, CardL.Bottom - 30, 30, 26);
            if (chev.Contains(p)) return Hit.ChevL;
            if (CardL.Contains(p)) return Hit.CardL;
            if (CardR.Contains(p)) return Hit.CardR;
            float dx = p.X - SwapC.X, dy = p.Y - SwapC.Y;
            if (dx * dx + dy * dy <= (SwapR + 4) * (SwapR + 4)) return Hit.Swap;
            if (DdL.Contains(p)) return Hit.DdL;
            if (DdR.Contains(p)) return Hit.DdR;
            if (Btn.Contains(p) && files.Count > 0) return Hit.Btn;
            if (lastOutput != null && linkRect.Contains(p)) return Hit.Link;
            return Hit.None;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hit h = HitTest(new PointF(e.X / k, e.Y / k));
            if (h != hover) { hover = h; Invalidate(); }
            Cursor = h != Hit.None ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != Hit.None) { hover = Hit.None; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            switch (HitTest(new PointF(e.X / k, e.Y / k)))
            {
                case Hit.CardL: PickFiles(); break;
                case Hit.ChevL:
                case Hit.DdL: ShowMenu(true); break;
                case Hit.CardR:
                case Hit.DdR: ShowMenu(false); break;
                case Hit.Swap: DoSwap(); break;
                case Hit.Btn: StartConvert(); break;
                case Hit.Link: OpenFolder(); break;
                case Hit.LangPt: SetLanguage(false); break;
                case Hit.LangEn: SetLanguage(true); break;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter) { StartConvert(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.O) { PickFiles(); e.Handled = true; }
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (!busy && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                dragOver = true;
                Invalidate();
            }
            else e.Effect = DragDropEffects.None;
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            dragOver = false;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            dragOver = false;
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null) LoadFiles(paths);
            Invalidate();
        }

        // ------------------------------------------------------------------ desenho
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintAll(e.Graphics);
        }

        void PaintAll(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(Bg);
            GraphicsState st = g.Save();
            g.ScaleTransform(k, k);

            DrawBackground(g);
            DrawConnectors(g);
            DrawCard(g, CardL, src, L.T("Origem", "Source"), false, hover == Hit.CardL || hover == Hit.ChevL || dragOver, hover == Hit.ChevL, LeftSub());
            DrawCard(g, CardR, dst, L.T("Destino", "Target"), true, hover == Hit.CardR, hover == Hit.CardR, RightSub());
            DrawSwap(g, hover == Hit.Swap);
            DrawDropdown(g, DdL, src, L.T("Converter de", "Convert from"), hover == Hit.DdL || hover == Hit.ChevL, menuSide == 0);
            DrawDropdown(g, DdR, dst, L.T("Converter para", "Convert to"), hover == Hit.DdR || hover == Hit.CardR, menuSide == 1);
            DrawButton(g, hover == Hit.Btn);
            DrawStatus(g);
            DrawLangToggle(g);

            g.Restore(st);
        }

        string LeftSub()
        {
            if (files.Count == 0) return L.T("Clique para escolher", "Click to choose");
            if (files.Count == 1) return Path.GetFileName(files[0]);
            return files.Count + L.T(" arquivos", " files");
        }

        string RightSub()
        {
            if (files.Count == 0) return L.T("Arquivo convertido", "Converted file");
            if (files.Count == 1 && dst != null) return Path.GetFileNameWithoutExtension(files[0]) + Formats.OutExt(dst.Value);
            return files.Count + L.T(" arquivos", " files");
        }

        void DrawBackground(Graphics g)
        {
            // brilho vermelho atrás do card de destino
            RectangleF glow = RectangleF.Inflate(CardR, 110, 100);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(glow);
                using (var br = new PathGradientBrush(path))
                {
                    br.CenterPoint = new PointF(CardR.X + CardR.Width / 2, CardR.Y + CardR.Height / 2);
                    br.CenterColor = Color.FromArgb(16, 210, 55, 66);
                    br.SurroundColors = new[] { Color.FromArgb(0, 210, 55, 66) };
                    g.FillPath(br, path);
                }
            }
            // um círculo centralizado na janela, cortado ao meio por uma linha vertical
            const float R = 196f;
            float cx = W / 2, cy = H / 2;
            using (var pen = new Pen(Color.FromArgb(20, 255, 255, 255), 1f))
            {
                g.DrawEllipse(pen, cx - R, cy - R, 2 * R, 2 * R);

                // a linha passa "por trás" do botão de troca, do rótulo PARA e do texto de status
                bool hasLink = lastOutput != null && !busy;
                float[][] gaps =
                {
                    new[] { SwapC.Y - SwapR - 7, SwapC.Y + SwapR + 34 },
                    new[] { StatusY - 4, StatusY + (hasLink ? 50 : 26) },
                    new[] { H - 37, H - 11 }
                };
                // vai do topo até o fim da janela
                float y0 = 0;
                foreach (float[] gap in gaps)
                {
                    if (gap[0] > y0) g.DrawLine(pen, cx, y0, cx, gap[0]);
                    y0 = Math.Max(y0, gap[1]);
                }
                if (y0 < H) g.DrawLine(pen, cx, y0, cx, H);
            }
        }

        void DrawConnectors(Graphics g)
        {
            using (var pen = new Pen(Color.FromArgb(170, 150, 48, 56), 1f))
            {
                g.DrawLine(pen, CardL.Right, SwapC.Y, SwapC.X - SwapR - 7, SwapC.Y);
                g.DrawLine(pen, SwapC.X + SwapR + 7, SwapC.Y, CardR.Left, SwapC.Y);
            }
        }

        void DrawCard(Graphics g, RectangleF r, Fmt? f, string placeholder, bool active, bool hot, bool chevHot, string sub)
        {
            if (active)
            {
                for (int i = 16; i >= 1; i--)
                {
                    using (GraphicsPath gp = RoundRect(RectangleF.Inflate(r, i * 1.35f, i * 1.35f), 14 + i * 1.35f))
                    using (var br = new SolidBrush(Color.FromArgb(hot ? 3 : 2, 230, 64, 74)))
                        g.FillPath(br, gp);
                }
            }
            using (GraphicsPath path = RoundRect(r, 14))
            {
                using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2),
                           Color.FromArgb(hot && !active ? 64 : 58, hot && !active ? 62 : 56, hot && !active ? 64 : 58), Color.FromArgb(41, 39, 41), 90f))
                    g.FillPath(br, path);
                Color border;
                if (active) border = hot ? Color.FromArgb(196, 82, 90) : Color.FromArgb(132, 56, 63);
                else if (dragOver) border = Red;
                else border = hot ? Color.FromArgb(108, 105, 108) : Color.FromArgb(72, 70, 72);
                using (var pen = new Pen(border, 1f)) g.DrawPath(pen, path);
            }
            // brilho sutil na borda de cima
            using (var pen = new Pen(Color.FromArgb(22, 255, 255, 255), 1f))
                g.DrawLine(pen, r.X + 14, r.Y + 1, r.Right - 14, r.Y + 1);

            // ícone genérico de arquivo
            float iw = 40, ih = 50;
            Color page = active ? Color.FromArgb(242, 166, 171) : Color.FromArgb(236, 234, 236);
            Color fold = active ? Color.FromArgb(190, 110, 117) : Color.FromArgb(170, 167, 170);
            Color cut = Color.FromArgb(52, 50, 52);
            DrawFileIcon(g, r.X + (r.Width - iw) / 2, r.Y + 26, iw, ih, page, fold, cut);

            DrawCentered(g, f == null ? placeholder : f.ToString(), fLabel, TextMain, new RectangleF(r.X, r.Y + 86, r.Width, 32), false);
            DrawCentered(g, sub, fSub, files.Count > 0 ? Color.FromArgb(176, 173, 176) : TextDim,
                         new RectangleF(r.X + 14, r.Y + 120, r.Width - 28, 20), true);

            DrawChevron(g, r.Right - 18, r.Bottom - 15, 3.6f, chevHot ? TextMain : Color.FromArgb(118, 115, 118), false);
        }

        static void DrawFileIcon(Graphics g, float x, float y, float w, float h, Color page, Color fold, Color cut)
        {
            float f = w * 0.34f, rad = 4.5f, d = rad * 2;
            using (var p = new GraphicsPath())
            {
                p.AddArc(x, y, d, d, 180, 90);
                p.AddLine(x + rad, y, x + w - f, y);
                p.AddLine(x + w - f, y, x + w, y + f);
                p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                p.AddArc(x, y + h - d, d, d, 90, 90);
                p.CloseFigure();
                using (var b = new SolidBrush(page)) g.FillPath(b, p);
            }
            using (var p = new GraphicsPath())
            {
                p.AddLine(x + w - f, y, x + w - f, y + f - 3);
                p.AddArc(x + w - f, y + f - 6, 6, 6, 180, -90);
                p.AddLine(x + w - f + 3, y + f, x + w, y + f);
                p.CloseFigure();
                using (var b = new SolidBrush(fold)) g.FillPath(b, p);
            }
            using (var pen = new Pen(cut, 3.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                float lx = x + w * 0.24f;
                g.DrawLine(pen, lx, y + h * 0.53f, lx + w * 0.52f, y + h * 0.53f);
                g.DrawLine(pen, lx, y + h * 0.67f, lx + w * 0.52f, y + h * 0.67f);
                g.DrawLine(pen, lx, y + h * 0.81f, lx + w * 0.30f, y + h * 0.81f);
            }
        }

        static void DrawChevron(Graphics g, float cx, float cy, float s, Color c, bool up)
        {
            float dir = up ? -1 : 1;
            using (var pen = new Pen(c, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx - s, cy - s * 0.5f * dir), new PointF(cx, cy + s * 0.5f * dir), new PointF(cx + s, cy - s * 0.5f * dir) });
        }

        void DrawSwap(Graphics g, bool hot)
        {
            PointF c = SwapC;
            float r = SwapR;
            using (var pen = new Pen(Color.FromArgb(hot ? 80 : 42, 224, 70, 80), 1f))
                g.DrawEllipse(pen, c.X - r - 5, c.Y - r - 5, (r + 5) * 2, (r + 5) * 2);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(c.X - r, c.Y - r, 2 * r, 2 * r);
                using (var br = new PathGradientBrush(path))
                {
                    br.CenterColor = hot ? Color.FromArgb(96, 38, 45) : Color.FromArgb(70, 31, 36);
                    br.SurroundColors = new[] { hot ? Color.FromArgb(58, 27, 32) : Color.FromArgb(42, 24, 27) };
                    g.FillPath(br, path);
                }
            }
            using (var pen = new Pen(hot ? Color.FromArgb(240, 92, 101) : Color.FromArgb(200, 64, 73), 1.5f))
                g.DrawEllipse(pen, c.X - r, c.Y - r, 2 * r, 2 * r);

            Color ac = hot ? Color.FromArgb(255, 124, 132) : Color.FromArgb(232, 88, 97);
            GraphicsState st = g.Save();
            g.TranslateTransform(c.X, c.Y);
            g.RotateTransform(swapAngle);
            float rr = 8.5f;
            using (var pen = new Pen(ac, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Flat })
            using (var br = new SolidBrush(ac))
            {
                foreach (float start in new[] { 200f, 20f })
                {
                    const float sweep = 108f;
                    g.DrawArc(pen, -rr, -rr, 2 * rr, 2 * rr, start, sweep);
                    double th = (start + sweep) * Math.PI / 180.0;
                    var P = new PointF((float)(rr * Math.Cos(th)), (float)(rr * Math.Sin(th)));
                    var t = new PointF((float)-Math.Sin(th), (float)Math.Cos(th));
                    var n = new PointF((float)Math.Cos(th), (float)Math.Sin(th));
                    const float a = 3.4f;
                    g.FillPolygon(br, new[]
                    {
                        new PointF(P.X + t.X * a * 1.2f, P.Y + t.Y * a * 1.2f),
                        new PointF(P.X + n.X * a - t.X * 0.5f, P.Y + n.Y * a - t.Y * 0.5f),
                        new PointF(P.X - n.X * a - t.X * 0.5f, P.Y - n.Y * a - t.Y * 0.5f)
                    });
                }
            }
            g.Restore(st);

            // "PARA" com letras espaçadas
            string label = L.T("PARA", "TO");
            const float spacing = 2.6f;
            StringFormat sf = StringFormat.GenericTypographic;
            float total = 0;
            var widths = new float[label.Length];
            for (int i = 0; i < label.Length; i++)
            {
                widths[i] = g.MeasureString(label[i].ToString(), fTo, PointF.Empty, sf).Width;
                total += widths[i] + (i < label.Length - 1 ? spacing : 0);
            }
            float x = c.X - total / 2, y = c.Y + r + 13;
            using (var b = new SolidBrush(Color.FromArgb(140, 137, 140)))
            {
                for (int i = 0; i < label.Length; i++)
                {
                    g.DrawString(label[i].ToString(), fTo, b, x, y, sf);
                    x += widths[i] + spacing;
                }
            }
        }

        void DrawDropdown(Graphics g, RectangleF r, Fmt? f, string placeholder, bool hot, bool open)
        {
            using (GraphicsPath path = RoundRect(r, 9))
            {
                using (var br = new SolidBrush(hot || open ? Color.FromArgb(45, 43, 45) : Color.FromArgb(36, 34, 36)))
                    g.FillPath(br, path);
                Color border = open ? Red : hot ? Color.FromArgb(92, 89, 92) : Color.FromArgb(61, 59, 61);
                using (var pen = new Pen(border, 1f)) g.DrawPath(pen, path);
            }
            StringFormat sf = StringFormat.GenericTypographic;
            float cy = r.Y + r.Height / 2;
            if (f == null)
            {
                // ainda nada escolhido: texto de instrução apagado
                SizeF sp = g.MeasureString(placeholder, fDdDesc, PointF.Empty, sf);
                using (var b = new SolidBrush(TextDim))
                    g.DrawString(placeholder, fDdDesc, b, r.X + 14, cy - sp.Height / 2 + 0.5f, sf);
                DrawChevron(g, r.Right - 17, cy, 4f, open ? Red : Color.FromArgb(150, 147, 150), open);
                return;
            }
            string a = f.ToString();
            SizeF sa = g.MeasureString(a, fDd, PointF.Empty, sf);
            using (var b = new SolidBrush(TextMain))
                g.DrawString(a, fDd, b, r.X + 14, cy - sa.Height / 2, sf);
            string d = Formats.Desc(f.Value);
            SizeF sd = g.MeasureString(d, fDdDesc, PointF.Empty, sf);
            using (var b = new SolidBrush(TextDim))
                g.DrawString(d, fDdDesc, b, r.X + 14 + sa.Width + 7, cy - sd.Height / 2 + 0.5f, sf);
            DrawChevron(g, r.Right - 17, cy, 4f, open ? Red : Color.FromArgb(150, 147, 150), open);
        }

        void DrawButton(Graphics g, bool hot)
        {
            RectangleF r = Btn;
            bool enabled = files.Count > 0 && !busy;
            if (enabled && hot)
            {
                for (int i = 10; i >= 1; i--)
                {
                    using (GraphicsPath gp = RoundRect(RectangleF.Inflate(r, i * 1.2f, i * 1.2f), r.Height / 2 + i * 1.2f))
                    using (var br = new SolidBrush(Color.FromArgb(6, 230, 64, 74)))
                        g.FillPath(br, gp);
                }
            }
            using (GraphicsPath path = RoundRect(r, r.Height / 2))
            {
                if (busy)
                {
                    using (var br = new SolidBrush(Color.FromArgb(56, 36, 40))) g.FillPath(br, path);
                    using (var pen = new Pen(Color.FromArgb(118, 50, 57), 1f)) g.DrawPath(pen, path);
                }
                else if (enabled)
                {
                    using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2),
                               hot ? Color.FromArgb(240, 90, 99) : Color.FromArgb(226, 72, 81),
                               hot ? Color.FromArgb(198, 58, 67) : Color.FromArgb(178, 49, 57), 90f))
                        g.FillPath(br, path);
                }
                else
                {
                    using (var br = new SolidBrush(Color.FromArgb(42, 40, 42))) g.FillPath(br, path);
                    using (var pen = new Pen(Color.FromArgb(58, 56, 58), 1f)) g.DrawPath(pen, path);
                }
            }
            string text = busy ? L.T("Convertendo...", "Converting...") : L.T("Converter", "Convert");
            Color tc = enabled ? Color.White : busy ? Color.FromArgb(234, 200, 204) : Color.FromArgb(104, 101, 104);
            DrawCentered(g, text, fBtn, tc, r, false);

            if (busy)
            {
                var track = new RectangleF(r.X + 24, r.Bottom + 10, r.Width - 48, 3);
                using (var br = new SolidBrush(Color.FromArgb(30, 255, 255, 255))) g.FillRectangle(br, track);
                RectangleF bar;
                double p = progress;
                if (p >= 0) bar = new RectangleF(track.X, track.Y, (float)(track.Width * Math.Min(1, p)), track.Height);
                else
                {
                    float seg = track.Width * 0.32f;
                    float pos = (phase * 0.9f % 1f) * (track.Width + seg) - seg;
                    float x0 = Math.Max(track.X, track.X + pos), x1 = Math.Min(track.Right, track.X + pos + seg);
                    bar = new RectangleF(x0, track.Y, Math.Max(0, x1 - x0), track.Height);
                }
                if (bar.Width > 0)
                    using (var br = new SolidBrush(Red)) g.FillRectangle(br, bar);
            }
        }

        void DrawStatus(Graphics g)
        {
            DrawCentered(g, status ?? "", fStatus, statusColor, new RectangleF(30, StatusY, W - 60, 22), true);
            linkRect = RectangleF.Empty;
            if (lastOutput != null && !busy)
            {
                string link = L.T("Abrir pasta", "Open folder");
                SizeF s = g.MeasureString(link, fLink, PointF.Empty, StringFormat.GenericTypographic);
                linkRect = new RectangleF(W / 2 - s.Width / 2 - 6, StatusY + 24, s.Width + 12, 22);
                Color c = hover == Hit.Link ? Color.FromArgb(255, 132, 140) : Color.FromArgb(232, 96, 105);
                DrawCentered(g, link, fLink, c, linkRect, false);
            }
            DrawCentered(g, "PNG ↔ ICO   ·   PNG ↔ WEBP   ·   GIF ↔ MP4   ·   DOCX ↔ PDF   ·   PPTX ↔ PDF", fFoot, TextFaint,
                         new RectangleF(0, H - 34, W, 20), false);
        }

        void DrawLangToggle(Graphics g)
        {
            using (GraphicsPath p = RoundRect(LangBox, 8))
            {
                using (var b = new SolidBrush(Color.FromArgb(33, 31, 33))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(58, 56, 58), 1f)) g.DrawPath(pen, p);
            }
            DrawLangSeg(g, LangPtR, "PT", !L.En, hover == Hit.LangPt);
            DrawLangSeg(g, LangEnR, "EN", L.En, hover == Hit.LangEn);
        }

        void DrawLangSeg(Graphics g, RectangleF r, string text, bool active, bool hot)
        {
            if (active || hot)
            {
                using (GraphicsPath p = RoundRect(r, 6))
                using (var b = new SolidBrush(active ? Color.FromArgb(62, 59, 62) : Color.FromArgb(44, 42, 44)))
                    g.FillPath(b, p);
            }
            Color c = active ? TextMain : hot ? Color.FromArgb(196, 193, 196) : TextDim;
            DrawCentered(g, text, fLang, c, r, false);
        }

        static void DrawCentered(Graphics g, string text, Font font, Color color, RectangleF r, bool ellipsis)
        {
            using (var sf = new StringFormat(StringFormatFlags.NoWrap))
            using (var b = new SolidBrush(color))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                if (ellipsis) sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, font, b, r, sf);
            }
        }

        internal static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ------------------------------------------------------------------ prévia (teste visual)
        public void RenderPreview(string pngPath, string state)
        {
            if (state == "file" || state == "hover" || state == "done")
            {
                files = new List<string> { "/tmp/logo_do_projeto.png" };
                src = Fmt.PNG; dst = Fmt.ICO;
                SetStatus("Pronto para converter: logo_do_projeto.png", TextDim);
            }
            if (state == "hover") hover = Hit.Btn;
            if (state == "done")
            {
                lastOutput = "/tmp/logo_do_projeto.ico";
                SetStatus("Pronto! Salvo como logo_do_projeto.ico", OkColor);
            }
            if (state == "busy")
            {
                src = Fmt.GIF; dst = Fmt.MP4;
                files = new List<string> { "/tmp/animacao.gif" };
                busy = true; progress = 0.42;
                SetStatus("Convertendo animacao.gif...", TextDim);
            }
            if (state == "drag") dragOver = true;
            if (Environment.GetEnvironmentVariable("CONV_LANG") == "en") { L.En = true; Text = WindowTitle; if (state == "file") SetStatus("Ready to convert: logo_do_projeto.png", TextDim); else if (files.Count == 0) SetStatus(DefaultHint, TextDim); }
            using (var bmp = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp)) PaintAll(g);
                bmp.Save(pngPath, ImageFormat.Png);
            }
        }
    }

    /// <summary>Lista suspensa escura (desenhada à mão) para escolher o formato.</summary>
    sealed class FormatList : Control
    {
        public static readonly Color Bg = Color.FromArgb(36, 34, 36);
        public Fmt? Current;
        public Fmt[] Highlight;          // null = todos normais
        public float K = 1f;
        public Font MainFont, DescFont;
        public event Action<Fmt> Picked;
        int hover = -1;

        const float Row = 34f, Pad = 5f;

        public FormatList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Bg;
        }

        public void ResetHover() { hover = -1; Invalidate(); }

        int IndexAt(int y)
        {
            int i = (int)Math.Floor((y - Pad * K) / (Row * K));
            return i >= 0 && i < Formats.All.Length ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Y);
            if (i != hover) { hover = i; Invalidate(); }
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = IndexAt(e.Y);
            if (e.Button == MouseButtons.Left && i >= 0 && Picked != null) Picked(Formats.All[i]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Bg);
            using (var pen = new Pen(Color.FromArgb(66, 63, 66)))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            StringFormat sf = StringFormat.GenericTypographic;
            for (int i = 0; i < Formats.All.Length; i++)
            {
                Fmt f = Formats.All[i];
                var r = new RectangleF(5 * K, (Pad + i * Row) * K + 1 * K, Width - 10 * K, Row * K - 2 * K);
                bool sel = i == hover, cur = f == Current;
                bool dim = Highlight != null && Array.IndexOf(Highlight, f) < 0 && !sel;
                if (sel || cur)
                {
                    using (GraphicsPath p = MainForm.RoundRect(r, 6 * K))
                    using (var b = new SolidBrush(sel ? Color.FromArgb(64, 36, 41) : Color.FromArgb(46, 43, 46)))
                        g.FillPath(b, p);
                }
                if (cur)
                {
                    using (GraphicsPath p = MainForm.RoundRect(new RectangleF(r.X + 4 * K, r.Y + r.Height * 0.28f, 3 * K, r.Height * 0.44f), 1.5f * K))
                    using (var b = new SolidBrush(Color.FromArgb(224, 70, 79)))
                        g.FillPath(b, p);
                }
                float cy = r.Y + r.Height / 2f;
                string a = f.ToString();
                SizeF sa = g.MeasureString(a, MainFont, PointF.Empty, sf);
                Color main = dim ? Color.FromArgb(112, 109, 112) : sel || cur ? Color.White : Color.FromArgb(222, 219, 222);
                using (var b = new SolidBrush(main))
                    g.DrawString(a, MainFont, b, r.X + 13 * K, cy - sa.Height / 2, sf);
                string d = Formats.Desc(f);
                SizeF sd = g.MeasureString(d, DescFont, PointF.Empty, sf);
                using (var b = new SolidBrush(dim ? Color.FromArgb(84, 81, 84) : Color.FromArgb(142, 139, 142)))
                    g.DrawString(d, DescFont, b, r.Right - 13 * K - sd.Width, cy - sd.Height / 2 + 0.5f * K, sf);
            }
        }
    }
}
