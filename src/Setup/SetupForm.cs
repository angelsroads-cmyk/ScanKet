// ScanKet – © 2026 Igor Ketov (Игорь Кетов), angelsroads@gmail.com. All rights reserved.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ScanKet
{
    static class SetupProgram
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            try { if (Environment.OSVersion.Version.Major >= 6) SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = Math.Max(1f, g.DpiX / 96f);
            Lang.Code = Lang.DetectSystem();

            var a = new List<string>(args);
            Func<string, bool> has = delegate(string k) { return a.Exists(delegate(string x) { return x.Equals(k, StringComparison.OrdinalIgnoreCase); }); };
            Func<string, string> val = delegate(string k)
            {
                int i = a.FindIndex(delegate(string x) { return x.Equals(k, StringComparison.OrdinalIgnoreCase); });
                return i >= 0 && i + 1 < a.Count ? a[i + 1] : null;
            };
            foreach (var x in a) if (x.StartsWith("/lang:", StringComparison.OrdinalIgnoreCase)) Lang.Code = x.Substring(6);

            // ---- uninstall: first copy ourselves to %TEMP% so the install folder can be removed ----
            if (has("/uninstall"))
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                string tmp = Path.Combine(Path.GetTempPath(), "ScanKet_uninstall_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                File.Copy(Application.ExecutablePath, tmp, true);
                Process.Start(tmp, "/uninstall2 \"" + dir + "\"");
                return 0;
            }
            if (has("/uninstall2"))
            {
                string dir = val("/uninstall2");
                string saved = Installer.SavedLanguage();
                if (saved != null) Lang.Code = saved;
                bool quiet = has("/silent");
                if (!quiet && !NeonDialog.Confirm(null, Lang.T("s_title"), Lang.T("s_uninst_q"), Theme.Pink)) return 1;
                for (int i = 0; i < 5 && Installer.IsRunningIn(dir); i++)
                    NeonDialog.Info(null, Lang.T("s_title"), Lang.T("s_running"), Theme.Orange);
                Installer.Uninstall(dir);
                if (!quiet) NeonDialog.Info(null, Lang.T("s_title"), Lang.T("s_uninst_done"), Theme.Lime);
                // delete this temporary copy after exit (only the %TEMP% copy made by /uninstall)
                if (Path.GetFileName(Application.ExecutablePath).StartsWith("ScanKet_uninstall_", StringComparison.OrdinalIgnoreCase))
                try
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & del /f /q \"" + Application.ExecutablePath + "\"")
                    { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false });
                }
                catch { }
                return 0;
            }

            // ---- unattended install (for admins / testing). Third-party offers are never installed silently. ----
            if (has("/silent"))
            {
                var o = new InstallOptions { Lang = Lang.Code, Portable = has("/portable"), Desktop = !has("/nodesktop"), StartMenu = !has("/nostartmenu") };
                o.Dir = val("/dir") ?? Installer.DefaultDir(o.Portable);
                try { Installer.Install(o, delegate(int p, string s) { }); return 0; }
                catch (Exception ex)
                {
                    try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "ScanKet_setup.log"), DateTime.Now.ToString("s") + " " + ex + "\r\n"); } catch { }
                    return 2;
                }
            }

            Application.Run(new SetupForm());
            return 0;
        }
    }

    public class SetupForm : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        enum Page { Language, Mode, Offer, Progress, Done }
        Page page = Page.Language;

        readonly List<NeonCheck> langs = new List<NeonCheck>();
        readonly NeonCheck cNormal, cPortable, cDesktop, cStart, cYandex, cLaunch;
        readonly TextBox tPath;
        readonly NeonButton bBrowse, bBack, bNext, bCancel, bClose;
        bool pathEdited, settingPath, installing, yandexFailed;
        int progress;
        string statusText = "", errorText;

        public SetupForm()
        {
            Text = "ScanKet Setup";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(780), Theme.S(520));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            for (int i = 0; i < Lang.Codes.Length; i++)
            {
                var c = new NeonCheck { Radio = true, Group = "lang", Text = Lang.NativeNames[i], Tag = Lang.Codes[i], Accent = Theme.Cyan };
                c.Checked = Lang.Codes[i] == Lang.Code;
                c.CheckedChanged += delegate(object s, EventArgs e)
                {
                    var me = (NeonCheck)s;
                    if (!me.Checked) return;
                    Lang.Code = (string)me.Tag;
                    Theme.ResetFonts();
                    ApplyTexts();
                };
                langs.Add(c);
                Controls.Add(c);
            }
            cNormal = new NeonCheck { Radio = true, Group = "mode", Checked = true };
            cPortable = new NeonCheck { Radio = true, Group = "mode" };
            cNormal.CheckedChanged += delegate { ModeChanged(); };
            cPortable.CheckedChanged += delegate { ModeChanged(); };
            tPath = new TextBox { BackColor = Theme.PanelHi, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(10.5f) };
            tPath.TextChanged += delegate { if (!settingPath) pathEdited = true; };
            bBrowse = new NeonButton { Accent = Theme.Cyan, Icon = IconKind.Folder };
            bBrowse.Click += delegate { Browse(); };
            cDesktop = new NeonCheck { Checked = true, Accent = Theme.Cyan };
            cStart = new NeonCheck { Checked = true, Accent = Theme.Cyan };
            cYandex = new NeonCheck { Checked = false, Accent = Theme.Orange };   // off by default: installed only if the user ticks it
            cLaunch = new NeonCheck { Checked = true, Accent = Theme.Lime };
            bBack = new NeonButton { Accent = Theme.Cyan };
            bNext = new NeonButton { Accent = Theme.Pink, Primary = true };
            bCancel = new NeonButton { Accent = Theme.Purple };
            bClose = new NeonButton { Icon = IconKind.Close, Accent = Theme.Pink };
            bBack.Click += delegate { Go(-1); };
            bNext.Click += delegate { Go(+1); };
            bCancel.Click += delegate { Close(); };
            bClose.Click += delegate { Close(); };
            Controls.AddRange(new Control[] { cNormal, cPortable, tPath, bBrowse, cDesktop, cStart, cYandex, cLaunch, bBack, bNext, bCancel, bClose });
            foreach (Control c in Controls) if (c is NeonCheck) c.BackColor = Color.Transparent;
            SetPath(Installer.DefaultDir(false));
            ApplyTexts();
        }

        void SetPath(string p) { settingPath = true; tPath.Text = p; settingPath = false; }

        void ModeChanged()
        {
            if (!pathEdited) SetPath(Installer.DefaultDir(cPortable.Checked));
            cStart.Enabled = !cPortable.Checked;
            cDesktop.Checked = !cPortable.Checked;
        }

        void Browse()
        {
            using (var d = new FolderBrowserDialog { Description = Lang.T("s_folder"), ShowNewFolderButton = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string p = d.SelectedPath;
                string leaf = Path.GetFileName(p.TrimEnd('\\'));
                if (leaf == null || leaf.IndexOf("ScanKet", StringComparison.OrdinalIgnoreCase) < 0)
                    p = Path.Combine(p, cPortable.Checked ? "ScanKet Portable" : "ScanKet");
                SetPath(p);
                pathEdited = true;
            }
        }

        void ApplyTexts()
        {
            Font = Theme.Font(9.5f);
            Text = Lang.T("s_title");
            cNormal.Text = Lang.T("s_normal"); cNormal.Description = Lang.T("s_normal_d");
            cPortable.Text = Lang.T("s_portable"); cPortable.Description = Lang.T("s_portable_d");
            cDesktop.Text = Lang.T("s_desktop"); cStart.Text = Lang.T("s_startmenu");
            cYandex.Text = Lang.T("s_yandex"); cYandex.Description = Lang.T("s_yandex_d");
            cLaunch.Text = Lang.T("s_launch");
            bBrowse.Text = Lang.T("s_browse");
            bBack.Text = Lang.T("s_back");
            bCancel.Text = Lang.T("cancel");
            tPath.Font = Theme.Font(10.5f);
            UpdatePage();
        }

        void Go(int dir)
        {
            if (page == Page.Done)
            {
                if (cLaunch.Checked) Launch();
                Close();
                return;
            }
            Page next = page + dir;
            if (next == Page.Offer && !Installer.OfferAvailable) next += dir;
            if (page == Page.Mode && dir > 0)
            {
                if (Installer.ValidateDir(tPath.Text) == null) { NeonDialog.Info(this, Lang.T("error"), Lang.T("s_folder") + "\n" + tPath.Text, Theme.Red); return; }
            }
            if (next == Page.Progress) { StartInstall(); return; }
            if (next < Page.Language) return;
            page = next;
            UpdatePage();
        }

        void UpdatePage()
        {
            int pad = Theme.S(32), top = Theme.S(150), w = ClientSize.Width - 2 * pad;
            foreach (Control c in Controls) if (c != bClose) c.Visible = false;
            bClose.SetBounds(ClientSize.Width - Theme.S(52), Theme.S(14), Theme.S(38), Theme.S(38));
            bClose.Visible = !installing;
            int bw = Theme.S(140), bh = Theme.S(42), by = ClientSize.Height - bh - Theme.S(22);
            bCancel.SetBounds(ClientSize.Width - pad - bw, by, bw, bh);
            bNext.SetBounds(bCancel.Left - Theme.S(12) - bw, by, bw, bh);
            bBack.SetBounds(bNext.Left - Theme.S(12) - bw, by, bw, bh);
            switch (page)
            {
                case Page.Language:
                    int colW = (w - Theme.S(20)) / 2, rowH = Theme.S(40);
                    for (int i = 0; i < langs.Count; i++)
                    {
                        langs[i].SetBounds(pad + (i % 2) * (colW + Theme.S(20)), top + (i / 2) * rowH, colW, Theme.S(32));
                        langs[i].Visible = true;
                    }
                    break;
                case Page.Mode:
                    cNormal.SetBounds(pad, top - Theme.S(8), w, Theme.S(66)); cNormal.Visible = true;
                    cPortable.SetBounds(pad, top + Theme.S(62), w, Theme.S(66)); cPortable.Visible = true;
                    int py = top + Theme.S(160);
                    tPath.SetBounds(pad, py, w - Theme.S(160), tPath.Height); tPath.Visible = true;
                    bBrowse.SetBounds(pad + w - Theme.S(150), py - Theme.S(6), Theme.S(150), Theme.S(40)); bBrowse.Visible = true;
                    cDesktop.SetBounds(pad, py + Theme.S(44), w, Theme.S(30)); cDesktop.Visible = true;
                    cStart.SetBounds(pad, py + Theme.S(76), w, Theme.S(30)); cStart.Visible = true;
                    break;
                case Page.Offer:
                    cYandex.SetBounds(pad + Theme.S(16), top + Theme.S(20), w - Theme.S(32), Theme.S(110)); cYandex.Visible = true;
                    break;
                case Page.Done:
                    cLaunch.SetBounds(pad, top + Theme.S(10), w, Theme.S(32)); cLaunch.Visible = errorText == null;
                    break;
            }
            bool nav = page != Page.Progress;
            bBack.Visible = nav && page != Page.Language && page != Page.Done;
            bNext.Visible = nav;
            bCancel.Visible = nav && page != Page.Done;
            Page after = page + 1;
            if (after == Page.Offer && !Installer.OfferAvailable) after++;
            bNext.Text = page == Page.Done ? Lang.T("s_finish") : after == Page.Progress ? Lang.T("s_install") : Lang.T("s_next");
            Invalidate();
        }

        void StartInstall()
        {
            var o = new InstallOptions
            {
                Portable = cPortable.Checked, Dir = Installer.ValidateDir(tPath.Text), Lang = Lang.Code,
                Desktop = cDesktop.Checked, StartMenu = cStart.Checked && !cPortable.Checked,
                Yandex = Installer.OfferAvailable && cYandex.Checked
            };
            for (int i = 0; i < 5 && Directory.Exists(o.Dir) && Installer.IsRunningIn(o.Dir); i++)
                NeonDialog.Info(this, Lang.T("s_title"), Lang.T("s_running"), Theme.Orange);
            installing = true;
            page = Page.Progress;
            statusText = Lang.T("s_installing");
            UpdatePage();
            var t = new Thread(delegate()
            {
                string err = null;
                try
                {
                    Installer.Install(o, delegate(int p, string s) { Report(o.Yandex ? p * 70 / 100 : p, s); });
                    if (o.Yandex)
                    {
                        Report(70, Lang.T("s_dl"));
                        bool ok = Installer.InstallYandex(delegate(int p, string s) { Report(70 + p * 30 / 100, Lang.T("s_dl")); });
                        yandexFailed = !ok;
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                installedExe = Path.Combine(o.Dir, "ScanKet.exe");
                BeginInvoke((MethodInvoker)delegate
                {
                    installing = false;
                    errorText = err;
                    progress = 100;
                    page = Page.Done;
                    UpdatePage();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        string installedExe;

        void Report(int p, string s)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    progress = Math.Max(0, Math.Min(100, p));
                    if (s != null) statusText = s;
                    Invalidate();
                });
            }
            catch { }
        }

        void Launch()
        {
            try { if (installedExe != null && File.Exists(installedExe)) Process.Start(new ProcessStartInfo(installedExe) { UseShellExecute = true }); } catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (installing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            var r = ClientRectangle;
            using (var b = new LinearGradientBrush(r, Theme.Bg2, Theme.Bg, LinearGradientMode.Vertical)) g.FillRectangle(b, r);
            DrawGrid(g);
            using (var p = Theme.Round(new RectangleF(1.5f, 1.5f, r.Width - 3, r.Height - 3), Theme.Sf(12))) Theme.Glow(g, p, Theme.Pink, 1.5f, 45);

            // logo
            float sr = Theme.Sf(22), sx = Theme.Sf(30), sy = Theme.Sf(22);
            var sun = new RectangleF(sx, sy, 2 * sr, 2 * sr);
            using (var b = new LinearGradientBrush(sun, Theme.Yellow, Theme.Pink, LinearGradientMode.Vertical)) g.FillEllipse(b, sun);
            using (var b = new SolidBrush(Theme.Bg2))
                for (int i = 0; i < 4; i++) g.FillRectangle(b, sx - 2, sy + sr + i * sr * 0.24f + 1, 2 * sr + 4, Theme.Sf(1 + i * 0.7f));
            var logo = Theme.Font(22f, true);
            float tx = sx + 2 * sr + Theme.Sf(16);
            Theme.GlowText(g, "SCAN", logo, Theme.Pink, new PointF(tx, Theme.Sf(18)), 110);
            float w1 = Theme.MeasureGlow(g, "SCAN", logo).Width;
            Theme.GlowText(g, "KET", logo, Theme.Cyan, new PointF(tx + w1 + Theme.Sf(2), Theme.Sf(18)), 110);
            Theme.Text1(g, Lang.T("s_title") + "  ·  v" + Installer.Version, Theme.Font(9f), Theme.TextDim, new RectangleF(tx, Theme.Sf(56), r.Width / 2f, Theme.Sf(20)));

            // step dots
            int steps = Installer.OfferAvailable ? 5 : 4;
            int cur = (int)page; if (!Installer.OfferAvailable && page > Page.Offer) cur--;
            for (int i = 0; i < steps; i++)
            {
                var dot = new RectangleF(r.Width - Theme.Sf(80) - (steps - i) * Theme.Sf(20), Theme.Sf(28), Theme.Sf(10), Theme.Sf(10));
                using (var b = new SolidBrush(i <= cur ? Theme.Pink : Theme.Border)) g.FillEllipse(b, dot);
            }

            float pad = Theme.Sf(32), w = r.Width - 2 * pad;
            string title = "", sub = null;
            switch (page)
            {
                case Page.Language: title = Lang.T("s_lang"); sub = Lang.T("s_welcome"); break;
                case Page.Mode: title = Lang.T("s_mode"); break;
                case Page.Offer: title = Lang.T("s_offer"); break;
                case Page.Progress: title = Lang.T("s_installing"); break;
                case Page.Done: title = errorText == null ? Lang.T("s_done") : Lang.T("error"); break;
            }
            Theme.GlowText(g, title, Theme.Font(15f, true), page == Page.Done && errorText != null ? Theme.Red : Theme.Cyan, new PointF(pad, Theme.Sf(96)), 80);
            if (sub != null) Theme.Text1(g, sub, Theme.Font(9.5f), Theme.TextDim, new RectangleF(pad, Theme.Sf(124), w, Theme.Sf(20)));

            if (page == Page.Mode)
                Theme.Text1(g, Lang.T("s_folder"), Theme.Font(9f, true), Theme.TextDim, new RectangleF(pad, Theme.Sf(286), w, Theme.Sf(20)));
            if (page == Page.Offer)
            {
                var card = new RectangleF(pad, Theme.Sf(150), w, Theme.Sf(150));
                using (var p = Theme.Round(card, Theme.Sf(10)))
                {
                    using (var b = new SolidBrush(Theme.A(Theme.Orange, 18))) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.A(Theme.Orange, 120))) g.DrawPath(pen, p);
                }
                Theme.Text1(g, Lang.T("s_net"), Theme.Font(8f), Theme.TextDim, new RectangleF(pad, Theme.Sf(312), w, Theme.Sf(18)));
            }
            if (page == Page.Progress || page == Page.Done)
            {
                var bar = new RectangleF(pad, Theme.Sf(page == Page.Done ? 210 : 170), w, Theme.Sf(14));
                using (var p = Theme.Round(bar, Theme.Sf(7)))
                {
                    using (var b = new SolidBrush(Theme.PanelHi)) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
                }
                if (progress > 0)
                {
                    var fill = new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * progress / 100f), bar.Height);
                    using (var p = Theme.Round(fill, Theme.Sf(7)))
                    using (var b = new LinearGradientBrush(bar, Theme.Pink, Theme.Cyan, 0f))
                    {
                        g.FillPath(b, p);
                        Theme.Glow(g, p, Theme.Pink, 1f, 40);
                    }
                }
                string pct = progress + "%";
                SevenSeg.Draw(g, progress.ToString(), pad, bar.Bottom + Theme.Sf(16), Theme.Sf(30), Theme.Cyan);
                Theme.Text1(g, page == Page.Done ? (errorText != null ? Lang.F("s_fail", errorText) : yandexFailed ? Lang.T("s_dl_fail") : "") : statusText,
                    Theme.Font(9f), errorText != null ? Theme.Red : Theme.TextDim, new RectangleF(pad + Theme.Sf(90), bar.Bottom + Theme.Sf(18), w - Theme.Sf(90), Theme.Sf(40)));
            }
        }

        void DrawGrid(Graphics g)
        {
            // decorative synthwave floor grid at the bottom
            var r = ClientRectangle;
            float horizon = r.Height - Theme.Sf(110);
            using (var pen = new Pen(Theme.A(Theme.Purple, 40), 1))
            {
                float cx = r.Width / 2f;
                for (int i = -12; i <= 12; i++) g.DrawLine(pen, cx + i * Theme.Sf(18), horizon, cx + i * Theme.Sf(120), r.Height);
                for (int i = 0; i < 7; i++)
                {
                    float y = horizon + (float)Math.Pow(i / 6.0, 1.8) * (r.Height - horizon);
                    g.DrawLine(pen, 0, y, r.Width, y);
                }
            }
        }
    }
}
