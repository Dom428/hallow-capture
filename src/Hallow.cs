// Hallow Capture - family-wide look and safety: the Hallow accent (theme.json from Hallow Toolkit), the light palette, crash reports
// that stay on this PC, the small "Copied" notice that never takes focus, and a few shared UI helpers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace HallowCapture
{
    // ---- the accent: Capture's own teal, or the Hallow accent when "Use the Hallow accent" is on and theme.json is valid
    public static class Accent
    {
        public const string Own = "#2EC4B6", OwnLight = "#74D9CF";
        public static string Hex = Own;
        public static string FilePath
        {
            get
            {
                var t = Environment.GetEnvironmentVariable("HALLOW_CAPTURE_TEST_THEME");
                if (!string.IsNullOrEmpty(t)) return t;
                if (Paths.TestMode) return Path.Combine(Paths.TestDir, "theme.json");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hallow", "theme.json");
            }
        }
        public static string Read()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                string text; using (var f = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f)) text = r.ReadToEnd();
                var m = Regex.Match(text, "\"accent\"\\s*:\\s*\"(#[0-9A-Fa-f]{6})\"");
                return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
            }
            catch { return null; }
        }
        public static string Pick(bool useHallow) { return useHallow ? (Read() ?? Own) : Own; }
        public static Color Color { get { return (Color)ColorConverter.ConvertFromString(Hex); } }
        public static string LightHex
        {
            get
            {
                if (Hex == Own) return OwnLight;
                var c = Color; Func<byte, byte> up = v => (byte)(v + (255 - v) / 3);
                return "#" + up(c.R).ToString("X2") + up(c.G).ToString("X2") + up(c.B).ToString("X2");
            }
        }
        public static string TextHex { get { return Look.IsLight ? Look.TextAccent(Hex) : Hex; } }
        public static SolidColorBrush Brush { get { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(TextHex)); b.Freeze(); return b; } }
        public static string FillHex { get { return Look.IsLight ? Look.AccentFill(Hex) : Hex; } }
        public static string FillTextHex { get { return Look.IsLight ? Look.FillText(FillHex) : "#04201C"; } }
        public static SolidColorBrush FillBrush { get { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FillHex)); b.Freeze(); return b; } }
        public static SolidColorBrush FillTextBrush { get { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(FillTextHex)); b.Freeze(); return b; } }
        // Theme.xaml with the accent swapped in (tokens: #2EC4B6 fill, #74D9CF light fill, #2EC4B7 thin line / caret, #04201C text on a
        // fill, #FFFFFE hover overlay, #ECEEF0 / #0F1115 / #FFFFFD slider knob) and in light mode the light palette
        public static string Themed(string xaml)
        {
            var light = Look.IsLight;
            if (light)
                xaml = xaml.Replace(Own, FillHex).Replace(OwnLight, FillHex).Replace("#04201C", FillTextHex)
                    .Replace("#ECEEF0", Look.LPanel).Replace("#0F1115", "#2EC4B7").Replace("#FFFFFD", Look.LPanel2)
                    .Replace("<!--light:fader-->", "<Setter Property=\"Foreground\" Value=\"#2EC4B7\"/>")
                    .Replace("Value=\"0.07\"/><!--light:hover-->", "Value=\"0.10\"/>");
            else
                xaml = xaml.Replace(Own, Hex).Replace(OwnLight, LightHex).Replace("#ECEEF0", "#ECEEF1").Replace("#0F1115", "#0F1114").Replace("#FFFFFD", "#FFFFFF");
            xaml = xaml.Replace("#2EC4B7", TextHex).Replace("#FFFFFE", light ? "#000000" : "#FFFFFF");
            return light ? Look.Swap(xaml, Pal.Map) : xaml;
        }
    }

    // ---- light mode: every dark colour Capture uses, and its light twin (family spec)
    public static class Pal
    {
        public static readonly Dictionary<string, string> Map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "#22262D", "#E0E3E8" }, { "#0F1114", Look.LBg }, { "#131518", Look.LPanel }, { "#121417", Look.LPanel }, { "#16191D", Look.LPanel }, { "#1A1D22", Look.LPanel },
            { "#1E2227", Look.LPanel2 }, { "#1F2329", Look.LPanel2 }, { "#292E35", Look.LBorder }, { "#454C56", "#B4BAC4" }, { "#555B66", "#7D838E" },
            { "#4A505A", "#7D838E" }, { "#D3D6DB", "#FFFFFF" }, { "#6ED28C", Look.LGreen }, { "#ECEEF1", Look.LText }, { "#8F959F", Look.LMuted },
            { "#A98BE0", Look.LLilac }, { "#C8414B", "#F6D5D8" }, { "#E05A64", Look.LRed }, { "#E0424C", Look.LRed }, { "#E0A030", Look.LAmber }, { "#FFB060", Look.LAmberText },
            { "#C8CCD3", "#3A3F48" },   // 1.3: quiet text (ghost buttons, pills)
        };
        public static SolidColorBrush B(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(Look.Pick(hex, Map))); }
        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(Look.Pick(hex, Map)); }
        public static SolidColorBrush Tint(byte alpha, string hex) { var c = C(hex); return new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)); }
    }

    // ---- crash reports: <data folder>\crashes\<time>.txt, newest 20 kept. Never settings, clipboard contents or file names - only what broke.
    public static class Crash
    {
        public static string Dir { get { return Path.Combine(Paths.Dir, "crashes"); } }
        static int written;
        public static void Write(Exception e, string where)
        {
            if (e == null || System.Threading.Interlocked.Exchange(ref written, 1) == 1) return;
            try
            {
                Directory.CreateDirectory(Dir);
                var now = DateTime.Now; var sb = new StringBuilder();
                sb.AppendLine("Hallow Capture " + Program.Version + " closed unexpectedly");
                sb.AppendLine("Time:    " + now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("Windows: " + WindowsVersion());
                sb.AppendLine("Where:   " + where);
                sb.AppendLine();
                for (var x = e; x != null; x = x.InnerException)
                {
                    if (x != e) sb.AppendLine().AppendLine("--- caused by ---");
                    sb.AppendLine(x.GetType().FullName + ": " + x.Message);
                    sb.AppendLine(x.StackTrace ?? "(no stack)");
                }
                sb.AppendLine().AppendLine("This file stays on your PC - Hallow Capture never sends it anywhere.");
                File.WriteAllText(Path.Combine(Dir, now.ToString("yyyy-MM-dd HH-mm-ss") + ".txt"), sb.ToString());
                foreach (var old in Files().Skip(20)) try { File.Delete(old.FullName); } catch { }
            }
            catch { }
        }
        static string WindowsVersion()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    var build = k.GetValue("CurrentBuild") as string; int b; int.TryParse(build, out b);
                    return (b >= 22000 ? "Windows 11" : "Windows 10") + " " + (k.GetValue("DisplayVersion") as string ?? "") + " (build " + build + ")";
                }
            }
            catch { return Environment.OSVersion.VersionString; }
        }
        public static List<FileInfo> Files()
        {
            try { if (Directory.Exists(Dir)) return new DirectoryInfo(Dir).GetFiles("*.txt").OrderByDescending(f => f.Name, StringComparer.Ordinal).ToList(); } catch { }
            return new List<FileInfo>();
        }
        public static DateTime? Last()
        {
            var f = Files().FirstOrDefault(); if (f == null) return null;
            DateTime t; return DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t) ? t : f.LastWriteTime;
        }
    }

    // ---- window flags: never take focus (the card, the notice), and click-through (the notice)
    public static class WinFlags
    {
        public static void NoActivate(Window w, bool clickThrough)
        {
            w.SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(w).Handle;
                int ex = Native.GetWindowLong(h, -20) | 0x08000000 | 0x80;   // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                if (clickThrough) ex |= 0x20 | 0x80000;                      // WS_EX_TRANSPARENT | WS_EX_LAYERED
                Native.SetWindowLong(h, -20, ex);
            };
        }
        // never in a screenshot or recording (WDA_EXCLUDEFROMCAPTURE, Windows 10 2004+; older Windows: ignored)
        public static void ExcludeFromCapture(Window w)
        {
            w.SourceInitialized += (s, e) => { try { Native.SetWindowDisplayAffinity(new WindowInteropHelper(w).Handle, 0x11); } catch { } };
        }
        // moves a window to a place in real screen pixels (per-monitor DPI: WPF then sizes it for that monitor)
        public static void MovePx(Window w, int x, int y)
        {
            var h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return;
            Native.SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);   // NOSIZE | NOZORDER | NOACTIVATE
        }
        // position and size in real pixels; done twice because moving onto a monitor with another scale makes WPF resize the window
        public static void PlacePx(Window w, PxRect r, bool topmost)
        {
            var h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return;
            for (int i = 0; i < 2; i++) Native.SetWindowPos(h, topmost ? new IntPtr(-1) : IntPtr.Zero, r.X, r.Y, r.W, r.H, 0x0010 | (topmost ? 0u : 0x0004u));
        }
        // the window's size in real pixels now
        public static PxRect RectPx(Window w)
        {
            Native.RECT r; var h = new WindowInteropHelper(w).Handle;
            return h != IntPtr.Zero && Native.GetWindowRect(h, out r) ? r.Px : new PxRect();
        }
    }

    // "Copied #2EC4B6" - bottom-right, click-through, never takes focus (safe over a game)
    public class Notice : Window
    {
        readonly TextBlock text = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, VerticalAlignment = VerticalAlignment.Center };
        readonly DispatcherTimer hide = new DispatcherTimer();
        public static Action<string> Log;   // test mode: notices go to a log instead of the screen
        public Notice()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight; FontFamily = new FontFamily("Segoe UI"); ResizeMode = ResizeMode.NoResize;
            WinFlags.NoActivate(this, true); WinFlags.ExcludeFromCapture(this);   // never in a scrolling capture or a recording
            hide.Tick += (s, e) => { hide.Stop(); Hide(); };
        }
        public void Flash(string icon, string msg, double seconds)
        {
            if (Log != null) { Log(msg); return; }
            SetMessage(icon, msg);
            if (!IsVisible) Show(); UpdateLayout();
            var wa = SystemParameters.WorkArea; Left = wa.Right - ActualWidth - 18; Top = wa.Bottom - ActualHeight - 18;
            hide.Stop(); hide.Interval = TimeSpan.FromSeconds(seconds); hide.Start();
        }
        public void SetMessage(string icon, string msg)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Icons.Make(icon ?? "check", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Top;
            // 1.2.1: the text is reused - take it out of the previous notice first (the 2nd notice used to crash the app)
            var old = text.Parent as Panel; if (old != null) old.Children.Remove(text);
            sp.Children.Add(ic); sp.Children.Add(text); text.Text = msg; text.Foreground = Pal.B("#ECEEF1");
            // 1.3: calm - a soft panel with a hairline (no accent frame); the accent stays on the icon
            Content = new Border { Background = Pal.Tint(246, "#1A1D22"), BorderBrush = Pal.B("#292E35"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 10, 16, 10), Child = sp, Margin = new Thickness(0) };
        }
    }

    public static class Ui
    {
        public static Brush Res(string key) { return (Brush)Application.Current.FindResource(key); }
        public static Style St(string key) { return (Style)Application.Current.FindResource(key); }
        public static TextBlock Heading(string text) { return new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), Foreground = Res("Text") }; }
        public static TextBlock Small(string text) { return new TextBlock { Text = text, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = Res("Muted"), Margin = new Thickness(0, 2, 0, 0) }; }
        // 1.3: section labels are small Muted capitals (Hallow Hub 2.28)
        public static TextBlock Label(string text) { return new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("Muted"), Margin = new Thickness(0, 0, 0, 8) }; }
        public static Button Btn(string label, string tip, Action click) { var b = new Button { Content = label, Style = St("Btn"), ToolTip = tip }; if (click != null) b.Click += (s, e) => click(); return b; }
        public static Button IconBtn(string label, string tip, Action click) { var b = Btn(label, tip ?? label, click); b.Tag = "icon"; b.Padding = new Thickness(9, 7, 9, 7); return b; }
        // 1.3: quiet secondary buttons - no fill or line until the mouse is on them
        public static Button Ghost(string label, string tip, Action click) { var b = new Button { Content = label, Style = St("Ghost"), ToolTip = tip }; if (click != null) b.Click += (s, e) => click(); return b; }
        public static Button GhostIcon(string label, string tip, Action click) { var b = Ghost(label, tip ?? label, click); b.Tag = "icon"; b.Padding = new Thickness(8, 7, 8, 7); return b; }
        public static Button AccentBtn(string label, string tip, Action click) { var b = new Button { Content = label, Style = St("Accent"), ToolTip = tip }; if (click != null) b.Click += (s, e) => click(); return b; }
        // 1.3: cards have no line - a slightly lighter surface; 1.8: 16 px corners
        public static Border Card(UIElement child) { return new Border { Background = Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(20, 16, 20, 18), Margin = new Thickness(0, 0, 0, 16), Child = child }; }
        // a note inside a card (the Print Screen note, "Private by design"): one step lighter, no line
        public static Border Note(UIElement child) { return new Border { Background = Res("PanelHi"), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 12, 0, 0), Child = child }; }
        // 1.8: a picture keeps its corners inside a rounded frame
        public static void Round(FrameworkElement f, double r) { f.SizeChanged += (s, e) => f.Clip = new RectangleGeometry(new Rect(0, 0, f.ActualWidth, f.ActualHeight), r, r); }
        public static CheckBox Switch(string text, bool on, Action<bool> changed)
        {
            var c = new SwitchBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on, Style = St("Switch"), Margin = new Thickness(0, 4, 0, 4) };
            c.Click += (s, e) => { if (changed != null) changed(c.IsChecked == true); };
            return c;
        }
        // the window title bar follows light / dark
        public static void Prepare(Window w)
        {
            w.Background = Res("Bg"); w.Foreground = Res("Text"); w.FontFamily = new FontFamily("Segoe UI"); w.FontSize = 12.5;
            try { w.Icon = Program.AppIcon(); } catch { }
            Look.Track(w);
        }
    }
}
