// Hallow Capture - the windows around a recording: a red frame around the region, a small floating bar with the time and a Stop
// button, and afterwards a card with Play, Show in folder, Copy file and Delete. The frame and the bar never take focus and are left
// out of screenshots and recordings (WDA_EXCLUDEFROMCAPTURE), so they're never in the video itself.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HallowCapture
{
    public class RecordBar : Window
    {
        readonly TextBlock time = new TextBlock { FontSize = 12.5, FontFamily = new FontFamily("Segoe UI Semibold"), VerticalAlignment = VerticalAlignment.Center, MinWidth = 84 };
        public Action OnStop;
        public RecordBar(string format)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; FontFamily = new FontFamily("Segoe UI"); Title = "Hallow Capture - Recording";
            Foreground = Ui.Res("Text"); WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000;
            WinFlags.NoActivate(this, false); WinFlags.ExcludeFromCapture(this);
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new Ellipse { Width = 11, Height = 11, Fill = Pal.B("#E0424C"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
            if (!Snap.On) dot.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(0.8)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            sp.Children.Add(dot);
            sp.Children.Add(new TextBlock { Text = "REC", FontWeight = FontWeights.Bold, Foreground = Pal.B("#E05A64"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            sp.Children.Add(time);
            sp.Children.Add(new Border { Background = Pal.Tint(0x50, "#55496A"), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(4, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = format.ToUpperInvariant() + ", no sound", FontSize = 11, Foreground = Ui.Res("Muted") } });
            var stop = new Button { Content = "Stop", Style = Ui.St("Accent"), ToolTip = "Stop and save the recording (or press the record key again)" }; stop.Click += (s, e) => { if (OnStop != null) OnStop(); };
            sp.Children.Add(stop);
            Content = new Border { Background = Ui.Res("Panel"), BorderBrush = Pal.B("#E0424C"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 7, 8, 7), Child = sp, Margin = new Thickness(4) };
            SetTime(0);
        }
        public void SetTime(long ms)
        {
            var s = (int)(ms / 1000); time.Text = s / 60 + ":" + (s % 60).ToString("00") + " / " + Recorder.MaxSeconds / 60 + ":" + (Recorder.MaxSeconds % 60).ToString("00");
        }
        // under the region (or above it, or inside its bottom edge when it fills the screen), in real pixels
        public void PlaceFor(PxRect region)
        {
            var m = Native.MonitorAtPoint(region.X + region.W / 2, region.Y + region.H / 2);
            var me = WinFlags.RectPx(this); int w = me.W, h = me.H, gap = (int)(8 * m.Scale);
            int x = region.X + region.W / 2 - w / 2, y = region.Bottom + gap;
            if (y + h > m.Bounds.Bottom) y = region.Y - h - gap;
            if (y < m.Bounds.Y) y = region.Bottom - h - gap * 2;
            x = Math.Max(m.Bounds.X + gap, Math.Min(m.Bounds.Right - w - gap, x));
            WinFlags.MovePx(this, x, y);
            var after = WinFlags.RectPx(this); if (after.W != w || after.H != h) { w = after.W; h = after.H; WinFlags.MovePx(this, Math.Max(m.Bounds.X, region.X + region.W / 2 - w / 2), Math.Min(y, m.Bounds.Bottom - h)); }
        }
    }

    // the red frame just outside the recorded region (click-through, never recorded)
    public class RecordFrame : Window
    {
        readonly PxRect region;
        public RecordFrame(PxRect r)
        {
            region = r;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            Title = "Hallow Capture - Recording frame"; WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000; Width = 10; Height = 10;
            WinFlags.NoActivate(this, true); WinFlags.ExcludeFromCapture(this);
            Content = new Border { BorderBrush = Pal.B("#E0424C"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(3) };
            SourceInitialized += (s, e) => Place();
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Place));
        }
        void Place()
        {
            var m = Native.MonitorAtPoint(region.X + region.W / 2, region.Y + region.H / 2); int b = (int)Math.Ceiling(2 * m.Scale) + 1;
            WinFlags.PlacePx(this, new PxRect(region.X - b, region.Y - b, region.W + 2 * b, region.H + 2 * b), true);
        }
    }

    // after a recording: bottom-right, never takes focus, hides after 10 s unless the pointer is on it
    public class RecordingCard : Window
    {
        public readonly string File;
        public Action OnPlay, OnFolder, OnCopy, OnDelete, OnDiscord;
        readonly DispatcherTimer hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        TextBlock line;
        public RecordingCard(string file, BitmapSource firstFrame, long ms, long bytes, string note)
        {
            File = file;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; FontFamily = new FontFamily("Segoe UI"); FontSize = 12; Title = "Hallow Capture - Recording";
            Foreground = Ui.Res("Text");
            WinFlags.NoActivate(this, false);
            var sp = new StackPanel { Width = 336 };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var close = Ui.IconBtn("Close", "Close", Close); close.Padding = new Thickness(6); close.Width = 26; close.Height = 26; DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            var ext = System.IO.Path.GetExtension(file).TrimStart('.').ToUpperInvariant();
            var title = Icons.WithText("video", "Recorded   " + (ms / 1000) / 60 + ":" + ((ms / 1000) % 60).ToString("00") + "  ·  " + ext + "  ·  " + Size(bytes), 13, Accent.Brush);
            ((TextBlock)((StackPanel)title).Children[1]).FontWeight = FontWeights.SemiBold; ((TextBlock)((StackPanel)title).Children[1]).Foreground = Ui.Res("Text");
            title.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(title);
            sp.Children.Add(head);
            var img = new Image { Source = firstFrame, Stretch = Stretch.Uniform, MaxHeight = 180, MaxWidth = 336, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var g = new Grid(); g.Children.Add(img);
            var play = Icons.Make("play", 30, Brushes.White); play.Opacity = 0.85; play.HorizontalAlignment = HorizontalAlignment.Center; play.VerticalAlignment = VerticalAlignment.Center; play.IsHitTestVisible = false; g.Children.Add(play);
            var frame = new Border { Background = Pal.B("#16121C"), CornerRadius = new CornerRadius(8), Padding = new Thickness(4), Child = g, Height = 188, Cursor = Cursors.Hand, ToolTip = "Play it" };
            frame.MouseLeftButtonUp += (s, e) => { if (OnPlay != null) OnPlay(); };
            sp.Children.Add(frame);
            line = new TextBlock { Text = note, Foreground = Ui.Res("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 2, 8) };
            sp.Children.Add(line);
            var row = new Grid(); for (int i = 0; i < 4; i++) row.ColumnDefinitions.Add(new ColumnDefinition());
            Action<int, string, string, Action> add = (col, label, tip, a) =>
            {
                var b = new Button { Style = Ui.St("Btn"), ToolTip = tip, Padding = new Thickness(0, 6, 0, 5), Margin = new Thickness(2, 0, 2, 0) };
                var st = new StackPanel(); var ic = Icons.Make(Icons.ForLabel(label), 14, Ui.Res("Text")); ic.HorizontalAlignment = HorizontalAlignment.Center; st.Children.Add(ic);
                st.Children.Add(new TextBlock { Text = label, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
                b.Content = st; b.Click += (s, e) => { if (a != null) a(); }; Grid.SetColumn(b, col); row.Children.Add(b);
            };
            add(0, "Play", "Open it in your video player", () => { if (OnPlay != null) OnPlay(); });
            add(1, "Show in folder", "Show the file in File Explorer", () => { if (OnFolder != null) OnFolder(); });
            add(2, "Copy file", "Put the file on the clipboard (paste it into a chat or a folder)", () => { if (OnCopy != null) OnCopy(); });
            add(3, "Delete", "Move the file to the Recycle Bin", () => { if (OnDelete != null) OnDelete(); });
            sp.Children.Add(row);
            sp.Children.Add(CaptureCard.ExtraRow(CaptureCard.Btn2("Copy for Discord", "Under your Discord upload limit (re-encoded with Windows' Media Foundation if it's bigger) - on the clipboard as a file", () => { if (OnDiscord != null) OnDiscord(); }), null));
            Content = new Border { Background = Ui.Res("Panel"), BorderBrush = Accent.Brush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 12), Child = sp, Margin = new Thickness(8) };
            hide.Tick += (s, e) => { if (!IsMouseOver) { hide.Stop(); Close(); } };
            MouseEnter += (s, e) => hide.Stop(); MouseLeave += (s, e) => { hide.Stop(); hide.Start(); };
        }
        public static string Size(long b) { return b >= 1024 * 1024 ? (b / 1048576.0).ToString("0.0") + " MB" : Math.Max(1, b / 1024) + " KB"; }
        public void Note(string text) { if (line != null) line.Text = text; hide.Stop(); hide.Start(); }
        public void ShowAt(Rect work) { Show(); UpdateLayout(); Left = work.Right - ActualWidth - 6; Top = work.Bottom - ActualHeight - 6; hide.Start(); }
    }
}
