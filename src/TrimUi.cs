// Hallow Capture 1.4 - the trim window for a saved recording: the picture at the start (or end) handle, a range bar with two handles,
// and Save as a video (the same format, the sound kept; optionally replacing the original, which goes to the Recycle Bin) or as a GIF
// with the frame rate and width you pick and an estimate of its size first. The window only talks to a TrimHost, so tests and --snap
// give it made-up frames; the controller's host does the real work on background threads (Clips.cs). Nothing is uploaded anywhere.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture
{
    // 1.5: Quick = the quick cut (no re-encoding, snapped to key frames); Target = where Save as points (null = next to the recording)
    // 1.6: Exact = the quick cut starts and ends on your frames (only the part up to the next key frame is re-encoded)
    public class TrimJob { public long Start, End; public bool Gif; public int Fps, Width; public bool Replace; public bool Quick; public bool Exact; public string Target; }

    public class TrimHost
    {
        public string Name; public VideoInfo Info;
        public Action<long, Action<BitmapSource>> Frame;                         // the picture at ms (the callback comes on the UI thread)
        public Action<TrimJob, Action<string>> Estimate;                         // "About 3.1 MB" (UI thread)
        public Action<TrimJob, Action<string>, Action<string, string>> Save;     // progress text, then (new file or null, message) - UI thread
        public Action Cancel;                                                     // stops a running save
        public Func<string, string> Folder;                                       // show the new file in File Explorer
        public Action Closed;
        public Action<Action<KeyFrameInfo>> KeyFrames;                            // 1.5: the key frames for the quick cut (null = unknown) - UI thread
        public Func<TrimJob, string> PickPath;                                    // 1.5: Save as - the file picked, or null
    }

    public class TrimWindow : Window
    {
        public const long MinLength = 200;
        readonly TrimHost h; readonly VideoInfo info;
        readonly Image preview = new Image { Stretch = Stretch.Uniform };
        readonly RangeBar bar; readonly TextBlock rangeText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock estimate = new TextBlock { Foreground = null, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock message = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        RadioButton videoPill, gifPill; ComboBox fpsBox, widthBox; StackPanel gifOpts; CheckBox replace, quick, exact; Button save, cancel, folderBtn, saveAs; TextBlock fpsLabel, widthLabel;
        readonly TextBlock snapText = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        KeyFrameInfo keys; bool keysAsked;   // 1.5: the quick cut
        readonly DispatcherTimer estimateLater = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        bool working; string lastFile;
        public readonly List<int> FpsChoices, WidthChoices;

        public TrimWindow(TrimHost host)
        {
            h = host; info = host.Info;
            Title = "Hallow Capture - Trim and GIF"; Width = 820; Height = 620; MinWidth = 560; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            FpsChoices = Clips.GifFps.Where(f => f <= Math.Max(10, Math.Round(info.Fps))).ToList(); if (FpsChoices.Count == 0) FpsChoices.Add(10);
            WidthChoices = Clips.WidthsFor(info.W);
            bar = new RangeBar(Math.Max(MinLength, info.DurationMs)); bar.Changed += OnRange;
            estimate.Foreground = Ui.Res("Muted"); message.Foreground = Ui.Res("Muted");

            var root = new DockPanel();
            // header: the file and what it is
            var head = new StackPanel { Margin = new Thickness(20, 14, 20, 8) };
            head.Children.Add(new TextBlock { Text = host.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            head.Children.Add(new TextBlock { Text = info.W + " × " + info.H + "  ·  " + Clips.Time(info.DurationMs, true) + "  ·  " + info.Ext.ToUpperInvariant() + (info.Ext == "mp4" ? (info.Sound ? "  ·  with sound" : "  ·  no sound") : "") + "  ·  " + RecordingCard.Size(info.Bytes), Foreground = Ui.Res("Muted"), FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0) });
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            // bottom: the actions, the message, the range
            var actions = new DockPanel { Margin = new Thickness(20, 6, 20, 16), LastChildFill = false };
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            videoPill = new SwitchRadio { Content = "Video", Style = Ui.St("Pill"), GroupName = "trimkind", IsChecked = true, Margin = new Thickness(0, 0, 4, 0), ToolTip = "Keep the part as a " + info.Ext.ToUpperInvariant() + (info.Sound ? ", with its sound" : "") };
            gifPill = new SwitchRadio { Content = "GIF", Style = Ui.St("Pill"), GroupName = "trimkind", Margin = new Thickness(0, 0, 12, 0), ToolTip = "Make a GIF of the part (no sound)" };
            videoPill.Checked += (s, e) => KindChanged(); gifPill.Checked += (s, e) => KindChanged();
            left.Children.Add(videoPill); left.Children.Add(gifPill);
            gifOpts = new StackPanel { Orientation = Orientation.Horizontal };
            fpsLabel = new TextBlock { Text = "Frame rate", Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            fpsBox = new ComboBox { Style = Ui.St("Combo"), Width = 92, ItemsSource = FpsChoices.Select(f => f + " fps").ToList(), SelectedIndex = Math.Max(0, FpsChoices.IndexOf(15)), ToolTip = "Frames a second - fewer make a smaller GIF" };
            widthLabel = new TextBlock { Text = "Width", Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) };
            widthBox = new ComboBox { Style = Ui.St("Combo"), Width = 112, ItemsSource = WidthChoices.Select(x => x + " px").ToList(), SelectedIndex = Math.Max(0, WidthChoices.IndexOf(Clips.DefaultGifWidth(info.W))), ToolTip = "The GIF's width (the height follows) - smaller is much smaller" };
            fpsBox.SelectionChanged += (s, e) => EstimateSoon(); widthBox.SelectionChanged += (s, e) => EstimateSoon();
            gifOpts.Children.Add(fpsLabel); gifOpts.Children.Add(fpsBox); gifOpts.Children.Add(widthLabel); gifOpts.Children.Add(widthBox);
            left.Children.Add(gifOpts);
            DockPanel.SetDock(left, Dock.Left); actions.Children.Add(left);
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            cancel = Ui.Ghost("Cancel", "Close (Esc) - or stop the saving", DoCancel); cancel.Margin = new Thickness(0, 0, 6, 0);
            save = Ui.AccentBtn("Save video", "Save the part as a new file next to the recording", SaveNow);
            saveAs = Ui.Ghost("Save as...", "Pick where the part goes and its name (never over the recording itself)", SaveAsNow); saveAs.Margin = new Thickness(0, 0, 6, 0);
            saveAs.Visibility = h.PickPath != null ? Visibility.Visible : Visibility.Collapsed;
            right.Children.Add(cancel); right.Children.Add(saveAs); right.Children.Add(save);
            DockPanel.SetDock(right, Dock.Right); actions.Children.Add(right);
            DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);

            var msgRow = new DockPanel { Margin = new Thickness(20, 0, 20, 0) };
            folderBtn = Ui.Ghost("Show in folder", "Show the new file in File Explorer", () => { if (lastFile != null && h.Folder != null) { var r = h.Folder(lastFile); if (r != null) message.Text = r; } });
            folderBtn.Visibility = Visibility.Collapsed; DockPanel.SetDock(folderBtn, Dock.Right); msgRow.Children.Add(folderBtn);
            replace = Ui.Switch("Replace the original (it goes to the Recycle Bin)", false, v => { });
            replace.ToolTip = "Off: the trimmed part is saved as a new file and the recording stays as it is";
            replace.Margin = new Thickness(0, 4, 18, 4);
            // 1.5: the quick cut - the pictures and sound copied as they are, the cut snapped to key frames
            quick = Ui.Switch("Quick cut - no re-encoding", false, v => QuickChanged());
            quick.ToolTip = "Copies the video and sound as they are (seconds, no quality lost) - the cut snaps to the key frames around your part";
            quick.Margin = new Thickness(0, 4, 18, 4);
            // 1.6: frame-exact - only the pictures up to the next key frame are encoded again, so the cut is where you put it
            exact = Ui.Switch("Frame-exact", true, v => { UpdateSnap(); EstimateNow(); });
            exact.ToolTip = "Starts and ends on your frames: only the pictures from your start up to the next key frame are encoded again (usually under 2 s), the rest is copied as it is. Off: no re-encoding at all, the cut snaps to key frames";
            exact.Margin = new Thickness(0, 4, 18, 4);
            var switches = new WrapPanel { Orientation = Orientation.Horizontal };
            switches.Children.Add(quick); switches.Children.Add(exact); switches.Children.Add(replace);
            msgRow.Children.Add(switches);
            var msgBox = new StackPanel(); msgBox.Children.Add(msgRow);
            message.Margin = new Thickness(20, 2, 20, 0); msgBox.Children.Add(message);
            DockPanel.SetDock(msgBox, Dock.Bottom); root.Children.Add(msgBox);

            var range = new StackPanel { Margin = new Thickness(20, 10, 20, 4) };
            range.Children.Add(bar);
            var times = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(estimate, Dock.Right); times.Children.Add(estimate); times.Children.Add(rangeText);
            range.Children.Add(times);
            snapText.Foreground = Accent.Brush; snapText.Visibility = Visibility.Collapsed; range.Children.Add(snapText);
            DockPanel.SetDock(range, Dock.Bottom); root.Children.Add(range);

            // the picture: a quiet well like the editor's
            RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
            root.Children.Add(new Border { Background = Pal.B("#1A1522"), CornerRadius = new CornerRadius(10), Margin = new Thickness(20, 4, 20, 0), Padding = new Thickness(8), Child = preview });
            Content = root;

            estimateLater.Tick += (s, e) => { estimateLater.Stop(); EstimateNow(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { DoCancel(); e.Handled = true; } };
            SizeChanged += (s, e) => FitTo(e.NewSize.Width);
            Closed += (s, e) => { estimateLater.Stop(); if (working && h.Cancel != null) h.Cancel(); if (h.Closed != null) h.Closed(); };
            KindChanged(); UpdateRange(false); ShowFrame(0);
        }

        // ---- what's picked (public for tests and --snap)
        public long Start { get { return bar.Start; } }
        public long End { get { return bar.End; } }
        public void SetRange(long start, long end) { bar.Set(start, end); UpdateRange(false); }
        public bool Gif { get { return gifPill.IsChecked == true; } set { (value ? gifPill : videoPill).IsChecked = true; KindChanged(); } }
        public int Fps { get { return FpsChoices[Math.Max(0, fpsBox.SelectedIndex)]; } set { var i = FpsChoices.IndexOf(value); if (i >= 0) fpsBox.SelectedIndex = i; } }
        public int OutWidth { get { return WidthChoices[Math.Max(0, widthBox.SelectedIndex)]; } set { var i = WidthChoices.IndexOf(value); if (i >= 0) widthBox.SelectedIndex = i; } }
        public bool Replace { get { return replace.IsChecked == true; } set { replace.IsChecked = value; } }
        public string RangeText { get { return rangeText.Text; } }
        public string EstimateText { get { return estimate.Text; } }
        public string Message { get { return message.Text; } set { message.Text = value; } }
        public bool QuickAvailable { get { return info.Ext == "mp4"; } }
        public bool Quick { get { return QuickAvailable && !Gif && quick.IsChecked == true; } set { quick.IsChecked = value; QuickChanged(); } }
        public bool Exact { get { return Quick && exact != null && exact.IsChecked == true; } set { exact.IsChecked = value; UpdateSnap(); EstimateNow(); } }
        public string SnapText { get { return snapText.Visibility == Visibility.Visible ? snapText.Text : ""; } }
        public bool SaveAsShown { get { return saveAs.Visibility == Visibility.Visible; } }
        TrimJob Job() { return new TrimJob { Start = Start, End = End, Gif = Gif, Fps = Fps, Width = Gif ? OutWidth : info.W, Replace = !Gif && Replace, Quick = Quick, Exact = Exact }; }
        // 1.5: the key frames are asked for once, the first time the quick cut is switched on
        void QuickChanged()
        {
            if (quick == null || save == null) return;
            if (exact != null) exact.Visibility = Quick ? Visibility.Visible : Visibility.Collapsed;
            if (Quick && !keysAsked && h.KeyFrames != null)
            {
                keysAsked = true;
                h.KeyFrames(k => { keys = k; if (k == null) snapText.Text = "Couldn't find the key frames - the quick cut keeps the whole recording's nearest ones when saving."; UpdateSnap(); EstimateNow(); });
            }
            UpdateSnap(); EstimateNow();
        }
        // what the quick cut will keep - snapped to the key frames, said before saving
        void UpdateSnap()
        {
            if (snapText == null || quick == null) return;
            if (!Quick) { snapText.Visibility = Visibility.Collapsed; return; }
            snapText.Visibility = Visibility.Visible;
            if (keys == null) { if (h.KeyFrames != null && !snapText.Text.StartsWith("Couldn")) snapText.Text = "Finding the key frames..."; return; }
            // 1.6: frame-exact when the video allows it, else snapped (and why)
            string why = Exact ? QuickCut.ExactWhyNot(keys) : null;
            if (Exact && why == null) { snapText.Text = QuickCut.DescribeExact(QuickCut.PlanExact(keys, Start * QuickCut.Tick, End * QuickCut.Tick)); return; }
            long from, to; QuickCut.Snap(keys.Keys, keys.Duration > 0 ? keys.Duration : info.DurationMs * QuickCut.Tick, Start * QuickCut.Tick, End * QuickCut.Tick, out from, out to);
            snapText.Text = QuickCut.Describe(Start, End, from / QuickCut.Tick, to / QuickCut.Tick) + (why != null ? " (frame-exact isn't possible: " + why + ")" : "");
        }

        void KindChanged()
        {
            if (gifOpts == null || save == null) return;
            bool g = gifPill.IsChecked == true;
            gifOpts.Visibility = g ? Visibility.Visible : Visibility.Collapsed;
            replace.Visibility = g ? Visibility.Collapsed : Visibility.Visible;
            quick.Visibility = g || !QuickAvailable ? Visibility.Collapsed : Visibility.Visible;
            if (exact != null) exact.Visibility = Quick ? Visibility.Visible : Visibility.Collapsed;
            UpdateSnap();
            save.Content = g ? "Save GIF" : "Save video";
            save.ToolTip = g ? "Save the part as a GIF next to the recording" : "Save the part as a new " + info.Ext.ToUpperInvariant() + " next to the recording";
            EstimateNow();
        }
        void OnRange(bool endMoved) { UpdateRange(true); ShowFrame(endMoved ? Math.Max(Start, End - 40) : Start); }
        void UpdateRange(bool soon)
        {
            rangeText.Text = Clips.Time(Start, true) + "  –  " + Clips.Time(End, true) + "   ·   " + ((End - Start) / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
            UpdateSnap();
            if (soon) EstimateSoon(); else EstimateNow();
        }
        void ShowFrame(long ms) { if (h.Frame != null) h.Frame(ms, b => { if (b != null) preview.Source = b; }); }
        void EstimateSoon() { if (estimate == null) return; estimateLater.Stop(); estimateLater.Start(); }
        public void EstimateNow()
        {
            if (h.Estimate == null || bar == null) return;
            var job = Job(); estimate.Text = job.Gif ? "Working out the size..." : "";
            h.Estimate(job, t => { var now = Job(); if (now.Gif == job.Gif && now.Start == job.Start && now.End == job.End && now.Fps == job.Fps && now.Width == job.Width && now.Quick == job.Quick && now.Exact == job.Exact) estimate.Text = t; });
        }
        public void SaveNow() { Save(Job()); }
        // 1.5: Save as - the host asks where (never over the recording itself)
        public void SaveAsNow()
        {
            if (working || h.PickPath == null) return;
            var job = Job(); var target = h.PickPath(job); if (target == null) return;
            job.Target = target; Save(job);
        }
        void Save(TrimJob job)
        {
            if (working || h.Save == null) return;
            working = true; save.IsEnabled = false; saveAs.IsEnabled = false; folderBtn.Visibility = Visibility.Collapsed; message.Text = "Saving...";
            h.Save(job, p => message.Text = p, (file, msg) =>
            {
                working = false; save.IsEnabled = true; saveAs.IsEnabled = true; message.Text = msg; lastFile = file;
                folderBtn.Visibility = file != null && h.Folder != null ? Visibility.Visible : Visibility.Collapsed;
            });
        }
        void DoCancel() { if (working) { if (h.Cancel != null) h.Cancel(); message.Text = "Stopping..."; } else Close(); }
        // narrow: the labels next to the boxes go (their tooltips stay), Cancel shows only its icon
        public void FitTo(double w)
        {
            bool n = w < 720;
            fpsLabel.Visibility = widthLabel.Visibility = n ? Visibility.Collapsed : Visibility.Visible;
            fpsBox.Width = n ? 80 : 92; widthBox.Width = n ? 96 : 112; widthBox.Margin = new Thickness(n ? 6 : 0, 0, 0, 0);
            cancel.Tag = n ? "icon" : null; cancel.Padding = n ? new Thickness(8, 7, 8, 7) : new Thickness(10, 6, 10, 6);
            saveAs.Content = n ? "Save as" : "Save as...";
        }
    }

    // two handles on a track: the part to keep. Drag a handle (or click near one); arrow keys nudge the last one moved (Shift: 1 s).
    public class RangeBar : Grid
    {
        readonly long total; long a, b; bool endActive, dragging;
        readonly Border track = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
        readonly Border sel = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        readonly Border ha = Handle(), hb = Handle();
        public event Action<bool> Changed;   // true when the end handle moved
        public RangeBar(long totalMs)
        {
            total = Math.Max(1, totalMs); a = 0; b = total;
            Height = 34; Background = Brushes.Transparent; Focusable = true; Cursor = Cursors.SizeWE;
            track.Background = Ui.Res("PanelHi"); sel.Background = Accent.Brush;
            Children.Add(track); Children.Add(sel); Children.Add(ha); Children.Add(hb);
            ha.ToolTip = "Start - drag"; hb.ToolTip = "End - drag";
            SizeChanged += (s, e) => Layout();
            MouseLeftButtonDown += (s, e) => { Focus(); var v = At(e.GetPosition(this).X); endActive = Math.Abs(v - b) < Math.Abs(v - a) || (v > b); dragging = true; CaptureMouse(); Move(v); e.Handled = true; };
            MouseMove += (s, e) => { if (dragging) Move(At(e.GetPosition(this).X)); };
            MouseLeftButtonUp += (s, e) => { dragging = false; ReleaseMouseCapture(); };
            KeyDown += (s, e) =>
            {
                long step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 1000 : 100;
                if (e.Key == Key.Left) { Move((endActive ? b : a) - step); e.Handled = true; }
                else if (e.Key == Key.Right) { Move((endActive ? b : a) + step); e.Handled = true; }
            };
        }
        static Border Handle() { return new Border { Width = 12, Height = 28, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Background = Ui.Res("Text"), BorderBrush = Ui.Res("Bg"), BorderThickness = new Thickness(1.5) }; }
        public long Start { get { return a; } }
        public long End { get { return b; } }
        double Usable { get { return Math.Max(1, ActualWidth - 12); } }
        long At(double x) { return (long)Math.Round(Math.Max(0, Math.Min(1, (x - 6) / Usable)) * total); }
        void Move(long v)
        {
            if (endActive) b = Math.Max(a + TrimWindow.MinLength, Math.Min(total, v)); else a = Math.Max(0, Math.Min(b - TrimWindow.MinLength, v));
            Layout(); var c = Changed; if (c != null) c(endActive);
        }
        public void Set(long start, long end)
        {
            a = Math.Max(0, Math.Min(total - TrimWindow.MinLength, start)); b = Math.Max(a + TrimWindow.MinLength, Math.Min(total, end));
            Layout();
        }
        void Layout()
        {
            double xa = a / (double)total * Usable, xb = b / (double)total * Usable;
            ha.Margin = new Thickness(xa, 0, 0, 0); hb.Margin = new Thickness(xb, 0, 0, 0);
            sel.Margin = new Thickness(xa + 6, 0, 0, 0); sel.Width = Math.Max(0, xb - xa); track.Margin = new Thickness(6, 0, 6, 0);
        }
    }

    // ================================================================ the controller's real host (background work, the Recycle Bin)
    public partial class Controller
    {
        public TrimWindow OpenTrim(string path)
        {
            if (Paths.TestMode && Environment.GetEnvironmentVariable("HALLOW_CAPTURE_TEST_SHOW") != "1") return null;
            if (!Paths.TestMode && Games.FullscreenOn) { Flash("scissors", "The trim window doesn't open over a full-screen game (it would take focus).", 4); return null; }
            VideoInfo info; try { info = Clips.Info(path); } catch (Exception e) { Flash("triangle-exclamation", "Couldn't read the recording: " + e.Message, 5); return null; }
            var w = new TrimWindow(MakeTrimHost(path, info)); w.Show(); w.Activate(); return w;
        }
        public TrimHost MakeTrimHost(string path, VideoInfo info)
        {
            var frames = new FrameWorker(path, ui); int estimateGen = 0; volatile_flag cancel = new volatile_flag();
            // 1.5: the key frames for the quick cut - found once (on a background thread), then kept
            KeyFrameInfo keyCache = null; var keyGate = new object();
            Func<KeyFrameInfo> keysNow = () => { lock (keyGate) { if (keyCache == null) keyCache = QuickCut.KeyFrames(path, null); return keyCache; } };
            Func<KeyFrameInfo, TrimJob, long[]> snapped = (k, job) =>
            {
                long from, to; QuickCut.Snap(k.Keys, k.Duration > 0 ? k.Duration : info.DurationMs * QuickCut.Tick, job.Start * QuickCut.Tick, job.End * QuickCut.Tick, out from, out to);
                return new[] { from, to };
            };
            return new TrimHost
            {
                Name = Path.GetFileName(path), Info = info,
                Frame = (ms, done) => frames.Request(ms, done),
                KeyFrames = done => Background(() =>
                {
                    KeyFrameInfo k = null; try { k = keysNow(); } catch { k = null; }
                    ui.BeginInvoke(new Action(() => done(k)));
                }),
                // Save as: a file picker (never in test mode or --snap); the recording itself is refused when saving
                PickPath = Paths.TestMode || Snap.On ? (Func<TrimJob, string>)null : job =>
                {
                    bool gifOut = job.Gif || info.Ext == "gif"; var ext = gifOut ? "gif" : "mp4";
                    var suggest = Clips.OutPath(path, job.Gif ? (info.Ext == "gif" ? " (export)" : "") : job.Quick ? " (cut)" : " (trimmed)", ext);
                    var d = new Microsoft.Win32.SaveFileDialog { Title = "Save the part as", InitialDirectory = Path.GetDirectoryName(path), FileName = Path.GetFileName(suggest), DefaultExt = "." + ext, AddExtension = true, OverwritePrompt = true, Filter = gifOut ? "GIF animation|*.gif" : "MP4 video|*.mp4" };
                    return d.ShowDialog() == true ? d.FileName : null;
                },
                Estimate = (job, done) =>
                {
                    if (job.Quick)
                    {
                        // the samples are copied as they are: the snapped part's share of the file
                        KeyFrameInfo k; lock (keyGate) k = keyCache;
                        if (k == null) { done("MP4  ·  quick cut"); return; }
                        if (job.Exact && QuickCut.ExactWhyNot(k) == null)
                        {
                            var pl = QuickCut.PlanExact(k, job.Start * QuickCut.Tick, job.End * QuickCut.Tick);   // 1.6
                            done("MP4  ·  quick cut, frame-exact  ·  about " + RecordingCard.Size(QuickCut.Estimate(info.Bytes, k.Duration > 0 ? k.Duration : info.DurationMs * QuickCut.Tick, pl.First, pl.End))); return;
                        }
                        var ft = snapped(k, job);
                        done("MP4  ·  quick cut  ·  about " + RecordingCard.Size(QuickCut.Estimate(info.Bytes, k.Duration > 0 ? k.Duration : info.DurationMs * QuickCut.Tick, ft[0], ft[1]))); return;
                    }
                    if (!job.Gif) { done((info.Ext == "gif" ? "GIF" : "MP4") + "  ·  about " + RecordingCard.Size(Clips.EstimateMp4(info.Bytes, info.DurationMs, job.Start, job.End))); return; }
                    int mine = Interlocked.Increment(ref estimateGen);
                    Background(() =>
                    {
                        string t;
                        try { var n = Clips.EstimateGif(path, job.Start, job.End, job.Fps, job.Width, () => estimateGen != mine); t = "GIF " + job.Width + " × " + Clips.HeightFor(info.W, info.H, job.Width) + "  ·  about " + RecordingCard.Size(n); }
                        catch (OperationCanceledException) { return; }
                        catch (Exception e) { t = "Couldn't work out the size: " + e.Message; }
                        ui.BeginInvoke(new Action(() => { if (estimateGen == mine) done(t); }));
                    });
                },
                Save = (job, progress, done) =>
                {
                    if (!File.Exists(path)) { done(null, "The recording isn't there any more (replaced or moved) - open the new file from the library to trim it again."); return; }
                    cancel.On = false;
                    bool gifOut = job.Gif || info.Ext == "gif"; var ext = gifOut ? "gif" : "mp4";
                    bool quickCut = job.Quick && !gifOut;
                    // 1.5: Save as - anywhere but over the recording itself; a file that's there already (the picker asked) is only replaced
                    // once the new one is complete, so a failed or stopped save never loses it
                    string target = null;
                    if (job.Target != null)
                    {
                        target = job.Target;
                        if (!string.Equals(Path.GetExtension(target), "." + ext, StringComparison.OrdinalIgnoreCase)) target += "." + ext;
                        if (QuickCut.SamePath(target, path)) { done(null, "That's the recording itself - pick another name (the original is never overwritten)."); return; }
                    }
                    var dst = target == null ? Clips.OutPath(path, job.Gif ? (info.Ext == "gif" ? " (export)" : "") : quickCut ? " (cut)" : " (trimmed)", ext)
                        : File.Exists(target) ? Clips.OutPath(target, " (saving)", ext) : target;
                    long lastTick = 0; string cutNote = null;
                    Action<double> prog = p => { var now = Environment.TickCount; if (now - lastTick < 200) return; lastTick = now; ui.BeginInvoke(new Action(() => progress("Saving " + Path.GetFileName(dst) + "... " + (int)(p * 100) + " %"))); };
                    Background(() =>
                    {
                        string file = null, msg;
                        try
                        {
                            if (job.Gif) Clips.Gif(path, dst, job.Start, job.End, job.Fps, job.Width, () => cancel.On, prog);
                            else if (info.Ext == "gif") Clips.Gif(path, dst, job.Start, job.End, 0, info.W, () => cancel.On, prog);
                            else if (quickCut)
                            {
                                var kf = keysNow(); string whyNot = job.Exact ? QuickCut.ExactWhyNot(kf) : null; bool done16 = false;
                                if (job.Exact && whyNot == null)
                                {
                                    // 1.6: frame-exact - only the pictures up to the next key frame are encoded again, the rest copied
                                    var pl = QuickCut.PlanExact(kf, job.Start * QuickCut.Tick, job.End * QuickCut.Tick);
                                    try
                                    {
                                        QuickCut.CopyExact(path, dst, pl, () => cancel.On, prog); done16 = true;
                                        cutNote = " Quick cut " + Clips.Time(pl.First / QuickCut.Tick, true) + " – " + Clips.Time(pl.End / QuickCut.Tick, true) + ", exactly your part" + (pl.Reencode ? " (" + Clips.Time(pl.First / QuickCut.Tick, true) + " – " + Clips.Time(Math.Min(pl.Key, pl.End) / QuickCut.Tick, true) + " re-encoded, the rest copied)." : ", every picture copied.");
                                    }
                                    catch (NotSupportedException ns) { whyNot = ns.Message; }
                                }
                                if (!done16)
                                {
                                    // 1.5: no re-encoding - the samples between the key frames around the part, copied as they are
                                    var ft = snapped(kf, job);
                                    QuickCut.Copy(path, dst, ft[0], ft[1], () => cancel.On, prog);
                                    long fromMs = ft[0] / QuickCut.Tick, toMs = ft[1] / QuickCut.Tick;
                                    cutNote = " Quick cut " + Clips.Time(fromMs, true) + " – " + Clips.Time(toMs, true) + (QuickCut.Snapped(job.Start * QuickCut.Tick, job.End * QuickCut.Tick, ft[0], ft[1]) ? ", snapped to the key frames around your part." : ", exactly your part.")
                                        + (whyNot != null ? " Frame-exact wasn't possible: " + whyNot + "." : "");
                                }
                            }
                            else Clips.Mp4(path, dst, job.Start, job.End, info.W, info.H, Math.Round(info.Fps), 0, true, () => cancel.On, prog);
                            if (target != null && dst != target) { File.Delete(target); File.Move(dst, target); dst = target; }   // over the file the picker said to replace
                            file = dst; msg = "Saved " + Path.GetFileName(dst) + " (" + RecordingCard.Size(new FileInfo(dst).Length) + ")." + (cutNote ?? "");
                        }
                        catch (OperationCanceledException) { msg = "Stopped - nothing was saved."; }
                        catch (Exception e) { msg = "Couldn't save it: " + e.Message; }
                        if (file == null) { try { if (File.Exists(dst)) File.Delete(dst); } catch { } }   // only the half-made file this save started
                        ui.BeginInvoke(new Action(() =>
                        {
                            if (file != null)
                            {
                                LastFile = file;
                                if (job.Replace && !job.Gif)
                                {
                                    Interlocked.Increment(ref estimateGen); frames.Dispose();   // let go of the file first
                                    var err = Recycle(path); msg += err == null ? " The original went to the Recycle Bin." : " The original stays (" + err + ").";
                                }
                            }
                            done(file, msg);
                        }));
                    });
                },
                Cancel = () => cancel.On = true,
                Folder = f => { try { Process.Start("explorer.exe", "/select,\"" + f + "\""); return null; } catch (Exception e) { return e.Message; } },
                Closed = () => { cancel.On = true; Interlocked.Increment(ref estimateGen); frames.Dispose(); },
            };
        }
        class volatile_flag { public volatile bool On; }
        // a below-normal STA thread (WPF's GIF decoder and Media Foundation both work there)
        static void Background(Action work)
        {
            var t = new Thread(() => { try { work(); } catch { } }) { IsBackground = true, Name = "trim", Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
    }

    // the trim window's pictures: one thread keeps the recording open and shows the newest frame asked for (older asks are dropped)
    public class FrameWorker : IDisposable
    {
        readonly string path; readonly Dispatcher ui; readonly object gate = new object(); readonly AutoResetEvent wake = new AutoResetEvent(false);
        long want = -1; Action<BitmapSource> cb; volatile bool stop; Thread t;
        public FrameWorker(string file, Dispatcher dispatcher) { path = file; ui = dispatcher; }
        public void Request(long ms, Action<BitmapSource> done)
        {
            lock (gate) { want = ms; cb = done; }
            if (t == null) { t = new Thread(Loop) { IsBackground = true, Name = "trim-frames", Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
            wake.Set();
        }
        void Loop()
        {
            IVideoSource src = null;
            try
            {
                src = Clips.Open(path); var buf = new byte[src.Width * src.Height * 4]; var keep = new byte[buf.Length];
                while (!stop)
                {
                    wake.WaitOne(); if (stop) break;
                    long ms; Action<BitmapSource> done; lock (gate) { ms = want; done = cb; want = -1; }
                    if (ms < 0 || done == null) continue;
                    src.Seek(ms); bool have = false; long at;
                    while (src.Next(buf, out at)) { if (at > ms + 1 && have) break; Buffer.BlockCopy(buf, 0, keep, 0, buf.Length); have = true; if (at >= ms) break; }
                    if (!have) continue;
                    var b = Img.Shrink(Img.Make(src.Width, src.Height, keep), 1280); if (b.CanFreeze && !b.IsFrozen) b.Freeze();
                    ui.BeginInvoke(new Action(() => done(b)));
                }
            }
            catch { }
            finally { if (src != null) try { src.Dispose(); } catch { } }
        }
        // closes the recording (waits a moment for the frame being read) - the file has to be free before it can go to the Recycle Bin
        public void Dispose() { stop = true; wake.Set(); if (t != null && t != Thread.CurrentThread) t.Join(3000); }
    }
}
