// Hallow Capture - the freeze-frame overlay: the whole desktop is grabbed once, then one borderless window per monitor shows its part
// of that picture (placed in real pixels, so mixed-DPI setups line up). Drag to pick a region (it may span monitors), click to take the
// window under the pointer, Esc or right-click to cancel. The loupe shows the pixels around the pointer 8x with their position and
// colour; C copies that colour. Arrow keys move the pointer one pixel (Shift: ten).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace HallowCapture
{
    public enum OverlayMode { Region, Window, Color, Ocr, Scroll, Record }

    public class OverlayResult
    {
        public OverlayMode Mode; public bool Cancelled;
        public BitmapSource Image; public PxRect Rect; public WinInfo Window; public string Color;
        public string CopiedColor;   // C pressed in the loupe
    }

    public class CaptureOverlay
    {
        public readonly OverlayMode Mode;
        readonly IScreenSource src; readonly Action<OverlayResult> done;
        public BitmapSource Frozen; public PxRect Virt; public List<MonitorInfo> Mons; public List<WinInfo> Wins;
        byte[] px; int pw, ph;
        public readonly List<OverlayWindow> Windows = new List<OverlayWindow>();
        public int Cx, Cy;               // the pointer, screen pixels
        public bool Dragging; public int Sx, Sy;
        public WinInfo Hover;
        public bool ScrollRight;         // 1.5: a scrolling capture that scrolls right (the hint says so)
        public Func<IntPtr, PxRect, BitmapSource> GrabWindow;   // window mode: a clean capture of one window (null = crop the frozen picture)
        bool finished;

        public CaptureOverlay(IScreenSource source, OverlayMode mode, Action<OverlayResult> onDone) { src = source; Mode = mode; done = onDone; }

        // grabs the screen now (before any window of ours is shown)
        public void Freeze(List<WinInfo> windows)
        {
            Virt = src.Virtual; Mons = src.Monitors(); Frozen = src.Grab(Virt); Wins = windows ?? new List<WinInfo>();
            if (Frozen == null) throw new InvalidOperationException("Windows didn't give a picture of the screen.");
            pw = Frozen.PixelWidth; ph = Frozen.PixelHeight; px = Img.Pixels(Frozen);
        }
        public void Build()
        {
            foreach (var m in Mons)
            {
                var slice = Img.Crop(Frozen, new PxRect(m.Bounds.X - Virt.X, m.Bounds.Y - Virt.Y, m.Bounds.W, m.Bounds.H));
                if (slice == null) continue;
                Windows.Add(new OverlayWindow(this, m, slice));
            }
        }
        public void Show()
        {
            Native.POINT p; Native.GetCursorPos(out p); Cx = p.X; Cy = p.Y;
            foreach (var w in Windows) w.ShowAt();
            UpdateHover(); Refresh();
            var under = Windows.FirstOrDefault(w => w.Mon.Bounds.Contains(Cx, Cy)) ?? Windows.FirstOrDefault();
            if (under != null) { under.Activate(); under.Focus(); }
        }

        public Color ColorAt(int x, int y)
        {
            int lx = x - Virt.X, ly = y - Virt.Y;
            if (px == null || lx < 0 || ly < 0 || lx >= pw || ly >= ph) return Colors.Black;
            int i = (ly * pw + lx) * 4; return Color.FromRgb(px[i + 2], px[i + 1], px[i]);
        }
        // the n x n pixels around (x, y) as a picture (outside the screen: black)
        public BitmapSource Around(int x, int y, int n)
        {
            var o = new byte[n * n * 4]; int h = n / 2;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var c = ColorAt(x - h + i, y - h + j); int k = (j * n + i) * 4;
                    o[k] = c.B; o[k + 1] = c.G; o[k + 2] = c.R; o[k + 3] = 255;
                }
            return Img.Make(n, n, o);
        }
        public PxRect Selection
        {
            get
            {
                if (Dragging) return PxRect.FromPoints(Sx, Sy, Cx, Cy).Intersect(Virt);
                if (Mode == OverlayMode.Window && Hover != null) return Hover.Bounds.Intersect(Virt);
                return new PxRect();
            }
        }
        void UpdateHover() { Hover = Mode == OverlayMode.Color ? null : WindowList.At(Wins, Cx, Cy); }
        public void Refresh() { foreach (var w in Windows) w.UpdateView(); }

        public void PointerMoved() { Native.POINT p; Native.GetCursorPos(out p); Cx = p.X; Cy = p.Y; if (!Dragging) UpdateHover(); Refresh(); }
        public void Down() { PointerMoved(); if (Mode == OverlayMode.Color) return; Dragging = Mode != OverlayMode.Window; Sx = Cx; Sy = Cy; Refresh(); }
        public void Up()
        {
            PointerMoved();
            if (Mode == OverlayMode.Color) { Finish(new OverlayResult { Mode = Mode, Color = Img.Hex(ColorAt(Cx, Cy)) }); return; }
            var sel = Dragging ? PxRect.FromPoints(Sx, Sy, Cx, Cy).Intersect(Virt) : new PxRect();
            Dragging = false;
            if (sel.W >= 4 && sel.H >= 4) { Finish(Crop(sel, null)); return; }
            // a click: the window under the pointer (or the whole monitor over the desktop)
            var w = WindowList.At(Wins, Cx, Cy);
            if (w != null)
            {
                if (Mode == OverlayMode.Window && GrabWindow != null)
                {
                    BitmapSource clean = null; try { clean = GrabWindow(w.Handle, w.Bounds); } catch { }
                    if (clean != null) { Finish(new OverlayResult { Mode = Mode, Image = clean, Rect = w.Bounds, Window = w }); return; }
                }
                Finish(Crop(w.Bounds.Intersect(Virt), w)); return;
            }
            var m = Mons.FirstOrDefault(x => x.Bounds.Contains(Cx, Cy));
            if (m != null && Mode != OverlayMode.Window) Finish(Crop(m.Bounds, null)); else Refresh();
        }
        OverlayResult Crop(PxRect r, WinInfo w) { return new OverlayResult { Mode = Mode, Image = Img.Crop(Frozen, new PxRect(r.X - Virt.X, r.Y - Virt.Y, r.W, r.H)), Rect = r, Window = w }; }
        public void Key(Key k, ModifierKeys mods)
        {
            if (k == System.Windows.Input.Key.Escape) { Finish(new OverlayResult { Mode = Mode, Cancelled = true }); return; }
            if (k == System.Windows.Input.Key.C) { Finish(new OverlayResult { Mode = Mode, Cancelled = true, CopiedColor = Img.Hex(ColorAt(Cx, Cy)) }); return; }
            int step = (mods & ModifierKeys.Shift) != 0 ? 10 : 1, dx = 0, dy = 0;
            if (k == System.Windows.Input.Key.Left) dx = -step; else if (k == System.Windows.Input.Key.Right) dx = step; else if (k == System.Windows.Input.Key.Up) dy = -step; else if (k == System.Windows.Input.Key.Down) dy = step;
            if (dx != 0 || dy != 0) { Native.SetCursorPos(Cx + dx, Cy + dy); PointerMoved(); }
            if (k == System.Windows.Input.Key.Enter && Mode != OverlayMode.Window)
            {
                var m = Mons.FirstOrDefault(x => x.Bounds.Contains(Cx, Cy)); if (m != null) Finish(Crop(m.Bounds, null));
            }
        }
        public void Cancel() { Finish(new OverlayResult { Mode = Mode, Cancelled = true }); }
        void Finish(OverlayResult r)
        {
            if (finished) return; finished = true;
            foreach (var w in Windows) { try { w.Close(); } catch { } }
            px = null;
            var d = done; if (d != null) Application.Current.Dispatcher.BeginInvoke(new Action(() => d(r)));
        }
    }

    public class OverlayWindow : Window
    {
        readonly CaptureOverlay o; public readonly MonitorInfo Mon;
        readonly Canvas canvas = new Canvas();
        readonly Path dim = new Path { Fill = new SolidColorBrush(Color.FromArgb(0x78, 0, 0, 0)), IsHitTestVisible = false };
        readonly Rectangle selBox = new Rectangle { StrokeThickness = 1.5, IsHitTestVisible = false };
        readonly Rectangle hoverBox = new Rectangle { StrokeThickness = 2, IsHitTestVisible = false, StrokeDashArray = new DoubleCollection { 4, 3 } };
        readonly Border sizeTag = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 2, 7, 3), IsHitTestVisible = false };
        readonly TextBlock sizeText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
        readonly Border loupe = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), Padding = new Thickness(4), IsHitTestVisible = false };
        readonly Image zoom = new Image { Width = LoupeSize, Height = LoupeSize, Stretch = Stretch.Fill };
        readonly TextBlock posText = new TextBlock { FontSize = 11.5, Foreground = Brushes.White, FontFamily = new FontFamily("Consolas") };
        readonly TextBlock colText = new TextBlock { FontSize = 11.5, Foreground = Brushes.White, FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.SemiBold };
        readonly Border swatch = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0) };
        readonly Border hint = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 8, 16, 9), IsHitTestVisible = false };
        const int LoupeCells = 17; const double LoupeSize = 136;

        public OverlayWindow(CaptureOverlay owner, MonitorInfo mon, BitmapSource slice)
        {
            o = owner; Mon = mon;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false; Background = Brushes.Black;
            Left = -32000; Top = -32000; Width = mon.Bounds.W; Height = mon.Bounds.H; Cursor = Cursors.Cross; FontFamily = new FontFamily("Segoe UI");
            Title = "Hallow Capture";
            var grid = new Grid();
            var bg = new Image { Source = slice, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(bg, BitmapScalingMode.NearestNeighbor);
            grid.Children.Add(bg);
            grid.Children.Add(canvas);
            var accent = Accent.Color;
            selBox.Stroke = new SolidColorBrush(accent); hoverBox.Stroke = new SolidColorBrush(accent); hoverBox.Fill = new SolidColorBrush(Color.FromArgb(0x22, accent.R, accent.G, accent.B));
            sizeTag.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0F, 0x11, 0x14)); sizeTag.Child = sizeText;
            canvas.Children.Add(dim); canvas.Children.Add(hoverBox); canvas.Children.Add(selBox); canvas.Children.Add(sizeTag);
            // the loupe: zoomed pixels with a crosshair, then position and colour
            RenderOptions.SetBitmapScalingMode(zoom, BitmapScalingMode.NearestNeighbor);
            var zg = new Grid { Width = LoupeSize, Height = LoupeSize, ClipToBounds = true }; zg.Children.Add(zoom);
            double cell = LoupeSize / LoupeCells, mid = cell * (LoupeCells / 2);
            zg.Children.Add(new Rectangle { Width = LoupeSize, Height = cell, Fill = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, mid, 0, 0) });
            zg.Children.Add(new Rectangle { Width = cell, Height = LoupeSize, Fill = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(mid, 0, 0, 0) });
            zg.Children.Add(new Rectangle { Width = cell + 4, Height = cell + 4, Stroke = Brushes.Black, StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(mid - 2, mid - 2, 0, 0) });
            zg.Children.Add(new Rectangle { Width = cell + 2, Height = cell + 2, Stroke = Brushes.White, StrokeThickness = 1.5, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(mid - 1, mid - 1, 0, 0) });
            var info = new StackPanel { Margin = new Thickness(2, 5, 2, 1) };
            info.Children.Add(posText);
            var cl = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) }; cl.Children.Add(swatch); cl.Children.Add(colText); info.Children.Add(cl);
            var lsp = new StackPanel(); lsp.Children.Add(zg); lsp.Children.Add(info);
            loupe.Child = lsp; loupe.Background = new SolidColorBrush(Color.FromArgb(0xEE, 0x0F, 0x11, 0x14)); loupe.BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)); loupe.BorderThickness = new Thickness(1);   // 1.3: a neutral hairline
            canvas.Children.Add(loupe);
            // the hint at the top of the primary monitor
            var ht = new TextBlock { Foreground = Brushes.White, FontSize = 12.5 };
            ht.Text = o.Mode == OverlayMode.Window ? "Click a window to capture it   ·   Esc cancels"
                : o.Mode == OverlayMode.Color ? "Click to copy a colour   ·   arrows move one pixel   ·   Esc cancels"
                : o.Mode == OverlayMode.Ocr ? "Drag over the text to copy it   ·   Esc cancels"
                : o.Mode == OverlayMode.Scroll ? "Scrolling capture (" + (o.ScrollRight ? "scrolls right" : "scrolls down") + "): drag over the part that scrolls, or click a window   ·   Esc cancels"
                : o.Mode == OverlayMode.Record ? "Record: drag a region, click a window or Enter for this screen   ·   Esc cancels"
                : "Drag to capture a region   ·   click a window   ·   Enter: this screen   ·   C copies the colour   ·   Esc cancels";
            hint.Child = ht; hint.Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0F, 0x11, 0x14)); hint.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)); hint.BorderThickness = new Thickness(1);   // 1.3: calm - no accent frame
            hint.Visibility = mon.Primary ? Visibility.Visible : Visibility.Collapsed;
            canvas.Children.Add(hint);
            Content = grid;

            MouseLeftButtonDown += (s, e) => { CaptureMouse(); o.Down(); };
            MouseLeftButtonUp += (s, e) => { ReleaseMouseCapture(); o.Up(); };
            MouseRightButtonUp += (s, e) => o.Cancel();
            MouseMove += (s, e) => o.PointerMoved();
            PreviewKeyDown += (s, e) => { o.Key(e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers); e.Handled = true; };
            Deactivated += (s, e) => { };
            // per-monitor DPI: if Windows resizes us for this monitor's scale, put the window back on the monitor's exact pixels
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) { WinFlags.PlacePx(this, Mon.Bounds, true); o.Refresh(); } }));
        }
        // one WPF unit per screen pixel? (WPF here uses the system DPI; the window is sized in real pixels)
        double Scale { get { return ActualWidth > 0 && Mon.Bounds.W > 0 ? ActualWidth / Mon.Bounds.W : 1; } }

        public void ShowAt()
        {
            Show();
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowPos(h, new IntPtr(-1), Mon.Bounds.X, Mon.Bounds.Y, Mon.Bounds.W, Mon.Bounds.H, 0x0040);   // HWND_TOPMOST, SWP_SHOWWINDOW
            Native.SetWindowPos(h, new IntPtr(-1), Mon.Bounds.X, Mon.Bounds.Y, Mon.Bounds.W, Mon.Bounds.H, 0x0040);   // again: the first move may have changed the DPI
            UpdateLayout();
        }

        public void UpdateView()
        {
            double k = Scale, W = Mon.Bounds.W * k, H = Mon.Bounds.H * k;
            Func<int, double> X = x => (x - Mon.Bounds.X) * k; Func<int, double> Y = y => (y - Mon.Bounds.Y) * k;
            canvas.Width = W; canvas.Height = H;
            var sel = o.Selection; var local = sel.Intersect(Mon.Bounds);
            var full = new RectangleGeometry(new Rect(0, 0, W, H));
            if (!local.IsEmpty)
            {
                var r = new Rect(X(local.X), Y(local.Y), local.W * k, local.H * k);
                dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(r));
                selBox.Visibility = Visibility.Visible; Canvas.SetLeft(selBox, r.X); Canvas.SetTop(selBox, r.Y); selBox.Width = r.Width; selBox.Height = r.Height;
            }
            else { dim.Data = o.Mode == OverlayMode.Color ? null : full; selBox.Visibility = Visibility.Collapsed; }
            // hover outline: the window a click would take
            var hv = !o.Dragging && o.Hover != null && o.Mode != OverlayMode.Color ? o.Hover.Bounds.Intersect(Mon.Bounds) : new PxRect();
            if (!hv.IsEmpty && o.Mode != OverlayMode.Window) { hoverBox.Visibility = Visibility.Visible; Canvas.SetLeft(hoverBox, X(hv.X)); Canvas.SetTop(hoverBox, Y(hv.Y)); hoverBox.Width = hv.W * k; hoverBox.Height = hv.H * k; }
            else hoverBox.Visibility = Visibility.Collapsed;
            // size tag above the selection (on the monitor where the selection's top-left is)
            if (!sel.IsEmpty && Mon.Bounds.Contains(sel.X, sel.Y))
            {
                sizeText.Text = sel.W + " × " + sel.H + (o.Mode == OverlayMode.Window && o.Hover != null && !string.IsNullOrEmpty(o.Hover.Title) ? "   " + Trim(o.Hover.Title, 50) : "");
                sizeTag.Visibility = Visibility.Visible; sizeTag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double ty = Y(sel.Y) - sizeTag.DesiredSize.Height - 6; if (ty < 4) ty = Y(sel.Y) + 6;
                Canvas.SetLeft(sizeTag, Math.Max(4, Math.Min(W - sizeTag.DesiredSize.Width - 4, X(sel.X)))); Canvas.SetTop(sizeTag, ty);
            }
            else sizeTag.Visibility = Visibility.Collapsed;
            // loupe next to the pointer (flips near the edges)
            if (Mon.Bounds.Contains(o.Cx, o.Cy) && o.Mode != OverlayMode.Window)
            {
                loupe.Visibility = Visibility.Visible;
                zoom.Source = o.Around(o.Cx, o.Cy, LoupeCells);
                var c = o.ColorAt(o.Cx, o.Cy);
                posText.Text = (o.Cx - Mon.Bounds.X) + ", " + (o.Cy - Mon.Bounds.Y) + (o.Dragging ? "   " + sel.W + "×" + sel.H : "");
                colText.Text = Img.Hex(c); swatch.Background = new SolidColorBrush(c);
                loupe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double lw = loupe.DesiredSize.Width, lh = loupe.DesiredSize.Height, lx = X(o.Cx) + 22, ly = Y(o.Cy) + 22;
                if (lx + lw > W - 4) lx = X(o.Cx) - lw - 22; if (ly + lh > H - 4) ly = Y(o.Cy) - lh - 22;
                Canvas.SetLeft(loupe, Math.Max(4, lx)); Canvas.SetTop(loupe, Math.Max(4, ly));
            }
            else loupe.Visibility = Visibility.Collapsed;
            if (hint.Visibility == Visibility.Visible) { hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); Canvas.SetLeft(hint, (W - hint.DesiredSize.Width) / 2); Canvas.SetTop(hint, 18); }
        }
        static string Trim(string s, int n) { return s.Length > n ? s.Substring(0, n - 3) + "..." : s; }
    }
}
