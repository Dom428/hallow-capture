// Hallow Capture - "--snap <folder>": every window drawn to PNGs in dark and light, from made-up data only (a synthetic desktop,
// made-up clipboard items). Nothing is saved, no hotkey, tray, clipboard or pipe is touched, the real screen is never read.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            Hotkeys.PrintScreenOpensSnipping = () => true;
            OcrLanguages.Source = SnapLanguages; OcrLanguages.DefaultSource = () => SnapLanguages()[0];   // 1.7: made-up OCR languages, never this PC's
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                var c = new Controller(true);
                SeedHistory(c);
                var desk = new SyntheticScreen(1280, 720);
                var pic = desk.Grab(new PxRect(60, 70, 520, 340));

                // 1.3: every page of the main window (a made-up folder - never this PC's real path), and the narrowest window
                c.S.SaveRoot = @"C:\Users\you\Hallow Captures";
                var mw = new MainWindow(c); mw.Refresh();
                foreach (var p in MainWindow.Pages)
                {
                    mw.Page = p; mw.FitTo(860);
                    Snap.Save(mw, Path.Combine(dir, "main" + (p == "capture" ? "" : "-" + p) + "-" + look + ".png"), 860, 0);
                }
                mw.Page = "capture"; mw.FitTo(640); Snap.Save(mw, Path.Combine(dir, "main-narrow-" + look + ".png"), 640, 0);
                mw.Page = "screenshots"; mw.FitTo(640); Snap.Save(mw, Path.Combine(dir, "main-narrow-screenshots-" + look + ".png"), 640, 0);
                mw.Page = "settings"; mw.FitTo(640); Snap.Save(mw, Path.Combine(dir, "main-narrow-settings-" + look + ".png"), 640, 0);   // 1.4.1: About's "What powers" list
                mw.CloseForReal();

                var card = new CaptureCard(pic, @"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-27 14-03-05.png", "Copied and saved to 2026-11\\Capture 2026-11-27 14-03-05.png");
                Snap.Save(card, Path.Combine(dir, "card-" + look + ".png"), CardSnapW, 0); card.Close();

                foreach (var tool in EditorWindow.Tools)   // 1.4: also the highlight box and the text label
                {
                    var ed = new EditorWindow(desk.Grab(new PxRect(40, 50, 900, 560)), null);
                    Demo(ed, tool);
                    Snap.Save(ed, Path.Combine(dir, "editor-" + tool + "-" + look + ".png"), 1100, 720); ed.Close();
                }

                // 1.1: quick redact preview, a long (scrolling) capture in the card and the editor, the recording bar and card
                var red = new EditorWindow(RedactPicture(), null);
                red.ShowRedact(RedactBoxes());
                Snap.Save(red, Path.Combine(dir, "editor-redact-" + look + ".png"), 1100, 720); red.Close();
                var page = new FakeScrollPage(420, 300, 1500, 36, 24); var ses = new ScrollSession(page) { SettleMs = 0 }; var longPic = ses.Run();
                var lc = new CaptureCard(longPic, @"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-28 10-12-40.png", "Copied and saved to 2026-11\\Capture 2026-11-28 10-12-40.png");
                Snap.Save(lc, Path.Combine(dir, "card-scroll-" + look + ".png"), CardSnapW, 0); lc.Close();
                var le = new EditorWindow(longPic, null); Snap.Save(le, Path.Combine(dir, "editor-long-" + look + ".png"), 1100, 720); le.Close();
                var bar = new RecordBar("mp4"); bar.SetTime(12400); Snap.Save(bar, Path.Combine(dir, "record-bar-" + look + ".png"), 330, 0); bar.Close();
                var rc = new RecordingCard(@"C:\Users\you\Hallow Captures\2026-11\Recording 2026-11-28 10-20-03.mp4", desk.Grab(new PxRect(300, 120, 640, 360)), 12400, 3480000, "Saved to 2026-11\\Recording 2026-11-28 10-20-03.mp4");
                Snap.Save(rc, Path.Combine(dir, "record-card-" + look + ".png"), CardSnapW, 0); rc.Close();
                Snaps14(dir, look, desk);
                Snaps15(dir, look, desk, c);
                Snaps16(dir, look, desk, c);
                Snaps17(dir, look, c);

                // 1.2: the card with Edit in Hallow Paint (Paint made to look installed - nothing is started), and the library
                HallowPaint.ExeOverride = @"C:\Users\you\AppData\Local\Programs\Hallow Paint\HallowPaint.exe"; HallowPaint.Exists = p => true;
                var pc = new CaptureCard(pic, @"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-27 14-03-05.png", "Ready for Discord - paste it into the chat (Ctrl+V). JPG, 412 KB.", HallowPaint.Find() != null);
                Snap.Save(pc, Path.Combine(dir, "card-paint-" + look + ".png"), CardSnapW, 0); pc.Close();
                var lw = new LibraryWindow(SnapLibrary(desk));
                Snap.Save(lw, Path.Combine(dir, "library-" + look + ".png"), 1060, 720);
                lw.Query = "season 4"; lw.SetMessage("Ready for Discord - paste it into the chat (Ctrl+V). Re-encoded to 9.1 MB MP4, 1280 x 720.");
                Snap.Save(lw, Path.Combine(dir, "library-search-" + look + ".png"), 1060, 720);
                lw.Query = ""; lw.Kind = "recordings";
                Snap.Save(lw, Path.Combine(dir, "library-recordings-" + look + ".png"), 1060, 720);
                lw.Select(snapItems.First(i => i.Video)); Snap.Save(lw, Path.Combine(dir, "library-trim-" + look + ".png"), 1060, 720);   // 1.4: a recording picked - Trim / GIF
                lw.Kind = "all"; lw.FitTo(720); Snap.Save(lw, Path.Combine(dir, "library-narrow-" + look + ".png"), 720, 520); lw.Close();   // 1.3: the narrowest library
                var ne = new EditorWindow(desk.Grab(new PxRect(40, 50, 900, 560)), null); Demo(ne, "arrow"); ne.FitTo(880);
                Snap.Save(ne, Path.Combine(dir, "editor-narrow-" + look + ".png"), 880, 560); ne.Close();   // 1.3: the narrowest editor
                HallowPaint.ExeOverride = null; HallowPaint.Exists = File.Exists;

                foreach (var mode in new[] { OverlayMode.Region, OverlayMode.Window, OverlayMode.Color, OverlayMode.Scroll, OverlayMode.Record })
                {
                    var ov = new CaptureOverlay(desk, mode, null);
                    ov.Freeze(new List<WinInfo> { new WinInfo { Bounds = new PxRect(77, 86, 461, 360), Title = "Notes - Hallow test window" }, new WinInfo { Bounds = new PxRect(704, 216, 435, 324), Title = "Scoreboard" } });
                    ov.Build();
                    if (mode == OverlayMode.Region || mode == OverlayMode.Scroll || mode == OverlayMode.Record) { ov.Dragging = true; ov.Sx = 110; ov.Sy = 120; ov.Cx = 470; ov.Cy = 380; }
                    else if (mode == OverlayMode.Window) { ov.Cx = 300; ov.Cy = 250; ov.Hover = ov.Wins[0]; }
                    else { ov.Cx = 200; ov.Cy = 528; }
                    ov.Refresh();
                    var w0 = ov.Windows[0];
                    Snap.Save(w0, Path.Combine(dir, "overlay-" + mode.ToString().ToLowerInvariant() + "-" + look + ".png"), w0.Mon.Bounds.W, w0.Mon.Bounds.H);
                    foreach (var w in ov.Windows) w.Close();
                }

                var pop = new ClipPopup(); c.WirePopup(pop); pop.Thumb = it => SnapThumb; pop.Now = () => new DateTime(2026, 11, 27, 15, 0, 0, DateTimeKind.Utc);
                pop.SourceIcon = it => FakeAppIcon(it.Source);   // made-up app icons (no exe is read in --snap)
                pop.Fill();
                Snap.Save(pop, Path.Combine(dir, "popup-" + look + ".png"), pop.Width, pop.Height); pop.CloseQuietly();

                var pin = new PinWindow(pic); pin.SetZoom(0.8);
                Snap.Save(pin, Path.Combine(dir, "pin-" + look + ".png"), 0.8 * pic.PixelWidth + 3, 0.8 * pic.PixelHeight + 3); pin.Close();

                var n = new Notice(); n.SetMessage("droplet", "Copied #2EC4B6");
                Snap.Save(n, Path.Combine(dir, "notice-" + look + ".png"), 220, 0); n.Close();
                var n2 = new Notice(); n2.SetMessage("triangle-exclamation", Games.BlackNote);
                Snap.Save(n2, Path.Combine(dir, "notice-game-" + look + ".png"), 440, 0); n2.Close();
            }
            Console.WriteLine("Snapshots in " + dir);
        }
        // made-up clipboard items (memory only - the snapshot controller's store is never saved)
        static void SeedHistory(Controller c)
        {
            var t = new DateTime(2026, 11, 27, 15, 0, 0, DateTimeKind.Utc);
            Func<int, long> ago = m => t.AddMinutes(-m).Ticks;
            c.Store.Items = new List<ClipItem> {
                new ClipItem { Id = "p1", Kind = "text", Text = "Meet at the usual server, 9 pm - bring the new loadouts", Ticks = ago(600), Pinned = true, Source = "discord" },
                new ClipItem { Id = "a1", Kind = "text", Text = "https://example.com/patch-notes/season-4", Ticks = ago(0), Source = "msedge", Copies = 3 },
                new ClipItem { Id = "a2", Kind = "image", W = 520, H = 340, Ticks = ago(3), Source = "hallowcapture" },
                new ClipItem { Id = "a3", Kind = "files", Files = new List<string> { @"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-27 14-03-05.png", @"C:\Users\you\Desktop\notes.txt" }, Ticks = ago(25), Source = "explorer" },
                new ClipItem { Id = "a6", Kind = "text", Text = "https://Example.com/patch-notes/season-4 ", Ticks = ago(40), Source = "chrome" },
                new ClipItem { Id = "a4", Kind = "text", Text = "SELECT name, score FROM players WHERE season = 4 ORDER BY score DESC;", Ticks = ago(80), Source = "code" },
                new ClipItem { Id = "a5", Kind = "text", Text = "Thanks for the carry last night! Same time Friday?", Ticks = ago(200 + 1440), Source = "discord" },
            };
            var desk = new SyntheticScreen(1280, 720); var thumb = desk.Grab(new PxRect(60, 70, 520, 340));
            SnapThumb = Img.Shrink(thumb, 320);   // the picture item's thumbnail comes from the synthetic desktop, not from disk
        }
        public static BitmapSource SnapThumb;

        // a made-up library: two months of captures and recordings, thumbnails cut from the synthetic desktop, a little OCR text
        static List<LibItem> snapItems;
        static LibraryHost SnapLibrary(SyntheticScreen desk)
        {
            var items = new List<LibItem>(); var text = new Dictionary<string, string>(); var thumbs = new Dictionary<string, BitmapSource>(); snapItems = items;
            var rnd = new Random(7);
            Action<string, DateTime, string, long, string> add = (stem, t, ext, bytes, ocr) =>
            {
                var name = stem + " " + t.ToString("yyyy-MM-dd HH-mm-ss") + "." + ext;
                var it = Library.Item(@"C:\Users\you\Hallow Captures\" + t.ToString("yyyy-MM") + "\\" + name, bytes, t); items.Add(it);
                if (ocr != null) text[it.Key] = ocr;
                int x = rnd.Next(0, 760), y = rnd.Next(0, 380), w = rnd.Next(300, 520), h = (int)(w * (rnd.Next(55, 80) / 100.0));
                thumbs[it.Key] = Img.Shrink(desk.Grab(new PxRect(x, y, Math.Min(w, 1280 - x), Math.Min(h, 720 - y))), 320);
            };
            var d = new DateTime(2026, 11, 28, 10, 20, 3);
            add("Recording", d, "mp4", 3480000, null);
            add("Capture", d.AddMinutes(-8), "png", 812000, "Patch notes season 4 - new maps and loadouts");
            add("Capture", d.AddHours(-3), "png", 455000, "Scoreboard  Season 4  Ranked");
            add("Capture", d.AddDays(-1).AddHours(-2), "png", 1290000, "Order confirmation");
            add("Recording", d.AddDays(-1).AddHours(-5), "gif", 7400000, null);
            add("Capture", d.AddDays(-2), "jpg", 310000, null);
            add("Capture", d.AddDays(-3), "png", 640000, "Meet at the usual server, 9 pm - season 4 start");
            add("Capture", d.AddDays(-5), "png", 220000, null);
            add("Capture", d.AddDays(-9), "png", 980000, null);
            add("Capture", d.AddDays(-12), "png", 512000, "Thanks for the carry last night");
            var o = new DateTime(2026, 10, 30, 21, 4, 11);
            add("Capture", o, "png", 700000, "Season 3 final standings"); add("Recording", o.AddDays(-2), "mp4", 18300000, null); add("Capture", o.AddDays(-6), "png", 400000, null);
            return new LibraryHost
            {
                Items = () => items, OcrText = it => { string s; return text.TryGetValue(it.Key, out s) ? s : null; },
                OcrOn = () => true, OcrStatus = () => "On - 7 of 10 pictures read on this PC. Stored encrypted for your Windows account; turning it off deletes it.",
                Thumb = (it, done) => { BitmapSource b; done(thumbs.TryGetValue(it.Key, out b) ? b : null); },
                PaintAvailable = () => true,
                Trim = it => null,   // 1.4 (nothing opens in --snap)
            };
        }

        // a made-up app icon: a rounded square in a colour from the name, with its first letter
        static readonly Dictionary<string, ImageSource> fakeIcons = new Dictionary<string, ImageSource>();
        static ImageSource FakeAppIcon(string app)
        {
            if (string.IsNullOrEmpty(app)) return null;
            ImageSource s; if (fakeIcons.TryGetValue(app, out s)) return s;
            var cols = new[] { Color.FromRgb(0x58, 0x65, 0xF2), Color.FromRgb(0x0E, 0x8E, 0xE9), Color.FromRgb(0xE8, 0x8A, 0x1A), Color.FromRgb(0x2E, 0xC4, 0xB6), Color.FromRgb(0x23, 0x9B, 0x56), Color.FromRgb(0xC4, 0x3E, 0x5C) };
            var c = cols[Math.Abs(app.GetHashCode()) % cols.Length];
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) { dc.DrawRoundedRectangle(new SolidColorBrush(c), null, new Rect(0, 0, 32, 32), 7, 7); var ft = Img.Text(app.Substring(0, 1).ToUpperInvariant(), 19, Brushes.White, true); dc.DrawText(ft, new Point(16 - ft.Width / 2, 16 - ft.Height / 2)); }
            var rtb = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); rtb.Freeze();
            fakeIcons[app] = rtb; return rtb;
        }
        // a made-up picture with an e-mail address, a phone number and an order number on it (for the quick redact snapshot)
        static readonly string[] redactLines = { "Order confirmation", "Customer: anna.berg@example.com", "Phone: +46 70 123 45 67", "Order no. 4471 2093 8812", "Delivered 2026-11-28 at 14:30" };
        static BitmapSource RedactPicture() { return RedactPicture(redactLines); }
        static BitmapSource RedactPicture(string[] redactLines)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF4, 0xF2, 0xF8)), null, new Rect(0, 0, 900, 520));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x6B, 0x4F, 0xBF)), null, new Rect(0, 0, 900, 64));
                dc.DrawText(Img.Text("Hallow Shop", 24, Brushes.White, true), new Point(30, 16));
                for (int i = 0; i < redactLines.Length; i++) dc.DrawText(Img.Text(redactLines[i], i == 0 ? 26 : 22, new SolidColorBrush(Color.FromRgb(0x22, 0x1C, 0x2C)), i == 0), new Point(40, 100 + i * 70));
            }
            var rtb = new RenderTargetBitmap(900, 520, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); return Img.Normalize(rtb, true);
        }
        // where those words are (measured the same way they were drawn), run through the real matcher
        static List<RedactHit> RedactBoxes()
        {
            var hits = RedactBoxes(redactLines, null);
            if (hits.Count > 2) hits[2].On = false;   // one switched off, to show both looks
            return hits;
        }
        static List<RedactHit> RedactBoxes(string[] redactLines, List<string> own)
        {
            var lines = new List<OcrLineBox>();
            for (int i = 1; i < redactLines.Length; i++)
            {
                var l = new OcrLineBox(); double x = 40, y = 100 + i * 70;
                foreach (var w in redactLines[i].Split(' '))
                {
                    var ft = Img.Text(w, 22, Brushes.Black, false); var sp = Img.Text(" ", 22, Brushes.Black, false);
                    l.Words.Add(new OcrWordBox { Text = w, Box = new Rect(x, y + 4, ft.WidthIncludingTrailingWhitespace, ft.Height - 8) }); x += ft.WidthIncludingTrailingWhitespace + sp.WidthIncludingTrailingWhitespace;
                }
                lines.Add(l);
            }
            return Redactor.Find(lines, own, 900, 520);
        }

        static void Demo(EditorWindow ed, string tool)
        {
            var d = ed.Doc;
            // a little of everything already on the picture, then this tool's own mark on top
            d.Add(new Annot { Kind = "rect", Color = EditorWindow.Colours[0], X1 = 40, Y1 = 40, X2 = 380, Y2 = 300 });
            d.Add(new Annot { Kind = "step", Color = EditorWindow.Colours[0], X1 = 40, Y1 = 40, Number = 1 });
            ed.SetTool(tool);
            switch (tool)
            {
                case "crop": ed.ShowPreview(new Point(20, 20), new Point(620, 420)); break;
                case "arrow": ed.Commit("arrow", new Point(720, 440), new Point(420, 240), null); break;
                case "rect": ed.Commit("rect", new Point(500, 180), new Point(820, 420), null); break;
                case "highlight": ed.Commit("highlight", new Point(60, 110), new Point(330, 110), new List<Point> { new Point(60, 110), new Point(150, 112), new Point(240, 109), new Point(330, 111) }); break;
                case "text": d.Add(new Annot { Kind = "text", Color = EditorWindow.Colours[1], X1 = 620, Y1 = 110, Text = "Look here!" }); ed.StartText(new Point(170, 400), "Typing a note"); break;
                case "step": d.Add(new Annot { Kind = "step", Color = EditorWindow.Colours[0], X1 = 560, Y1 = 260, Number = d.NextStep }); d.Add(new Annot { Kind = "step", Color = EditorWindow.Colours[0], X1 = 760, Y1 = 330, Number = 3 }); break;
                case "blur": ed.Commit("blur", new Point(40, 40), new Point(420, 220), null); break;
                case "pixelate": ed.Commit("pixelate", new Point(40, 40), new Point(420, 220), null); break;
                case "box": ed.Commit("box", new Point(480, 200), new Point(840, 300), null); ed.ShowPreview(new Point(90, 330), new Point(360, 380)); break;
                case "label": d.Add(new Annot { Kind = "label", Color = EditorWindow.Colours[3], X1 = 560, Y1 = 120, Text = "Click Save first" }); d.Add(new Annot { Kind = "label", Color = EditorWindow.Colours[1], X1 = 560, Y1 = 230, Text = "2  Then Share" }); ed.StartText(new Point(170, 400), "Typing a label"); break;
            }
        }

        // ---- 1.5: the trim window's quick cut (snapped to made-up key frames every 2 s), Save as, the sound device pickers (made-up
        // devices - Windows is never asked in --snap), one with a picked microphone that isn't plugged in, and a wide scrolling capture's card
        static void Snaps15(string dir, string look, SyntheticScreen desk, Controller c)
        {
            var info = new VideoInfo { W = 1280, H = 720, DurationMs = 42400, Fps = 30, Sound = true, Ext = "mp4", Bytes = 9640000 };
            var keys = MadeKeys(42400);
            Func<TrimHost> host = () => new TrimHost
            {
                Name = "Recording 2026-11-28 10-20-03.mp4", Info = info,
                Frame = (ms, done) => done(desk.Grab(new PxRect(160, 90, 960, 540))),
                Estimate = (job, done) => done(job.Quick ? "MP4  ·  quick cut  ·  about 8.2 MB" : job.Gif ? "GIF 640 × 360  ·  about 3.4 MB" : "MP4  ·  about 8.6 MB"),
                Save = (job, p, done) => done(null, ""), Folder = f => null,
                KeyFrames = done => done(keys), PickPath = job => null,
            };
            var tq = new TrimWindow(host()); tq.SetRange(3200, 41000); tq.Quick = true;
            Snap.Save(tq, Path.Combine(dir, "trim-quick-" + look + ".png"), 820, 620); tq.Close();
            var tqd = new TrimWindow(host()); tqd.SetRange(4000, 10000); tqd.Quick = true; tqd.Message = "Saved Recording 2026-11-28 10-20-03 (cut).mp4 (1.4 MB). Quick cut 0:04.0 – 0:10.0, exactly your part.";
            Snap.Save(tqd, Path.Combine(dir, "trim-quick-saved-" + look + ".png"), 820, 620); tqd.Close();
            var tqn = new TrimWindow(host()); tqn.SetRange(3200, 14800); tqn.Quick = true; tqn.FitTo(560);
            Snap.Save(tqn, Path.Combine(dir, "trim-quick-narrow-" + look + ".png"), 560, 460); tqn.Close();

            // the Screenshots page with sound on: the speakers picked, the picked microphone not plugged in
            var s = c.S; s.RecordSystemSound = true; s.RecordMic = true;
            var sp = AudioDevices.Made(true); s.RecordSpeakerId = sp[1].Id; s.RecordSpeakerName = sp[1].Name;
            s.RecordMicId = "{0.0.1.00000000}.{made-up-gone}"; s.RecordMicName = "Microphone (USB Podcast Mic)";
            var mw = new MainWindow(c); mw.Refresh(); mw.Page = "screenshots"; mw.FitTo(860);
            Snap.Save(mw, Path.Combine(dir, "main-screenshots-sound-" + look + ".png"), 860, 0);
            mw.FitTo(640); Snap.Save(mw, Path.Combine(dir, "main-narrow-screenshots-sound-" + look + ".png"), 640, 0);
            mw.CloseForReal();
            s.RecordSystemSound = false; s.RecordMic = false; s.RecordSpeakerId = s.RecordSpeakerName = s.RecordMicId = s.RecordMicName = null;

            // a wide (horizontal) scrolling capture on its card
            var page = new FakeScrollPage(300, 420, 1600, 40, 0) { Horizontal = true }; var ses = new ScrollSession(page) { SettleMs = 0 }; var wide = ses.Run();
            var wc = new CaptureCard(wide, @"C:\Users\you\Hallow Captures\2026-12\Capture 2026-12-22 09-41-17.png", "Copied and saved to 2026-12\\Capture 2026-12-22 09-41-17.png");
            Snap.Save(wc, Path.Combine(dir, "card-wide-" + look + ".png"), CardSnapW, 0); wc.Close();
        }

        // made-up key frame info: a picture every 1/30 s (as Mp4Writer stores them), a key frame every 2 s (1.6: with every picture's time)
        static KeyFrameInfo MadeKeys(long ms)
        {
            var k = new KeyFrameInfo { Duration = ms * QuickCut.Tick, Sound = true };
            for (int i = 0; i * 1000L / 30 < ms; i++) { long t = i * 1000L / 30; k.Frames.Add(t * QuickCut.Tick); if (i % 60 == 0) k.Keys.Add(t * QuickCut.Tick); }
            return k;
        }

        // ---- 1.6: the frame-exact quick cut (and with it off), the Clipboard page's own list of apps, the Screenshots page's other
        // folders and scroll back, the library with another folder (made-up, read only), a recording card whose sound moved
        static void Snaps16(string dir, string look, SyntheticScreen desk, Controller c)
        {
            var info = new VideoInfo { W = 1280, H = 720, DurationMs = 42400, Fps = 30, Sound = true, Ext = "mp4", Bytes = 9640000 };
            var keys = MadeKeys(42400);
            Func<TrimHost> host = () => new TrimHost
            {
                Name = "Recording 2026-12-22 18-02-41.mp4", Info = info,
                Frame = (ms, done) => done(desk.Grab(new PxRect(160, 90, 960, 540))),
                Estimate = (job, done) => done(job.Exact ? "MP4  ·  quick cut, frame-exact  ·  about 8.4 MB" : job.Quick ? "MP4  ·  quick cut  ·  about 8.2 MB" : "MP4  ·  about 8.6 MB"),
                Save = (job, p, done) => done(null, ""), Folder = f => null,
                KeyFrames = done => done(keys), PickPath = job => null,
            };
            var te = new TrimWindow(host()); te.SetRange(3200, 41000); te.Quick = true;
            Snap.Save(te, Path.Combine(dir, "trim-exact-" + look + ".png"), 820, 620); te.Close();
            var ts = new TrimWindow(host()); ts.SetRange(3200, 9000); ts.Quick = true; ts.Message = "Saved Recording 2026-12-22 18-02-41 (cut).mp4 (1.3 MB). Quick cut 0:03.2 – 0:09.0, exactly your part (0:03.2 – 0:04.0 re-encoded, the rest copied).";
            Snap.Save(ts, Path.Combine(dir, "trim-exact-saved-" + look + ".png"), 820, 620); ts.Close();
            var to = new TrimWindow(host()); to.SetRange(3200, 41000); to.Quick = true; to.Exact = false;
            Snap.Save(to, Path.Combine(dir, "trim-exact-off-" + look + ".png"), 820, 620); to.Close();
            var tn = new TrimWindow(host()); tn.SetRange(3200, 14800); tn.Quick = true; tn.FitTo(560);
            Snap.Save(tn, Path.Combine(dir, "trim-exact-narrow-" + look + ".png"), 560, 460); tn.Close();

            // the Clipboard page with two apps of the user's own, and the Screenshots page with two other folders (made-up paths)
            var s = c.S; s.HistoryExclude = new List<string> { "slack", "teams" };
            s.LibraryFolders = new List<string> { @"C:\Users\you\Pictures\Screenshots", @"D:\Old Captures" };
            var mw = new MainWindow(c); mw.Refresh();
            mw.Page = "clipboard"; mw.FitTo(860); Snap.Save(mw, Path.Combine(dir, "main-clipboard-exclude-" + look + ".png"), 860, 0);
            mw.FitTo(640); Snap.Save(mw, Path.Combine(dir, "main-narrow-clipboard-exclude-" + look + ".png"), 640, 0);
            mw.Page = "screenshots"; mw.FitTo(860); Snap.Save(mw, Path.Combine(dir, "main-screenshots-folders-" + look + ".png"), 860, 0);
            mw.FitTo(640); Snap.Save(mw, Path.Combine(dir, "main-narrow-screenshots-folders-" + look + ".png"), 640, 0);
            mw.CloseForReal();
            s.HistoryExclude = new List<string>(); s.LibraryFolders = new List<string>();
            var mw0 = new MainWindow(c); mw0.Refresh(); mw0.Page = "clipboard"; mw0.FitTo(860);
            Snap.Save(mw0, Path.Combine(dir, "main-clipboard-exclude-empty-" + look + ".png"), 860, 0); mw0.CloseForReal();

            // the library with Pictures\Screenshots shown read only
            var lh = SnapLibrary(desk); var baseItems = lh.Items(); var rnd = new Random(16); var extra = new List<LibItem>(); var thumbsOf = lh.Thumb;
            var shotThumbs = new Dictionary<string, BitmapSource>();
            foreach (var t in new[] { new DateTime(2026, 11, 28, 9, 12, 4), new DateTime(2026, 11, 26, 21, 40, 19), new DateTime(2026, 11, 20, 13, 5, 51) })
            {
                var it = Library.Item(@"C:\Users\you\Pictures\Screenshots\Screenshot " + t.ToString("yyyy-MM-dd HHmmss") + ".png", 690000 + rnd.Next(400000), t);
                it.ReadOnly = true; it.Origin = @"Pictures\Screenshots"; it.Month = t.ToString("yyyy-MM"); extra.Add(it);
                int x = rnd.Next(0, 700), y = rnd.Next(0, 340); shotThumbs[it.Key] = Img.Shrink(desk.Grab(new PxRect(x, y, 520, 360)), 320);
            }
            var all = baseItems.Concat(extra).ToList();
            lh.Items = () => all;
            lh.Thumb = (it, done) => { BitmapSource b; if (shotThumbs.TryGetValue(it.Key, out b)) done(b); else thumbsOf(it, done); };
            var lw = new LibraryWindow(lh);
            lw.Select(extra[0]); Snap.Save(lw, Path.Combine(dir, "library-other-" + look + ".png"), 1060, 720);
            lw.Kind = "other"; Snap.Save(lw, Path.Combine(dir, "library-other-only-" + look + ".png"), 1060, 720);
            lw.Kind = "all"; lw.FitTo(720); lw.Select(extra[1]); Snap.Save(lw, Path.Combine(dir, "library-other-narrow-" + look + ".png"), 720, 520); lw.Close();

            // a recording whose sound followed a new default device
            var rc = new RecordingCard(@"C:\Users\you\Hallow Captures\2026-12\Recording 2026-12-22 18-02-41.mp4", desk.Grab(new PxRect(300, 120, 640, 360)), 42400, 9640000,
                "Sound: 0:12 system sound moved to Headset Earphone (USB Audio). Saved to 2026-12\\Recording 2026-12-22 18-02-41.mp4");
            Snap.Save(rc, Path.Combine(dir, "record-card-moved-" + look + ".png"), CardSnapW, 0); rc.Close();
        }

        // ---- 1.7: the OCR language and your own words (made-up languages, words and pictures only)
        static List<OcrLang> SnapLanguages() { return new List<OcrLang> { new OcrLang { Tag = "en-US", Name = "English (United States)" }, new OcrLang { Tag = "de-DE", Name = "German (Germany)" }, new OcrLang { Tag = "sv-SE", Name = "Swedish (Sweden)" } }; }
        static void Snaps17(string dir, string look, Controller c)
        {
            var s = c.S; s.OcrSearch = true; c.SetOcrLanguage("sv-SE", "Swedish (Sweden)");
            for (int i = 0; i < 12; i++) c.OcrIndexStore.Put(Library.Item(@"C:\Users\you\Hallow Captures\2026-12\Capture " + i + ".png", 100, new DateTime(2026, 12, 1)), "made up", "en-US");
            foreach (var w in new[] { "Maddie Fernwhistle", "12 Juniper Lane", "NightOwl_77" }) c.Words.Add(w);
            var mw = new MainWindow(c); mw.Refresh(); mw.Page = "screenshots"; mw.FitTo(860);
            Snap.Save(mw, Path.Combine(dir, "main-reading-" + look + ".png"), 860, 0);
            c.ReadLibraryAgain(); mw.Page = "screenshots"; mw.WordsShown = true; mw.FitTo(640);
            Snap.Save(mw, Path.Combine(dir, "main-narrow-reading-" + look + ".png"), 640, 0);
            c.KeepLibraryText(); c.SetOcrLanguage("fi-FI", "Finnish (Finland)"); mw.Page = "screenshots"; mw.AddWord("ab"); mw.FitTo(860);
            Snap.Save(mw, Path.Combine(dir, "main-reading-gone-" + look + ".png"), 860, 0); mw.CloseForReal();

            var lines = new[] { "Order confirmation", "Customer: Maddie Fernwhistle", "E-mail: maddie@example.com", "Deliver to 12 Juniper Lane, Mapleton", "Player name: xX_NightOwl_77_Xx" };
            var ed = new EditorWindow(RedactPicture(lines), null); ed.ReadNote = () => c.RedactNote;
            ed.ShowRedact(RedactBoxes(lines, c.Words.Items)); Snap.Save(ed, Path.Combine(dir, "editor-own-words-" + look + ".png"), 1100, 720);
            ed.FitTo(880); Snap.Save(ed, Path.Combine(dir, "editor-own-words-narrow-" + look + ".png"), 880, 560); ed.Close();
            var none = new EditorWindow(RedactPicture(new[] { "Nothing private here" }), null); none.ShowRedact(new List<RedactHit>()); none.FitTo(880);
            Snap.Save(none, Path.Combine(dir, "editor-nothing-found-" + look + ".png"), 880, 560); none.Close();
            s.OcrSearch = false; c.SetOcrLanguage(null, null); foreach (var w in c.Words.Items.ToList()) c.Words.Remove(w);
        }

        // ---- 1.4: the wider cards, the recording bar with a length and sound, the scrolling capture's Stop bar, the trim window
        const double CardSnapW = CaptureCard.CardWidth + 48;
        static void Snaps14(string dir, string look, SyntheticScreen desk)
        {
            var b5 = new RecordBar("mp4", 300, "system sound + microphone"); b5.SetTime(83400); Snap.Save(b5, Path.Combine(dir, "record-bar-5min-" + look + ".png"), 470, 0); b5.Close();
            var b0 = new RecordBar("gif", 0, null); b0.SetTime(754000); Snap.Save(b0, Path.Combine(dir, "record-bar-nolimit-" + look + ".png"), 330, 0); b0.Close();
            var sb = new ScrollStopBar(); sb.SetHeight(8640); Snap.Save(sb, Path.Combine(dir, "scroll-stop-" + look + ".png"), 330, 0); sb.Close();
            var info = new VideoInfo { W = 1280, H = 720, DurationMs = 42400, Fps = 30, Sound = true, Ext = "mp4", Bytes = 9640000 };
            Func<TrimHost> host = () => new TrimHost
            {
                Name = "Recording 2026-11-28 10-20-03.mp4", Info = info,
                Frame = (ms, done) => done(desk.Grab(new PxRect(160, 90, 960, 540))),
                Estimate = (job, done) => done(job.Gif ? "GIF " + job.Width + " × " + Clips.HeightFor(info.W, info.H, job.Width) + "  ·  about 3.4 MB" : "MP4  ·  about 8.6 MB"),
                Save = (job, p, done) => done(null, ""),
                Folder = f => null,
            };
            var tv = new TrimWindow(host()); tv.SetRange(3200, 41000);
            Snap.Save(tv, Path.Combine(dir, "trim-" + look + ".png"), 820, 620); tv.Close();
            var tg = new TrimWindow(host()); tg.SetRange(3200, 14800); tg.Gif = true; tg.Message = "Saved Recording 2026-11-28 10-20-03.gif (3.3 MB).";
            Snap.Save(tg, Path.Combine(dir, "trim-gif-" + look + ".png"), 820, 620); tg.Close();
            var tn = new TrimWindow(host()); tn.SetRange(3200, 14800); tn.Gif = true; tn.FitTo(560);
            Snap.Save(tn, Path.Combine(dir, "trim-narrow-" + look + ".png"), 560, 460); tn.Close();
        }
    }
}
