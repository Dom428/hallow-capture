// Hallow Capture 1.2 tests: the capture library (scan, months, search, encrypted OCR index, lazy indexer, thumbnails off the UI
// thread, the window), "Copy for Discord" (JPG under the limit, MP4 / GIF re-encoded with Media Foundation) and "Edit in Hallow Paint".
// Same rules as CaptureTests.cs: generated pictures and videos in the test folder only, a memory clipboard, a fake Recycle Bin
// (<testdir>\recycled), and Hallow Paint is never started (a made-up exe path stands in).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static readonly List<string> madeDirs = new List<string>();   // emptied and removed (by name) at the end
        static void New12()
        {
            LibraryScan(); OcrIndexTest(); IndexerTest(); ThumbTest(); DiscordImageTest(); DiscordPlanTest(); DiscordVideoTest(); PaintTest(); CardButtons(); Controller12(); LibraryWindowTest();
        }
        // called by Cleanup() after the files are gone: the 1.2 test folders, deepest first, only when empty
        static void Cleanup12() { foreach (var d in madeDirs.Distinct().OrderByDescending(x => x.Length)) try { if (Directory.Exists(d)) Directory.Delete(d, false); } catch { } }
        static string Sub(params string[] parts)
        {
            var d = Dir; foreach (var p in parts) { d = Path.Combine(d, p); madeDirs.Add(d); }
            Directory.CreateDirectory(d); return d;
        }
        static string Png(string dir, string name, int w, int h, DateTime t)
        {
            var f = Path.Combine(dir, name); File.WriteAllBytes(f, Img.Encode(Img.Synthetic(w, h), "png", 90)); File.SetLastWriteTime(f, t); made.Add(f); return f;
        }
        static byte[] Noise12(int w, int h, int seed)
        {
            var r = new Random(seed); var px = new byte[w * h * 4]; r.NextBytes(px);
            for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            return px;
        }

        // ---------------- scanning the save folder: <root>\yyyy-MM\file only, pictures and recordings
        static void LibraryScan()
        {
            var root = Sub("lib"); var nov = Sub("lib", "2026-11"); var oct = Sub("lib", "2026-10"); var misc = Sub("lib", "misc"); var deep = Sub("lib", "2026-11", "deeper");
            Png(nov, "Capture 2026-11-28 10-12-03.png", 64, 40, new DateTime(2026, 11, 28, 10, 12, 3));
            Png(nov, "Capture 2026-11-02 08-00-00.png", 64, 40, new DateTime(2026, 11, 2, 8, 0, 0));
            Png(oct, "Capture 2026-10-30 21-04-11.png", 64, 40, new DateTime(2026, 10, 30, 21, 4, 11));
            var gif = Path.Combine(nov, "Recording 2026-11-27 05-20-03.gif"); made.Add(gif);
            using (var gw = new GifWriter(new FileStream(gif, FileMode.Create), 32, 32, true)) { gw.Add(Frame(32, 32, 0), 0); gw.Add(Frame(32, 32, 1), 100); gw.Finish(200); }
            File.SetLastWriteTime(gif, new DateTime(2026, 11, 27, 5, 20, 3));
            foreach (var junk in new[] { Path.Combine(nov, "notes.txt"), Path.Combine(nov, "Capture 2026-11-28 10-12-04.png.part") }) { File.WriteAllText(junk, "x"); made.Add(junk); }
            Png(misc, "Capture elsewhere.png", 16, 16, DateTime.Now); Png(deep, "Capture deeper.png", 16, 16, DateTime.Now);
            var items = Library.Scan(root);
            Ok(items.Count == 4, "library: scans only <root>\\yyyy-MM\\ pictures and recordings (" + items.Count + " found; not .txt / .part / other folders / deeper)");
            Ok(items.Count(i => i.Video) == 1 && items.Single(i => i.Video).Ext == "gif", "library: a GIF recording counts as a recording, captures as pictures");
            Ok(Library.IsMonthFolder("2026-11") && !Library.IsMonthFolder("2026-13") && !Library.IsMonthFolder("misc") && !Library.IsMonthFolder("2026-1"), "library: month folders are yyyy-MM");
            var months = Library.Months(items);
            Ok(months.Count == 2 && months[0].Key == "2026-11" && months[0].Title == "November 2026" && months[0].Items.Count == 3 && months[0].Items[0].Name.StartsWith("Capture 2026-11-28"), "library: newest month first, newest item first");
            var pic = Library.Item(@"C:\x\2026-11\Capture a.png", 10, DateTime.Now); var rec = Library.Item(@"C:\x\2026-11\Recording a.mp4", 10, DateTime.Now); var gifPic = Library.Item(@"C:\x\2026-11\Funny.gif", 10, DateTime.Now);
            Ok(pic.Picture && rec.Video && gifPic.Picture && Library.Item(@"C:\x\2026-11\a.exe", 1, DateTime.Now) == null, "library: kinds from the extension (a GIF that isn't a recording is a picture; other files are ignored)");
            Ok(Library.Scan(Path.Combine(Dir, "no-such-folder")).Count == 0 && Library.Scan(null).Count == 0, "library: a missing save folder is just empty");
            var text = new Dictionary<string, string> { { items[0].Key, "Patch notes for SEASON 4 - new maps" } };
            Func<LibItem, string> ocr = i => { string s; return text.TryGetValue(i.Key, out s) ? s : null; };
            Ok(Library.Search(items, "season maps", ocr).Count == 1 && Library.Search(items, "season maps", null).Count == 0, "library search: every word, in the picture's text when text search is on");
            Ok(Library.Search(items, "recording", null).Count == 1 && Library.Search(items, "", null).Count == 4 && Library.Search(items, "2026-10", null).Count == 1, "library search: by file name, empty = everything");
            Ok(Library.Fold("Café ÅÄÖ") == "cafe aao" && Library.Search(new[] { pic }, "CAPTURE", null).Count == 1, "library search: case and accents ignored");
            Ok(LibraryWindow.Snippet("Patch notes\nfor season 4 - new maps and loadouts and more and more", "maps") != null && LibraryWindow.Snippet("Patch notes", "maps") == null, "library: a snippet of the text around the match");
        }

        // ---------------- the OCR text index: encrypted, its own entropy, pruned, deleted when turned off
        static void OcrIndexTest()
        {
            var f = Path.Combine(Sub("ocr"), "ocr.bin"); made.Add(f); made.Add(f + ".tmp");
            var it = Library.Item(@"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-28 10-12-03.png", 1234, new DateTime(2026, 11, 28, 10, 12, 3));
            var it2 = Library.Item(@"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-28 11-00-00.png", 99, new DateTime(2026, 11, 28, 11, 0, 0));
            var ix = new OcrIndex(f); ix.Put(it, "OCR-SECRET-MARKER-z81 anna.berg@example.com"); ix.Put(it2, ""); ix.Save();
            var raw = File.ReadAllBytes(f);
            Ok(!Encoding.UTF8.GetString(raw).Contains("OCR-SECRET") && !Encoding.Unicode.GetString(raw).Contains("OCR-SECRET") && !Encoding.UTF8.GetString(raw).Contains("Hallow Captures"), "OCR index: the file holds no readable text or paths (DPAPI)");
            var back = new OcrIndex(f); back.Load();
            Ok(back.Count == 2 && back.Text(it).Contains("OCR-SECRET-MARKER-z81") && back.Has(it2), "OCR index: reads back for this Windows user");
            bool otherKey = false; try { ClipStore.Unprotect(raw); } catch { otherKey = true; }
            Ok(otherKey, "OCR index: its own entropy (the clipboard history's key doesn't open it)");
            var changed = Library.Item(it.Path, 4321, it.Time);
            Ok(!back.Has(changed), "OCR index: a picture that changed (edited and saved) is read again");
            Ok(back.Prune(new[] { it }) == 1 && back.Count == 1 && back.Has(it), "OCR index: entries for deleted files are dropped");
            File.WriteAllBytes(f, new byte[] { 1, 2, 3 }); var broken = new OcrIndex(f); broken.Load();
            Ok(broken.Count == 0, "OCR index: a broken file starts again (it's only an index)");
            back.Save(); back.Delete();
            Ok(!File.Exists(f) && back.Count == 0, "OCR index: turning text search off deletes it");
        }

        // ---------------- building it lazily: pictures only, newest first, skips what's read, pauses for games, stops cleanly
        static void IndexerTest()
        {
            var f = Path.Combine(Sub("ocr2"), "ocr.bin"); made.Add(f); made.Add(f + ".tmp");
            var t0 = new DateTime(2026, 11, 1);
            var items = Enumerable.Range(0, 5).Select(i => Library.Item(@"C:\fake\2026-11\Capture " + i + ".png", 100 + i, t0.AddHours(i))).ToList();
            items.Add(Library.Item(@"C:\fake\2026-11\Recording 9.mp4", 5, t0.AddHours(9)));
            var ix = new OcrIndex(f); ix.Put(items[4], "already read");
            var order = new List<string>(); int mainId = Thread.CurrentThread.ManagedThreadId;
            var tiny = Img.Make(4, 4, new byte[64]);
            bool paused = true; int readsWhilePaused = 0;
            var x = new OcrIndexer { Load = p => { lock (order) order.Add(Path.GetFileName(p)); if (paused) readsWhilePaused++; return tiny; }, Read = b => "words", Pause = () => paused, PauseMs = 20, SaveEvery = 2 };
            Ok(OcrIndexer.Todo(items, ix).Count == 4, "indexer: only pictures not read yet (the recording and the read one are skipped)");
            x.Start(items, ix); Thread.Sleep(200);
            Ok(order.Count == 0 && x.Running, "indexer: waits while a full-screen game is in front");
            paused = false; Ok(x.Wait(5000) && !x.Running, "indexer: finishes and its thread ends (nothing left running)");
            Ok(readsWhilePaused == 0 && order.SequenceEqual(new[] { "Capture 3.png", "Capture 2.png", "Capture 1.png", "Capture 0.png" }), "indexer: newest pictures first (" + string.Join(", ", order) + ")");
            Ok(x.ThreadId != mainId && ix.Count == 5 && File.Exists(f), "indexer: runs on its own low-priority thread and saves the encrypted index");
            var ix2 = new OcrIndex(f + "2"); made.Add(f + "2"); made.Add(f + "2.tmp"); int n = 0;
            var y = new OcrIndexer { Load = p => tiny, Read = b => { Thread.Sleep(40); n++; return "x"; } };
            y.Start(items, ix2); Thread.Sleep(60); y.Stop(); Ok(y.Wait(3000) && n < 5, "indexer: stops when the library closes (" + n + " read)");
            var z = new OcrIndexer { Load = p => tiny, Read = b => { throw new InvalidOperationException("Windows has no OCR language installed"); } };
            var ix3 = new OcrIndex(f + "3"); made.Add(f + "3"); made.Add(f + "3.tmp");
            z.Start(items, ix3); Ok(z.Wait(3000) && z.Error != null && ix3.Count == 0, "indexer: no OCR language - stops with a message instead of retrying");
        }

        // ---------------- thumbnails: decoded on a worker thread, frozen, handed back on the UI thread, cached
        static void ThumbTest()
        {
            var dir = Sub("thumbs", "2026-11");
            var files = Enumerable.Range(0, 3).Select(i => Png(dir, "Capture t" + i + ".png", 900, 600, DateTime.Now.AddMinutes(-i))).ToList();
            var items = files.Select(p => Library.Item(p, new FileInfo(p).Length, File.GetLastWriteTime(p))).ToList();
            var tl = new ThumbLoader(Dispatcher.CurrentDispatcher);
            var got = new List<BitmapSource>(); var threads = new HashSet<int>(); int mainId = Thread.CurrentThread.ManagedThreadId;
            foreach (var it in items) tl.Request(it, b => { got.Add(b); threads.Add(Thread.CurrentThread.ManagedThreadId); });
            var end = DateTime.UtcNow.AddSeconds(10); while (got.Count < 3 && DateTime.UtcNow < end) { Pump(); Thread.Sleep(10); }
            Ok(got.Count == 3 && got.All(b => b != null && b.IsFrozen && b.PixelWidth <= 320), "thumbnails: three pictures decoded to thumbnail size and frozen");
            Ok(tl.LastWorkerThreadId != 0 && tl.LastWorkerThreadId != mainId && threads.SetEquals(new[] { mainId }), "thumbnails: decoded off the UI thread, handed back on it");
            Thread.Sleep(50); Ok(!tl.Busy, "thumbnails: the worker thread ends when there's nothing left to do");
            bool sync = false; tl.Request(items[0], b => sync = b != null); Ok(sync, "thumbnails: cached (the second time is instant)");
        }

        // ---------------- Copy for Discord: pictures
        static void DiscordImageTest()
        {
            var small = Img.Synthetic(640, 360); int q; double k;
            var a = Discord.ImageJpg(small, Discord.LimitBytes(10), out q, out k);
            Ok(q == 92 && k == 1 && a.Length > 100 && a[0] == 0xFF && a[1] == 0xD8, "Discord: a normal capture is a quality-92 JPG at full size");
            var big = Img.Make(2000, 1400, Noise12(2000, 1400, 3)); long limit = 500 * 1000;
            var b = Discord.ImageJpg(big, limit, out q, out k);
            var dec = Img.Decode(b);
            Ok(b.Length <= limit && k < 1 && dec.PixelWidth < 2000 && dec.PixelWidth > 100, "Discord: a huge noisy picture is made smaller until it's under the limit (" + RecordingCard.Size(b.Length) + ", " + dec.PixelWidth + " px wide)");
            Ok(Discord.LimitBytes(10) < 10L * 1000 * 1000 && Discord.LimitBytes(50) > Discord.LimitBytes(25), "Discord: limits keep a margin under 10 / 25 / 50 MB");
            string note; var path = Discord.SaveImage(small, "Capture 2026-11-28 10-12-03", DateTime.Now, out note); made.Add(path);
            Ok(path.StartsWith(Path.Combine(Dir, "discord")) && path.EndsWith("Capture 2026-11-28 10-12-03.jpg") && File.Exists(path) && note.StartsWith("JPG"), "Discord: the JPG goes to the test copy folder (" + note + ")");
            var old = Path.Combine(Dir, "discord", "old.mp4"); File.WriteAllText(old, "x"); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2)); made.Add(old);
            var keep = Path.Combine(Dir, "discord", "keep.txt"); File.WriteAllText(keep, "x"); File.SetLastWriteTimeUtc(keep, DateTime.UtcNow.AddDays(-2)); made.Add(keep);
            Ok(Discord.Clean(Path.Combine(Dir, "discord"), DateTime.UtcNow) == 1 && !File.Exists(old) && File.Exists(path) && File.Exists(keep), "Discord: copies older than a day are deleted by name (nothing else)");
            madeDirs.Add(Path.Combine(Dir, "discord"));
        }

        static void DiscordPlanTest()
        {
            long lim = Discord.LimitBytes(10);
            var p = Discord.Plan("mp4", 4 * 1000 * 1000, 12000, 1280, 720, 30, lim, 0);
            Ok(p.Copy, "Discord plan: a recording that already fits is copied as it is");
            p = Discord.Plan("mp4", 40 * 1000 * 1000, 60000, 1280, 720, 30, lim, 1);
            double want = lim * 8 * 0.9 * 0.75 / 60;
            Ok(!p.Copy && Math.Abs(p.Bitrate - want) < 2 && p.W % 2 == 0 && p.H % 2 == 0, "Discord plan: bitrate from the limit and the length (" + p.Bitrate / 1000 + " kbit/s), even sizes");
            Ok(p.H < 720 && p.H >= 360, "Discord plan: a long 720p clip under 10 MB is shrunk, never below 360 px high (" + p.W + " x " + p.H + ")");
            var p2 = Discord.Plan("mp4", 60 * 1000 * 1000, 10000, 1280, 720, 30, Discord.LimitBytes(50), 1);
            Ok(p2.W == 1280 && p2.H == 720, "Discord plan: with room to spare the size stays");
            var p3 = Discord.Plan("mp4", 60 * 1000 * 1000, 60000, 1280, 720, 30, lim, 3);
            Ok(p3.Bitrate < p.Bitrate, "Discord plan: each retry asks for less");
            var src = new byte[4 * 4 * 4]; for (int i = 0; i < 16; i++) { src[i * 4] = (byte)(i % 2 == 0 ? 0 : 200); src[i * 4 + 3] = 255; }
            var dst = new byte[2 * 2 * 4]; Discord.Resize(src, 4, 4, dst, 2, 2);
            Ok(dst[0] == 100 && dst[3] == 255, "Discord: frames shrink by averaging");
        }

        // ---------------- Copy for Discord: recordings re-encoded with Media Foundation (generated videos only)
        static void DiscordVideoTest()
        {
            if (!MF.Mp4Available(Dir)) { Console.WriteLine("skip Discord video (no H.264 encoder here)"); return; }
            var dir = Sub("dv");
            var src = Path.Combine(dir, "Recording 2026-11-28 10-20-03.mp4"); made.Add(src);
            using (var m = new Mp4Writer(src, 640, 360, 30, 8000000)) { for (int i = 0; i < 60; i++) m.Add(Busy(640, 360, i), i * 33); m.Finish(2000); }
            long size = new FileInfo(src).Length;
            int frames = 0; long dur; int w, h;
            using (var rd = new Mp4Reader(src)) { w = rd.Width; h = rd.Height; dur = rd.DurationMs; var px = new byte[w * h * 4]; long ms; while (rd.Next(px, out ms)) frames++; }
            Ok(w == 640 && h == 360 && frames >= 55 && dur > 1500 && dur < 2600, "Mp4Reader: reads a recording back (" + w + " x " + h + ", " + frames + " frames, " + dur + " ms)");
            Ok(Mp4Reader.FirstFrame(src) != null, "Mp4Reader: the first frame (the library's thumbnail for recordings)");
            string note; var same = Discord.MakeVideo(src, size + 1000, DateTime.Now, null, out note);
            Ok(same == src, "Discord: a recording under the limit is put on the clipboard as it is");
            long limit = size / 3; var msgs = new List<string>();
            string outp = null, err = null; try { outp = Discord.MakeVideo(src, limit, DateTime.Now, msgs.Add, out note); } catch (Exception e) { err = e.Message; }
            if (outp != null) made.Add(outp); foreach (var mm in msgs) Console.WriteLine("  progress: " + mm);
            Ok(err == null && outp != null && outp != src && File.Exists(outp) && new FileInfo(outp).Length <= limit, "Discord: an MP4 over the limit is re-encoded under it (" + (err ?? RecordingCard.Size(size) + " -> " + RecordingCard.Size(new FileInfo(outp).Length) + ", " + note) + ")");
            if (outp != null) { int f2 = 0; using (var rd = new Mp4Reader(outp)) { var px = new byte[rd.Width * rd.Height * 4]; long ms; while (rd.Next(px, out ms)) f2++; } Ok(f2 >= 50, "Discord: the smaller MP4 plays (" + f2 + " frames)"); }
            Ok(outp != null && Path.GetDirectoryName(outp) == Path.Combine(Dir, "discord") && msgs.Count > 0, "Discord: the copy goes to its own temp folder, with progress notes");
            // a GIF recording over the limit becomes an MP4
            var gif = Path.Combine(dir, "Recording 2026-11-28 10-30-00.gif"); made.Add(gif);
            using (var gw = new GifWriter(new FileStream(gif, FileMode.Create), 200, 150, true)) { for (int i = 0; i < 20; i++) gw.Add(Busy(200, 150, i), i * 66); gw.Finish(20 * 66); }
            long gsize = new FileInfo(gif).Length; string gout = null; err = null;
            try { gout = Discord.MakeVideo(gif, gsize / 2, DateTime.Now, null, out note); } catch (Exception e) { err = e.Message; }
            if (gout != null) made.Add(gout);
            int gf = 0; if (gout != null) using (var rd = new Mp4Reader(gout)) { var px = new byte[rd.Width * rd.Height * 4]; long ms; while (rd.Next(px, out ms)) gf++; }
            Ok(err == null && gout != null && gout.EndsWith(".mp4") && new FileInfo(gout).Length <= gsize / 2 && gf >= 15, "Discord: a GIF over the limit becomes a smaller MP4 (" + (err ?? RecordingCard.Size(gsize) + " -> " + RecordingCard.Size(new FileInfo(gout).Length) + ", " + gf + " frames") + ")");
            bool threw = false; try { Discord.MakeVideo(src, 2000, DateTime.Now, null, out note); } catch (InvalidOperationException) { threw = true; }
            Ok(threw && !File.Exists(Path.Combine(Dir, "discord", "Recording 2026-11-28 10-20-03 (Discord).mp4")), "Discord: an impossible limit gives a clear message (and leaves no half file)");
            foreach (var f in Directory.GetFiles(Path.Combine(Dir, "discord"), "*.mp4")) made.Add(f);
        }

        // a screen-recording-like frame: a gradient, moving boxes and a noisy "video" area (a quarter of the frame)
        static byte[] Busy(int w, int h, int k)
        {
            var px = new byte[w * h * 4]; var r = new Random(k);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4; bool box = (x + k * 7) % 160 < 40 && (y + k * 3) % 120 < 30; bool noisy = x < w / 2 && y < h / 2;
                    px[i] = noisy ? (byte)r.Next(256) : box ? (byte)40 : (byte)(x * 255 / w); px[i + 1] = noisy ? (byte)r.Next(256) : box ? (byte)200 : (byte)(y * 255 / h); px[i + 2] = noisy ? (byte)r.Next(256) : (byte)((x + y + k * 5) & 255); px[i + 3] = 255;
                }
            return px;
        }

        // ---------------- Edit in Hallow Paint: only when it's installed; never started by tests
        static void PaintTest()
        {
            Ok(HallowPaint.DefaultExe.EndsWith(@"\AppData\Local\Programs\Hallow Paint\HallowPaint.exe", StringComparison.OrdinalIgnoreCase), "Hallow Paint: looked for at %LOCALAPPDATA%\\Programs\\Hallow Paint\\HallowPaint.exe");
            HallowPaint.ExeOverride = Path.Combine(Dir, "no-paint", "HallowPaint.exe");
            Ok(HallowPaint.Find() == null, "Hallow Paint: not installed -> no button");
            var fake = Path.Combine(Sub("paint"), "HallowPaint.exe"); File.WriteAllText(fake, "not a program"); made.Add(fake);
            HallowPaint.ExeOverride = fake;
            Ok(HallowPaint.Find() == fake, "Hallow Paint: installed -> found");
            var si = HallowPaint.StartInfo(fake, @"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-28 10-12-03.png");
            Ok(si.FileName == fake && si.Arguments == "\"C:\\Users\\you\\Hallow Captures\\2026-11\\Capture 2026-11-28 10-12-03.png\"" && !si.UseShellExecute, "Hallow Paint: started with just the file, quoted");
            Ok(HallowPaint.CanEdit("a.png") && HallowPaint.CanEdit("a.JPG") && !HallowPaint.CanEdit("a.mp4") && !HallowPaint.CanEdit(null), "Hallow Paint: offered for pictures, not recordings");
            Ok(HallowPaint.Launch(Png(Sub("paint"), "Capture p.png", 8, 8, DateTime.Now)) != null, "Hallow Paint: never started in test mode");
            HallowPaint.ExeOverride = null;
        }

        static List<string> ButtonLabels(DependencyObject root)
        {
            var list = new List<string>();
            foreach (var o in LogicalTreeHelper.GetChildren(root))
            {
                var d = o as DependencyObject; if (d == null) continue;
                var b = d as Button;
                if (b != null) { var tbs = new List<string>(); Collect(b.Content as DependencyObject, tbs); if (b.Content is string) tbs.Add((string)b.Content); list.Add(string.Join(" ", tbs)); }
                list.AddRange(ButtonLabels(d));
            }
            return list;
        }
        static void Collect(DependencyObject d, List<string> into)
        {
            if (d == null) return; var t = d as TextBlock; if (t != null) into.Add(t.Text);
            foreach (var o in LogicalTreeHelper.GetChildren(d)) Collect(o as DependencyObject, into);
        }
        static void CardButtons()
        {
            var pic = Img.Synthetic(200, 120);
            var c1 = new CaptureCard(pic, @"C:\x\Capture.png", "note", true); var l1 = ButtonLabels(c1); c1.Close();
            var c2 = new CaptureCard(pic, @"C:\x\Capture.png", "note", false); var l2 = ButtonLabels(c2); c2.Close();
            Ok(l1.Contains("Copy for Discord") && l1.Contains("Edit in Hallow Paint") && l1.Contains("Delete"), "card: Copy for Discord and Edit in Hallow Paint when Paint is installed");
            Ok(l2.Contains("Copy for Discord") && !l2.Contains("Edit in Hallow Paint"), "card: no Hallow Paint button when it isn't installed");
            var rc = new RecordingCard(@"C:\x\Recording.mp4", pic, 1000, 1000, "note"); var l3 = ButtonLabels(rc); rc.Close();
            Ok(l3.Contains("Copy for Discord") && l3.Contains("Play"), "recording card: Copy for Discord");
            var s = new CaptureSettings(); s.Fix(); Ok(s.DiscordLimitMb == 10 && !s.OcrSearch, "settings: Discord limit 10 MB and text search off by default (opt-in)");
            s.DiscordLimitMb = 33; s.Fix(); Ok(s.DiscordLimitMb == 10, "settings: only 10 / 25 / 50 MB");
        }

        // ---------------- the controller: fake Recycle Bin, Discord through the memory clipboard, menu, status
        static void Controller12()
        {
            var c = new Controller(false);
            var dir = Sub("Hallow Captures", "2026-11");   // the test save folder (Paths.DefaultSaveRoot in test mode)
            var f = Png(dir, "Capture 2026-11-28 09-00-00.png", 64, 48, DateTime.Now);
            var err = c.Recycle(f); var binned = Path.Combine(Dir, "recycled", Path.GetFileName(f)); made.Add(binned); madeDirs.Add(Path.Combine(Dir, "recycled"));
            Ok(err == null && !File.Exists(f) && File.Exists(binned), "delete: test mode moves the file to a fake bin (the real Recycle Bin is never touched)");
            c.DiscordImage(Img.Synthetic(300, 200), @"C:\x\2026-11\Capture 2026-11-28 09-30-00.png", m => { });
            var end = DateTime.UtcNow.AddSeconds(15); while (!c.DiscordIdle.WaitOne(0) && DateTime.UtcNow < end) { Pump(); Thread.Sleep(10); }
            Pump();
            var mc = (MemoryClipboard)c.Clip;
            Ok(mc.Current != null && mc.Current.Files != null && mc.Current.Files.Count == 1 && mc.Current.Files[0] == c.LastDiscordFile && File.Exists(c.LastDiscordFile) && c.LastDiscordFile.EndsWith(".jpg"), "Copy for Discord: the JPG is put on the (memory) clipboard as a file");
            if (c.LastDiscordFile != null) made.Add(c.LastDiscordFile);
            var menu = Family.Json(new Dictionary<string, object> { { "items", c.MenuItems() } });
            Ok(menu.Contains("\"id\":\"library\""), "Hub menu: Capture library");
            var json = c.StatusJson();
            Ok(json.Contains("\"ocrSearch\":false") && json.Contains("\"discordLimitMb\":10"), "status: text search on / off and the Discord limit (settings only)");
            c.S.OcrSearch = true; c.OcrIndexStore.Put(Library.Item(f, 1, DateTime.Now), "STATUS-OCR-SECRET"); json = c.StatusJson();
            Ok(!json.Contains("STATUS-OCR-SECRET"), "status: never the text read from pictures");
            c.S.OcrSearch = false; c.OcrIndexStore.Delete();
        }

        // ---------------- the window on made-up items (no files read)
        static void LibraryWindowTest()
        {
            var t = new DateTime(2026, 11, 28, 10, 0, 0);
            var items = new List<LibItem> {
                Library.Item(@"C:\you\2026-11\Capture 1.png", 10, t), Library.Item(@"C:\you\2026-11\Recording 2.mp4", 10, t.AddHours(-1)),
                Library.Item(@"C:\you\2026-11\Capture 3.png", 10, t.AddHours(-2)), Library.Item(@"C:\you\2026-10\Capture 4.png", 10, t.AddDays(-30)) };
            bool ocr = false; var opened = new List<string>(); var deleted = new List<string>(); int thumbs = 0;
            var host = new LibraryHost
            {
                Items = () => items.ToList(), OcrOn = () => ocr, SetOcr = v => ocr = v, OcrStatus = () => "on",
                OcrText = i => i.Name == "Capture 4.png" ? "the boss fight" : null,
                Thumb = (i, done) => { thumbs++; done(null); }, Open = i => { opened.Add(i.Name); return null; },
                Delete = i => { deleted.Add(i.Name); items.Remove(i); return null; }, PaintAvailable = () => false,
            };
            var w = new LibraryWindow(host);
            Ok(w.TileCount == 3 && w.Shown.Count == 3 && thumbs >= 3, "library window: the newest month's three items, a thumbnail asked for each");
            w.Kind = "recordings"; Ok(w.Shown.Count == 1 && w.Shown[0].Video, "library window: Recordings filter");
            w.Kind = "all"; w.Query = "boss"; Ok(w.Shown.Count == 0, "library window: text search off - the picture's words aren't searched");
            ocr = true; w.Query = "boss"; Ok(w.Shown.Count == 1 && w.Shown[0].Name == "Capture 4.png", "library window: text search on - found in another month");
            w.Query = ""; w.SelectMonth("2026-10"); Ok(w.Shown.Count == 1 && w.Selected != null && w.Selected.Name == "Capture 4.png", "library window: picking a month shows its captures");
            var labels = ButtonLabels(w);
            Ok(labels.Contains("Open") && labels.Contains("Copy for Discord") && labels.Contains("Show in folder") && labels.Contains("Delete") && !labels.Contains("Edit in Hallow Paint"), "library window: the actions (no Paint button when it isn't installed)");
            var del = FindButton(w, "Delete"); del.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Ok(deleted.SequenceEqual(new[] { "Capture 4.png" }) && w.Shown.Count == 3, "library window: Delete goes through the app (the fake bin here) and the list refreshes");
            w.Close();
        }
        static Button FindButton(DependencyObject root, string label)
        {
            foreach (var o in LogicalTreeHelper.GetChildren(root))
            {
                var d = o as DependencyObject; if (d == null) continue;
                var b = d as Button; if (b != null) { var l = new List<string>(); Collect(b.Content as DependencyObject, l); if (b.Content is string) l.Add((string)b.Content); if (string.Join(" ", l) == label) return b; }
                var r = FindButton(d, label); if (r != null) return r;
            }
            return null;
        }

        // ---------------- the pipe (called from Pipe() while the test copy runs)
        static void Pipe12()
        {
            Ok(Family.Send("Capture", "open library", 3000) == "ok", "pipe: open library");
            var menu = Family.Send("Capture", "menu", 3000) ?? ""; Ok(menu.Contains("\"id\":\"library\""), "pipe: the menu has Capture library");
            Ok(Family.Send("Capture", "invoke library", 3000) == "ok", "pipe: invoke library");
            var ping = Family.Send("Capture", "ping", 3000) ?? ""; Ok(ping.Contains("\"version\":\"" + HallowCapture.Program.Version + "\""), "pipe: version " + HallowCapture.Program.Version);
        }
    }
}
