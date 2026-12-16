// RamGlance: always-on-top "pills" styled like the (Matter-themed) taskbar:
//   - RAM pill: physical memory + commit charge
//   - Claude pill: Claude plan limits (5-hour session, weekly, model-scoped weekly such as Fable)
// Build: C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /out:RamGlance.exe
//        /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll RamGlance.cs
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [STAThread]
    static void Main()
    {
        bool created;
        using (var mutex = new Mutex(true, "Local\\RamGlance.SingleInstance", out created))
        {
            if (!created) return;
            Native.SetProcessDPIAware();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288 /*Tls13*/;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var ram = new RamPill();
            var claude = new ClaudePill(ram);
            ram.Show();
            claude.Show();
            Application.Run(new ApplicationContext());
        }
    }
}

static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public class MEMORYSTATUSEX
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile,
                     ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX buffer);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;

    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; public POINT(int a, int b) { x = a; y = b; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);
}

// ================================================================================================
// Shared pill window: layered per-pixel alpha, topmost, draggable, lockable, remembers position.
// ================================================================================================
abstract class PillForm : Form
{
    protected const int H = 38, Radius = 8;

    // Colours measured from the Matter taskbar pills (dark translucent acrylic, white/grey text).
    protected static readonly Color PillColor = Color.FromArgb(232, 20, 20, 22);
    protected static readonly Color TextPrimary = Color.FromArgb(255, 255, 255);
    protected static readonly Color TextSecondary = Color.FromArgb(203, 203, 204);
    protected static readonly Color TrackColor = Color.FromArgb(70, 255, 255, 255);
    protected static readonly Color Good = Color.FromArgb(108, 203, 95);
    protected static readonly Color Warn = Color.FromArgb(255, 185, 0);
    protected static readonly Color Critical = Color.FromArgb(255, 107, 107);
    protected static readonly Color Divider = Color.FromArgb(45, 255, 255, 255);

    protected static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RamGlance");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Layout B: bold name, bar with the percentage right after it, dim detail.
    protected static readonly Font rowBold = new Font("Segoe UI Variable Text", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
    protected static readonly Font rowDim = new Font("Segoe UI Variable Text", 11.3f, FontStyle.Regular, GraphicsUnit.Pixel);
    protected static readonly StringFormat Typo = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };

    static readonly Graphics measureG = Graphics.FromImage(new Bitmap(1, 1));
    protected static float TextW(string t, Font f) { return measureG.MeasureString(t, f, PointF.Empty, Typo).Width; }

    // ---- metrics: 1-2 are stacked as rows, 3+ are shown as columns ----------------------------
    protected class Metric { public string Name, Detail, WidestDetail; public double Pct; }
    protected virtual List<Metric> Metrics() { return new List<Metric>(); }
    protected virtual int EmptyWidth { get { return 220; } }   // width when there is nothing to show

    const int RowsWidth = 236;
    const float RowPad = 9, RowBarX = 59, RowBarW = 52;
    const int ColPad = 10, DivSpace = 13, ColBarW = 56;

    static float ColWidth(Metric m)
    {
        return (float)Math.Ceiling(Math.Max(ColBarW + 6 + TextW("100%", rowBold), TextW(m.Name, rowBold) + 8 + TextW(m.WidestDetail ?? m.Detail ?? "", rowDim)));
    }
    static int WidthFor(List<Metric> ms)
    {
        if (ms.Count < 3) return RowsWidth;
        return (int)Math.Ceiling(ColPad * 2 + ms.Sum(m => ColWidth(m)) + DivSpace * (ms.Count - 1));
    }
    static string PctText(double pct) { return ((int)Math.Round(pct)) + "%"; }
    static StringFormat RightTrim() { return new StringFormat(Typo) { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter }; }

    void DrawMetrics(Graphics g, List<Metric> ms)
    {
        if (ms.Count == 1) DrawRow(g, 11, ms[0]);
        else if (ms.Count == 2) { DrawRow(g, 3, ms[0]); DrawRow(g, 19, ms[1]); }
        else
        {
            float x = ColPad;
            for (int i = 0; i < ms.Count; i++)
            {
                float w = ColWidth(ms[i]);
                if (i > 0) using (var b = new SolidBrush(Divider)) g.FillRectangle(b, x - 7, 8, 1, 22);
                DrawColumn(g, x, w, ms[i]);
                x += w + DivSpace;
            }
        }
    }

    // Row: name, bar, percentage right after the bar, detail right-aligned.
    void DrawRow(Graphics g, float y, Metric m)
    {
        using (var b = new SolidBrush(TextPrimary)) g.DrawString(m.Name, rowBold, b, new RectangleF(RowPad, y, 60, 16), Typo);
        DrawBar(g, RowBarX, y + 6, RowBarW, m.Pct);
        float px = RowBarX + RowBarW + 6;
        using (var b = new SolidBrush(Level(m.Pct, TextPrimary))) g.DrawString(PctText(m.Pct), rowBold, b, new RectangleF(px, y, 40, 16), Typo);
        float dx = px + TextW("100%", rowBold) + 6;
        using (var b = new SolidBrush(TextSecondary)) using (var sf = RightTrim())
            g.DrawString(m.Detail ?? "", rowDim, b, new RectangleF(dx, y + 0.5f, PillWidth - RowPad - dx, 16), sf);
    }

    // Column: name and detail on top, bar with the percentage right after it below.
    void DrawColumn(Graphics g, float x, float w, Metric m)
    {
        using (var b = new SolidBrush(TextPrimary)) g.DrawString(m.Name, rowBold, b, new RectangleF(x, 2, w, 16), Typo);
        float dx = x + TextW(m.Name, rowBold) + 8;
        using (var b = new SolidBrush(TextSecondary)) using (var sf = RightTrim())
            g.DrawString(m.Detail ?? "", rowDim, b, new RectangleF(dx, 2.5f, x + w - dx, 16), sf);
        DrawBar(g, x, 26, ColBarW, m.Pct);
        using (var b = new SolidBrush(Level(m.Pct, TextPrimary)))
            g.DrawString(PctText(m.Pct), rowBold, b, new RectangleF(x + ColBarW + 6, 20, 40, 16), Typo);
    }

    // A "Show X" menu item that never lets the last shown metric be switched off.
    protected static ToolStripMenuItem ToggleItem(string text, Func<bool> isOn, Func<int> shownCount, Action toggle)
    {
        var item = new ToolStripMenuItem(text) { Checked = isOn() };
        item.Click += (s, e) => { if (isOn() && shownCount() <= 1) return; toggle(); item.Checked = isOn(); };
        return item;
    }
    protected static HashSet<string> ReadSet(string file)
    {
        try { return new HashSet<string>(File.ReadAllText(file).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0)); }
        catch { return null; }
    }
    protected static void WriteSet(string file, IEnumerable<string> keys)
    {
        try { Directory.CreateDirectory(DataDir); File.WriteAllText(file, string.Join(",", keys)); } catch { }
    }

    protected readonly Font valueFont = new Font("Segoe UI Variable Text", 9f, FontStyle.Bold, GraphicsUnit.Point);
    protected readonly Font labelFont = new Font("Segoe UI Variable Text", 8.5f, FontStyle.Regular, GraphicsUnit.Point);
    protected readonly ToolTip tip = new ToolTip();
    Tip currentTip;

    readonly string posFile, lockFile;
    int pillWidth;
    Point dragStart; bool dragging, moved;
    protected bool locked;

    protected PillForm(string key, int width)
    {
        posFile = Path.Combine(DataDir, key == "ram" ? "position.txt" : "position-" + key + ".txt");
        lockFile = Path.Combine(DataDir, key == "ram" ? "locked" : "locked-" + key);
        pillWidth = width;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(width, H);
        locked = File.Exists(lockFile);

        tip.InitialDelay = 300; tip.AutoPopDelay = 30000; tip.ShowAlways = true; tip.OwnerDraw = true;
        tip.Popup += (s, e) => { if (currentTip != null) e.ToolTipSize = currentTip.Measure(); };
        tip.Draw += (s, e) => { if (currentTip != null) currentTip.Paint(e.Graphics, e.Bounds); };

        MouseDown += OnDown; MouseMove += OnMove; MouseUp += OnUp;
        MouseEnter += (s, e) => { currentTip = BuildTip(); tip.SetToolTip(this, " "); };
        Shown += (s, e) => { ContextMenuStrip = BuildMenu(); Render(); };
    }

    protected int PillWidth { get { return pillWidth; } }
    protected void SetPillWidth(int w) { if (w != pillWidth) { pillWidth = w; Size = new Size(w, H); } }

    // Layered (per-pixel alpha), tool window (no Alt-Tab), never takes focus.
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000; return cp; }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    protected void KeepOnTop()
    {
        if (!dragging) Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    protected static Color Level(double pct, Color normal)
    {
        if (pct >= 90) return Critical;
        if (pct >= 75) return Warn;
        return normal;
    }

    protected virtual void Draw(Graphics g) { }
    protected abstract Tip BuildTip();
    protected virtual void AddMenuItems(ContextMenuStrip menu) { }
    protected abstract Point DefaultPosition();

    protected void Render()
    {
        if (!IsHandleCreated) return;
        var ms = Metrics();
        SetPillWidth(ms.Count == 0 ? EmptyWidth : WidthFor(ms));
        int w = pillWidth;

        using (var bmp = new Bitmap(w, H, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (var path = RoundedPath(new RectangleF(0.5f, 0.5f, w - 1, H - 1), Radius))
                using (var b = new SolidBrush(PillColor)) g.FillPath(b, path);
                DrawMetrics(g, ms);
                Draw(g);
            }
            Push(bmp);
        }
    }

    protected void DrawBar(Graphics g, float x, float y, float width, double pct)
    {
        const float barH = 4;
        using (var track = RoundedPath(new RectangleF(x, y, width, barH), 2))
        using (var tb = new SolidBrush(TrackColor)) g.FillPath(tb, track);
        float fw = Math.Max(barH, (float)(width * Math.Min(Math.Max(pct, 0), 100) / 100.0));
        using (var fill = RoundedPath(new RectangleF(x, y, fw, barH), 2))
        using (var fb = new SolidBrush(Level(pct, Good))) g.FillPath(fb, fill);
    }

    void Push(Bitmap bmp)
    {
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr old = Native.SelectObject(memDc, hBmp);
        try
        {
            var size = new Native.SIZE(bmp.Width, bmp.Height);
            var src = new Native.POINT(0, 0);
            var dst = new Native.POINT(Left, Top);
            var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2 /*ULW_ALPHA*/);
        }
        finally
        {
            Native.SelectObject(memDc, old);
            Native.DeleteObject(hBmp);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected static GraphicsPath RoundedPath(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected static void DrawRight(Graphics g, string text, Font f, Color c, float right, float y)
    {
        var size = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic);
        using (var b = new SolidBrush(c)) g.DrawString(text, f, b, right - size.Width, y, StringFormat.GenericTypographic);
    }

    // ---- menu ----------------------------------------------------------------------------------
    ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        AddMenuItems(menu);
        var lockItem = new ToolStripMenuItem("Lock position") { Checked = locked, CheckOnClick = true };
        lockItem.CheckedChanged += (s, e) => SetLocked(lockItem.Checked);
        menu.Items.Add(lockItem);
        var reset = new ToolStripMenuItem("Reset position");
        reset.Click += (s, e) => { Location = DefaultPosition(); SavePosition(); Render(); };
        menu.Items.Add(reset);
        menu.Opening += (s, e) => reset.Enabled = !locked;
        var startup = new ToolStripMenuItem("Start with Windows") { Checked = IsStartupEnabled(), CheckOnClick = true };
        startup.CheckedChanged += (s, e) => SetStartup(startup.Checked);
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit RamGlance", null, (s, e) => Application.Exit());
        return menu;
    }

    void SetLocked(bool on)
    {
        locked = on;
        try
        {
            Directory.CreateDirectory(DataDir);
            if (on) { SavePosition(); File.WriteAllText(lockFile, ""); }
            else if (File.Exists(lockFile)) File.Delete(lockFile);
        }
        catch { }
    }

    static bool IsStartupEnabled()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            return k != null && k.GetValue("RamGlance") != null;
    }
    static void SetStartup(bool on)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (on) k.SetValue("RamGlance", "\"" + Application.ExecutablePath + "\"");
            else k.DeleteValue("RamGlance", false);
        }
    }

    // ---- dragging ------------------------------------------------------------------------------
    void OnDown(object s, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || locked) return;
        dragging = true; moved = false; dragStart = e.Location; tip.Hide(this);
    }
    void OnMove(object s, MouseEventArgs e)
    {
        if (!dragging) return;
        var p = PointToScreen(e.Location);
        var n = new Point(p.X - dragStart.X, p.Y - dragStart.Y);
        if (n != Location) { Location = n; moved = true; Render(); }
    }
    void OnUp(object s, MouseEventArgs e)
    {
        if (!dragging) return;
        dragging = false;
        if (moved) SavePosition();
    }

    // ---- position persistence ------------------------------------------------------------------
    protected static Point TaskbarSlot(int x)
    {
        // Taskbar on top of the primary screen: vertically centred like the other pills.
        var b = Screen.PrimaryScreen.Bounds;
        var wa = Screen.PrimaryScreen.WorkingArea;
        int barH = wa.Top - b.Top;
        if (barH >= H) return new Point(b.Left + x, b.Top + (barH - H) / 2);
        int bottomBar = b.Bottom - wa.Bottom;
        if (bottomBar >= H) return new Point(b.Left + x, wa.Bottom + (bottomBar - H) / 2);
        return new Point(wa.Left + x, wa.Top + 20);
    }

    protected Point LoadPosition()
    {
        try
        {
            var parts = File.ReadAllText(posFile).Split(',');
            var p = new Point(int.Parse(parts[0]), int.Parse(parts[1]));
            if (Screen.AllScreens.Any(sc => sc.Bounds.Contains(p))) return p;
        }
        catch { }
        return DefaultPosition();
    }

    void SavePosition()
    {
        try { Directory.CreateDirectory(DataDir); File.WriteAllText(posFile, Location.X + "," + Location.Y); } catch { }
    }
}

// ================================================================================================
// Hover card: dark like the pills, with a title, notes and aligned tables.
// ================================================================================================
class Tip
{
    enum Kind { Title, Note, Gap, Header, Row }
    class Line { public Kind Kind; public string[] Cells; public Color[] Colors; public int Table; }

    static readonly Font TitleFont = new Font("Segoe UI Variable Text Semibold", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
    static readonly Font BodyFont = new Font("Segoe UI Variable Text", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel);
    static readonly Font HeadFont = new Font("Segoe UI Variable Text Semibold", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
    static readonly Color Bg = Color.FromArgb(32, 32, 34), Border = Color.FromArgb(62, 62, 66);
    public static readonly Color White = Color.FromArgb(245, 245, 245), Dim = Color.FromArgb(160, 160, 164), Faint = Color.FromArgb(120, 120, 124);
    const int PadX = 14, PadY = 11, LineH = 20, HeadH = 20, GapH = 10, ColGap = 22;

    readonly List<Line> lines = new List<Line>();
    readonly List<bool[]> rightAlign = new List<bool[]>();

    public Tip Title(string text, Color? c = null) { lines.Add(new Line { Kind = Kind.Title, Cells = new[] { text }, Colors = new[] { c ?? White } }); return this; }
    public Tip Note(string text, Color? c = null) { lines.Add(new Line { Kind = Kind.Note, Cells = new[] { text }, Colors = new[] { c ?? Dim } }); return this; }
    public Tip Gap() { lines.Add(new Line { Kind = Kind.Gap }); return this; }
    // Starts a table: first column left-aligned, the rest right-aligned unless listed in leftCols.
    public Tip Header(string[] cells, params int[] leftCols)
    {
        var align = new bool[cells.Length];
        for (int i = 1; i < cells.Length; i++) align[i] = !leftCols.Contains(i);
        rightAlign.Add(align);
        lines.Add(new Line { Kind = Kind.Header, Cells = cells, Table = rightAlign.Count - 1 });
        return this;
    }
    public Tip Row(string[] cells, Color[] colors = null)
    {
        lines.Add(new Line { Kind = Kind.Row, Cells = cells, Colors = colors, Table = rightAlign.Count - 1 });
        return this;
    }

    static float W(string t, Font f)
    {
        using (var bmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(bmp))
            return string.IsNullOrEmpty(t) ? 0 : g.MeasureString(t, f, PointF.Empty, StringFormat.GenericTypographic).Width;
    }

    float[] ColWidths(int table)
    {
        var rows = lines.Where(l => (l.Kind == Kind.Row || l.Kind == Kind.Header) && l.Table == table).ToList();
        int n = rows.Max(r => r.Cells.Length);
        var w = new float[n];
        foreach (var r in rows)
            for (int i = 0; i < r.Cells.Length; i++)
                w[i] = Math.Max(w[i], W(r.Cells[i], r.Kind == Kind.Header ? HeadFont : BodyFont));
        return w;
    }
    float TableWidth(int t) { var w = ColWidths(t); return w.Sum() + ColGap * (w.Length - 1); }

    static int Height(Line l) { return l.Kind == Kind.Gap ? GapH : l.Kind == Kind.Header ? HeadH : LineH; }

    public Size Measure()
    {
        float w = 0;
        foreach (var l in lines)
        {
            if (l.Kind == Kind.Title) w = Math.Max(w, W(l.Cells[0], TitleFont));
            else if (l.Kind == Kind.Note) w = Math.Max(w, W(l.Cells[0], BodyFont));
        }
        for (int t = 0; t < rightAlign.Count; t++) w = Math.Max(w, TableWidth(t));
        return new Size((int)Math.Ceiling(w) + PadX * 2 + 2, lines.Sum(l => Height(l)) + PadY * 2);
    }

    public void Paint(Graphics g, Rectangle bounds)
    {
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using (var b = new SolidBrush(Bg)) g.FillRectangle(b, bounds);
        using (var p = new Pen(Border)) g.DrawRectangle(p, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        var sf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center };
        var widths = new Dictionary<int, float[]>();
        float y = PadY;
        foreach (var l in lines)
        {
            int h = Height(l);
            var r = new RectangleF(PadX, y, bounds.Width - PadX * 2, h);
            if (l.Kind == Kind.Title || l.Kind == Kind.Note)
                using (var b = new SolidBrush(l.Colors[0])) g.DrawString(l.Cells[0], l.Kind == Kind.Title ? TitleFont : BodyFont, b, r, sf);
            else if (l.Kind == Kind.Header || l.Kind == Kind.Row)
            {
                float[] cw;
                if (!widths.TryGetValue(l.Table, out cw)) widths[l.Table] = cw = ColWidths(l.Table);
                var align = rightAlign[l.Table];
                float x = PadX;
                for (int i = 0; i < l.Cells.Length; i++)
                {
                    var font = l.Kind == Kind.Header ? HeadFont : BodyFont;
                    var color = l.Kind == Kind.Header ? Faint : (l.Colors != null && i < l.Colors.Length ? l.Colors[i] : (i == 0 ? White : Dim));
                    using (var b = new SolidBrush(color))
                    using (var csf = new StringFormat(sf) { Alignment = align[i] ? StringAlignment.Far : StringAlignment.Near })
                        g.DrawString(l.Cells[i] ?? "", font, b, new RectangleF(x, y, cw[i], h), csf);
                    x += cw[i] + ColGap;
                }
                if (l.Kind == Kind.Header)
                    using (var p = new Pen(Border)) g.DrawLine(p, PadX, y + h - 2, PadX + TableWidth(l.Table), y + h - 2);
            }
            y += h;
        }
    }
}

// ================================================================================================
// RAM + commit
// ================================================================================================
class RamPill : PillForm
{
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    static readonly string RowsFile = Path.Combine(DataDir, "rows.txt");
    static readonly string[] AllKeys = { "ram", "commit", "cpu" };
    readonly HashSet<string> shown = new HashSet<string>();

    double ramUsedGb, ramTotalGb, commitUsedGb, commitLimitGb;
    int ramPct, commitPct, cpuPct;
    long lastIdle, lastKernel, lastUser;

    // Per-app CPU (only sampled while CPU is shown).
    Dictionary<int, TimeSpan> lastProcCpu = new Dictionary<int, TimeSpan>();
    DateTime lastProcSample;
    List<KeyValuePair<string, double>> busiest = new List<KeyValuePair<string, double>>();
    int tick;

    public RamPill() : base("ram", 236)
    {
        LoadRows();
        Location = LoadPosition();
        timer.Interval = 1000;
        timer.Tick += (s, e) => { Sample(); Render(); KeepOnTop(); };
        Sample();
        timer.Start();
        DoubleClick += (s, e) => OpenTaskManager();
    }

    protected override Point DefaultPosition() { return TaskbarSlot(164); }

    // ---- which metrics are shown ---------------------------------------------------------------
    void LoadRows()
    {
        var saved = ReadSet(RowsFile);
        if (saved != null) foreach (var k in saved) if (AllKeys.Contains(k)) shown.Add(k);
        if (shown.Count == 0) { shown.Add("ram"); shown.Add("commit"); }
    }
    void SaveRows() { WriteSet(RowsFile, AllKeys.Where(shown.Contains)); }

    // ---- sampling ------------------------------------------------------------------------------
    void Sample()
    {
        var m = new Native.MEMORYSTATUSEX();
        if (Native.GlobalMemoryStatusEx(m))
        {
            const double GB = 1024.0 * 1024 * 1024;
            ramTotalGb = m.ullTotalPhys / GB;
            ramUsedGb = (m.ullTotalPhys - m.ullAvailPhys) / GB;
            ramPct = (int)Math.Round(100.0 * (m.ullTotalPhys - m.ullAvailPhys) / m.ullTotalPhys);
            commitLimitGb = m.ullTotalPageFile / GB;
            commitUsedGb = (m.ullTotalPageFile - m.ullAvailPageFile) / GB;
            commitPct = (int)Math.Round(100.0 * (m.ullTotalPageFile - m.ullAvailPageFile) / m.ullTotalPageFile);
        }

        long idle, kernel, user;
        if (Native.GetSystemTimes(out idle, out kernel, out user))
        {
            long dIdle = idle - lastIdle, dTotal = (kernel - lastKernel) + (user - lastUser);  // kernel time includes idle
            if (lastKernel != 0 && dTotal > 0) cpuPct = (int)Math.Round(100.0 * Math.Max(0, dTotal - dIdle) / dTotal);
            lastIdle = idle; lastKernel = kernel; lastUser = user;
        }

        if (shown.Contains("cpu") && tick++ % 2 == 0) SampleApps();
    }

    // Which apps use the most CPU right now (share of the whole processor, grouped by app name).
    void SampleApps()
    {
        var now = DateTime.UtcNow;
        var cur = new Dictionary<int, TimeSpan>();
        var byName = new Dictionary<string, double>();
        double secs = (now - lastProcSample).TotalSeconds;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == 0) continue;
                var t = p.TotalProcessorTime;
                cur[p.Id] = t;
                TimeSpan prev;
                if (lastProcCpu.TryGetValue(p.Id, out prev) && secs > 0)
                {
                    double share = (t - prev).TotalSeconds / secs / Environment.ProcessorCount * 100;
                    double sum; byName.TryGetValue(p.ProcessName, out sum);
                    byName[p.ProcessName] = sum + share;
                }
            }
            catch { }
            finally { p.Dispose(); }
        }
        if (lastProcCpu.Count > 0) busiest = byName.OrderByDescending(x => x.Value).Take(5).ToList();
        lastProcCpu = cur; lastProcSample = now;
    }

    protected override List<Metric> Metrics()
    {
        var list = new List<Metric>();
        if (shown.Contains("ram"))
            list.Add(new Metric { Name = "RAM", Pct = ramPct, WidestDetail = "88.8 / 88.8 GB",
                Detail = string.Format("{0:0.0} / {1:0.0} GB", ramUsedGb, ramTotalGb) });
        if (shown.Contains("commit"))
            list.Add(new Metric { Name = "Commit", Pct = commitPct, WidestDetail = "88.8 / 88.8 GB",
                Detail = string.Format("{0:0.0} / {1:0.0} GB", commitUsedGb, commitLimitGb) });
        if (shown.Contains("cpu"))
        {
            string top = busiest.Count > 0 && busiest[0].Value >= 1
                ? string.Format("{0} {1:0}%", busiest[0].Key, busiest[0].Value) : "idle";
            list.Add(new Metric { Name = "CPU", Pct = cpuPct, Detail = top, WidestDetail = "88.8 / 88.8 GB" });
        }
        return list;
    }

    // ---- menu ----------------------------------------------------------------------------------
    protected override void AddMenuItems(ContextMenuStrip menu)
    {
        var names = new Dictionary<string, string> { { "ram", "Show RAM" }, { "commit", "Show Commit" }, { "cpu", "Show CPU" } };
        foreach (var key in AllKeys)
        {
            var k = key;
            menu.Items.Add(ToggleItem(names[k], () => shown.Contains(k), () => shown.Count, () =>
            {
                if (!shown.Remove(k)) { shown.Add(k); if (k == "cpu") { tick = 0; lastProcCpu.Clear(); busiest.Clear(); } }
                SaveRows(); Render();
            }));
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open Task Manager", null, (s, e) => OpenTaskManager());
        menu.Items.Add(new ToolStripSeparator());
    }

    static void OpenTaskManager() { try { Process.Start("taskmgr.exe"); } catch { } }

    // ---- hover card ----------------------------------------------------------------------------
    protected override Tip BuildTip()
    {
        const double GB = 1073741824.0;
        double left = commitLimitGb - commitUsedGb;
        var t = new Tip().Title(string.Format("{0:0.0} GB left before Windows runs out of memory", left), Level(commitPct, Tip.White));
        t.Note(string.Format("RAM {0:0.0} of {1:0.0} GB · Commit {2:0.0} of {3:0.0} GB", ramUsedGb, ramTotalGb, commitUsedGb, commitLimitGb));
        t.Gap().Header(new[] { "BIGGEST APPS", "", "IN RAM", "RESERVED" }, 1);
        try
        {
            var top = Process.GetProcesses()
                .Select(p =>
                {
                    long ws = 0, priv = 0; string n = p.ProcessName;
                    try { ws = p.WorkingSet64; priv = p.PrivateMemorySize64; } catch { }
                    p.Dispose();
                    return new { n, ws, priv };
                })
                .GroupBy(x => x.n)
                .Select(gr => new { Name = gr.Key, Count = gr.Count(), Ram = gr.Sum(x => x.ws), Reserved = gr.Sum(x => x.priv) })
                .OrderByDescending(x => x.Reserved).Take(6);
            foreach (var p in top)
                t.Row(new[] { p.Name, p.Count > 1 ? "×" + p.Count : "", string.Format("{0:0.0} GB", p.Ram / GB), string.Format("{0:0.0} GB", p.Reserved / GB) },
                      new[] { Tip.White, Tip.Faint, Tip.Dim, Tip.White });
        }
        catch { t.Row(new[] { "(unavailable)" }); }
        t.Gap().Note("Reserved = memory promised to the app. It counts toward Commit.", Tip.Faint);

        if (shown.Contains("cpu") && busiest.Count > 0)
        {
            t.Gap().Header(new[] { "BUSIEST APPS", "CPU" });
            foreach (var kv in busiest.Where(x => x.Value >= 0.5).Take(4))
                t.Row(new[] { kv.Key, string.Format("{0:0}%", kv.Value) }, new[] { Tip.White, Tip.White });
        }
        return t;
    }
}

// ================================================================================================
// Claude plan limits (read-only; uses the login Claude Code already keeps fresh)
// ================================================================================================
class ClaudePill : PillForm
{
    class Limit
    {
        public string Label, LongName;
        public double Percent;
        public DateTime? ResetsAt;
        public TimeSpan Window = TimeSpan.FromDays(7);
    }

    static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    static readonly string CacheFile = Path.Combine(DataDir, "claude-limits.json");
    static readonly string CredFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json");

    readonly System.Windows.Forms.Timer renderTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer fetchTimer = new System.Windows.Forms.Timer();
    readonly PillForm anchor;
    List<Limit> limits = new List<Limit>();
    string status = "Loading…";
    static readonly string HiddenFile = Path.Combine(DataDir, "claude-hidden.txt");
    readonly HashSet<string> hidden = ReadSet(HiddenFile) ?? new HashSet<string>();
    DateTime? lastOk;
    int fetching;

    public ClaudePill(PillForm anchorPill) : base("claude", 420)
    {
        anchor = anchorPill;
        Location = LoadPosition();

        renderTimer.Interval = 1000;
        renderTimer.Tick += (s, e) => { Render(); KeepOnTop(); };
        renderTimer.Start();

        // Show the last known numbers right away (marked stale) until the first fetch lands.
        try
        {
            var cached = Parse(File.ReadAllText(CacheFile));
            if (cached.Count > 0) { limits = cached; status = "Showing last known values"; }
        }
        catch { }

        fetchTimer.Interval = 60 * 1000;
        fetchTimer.Tick += (s, e) => Fetch();
        fetchTimer.Start();
        Fetch();

        DoubleClick += (s, e) => OpenUsagePage();
    }

    protected override Point DefaultPosition()
    {
        var a = anchor.Location;
        return new Point(a.X + anchor.Width + 8, a.Y);
    }

    static void OpenUsagePage() { try { Process.Start("https://claude.ai/settings/usage"); } catch { } }

    protected override void AddMenuItems(ContextMenuStrip menu)
    {
        // One "Show …" item per limit; rebuilt each time the menu opens, since limits arrive later.
        var toggles = new List<ToolStripItem>();
        menu.Opening += (s, e) =>
        {
            foreach (var it in toggles) menu.Items.Remove(it);
            toggles.Clear();
            int at = 0;
            foreach (var l in limits.Take(4))
            {
                var key = l.Label;
                var item = ToggleItem("Show " + l.Label, () => !hidden.Contains(key), () => VisibleLimits().Count, () =>
                {
                    if (!hidden.Remove(key)) hidden.Add(key);
                    WriteSet(HiddenFile, hidden); Render();
                });
                menu.Items.Insert(at++, item); toggles.Add(item);
            }
            if (at > 0) { var sep = new ToolStripSeparator(); menu.Items.Insert(at, sep); toggles.Add(sep); }
        };
        menu.Items.Add("Refresh now", null, (s, e) => Fetch());
        menu.Items.Add("Open usage page", null, (s, e) => OpenUsagePage());
        menu.Items.Add(new ToolStripSeparator());
    }

    // ---- data ----------------------------------------------------------------------------------
    void Fetch()
    {
        if (Interlocked.Exchange(ref fetching, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            List<Limit> result = null; string error = null;
            try { result = LoadLimits(); }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                int code = resp != null ? (int)resp.StatusCode : 0;
                error = code == 401 ? "Login expired, open Claude Code"
                      : code == 429 ? "Rate limited, retrying in 5 min"
                      : "Offline";
            }
            catch (Exception) { error = "Unavailable"; }
            finally { Interlocked.Exchange(ref fetching, 0); }

            if (IsHandleCreated)
                BeginInvoke((Action)(() =>
                {
                    if (result != null && result.Count > 0) { limits = result; status = null; lastOk = DateTime.Now; }
                    else status = error ?? "No limits reported";
                    // Back off for 5 minutes after a rate limit, otherwise poll every minute.
                    fetchTimer.Interval = error != null && error.StartsWith("Rate") ? 5 * 60 * 1000 : 60 * 1000;
                    Render();
                }));
        });
    }

    static List<Limit> LoadLimits()
    {
        var js = new JavaScriptSerializer();
        var cred = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(CredFile));
        var oauth = (Dictionary<string, object>)cred["claudeAiOauth"];
        var token = (string)oauth["accessToken"];

        var req = (HttpWebRequest)WebRequest.Create("https://api.anthropic.com/api/oauth/usage");
        req.Headers["Authorization"] = "Bearer " + token;
        req.Headers["anthropic-beta"] = "oauth-2025-04-20";
        req.UserAgent = "RamGlance/1.0";
        req.Timeout = 15000;
        string body;
        using (var resp = (HttpWebResponse)req.GetResponse())
        using (var sr = new StreamReader(resp.GetResponseStream()))
            body = sr.ReadToEnd();

        var list = Parse(body);
        if (list.Count > 0)
            try { Directory.CreateDirectory(DataDir); File.WriteAllText(CacheFile, body); } catch { }
        return list;
    }

    static List<Limit> Parse(string body)
    {
        var js = new JavaScriptSerializer();
        var data = js.Deserialize<Dictionary<string, object>>(body);
        var list = new List<Limit>();
        object raw;
        if (data.TryGetValue("limits", out raw) && raw is IList && ((IList)raw).Count > 0)
        {
            foreach (var o in (IList)raw)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string kind = Str(d, "kind");
                var l = new Limit { Percent = Num(d, "percent_precise", Num(d, "percent", 0)), ResetsAt = Time(d, "resets_at") };
                if (kind == "session") { l.Label = "5h"; l.LongName = "5-hour"; l.Window = TimeSpan.FromHours(5); }
                else if (kind == "weekly_all") { l.Label = "Week"; l.LongName = "Weekly"; }
                else
                {
                    string model = ScopeModel(d);
                    l.Label = model ?? kind;
                    l.LongName = (model ?? kind) + " weekly";
                }
                list.Add(l);
            }
        }
        else
        {
            // Older response shape.
            AddLegacy(list, data, "five_hour", "5h", "5-hour", TimeSpan.FromHours(5));
            AddLegacy(list, data, "seven_day", "Week", "Weekly", TimeSpan.FromDays(7));
        }
        return list;
    }

    static void AddLegacy(List<Limit> list, Dictionary<string, object> data, string key, string label, string name, TimeSpan window)
    {
        object v;
        var d = data.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
        if (d == null) return;
        list.Add(new Limit { Label = label, LongName = name, Percent = Num(d, "utilization", 0), ResetsAt = Time(d, "resets_at"), Window = window });
    }

    static string ScopeModel(Dictionary<string, object> d)
    {
        object s, m, n;
        var scope = d.TryGetValue("scope", out s) ? s as Dictionary<string, object> : null;
        var model = scope != null && scope.TryGetValue("model", out m) ? m as Dictionary<string, object> : null;
        return model != null && model.TryGetValue("display_name", out n) && n != null ? n.ToString() : null;
    }
    static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }
    static double Num(Dictionary<string, object> d, string k, double def)
    {
        object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : def;
    }
    static DateTime? Time(Dictionary<string, object> d, string k)
    {
        var s = Str(d, k); DateTimeOffset t;
        return s != null && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.LocalDateTime : (DateTime?)null;
    }

    static string ResetWhen(DateTime? at)
    {
        if (at == null) return "unknown";
        var left = at.Value - DateTime.Now;
        if (left.TotalHours < 24 && left.TotalSeconds > 0) return at.Value.ToString("HH:mm", En) + "  · in " + ShortReset(at);
        return at.Value.ToString("ddd HH:mm", En);
    }

    // Straight-line forecast from how much of the window has passed.
    static string Pace(Limit l, out bool fullBeforeReset)
    {
        fullBeforeReset = false;
        if (l.ResetsAt == null || l.Percent <= 0) return null;
        var now = DateTime.Now;
        double windowH = l.Window.TotalHours, leftH = (l.ResetsAt.Value - now).TotalHours;
        double usedH = windowH - leftH;
        if (leftH <= 0 || usedH < windowH * 0.1) return null;
        double perHour = l.Percent / usedH;
        double atReset = l.Percent + perHour * leftH;
        if (atReset < 100) return string.Format("~{0:0}% at reset", atReset);
        fullBeforeReset = true;
        var full = now.AddHours((100 - l.Percent) / perHour);
        return "full " + (full.Date == now.Date ? full.ToString("HH:mm", En) : full.ToString("ddd HH:mm", En));
    }

    // Clock time of the reset for the pill: "19:30" for the 5-hour limit (always within 5 hours),
    // and for weekly limits "19:30" today or "Mon 12:00" on another day.
    static string ResetClock(Limit l)
    {
        if (l.ResetsAt == null) return "";
        var at = l.ResetsAt.Value;
        if (l.Window.TotalHours <= 5 || at.Date == DateTime.Today) return at.ToString("HH:mm", En);
        return at.ToString("ddd HH:mm", En);
    }

    // ---- drawing -------------------------------------------------------------------------------
    static string ShortReset(DateTime? at)
    {
        if (at == null) return "";
        var left = at.Value - DateTime.Now;
        if (left.TotalSeconds <= 0) return "now";
        if (left.TotalHours < 24) return left.TotalHours >= 1 ? string.Format("{0}h {1:00}m", (int)left.TotalHours, left.Minutes) : string.Format("{0}m", Math.Max(1, (int)Math.Ceiling(left.TotalMinutes)));
        return at.Value.ToString("ddd HH:mm", En);
    }

    List<Limit> VisibleLimits() { return limits.Take(4).Where(l => !hidden.Contains(l.Label)).ToList(); }

    protected override List<Metric> Metrics()
    {
        var shown = VisibleLimits();
        if (shown.Count == 0) shown = limits.Take(1).ToList();   // never show an empty pill
        return shown.Select(l => new Metric {
            Name = l.Label, Pct = l.Percent, Detail = ResetClock(l),
            WidestDetail = l.Window.TotalHours <= 5 ? "00:00" : "Wed 12:00",
        }).ToList();
    }

    protected override void Draw(Graphics g)
    {
        if (limits.Count == 0)
        {
            using (var b = new SolidBrush(TextPrimary)) g.DrawString("Claude", valueFont, b, 10, 3);
            using (var b = new SolidBrush(TextSecondary)) g.DrawString(status ?? "", labelFont, b, 10, 19);
            return;
        }
        if (status != null)  // stale data: small dot top-right
            using (var b = new SolidBrush(Warn)) g.FillEllipse(b, PillWidth - 6, 3, 4, 4);
    }

    protected override Tip BuildTip()
    {
        var t = new Tip().Title("Claude plan limits");
        if (limits.Count > 0)
        {
            t.Gap().Header(new[] { "LIMIT", "USED", "RESETS", "AT THIS PACE" }, 2, 3);
            foreach (var l in limits)
            {
                bool full;
                string pace = Pace(l, out full) ?? "";
                t.Row(new[] { l.LongName, PctLabel(l.Percent), ResetWhen(l.ResetsAt), pace },
                      new[] { Tip.White, Level(l.Percent, Tip.White), Tip.Dim, full ? Warn : Tip.Dim });
            }
        }
        t.Gap();
        if (status != null) t.Note("⚠ " + status, Warn);
        t.Note(lastOk.HasValue ? "Updated " + lastOk.Value.ToString("HH:mm") + " · refreshes every minute" : "Not updated yet", Tip.Faint);
        return t;
    }

    static string PctLabel(double p) { return ((int)Math.Round(p)) + "%"; }
}
