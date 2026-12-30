// Hallow Capture unit tests. Strict rules: the real clipboard is never touched (a MemoryClipboard stands in everywhere), no global
// hotkey is ever registered (HALLOW_CAPTURE_TESTDIR = test mode), screen captures come from a made-up screen or a test window placed
// off-screen, and every file a test writes is deleted again (by name - never a recursive delete).
//   tests\CaptureTests.exe     everything
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir;
        static readonly List<string> made = new List<string>();   // files to delete at the end

        [STAThread]
        public static int Main(string[] args)
        {
            Dir = Path.Combine(Path.GetTempPath(), "HallowCaptureTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_CAPTURE_TESTDIR", Dir);
            Directory.CreateDirectory(Dir);
            try
            {
                Privacy(); Secrets(); Store(); History(); Editor(); HotkeyDefaults(); Names(); Bitmaps(); Overlay(); Theme(); WindowCapture(); OcrTest(); StatusNoLeak();
                New11();   // tests\CaptureTests11.cs
                New12();   // tests\CaptureTests12.cs
                New121();   // testsCaptureTests121.cs
                New13();   // tests\CaptureTests13.cs
                New14();   // tests\CaptureTests14.cs
                New141();   // tests\CaptureTests141.cs
                New15();   // tests\CaptureTests15.cs
                New16();   // tests\CaptureTests16.cs
                New17();   // tests\CaptureTests17.cs
                New18();   // tests\CaptureTests18.cs
                Pipe();
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Cleanup();
            Ok(Updater.Ver(new Version(1, 4)) == "1.4" && Updater.Ver(new Version(1, 4, 1)) == "1.4.1" && Updater.Ver(new Version(1, 4, 0)) == "1.4", "1.4.2: update prompts show the full version number (1.4 -> 1.4, 1.4.1 -> 1.4.1, 1.4.0 -> 1.4)");
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static ClipSnapshot Text(string t) { return new ClipSnapshot { Text = t, Formats = new List<string> { "CF_UNICODETEXT" }, Owner = "notepad" }; }

        // ---------------- privacy filters: formats, process names, pause
        static void Privacy()
        {
            var s = Text("hello"); Ok(ClipPrivacy.SkipReason(s, false) == null, "plain text from Notepad is kept");
            s = Text("x"); s.Formats.Add("ExcludeClipboardContentFromMonitorProcessing"); Ok(ClipPrivacy.SkipReason(s, false) != null, "ExcludeClipboardContentFromMonitorProcessing: skipped");
            s = Text("x"); s.Formats.Add("Clipboard Viewer Ignore"); Ok(ClipPrivacy.SkipReason(s, false) != null, "Clipboard Viewer Ignore: skipped");
            s = Text("x"); s.Formats.Add("CanIncludeInClipboardHistory"); s.Markers["CanIncludeInClipboardHistory"] = BitConverter.GetBytes(0); Ok(ClipPrivacy.SkipReason(s, false) != null, "CanIncludeInClipboardHistory = 0: skipped");
            s = Text("x"); s.Formats.Add("CanIncludeInClipboardHistory"); s.Markers["CanIncludeInClipboardHistory"] = BitConverter.GetBytes(1); Ok(ClipPrivacy.SkipReason(s, false) == null, "CanIncludeInClipboardHistory = 1: kept");
            s = Text("x"); s.Markers["ExcludeClipboardContentFromMonitorProcessing"] = new byte[0]; s.Formats.Clear(); Ok(ClipPrivacy.SkipReason(s, false) != null, "exclude marker seen through its data too");
            foreach (var p in new[] { "KeePass", "KeePassXC", "1Password", "Bitwarden", "NordPass", "HallowKeys", "HallowAuthenticator", "LastPass", "keepass.exe", "1Password-BrowserSupport" })
            { s = Text("x"); s.Owner = p.ToLowerInvariant(); Ok(ClipPrivacy.SkipReason(s, false) != null, "copied from " + p + ": skipped"); }
            foreach (var p in new[] { "notepad", "chrome", "code", "explorer", "hallowcapture", null })
            { s = Text("x"); s.Owner = p; Ok(ClipPrivacy.SkipReason(s, false) == null, "copied from " + (p ?? "(unknown)") + ": kept"); }
            Ok(ClipPrivacy.SkipReason(Text("x"), true) == "history is paused", "paused: nothing kept");
        }

        // ---------------- "looks like a password or code"
        static void Secrets()
        {
            foreach (var t in new[] { "123456", "4839", "12345678", "123 456", "123-456", " 654321 ", "Tr0ub4dor&3", "xK9#mP2$vL", "P@ssw0rd!2026", "ghp_A1b2C3d4E5f6G7h8I9j0KlMn", "sk-9fJ2kL0pQ7rT3vX8zB4n" })
                Ok(ClipPrivacy.LooksSecret(t), "looks secret: " + t.Trim());
            foreach (var t in new[] { "hello world", "Programming", "https://example.com/a?b=1&c=Z9", "user@example.com", @"C:\Users\x\file.txt", "#2EC4B6", "3.14159", "123", "1234567890123", "hunter2", "Meet at 9pm", "line one\nline two", "the-quick-brown-fox", "" })
                Ok(!ClipPrivacy.LooksSecret(t), "not secret: " + (t.Length == 0 ? "(empty)" : t.Replace("\n", "\\n")));
            Ok(ClipPrivacy.Entropy("aaaa") == 0 && ClipPrivacy.Entropy("abcd") > 1.99, "entropy maths");
        }

        // ---------------- the encrypted store: DPAPI round trip, limits, pin, search
        static DateTime now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
        static void Store()
        {
            var dir = Path.Combine(Dir, "store1");
            var st = new ClipStore(dir, () => now);
            var secretText = "Unique-plain-marker-QZX-7781 ok";
            st.Add(Text(secretText));
            var png = Img.Encode(Img.Synthetic(64, 40), "png", 90);
            st.Add(new ClipSnapshot { Png = png, ImageW = 64, ImageH = 40, Formats = new List<string> { "PNG" } });
            st.Add(new ClipSnapshot { Files = new List<string> { @"C:\a\b.txt", @"C:\a\c.txt" }, Formats = new List<string> { "CF_HDROP" } });
            st.Save();
            var index = File.ReadAllBytes(Path.Combine(dir, "index.bin"));
            Ok(!Encoding.UTF8.GetString(index).Contains("QZX") && !Encoding.Unicode.GetString(index).Contains("QZX"), "index.bin is encrypted (no plain text in it)");
            var imgFile = Directory.GetFiles(dir, "img-*.bin").FirstOrDefault();
            Ok(imgFile != null && !File.ReadAllBytes(imgFile).Take(8).SequenceEqual(png.Take(8)), "the picture is stored encrypted (no PNG header)");
            var st2 = new ClipStore(dir, () => now); st2.Load();
            Ok(st2.Items.Count == 3 && st2.Items[2].Text == secretText && st2.Items[0].Kind == "files" && st2.Items[1].Kind == "image", "DPAPI round trip: items and order come back");
            Ok(st2.Image(st2.Items[1]) != null && st2.Image(st2.Items[1]).SequenceEqual(png), "DPAPI round trip: the picture comes back byte for byte");
            bool otherKeyFails; try { System.Security.Cryptography.ProtectedData.Unprotect(index, null, System.Security.Cryptography.DataProtectionScope.CurrentUser); otherKeyFails = false; } catch { otherKeyFails = true; }
            Ok(otherKeyFails, "the index can't be opened without Hallow Capture's own entropy");
            File.WriteAllBytes(Path.Combine(dir, "index.bin"), new byte[] { 1, 2, 3 });
            var st3 = new ClipStore(dir, () => now); st3.Load(); Ok(st3.Items.Count == 0, "a damaged index starts empty instead of crashing");

            // limits
            var lim = new ClipStore(Path.Combine(Dir, "store2"), () => now) { MaxItems = 5 };
            for (int i = 0; i < 3; i++) { lim.Add(Text("item " + i)); now = now.AddSeconds(1); }
            lim.Pin(lim.Items.Last().Id, true);
            for (int i = 3; i < 9; i++) { lim.Add(Text("item " + i)); now = now.AddSeconds(1); }
            Ok(lim.Items.Count == 6 && lim.Items.Any(x => x.Text == "item 0" && x.Pinned) && lim.Items.Count(x => !x.Pinned) == 5 && lim.Items[0].Text == "item 8", "max items: newest 5 kept, the pinned one stays too");
            lim.Add(Text("item 5")); Ok(lim.Items[0].Text == "item 5" && lim.Items.Count(x => x.Text == "item 5") == 1, "copying the same thing again moves it to the top (no duplicate)");
            var v = lim.View(""); Ok(v[0].Pinned && v[0].Text == "item 0", "pinned items are listed first");
            Ok(lim.View("ITEM 7").Count == 1 && lim.View("nothing like it").Count == 0, "search is case-insensitive");
            Ok(lim.Delete(lim.View("item 7")[0].Id) && lim.View("item 7").Count == 0, "delete one item");
            var n = lim.Clear(); Ok(n > 0 && lim.Items.Count == 1 && lim.Items[0].Pinned, "clear all keeps pinned items");
            // age
            var age = new ClipStore(Path.Combine(Dir, "store3"), () => now) { MaxDays = 30 };
            age.Add(Text("old one")); age.Add(Text("kept, pinned")); age.Pin(age.Items[0].Id, true);
            now = now.AddDays(31); age.Prune();
            Ok(age.Items.Count == 1 && age.Items[0].Pinned, "max age: 31-day-old items go, pinned stay");
            // secrets forgotten after a minute
            var sec = new ClipStore(Path.Combine(Dir, "store4"), () => now);
            var code = sec.Add(Text("483920")); sec.Add(Text("a normal sentence to keep"));
            Ok(code.Secret, "a 6-digit code is flagged");
            now = now.AddSeconds(59); sec.Prune(); Ok(sec.Items.Any(x => x.Text == "483920"), "code still there after 59 s");
            now = now.AddSeconds(2); sec.Prune(); Ok(!sec.Items.Any(x => x.Text == "483920") && sec.Items.Count == 1, "code forgotten after a minute");
            var keep = new ClipStore(Path.Combine(Dir, "store5"), () => now) { ForgetSecrets = false };
            keep.Add(Text("483920")); now = now.AddMinutes(5); keep.Prune(); Ok(keep.Items.Count == 1, "with the option off, codes are kept");
        }

        class FakePaster : IPaster { public IntPtr Last; public int Count; public bool Paste(IntPtr t) { Last = t; Count++; return true; } }
        static void History()
        {
            var clip = new MemoryClipboard(); var st = new ClipStore(Path.Combine(Dir, "hist"), () => now); var paster = new FakePaster(); bool paused = false;
            var h = new ClipHistory(clip, st, paster) { Paused = () => paused };
            clip.Put(Text("first copy")); Ok(h.OnClipboardChanged() != null && st.Items.Count == 1, "a change is kept");
            var priv = Text("private one"); priv.Formats.Add("ExcludeClipboardContentFromMonitorProcessing"); clip.Put(priv);
            Ok(h.OnClipboardChanged() == null && st.Items.Count == 1 && h.LastSkip == "marked private by the app", "a private copy is not kept");
            var kp = Text("pw"); kp.Owner = "keepassxc"; clip.Put(kp); Ok(h.OnClipboardChanged() == null && h.LastSkip == "copied from a password manager", "a KeePassXC copy is not kept");
            paused = true; clip.Put(Text("while paused")); Ok(h.OnClipboardChanged() == null && st.Items.Count == 1, "nothing kept while paused"); paused = false;
            var rich = new ClipSnapshot { Text = "bold text", Rtf = @"{\rtf1 \b bold\b0 text}", Html = "<b>bold</b> text", Formats = new List<string> { "CF_UNICODETEXT", "Rich Text Format", "HTML Format" }, Owner = "winword" };
            clip.Put(rich); var ri = h.OnClipboardChanged(); Ok(ri != null && ri.Rtf != null && ri.Html != null, "rich text keeps its RTF and HTML");
            var target = new IntPtr(0x1234);
            Ok(h.Paste(st.Items.First(x => x.Text == "first copy"), false, target) && paster.Count == 1 && paster.Last == target && clip.Current.Text == "first copy", "paste: on the clipboard, then Ctrl+V to the window you were in");
            Ok(st.Items[0].Text == "first copy", "a pasted item moves to the top");
            Ok(h.OnClipboardChanged() == null && h.LastSkip == "our own paste", "our own paste isn't added again");
            h.Paste(ri, true, IntPtr.Zero); Ok(clip.Current.Text == "bold text" && clip.Current.Rtf == null && clip.Current.Html == null && paster.Count == 1, "paste as plain text drops RTF / HTML (and IntPtr.Zero only copies)");
        }

        // ---------------- editor: pixelate / blur are destructive in the saved PNG, crop, undo / redo
        static BitmapSource Noise(int w, int h, int seed)
        {
            var r = new Random(seed); var px = new byte[w * h * 4]; r.NextBytes(px); for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            return Img.Make(w, h, px);
        }
        static void Editor()
        {
            var src = Noise(96, 64, 7); var orig = Img.Pixels(src);
            var region = new PxRect(16, 8, 48, 40);
            var p = EditOps.Pixelate(orig, 96, 64, region, 8);
            bool uniform = true;
            for (int by = 8; by < 48; by += 8) for (int bx = 16; bx < 64; bx += 8)
                {
                    int i0 = (by * 96 + bx) * 4;
                    for (int y = by; y < by + 8; y++) for (int x = bx; x < bx + 8; x++) { int i = (y * 96 + x) * 4; if (p[i] != p[i0] || p[i + 1] != p[i0 + 1] || p[i + 2] != p[i0 + 2]) uniform = false; }
                }
            Ok(uniform, "pixelate: every 8x8 block inside is one colour");
            bool outside = true; for (int y = 0; y < 64; y++) for (int x = 0; x < 96; x++) if (!region.Contains(x, y)) { int i = (y * 96 + x) * 4; if (p[i] != orig[i] || p[i + 1] != orig[i + 1]) outside = false; }
            Ok(outside, "pixelate: nothing outside the region changes");

            var doc = new EditorDoc(src);
            doc.Add(new Annot { Kind = "arrow", Color = Colors.Red, X1 = 2, Y1 = 60, X2 = 30, Y2 = 62 });
            doc.Pixelate(region);
            var file = Path.Combine(Dir, "editor-test.png"); made.Add(file);
            File.WriteAllBytes(file, Img.Encode(doc.Render(), "png", 90));
            doc.Undo();   // undo in the editor doesn't bring the pixels back into the saved file
            var saved = Img.Pixels(Img.Load(file));
            int blockStart = (8 * 96 + 16) * 4; bool savedUniform = true; int diffs = 0;
            for (int y = 8; y < 16; y++) for (int x = 16; x < 24; x++) { int i = (y * 96 + x) * 4; if (saved[i] != saved[blockStart] || saved[i + 1] != saved[blockStart + 1] || saved[i + 2] != saved[blockStart + 2]) savedUniform = false; if (saved[i] != orig[i]) diffs++; }
            Ok(savedUniform && diffs > 50, "saved PNG: the pixelated block is one flat colour - the original pixels are gone");
            // the saved file has no way back: no other frame, no metadata copy of the original
            var dec = BitmapDecoder.Create(new Uri(file), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Ok(dec.Frames.Count == 1, "saved PNG has one frame only (no hidden original)");
            Ok(doc.Cur.Annots.Count == 1 && doc.CanRedo, "undo goes back in the editor (before saving again)");
            doc.Redo(); Ok(doc.Cur.Px != Img.Pixels(src) && EditOps.Pixelate(orig, 96, 64, region, EditOps.BlockFor(96, 64)).SequenceEqual(doc.Cur.Px), "redo brings the pixelation back");

            var b = EditOps.Blur(orig, 96, 64, region, 8);
            double varO = 0, varB = 0; int cnt = 0;
            for (int y = region.Y; y < region.Bottom; y++) for (int x = region.X + 1; x < region.Right; x++) { int i = (y * 96 + x) * 4; varO += Math.Abs(orig[i] - orig[i - 4]); varB += Math.Abs(b[i] - b[i - 4]); cnt++; }
            Ok(varB < varO / 4, "blur smooths the region heavily (neighbour difference " + Math.Round(varB / cnt, 1) + " vs " + Math.Round(varO / cnt, 1) + ")");

            var d2 = new EditorDoc(src);
            d2.Add(new Annot { Kind = "step", Color = Colors.Red, X1 = 50, Y1 = 30, Number = d2.NextStep });
            d2.Add(new Annot { Kind = "step", Color = Colors.Red, X1 = 60, Y1 = 30, Number = d2.NextStep });
            Ok(d2.Cur.Annots.Last().Number == 2, "step markers number themselves 1, 2, ...");
            d2.Crop(new PxRect(40, 20, 40, 30));
            Ok(d2.Cur.W == 40 && d2.Cur.H == 30 && Math.Abs(d2.Cur.Annots[0].X1 - 10) < 0.01 && Math.Abs(d2.Cur.Annots[0].Y1 - 10) < 0.01, "crop: new size, marks move with the picture");
            d2.Add(new Annot { Kind = "text", Color = Colors.White, X1 = 2, Y1 = 2, Text = "hi" });
            d2.Add(new Annot { Kind = "highlight", Color = Colors.Yellow, Points = new List<Point> { new Point(0, 0), new Point(20, 5) } });
            d2.Add(new Annot { Kind = "rect", Color = Colors.Blue, X1 = 1, Y1 = 1, X2 = 30, Y2 = 20 });
            var r = d2.Render(); Ok(r.PixelWidth == 40 && r.PixelHeight == 30, "render flattens marks at the picture's size");
            int undos = 0; while (d2.CanUndo) { d2.Undo(); undos++; }
            Ok(undos == 6 && d2.Cur.W == 96 && d2.Cur.Annots.Count == 0, "undo all the way back (6 steps)");
            while (d2.CanRedo) d2.Redo(); Ok(d2.Cur.W == 40 && d2.Cur.Annots.Count == 5, "redo all the way forward");
        }

        // ---------------- hotkeys vs Windows' Print Screen setting (read only)
        static void HotkeyDefaults()
        {
            var on = Hotkeys.Defaults(true); var off = Hotkeys.Defaults(false);
            Ok(on["region"] == "Ctrl+PrtSc" && on["window"] == "Ctrl+Shift+PrtSc" && on["screen"] == "Ctrl+Alt+PrtSc", "PrtSc opens Snipping Tool: Ctrl+PrtSc / Ctrl+Shift+PrtSc / Ctrl+Alt+PrtSc");
            Ok(off["region"] == "PrtSc" && off["window"] == "Ctrl+Shift+PrtSc" && off["screen"] == "Ctrl+Alt+PrtSc", "PrtSc free: plain PrtSc for a region");
            Ok(on["history"] == "Ctrl+Alt+V" && off["history"] == "Ctrl+Alt+V", "clipboard history: Ctrl+Alt+V (Win+V stays Windows')");
            Ok(on.Values.Concat(off.Values).All(k => !k.Contains("Win")), "no default uses the Windows key");
            Ok(on.Values.Concat(off.Values).Where(k => k != "").All(k => Hotkey.ReservedReason(Hotkey.Parse(k)) == null), "no default is a Windows-reserved key");
            Ok(!on.Values.Contains("Ctrl+Alt+S") && !on.Values.Contains("Ctrl+Alt+P") && !on.Values.Contains("Ctrl+Alt+R") && !on.Values.Contains("Ctrl+Alt+B"), "no clash with Hallow Clips' Ctrl+Alt+S / R / P / B");
            Environment.SetEnvironmentVariable("HALLOW_CAPTURE_TEST_PRTSC", "1"); Ok(Hotkeys.ReadPrintScreenSetting(), "setting on is read as on");
            Environment.SetEnvironmentVariable("HALLOW_CAPTURE_TEST_PRTSC", "0"); Ok(!Hotkeys.ReadPrintScreenSetting(), "setting off is read as off");
            Environment.SetEnvironmentVariable("HALLOW_CAPTURE_TEST_PRTSC", null);
            var s = new CaptureSettings(); s.Fix();
            Ok(Hotkeys.Effective(s, "region", false) == "PrtSc" && Hotkeys.Effective(s, "region", true) == "Ctrl+PrtSc", "effective key follows the setting until you choose your own");
            s.Keys["region"] = "Ctrl+Shift+F9"; Ok(Hotkeys.Effective(s, "region", true) == "Ctrl+Shift+F9", "your own key wins");
            s.Keys["history"] = ""; Ok(Hotkeys.Effective(s, "history", true) == "", "an empty key means none");
            foreach (var k in new[] { "Ctrl+PrtSc", "Ctrl+Shift+PrtSc", "Ctrl+Alt+V", "Alt+Shift+F11", "PrtSc", "Ctrl+Alt+7" })
                Ok(Hotkey.Parse(k).ToString() == k, "parse / print round trip: " + k);
            Ok(Hotkey.Parse("Ctrl+Nope").IsNone && Hotkey.Parse("").IsNone && Hotkey.Parse("Ctrl+A+B").IsNone, "bad keys parse as none");
            Ok(Hotkey.ReservedReason(Hotkey.Parse("Win+Shift+S")) != null && Hotkey.ReservedReason(Hotkey.Parse("Win+V")) != null && Hotkey.ReservedReason(Hotkey.Parse("Alt+PrtSc")) != null && Hotkey.ReservedReason(Hotkey.Parse("A")) != null, "Windows' own keys and bare letters are refused");
            Ok(Hotkey.Parse("Ctrl+PrtSc").Vk == 0x2C && Hotkey.Parse("Ctrl+PrtSc").Mods == Hotkey.Ctrl, "Ctrl+PrtSc = VK_SNAPSHOT + MOD_CONTROL");
        }

        // ---------------- file naming and the save folder
        static void Names()
        {
            var t = new DateTime(2026, 11, 27, 14, 3, 5);
            Ok(Naming.FileName(t, "png") == "Capture 2026-11-27 14-03-05.png" && Naming.FileName(t, "jpg") == "Capture 2026-11-27 14-03-05.jpg", "file name: Capture yyyy-MM-dd HH-mm-ss");
            Ok(Naming.Folder(@"C:\R", t) == @"C:\R\2026-11", "one folder per month");
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\R\2026-11\Capture 2026-11-27 14-03-05.png", @"C:\R\2026-11\Capture 2026-11-27 14-03-05 (2).png" };
            Ok(Naming.Unique(@"C:\R", t, "png", taken.Contains) == @"C:\R\2026-11\Capture 2026-11-27 14-03-05 (3).png", "two in the same second get (2), (3)");
            var keep = Environment.GetEnvironmentVariable("HALLOW_CAPTURE_TESTDIR");
            Environment.SetEnvironmentVariable("HALLOW_CAPTURE_TESTDIR", null);
            var root = Paths.DefaultSaveRoot; var up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Environment.SetEnvironmentVariable("HALLOW_CAPTURE_TESTDIR", keep);
            Ok(root == Path.Combine(up, "Hallow Captures"), "default save folder: %USERPROFILE%\\Hallow Captures");
            Ok(!Naming.LikelyProtected(root), "the default folder isn't one Controlled folder access guards");
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); var pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            Ok(Naming.LikelyProtected(Path.Combine(docs, "Shots")) && Naming.LikelyProtected(pics), "Documents and Pictures are flagged as protected");
            var msg = Naming.SaveError(Path.Combine(pics, "x.png"), new UnauthorizedAccessException("Access to the path is denied."));
            Ok(msg.Contains("Hallow Guard") && msg.Contains("Allow"), "a blocked save in a protected folder points at Hallow Guard's Allow helper");
            Ok(Naming.SaveError(@"D:\x\y.png", new IOException("disk full")).Contains("disk full"), "other save errors say what happened");
            var cs = new CaptureSettings(); cs.Fix();
            Ok(cs.AutoCopy && cs.AutoSave && cs.Format == "png" && cs.MaxItems == 200 && cs.MaxDays == 30 && cs.ForgetSecrets && cs.HistoryOn && !cs.HistoryPaused, "defaults: auto-copy, auto-save, PNG, 200 items, 30 days, forget codes");
            Ok(cs.Count(t) == 1 && cs.Count(t) == 2 && cs.Today(t) == 2 && cs.Today(t.AddDays(1)) == 0 && cs.Count(t.AddDays(1)) == 1, "captures today counts per day");
        }

        static void Bitmaps()
        {
            var syn = new SyntheticScreen(1280, 720);
            Ok(syn.Monitors().Count == 2 && syn.Monitors().Count(m => m.Primary) == 1 && syn.Virtual.W == 1280, "made-up screen: two monitors");
            var g = syn.Grab(new PxRect(600, 100, 200, 100)); Ok(g.PixelWidth == 200 && g.PixelHeight == 100, "grab a part across the monitor edge");
            Ok(syn.Grab(new PxRect(5000, 0, 10, 10)) == null, "grab outside the screen gives nothing");
            var black = Img.Make(50, 50, Enumerable.Range(0, 50 * 50 * 4).Select(i => i % 4 == 3 ? (byte)255 : (byte)0).ToArray());
            Ok(Img.IsBlank(black) && Img.DarkShare(black) > 0.99 && !Img.IsBlank(g), "an all-black picture (exclusive full screen) is spotted");
            var rc = Img.RoundCorners(Img.Synthetic(100, 80), 8);
            Ok(Img.PixelAt(rc, 0, 0).A == 0 && Img.PixelAt(rc, 99, 79).A == 0 && Img.PixelAt(rc, 50, 40).A == 255 && Img.PixelAt(rc, 8, 0).A == 255, "rounded corners are transparent, the rest opaque");
            var jpg = Img.Encode(rc, "jpg", 90); var back = Img.Decode(jpg);
            Ok(back.PixelWidth == 100 && Img.PixelAt(back, 0, 0).R > 200, "JPG: transparent corners become white");
            Ok(Img.Shrink(Img.Synthetic(1000, 500), 200).PixelWidth == 200, "shrink for thumbnails");
        }

        static void Overlay()
        {
            var syn = new SyntheticScreen(1280, 720);
            var o = new CaptureOverlay(syn, OverlayMode.Region, null);
            o.Freeze(new List<WinInfo> { new WinInfo { Bounds = new PxRect(77, 86, 461, 360), Title = "A" } });
            Ok(o.Frozen.PixelWidth == 1280 && o.Mons.Count == 2, "freeze grabs the whole virtual desktop once");
            var full = syn.Grab(syn.Virtual);
            Ok(o.ColorAt(300, 200) == Color.FromRgb(Img.PixelAt(full, 300, 200).R, Img.PixelAt(full, 300, 200).G, Img.PixelAt(full, 300, 200).B), "loupe colour = the frozen pixel");
            var a = o.Around(0, 0, 17); Ok(a.PixelWidth == 17 && Img.PixelAt(a, 0, 0) == Colors.Black, "loupe: 17x17 cells, black outside the screen");
            o.Dragging = true; o.Sx = 600; o.Sy = 100; o.Cx = 700; o.Cy = 150; Ok(o.Selection.W == 100 && o.Selection.H == 50, "a drag across two monitors is one region");
            o.Dragging = false; o.Cx = 100; o.Cy = 100;
            Ok(WindowList.At(o.Wins, 100, 100).Title == "A" && WindowList.At(o.Wins, 10, 10) == null, "the window under the pointer");
        }

        static void Theme()
        {
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; bool ok;
                try { Program.LoadTheme(app); ok = app.Resources.MergedDictionaries.Count == 1 && app.TryFindResource("Btn") != null; } catch (Exception e) { Console.WriteLine(e.Message); ok = false; }
                Ok(ok, "Theme.xaml loads (" + (light ? "light" : "dark") + ")");
            }
            Look.IsLight = false; Program.LoadTheme(app);
            Ok(Icons.Has("tool-arrow") && Icons.Has("crop-simple") && Icons.Get(Icons.ForLabel("Pixelate")) != null && Icons.Get(Icons.ForLabel("OCR")) != null, "every editor / card icon is there");
        }

        // ---------------- a known test window, placed off-screen, captured through PrintWindow
        static void Pump() { var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f); }
        // a plain Win32 (WinForms) window: it paints itself when PrintWindow asks, even off-screen. (WPF doesn't render a window
        // that's on no monitor, so a WPF window can't be the test target.) It's shown without taking focus.
        class TestForm : System.Windows.Forms.Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override System.Windows.Forms.CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000; return p; } }   // WS_EX_NOACTIVATE
            protected override void OnPaint(System.Windows.Forms.PaintEventArgs e)
            {
                e.Graphics.Clear(System.Drawing.Color.FromArgb(0x12, 0xAB, 0x34));
                e.Graphics.FillRectangle(System.Drawing.Brushes.Navy, ClientSize.Width - 40, ClientSize.Height - 40, 40, 40);
                e.Graphics.DrawString("HALLOW TEST", new System.Drawing.Font("Segoe UI", 14), System.Drawing.Brushes.White, 10, 10);
            }
        }
        static void WindowCapture()
        {
            var f = new TestForm { FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(-20000, -20000), Size = new System.Drawing.Size(320, 200), ShowInTaskbar = false, Text = "HallowCaptureTestWindow" };
            f.Show(); for (int i = 0; i < 5; i++) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(20); }
            var h = f.Handle;
            PxRect frame; var b = WindowGrab.Capture(h, out frame);
            Ok(b != null && b.PixelWidth == 320 && b.PixelHeight == 200, "PrintWindow captured the off-screen test window (320 x 200)");
            if (b != null)
            {
                var c = Img.PixelAt(b, 160, 100); var n = Img.PixelAt(b, 300, 180);
                Ok(c == Color.FromRgb(0x12, 0xAB, 0x34) && n == Color.FromRgb(0, 0, 0x80), "the captured pixels are the test window's own (" + Img.Hex(c) + ", " + Img.Hex(n) + ")");
                var r = Img.RoundCorners(b, WindowGrab.CornerRadius(h, 1));
                Ok(r.PixelWidth == 320, "corner rounding keeps the size");
            }
            Ok(!WindowList.Snapshot().Any(x => x.Handle == h), "our own windows never show up as capture targets");
            f.Close(); f.Dispose();
        }

        static void OcrTest()
        {
            if (!Ocr.Available) { Console.WriteLine("skip OCR (no OCR language installed)"); return; }
            var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 420, 90)); dc.DrawText(Img.Text("Hallow Capture 2026", 34, Brushes.Black, false), new Point(14, 18)); }
            var rtb = new RenderTargetBitmap(420, 90, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
            string text = null; try { text = Ocr.Read(Img.Normalize(rtb, true)); } catch (Exception e) { Console.WriteLine("OCR error: " + e.Message); }
            Ok(text != null && text.Contains("Hallow") && text.Contains("2026"), "Windows OCR reads a rendered picture (" + (text ?? "null") + ")");
        }

        // ---------------- status: counts and settings only
        static void StatusNoLeak()
        {
            var c = new Controller(false);
            c.Store.Items.Clear();
            c.Store.Add(Text("TOP-SECRET-CLIP-q8w7e6")); c.Store.Add(new ClipSnapshot { Files = new List<string> { @"C:\Secret\plan-zz91.docx" }, Formats = new List<string> { "CF_HDROP" } });
            var json = c.StatusJson();
            Ok(json.Contains("\"historyCount\":2") && json.Contains("\"capturesToday\"") && json.Contains("\"paused\":false") && json.Contains("\"hotkeys\""), "status has counts, paused and hotkeys");
            Ok(!json.Contains("TOP-SECRET") && !json.Contains("plan-zz91") && !json.Contains("Secret") && !json.Contains("history\\\\"), "status has no clipboard text, file names or history path");
            var menu = Family.Json(new Dictionary<string, object> { { "app", "Capture" }, { "items", c.MenuItems() } });
            Ok(menu.Contains("\"id\":\"region\"") && menu.Contains("\"id\":\"pause\"") && menu.Contains("\"checked\":false") && menu.Contains("\"id\":\"-\""), "Hub menu: same shape as Mixer / Clips (id, label, checked, separators)");
        }

        // ---------------- the family pipe against a test copy of the app (test mode: made-up screen, memory clipboard, no hotkeys)
        static void Pipe()
        {
            // a history with a secret in it, written before the app starts
            var st = new ClipStore(Paths.HistoryDir, null); st.Add(Text("PIPE-SECRET-TEXT-x1y2")); st.Save();
            var exe = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName)), "HallowCapture.exe");
            if (!File.Exists(exe)) { Ok(false, "HallowCapture.exe is built"); return; }
            var psi = new ProcessStartInfo(exe, "--tray") { UseShellExecute = false };
            psi.EnvironmentVariables["HALLOW_CAPTURE_TESTDIR"] = Dir;
            var p = Process.Start(psi);
            try
            {
                string ping = null; for (int i = 0; i < 40 && ping == null; i++) { ping = Family.Send("Capture", "ping", 2000); if (ping == null) Thread.Sleep(250); }
                Ok(ping != null && ping.StartsWith("ok ") && ping.Contains("\"app\":\"Capture\""), "pipe: ping");
                Ok(Family.PipeName("Capture").Contains(".test"), "test copy uses its own pipe name (Hub never sees it)");
                var status = Family.Send("Capture", "status", 5000) ?? "";
                Ok(status.StartsWith("ok ") && status.Contains("\"historyCount\":1"), "pipe: status counts the history");
                Ok(!status.Contains("PIPE-SECRET"), "pipe: status never contains clipboard text");
                var cap = Family.Send("Capture", "capture screen", 10000) ?? "";
                Ok(cap.StartsWith("ok ") && cap.Contains("\"saved\":true") && cap.Contains("\"name\":\"Capture "), "pipe: capture screen saves a picture (" + cap + ")");
                var files = Directory.Exists(Path.Combine(Dir, "Hallow Captures")) ? Directory.GetFiles(Path.Combine(Dir, "Hallow Captures"), "Capture *.png", SearchOption.AllDirectories) : new string[0];
                made.AddRange(files);
                Ok(files.Length == 1 && Img.Load(files[0]).PixelWidth == 640, "the capture is the made-up screen (640 px monitor), saved in the test folder");
                var reg = Family.Send("Capture", "capture region", 10000) ?? ""; Ok(reg.StartsWith("ok ") && reg.Contains("\"started\":true"), "pipe: capture region");
                var w = Family.Send("Capture", "capture window delay 0", 10000) ?? ""; Ok(w.StartsWith("ok "), "pipe: capture window");
                Ok((Family.Send("Capture", "capture sideways", 3000) ?? "").StartsWith("error "), "pipe: a wrong mode is an error");
                Ok((Family.Send("Capture", "capture screen delay 99", 3000) ?? "").StartsWith("error "), "pipe: delay over 30 s is an error");
                var menu = Family.Send("Capture", "menu", 3000) ?? ""; Ok(menu.StartsWith("ok {") && menu.Contains("\"app\":\"Capture\"") && menu.Contains("\"items\""), "pipe: menu for Hub's tray icon");
                Ok(Family.Send("Capture", "invoke pause", 3000) == "ok", "pipe: invoke pause");
                Thread.Sleep(900);
                var sj = File.Exists(Path.Combine(Dir, "status.json")) ? File.ReadAllText(Path.Combine(Dir, "status.json")) : "";
                Ok(sj.Contains("\"paused\":true") && sj.Contains("\"capturesToday\":3") && !sj.Contains("PIPE-SECRET"), "status.json: paused, 3 captures today, no clipboard text");
                Ok((Family.Send("Capture", "pause off", 3000) ?? "").Contains("\"paused\":false"), "pipe: pause off");
                Ok((Family.Send("Capture", "invoke nope", 3000) ?? "").StartsWith("error "), "pipe: unknown menu item is an error");
                Ok((Family.Send("Capture", "frobnicate", 3000) ?? "") == "error unknown command", "pipe: unknown command");
                var note = Path.Combine(Dir, "notice.log"); Ok(!File.Exists(note) || !File.ReadAllText(note).Contains("PIPE-SECRET"), "notices never show clipboard text");
                Pipe11();   // 1.1: scrolling capture and recording through the pipe (test mode: a made-up page / screen)
                Pipe12();   // 1.2: the library through the pipe
                Ok(Family.Send("Capture", "quit", 3000) == "ok", "pipe: quit");
                Ok(p.WaitForExit(8000), "the test copy exits after quit");
                // the region / window / scrolling test captures (made-up screen) go too
                files = Directory.GetFiles(Path.Combine(Dir, "Hallow Captures"), "Capture *.png", SearchOption.AllDirectories);
                Ok(files.Length == 4, "region, window and scrolling captures were saved in the test folder too");
                made.AddRange(files);
                made.AddRange(Directory.GetFiles(Path.Combine(Dir, "Hallow Captures"), "Recording *.*", SearchOption.AllDirectories));
            }
            finally { if (!p.HasExited) { try { p.Kill(); } catch { } Console.WriteLine("note: test copy had to be stopped"); } }
        }

        // deletes what the tests made, by name, then the empty folders (never a recursive delete)
        static void Cleanup()
        {
            foreach (var f in made.Distinct()) try { if (File.Exists(f)) File.Delete(f); } catch { }
            Cleanup12();
            foreach (var sub in new[] { "store1", "store2", "store3", "store4", "store5", "store6", "store7", "hist", "hist16", "history" })
            {
                var d = Path.Combine(Dir, sub); if (!Directory.Exists(d)) continue;
                foreach (var f in Directory.GetFiles(d, "*.bin").Concat(Directory.GetFiles(d, "*.tmp"))) try { File.Delete(f); } catch { }
                try { Directory.Delete(d, false); } catch { }
            }
            foreach (var f in new[] { "settings.json", "settings.json.tmp", "status.json", "status.json.tmp", "notice.log" }) try { var p = Path.Combine(Dir, f); if (File.Exists(p)) File.Delete(p); } catch { }
            var paste = Path.Combine(Dir, "paste");   // "paste as file" pictures
            if (Directory.Exists(paste)) { foreach (var f in Directory.GetFiles(paste, "Picture *.png")) try { File.Delete(f); } catch { } try { Directory.Delete(paste, false); } catch { } }
            var caps = Path.Combine(Dir, "Hallow Captures");
            if (Directory.Exists(caps)) { foreach (var d in Directory.GetDirectories(caps)) try { Directory.Delete(d, false); } catch { } try { Directory.Delete(caps, false); } catch { } }
            try { Directory.Delete(Dir, false); Console.WriteLine("test folder removed"); } catch { Console.WriteLine("note: test folder not empty, left at " + Dir); }
        }
    }
}
