// OverlayFenster: kleines, immer sichtbares OpenGL-Fenster, in das RivaTuner (RTSS)
// sein On-Screen-Display zeichnen kann - auch ohne laufendes Spiel.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [STAThread]
    static void Main()
    {
        bool created;
        using (var mutex = new Mutex(true, "OverlayFenster_SingleInstance", out created))
        {
            if (!created) return;
            Application.EnableVisualStyles();
            Application.Run(new OverlayForm());
        }
    }
}

class OverlayForm : Form
{
    // ---- Win32 / OpenGL ----
    [StructLayout(LayoutKind.Sequential)]
    struct PIXELFORMATDESCRIPTOR
    {
        public ushort nSize, nVersion; public uint dwFlags; public byte iPixelType, cColorBits,
        cRedBits, cRedShift, cGreenBits, cGreenShift, cBlueBits, cBlueShift, cAlphaBits, cAlphaShift,
        cAccumBits, cAccumRedBits, cAccumGreenBits, cAccumBlueBits, cAccumAlphaBits, cDepthBits,
        cStencilBits, cAuxBuffers, iLayerType, bReserved; public uint dwLayerMask, dwVisibleMask, dwDamageMask;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct DWM_BLURBEHIND { public uint dwFlags; public bool fEnable; public IntPtr hRgnBlur; public bool fTransitionOnMaximized; }

    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte a, uint f);
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("gdi32")] static extern int ChoosePixelFormat(IntPtr dc, ref PIXELFORMATDESCRIPTOR p);
    [DllImport("gdi32")] static extern bool SetPixelFormat(IntPtr dc, int f, ref PIXELFORMATDESCRIPTOR p);
    [DllImport("gdi32")] static extern bool SwapBuffers(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateRectRgn(int a, int b, int c, int d);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("dwmapi")] static extern int DwmEnableBlurBehindWindow(IntPtr h, ref DWM_BLURBEHIND b);
    [DllImport("opengl32")] static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport("opengl32")] static extern bool wglMakeCurrent(IntPtr dc, IntPtr rc);
    [DllImport("opengl32")] static extern bool wglDeleteContext(IntPtr rc);
    [DllImport("opengl32")] static extern void glClearColor(float r, float g, float b, float a);
    [DllImport("opengl32")] static extern void glClear(uint mask);
    [DllImport("opengl32")] static extern void glViewport(int x, int y, int w, int h);
    [DllImport("opengl32")] static extern void glFinish();
    [DllImport("opengl32")] static extern bool wglSwapBuffers(IntPtr dc);

    const int GWL_EXSTYLE = -20;
    const int WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80,
              WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000;
    const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2;

    IntPtr hdc, hglrc;
    readonly System.Windows.Forms.Timer renderTimer = new System.Windows.Forms.Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    ToolStripMenuItem miClickThrough, miAutostart;
    bool clickThrough = true;
    float bgAlpha = 0f; // 0 = durchsichtig, 1 = schwarz
    readonly string iniPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "OverlayFenster.ini");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public OverlayForm()
    {
        Text = "OverlayFenster";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);

        var wa = Screen.PrimaryScreen.WorkingArea;
        Bounds = new Rectangle(wa.Left + 10, wa.Top + 10, 540, 380);
        LoadSettings();

        BuildTray();
        renderTimer.Interval = 1000; // 1 Bild/s spart Leistung, RTSS aktualisiert die Werte ohnehin 1x/s
        renderTimer.Tick += delegate { RenderFrame(); };
        MouseDown += OnDragMouseDown;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
            cp.ClassStyle |= 0x20; // CS_OWNDC
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Per-Pixel-Transparenz über DWM (funktioniert unter Windows 10/11 mit OpenGL)
        IntPtr rgn = CreateRectRgn(0, 0, -1, -1);
        var bb = new DWM_BLURBEHIND { dwFlags = 0x1 | 0x2, fEnable = true, hRgnBlur = rgn };
        DwmEnableBlurBehindWindow(Handle, ref bb);
        DeleteObject(rgn);

        hdc = GetDC(Handle);
        var pfd = new PIXELFORMATDESCRIPTOR
        {
            nSize = (ushort)Marshal.SizeOf(typeof(PIXELFORMATDESCRIPTOR)), nVersion = 1,
            dwFlags = 0x4 | 0x20 | 0x1 | 0x8000, // DRAW_TO_WINDOW | SUPPORT_OPENGL | DOUBLEBUFFER | SUPPORT_COMPOSITION
            iPixelType = 0, cColorBits = 32, cAlphaBits = 8, cDepthBits = 0
        };
        int fmt = ChoosePixelFormat(hdc, ref pfd);
        SetPixelFormat(hdc, fmt, ref pfd);
        hglrc = wglCreateContext(hdc);
        wglMakeCurrent(hdc, hglrc);
        ApplyClickThrough();
        renderTimer.Start();
    }

    void RenderFrame()
    {
        if (hglrc == IntPtr.Zero) return;
        wglMakeCurrent(hdc, hglrc);
        glViewport(0, 0, ClientSize.Width, ClientSize.Height);
        glClearColor(0, 0, 0, bgAlpha);
        glClear(0x4000); // GL_COLOR_BUFFER_BIT
        wglSwapBuffers(hdc);  // hier hängt sich RTSS ein und zeichnet das Overlay
    }

    protected override void OnPaint(PaintEventArgs e) { RenderFrame(); }

    void ApplyClickThrough()
    {
        int ex = GetWindowLong(Handle, GWL_EXSTYLE);
        if (clickThrough)
        {
            ex |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
            SetLayeredWindowAttributes(Handle, 0, 255, 0x2); // LWA_ALPHA, voll sichtbar
        }
        else
        {
            ex &= ~(WS_EX_LAYERED | WS_EX_TRANSPARENT);
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
        }
        if (miClickThrough != null) miClickThrough.Checked = clickThrough;
    }

    void OnDragMouseDown(object s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || clickThrough) return;
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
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
        size.DropDownItems.Add("Normal", null, delegate { Resize2(540, 380); });
        size.DropDownItems.Add("Groß", null, delegate { Resize2(680, 480); });
        
        size.DropDownItems.Add("Sehr groß", null, delegate { Resize2(840, 600); });
        menu.Items.Add(size);

        var bg = new ToolStripMenuItem("Hintergrund");
        bg.DropDownItems.Add("Durchsichtig", null, delegate { bgAlpha = 0f; SaveSettings(); });
        bg.DropDownItems.Add("Schwarz", null, delegate { bgAlpha = 1f; SaveSettings(); });
        menu.Items.Add(bg);

        var vis = new ToolStripMenuItem("Ein-/Ausblenden", null, delegate { Visible = !Visible; });
        menu.Items.Add(vis);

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

    void Snap(int corner)
    {
        var wa = Screen.FromControl(this).WorkingArea;
        int x = (corner == 1 || corner == 3) ? wa.Right - Width - 10 : wa.Left + 10;
        int y = (corner == 2 || corner == 3) ? wa.Bottom - Height - 10 : wa.Top + 10;
        Location = new Point(x, y);
        SaveSettings();
    }

    void Resize2(int w, int h) { Size = new Size(w, h); SaveSettings(); }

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
            int x = Left, y = Top, w = Width, h = Height;
            foreach (var line in File.ReadAllLines(iniPath))
            {
                var p = line.Split(new[] { '=' }, 2);
                if (p.Length != 2) continue;
                string k = p[0].Trim(), v = p[1].Trim();
                if (k == "X") x = int.Parse(v);
                else if (k == "Y") y = int.Parse(v);
                else if (k == "Width") w = int.Parse(v);
                else if (k == "Height") h = int.Parse(v);
                else if (k == "ClickThrough") clickThrough = v == "1";
                else if (k == "BgAlpha") bgAlpha = float.Parse(v, CultureInfo.InvariantCulture);
            }
            var r = new Rectangle(x, y, w, h);
            bool onScreen = false;
            foreach (var s in Screen.AllScreens) if (s.WorkingArea.IntersectsWith(r)) onScreen = true;
            if (onScreen) Bounds = r;
        }
        catch { }
    }

    void SaveSettings()
    {
        try
        {
            File.WriteAllLines(iniPath, new[] {
                "X=" + Left, "Y=" + Top, "Width=" + Width, "Height=" + Height,
                "ClickThrough=" + (clickThrough ? "1" : "0"),
                "BgAlpha=" + bgAlpha.ToString(CultureInfo.InvariantCulture) });
        }
        catch { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SaveSettings();
        renderTimer.Stop();
        tray.Visible = false;
        if (hglrc != IntPtr.Zero) { wglMakeCurrent(IntPtr.Zero, IntPtr.Zero); wglDeleteContext(hglrc); }
        if (hdc != IntPtr.Zero) ReleaseDC(Handle, hdc);
        base.OnFormClosed(e);
    }
}
