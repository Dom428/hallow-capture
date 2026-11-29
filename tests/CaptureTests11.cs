// Hallow Capture 1.1 tests: scrolling capture stitching, the GIF and MP4 writers, quick redact, history grouping, per-monitor DPI,
// WebP. Same rules as CaptureTests.cs: made-up frames only (never the real screen), never the real clipboard, no hotkeys.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New11()
        {
            Stitching(); GifTest(); Mp4Test(); RecorderLoop(); RedactTest(); HistoryGroups(); PopupTest(); DpiTest(); WebPTest();
        }

        // ---------------- the recording loop on made-up frames (never the real screen)
        static void RecorderLoop()
        {
            var ms = new MemoryStream(); GifWriter gw = null; int n = 0;
            var r = new Recorder(160, 96, 15, into => { Buffer.BlockCopy(Frame(160, 96, (n++ / 2) % 6), 0, into, 0, into.Length); }, () => gw = new GifWriter(ms, 160, 96, false));
            Recorder done = null; r.Finished += x => done = x;
            r.Start(); System.Threading.Thread.Sleep(700); r.Stop("stopped"); Ok(r.Wait(5000) && done == r && r.Error == null, "recorder: stops and finishes on its own threads");
            var dec = new GifBitmapDecoder(new MemoryStream(ms.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Ok(r.Grabbed >= 6 && dec.Frames.Count >= 3, "recorder: about 15 frames a second went into the GIF (" + r.Grabbed + " grabbed, " + dec.Frames.Count + " written)");
            var r2 = new Recorder(64, 64, 15, into => { }, () => new GifWriter(new MemoryStream(), 64, 64, true)) { MaxMs = 300 };
            r2.Start(); Ok(r2.Wait(5000) && r2.StopReason != null && r2.StopReason.Contains("limit"), "recorder: stops by itself at the time limit");   // 1.4: the limit is 30 s / 1 min / 5 min, so the reason names it
            bool game = false; var r3 = new Recorder(64, 64, 15, into => { }, () => new GifWriter(new MemoryStream(), 64, 64, true)) { GameInFront = () => game };
            r3.Start(); System.Threading.Thread.Sleep(150); game = true;
            Ok(r3.Wait(5000) && r3.StopReason != null && r3.StopReason.Contains("game"), "recorder: stops at once when a full-screen game comes to the front");
            int w, h, k; Recorder.FrameSize(new PxRect(0, 0, 5121, 1441), out w, out h, out k);
            Ok(k == 2 && w == 2560 && h == 720 && w % 2 == 0, "recorder: odd and huge regions become an even size H.264 takes (" + w + " x " + h + ")");
            Ok(Naming.FileName("Recording", new DateTime(2026, 11, 28, 9, 5, 7), "mp4") == "Recording 2026-11-28 09-05-07.mp4" && Naming.FileName("Recording", new DateTime(2026, 11, 28, 9, 5, 7), "gif").EndsWith(".gif"), "recordings are named like captures");
        }

        // ---------------- quick redact: what is found, where, and that applying it is destructive
        static OcrLineBox Line(double y, params string[] words)
        {
            var l = new OcrLineBox(); double x = 10;
            foreach (var w in words) { l.Words.Add(new OcrWordBox { Text = w, Box = new Rect(x, y, w.Length * 8, 14) }); x += w.Length * 8 + 6; }
            return l;
        }
        static void RedactTest()
        {
            Func<string, string> kinds = s => string.Join(",", Redactor.Match(s).Select(m => m.Item1));
            Ok(kinds("Mail me at anna.berg@example.com today") == "e-mail", "redact: an e-mail address");
            Ok(kinds("write to anna @ example . com") == "e-mail", "redact: an e-mail address OCR split up with spaces");
            Ok(kinds("Call +46 70 123 45 67 now") == "phone number", "redact: an international phone number");
            Ok(kinds("Phone (555) 123-4567") == "phone number" && kinds("tel 070-123 45 67") == "phone number", "redact: local phone numbers");
            Ok(kinds("Card 4111 1111 1111 1111 exp") == "number" && kinds("Order 12345678") == "number" && kinds("Order no. 4471 2093 8812") == "number" && kinds("IBAN code 987654") == "number", "redact: long digit runs (cards, orders, codes)");
            Ok(kinds("Meeting 2026-11-28 at 14:30, room 12, 3 people, 1234") == "", "redact: dates, times and short numbers stay");
            Ok(kinds("Hallow Capture 1.1 is here") == "", "redact: ordinary text stays");
            var lines = new List<OcrLineBox> { Line(20, "Contact:", "anna.berg@example.com"), Line(50, "Phone", "+46", "70", "123", "45", "67"), Line(80, "Nothing", "to", "see", "2026-11-28") };
            var hits = Redactor.Find(lines, 400, 120);
            Ok(hits.Count == 2 && hits[0].Kind == "e-mail" && hits[1].Kind == "phone number", "redact: two hits from the OCR lines (" + Redactor.Describe(hits) + ")");
            Ok(hits.Count == 2 && hits[0].Box.X > 70 && hits[0].Box.X < 82 && hits[0].Box.W > 21 * 8 && hits[1].Box.Y < 50 && hits[1].Box.Bottom > 64 && hits[1].Box.X < 64 + 6, "redact: the boxes cover exactly the matched words (plus a little padding)");
            Ok(Redactor.Describe(new[] { new RedactHit { Kind = "e-mail" }, new RedactHit { Kind = "e-mail" }, new RedactHit { Kind = "number" } }) == "2 e-mails and 1 number", "redact: the summary line");
            // applying it: the pixels inside change, outside stay
            var px = Img.Pixels(Img.Synthetic(400, 120)); var o = EditOps.PixelateMany(px, 400, 120, hits.Select(x => x.Box));
            var inside = hits[0].Box; int ix = (inside.Y + 3) * 400 + inside.X + 3; int ox = 110 * 400 + 5;
            bool changedInside = hits.All(hh => Enumerable.Range(hh.Box.Y, hh.Box.H).Any(y => Enumerable.Range(hh.Box.X, hh.Box.W).Any(x => o[(y * 400 + x) * 4] != px[(y * 400 + x) * 4] || o[(y * 400 + x) * 4 + 1] != px[(y * 400 + x) * 4 + 1])));
            bool sameOutside = Enumerable.Range(0, 120).All(y => Enumerable.Range(0, 400).All(x => hits.Any(hh => hh.Box.Contains(x, y)) || (o[(y * 400 + x) * 4] == px[(y * 400 + x) * 4] && o[(y * 400 + x) * 4 + 2] == px[(y * 400 + x) * 4 + 2])));
            Ok(changedInside && sameOutside, "redact: several boxes pixelated at once, everything outside them untouched");
            var doc = new EditorDoc(Img.Make(400, 120, px)); doc.PixelateMany(hits.Select(x => x.Box).ToList());
            Ok(doc.CanUndo && !doc.Cur.Px.SequenceEqual(px), "redact: Apply is one step you can undo");
            doc.Undo(); Ok(doc.Cur.Px.SequenceEqual(px), "redact: undo brings the original back (until it's saved)");
            if (Ocr.Available)
            {
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 640, 130)); dc.DrawText(Img.Text("Write to anna.berg@example.com", 26, Brushes.Black, false), new Point(14, 14)); dc.DrawText(Img.Text("or call +46 70 123 45 67 today", 26, Brushes.Black, false), new Point(14, 70)); }
                var rtb = new RenderTargetBitmap(640, 130, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
                List<RedactHit> real = null; try { real = Redactor.Find(Ocr.ReadLines(Img.Normalize(rtb, true)), 640, 130); } catch (Exception e) { Console.WriteLine("OCR error: " + e.Message); }
                Ok(real != null && real.Any(x => x.Kind == "e-mail" && x.Box.Y < 50) && real.Any(x => x.Kind == "phone number" && x.Box.Y > 50), "redact: Windows OCR + matcher find the e-mail and the phone number in a rendered picture (" + (real == null ? "null" : Redactor.Describe(real)) + ")");
            }
            else Console.WriteLine("skip OCR redact (no OCR language installed)");
        }

        // ---------------- history: source app, copies, grouping, paste as file, still encrypted
        static ClipSnapshot From(string text, string app) { return new ClipSnapshot { Text = text, Formats = new List<string> { "CF_UNICODETEXT" }, Owner = app, OwnerPath = @"C:\Program Files\" + app + @"\" + app + ".exe" }; }
        static void HistoryGroups()
        {
            var dir = Path.Combine(Dir, "store6"); var st = new ClipStore(dir, () => now);
            st.Add(From("Hello  World", "notepad")); now = now.AddSeconds(1);
            st.Add(From("hello world", "chrome")); now = now.AddSeconds(1);
            st.Add(From("hello world", "msedge")); now = now.AddSeconds(1);
            st.Add(From("something else", "code")); now = now.AddSeconds(1);
            var png = Img.Encode(Img.Synthetic(64, 40), "png", 90);
            st.Add(new ClipSnapshot { Png = png, ImageW = 64, ImageH = 40, Formats = new List<string> { "PNG" }, Owner = "mspaint", OwnerPath = @"C:\Windows\System32\mspaint.exe" });
            Ok(st.Items.Count == 4 && st.Items.First(i => i.Text == "hello world").Times == 2, "history: the exact same text copied twice is one item copied 2 times");
            Ok(st.Items.First(i => i.Text == "hello world").Source == "msedge" && st.Items.First(i => i.Kind == "image").SourcePath.EndsWith("mspaint.exe"), "history: the app each copy came from is kept (for its icon)");
            var g = st.Groups("");
            var hello = g.FirstOrDefault(x => x.Item.Text != null && x.Item.Text.ToLowerInvariant().Contains("hello"));
            Ok(g.Count == 3 && hello != null && hello.All.Count == 2 && hello.Copies == 3 && hello.Item.Text == "hello world", "history: \"Hello  World\" and \"hello world\" are one row, copied 3 times, newest shown");
            Ok(st.Groups("HELLO").Count == 1 && st.Groups("picture").Count == 1, "history: search works on the groups");
            st.Pin(st.Items.First(i => i.Text == "something else").Id, true);
            Ok(st.Groups("")[0].Pinned && st.Groups("")[0].Item.Text == "something else", "history: pinned groups first");
            st.Save();
            var index = File.ReadAllBytes(Path.Combine(dir, "index.bin"));
            Ok(!Encoding.UTF8.GetString(index).Contains("msedge") && !Encoding.UTF8.GetString(index).Contains("hello"), "history: the source app is stored encrypted too");
            var back = new ClipStore(dir, () => now); back.Load();
            Ok(back.Items.First(i => i.Text == "hello world").Times == 2 && back.Items.First(i => i.Text == "hello world").Source == "msedge", "history: copies and source survive a restart");
            // paste a picture as a file: a PNG in the paste folder, its path on the (in-memory) clipboard, Ctrl+V to the window
            var clip = new MemoryClipboard(); var paster = new FakePaster(); var h = new ClipHistory(clip, back, paster);
            var img = back.Items.First(i => i.Kind == "image"); var pdir = Path.Combine(Dir, "paste");
            var f = h.PasteAsFile(img, new IntPtr(0x77), pdir, new DateTime(2026, 11, 28, 10, 0, 0));
            Ok(f != null && File.Exists(f) && File.ReadAllBytes(f).SequenceEqual(png) && Path.GetFileName(f) == "Picture 2026-11-28 10-00-00.png", "paste as file: the picture is written as a PNG");
            Ok(clip.Current != null && clip.Current.Files != null && clip.Current.Files.Count == 1 && clip.Current.Files[0] == f && paster.Count == 1, "paste as file: the file is on the clipboard and Ctrl+V was sent");
            Ok(h.OnClipboardChanged() == null && h.LastSkip == "our own paste", "paste as file: not added to the history again");
            Ok(h.PasteAsFile(back.Items.First(i => i.Kind == "text"), IntPtr.Zero, pdir, DateTime.Now) == null, "paste as file: only for pictures");
            var f2 = h.PasteAsFile(img, IntPtr.Zero, pdir, new DateTime(2026, 11, 28, 10, 0, 0)); Ok(f2 != null && f2 != f, "paste as file: two in the same second get different names");
            File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-2));
            File.WriteAllText(Path.Combine(pdir, "keep me.txt"), "x"); made.Add(Path.Combine(pdir, "keep me.txt"));
            Ok(ClipHistory.CleanPasteFolder(pdir, DateTime.UtcNow) == 1 && !File.Exists(f) && File.Exists(f2) && File.Exists(Path.Combine(pdir, "keep me.txt")), "paste folder: pictures older than a day go, newer ones and other files stay");
            made.Add(f2);
            var c = new Controller(false); c.Store.Items.Clear(); c.Store.Add(From("x1", "secretappname"));
            Ok(!c.StatusJson().Contains("secretappname"), "status never names the apps you copied from");
            foreach (var x in Directory.GetFiles(dir, "*.bin")) made.Add(x);
        }

        // ---------------- the popup: rows, Ctrl+1..9, time
        static void PopupTest()
        {
            Ok(ClipPopup.QuickIndex(System.Windows.Input.Key.D1) == 0 && ClipPopup.QuickIndex(System.Windows.Input.Key.D9) == 8 && ClipPopup.QuickIndex(System.Windows.Input.Key.NumPad3) == 2 && ClipPopup.QuickIndex(System.Windows.Input.Key.D0) == -1, "popup: Ctrl+1..9 (and the number pad) pick rows 1 to 9");
            var st = new ClipStore(Path.Combine(Dir, "store7"), () => now);
            for (int i = 0; i < 12; i++) { st.Add(From("item " + i, "notepad")); now = now.AddSeconds(1); }
            st.Add(From("ITEM 11", "notepad"));
            var p = new ClipPopup { Groups = q => st.Groups(q), Now = () => now };
            ClipItem pasted = null; p.Paste = (it, plain) => pasted = it;
            p.Fill();
            Ok(p.Rows == 12 && p.QuickItem(0).Text == "ITEM 11" && p.QuickItem(2).Text == "item 9", "popup: one row per group, Ctrl+1 is the newest, Ctrl+3 the third");
            Ok(p.When(now.AddSeconds(-20)) == "now" && p.When(now.AddMinutes(-5)).StartsWith("5 min · ") && p.When(now.AddDays(-30)).Length <= 6, "popup: time as \"now\", \"5 min · 14:03\", a date");
            Ok(ClipPopup.AppName("msedge") == "Edge" && ClipPopup.AppName("notepad") == "Notepad", "popup: app names for the icon's tooltip");
            p.CloseQuietly();
        }

        // ---------------- per-monitor DPI: the manifest in the exe, the config next to it, WPF's switch
        [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr c);
        static void DpiTest()
        {
            var root = Path.GetDirectoryName(Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName));
            var exe = Path.Combine(root, "HallowCapture.exe");
            var text = File.Exists(exe) ? Encoding.UTF8.GetString(File.ReadAllBytes(exe)) : "";
            Ok(text.Contains("<dpiAwareness") && text.Contains("PerMonitorV2") && text.Contains("asInvoker"), "DPI: the PerMonitorV2 manifest is embedded in HallowCapture.exe");
            var cfg = exe + ".config";
            Ok(File.Exists(cfg) && File.ReadAllText(cfg).Contains("Switch.System.Windows.DoNotScaleForDpiChanges=false"), "DPI: HallowCapture.exe.config turns on WPF's per-monitor scaling");
            Ok(GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext()) == 2, "DPI: the process is per-monitor aware");
            var t = typeof(Visual).Assembly.GetType("MS.Internal.CoreAppContextSwitches");
            var prop = t == null ? null : t.GetProperty("DoNotScaleForDpiChanges", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (prop != null) Ok(!(bool)prop.GetValue(null), "DPI: WPF scales windows when they move to a monitor with another scale");
            else Console.WriteLine("skip WPF DPI switch check (internal type not found)");
        }

        // ---------------- WebP: offered only when Windows has an encoder
        static void WebPTest()
        {
            var s = new CaptureSettings { Format = "webp" }; s.Fix();
            var bytes = Img.Encode(Img.Synthetic(80, 50), "webp", 90);
            if (Img.WebPAvailable)
            {
                Ok(s.Format == "webp" && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP" && Naming.SaveFilter.Contains("*.webp"), "WebP: Windows has an encoder - offered and used");
            }
            else
            {
                Ok(s.Format == "png" && bytes[1] == (byte)'P' && bytes[2] == (byte)'N' && !Naming.SaveFilter.Contains("webp"), "WebP: no encoder in Windows here - not offered, PNG used (silently)");
            }
        }

        // ---------------- through the pipe: scrolling capture and a recording in the test copy (made-up page and screen)
        static void Pipe11()
        {
            var sc = Family.Send("Capture", "capture scroll", 10000) ?? "";
            Ok(sc.StartsWith("ok ") && sc.Contains("\"started\":true"), "pipe: capture scroll starts (" + sc + ")");
            string[] longs = new string[0];
            for (int i = 0; i < 40 && longs.Length == 0; i++)
            {
                System.Threading.Thread.Sleep(250);
                longs = Directory.GetFiles(Path.Combine(Dir, "Hallow Captures"), "Capture *.png", SearchOption.AllDirectories).Where(f => { try { return Img.Load(f).PixelHeight > 1000; } catch { return false; } }).ToArray();
            }
            Ok(longs.Length == 1 && Img.Load(longs[0]).PixelHeight == 36 + 1800 + 24 && Img.Load(longs[0]).PixelWidth == 420, "pipe: the scrolling capture of the made-up page is saved whole (header + 1800 px + footer)");
            var rs = Family.Send("Capture", "record", 5000) ?? "";
            Ok(rs.StartsWith("ok ") && rs.Contains("\"started\":true"), "pipe: record starts (" + rs + ")");
            Ok((Family.Send("Capture", "record status", 3000) ?? "").Contains("\"recording\":true"), "pipe: record status");
            System.Threading.Thread.Sleep(1200);
            var stop = Family.Send("Capture", "record stop", 15000) ?? "";
            Ok(stop.StartsWith("ok ") && stop.Contains("\"saved\":true") && stop.Contains("\"name\":\"Recording ") && !stop.Contains("\\\\"), "pipe: record stop saves it and replies with the name only (" + stop + ")");
            var recs = Directory.GetFiles(Path.Combine(Dir, "Hallow Captures"), "Recording *.*", SearchOption.AllDirectories);
            Ok(recs.Length == 1 && new FileInfo(recs[0]).Length > 500, "pipe: the recording of the made-up screen is in the test folder (" + (recs.Length == 1 ? Path.GetFileName(recs[0]) + ", " + new FileInfo(recs[0]).Length + " bytes" : recs.Length + " files") + ")");
            Ok((Family.Send("Capture", "record stop", 3000) ?? "").StartsWith("error "), "pipe: record stop when not recording is an error");
        }

        // ---------------- scrolling capture on made-up frames (never the real screen or a real window)
        static bool SameIgnoringRight(byte[] a, byte[] b, int w, int h, int right)
        {
            if (a.Length != b.Length) return false;
            for (int y = 0; y < h; y++) for (int x = 0; x < w - right; x++) { int i = (y * w + x) * 4; if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2]) return false; }
            return true;
        }
        static void Stitching()
        {
            // a page with a 40 px sticky header, a 30 px footer and a moving scroll bar thumb
            var page = new FakeScrollPage(400, 300, 2600, 40, 30);
            var st = new Stitcher(400, 300);
            Ok(st.Add(page.View(0), 0) == StitchResult.First, "stitch: first view");
            int off = 0; StitchResult r = StitchResult.Added; int steps = 0;
            while (r == StitchResult.Added && steps++ < 100) { off = Math.Min(page.MaxOffset, off + 137); r = st.Add(page.View(off), 0); }
            int eh; var exp = page.Expected(out eh); int gh; var got = st.Pixels(out gh);
            Ok(r == StitchResult.End, "stitch: the end of the page is spotted (the view stops moving)");
            Ok(st.Top == 40 && st.Bottom >= 30, "stitch: sticky header (" + st.Top + " rows) and footer (" + st.Bottom + " rows) found");
            Ok(gh == eh && SameIgnoringRight(exp, got, 400, eh, 40), "stitch: header + the whole page + footer, row for row (" + gh + " of " + eh + " rows)");
            var st2 = new Stitcher(400, 300); st2.Add(page.View(0), 0);
            Ok(st2.Add(page.View(100), 100) == StitchResult.Added && st2.LastShift == 100, "stitch: shift found (100 px)");
            var noise = new byte[400 * 300 * 4]; new Random(7).NextBytes(noise);
            Buffer.BlockCopy(page.View(100), 0, noise, 0, 40 * 400 * 4);
            Ok(st2.Add(noise, 0) == StitchResult.NoOverlap, "stitch: a view that doesn't overlap is refused");
            var st3 = new Stitcher(400, 300); st3.Add(page.View(0), 0); Ok(st3.Add(page.View(0), 0) == StitchResult.End, "stitch: nothing moved = end");
            // the whole session loop: scroll messages ignored -> falls back to wheel input; stops at the end
            var p2 = new FakeScrollPage(360, 260, 1500, 32, 0) { IgnoreWheel = true };
            var ses = new ScrollSession(p2) { SettleMs = 0 };
            var img = ses.Run();
            Ok(img != null && img.PixelHeight == 32 + 1500 && ses.MethodUsed == "input" && ses.Note == null, "scroll session: falls back to wheel input when scroll messages are ignored, stops at the end (" + (img == null ? 0 : img.PixelHeight) + " px)");
            int eh2; var exp2 = p2.Expected(out eh2);
            Ok(img != null && img.PixelHeight == eh2 && SameIgnoringRight(exp2, Img.Pixels(img), 360, eh2, 36), "scroll session: the long picture is exact");
            var p3 = new FakeScrollPage(300, 200, 3000, 20, 0);
            var ses3 = new ScrollSession(p3) { SettleMs = 0, StopRequested = () => p3.Steps >= 3 };
            var img3 = ses3.Run(); Ok(img3 != null && img3.PixelHeight > 200 && img3.PixelHeight < 3020 && ses3.Note != null && ses3.Note.Contains("Esc"), "scroll session: Esc stops it and keeps what was stitched");
            var ses4 = new ScrollSession(new NoScroll(new FakeScrollPage(300, 200, 3000, 20, 0))) { SettleMs = 0 };
            var img4 = ses4.Run(); Ok(img4 != null && img4.PixelHeight == 200 && ses4.Note != null && ses4.Note.Contains("synthetic"), "scroll session: an app that blocks all synthetic scrolling gives the visible part and an honest note");
        }
        class NoScroll : IScrollTarget
        {
            readonly FakeScrollPage p; public NoScroll(FakeScrollPage page) { p = page; }
            public int W { get { return p.W; } }
            public int H { get { return p.H; } }
            public byte[] Grab() { return p.View(0); }
            public bool Step(string m, int n) { return true; }
            public string[] Methods { get { return p.Methods; } }
            public void Done() { }
        }

        // ---------------- GIF and MP4 writers on generated frames
        static byte[] Frame(int w, int h, int k)
        {
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4; bool top = y < h / 2; bool box = x >= 10 + k * 20 && x < 40 + k * 20 && y >= h / 2 + 10 && y < h / 2 + 40;
                    px[i] = box ? (byte)255 : top ? (byte)0 : (byte)200; px[i + 1] = box ? (byte)255 : (byte)0; px[i + 2] = box ? (byte)0 : top ? (byte)220 : (byte)0; px[i + 3] = 255;
                }
            return px;
        }
        static void GifTest()
        {
            var ms = new MemoryStream(); var g = new GifWriter(ms, 160, 96, false);
            g.Add(Frame(160, 96, 0), 0); g.Add(Frame(160, 96, 0), 50); g.Add(Frame(160, 96, 1), 100); g.Add(Frame(160, 96, 2), 250); g.Finish(400); g.Dispose();
            var bytes = ms.ToArray();
            Ok(Encoding.ASCII.GetString(bytes, 0, 6) == "GIF89a" && bytes[bytes.Length - 1] == 0x3B, "GIF: header and trailer");
            var dec = new GifBitmapDecoder(new MemoryStream(bytes), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Ok(dec.Frames.Count == 3 && g.FramesWritten == 3, "GIF: an unchanged frame isn't written again (3 frames)");
            Func<int, string, int> meta = (i, q) => Convert.ToInt32(((BitmapMetadata)dec.Frames[i].Metadata).GetQuery(q));
            Ok(dec.Frames.Count == 3 && meta(0, "/grctlext/Delay") == 10 && meta(1, "/grctlext/Delay") == 15 && meta(2, "/grctlext/Delay") == 15, "GIF: real timing in the delays (0.10 s, 0.15 s, 0.15 s)");
            Ok(dec.Frames.Count == 3 && dec.Frames[1].PixelWidth < 160 && dec.Frames[1].PixelHeight < 96 && meta(1, "/imgdesc/Left") >= 10, "GIF: later frames hold only the changed rectangle (" + dec.Frames[1].PixelWidth + " x " + dec.Frames[1].PixelHeight + ")");
            var f0 = Img.Normalize(dec.Frames[0], false);
            Ok(Img.PixelAt(f0, 5, 5) == Color.FromRgb(220, 0, 0) && Img.PixelAt(f0, 5, 80) == Color.FromRgb(0, 0, 200) && Img.PixelAt(f0, 20, 60) == Color.FromRgb(0, 255, 255), "GIF: few-colour frames keep their exact colours");
            var rnd = new Random(3); var noisy = new byte[200 * 120 * 4];
            for (int i = 0; i < noisy.Length; i += 4) { noisy[i] = (byte)(i / 800); noisy[i + 1] = (byte)rnd.Next(256); noisy[i + 2] = (byte)((i / 4) % 200); noisy[i + 3] = 255; }
            var ms2 = new MemoryStream(); var g2 = new GifWriter(ms2, 200, 120, false); g2.Add(noisy, 0); g2.Finish(100);
            var d2 = new GifBitmapDecoder(new MemoryStream(ms2.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var back = Img.Pixels(Img.Normalize(d2.Frames[0], false)); double err = 0;
            for (int i = 0; i < back.Length; i += 4) err += Math.Abs(back[i] - noisy[i]) + Math.Abs(back[i + 1] - noisy[i + 1]) + Math.Abs(back[i + 2] - noisy[i + 2]);
            err /= back.Length / 4 * 3; Ok(d2.Frames[0].PixelWidth == 200 && err < 24, "GIF: many colours are reduced to 256 with a small error (" + err.ToString("0.0") + " per channel)");
            var lz = new MemoryStream(); Lzw.Write(lz, new byte[50000], 8); Ok(lz.Length < 2000, "GIF: LZW compresses a flat area (" + lz.Length + " bytes)");
        }
        static void Mp4Test()
        {
            if (!MF.Mp4Available(Dir)) { Console.WriteLine("skip MP4 (Media Foundation's H.264 encoder isn't available here) - recordings use GIF"); return; }
            var f = Path.Combine(Dir, "test-recording.mp4"); made.Add(f);
            int n = 0; string err = null;
            try { using (var m = new Mp4Writer(f, 320, 240, 30)) { for (int i = 0; i < 30; i++) m.Add(Frame(320, 240, i % 10), i * 33); m.Finish(1000); n = m.FramesWritten; } }
            catch (Exception e) { err = e.Message; }
            Ok(err == null && n == 30 && File.Exists(f) && new FileInfo(f).Length > 1000, "MP4: Media Foundation wrote 30 frames of H.264 (" + (err ?? (File.Exists(f) ? new FileInfo(f).Length + " bytes" : "no file")) + ")");
            int frames, w, h; byte[] first; string rerr = Mp4Read(f, out frames, out w, out h, out first);
            Ok(rerr == null && frames >= 28 && w == 320 && h == 240, "MP4: Windows reads it back (" + (rerr ?? frames + " frames, " + w + " x " + h) + ")");
            if (first != null)
            {
                int ww = w; Func<int, int, Color> at = (x, y) => { int i = (y * ww + x) * 4; return Color.FromRgb(first[i + 2], first[i + 1], first[i]); };
                var t = at(160, 30); var b = at(160, 200);
                Ok(t.R > 180 && t.B < 60 && b.B > 160 && b.R < 60, "MP4: the picture is the right way up (top " + Img.Hex(t) + ", bottom " + Img.Hex(b) + ")");
            }
        }
        // reads an MP4 back with Media Foundation's Source Reader (frames as RGB32)
        static string Mp4Read(string path, out int frames, out int w, out int h, out byte[] first)
        {
            frames = 0; w = h = 0; first = null;
            try
            {
                MF.Check(MF.MFStartup(0x00020070, 0));
                IMFAttributes a; MF.Check(MF.MFCreateAttributes(out a, 1)); a.SetUINT32(MF.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1);
                IMFSourceReader r; MF.Check(MF.MFCreateSourceReaderFromURL(path, a, out r));
                IMFMediaType t; MF.Check(MF.MFCreateMediaType(out t)); t.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Video); t.SetGUID(MF.MF_MT_SUBTYPE, MF.MFVideoFormat_RGB32);
                MF.Check(r.SetCurrentMediaType(-4, IntPtr.Zero, t));
                IMFMediaType cur; MF.Check(r.GetCurrentMediaType(-4, out cur)); long size; cur.GetUINT64(MF.MF_MT_FRAME_SIZE, out size); w = (int)(size >> 32); h = (int)(size & 0xFFFFFFFF);
                int stride; if (cur.GetUINT32(MF.MF_MT_DEFAULT_STRIDE, out stride) < 0) stride = w * 4;
                for (int i = 0; i < 1000; i++)
                {
                    int act, flags; long ts; IMFSample s; MF.Check(r.ReadSample(-4, 0, out act, out flags, out ts, out s));
                    if (s != null)
                    {
                        frames++;
                        if (first == null)
                        {
                            IMFMediaBuffer b; s.ConvertToContiguousBuffer(out b); IntPtr p; int max, len; MF.Check(b.Lock(out p, out max, out len));
                            var raw = new byte[w * h * 4];
                            for (int y = 0; y < h; y++) { var src = stride > 0 ? p + y * stride : p + (h - 1 - y) * -stride; Marshal.Copy(src, raw, y * w * 4, w * 4); }
                            b.Unlock(); Marshal.ReleaseComObject(b); first = raw;
                        }
                        Marshal.ReleaseComObject(s);
                    }
                    if ((flags & 2) != 0) break;
                }
                Marshal.ReleaseComObject(cur); Marshal.ReleaseComObject(t); Marshal.ReleaseComObject(r); Marshal.ReleaseComObject(a);
                MF.MFShutdown();
                return null;
            }
            catch (Exception e) { return e.Message; }
        }
    }
}
