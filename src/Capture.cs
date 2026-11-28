// Hallow Capture - grabbing pixels. The process is per-monitor DPI aware (v2), so every rectangle here is in real screen pixels.
//   IScreenSource: the real screen (GDI BitBlt of the virtual desktop) or, in tests and snapshots, a made-up picture.
//   WindowList: the visible top-level windows in z-order with their frame bounds without the shadow (DWM extended frame bounds).
//   WindowGrab: one window through PrintWindow(PW_RENDERFULLCONTENT), cropped to the frame and with Windows 11's rounded corners
//   made transparent - so a window behind another one still comes out whole.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    public struct PxRect
    {
        public int X, Y, W, H;
        public PxRect(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public int Right { get { return X + W; } }
        public int Bottom { get { return Y + H; } }
        public bool IsEmpty { get { return W <= 0 || H <= 0; } }
        public bool Contains(int x, int y) { return x >= X && y >= Y && x < Right && y < Bottom; }
        public PxRect Intersect(PxRect o) { int l = Math.Max(X, o.X), t = Math.Max(Y, o.Y), r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom); return r > l && b > t ? new PxRect(l, t, r - l, b - t) : new PxRect(); }
        public static PxRect FromPoints(int x1, int y1, int x2, int y2) { return new PxRect(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1)); }
        public override string ToString() { return X + "," + Y + " " + W + "x" + H; }
    }

    public class MonitorInfo { public PxRect Bounds, Work; public bool Primary; public double Scale = 1; public string Name; }

    public interface IScreenSource
    {
        PxRect Virtual { get; }
        List<MonitorInfo> Monitors();
        BitmapSource Grab(PxRect r);   // Bgra32 at 96 dpi, one pixel per screen pixel
        bool Real { get; }
    }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public PxRect Px { get { return new PxRect(Left, Top, Right - Left, Bottom - Top); } } }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct MONITORINFOEX { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice; }
        public delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT r, IntPtr data);
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, int flags);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hMon, int type, out uint x, out uint y);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] public static extern IntPtr GetWindowDC(IntPtr h);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] public static extern uint GetDpiForSystem();

        public static PxRect CursorRect() { POINT p; GetCursorPos(out p); return new PxRect(p.X, p.Y, 1, 1); }
        // the frame without the drop shadow (DWMWA_EXTENDED_FRAME_BOUNDS = 9), else the window rect
        public static PxRect FrameBounds(IntPtr h)
        {
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0 && r.Right > r.Left) return r.Px;
            return GetWindowRect(h, out r) ? r.Px : new PxRect();
        }
        public static bool Cloaked(IntPtr h) { int v; return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0; }   // DWMWA_CLOAKED (hidden UWP / other desktops)
        public static string ProcessName(IntPtr h)
        {
            try { uint pid; GetWindowThreadProcessId(h, out pid); if (pid == 0) return null; using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return null; }
        }
        public static int ProcessId(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); return (int)pid; }
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder sb, ref int size);
        // the exe of the window's process (PROCESS_QUERY_LIMITED_INFORMATION - works for most processes, not protected ones)
        public static string ProcessPath(IntPtr h)
        {
            uint pid; GetWindowThreadProcessId(h, out pid); if (pid == 0) return null;
            var p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(p, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(p); }
        }
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        // the work area (pixels) and scale of the monitor at a point
        public static MonitorInfo MonitorAtPoint(int x, int y)
        {
            var hm = MonitorFromPoint(new POINT { X = x, Y = y }, 2);   // MONITOR_DEFAULTTONEAREST
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
            if (!GetMonitorInfo(hm, ref mi)) return new MonitorInfo { Bounds = new PxRect(0, 0, 1920, 1080), Work = new PxRect(0, 0, 1920, 1040), Scale = 1 };
            uint dx = 96, dy = 96; try { GetDpiForMonitor(hm, 0, out dx, out dy); } catch { }
            return new MonitorInfo { Bounds = mi.rcMonitor.Px, Work = mi.rcWork.Px, Primary = (mi.dwFlags & 1) != 0, Scale = dx / 96.0, Name = mi.szDevice };
        }
    }

    // ---- games: Windows says a full-screen app or game is in front (busy, Direct3D full screen, presentation) - like Hub and Guard
    public static class Games
    {
        public static Func<int> State = () => { try { int st; return Native.SHQueryUserNotificationState(out st) == 0 ? st : 0; } catch { return 0; } };
        public static bool FullscreenOn { get { var s = State(); return s == 2 || s == 3 || s == 4; } }
        public static bool Exclusive { get { return State() == 3; } }   // QUNS_RUNNING_D3D_FULL_SCREEN: screenshots may come out black
        public const string BlackNote = "This game may use exclusive full screen, where Windows gives screenshot tools a black picture. Hallow Clips' Ctrl+Alt+P takes screenshots inside games.";
    }

    public class RealScreen : IScreenSource
    {
        public bool Real { get { return true; } }
        public PxRect Virtual { get { return new PxRect(Native.GetSystemMetrics(76), Native.GetSystemMetrics(77), Native.GetSystemMetrics(78), Native.GetSystemMetrics(79)); } }
        public List<MonitorInfo> Monitors()
        {
            var list = new List<MonitorInfo>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref Native.RECT r, IntPtr d) =>
            {
                var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (Native.GetMonitorInfo(h, ref mi))
                {
                    uint dx = 96, dy = 96; try { Native.GetDpiForMonitor(h, 0, out dx, out dy); } catch { }
                    list.Add(new MonitorInfo { Bounds = mi.rcMonitor.Px, Work = mi.rcWork.Px, Primary = (mi.dwFlags & 1) != 0, Scale = dx / 96.0, Name = mi.szDevice });
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }
        public BitmapSource Grab(PxRect r)
        {
            if (r.IsEmpty) return null;
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), bmp = Native.CreateCompatibleBitmap(screen, r.W, r.H), old = Native.SelectObject(mem, bmp);
            try
            {
                Native.BitBlt(mem, 0, 0, r.W, r.H, screen, r.X, r.Y, 0x00CC0020 | 0x40000000);   // SRCCOPY | CAPTUREBLT (layered windows too)
                Native.SelectObject(mem, old);
                return Img.FromHBitmap(bmp);
            }
            finally { Native.DeleteObject(bmp); Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen); }
        }
    }

    // a made-up desktop (two monitors side by side, the second at 150%) for tests and --snap: never the real screen
    public class SyntheticScreen : IScreenSource
    {
        readonly BitmapSource pic; readonly List<MonitorInfo> mons;
        public bool Real { get { return false; } }
        public SyntheticScreen() : this(1280, 720) { }
        public SyntheticScreen(int w, int h)
        {
            int w2 = w / 2;
            mons = new List<MonitorInfo> {
                new MonitorInfo { Bounds = new PxRect(0, 0, w2, h), Work = new PxRect(0, 0, w2, h - 40), Primary = true, Scale = 1, Name = "TEST1" },
                new MonitorInfo { Bounds = new PxRect(w2, 0, w - w2, h), Work = new PxRect(w2, 0, w - w2, h - 40), Scale = 1.5, Name = "TEST2" } };
            pic = Img.Synthetic(w, h);
        }
        public PxRect Virtual { get { return new PxRect(0, 0, pic.PixelWidth, pic.PixelHeight); } }
        public List<MonitorInfo> Monitors() { return mons; }
        public BitmapSource Grab(PxRect r) { var c = r.Intersect(Virtual); return c.IsEmpty ? null : Img.Crop(pic, c); }
    }

    public class WinInfo { public IntPtr Handle; public PxRect Bounds; public string Title, Process; public bool Maximized; }

    public static class WindowList
    {
        // visible, uncloaked, not minimised top-level windows that aren't tool windows, front to back; skips this process's own windows
        public static List<WinInfo> Snapshot()
        {
            var list = new List<WinInfo>(); var me = Process.GetCurrentProcess().Id;
            Native.EnumWindows((h, l) =>
            {
                try
                {
                    if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.Cloaked(h)) return true;
                    int ex = Native.GetWindowLong(h, -20); if ((ex & 0x80) != 0) return true;   // WS_EX_TOOLWINDOW
                    if (Native.ProcessId(h) == me) return true;
                    var b = Native.FrameBounds(h); if (b.W < 40 || b.H < 30) return true;
                    var cls = new StringBuilder(64); Native.GetClassName(h, cls, 64);
                    var c = cls.ToString(); if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return true;
                    var t = new StringBuilder(256); Native.GetWindowText(h, t, 256);
                    list.Add(new WinInfo { Handle = h, Bounds = b, Title = t.ToString(), Maximized = Native.IsZoomed(h) });
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return list;
        }
        public static WinInfo At(List<WinInfo> list, int x, int y) { return list == null ? null : list.FirstOrDefault(w => w.Bounds.Contains(x, y)); }
    }

    public static class WindowGrab
    {
        // the window on its own (PW_RENDERFULLCONTENT), cropped to its frame; null if Windows gave nothing back
        public static BitmapSource Capture(IntPtr h, out PxRect frame)
        {
            frame = Native.FrameBounds(h);
            Native.RECT wr; if (!Native.GetWindowRect(h, out wr)) return null;
            var whole = wr.Px; if (whole.IsEmpty || whole.W > 16384 || whole.H > 16384) return null;
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), bmp = Native.CreateCompatibleBitmap(screen, whole.W, whole.H), old = Native.SelectObject(mem, bmp);
            BitmapSource full;
            try
            {
                if (!Native.PrintWindow(h, mem, 2)) return null;
                Native.SelectObject(mem, old); old = IntPtr.Zero;
                full = Img.FromHBitmap(bmp);
            }
            finally { if (old != IntPtr.Zero) Native.SelectObject(mem, old); Native.DeleteObject(bmp); Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen); }
            var inner = new PxRect(frame.X - whole.X, frame.Y - whole.Y, frame.W, frame.H).Intersect(new PxRect(0, 0, whole.W, whole.H));
            if (inner.IsEmpty) inner = new PxRect(0, 0, whole.W, whole.H);
            var cropped = Img.Crop(full, inner);
            if (Img.IsBlank(cropped)) return null;
            return cropped;
        }
        // Windows 11 rounds a normal window's corners (8 px at 100%); not when maximised or when the app asked for square corners
        public static int CornerRadius(IntPtr h, double scale)
        {
            try
            {
                if (Native.IsZoomed(h)) return 0;
                if (Environment.OSVersion.Version.Build < 22000) return 0;
                int pref; if (Native.DwmGetWindowAttribute(h, 33, out pref, 4) == 0 && pref == 1) return 0;   // DWMWCP_DONOTROUND
                return (int)Math.Round((pref == 3 ? 4 : 8) * scale);   // 3 = DWMWCP_ROUNDSMALL
            }
            catch { return 0; }
        }
    }

    // ---- bitmap helpers (Bgra32, 96 dpi so one pixel = one WPF unit)
    public static class Img
    {
        public static BitmapSource FromHBitmap(IntPtr hbmp)
        {
            var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            return Normalize(src, true);
        }
        // Bgra32 at 96 dpi; opaque = force alpha 255 (GDI leaves it 0)
        public static BitmapSource Normalize(BitmapSource src, bool opaque)
        {
            if (src == null) return null;
            var conv = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4; var px = new byte[stride * h];
            conv.CopyPixels(px, stride, 0);
            if (opaque) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            return Make(w, h, px);
        }
        public static BitmapSource Make(int w, int h, byte[] px) { var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); b.Freeze(); return b; }
        public static byte[] Pixels(BitmapSource b) { var n = Normalize96(b); var px = new byte[n.PixelWidth * n.PixelHeight * 4]; n.CopyPixels(px, n.PixelWidth * 4, 0); return px; }
        static BitmapSource Normalize96(BitmapSource b) { return b.Format == PixelFormats.Bgra32 ? b : new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); }
        public static BitmapSource Crop(BitmapSource b, PxRect r)
        {
            var c = r.Intersect(new PxRect(0, 0, b.PixelWidth, b.PixelHeight)); if (c.IsEmpty) return null;
            var n = Normalize96(b); var px = new byte[c.W * c.H * 4];
            n.CopyPixels(new Int32Rect(c.X, c.Y, c.W, c.H), px, c.W * 4, 0);
            return Make(c.W, c.H, px);
        }
        public static Color PixelAt(BitmapSource b, int x, int y)
        {
            if (b == null || x < 0 || y < 0 || x >= b.PixelWidth || y >= b.PixelHeight) return Colors.Transparent;
            var px = new byte[4]; Normalize96(b).CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
            return Color.FromArgb(px[3], px[2], px[1], px[0]);
        }
        public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        // nothing but one colour, or almost all black (what an exclusive full-screen game gives)
        public static bool IsBlank(BitmapSource b) { return b == null || DarkShare(b) > 0.995 || OneColour(b); }
        public static double DarkShare(BitmapSource b)
        {
            var px = Pixels(b); if (px.Length == 0) return 1; int dark = 0, n = 0;
            int step = Math.Max(4, (px.Length / 4 / 40000) * 4);
            for (int i = 0; i + 3 < px.Length; i += step) { n++; if (px[i] < 8 && px[i + 1] < 8 && px[i + 2] < 8) dark++; }
            return n == 0 ? 1 : dark / (double)n;
        }
        static bool OneColour(BitmapSource b)
        {
            if (b.PixelWidth * b.PixelHeight < 64) return false;
            var px = Pixels(b); int step = Math.Max(4, (px.Length / 4 / 20000) * 4);
            for (int i = step; i + 3 < px.Length; i += step) if (px[i] != px[0] || px[i + 1] != px[1] || px[i + 2] != px[2]) return false;
            return true;
        }
        // Windows 11 rounded corners as transparency (radius in pixels)
        public static BitmapSource RoundCorners(BitmapSource b, int radius)
        {
            if (b == null || radius <= 0 || b.PixelWidth < radius * 3 || b.PixelHeight < radius * 3) return b;
            int w = b.PixelWidth, h = b.PixelHeight; var px = Pixels(b);
            for (int y = 0; y < radius; y++)
                for (int x = 0; x < radius; x++)
                {
                    double dx = radius - x - 0.5, dy = radius - y - 0.5, d = Math.Sqrt(dx * dx + dy * dy);
                    double cover = Math.Max(0, Math.Min(1, radius - d + 0.5)); if (cover >= 1) continue;
                    foreach (var p in new[] { new[] { x, y }, new[] { w - 1 - x, y }, new[] { x, h - 1 - y }, new[] { w - 1 - x, h - 1 - y } })
                    {
                        int i = (p[1] * w + p[0]) * 4; px[i + 3] = (byte)(px[i + 3] * cover);
                    }
                }
            return Make(w, h, px);
        }
        public static byte[] Encode(BitmapSource b, string format, int quality)
        {
            BitmapEncoder enc;
            if (format == "jpg")
            {
                // JPG has no transparency: put it on white
                var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, b.PixelWidth, b.PixelHeight)); dc.DrawImage(b, new Rect(0, 0, b.PixelWidth, b.PixelHeight)); }
                var rtb = new RenderTargetBitmap(b.PixelWidth, b.PixelHeight, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
                enc = new JpegBitmapEncoder { QualityLevel = quality }; enc.Frames.Add(BitmapFrame.Create(rtb));
            }
            else if (format == "webp" && WebPAvailable) { enc = BitmapEncoder.Create(WebPContainer); enc.Frames.Add(BitmapFrame.Create(b)); }
            else { enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); }
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
        // WebP is only offered when Windows has a WebP *encoder* (WIC finds one for the WebP container) - Windows itself ships only a
        // decoder, so on most PCs it isn't there and the option simply doesn't show
        public static readonly Guid WebPContainer = new Guid("e094b0e2-67f2-45b3-b0ea-115337ca7cf3");
        static bool? webp;
        public static bool WebPAvailable
        {
            get
            {
                if (!webp.HasValue)
                {
                    // asking WIC for the WebP container's encoder: WPF hands back a wrapper even when none is installed, so a 2 x 2
                    // picture is really encoded - only a real encoder gets through that
                    try
                    {
                        var e = BitmapEncoder.Create(WebPContainer); e.Frames.Add(BitmapFrame.Create(Make(2, 2, new byte[16])));
                        using (var ms = new MemoryStream()) { e.Save(ms); var b = ms.ToArray(); webp = b.Length > 12 && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P'; }
                    }
                    catch { webp = false; }
                }
                return webp.Value;
            }
        }
        public static BitmapSource Decode(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            {
                var d = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                return Normalize(d.Frames[0], false);
            }
        }
        public static BitmapSource Load(string file) { return Decode(File.ReadAllBytes(file)); }
        // a scaled copy whose longer side is at most `max` (for history thumbnails)
        public static BitmapSource Shrink(BitmapSource b, int max)
        {
            if (b == null) return null;
            double k = Math.Min(1.0, max / (double)Math.Max(b.PixelWidth, b.PixelHeight)); if (k >= 1) return b;
            var t = new TransformedBitmap(b, new ScaleTransform(k, k)); return Normalize(t, false);
        }

        // the made-up desktop: a gradient wallpaper, two "windows" with text and a colour chart - known pixels for tests and snapshots
        public static BitmapSource Synthetic(int w, int h)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x1F, 0x4A), Color.FromRgb(0x0E, 0x4D, 0x5C), 30), null, new Rect(0, 0, w, h));
                Action<double, double, double, double, string, Color> win = (x, y, ww, hh, title, accent) =>
                {
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xF4, 0xF2, 0xF8)), null, new Rect(x, y, ww, hh), 8, 8);
                    dc.DrawRectangle(new SolidColorBrush(accent), null, new Rect(x, y + 8, ww, 26));
                    dc.DrawRoundedRectangle(new SolidColorBrush(accent), null, new Rect(x, y, ww, 20), 8, 8);
                    dc.DrawText(Text(title, 13, Brushes.White, true), new Point(x + 12, y + 8));
                    for (int i = 0; i < 6; i++) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xD8, 0xD3, 0xE3)), null, new Rect(x + 16, y + 52 + i * 22, ww * (0.5 + 0.08 * (i % 4)), 10));
                };
                win(w * 0.06, h * 0.12, w * 0.36, h * 0.5, "Notes - Hallow test window", Color.FromRgb(0x6B, 0x4F, 0xBF));
                win(w * 0.55, h * 0.3, w * 0.34, h * 0.45, "Scoreboard", Color.FromRgb(0x1F, 0x8F, 0x7F));
                var cols = new[] { Colors.Crimson, Colors.Orange, Colors.Gold, Colors.LimeGreen, Colors.DeepSkyBlue, Colors.MediumPurple };
                for (int i = 0; i < cols.Length; i++) dc.DrawRectangle(new SolidColorBrush(cols[i]), null, new Rect(w * 0.08 + i * 34, h * 0.72, 30, 30));
                dc.DrawText(Text("HALLOW TEST SCREEN  1234", 22, Brushes.White, true), new Point(w * 0.08, h * 0.84));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
            return Normalize(rtb, true);
        }
        public static FormattedText Text(string s, double size, Brush b, bool bold)
        {
#pragma warning disable 618
            return new FormattedText(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b);
#pragma warning restore 618
        }
    }
}
