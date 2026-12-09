// OverlayFenster: zeigt das On-Screen-Display von RivaTuner (RTSS) auf dem Desktop an,
// auch ohne laufendes Spiel - skalierbar.
//
// Funktionsweise: RTSS kann nur in 3D-Programme zeichnen. Ein fast unsichtbares OpenGL-Fenster
// fester Größe (GLHost) gibt RTSS eine Zeichenfläche. Einmal pro Sekunde wird dessen Bild
// ausgelesen und im eigentlichen Anzeigefenster (OverlayForm) in der gewählten Größe dargestellt.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [DllImport("user32")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main()
    {
        bool created;
        using (var mutex = new Mutex(true, "OverlayFenster_SingleInstance", out created))
        {
            if (!created) return;
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.Run(new OverlayForm());
        }
    }
}

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct PIXELFORMATDESCRIPTOR
    {
        public ushort nSize, nVersion; public uint dwFlags; public byte iPixelType, cColorBits,
        cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift, cAlphaBits, cAlphaShift,
        cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits,
        cStencilBits, cAuxBuffers, iLayerType, bReserved; public uint dwLayerMask, dwVisibleMask, dwDamageMask;
    }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; public POINT(int a, int b) { x = a; y = b; } }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int a, int b) { cx = a; cy = b; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte a, uint f);
    [DllImport("user32")] public static extern bool ReleaseCapture();
    [DllImport("user32")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst,
        ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("gdi32")] public static extern int ChoosePixelFormat(IntPtr dc, ref PIXELFORMATDESCRIPTOR p);
    [DllImport("gdi32")] public static extern bool SetPixelFormat(IntPtr dc, int f, ref PIXELFORMATDESCRIPTOR p);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("opengl32")] public static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport("opengl32")] public static extern bool wglMakeCurrent(IntPtr dc, IntPtr rc);
    [DllImport("opengl32")] public static extern bool wglDeleteContext(IntPtr rc);
    [DllImport("opengl32")] public static extern bool wglSwapBuffers(IntPtr dc);
    [DllImport("opengl32")] public static extern void glClearColor(float r, float g, float b, float a);
    [DllImport("opengl32")] public static extern void glClear(uint mask);
    [DllImport("opengl32")] public static extern void glViewport(int x, int y, int w, int h);
    [DllImport("opengl32")] public static extern void glReadBuffer(uint mode);
    [DllImport("opengl32")] public static extern void glPixelStorei(uint p, int v);
    [DllImport("opengl32")] public static extern void glFinish();
    [DllImport("opengl32")] public static extern void glReadPixels(int x, int y, int w, int h, uint fmt, uint type, byte[] data);

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80,
                     WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000;
}

// Fast unsichtbares OpenGL-Fenster fester Größe, in das RTSS zeichnet.
class GLHost : Form
{
    public const int BaseW = 540, BaseH = 380;
    IntPtr hdc, hglrc;
    byte[] pixels = new byte[BaseW * BaseH * 4];

    public GLHost()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "OverlayFenster GL";
        Bounds = new Rectangle(0, 0, BaseW, BaseH);
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT;
            cp.ClassStyle |= 0x20; // CS_OWNDC
            return cp;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetLayeredWindowAttributes(Handle, 0, 1, 0x2); // praktisch unsichtbar, RTSS zeichnet trotzdem
        hdc = Native.GetDC(Handle);
        var pfd = new Native.PIXELFORMATDESCRIPTOR
        {
            nSize = (ushort)Marshal.SizeOf(typeof(Native.PIXELFORMATDESCRIPTOR)), nVersion = 1,
            dwFlags = 0x4 | 0x20 | 0x1, // DRAW_TO_WINDOW | SUPPORT_OPENGL | DOUBLEBUFFER
            iPixelType = 0, cColorBits = 32, cAlphaBits = 8
        };
        Native.SetPixelFormat(hdc, Native.ChoosePixelFormat(hdc, ref pfd), ref pfd);
        hglrc = Native.wglCreateContext(hdc);
        Native.wglMakeCurrent(hdc, hglrc);
    }

    // Ein Bild ausgeben (RTSS zeichnet beim Swap hinein) und das Ergebnis auslesen.
    public Bitmap RenderAndGrab()
    {
        if (hglrc == IntPtr.Zero) return null;
        Native.wglMakeCurrent(hdc, hglrc);
        Native.glViewport(0, 0, BaseW, BaseH);
        Native.glClearColor(0, 0, 0, 0);
        Native.glClear(0x4000);
        Native.wglSwapBuffers(hdc);
        Native.glFinish();
        Native.glReadBuffer(0x404); // GL_FRONT: enthält jetzt das RTSS-Overlay
        Native.glPixelStorei(0x0D05, 1); // GL_PACK_ALIGNMENT
        Native.glReadPixels(0, 0, BaseW, BaseH, 0x80E1, 0x1401, pixels); // GL_BGRA, GL_UNSIGNED_BYTE

        var bmp = new Bitmap(BaseW, BaseH, PixelFormat.Format32bppPArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, BaseW, BaseH), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        var row = new byte[BaseW * 4];
        for (int y = 0; y < BaseH; y++)
        {
            Buffer.BlockCopy(pixels, (BaseH - 1 - y) * BaseW * 4, row, 0, row.Length); // OpenGL ist unten-oben
            for (int i = 0; i < row.Length; i += 4)
            {
                byte a = row[i + 3]; // vorgemultipliziert: Farbe darf Alpha nicht überschreiten
                if (row[i] > a) row[i] = a;
                if (row[i + 1] > a) row[i + 1] = a;
                if (row[i + 2] > a) row[i + 2] = a;
            }
            Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
        }
        bmp.UnlockBits(data);
        return bmp;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (hglrc != IntPtr.Zero) { Native.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); Native.wglDeleteContext(hglrc); }
        if (hdc != IntPtr.Zero) Native.ReleaseDC(Handle, hdc);
        base.OnFormClosed(e);
    }
}

// Sichtbares, skalierbares Anzeigefenster mit Tray-Menü.
class OverlayForm : Form
{
    readonly GLHost gl = new GLHost();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    ToolStripMenuItem miClickThrough, miAutostart;
    bool clickThrough = true;
    bool blackBg = false;
    float scale = 1.0f;
    readonly string iniPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "OverlayFenster.ini");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public OverlayForm()
    {
        Text = "OverlayFenster";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Left + 10, wa.Top + 10);
        LoadSettings();
        Size = ScaledSize();

        BuildTray();
        timer.Interval = 1000; // 1 Bild/s spart Leistung, RTSS aktualisiert die Werte ohnehin 1x/s
        timer.Tick += delegate { UpdateOverlay(); };
        MouseDown += OnDragMouseDown;
    }

    Size ScaledSize() { return new Size((int)(GLHost.BaseW * scale), (int)(GLHost.BaseH * scale)); }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED;
            return cp;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        TopMost = true;
        ApplyClickThrough();
        PlaceGL();
        gl.Show();
        timer.Start();
    }

    void PlaceGL()
    {
        // GL-Fenster liegt unsichtbar an der Position des Anzeigefensters (muss auf dem Bildschirm sein)
        gl.Location = Location;
    }

    protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); PlaceGL(); }

    void UpdateOverlay()
    {
        using (var src = gl.RenderAndGrab())
        {
            if (src == null) return;
            var sz = ScaledSize();
            using (var dst = new Bitmap(sz.Width, sz.Height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(dst))
                {
                    g.Clear(blackBg ? Color.Black : Color.Transparent);
                    g.CompositingMode = blackBg ? CompositingMode.SourceOver : CompositingMode.SourceCopy;
                    g.InterpolationMode = scale == 1f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(src, new Rectangle(0, 0, sz.Width, sz.Height));
                }
                Present(dst);
            }
        }
    }

    void Present(Bitmap bmp)
    {
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        IntPtr mem = Native.CreateCompatibleDC(screen);
        IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr old = Native.SelectObject(mem, hbmp);
        var size = new Native.SIZE(bmp.Width, bmp.Height);
        var src = new Native.POINT(0, 0);
        var dst = new Native.POINT(Left, Top);
        var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        Native.SelectObject(mem, old);
        Native.DeleteObject(hbmp);
        Native.DeleteDC(mem);
        Native.ReleaseDC(IntPtr.Zero, screen);
    }

    void ApplyClickThrough()
    {
        int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
        if (clickThrough) ex |= Native.WS_EX_TRANSPARENT; else ex &= ~Native.WS_EX_TRANSPARENT;
        Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
        if (miClickThrough != null) miClickThrough.Checked = clickThrough;
    }

    void OnDragMouseDown(object s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || clickThrough) return;
        Native.ReleaseCapture();
        Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
        SaveSettings();
    }

    // ---- Tray-Menü ----
    void BuildTray()
    {
        var menu = new ContextMenuStrip();
        miClickThrough = new ToolStripMenuItem("Durchklicken (aus = Fenster mit Maus verschieben)", null,
            delegate { clickThrough = !clickThrough; ApplyClickThrough(); SaveSettings(); });
        miClickThrough.Checked = clickThrough;
        menu.Items.Add(miClickThrough);

        var pos = new ToolStripMenuItem("Position");
        pos.DropDownItems.Add("Oben links", null, delegate { Snap(0); });
        pos.DropDownItems.Add("Oben rechts", null, delegate { Snap(1); });
        pos.DropDownItems.Add("Unten links", null, delegate { Snap(2); });
        pos.DropDownItems.Add("Unten rechts", null, delegate { Snap(3); });
        menu.Items.Add(pos);

        var size = new ToolStripMenuItem("Größe");
        size.DropDownItems.Add("Klein (75 %)", null, delegate { SetScale(0.75f); });
        size.DropDownItems.Add("Normal (100 %)", null, delegate { SetScale(1.0f); });
        size.DropDownItems.Add("Groß (150 %)", null, delegate { SetScale(1.5f); });
        size.DropDownItems.Add("Sehr groß (200 %)", null, delegate { SetScale(2.0f); });
        menu.Items.Add(size);

        var bg = new ToolStripMenuItem("Hintergrund");
        bg.DropDownItems.Add("Durchsichtig", null, delegate { blackBg = false; SaveSettings(); UpdateOverlay(); });
        bg.DropDownItems.Add("Schwarz", null, delegate { blackBg = true; SaveSettings(); UpdateOverlay(); });
        menu.Items.Add(bg);

        menu.Items.Add(new ToolStripMenuItem("Ein-/Ausblenden", null, delegate { Visible = !Visible; }));

        miAutostart = new ToolStripMenuItem("Mit Windows starten", null, delegate { ToggleAutostart(); });
        miAutostart.Checked = IsAutostart();
        menu.Items.Add(miAutostart);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Beenden", null, delegate { Close(); });

        tray.Icon = MakeIcon();
        tray.Text = "OverlayFenster (RTSS)";
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { Visible = !Visible; };
        tray.Visible = true;
    }

    static Icon MakeIcon()
    {
        var bmp = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.FillRectangle(Brushes.Black, 0, 1, 16, 14);
            g.FillRectangle(Brushes.LimeGreen, 2, 9, 2, 4);
            g.FillRectangle(Brushes.Yellow, 6, 6, 2, 7);
            g.FillRectangle(Brushes.OrangeRed, 10, 3, 2, 10);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    void SetScale(float s)
    {
        scale = s;
        Size = ScaledSize();
        SaveSettings();
        UpdateOverlay();
    }

    void Snap(int corner)
    {
        var wa = Screen.FromPoint(Location).WorkingArea;
        var sz = ScaledSize();
        int x = (corner == 1 || corner == 3) ? wa.Right - sz.Width - 10 : wa.Left + 10;
        int y = (corner == 2 || corner == 3) ? wa.Bottom - sz.Height - 10 : wa.Top + 10;
        Location = new Point(x, y);
        SaveSettings();
        UpdateOverlay();
    }

    bool IsAutostart()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            return k != null && k.GetValue("OverlayFenster") != null;
    }

    void ToggleAutostart()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (IsAutostart()) k.DeleteValue("OverlayFenster", false);
            else k.SetValue("OverlayFenster", "\"" + Application.ExecutablePath + "\"");
        }
        miAutostart.Checked = IsAutostart();
    }

    // ---- Einstellungen ----
    void LoadSettings()
    {
        if (!File.Exists(iniPath)) return;
        try
        {
            int x = Left, y = Top;
            foreach (var line in File.ReadAllLines(iniPath))
            {
                var p = line.Split(new[] { '=' }, 2);
                if (p.Length != 2) continue;
                string k = p[0].Trim(), v = p[1].Trim();
                if (k == "X") x = int.Parse(v);
                else if (k == "Y") y = int.Parse(v);
                else if (k == "Scale") scale = float.Parse(v, CultureInfo.InvariantCulture);
                else if (k == "ClickThrough") clickThrough = v == "1";
                else if (k == "BlackBackground") blackBg = v == "1";
            }
            if (scale < 0.5f || scale > 3f) scale = 1f;
            var r = new Rectangle(x, y, 100, 100);
            foreach (var s in Screen.AllScreens)
                if (s.WorkingArea.IntersectsWith(r)) { Location = new Point(x, y); break; }
        }
        catch { }
    }

    void SaveSettings()
    {
        try
        {
            File.WriteAllLines(iniPath, new[] {
                "X=" + Left, "Y=" + Top,
                "Scale=" + scale.ToString(CultureInfo.InvariantCulture),
                "ClickThrough=" + (clickThrough ? "1" : "0"),
                "BlackBackground=" + (blackBg ? "1" : "0") });
        }
        catch { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SaveSettings();
        timer.Stop();
        tray.Visible = false;
        gl.Close();
        base.OnFormClosed(e);
    }
}
