// Made by Kushagra
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Dusk
{
    public enum PowerAction { Sleep, ShutDown, Restart, LogOut }

    public class Settings
    {
        public int Minutes = 30;
        public PowerAction Action = PowerAction.Sleep;
        public int WaitSeconds = 60;
        public bool Chime = true;
        public bool PauseMedia = true;
        public int Accent = 0;
        public const int Unset = int.MinValue;
        public int PanelZoom = 100, SettingsZoom = 100, PromptZoom = 100, CustomZoom = 100;
        public int PanelX = Unset, PanelY = Unset, SettingsX = Unset, SettingsY = Unset;
        public static readonly string[] AccentNames = { "Amber", "White", "Violet", "Teal" };
        static readonly Color[] Accents = {
            Color.FromArgb(255, 176, 56), Color.FromArgb(240, 240, 240),
            Color.FromArgb(150, 134, 250), Color.FromArgb(64, 200, 180) };
        public Color AccentColor { get { return Accents[Accent]; } }

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dusk"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] p = line.Split('=');
                    int v;
                    if (p.Length != 2 || !int.TryParse(p[1], out v)) continue;
                    if (p[0] == "minutes") s.Minutes = Clamp(v, 1, 600);
                    if (p[0] == "action") s.Action = (PowerAction)Clamp(v, 0, 3);
                    if (p[0] == "wait") s.WaitSeconds = Clamp(v, 10, 600);
                    if (p[0] == "chime") s.Chime = v != 0;
                    if (p[0] == "pause") s.PauseMedia = v != 0;
                    if (p[0] == "accent") s.Accent = Clamp(v, 0, 3);
                    if (p[0] == "panelx") s.PanelX = v;
                    if (p[0] == "panelzoom") s.PanelZoom = v;
                    if (p[0] == "settingszoom") s.SettingsZoom = v;
                    if (p[0] == "promptzoom") s.PromptZoom = v;
                    if (p[0] == "customzoom") s.CustomZoom = v;
                    if (p[0] == "panely") s.PanelY = v;
                    if (p[0] == "settingsx") s.SettingsX = v;
                    if (p[0] == "settingsy") s.SettingsY = v;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, new string[] {
                    "minutes=" + Minutes, "action=" + (int)Action, "wait=" + WaitSeconds,
                    "chime=" + (Chime ? 1 : 0), "pause=" + (PauseMedia ? 1 : 0), "accent=" + Accent,
                    "panelx=" + PanelX, "panely=" + PanelY, "settingsx=" + SettingsX, "settingsy=" + SettingsY,
                    "panelzoom=" + PanelZoom, "settingszoom=" + SettingsZoom, "promptzoom=" + PromptZoom, "customzoom=" + CustomZoom });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool StartWithWindows
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue("Dusk") != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("Dusk", "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue("Dusk", false);
                }
            }
        }
    }

    static class Native
    {
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        public static uint LastInput()
        {
            LASTINPUTINFO i = new LASTINPUTINFO();
            i.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            GetLastInputInfo(ref i);
            return i.dwTime;
        }

        // ES_CONTINUOUS, plus ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED when on
        public static void KeepAwake(bool on) { SetThreadExecutionState(on ? 0x80000003u : 0x80000000u); }
    }

    // Reads the speaker level, so the play/pause key is only sent while something is audible.
    static class Audio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr prms, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float peak);
        }

        public static bool IsPlaying()
        {
            try
            {
                IMMDeviceEnumerator e = (IMMDeviceEnumerator)new Enumerator();
                IMMDevice d;
                if (e.GetDefaultAudioEndpoint(0, 1, out d) != 0) return false;
                Guid iid = typeof(IAudioMeterInformation).GUID;
                object o;
                if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return false;
                IAudioMeterInformation m = (IAudioMeterInformation)o;
                for (int i = 0; i < 20; i++)
                {
                    float p;
                    if (m.GetPeakValue(out p) == 0 && p > 0.001f) return true;
                    Thread.Sleep(50);
                }
            }
            catch (COMException) { }
            catch (InvalidCastException) { }
            return false;
        }

        public static void PressPlayPause()
        {
            Native.keybd_event(0xB3, 0, 1, UIntPtr.Zero);
            Native.keybd_event(0xB3, 0, 3, UIntPtr.Zero);
        }
    }

    // Black and white tray menu, to match the windows.
    class DarkColors : ProfessionalColorTable
    {
        static readonly Color Back = Color.FromArgb(14, 14, 16), Hover = Color.FromArgb(48, 48, 54), Line = Color.FromArgb(70, 70, 76);
        public override Color ToolStripDropDownBackground { get { return Back; } }
        public override Color ImageMarginGradientBegin { get { return Back; } }
        public override Color ImageMarginGradientMiddle { get { return Back; } }
        public override Color ImageMarginGradientEnd { get { return Back; } }
        public override Color MenuBorder { get { return Line; } }
        public override Color MenuItemBorder { get { return Hover; } }
        public override Color MenuItemSelected { get { return Hover; } }
        public override Color SeparatorDark { get { return Line; } }
        public override Color SeparatorLight { get { return Back; } }
        public override Color CheckBackground { get { return Hover; } }
        public override Color CheckSelectedBackground { get { return Hover; } }
        public override Color CheckPressedBackground { get { return Hover; } }
    }

    class DarkMenu : ToolStripProfessionalRenderer
    {
        public DarkMenu() : base(new DarkColors()) { RoundedEdges = false; }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(14, 14, 16))) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = Color.White; base.OnRenderItemText(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            using (Pen p = new Pen(Color.White, 2))
                e.Graphics.DrawLines(p, new Point[] { new Point(r.X + 3, r.Y + r.Height / 2), new Point(r.X + r.Width / 2 - 1, r.Bottom - 4), new Point(r.Right - 3, r.Y + 4) });
        }
    }

    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(14, 14, 16);
        public static readonly Color Card = Color.FromArgb(30, 30, 34);
        public static readonly Color Text = Color.FromArgb(242, 242, 242);
        public static readonly Color Dim = Color.FromArgb(140, 140, 148);

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Crescent: a disc with a second disc cut out of it.
        public static void Moon(Graphics g, RectangleF r, Color c)
        {
            using (GraphicsPath disc = new GraphicsPath())
            using (GraphicsPath cut = new GraphicsPath())
            {
                disc.AddEllipse(r);
                cut.AddEllipse(r.X + r.Width * 0.32f, r.Y - r.Height * 0.14f, r.Width * 0.86f, r.Height * 0.86f);
                using (Region reg = new Region(disc))
                using (SolidBrush b = new SolidBrush(c))
                {
                    reg.Exclude(cut);
                    g.FillRegion(b, reg);
                }
            }
        }

        // Black and white tile; it flips to white while a timer or Keep awake is on.
        public static Icon MoonIcon(bool active)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (GraphicsPath tile = Round(new RectangleF(0, 0, 31, 31), 8))
                using (SolidBrush b = new SolidBrush(active ? Color.White : Color.Black))
                using (Pen edge = new Pen(Color.FromArgb(150, 150, 150), 1))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(b, tile);
                    g.DrawPath(edge, tile);
                    Moon(g, new RectangleF(5, 6, 21, 21), active ? Color.Black : Color.White);
                }
                IntPtr h = bmp.GetHicon();
                Icon copy = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return copy;
            }
        }
    }

    // A dark window that paints itself and remembers where its buttons are.
    public class DarkForm : Form
    {
        class Hit { public RectangleF R; public Action Click; public Action<int> Wheel; }
        bool dragging;
        Point grab;
        readonly List<Hit> hits = new List<Hit>();
        protected float S = 1f;
        protected Graphics G;

        public DarkForm(int w, int h)
        {
            using (Graphics g = CreateGraphics()) dpi = g.DpiX / 96f;
            S = dpi;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            BackColor = Theme.Back;
            Fit(w, h);
        }

        void Fit(int w, int h) { baseW = w; baseH = h; ClientSize = new Size((int)(w * S), (int)(h * S)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            hits.Clear();
            G = e.Graphics;
            G.SmoothingMode = SmoothingMode.AntiAlias;
            G.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            G.ScaleTransform(S, S);
            Draw();
            DrawGrip();
        }

        // Resizing: drag any edge or corner, or hold Ctrl and turn the wheel.
        float dpi = 1f;
        int zoom = 100, sides, baseW, baseH, startZoom;
        Point startMouse;
        Rectangle startBounds;

        protected virtual int SavedZoom { get { return 100; } set { } }

        public void SetZoom(int percent)
        {
            percent = Math.Max(60, Math.Min(250, percent));
            if (baseW > 0)
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                int most = (int)(100 * Math.Min(wa.Width / (baseW * dpi), wa.Height / (baseH * dpi)));
                percent = Math.Min(percent, Math.Max(60, most));
            }
            zoom = percent;
            S = dpi * zoom / 100f;
            if (baseW > 0) Fit(baseW, baseH);
            Invalidate();
        }

        // 1 left, 2 right, 4 top, 8 bottom
        protected int Sides(Point p)
        {
            int edge = (int)(7 * dpi), corner = (int)(16 * dpi), w = ClientSize.Width, h = ClientSize.Height;
            bool cx = p.X < corner || p.X >= w - corner, cy = p.Y < corner || p.Y >= h - corner;
            int m = cx && cy ? corner : edge;
            return (p.X < m ? 1 : p.X >= w - m ? 2 : 0) | (p.Y < m ? 4 : p.Y >= h - m ? 8 : 0);
        }

        static Cursor CursorFor(int s)
        {
            if (s == 5 || s == 10) return Cursors.SizeNWSE;
            if (s == 6 || s == 9) return Cursors.SizeNESW;
            return (s & 3) != 0 ? Cursors.SizeWE : Cursors.SizeNS;
        }

        protected virtual void DoResize(int w, int h, int which)
        {
            float rw = w / (float)startBounds.Width, rh = h / (float)startBounds.Height;
            float ratio = (which & 3) == 0 ? rh : (which & 12) == 0 ? rw : Math.Abs(rw - 1) > Math.Abs(rh - 1) ? rw : rh;
            SetZoom((int)Math.Round(startZoom * ratio));
        }

        void ResizeTo(Point mouse)
        {
            int dx = mouse.X - startMouse.X, dy = mouse.Y - startMouse.Y;
            int w = startBounds.Width + ((sides & 2) != 0 ? dx : (sides & 1) != 0 ? -dx : 0);
            int h = startBounds.Height + ((sides & 8) != 0 ? dy : (sides & 4) != 0 ? -dy : 0);
            DoResize(w, h, sides);
            // The opposite edge stays where it was.
            Location = new Point((sides & 1) != 0 ? startBounds.Right - Width : startBounds.X,
                                 (sides & 4) != 0 ? startBounds.Bottom - Height : startBounds.Y);
        }

        void DrawGrip()
        {
            float w = ClientSize.Width / S, h = ClientSize.Height / S;
            using (Pen p = new Pen(Theme.Dim, 1))
                for (int i = 4; i <= 10; i += 3) G.DrawLine(p, w - i - 2, h - 2, w - 2, h - i - 2);
        }

        protected virtual void Draw() { }

        protected void Label(string s, float size, Color c, RectangleF r, StringAlignment align)
        {
            using (Font f = new Font("Segoe UI", size * 96f / 72f * 0.75f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = align;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                G.DrawString(s, f, b, r, sf);
            }
        }

        protected void Fill(RectangleF r, Color c)
        {
            using (GraphicsPath p = Theme.Round(r, 8))
            using (SolidBrush b = new SolidBrush(c)) G.FillPath(b, p);
        }

        protected void Button(RectangleF r, string text, Color back, Color fore, Action click)
        {
            Fill(r, back);
            Label(text, 10.5f, fore, r, StringAlignment.Center);
            OnHit(r, click);
        }

        protected void Switch(float x, float y, bool on, Color accent, Action click)
        {
            RectangleF r = new RectangleF(x, y, 40, 20);
            using (GraphicsPath p = Theme.Round(r, 10))
            using (SolidBrush b = new SolidBrush(on ? accent : Color.FromArgb(60, 60, 66))) G.FillPath(b, p);
            using (SolidBrush b = new SolidBrush(on ? Theme.Back : Theme.Text))
                G.FillEllipse(b, on ? x + 23 : x + 3, y + 3, 14, 14);
            OnHit(r, click);
        }

        protected void OnHit(RectangleF r, Action click) { Hit h = new Hit(); h.R = r; h.Click = click; hits.Add(h); }

        protected void OnWheel(RectangleF r, Action<int> wheel) { Hit h = new Hit(); h.R = r; h.Wheel = wheel; hits.Add(h); }

        Hit Find(Point p, bool wheel)
        {
            PointF u = new PointF(p.X / S, p.Y / S);
            foreach (Hit h in hits) if ((wheel ? h.Wheel != null : h.Click != null) && h.R.Contains(u)) return h;
            return null;
        }

        // Saved spot if there is one, otherwise the bottom right corner; always kept on screen.
        protected void Place(int x, int y)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (x == Settings.Unset || y == Settings.Unset) { x = wa.Right - Width - 12; y = wa.Bottom - Height - 12; }
            else wa = Screen.FromRectangle(new Rectangle(x, y, Width, Height)).WorkingArea;
            Location = new Point(Math.Max(wa.Left, Math.Min(x, wa.Right - Width)),
                                 Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height)));
        }

        // Dragging any empty part of the window moves it.
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Sides(e.Location) != 0)
            {
                sides = Sides(e.Location); startMouse = PointToScreen(e.Location); startBounds = Bounds; startZoom = zoom;
                base.OnMouseDown(e);
                return;
            }
            if (e.Button == MouseButtons.Left && Find(e.Location, false) == null) { dragging = true; grab = e.Location; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (sides != 0) { sides = 0; SavedZoom = zoom; Moved(); }
            if (dragging) { dragging = false; Moved(); }
            base.OnMouseUp(e);
        }

        protected virtual void Moved() { }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((Control.ModifierKeys & Keys.Control) != 0)
            {
                SetZoom(zoom + Math.Sign(e.Delta) * 10);
                SavedZoom = zoom;
                return;
            }
            Hit h = Find(e.Location, true);
            if (h != null && e.Delta != 0) { h.Wheel(Math.Sign(e.Delta)); Invalidate(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (sides != 0) ResizeTo(PointToScreen(e.Location));
            else if (dragging) Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y);
            else if (Sides(e.Location) != 0) Cursor = CursorFor(Sides(e.Location));
            else Cursor = Find(e.Location, false) != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (Sides(e.Location) != 0) return;
            Hit h = Find(e.Location, false);
            if (h != null && e.Button == MouseButtons.Left) { h.Click(); Invalidate(); }
        }
    }

    public class Panel : DarkForm
    {
        readonly App app;
        public DateTime HiddenAt = DateTime.MinValue;

        public Panel(App a) : base(320, 470) { app = a; Text = "Dusk"; SetZoom(a.Settings.PanelZoom); }

        protected override int SavedZoom { set { app.Settings.PanelZoom = value; app.Settings.Save(); } }

        public void ShowNearTray()
        {
            Place(app.Settings.PanelX, app.Settings.PanelY);
            Show();
            Native.SetForegroundWindow(Handle);
            Activate();
            Invalidate();
        }

        protected override void Moved() { app.Settings.PanelX = Left; app.Settings.PanelY = Top; app.Settings.Save(); }
        public void Dismiss() { if (Visible) { HiddenAt = DateTime.UtcNow; Hide(); } }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Dismiss(); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Dismiss(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Dismiss(); }
            base.OnFormClosing(e);
        }

        protected override void Draw()
        {
            Settings s = app.Settings;
            Color acc = s.AccentColor;
            Theme.Moon(G, new RectangleF(20, 18, 16, 16), Theme.Text);
            Label("Dusk", 12, Theme.Text, new RectangleF(42, 14, 100, 24), StringAlignment.Near);
            Label("Settings", 10, Theme.Dim, new RectangleF(220, 14, 80, 24), StringAlignment.Far);
            OnHit(new RectangleF(240, 14, 60, 24), app.ShowSettings);

            RectangleF ring = new RectangleF(85, 52, 150, 150);
            using (Pen p = new Pen(Theme.Card, 7)) G.DrawEllipse(p, ring);
            if (app.Running)
                using (Pen p = new Pen(acc, 7))
                    G.DrawArc(p, ring, -90, 360f * (float)(app.Remaining.TotalSeconds / (app.Minutes * 60.0)));
            string big = app.Running ? App.Clock(app.Remaining) : s.Minutes + " min";
            Label(big, 24, Theme.Text, new RectangleF(85, 95, 150, 46), StringAlignment.Center);
            Label(app.Running ? "until " + App.ActionName(s.Action).ToLower() : "ready", 10, Theme.Dim,
                  new RectangleF(85, 140, 150, 22), StringAlignment.Center);

            if (!app.Running)
                OnWheel(ring, delegate(int d) { app.Pick(Settings.Clamp(s.Minutes + d * 5, 5, 600)); });

            int[] mins = { 15, 30, 60 };
            for (int i = 0; i < 3; i++)
            {
                int m = mins[i];
                bool sel = s.Minutes == m;
                Button(new RectangleF(20 + i * 71, 218, 64, 30), m + "m", sel ? acc : Theme.Card,
                       sel ? Theme.Back : Theme.Text, delegate { app.Pick(m); });
            }
            bool custom = s.Minutes != 15 && s.Minutes != 30 && s.Minutes != 60;
            Button(new RectangleF(233, 218, 67, 30), "Custom", custom ? acc : Theme.Card,
                   custom ? Theme.Back : Theme.Text, app.AskCustom);

            Label("When time is up", 10, Theme.Dim, new RectangleF(20, 256, 200, 22), StringAlignment.Near);
            for (int i = 0; i < 4; i++)
            {
                PowerAction a = (PowerAction)i;
                RectangleF r = new RectangleF(20 + (i % 2) * 143, 282 + (i / 2) * 38, 137, 32);
                Button(r, App.ActionName(a), Theme.Card, s.Action == a ? acc : Theme.Text,
                       delegate { s.Action = a; s.Save(); });
                if (s.Action == a)
                    using (GraphicsPath p = Theme.Round(r, 8))
                    using (Pen pen = new Pen(acc, 1.5f)) G.DrawPath(pen, p);
            }

            Label("Keep awake", 10.5f, Theme.Text, new RectangleF(20, 366, 160, 24), StringAlignment.Near);
            Switch(260, 368, app.Awake, acc, app.ToggleAwake);

            if (app.Running)
                Button(new RectangleF(20, 412, 280, 38), "Cancel timer", Theme.Card, Theme.Text, app.StopTimer);
            else
                Button(new RectangleF(20, 412, 280, 38), "Start timer", acc, Theme.Back, app.StartTimer);
        }
    }

    public class SettingsForm : DarkForm
    {
        readonly App app;

        public SettingsForm(App a) : base(360, 400)
        {
            app = a; Text = "Dusk settings";
            TopMost = false;
            SetZoom(a.Settings.SettingsZoom);
            Place(a.Settings.SettingsX, a.Settings.SettingsY);
        }

        protected override int SavedZoom { set { app.Settings.SettingsZoom = value; app.Settings.Save(); } }
        protected override void Moved() { app.Settings.SettingsX = Left; app.Settings.SettingsY = Top; app.Settings.Save(); }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); }

        void Row(int i, string name) { Label(name, 10.5f, Theme.Text, new RectangleF(24, 60 + i * 44, 180, 28), StringAlignment.Near); }

        void Stepper(int i, string value, Action less, Action more)
        {
            float y = 60 + i * 44;
            Button(new RectangleF(212, y, 28, 28), "-", Theme.Card, Theme.Text, less);
            Label(value, 10.5f, Theme.Text, new RectangleF(240, y, 68, 28), StringAlignment.Center);
            Button(new RectangleF(308, y, 28, 28), "+", Theme.Card, Theme.Text, more);
            OnWheel(new RectangleF(212, y, 124, 28), delegate(int d) { if (d > 0) more(); else less(); });
        }

        void Changed() { app.Settings.Save(); app.Refresh(); }

        protected override void Draw()
        {
            Settings s = app.Settings;
            Label("Settings", 14, Theme.Text, new RectangleF(24, 16, 200, 28), StringAlignment.Near);
            Button(new RectangleF(308, 16, 28, 28), "x", Theme.Card, Theme.Text, Close);

            Row(0, "Start with Windows");
            Switch(296, 64 + 0 * 44, Settings.StartWithWindows, s.AccentColor,
                   delegate { Settings.StartWithWindows = !Settings.StartWithWindows; });
            Row(1, "Default time");
            Stepper(1, s.Minutes + " min",
                delegate { s.Minutes = Settings.Clamp(s.Minutes - 5, 5, 600); Changed(); },
                delegate { s.Minutes = Settings.Clamp(s.Minutes + 5, 5, 600); Changed(); });
            Row(2, "Default action");
            Button(new RectangleF(212, 148, 124, 28), App.ActionName(s.Action), Theme.Card, Theme.Text,
                delegate { s.Action = (PowerAction)(((int)s.Action + 1) % 4); Changed(); });
            Row(3, "\"Still watching?\" wait");
            Stepper(3, s.WaitSeconds + " sec",
                delegate { s.WaitSeconds = Settings.Clamp(s.WaitSeconds - 10, 10, 600); Changed(); },
                delegate { s.WaitSeconds = Settings.Clamp(s.WaitSeconds + 10, 10, 600); Changed(); });
            Row(4, "Chime sound");
            Switch(296, 64 + 4 * 44, s.Chime, s.AccentColor, delegate { s.Chime = !s.Chime; if (s.Chime) SystemSounds.Exclamation.Play(); Changed(); });
            Row(5, "Pause video first");
            Switch(296, 64 + 5 * 44, s.PauseMedia, s.AccentColor, delegate { s.PauseMedia = !s.PauseMedia; Changed(); });
            Row(6, "Accent colour");
            Button(new RectangleF(212, 324, 124, 28), Settings.AccentNames[s.Accent], Theme.Card, s.AccentColor,
                delegate { s.Accent = (s.Accent + 1) % 4; Changed(); });
        }
    }

    public class CustomForm : DarkForm
    {
        readonly App app;
        public int Minutes;
        bool typed;

        public CustomForm(App a) : base(260, 170)
        {
            app = a; Text = "Minutes"; Minutes = a.Settings.Minutes;
            StartPosition = FormStartPosition.CenterScreen;
            SetZoom(a.Settings.CustomZoom);
        }

        protected override int SavedZoom { set { app.Settings.CustomZoom = value; app.Settings.Save(); } }

        void Set(int m) { Minutes = Settings.Clamp(m, 1, 600); Invalidate(); }

        void Accept() { DialogResult = DialogResult.OK; }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (char.IsDigit(e.KeyChar)) { Minutes = Math.Min(600, (typed ? Minutes * 10 : 0) + (e.KeyChar - '0')); typed = true; }
            else if (e.KeyChar == '\b') { Minutes /= 10; typed = true; }
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel;
            if (e.KeyCode == Keys.Enter) { Set(Minutes); Accept(); }
        }

        protected override void Draw()
        {
            Label("Type or scroll the minutes", 10, Theme.Dim, new RectangleF(0, 14, 260, 22), StringAlignment.Center);
            Button(new RectangleF(30, 52, 36, 36), "-", Theme.Card, Theme.Text, delegate { Set(Minutes - 5); });
            Label(Minutes + " min", 20, Theme.Text, new RectangleF(66, 50, 128, 40), StringAlignment.Center);
            Button(new RectangleF(194, 52, 36, 36), "+", Theme.Card, Theme.Text, delegate { Set(Minutes + 5); });
            OnWheel(new RectangleF(30, 50, 200, 40), delegate(int d) { Set(Minutes + d); });
            Button(new RectangleF(30, 112, 96, 34), "Cancel", Theme.Card, Theme.Text, delegate { DialogResult = DialogResult.Cancel; });
            Button(new RectangleF(134, 112, 96, 34), "OK", app.Settings.AccentColor, Theme.Back,
                   delegate { Set(Minutes); Accept(); });
        }
    }

    public class Prompt : DarkForm
    {
        readonly App app;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        int left;
        uint seenInput;
        DateTime shownAt;
        bool moved;

        public Prompt(App a) : base(320, 250)
        {
            app = a; Text = "Still watching?";
            SetZoom(a.Settings.PromptZoom);
            left = a.Settings.WaitSeconds;
            tick.Interval = 1000;
            tick.Tick += delegate { Step(); };
        }

        protected override int SavedZoom { set { app.Settings.PromptZoom = value; app.Settings.Save(); } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            shownAt = DateTime.UtcNow;
            seenInput = Native.LastInput();
            if (app.Settings.Chime) SystemSounds.Exclamation.Play();
            tick.Start();
        }

        // Any mouse or key input restarts the wait, so a person who is there is never cut off mid-reach.
        void Step()
        {
            uint input = Native.LastInput();
            if (input != seenInput && (DateTime.UtcNow - shownAt).TotalSeconds > 2)
            {
                left = app.Settings.WaitSeconds;
                moved = true;
            }
            else left--;
            seenInput = input;
            Invalidate();
            if (left <= 0) Finish(app.DoAction);
        }

        void Finish(Action then)
        {
            tick.Stop();
            Close();
            then();
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { tick.Dispose(); base.OnFormClosed(e); }

        protected override void Draw()
        {
            Settings s = app.Settings;
            Theme.Moon(G, new RectangleF(146, 22, 30, 30), Theme.Text);
            Label("Still watching?", 16, Theme.Text, new RectangleF(0, 60, 320, 34), StringAlignment.Center);
            Label(App.ActionName(s.Action) + " in " + left + " seconds" + (moved ? " (you moved)" : ""), 10, Theme.Dim,
                  new RectangleF(0, 94, 320, 24), StringAlignment.Center);
            Button(new RectangleF(20, 128, 280, 38), "Keep going " + app.Minutes + " min", s.AccentColor, Theme.Back,
                delegate { Finish(app.StartTimer); });
            Button(new RectangleF(20, 172, 137, 32), App.ActionName(s.Action) + " now", Theme.Card, Theme.Text,
                delegate { Finish(app.DoAction); });
            Button(new RectangleF(163, 172, 137, 32), "Cancel timer", Theme.Card, Theme.Text,
                delegate { Finish(app.StopTimer); });
        }
    }

    public class App : ApplicationContext
    {
        public readonly Settings Settings = Settings.Load();
        public bool Awake;
        public bool Running;
        public int Minutes = 30;
        DateTime end;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Panel panel;
        SettingsForm settingsForm;
        Prompt prompt;
        Icon icon;
        bool iconActive;

        public App()
        {
            panel = new Panel(this);
            IntPtr force = panel.Handle;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkMenu();
            menu.Items.Add("Start timer", null, delegate { StartTimer(); });
            menu.Items.Add("Cancel timer", null, delegate { StopTimer(); });
            ToolStripMenuItem keep = new ToolStripMenuItem("Keep awake", null, delegate { ToggleAwake(); });
            menu.Items.Add(keep);
            menu.Items.Add("Settings", null, delegate { ShowSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit", null, delegate { Quit(); });
            menu.Items.Add("Made by Kushagra").Enabled = false;
            menu.Opening += delegate { keep.Checked = Awake; };
            tray.ContextMenuStrip = menu;
            tray.MouseUp += delegate(object o, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                // Clicking the icon first closes an open panel; don't reopen it straight away.
                if ((DateTime.UtcNow - panel.HiddenAt).TotalMilliseconds > 300) panel.ShowNearTray();
            };
            timer.Interval = 500;
            timer.Tick += delegate { Tick(); };
            SystemEvents.PowerModeChanged += OnPower;
            Refresh();
            tray.Visible = true;
        }

        public TimeSpan Remaining { get { TimeSpan t = end - DateTime.UtcNow; return t > TimeSpan.Zero ? t : TimeSpan.Zero; } }

        public static string Clock(TimeSpan t)
        {
            int total = (int)Math.Ceiling(t.TotalSeconds);
            return (total / 60) + ":" + (total % 60).ToString("00");
        }

        public static string ActionName(PowerAction a)
        {
            if (a == PowerAction.ShutDown) return "Shut down";
            if (a == PowerAction.LogOut) return "Log out";
            return a.ToString();
        }

        public void StartTimer()
        {
            if (prompt != null) prompt.Close();
            Minutes = Settings.Minutes;
            end = DateTime.UtcNow.AddMinutes(Minutes);
            Running = true;
            timer.Start();
            Refresh();
        }

        public void StopTimer()
        {
            if (prompt != null) prompt.Close();
            Running = false;
            timer.Stop();
            Refresh();
        }

        public void Pick(int minutes)
        {
            Settings.Minutes = minutes;
            Settings.Save();
            if (Running) StartTimer();
        }

        public void ToggleAwake() { Awake = !Awake; Refresh(); }

        void Tick()
        {
            if (Running && Remaining == TimeSpan.Zero && prompt == null)
            {
                Running = false;
                timer.Stop();
                panel.Dismiss();
                prompt = new Prompt(this);
                prompt.FormClosed += delegate { prompt = null; Refresh(); };
                // Stay awake while the question is on screen.
                Native.KeepAwake(true);
                prompt.Show();
                return;
            }
            Refresh();
        }

        // Updates the wake lock, tray icon, tooltip and open windows.
        public void Refresh()
        {
            Native.KeepAwake(Awake || Running || prompt != null);
            bool active = Awake || Running;
            if (icon == null || active != iconActive)
            {
                Icon old = icon;
                icon = Theme.MoonIcon(active);
                tray.Icon = icon;
                iconActive = active;
                if (old != null) old.Dispose();
            }
            tray.Text = Running ? "Dusk: " + ActionName(Settings.Action) + " in " + Clock(Remaining)
                                : Awake ? "Dusk: keeping awake" : "Dusk";
            if (panel.Visible) panel.Invalidate();
            if (settingsForm != null) settingsForm.Invalidate();
        }

        public void ShowSettings()
        {
            panel.Dismiss();
            if (settingsForm == null)
            {
                settingsForm = new SettingsForm(this);
                settingsForm.FormClosed += delegate { settingsForm = null; };
            }
            settingsForm.Show();
            settingsForm.Activate();
        }

        public void AskCustom()
        {
            panel.Dismiss();
            using (CustomForm f = new CustomForm(this))
                if (f.ShowDialog() == DialogResult.OK) Pick(f.Minutes);
            panel.ShowNearTray();
        }

        public void DoAction()
        {
            Running = false;
            timer.Stop();
            if (Settings.PauseMedia)
            {
                Thread.Sleep(1500); // let the chime finish before listening
                if (Audio.IsPlaying()) Audio.PressPlayPause();
            }
            Awake = false;
            Refresh();
            // No /f: Windows will not force-close apps that hold unsaved work.
            if (Settings.Action == PowerAction.Sleep)
            {
                if (!Application.SetSuspendState(PowerState.Suspend, false, false))
                    tray.ShowBalloonTip(5000, "Dusk", "Windows did not allow sleep.", ToolTipIcon.Warning);
            }
            else if (Settings.Action == PowerAction.ShutDown) Run("/s /t 0");
            else if (Settings.Action == PowerAction.Restart) Run("/r /t 0");
            else Run("/l");
        }

        static void Run(string args)
        {
            ProcessStartInfo p = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), args);
            p.CreateNoWindow = true;
            p.UseShellExecute = false;
            Process.Start(p);
        }

        // If the laptop was put to sleep by hand, an old timer must not fire on wake.
        void OnPower(object o, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            panel.BeginInvoke(new Action(delegate
            {
                if (prompt != null) prompt.Close();
                StopTimer();
            }));
        }

        void Quit()
        {
            SystemEvents.PowerModeChanged -= OnPower;
            Native.KeepAwake(false);
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (Mutex m = new Mutex(true, "Dusk_SingleInstance", out first))
            {
                if (!first) return;
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new App());
            }
        }
    }
}
