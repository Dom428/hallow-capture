// Hallow Capture - a better screenshot tool and a private clipboard history for Windows 11. Part of the Hallow family:
// single instance in the tray (or in Hallow Hub's one Hallow icon), the family pipe, status.json, theme.json light / dark + accent,
// crash reports on this PC, updates from GitHub that ask first. Hotkeys never clash with Windows; nothing ever steals focus from a
// full-screen game. Clipboard history is encrypted for this Windows user and never leaves this PC.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Hallow Capture")]
[assembly: AssemblyProduct("Hallow Capture")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("Screenshots and a private clipboard history")]
[assembly: AssemblyVersion("1.7.0.0")]
[assembly: AssemblyFileVersion("1.7.0.0")]
// built with csc (no project file): this tells .NET (and WPF) the app targets 4.8, so WPF's per-monitor DPI support is on -
// together with the PerMonitorV2 manifest embedded by build.ps1 (/win32manifest) and HallowCapture.exe.config
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace HallowCapture
{
    public static class Program
    {
        public const string Version = "1.7";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }   // per-monitor v2: real pixels everywhere
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; CaptureSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            var startS = CaptureSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowCapture" + leaf, out created);
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HallowCaptureShow" + leaf);
            if (!created) { showEvent.Set(); return 0; }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(false);
            c.Start(args.Contains("--tray") || Paths.TestMode);
            new Thread(() => { while (showEvent.WaitOne()) app.Dispatcher.BeginInvoke(new Action(() => c.OpenMain())); }) { IsBackground = true }.Start();
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowCapture.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowCapture\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowCapture.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
    }

    public partial class Controller
    {
        public readonly CaptureSettings S;
        public readonly bool SnapMode;
        public IScreenSource Screen;
        public IClipboard Clip;
        public ClipStore Store;
        public ClipHistory History;
        ClipListener listener; HotkeyHost hotkeys; WF.NotifyIcon tray; WF.ContextMenuStrip trayMenu;
        readonly Notice notice = new Notice();
        MainWindow main; CaptureCard card; ClipPopup popup; CaptureOverlay overlay;
        bool exiting, hostedByHub, checkingHost; string lastStatus;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        public bool PrtScOpensSnipping;
        public string LastFile;       // the newest capture file (names only go out over the pipe)

        public Controller(bool snap)
        {
            SnapMode = snap;
            S = snap ? new CaptureSettings() : CaptureSettings.Load(); S.Fix();
            if (!snap) Ocr.Chosen = S.OcrLanguage;   // 1.7
            Screen = Paths.TestMode || snap ? (IScreenSource)new SyntheticScreen() : new RealScreen();
            Clip = Paths.TestMode || snap ? (IClipboard)new MemoryClipboard() : new WinClipboard();
            Store = new ClipStore(snap ? Path.Combine(Path.GetTempPath(), "HallowCaptureSnapNeverWritten") : Paths.HistoryDir, null);
            ApplyLimits();
            History = new ClipHistory(Clip, Store, Paths.TestMode || snap ? null : new WinPaste()) { Paused = () => S.HistoryPaused, Enabled = () => S.HistoryOn, Excluded = () => S.HistoryExclude };
            PrtScOpensSnipping = Hotkeys.PrintScreenOpensSnipping();
        }
        void ApplyLimits() { Store.MaxItems = S.MaxItems; Store.MaxDays = S.MaxDays; Store.ForgetSecrets = S.ForgetSecrets; }

        public void Start(bool hidden)
        {
            if (Paths.TestMode) Notice.Log = msg => { try { File.AppendAllText(Path.Combine(Paths.Dir, "notice.log"), DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); } catch { } };
            try { Store.Load(); } catch { }
            ClipHistory.CleanPasteFolder(Paths.PasteDir, DateTime.UtcNow);
            Discord.Clean(Discord.OutDir, DateTime.UtcNow);
            History.Changed += () => WriteStatus(false);
            if (!Paths.TestMode)
            {
                listener = new ClipListener(); listener.Changed += () => { try { History.OnClipboardChanged(); } catch { } };
                SetupTray();
            }
            hotkeys = new HotkeyHost(); hotkeys.Pressed += OnHotkey; ApplyHotkeys();
            Family.Serve("Capture", Command);
            // the minute for codes / passwords, and the age limit
            var tidy = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) }; tidy.Tick += (s, e) => { try { History.Tidy(); } catch { } }; tidy.Start();
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            if (!Paths.TestMode) { var host = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; host.Tick += (s, e) => CheckTrayHost(); host.Start(); CheckTrayHost(); }
            WriteStatus(true);
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
            if (!hidden) OpenMain();
            else if (!Paths.TestMode && !S.TrayHintShown) { S.TrayHintShown = true; S.Save(); Balloon("Hallow Capture", "Running - " + Hotkeys.Effective(S, "region", PrtScOpensSnipping) + " captures a region, " + Hotkeys.Effective(S, "history", PrtScOpensSnipping) + " opens your clipboard history."); }
            ShowCrashNotice();
        }

        // ================================================================ hotkeys
        public Dictionary<string, string> Keys { get { return Hotkeys.All(S, PrtScOpensSnipping); } }
        public List<string> TakenKeys { get { return hotkeys == null ? new List<string>() : hotkeys.Taken; } }
        public void ApplyHotkeys() { if (hotkeys == null) return; PrtScOpensSnipping = Hotkeys.PrintScreenOpensSnipping(); hotkeys.Apply(Keys); WriteStatus(false); }
        public void SuspendHotkeys() { if (hotkeys != null) hotkeys.Clear(); }
        void OnHotkey(string action)
        {
            switch (action)
            {
                case "region": StartCapture("region", 0); break;
                case "window": StartCapture("window", 0); break;
                case "screen": StartCapture("screen", 0); break;
                case "delayed": StartCapture("region", S.Delay); break;
                case "ocr": StartCapture("ocr", 0); break;
                case "color": StartCapture("color", 0); break;
                case "scroll": StartCapture("scroll", 0); break;
                case "record": if (Recording) StopRecording(); else StartCapture("record", 0); break;
                case "history": OpenHistory(Native.GetForegroundWindow()); break;
            }
        }

        // ================================================================ capturing
        // mode: region | window | screen | all | ocr | color | scroll | record. Returns null when it started (or finished), else why not.
        public string StartCapture(string mode, int delay)
        {
            if (overlay != null) return "A capture is already open";
            // 1.5: a scrolling capture scrolls down or right - "scroll" follows the setting, "scroll-down" / "scroll-right" pick one
            if (mode == "scroll-right" || mode == "scroll-down") { scrollAcross = mode == "scroll-right"; mode = "scroll"; }
            else if (mode == "scroll") scrollAcross = S.ScrollDirection == "right";
            if (mode == "record" && Recording) { StopRecording(); return null; }
            if (scrolling && mode == "scroll") return "A scrolling capture is already running";
            if (!Paths.TestMode && (mode == "scroll" || mode == "record") && Games.FullscreenOn)
            {
                Flash("triangle-exclamation", mode == "record" ? "Hallow Capture never records while a full-screen game is in front - Hallow Clips records games." : "Not while a full-screen game is in front - it would lose focus.", 5);
                return "A full-screen game is in front";
            }
            if (delay > 0)
            {
                Flash("stopwatch", "Capturing in " + delay + " seconds...", Math.Min(delay, 2.5));
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(delay) };
                t.Tick += (s, e) => { t.Stop(); notice.Hide(); StartCapture(mode, 0); };
                t.Start(); return null;
            }
            var game = !Paths.TestMode && Games.FullscreenOn;
            if (game && (mode == "region" || mode == "window"))
            {
                // never an overlay over a full-screen game (it would take focus): take that monitor quietly instead
                mode = "screen";
            }
            if (game && (mode == "ocr" || mode == "color")) { Flash("triangle-exclamation", "Not while a full-screen game is in front - it would lose focus.", 4); return "A full-screen game is in front"; }
            if (mode == "screen" || mode == "all")
            {
                var r = mode == "all" ? Screen.Virtual : MonitorUnderCursor().Bounds;
                if (main != null && main.IsVisible && main.IsActive) { main.Hide(); Thread.Sleep(220); }
                BitmapSource b; try { b = Screen.Grab(r); } catch (Exception e) { return "Couldn't capture the screen: " + e.Message; }
                Finish(b, mode, null, game); return null;
            }
            if (Paths.TestMode) return TestModeCapture(mode);
            if (card != null) { try { card.Close(); } catch { } card = null; }
            notice.Hide();
            var om = mode == "window" ? OverlayMode.Window : mode == "ocr" ? OverlayMode.Ocr : mode == "color" ? OverlayMode.Color : mode == "scroll" ? OverlayMode.Scroll : mode == "record" ? OverlayMode.Record : OverlayMode.Region;
            var mainWasOpen = main != null && main.IsVisible;
            if (mainWasOpen) { main.Hide(); Thread.Sleep(220); }
            try
            {
                overlay = new CaptureOverlay(Screen, om, r => { overlay = null; OverlayDone(r); if (mainWasOpen && main != null && r.Cancelled) main.Show(); }) { ScrollRight = scrollAcross };
                overlay.GrabWindow = (h, frame) => { PxRect f; var b = WindowGrab.Capture(h, out f); if (b == null) return null; var m = MonitorAt(f.X + f.W / 2, f.Y + f.H / 2); return Img.RoundCorners(b, WindowGrab.CornerRadius(h, m == null ? 1 : m.Scale)); };
                overlay.Freeze(WindowList.Snapshot()); overlay.Build(); overlay.Show();
            }
            catch (Exception e) { overlay = null; Flash("triangle-exclamation", "Couldn't start the capture: " + e.Message, 5); return e.Message; }
            return null;
        }
        // test mode: no overlay on the screen - a fixed part of the made-up screen instead
        string TestModeCapture(string mode)
        {
            var v = Screen.Virtual; var full = Screen.Grab(v);
            if (mode == "scroll") { StartScroll(new FakeScrollPage(420, 300, 1800, 36, 24) { Horizontal = scrollAcross }, "test page"); return null; }
            if (mode == "record") return StartRecording(new PxRect(v.W / 4, v.H / 4, v.W / 2, v.H / 2));
            if (mode == "color") { var c = Img.Hex(Img.PixelAt(full, v.W / 4, v.H / 4)); Clip.SetText(c); Flash("droplet", "Copied " + c, 2); return null; }
            var r = mode == "window" ? new PxRect((int)(v.W * 0.06), (int)(v.H * 0.12), (int)(v.W * 0.36), (int)(v.H * 0.5)) : new PxRect(v.W / 4, v.H / 4, v.W / 2, v.H / 2);
            OverlayDone(new OverlayResult { Mode = mode == "ocr" ? OverlayMode.Ocr : mode == "window" ? OverlayMode.Window : OverlayMode.Region, Image = Img.Crop(full, r), Rect = r });
            return null;
        }
        MonitorInfo MonitorUnderCursor()
        {
            var mons = Screen.Monitors(); var c = Screen.Real ? Native.CursorRect() : new PxRect(10, 10, 1, 1);
            return mons.FirstOrDefault(m => m.Bounds.Contains(c.X, c.Y)) ?? mons.FirstOrDefault(m => m.Primary) ?? mons.First();
        }
        MonitorInfo MonitorAt(int x, int y) { return Screen.Monitors().FirstOrDefault(m => m.Bounds.Contains(x, y)); }

        void OverlayDone(OverlayResult r)
        {
            if (r.CopiedColor != null) { CopyText(r.CopiedColor); Flash("droplet", "Copied " + r.CopiedColor, 2.5); return; }
            if (r.Cancelled) return;
            if (r.Mode == OverlayMode.Color) { CopyText(r.Color); Flash("droplet", "Copied " + r.Color, 2.5); return; }
            if (r.Mode == OverlayMode.Record)
            {
                // a moment for the overlay to be gone from the screen (Windows fades closing windows), then start
                var rect = r.Rect; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                t.Tick += (s, e) => { t.Stop(); var err = StartRecording(rect); if (err != null) Flash("triangle-exclamation", err, 5); };
                t.Start(); return;
            }
            if (r.Mode == OverlayMode.Scroll)
            {
                if (scrollAcross ? (r.Rect.W < 60 || r.Rect.H < 40) : (r.Rect.W < 40 || r.Rect.H < 60)) { Flash("triangle-exclamation", "That part is too small to scroll - pick at least " + (scrollAcross ? "60 x 40" : "40 x 60") + " pixels.", 4); return; }
                StartScroll(new WindowScrollTarget(Screen, r.Rect, scrollAcross), null); return;
            }
            if (r.Image == null) return;
            if (r.Mode == OverlayMode.Ocr) { RunOcr(r.Image); return; }
            Finish(r.Image, r.Mode == OverlayMode.Window ? "window" : "region", r.Window, false);
        }

        // ================================================================ scrolling capture
        bool scrolling, scrollAcross;   // 1.5: scrollAcross = this one scrolls right
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        ScrollStopBar scrollBar; volatile bool scrollStop;
        public void StopScroll() { scrollStop = true; }
        void StartScroll(IScrollTarget target, string label)
        {
            scrolling = true; scrollStop = false;
            // 1.4: a clear Stop - a small bar next to the part being scrolled (never in the picture), Esc still works
            var region = target is WindowScrollTarget ? ((WindowScrollTarget)target).Region : (PxRect?)null;
            if (!Paths.TestMode && region.HasValue)
            {
                scrollBar = new ScrollStopBar { OnStop = StopScroll }; scrollBar.Show(); scrollBar.UpdateLayout(); scrollBar.PlaceFor(region.Value);
            }
            else Flash(scrollAcross ? "arrow-right-arrow-left" : "arrows-up-down", "Scrolling and stitching... Esc stops.", 30);
            new Thread(() =>
            {
                BitmapSource img = null; string note = null, err = null;
                try
                {
                    if (!Paths.TestMode) Thread.Sleep(280);   // the overlay is gone from the screen
                    var ses = new ScrollSession(target) { ScrollBack = S.ScrollBack };   // 1.6: the page goes back where it was
                    if (Paths.TestMode) { ses.SettleMs = 0; ses.StopRequested = () => scrollStop; ses.StopNote = "Stopped."; }
                    else ses.StopRequested = () =>
                    {
                        if (scrollStop) { ses.StopNote = "Stopped - everything up to there is kept."; return true; }
                        return (GetAsyncKeyState(0x1B) & 0x8000) != 0 || Games.FullscreenOn;
                    };
                    ses.Progress = h => ui.BeginInvoke(new Action(() => { if (scrollBar != null) scrollBar.SetHeight(h); else Flash(ses.Horizontal ? "arrow-right-arrow-left" : "arrows-up-down", "Scrolling and stitching... " + h.ToString("N0") + " px so far. Esc stops.", 30); }));
                    img = ses.Run(); note = ses.Note; if (img != null) img.Freeze();
                }
                catch (Exception e) { err = e.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    scrolling = false; notice.Hide();
                    if (scrollBar != null) { try { scrollBar.Close(); } catch { } scrollBar = null; }
                    if (err != null || img == null) { Flash("triangle-exclamation", "The scrolling capture didn't work: " + (err ?? "no picture"), 6); return; }
                    Finish(img, "scroll", null, false, note);
                }));
            }) { IsBackground = true, Name = "scroll-capture" }.Start();
        }

        // ================================================================ recording (a region, 30 s / 1 min / 5 min / no limit, MP4 or GIF, MP4 optionally with sound)
        // "MP4 with sound, up to 5 min" - the tray menu and the Capture page's tile
        public string RecordSummary { get { var gif = S.RecordFormat == "gif"; return (gif ? "GIF" : "MP4") + (!gif && S.RecordSound ? " with sound" : "") + ", " + (S.RecordLimit > 0 ? "up to " + CaptureSettings.LimitText(S.RecordLimit) : "no limit"); } }
        Recorder rec; RecordBar recBar; RecordFrame recFrame; DispatcherTimer recTick; RegionGrabber recGrab;
        public bool Recording { get { return rec != null; } }
        public string LastRecording;
        public readonly ManualResetEvent RecordingIdle = new ManualResetEvent(true);
        public string StartRecording(PxRect r)
        {
            if (rec != null) return "Already recording";
            if (!Paths.TestMode && Games.FullscreenOn) return "Hallow Capture never records while a full-screen game is in front.";
            int w, h, k; Recorder.FrameSize(r, out w, out h, out k);
            if (w < 16 || h < 16) return "That region is too small to record.";
            string fmt = S.RecordFormat, fallback = null;
            if (fmt == "mp4" && !MF.Mp4Available(Paths.Dir))
            { fmt = "gif"; fallback = "This is a GIF - this PC can't make MP4 videos (on Windows \"N\" editions, add the Media Feature Pack). Details: Media Foundation's H.264 encoder is missing."; }
            var path = Naming.Unique("Recording", S.SaveFolderRoot, DateTime.Now, fmt, File.Exists);
            try { Directory.CreateDirectory(Path.GetDirectoryName(path)); using (new FileStream(path, FileMode.CreateNew)) { } File.Delete(path); }   // can we write there? (Controlled folder access)
            catch (Exception e) { return Naming.SaveError(path, e); }
            // 1.4: sound (MP4 only): the devices are opened now, so a missing one is known before the recording starts
            AudioCapture audio = null; string soundNote = null;
            if (S.RecordSound && fmt == "mp4")
            {
                var wanted = new List<IAudioSource>(); var notes = new List<string>(); var real = new List<WasapiSource>();
                if (Paths.TestMode || !Screen.Real) { if (TestAudio != null) wanted.AddRange(TestAudio()); else { if (S.RecordSystemSound) wanted.Add(new ToneSource(440, 0.2)); if (S.RecordMic) wanted.Add(new ToneSource(660, 0.1)); } }   // test mode: a made-up tone, never a device
                else
                {
                    // 1.5: the picked devices (by id) while they're connected, else Windows' default
                    string n1 = null, n2 = null;
                    if (S.RecordSystemSound)
                    {
                        var id = S.RecordSpeakerId == null ? null : AudioDevices.Resolve(S.RecordSpeakerId, S.RecordSpeakerName, AudioDevices.List(true), true, out n1);
                        if (S.RecordSpeakerId != null && n1 != null) notes.Add(n1);
                        var w1 = new WasapiSource(true, id); real.Add(w1); wanted.Add(w1);
                    }
                    if (S.RecordMic)
                    {
                        var id = S.RecordMicId == null ? null : AudioDevices.Resolve(S.RecordMicId, S.RecordMicName, AudioDevices.List(false), false, out n2);
                        if (S.RecordMicId != null && n2 != null) notes.Add(n2);
                        var w2 = new WasapiSource(false, id); real.Add(w2); wanted.Add(w2);
                    }
                }
                audio = AudioCapture.Open(wanted, 3000);
                foreach (var ws in real) if (ws.Fallback != null) notes.Add(ws.Fallback);
                if (audio.Failed.Count > 0) notes.Add("no " + string.Join(", no ", audio.Failed));
                if (notes.Count > 0) { var t = string.Join("; ", notes) + "."; soundNote = char.ToUpperInvariant(t[0]) + t.Substring(1); }
                if (audio.Count == 0) { audio.Dispose(); audio = null; }
            }
            else if (S.RecordSound) soundNote = "GIF recordings have no sound (pick MP4 for sound).";
            var withSound = audio != null;
            Func<IFrameWriter> writer = () =>
            {
                if (fmt != "mp4") return new GifWriter(new FileStream(path, FileMode.Create), w, h, true);
                if (!withSound) return new Mp4Writer(path, w, h, 30);
                try { return new Mp4Writer(path, w, h, 30, 0, AudioMix.Rate, AudioMix.Channels); }
                catch (Exception e) { soundNote = "Recorded without sound - this PC's sound encoder isn't available. Details: AAC encoder: " + e.Message; try { File.Delete(path); } catch { } return new Mp4Writer(path, w, h, 30); }
            };
            byte[] full = k > 1 ? new byte[r.W * r.H * 4] : null; BitmapSource first = null;
            Action<byte[]> grab;
            if (Paths.TestMode || !Screen.Real)
            {
                // test mode: the made-up screen with a moving square - never the real screen
                var basePx = Img.Pixels(Screen.Grab(new PxRect(r.X, r.Y, w, h))); int n = 0;
                grab = into => { Buffer.BlockCopy(basePx, 0, into, 0, Math.Min(into.Length, basePx.Length)); int x0 = (n++ * 9) % Math.Max(1, w - 40); for (int y = 10; y < 50 && y < h; y++) for (int x = x0; x < x0 + 40; x++) { int i = (y * w + x) * 4; into[i] = 0x2E; into[i + 1] = 0xC4; into[i + 2] = 0xB6; } };
            }
            else
            {
                try { recGrab = new RegionGrabber(new PxRect(r.X, r.Y, k > 1 ? r.W : w, k > 1 ? r.H : h)); }
                catch (Exception e) { try { File.Delete(path); } catch { } if (audio != null) audio.Dispose(); return e.Message; }
                var g = recGrab;
                grab = k == 1 ? (Action<byte[]>)(into => g.Grab(into)) : (into => { g.Grab(full); Recorder.Downscale(full, r.W, r.H, into, w, h, k); });
            }
            var firstHolder = new byte[w * h * 4]; bool haveFirst = false;
            Action<byte[]> grabAndKeep = into => { grab(into); if (!haveFirst) { Buffer.BlockCopy(into, 0, firstHolder, 0, into.Length); haveFirst = true; } };
            var recorder = new Recorder(w, h, fmt == "mp4" ? 30 : 15, grabAndKeep, writer);
            recorder.GameInFront = () => !Paths.TestMode && Games.FullscreenOn;
            recorder.MaxMs = S.RecordLimit > 0 ? S.RecordLimit * 1000 : int.MaxValue;   // 1.4: 30 s / 1 min / 5 min / no limit
            recorder.Audio = audio;
            recorder.Finished += x => ui.BeginInvoke(new Action(() => { if (haveFirst) first = Img.Make(w, h, firstHolder); RecordingDone(x, path, first, soundNote == null ? fallback : (fallback == null ? soundNote : fallback + " " + soundNote)); }));
            rec = recorder; RecordingIdle.Reset();
            if (!Paths.TestMode)
            {
                if (card != null) { try { card.Close(); } catch { } card = null; }
                notice.Hide();
                recFrame = new RecordFrame(r); recFrame.Show();
                recBar = new RecordBar(fmt, S.RecordLimit, withSound ? audio.Names : null) { OnStop = StopRecording }; recBar.Show(); recBar.UpdateLayout(); recBar.PlaceFor(r);
                recTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                recTick.Tick += (s, e) => { if (rec != null && recBar != null) recBar.SetTime(rec.ElapsedMs); };
                recTick.Start();
            }
            recorder.Start();
            WriteStatus(false);
            return null;
        }
        public void StopRecording() { if (rec != null) rec.Stop("stopped"); }
        public Func<List<IAudioSource>> TestAudio;   // 1.6 tests: made-up sources in test mode (never a device)
        public string LastCommentError;   // 1.6: why the sound note couldn't go in the file's info (null = it did, or there was none)
        void RecordingDone(Recorder r, string path, BitmapSource first, string fallback)
        {
            rec = null;
            if (recTick != null) { recTick.Stop(); recTick = null; }
            if (recBar != null) { try { recBar.Close(); } catch { } recBar = null; }
            if (recFrame != null) { try { recFrame.Close(); } catch { } recFrame = null; }
            if (recGrab != null) { try { recGrab.Dispose(); } catch { } recGrab = null; }
            long bytes = 0; try { bytes = new FileInfo(path).Length; } catch { }
            if (r.Error != null || bytes == 0)
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
                RecordingIdle.Set(); WriteStatus(false);
                Flash("triangle-exclamation", r.Error ?? "The recording came out empty.", 6); return;
            }
            // 1.6: the sound followed a device switch (or lost a device): said on the card and kept in the file's own info (Comments)
            var moved = r.Audio != null ? AudioCapture.Summary(r.Audio.Switches) : null;
            if (moved != null)
            {
                fallback = fallback == null ? moved : fallback + " " + moved;
                if (path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) LastCommentError = FileComment.Write(path, "Hallow Capture - " + moved);
            }
            S.Count(DateTime.Now); S.Save(); LastFile = path; LastRecording = path;
            RecordingIdle.Set(); WriteStatus(true);
            var why = r.StopReason == "stopped" || r.StopReason == null ? "" : "Stopped by itself: " + r.StopReason + ". ";
            var note = why + (fallback != null ? fallback + " " : "") + "Saved to " + Path.GetFileName(Path.GetDirectoryName(path)) + "\\" + Path.GetFileName(path) + (r.Dropped > 0 ? " (" + r.Dropped + " frames skipped - the PC was busy)" : "");
            if (Paths.TestMode || Games.FullscreenOn) { Flash("video", note, 4); return; }
            var c = new RecordingCard(path, first, r.ElapsedMs, bytes, note);
            c.OnPlay = () => { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception e) { c.Note("Couldn't open it: " + e.Message); } };
            c.OnFolder = () => { try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } };
            c.OnCopy = () => { try { Clip.SetFiles(new List<string> { path }); c.Note("The file is on the clipboard - paste it into a chat or a folder."); } catch { } };
            c.OnDelete = () =>
            {
                var err = Recycle(path); if (err != null) { c.Note("Couldn't delete it: " + err); return; }
                c.Close(); Flash("trash-can", "Moved to the Recycle Bin.", 2.5);
            };
            c.OnDiscord = () => { c.Note("Making a copy for Discord..."); DiscordVideo(path, msg => c.Note(msg)); };
            c.OnCopyPath = () => { CopyText(Naming.QuotedPath(path)); c.Note("Copied the path of " + Path.GetFileName(path) + "."); };   // 1.4
            c.OnTrim = () => { c.Close(); OpenTrim(path); };
            c.ShowAt(SystemParameters.WorkArea);
        }

        public void Finish(BitmapSource img, string how, WinInfo win, bool game) { Finish(img, how, win, game, null); }
        public void Finish(BitmapSource img, string how, WinInfo win, bool game, string extraNote)
        {
            if (img == null) { Flash("triangle-exclamation", "Windows gave no picture.", 4); return; }
            bool black = Img.DarkShare(img) > 0.995 || (game && Games.Exclusive);
            if (black && (game || Games.FullscreenOn)) { Flash("triangle-exclamation", Games.BlackNote, 8); if (Img.DarkShare(img) > 0.995) return; }
            S.Count(DateTime.Now); S.Save();
            string note; string file = null;
            if (S.AutoCopy) CopyImage(img);
            if (S.AutoSave)
            {
                var path = Naming.Unique(S.SaveFolderRoot, DateTime.Now, S.Format, File.Exists);
                var err = SaveImage(img, path);
                if (err == null) { file = path; LastFile = path; }
                note = err ?? ((S.AutoCopy ? "Copied and saved to " : "Saved to ") + Path.GetFileName(Path.GetDirectoryName(path)) + "\\" + Path.GetFileName(path));
                if (err != null) Flash("triangle-exclamation", err, 10);
            }
            else note = S.AutoCopy ? "Copied to the clipboard." : "Not saved yet.";
            WriteStatus(true);
            if (black) note = Games.BlackNote;
            if (extraNote != null) { note = extraNote + " " + note; Flash("arrows-up-down", extraNote, 6); }
            if (game || !S.ShowCard || Paths.TestMode) { if (game) Flash("camera", note, 3); return; }
            ShowCard(img, file, note);
        }
        public string SaveImage(BitmapSource img, string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var fmt = path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ? "jpg" : path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) && Img.WebPAvailable ? "webp" : "png";
                var tmp = path + ".part"; File.WriteAllBytes(tmp, Img.Encode(img, fmt, S.JpgQuality));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                return null;
            }
            catch (Exception e) { try { if (File.Exists(path + ".part")) File.Delete(path + ".part"); } catch { } return Naming.SaveError(path, e); }
        }
        // 1.4 "Copy path": the capture's file path in quotes on the clipboard (an unsaved capture is saved to the captures folder first).
        // Returns the file, or null (then it says why).
        public string CopyPath(BitmapSource img, string file)
        {
            if (file == null || !File.Exists(file))
            {
                var path = Naming.Unique(S.SaveFolderRoot, DateTime.Now, S.Format, File.Exists); var err = SaveImage(img, path);
                if (err != null) { Flash("triangle-exclamation", err, 6); return null; }
                file = path; LastFile = path;
            }
            CopyText(Naming.QuotedPath(file));
            return file;
        }
        public void CopyImage(BitmapSource img) { try { Clip.SetImage(Img.Encode(img, "png", 90), img.PixelWidth, img.PixelHeight); } catch { } }
        public void CopyText(string t) { try { Clip.SetText(t); } catch { } }

        void ShowCard(BitmapSource img, string file, string note)
        {
            if (card != null) { try { card.Close(); } catch { } }
            var c = new CaptureCard(img, file, note, HallowPaint.Find() != null); card = c;
            c.Closed += (s, e) => { if (card == c) card = null; };
            c.OnCopy = () => { CopyImage(c.Picture); c.Note("Copied to the clipboard."); };
            c.OnSave = () =>
            {
                // 1.4: always "Save as" - an unsaved capture starts in your captures folder with its usual name
                var suggested = c.File ?? Naming.Unique(S.SaveFolderRoot, DateTime.Now, S.Format, File.Exists);
                var dir = Path.GetDirectoryName(suggested); try { Directory.CreateDirectory(dir); } catch { }
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = Naming.SaveFilter, FileName = Path.GetFileName(suggested), InitialDirectory = dir, FilterIndex = suggested.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? 2 : 1 };
                if (dlg.ShowDialog() != true) return;
                var err = SaveImage(c.Picture, dlg.FileName);
                if (err != null) { c.Note(err); return; }
                LastFile = dlg.FileName;
                if (c.File == null) { c.File = dlg.FileName; c.Note("Saved as " + Path.GetFileName(dlg.FileName)); } else c.Note("Saved a copy as " + Path.GetFileName(dlg.FileName));
            };
            c.OnCopyPath = () => { var p = CopyPath(c.Picture, c.File); if (p == null) return; c.File = p; c.Note("Copied the path of " + Path.GetFileName(p) + "."); };
            c.OnEdit = () => { c.Close(); OpenEditor(c.Picture, c.File); };
            c.OnPin = () => { c.Close(); OpenPin(c.Picture); };
            c.OnOcr = () => { c.Note("Reading the text..."); RunOcr(c.Picture); };
            c.OnDiscord = () => { c.Note("Making a JPG for Discord..."); DiscordImage(c.Picture, c.File, msg => c.Note(msg)); };
            c.OnPaint = () =>
            {
                if (c.File == null) { var path = Naming.Unique(S.SaveFolderRoot, DateTime.Now, "png", File.Exists); var err = SaveImage(c.Picture, path); if (err != null) { c.Note(err); return; } c.File = path; LastFile = path; }
                var e2 = HallowPaint.Launch(c.File); if (e2 != null) c.Note(e2); else c.Close();
            };
            c.OnDelete = () =>
            {
                if (c.File != null && File.Exists(c.File))
                {
                    var err = Recycle(c.File); if (err != null) { c.Note("Couldn't delete it: " + err); return; }
                }
                c.Close(); Flash("trash-can", c.File != null ? "Moved to the Recycle Bin." : "Thrown away.", 2.5);
            };
            c.ShowAt(SystemParameters.WorkArea);
        }
        public void OpenEditor(BitmapSource img, string file)
        {
            var ed = new EditorWindow(img, file);
            ed.SaveTo = (b, p) => { var e = SaveImage(b, p); if (e == null) LastFile = p; return e; };
            ed.CopyOut = CopyImage; ed.PinOut = OpenPin;
            ed.OwnWords = () => new List<string>(Words.Items); ed.ReadNote = () => RedactNote;   // 1.7
            ed.NewPath = () => Naming.Unique(S.SaveFolderRoot, DateTime.Now, S.Format, File.Exists);
            ed.Show(); ed.Activate();
        }
        public void OpenPin(BitmapSource img)
        {
            var p = new PinWindow(img) { CopyOut = CopyImage };
            var wa = SystemParameters.WorkArea; p.Left = wa.Left + wa.Width * 0.15; p.Top = wa.Top + wa.Height * 0.15;
            p.Show(); p.Activate();
        }
        public void RunOcr(BitmapSource img)
        {
            Flash("font", "Reading the text...", 6);
            var gone = OcrNote; var tail = gone == null ? "" : " " + gone;   // 1.7: the picked language isn't there any more
            new Thread(() =>
            {
                string text = null, err = null;
                try { text = Ocr.Read(img); } catch (Exception e) { err = e.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    if (err != null) { Flash("triangle-exclamation", "Couldn't read the text: " + err, 6); return; }
                    if (string.IsNullOrWhiteSpace(text)) { Flash("font", "No text found in that part." + tail, gone == null ? 3 : 6); return; }
                    CopyText(text);
                    var words = text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
                    Flash("font", "Copied the text (" + words + (words == 1 ? " word)" : " words)") + (gone == null ? "" : "." + tail), gone == null ? 3 : 6);
                    if (card != null) card.Note("Copied the text (" + words + (words == 1 ? " word)." : " words).") + tail);
                }));
            }) { IsBackground = true, Name = "ocr" }.Start();
        }

        // ================================================================ clipboard history popup
        public void OpenHistory(IntPtr target)
        {
            if (!S.HistoryOn) { Flash("clipboard", "Clipboard history is off - turn it on in Hallow Capture's settings.", 4); return; }
            if (!Paths.TestMode && Games.FullscreenOn) { Flash("clipboard", "Clipboard history doesn't open over a full-screen game (it would lose focus).", 4); return; }
            if (popup != null) { popup.CloseQuietly(); popup = null; return; }
            if (Paths.TestMode) return;
            var p = new ClipPopup(); popup = p;
            p.Closed += (s, e) => { if (popup == p) popup = null; };
            WirePopup(p);
            p.Paste = (it, plain) => { p.CloseQuietly(); ui.BeginInvoke(new Action(() => { if (!History.Paste(it, plain, target)) Flash("triangle-exclamation", "Couldn't paste that item.", 3); }), DispatcherPriority.Background); };
            p.PasteFile = it => { p.CloseQuietly(); ui.BeginInvoke(new Action(() => { string f = null; try { f = History.PasteAsFile(it, target, Paths.PasteDir, DateTime.Now); } catch { } if (f == null) Flash("triangle-exclamation", "Couldn't paste that picture as a file.", 3); }), DispatcherPriority.Background); };
            Native.POINT c; Native.GetCursorPos(out c);
            p.PlaceNearPx(c.X, c.Y);
            p.Show(); p.Activate();
        }
        // the app a copy came from: its own icon (from its exe), cached
        readonly Dictionary<string, ImageSource> appIcons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        public ImageSource SourceIcon(ClipItem it)
        {
            if (it == null || string.IsNullOrEmpty(it.SourcePath)) return null;
            ImageSource s; if (appIcons.TryGetValue(it.SourcePath, out s)) return s;
            try
            {
                if (File.Exists(it.SourcePath))
                    using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(it.SourcePath))
                    { var b = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); s = b; }
            }
            catch { s = null; }
            appIcons[it.SourcePath] = s; return s;
        }
        public void WirePopup(ClipPopup p)
        {
            p.Groups = q => Store.Groups(q);
            p.SourceIcon = SourceIcon;
            p.Thumb = it => { var png = Store.Image(it); return png == null ? null : Img.Shrink(Img.Decode(png), 320); };
            p.Delete = it => { Store.Delete(it.Id); try { Store.Save(); } catch { } WriteStatus(false); };
            p.TogglePin = it => { Store.Pin(it.Id, !it.Pinned); try { Store.Save(); } catch { } };
            p.Paused = () => S.HistoryPaused; p.SetPaused = on => SetPaused(on);
            p.AskClear = () => AskClear(p);
            p.ExcludeApp = app => ExcludeApp(app);   // 1.6
        }
        public bool AskClear(Window owner)
        {
            var n = Store.Items.Count(i => !i.Pinned);
            if (n == 0) { MessageBox.Show(owner, "There's nothing to clear (pinned items stay until you unpin them).", "Hallow Capture"); return false; }
            if (MessageBox.Show(owner, "Clear " + n + (n == 1 ? " item" : " items") + " from your clipboard history?\n\nPinned items stay. This can't be undone.", "Clear clipboard history", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;
            Store.Clear(); try { Store.Save(); } catch { } WriteStatus(false); return true;
        }
        // 1.6: never keep copies from this app again (the copies already kept stay until they are deleted)
        public bool ExcludeApp(string app)
        {
            var n = ClipPrivacy.AppName(app); if (n == null) return false;
            if (S.HistoryExclude == null) S.HistoryExclude = new List<string>();
            if (S.HistoryExclude.Contains(n) || S.HistoryExclude.Count >= ClipPrivacy.MaxExcluded) return false;
            S.HistoryExclude.Add(n); S.Save(); if (main != null) main.Refresh(); return true;
        }
        public void IncludeApp(string app) { var n = ClipPrivacy.AppName(app); if (n == null || S.HistoryExclude == null) return; S.HistoryExclude.Remove(n); S.Save(); }
        public void SetPaused(bool on) { S.HistoryPaused = on; S.Save(); WriteStatus(false); if (main != null) main.Refresh(); }
        public void SettingsChanged() { S.Save(); ApplyLimits(); try { History.Tidy(); } catch { } WriteStatus(false); }

        // ================================================================ windows
        public void OpenMain()
        {
            if (Paths.TestMode && Environment.GetEnvironmentVariable("HALLOW_CAPTURE_TEST_SHOW") != "1") return;
            if (main == null) { main = new MainWindow(this); main.Closed += (s, e) => main = null; }
            main.Refresh(); main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate();
        }
        void ShowCrashNotice()
        {
            if (Paths.TestMode) return;
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Balloon("Hallow Capture closed unexpectedly last time", "A crash report was saved on this PC (Settings > About > Crash reports). Nothing was sent anywhere.");
        }
        public void Flash(string icon, string msg, double seconds) { notice.Flash(icon, msg, seconds); }

        // ---- light / dark and the accent, followed live
        string lookKey;
        public void ApplyLook(bool force)
        {
            try
            {
                var hex = Accent.Pick(S.UseHallowAccent); var light = Look.Resolve(S.Look, Accent.FilePath); var key = hex + light;
                if (!force && (key == lookKey || (lookKey == null && hex == Accent.Hex && light == Look.IsLight))) { lookKey = key; return; }
                lookKey = key; Accent.Hex = hex; Look.IsLight = light; Program.LoadTheme(Application.Current);
                Look.TitleBars();
                if (main != null) main.Rebuild();
                if (popup != null) { popup.CloseQuietly(); popup = null; }
            }
            catch { }
        }

        // ================================================================ tray / Hallow Hub's one icon
        void SetupTray()
        {
            trayMenu = new WF.ContextMenuStrip();
            trayMenu.Opening += (s, e) => FillTrayMenu();
            tray = new WF.NotifyIcon { Text = "Hallow Capture", ContextMenuStrip = trayMenu, Visible = true };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ui.BeginInvoke(new Action(OpenMain)); };
            FillTrayMenu();
        }
        void FillTrayMenu()
        {
            trayMenu.Items.Clear();
            var k = Keys;
            Func<string, string, Action, WF.ToolStripMenuItem> add = (text, key, a) =>
            {
                var it = new WF.ToolStripMenuItem(text + (string.IsNullOrEmpty(key) ? "" : "   (" + key + ")")); it.Click += (s, e) => ui.BeginInvoke(a, DispatcherPriority.Background); trayMenu.Items.Add(it); return it;
            };
            var open = add("Open Hallow Capture", null, OpenMain); open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Capture a region", k["region"], () => StartCapture("region", 0));
            add("Capture a window", k["window"], () => StartCapture("window", 0));
            add("Capture this screen", k["screen"], () => StartCapture("screen", 0));
            add("Capture all screens", null, () => StartCapture("all", 0));
            var del = new WF.ToolStripMenuItem("Delayed capture");
            foreach (var sec in new[] { 3, 5, 10 }) { var n = sec; var it = new WF.ToolStripMenuItem(n + " seconds"); it.Click += (s, e) => ui.BeginInvoke(new Action(() => StartCapture("region", n)), DispatcherPriority.Background); del.DropDownItems.Add(it); }
            trayMenu.Items.Add(del);
            add("Scrolling capture", k["scroll"], () => StartCapture("scroll", 0));
            if (Recording) add("Stop recording", k["record"], StopRecording);
            else add("Record a region (" + RecordSummary + ")", k["record"], () => StartCapture("record", 0));
            add("Copy text from a region (OCR)", k["ocr"], () => StartCapture("ocr", 0));
            add("Pick a colour", k["color"], () => StartCapture("color", 0));
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Capture library", null, OpenLibrary);
            add("Clipboard history", k["history"], () => OpenHistory(IntPtr.Zero));
            var pause = add("Pause clipboard history", null, () => SetPaused(!S.HistoryPaused)); pause.Checked = S.HistoryPaused;
            add("Open captures folder", null, OpenFolder);
            trayMenu.Items.Add(new WF.ToolStripSeparator());
            add("Quit", null, Quit);
        }
        public void OpenFolder()
        {
            try { var d = Naming.Folder(S.SaveFolderRoot, DateTime.Now); if (!Directory.Exists(d)) d = S.SaveFolderRoot; Directory.CreateDirectory(d); Process.Start("explorer.exe", "\"" + d + "\""); }
            catch (Exception e) { Flash("triangle-exclamation", "Couldn't open the folder: " + e.Message, 4); }
        }
        void CheckTrayHost()
        {
            if (tray == null || checkingHost) return;
            if (!S.UseHallowIcon) { SetHosted(false); return; }
            checkingHost = true;
            new Thread(() =>
            {
                var r = Family.Send("Hub", "tray-host", 1500);
                bool on = r != null && r.StartsWith("ok ") && System.Text.RegularExpressions.Regex.IsMatch(r, "\"on\"\\s*:\\s*true");
                ui.BeginInvoke(new Action(() => { checkingHost = false; SetHosted(on && S.UseHallowIcon); }));
            }) { IsBackground = true }.Start();
        }
        void SetHosted(bool on) { var was = hostedByHub; hostedByHub = on; if (tray != null && !exiting) tray.Visible = !on; if (was != on) WriteStatus(false); }
        void Balloon(string title, string text)
        {
            if (Paths.TestMode) { if (Notice.Log != null) Notice.Log(title + " | " + text); return; }
            if (tray == null) return;
            if (!hostedByHub) { tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); return; }
            new Thread(() =>
            {
                var r = Family.Send("Hub", "notify Capture\t" + title + "\t" + text, 3000);
                if (r == null || !(r == "ok" || r.StartsWith("ok "))) ui.BeginInvoke(new Action(() => { tray.Visible = true; tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); }));
            }) { IsBackground = true }.Start();
        }

        // ================================================================ the family pipe
        bool OnUi(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(8)) == DispatcherOperationStatus.Completed; }
        public string Command(string line)
        {
            var parts = (line ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "error no command";
            var cmd = parts[0].ToLowerInvariant(); var arg = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
            if (cmd == "ping") return "ok " + Family.Json(new Dictionary<string, object> { { "app", "Capture" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUi(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open")
            {
                if (arg == "history") return OnUi(() => OpenHistory(Native.GetForegroundWindow())) ? "ok" : "error busy";
                if (arg == "library") return OnUi(() => OpenLibrary()) ? "ok" : "error busy";
                return OnUi(() => OpenMain()) ? "ok" : "error busy";
            }
            if (cmd == "capture")
            {
                var mode = arg == "" ? "region" : arg == "fullscreen" || arg == "monitor" ? "screen" : arg == "scrolling" ? "scroll" : arg;
                // 1.5: "capture scroll right" / "capture scroll down" (plain "capture scroll" follows the setting)
                if (mode == "scroll" && parts.Length > 2 && (parts[2].ToLowerInvariant() == "right" || parts[2].ToLowerInvariant() == "down")) mode = "scroll-" + parts[2].ToLowerInvariant();
                if (!new[] { "region", "window", "screen", "all", "scroll", "scroll-right", "scroll-down", "record" }.Contains(mode)) return "error use capture region, window, screen, all, scroll [right|down] or record";
                int delay = 0; int di = Array.FindIndex(parts, p => p.ToLowerInvariant() == "delay");
                if (di > 0 && di + 1 < parts.Length && (!int.TryParse(parts[di + 1], out delay) || delay < 0 || delay > 30)) return "error delay is 0 to 30 seconds";
                string err = null, before = null, after = null;
                if (!OnUi(() => { before = LastFile; err = StartCapture(mode, delay); after = LastFile; })) return "error busy";
                if (err != null) return "error " + Family.OneLine(err);
                var reply = new Dictionary<string, object> { { "mode", mode } };
                if ((mode == "screen" || mode == "all") && delay == 0) { reply["saved"] = after != null && after != before; if (after != null && after != before) reply["name"] = Path.GetFileName(after); }
                else reply["started"] = true;
                return "ok " + Family.Json(reply);
            }
            if (cmd == "record")
            {
                // record [start] | stop (waits up to 10 s for the file) | status - replies carry the file's name only, never a path
                if (arg == "" || arg == "start") { string err = null; if (!OnUi(() => err = Recording ? "already recording" : StartCapture("record", 0))) return "error busy"; return err == null ? "ok " + Family.Json(new Dictionary<string, object> { { "started", true } }) : "error " + Family.OneLine(err); }
                if (arg == "stop")
                {
                    bool was = false; if (!OnUi(() => { was = Recording; StopRecording(); })) return "error busy";
                    if (!was) return "error not recording";
                    RecordingIdle.WaitOne(10000); string name = null; OnUi(() => name = LastRecording == null ? null : Path.GetFileName(LastRecording));
                    return "ok " + Family.Json(new Dictionary<string, object> { { "saved", name != null }, { "name", name } });
                }
                if (arg == "status") { bool on = false; OnUi(() => on = Recording); return "ok " + Family.Json(new Dictionary<string, object> { { "recording", on } }); }
                return "error use record, record stop or record status";
            }
            if (cmd == "pause")
            {
                bool on = arg == "" ? !S.HistoryPaused : arg == "on" || arg == "true" || arg == "1";
                if (arg != "" && !new[] { "on", "off", "true", "false", "1", "0" }.Contains(arg)) return "error use pause on or pause off";
                return OnUi(() => SetPaused(on)) ? "ok " + Family.Json(new Dictionary<string, object> { { "paused", on } }) : "error busy";
            }
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? "ok " + Family.Json(new Dictionary<string, object> { { "app", "Capture" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; var id = parts.Length > 1 ? parts[1] : ""; if (!OnUi(() => err = Invoke(id))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public List<object> MenuItems()
        {
            Func<string, string, object, Dictionary<string, object>> it = (id, label, chk) => { var d = new Dictionary<string, object> { { "id", id }, { "label", label } }; if (chk != null) d["checked"] = chk; return d; };
            var hist = it("history", "Clipboard history", null); if (!S.HistoryOn) hist["enabled"] = false;
            return new List<object> {
                it("region", "Capture region", null), it("window", "Capture window", null), it("screen", "Capture screen", null), it("delayed", "Delayed capture (" + S.Delay + " s)", null),
                it("scroll", "Scrolling capture", null), it("record", Recording ? "Stop recording" : "Record a region", null),
                it("ocr", "Copy text (OCR)", null), it("color", "Pick a colour", null), new Dictionary<string, object> { { "id", "-" } },
                it("library", "Capture library", null), hist, it("pause", "Pause clipboard history", S.HistoryPaused), it("folder", "Open captures folder", null), it("settings", "Settings", null) };
        }
        public string Invoke(string id)
        {
            switch (id)
            {
                case "region": case "window": case "screen": case "all": case "ocr": case "color": case "scroll": case "record": return StartCapture(id, 0);
                case "delayed": return StartCapture("region", S.Delay);
                case "history": OpenHistory(IntPtr.Zero); return null;
                case "library": OpenLibrary(); return null;
                case "pause": SetPaused(!S.HistoryPaused); return null;
                case "folder": OpenFolder(); return null;
                case "settings": OpenMain(); return null;
            }
            return "unknown item";
        }

        // ---- status.json: counts and settings only. Never clipboard content, never a capture's path (only the save folder).
        public string StatusJson()
        {
            return Family.Json(new Dictionary<string, object> {
                { "app", "Capture" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "capturesToday", S.Today(DateTime.Now) }, { "historyCount", Store.Items.Count }, { "pinnedCount", Store.Items.Count(i => i.Pinned) },
                { "historyOn", S.HistoryOn }, { "paused", S.HistoryPaused }, { "hotkeys", Keys }, { "hotkeysTaken", new List<string>(TakenKeys) },
                { "saveFolder", S.SaveFolderRoot }, { "format", S.Format }, { "autoCopy", S.AutoCopy }, { "autoSave", S.AutoSave },
                { "maxItems", S.MaxItems }, { "maxDays", S.MaxDays }, { "trayHosted", hostedByHub }, { "look", Look.IsLight ? "light" : "dark" },
                { "recording", Recording }, { "recordFormat", S.RecordFormat }, { "ocrSearch", S.OcrSearch }, { "discordLimitMb", S.DiscordLimitMb },
                { "recordLimit", S.RecordLimit }, { "recordSound", S.RecordSound },   // 1.4: seconds (0 = no limit), sound on - settings only
                { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        DispatcherTimer statusSoon;
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            var key = Store.Items.Count + "|" + S.HistoryPaused + "|" + S.HistoryOn + "|" + S.Today(DateTime.Now) + "|" + string.Join(",", Keys.Values) + "|" + string.Join(",", TakenKeys) + "|" + hostedByHub + "|" + S.SaveFolderRoot + "|" + S.Format + S.AutoCopy + S.AutoSave + S.MaxItems + S.MaxDays + Look.IsLight + exiting + Recording + S.RecordFormat + S.OcrSearch + S.DiscordLimitMb + S.RecordLimit + S.RecordSound;
            if (!force && key == lastStatus) return; lastStatus = key;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            statusSoon.Stop(); statusSoon.Start();
        }

        // ================================================================ updates
        GhRelease pending;
        public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode) return;
            if (manual) UpdateText = "Checking the update server for a newer Hallow Capture...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach the update server - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Capture v" + Updater.Ver(r.Version) + " is available."; if (!manual) Balloon("Hallow Capture", UpdateText + " Open it to update."); }
                    if (main != null) main.Refresh();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (MessageBox.Show(owner, "Install Hallow Capture v" + Updater.Ver(pending.Version) + " now?\n\nIt downloads from Hallow's release page, checks the file, and reopens by itself. Your settings and clipboard history are kept.", "Update Hallow Capture", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var r = pending; UpdateText = "Updating...";
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Capture reopens by itself."; if (main != null) main.Refresh(); })); }) { IsBackground = true }.Start();
        }

        public void Quit()
        {
            if (exiting) return; exiting = true;
            if (rec != null) { var r = rec; r.Stop("Hallow Capture closed"); r.Wait(8000); }   // the recording is finished and saved first
            try { WriteStatusNow(); } catch { }
            Family.Stopping = true;
            if (hotkeys != null) hotkeys.Dispose();
            if (listener != null) listener.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            StopLibraryWork();
            foreach (Window w in Application.Current.Windows.Cast<Window>().ToList()) try { w.Close(); } catch { }
            Application.Current.Shutdown();
        }
        void WriteStatusNow() { Family.WriteStatus(StatusJson()); }
    }
}
