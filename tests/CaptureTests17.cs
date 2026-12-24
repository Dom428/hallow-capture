// Hallow Capture 1.7 tests: picking the OCR language (made-up language lists; Windows' own engine only reads pictures drawn here), the
// library's text index keeping its text when the language changes, and "my own words" - made-up words only, in the test folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New17()
        {
            var src = OcrLanguages.Source; var def = OcrLanguages.DefaultSource;
            try { Languages17(); Engine17(); Index17(); Reread17(); Controller17(); ReadingPage17(); }
            finally { OcrLanguages.Source = src; OcrLanguages.DefaultSource = def; Ocr.Chosen = null; }
            WordRules17(); WordFind17(); WordStore17(); WordLeaks17(); WordsPage17(); EditorWords17();
        }
        static readonly OcrLang En17 = new OcrLang { Tag = "en-US", Name = "English (United States)" }, Sv17 = new OcrLang { Tag = "sv-SE", Name = "Swedish (Sweden)" };
        static void Langs17(params OcrLang[] l) { OcrLanguages.Source = () => l.ToList(); OcrLanguages.DefaultSource = () => En17; }

        static void Languages17()
        {
            Langs17(Sv17, En17);
            var ch = OcrLanguages.Choices(OcrLanguages.Installed(), OcrLanguages.Default(), null, null);
            Ok(ch.Count == 3 && ch[0].Tag == null && ch[0].Name == "Same as Windows (English (United States))" && ch[1].Tag == "en-US" && ch[2].Tag == "sv-SE" && OcrLanguages.IndexOf(ch, null) == 0, "1.7 language: the same as Windows comes first and is the default, then the installed ones by name");
            Ok(OcrLanguages.IndexOf(ch, "SV-se") == 2 && OcrLanguages.Current("sv-SE") == "sv-SE" && OcrLanguages.GoneNote("sv-SE", "Swedish (Sweden)") == null, "1.7 language: a picked one is used while Windows has it");
            Langs17(En17);
            var gone = OcrLanguages.GoneNote("sv-SE", "Swedish (Sweden)"); ch = OcrLanguages.Choices(OcrLanguages.Installed(), OcrLanguages.Default(), "sv-SE", "Swedish (Sweden)");
            Ok(OcrLanguages.Current("sv-SE") == "en-US" && gone.StartsWith("Swedish (Sweden) isn't installed") && !gone.Contains("\n"), "1.7 language: one that was removed falls back to Windows' own, said in one line");
            Ok(ch.Count == 3 && ch[2].Name == "Swedish (Sweden) (not installed)" && OcrLanguages.IndexOf(ch, "sv-SE") == 2, "1.7 language: and still shows as what was picked");
            OcrLanguages.Source = () => { throw new InvalidOperationException("made up"); }; OcrLanguages.DefaultSource = () => null;
            Ok(OcrLanguages.Installed().Count == 0 && OcrLanguages.Current("sv-SE") == "" && OcrLanguages.Choices(OcrLanguages.Installed(), null, null, null).Count == 1, "1.7 language: no OCR at all is no crash");
            Ok(OcrLanguages.CleanTag(" sv-SE ") == "sv-SE" && OcrLanguages.CleanTag("zh-Hans-CN") == "zh-Hans-CN" && OcrLanguages.CleanTag("../x") == null && OcrLanguages.CleanTag("") == null && OcrLanguages.CleanTag(null) == null, "1.7 language: only real language tags are taken from settings.json");
            Ok(OcrLanguages.Tidy("\u65E5 \u672C \u8A9E abc \u30C6 \u30B9 \u30C8") == "\u65E5\u672C\u8A9E abc \u30C6\u30B9\u30C8" && OcrLanguages.Tidy("two words") == "two words" && OcrLanguages.Tidy("\uAC00 \uB098") == "\uAC00 \uB098", "1.7 language: the spaces OCR puts between Chinese / Japanese characters are taken out, other spaces stay");
            var f = Path.Combine(Dir, "settings.json"); made.Add(f);
            File.WriteAllText(f, "{\"ScrollBack\":false,\"OcrSearch\":true}"); var s = CaptureSettings.Load();
            Ok(s.OcrLanguage == null && s.OcrLanguageName == null && s.OcrSearch && !s.ScrollBack, "1.7 settings: a 1.6 file loads with Windows' own language");
            s.OcrLanguage = "sv-SE"; s.OcrLanguageName = "Swedish"; s.Save(); s = CaptureSettings.Load(); Ok(s.OcrLanguage == "sv-SE" && s.OcrLanguageName == "Swedish", "1.7 settings: the picked one is kept");
            File.WriteAllText(f, "{\"OcrLanguage\":\"?? nonsense\",\"OcrLanguageName\":\"x\"}"); s = CaptureSettings.Load(); Ok(s.OcrLanguage == null && s.OcrLanguageName == null, "1.7 settings: nonsense means Windows' own");
            File.Delete(f);
        }
        static BitmapSource Drawn17(params string[] lines)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 760, 20 + lines.Length * 56)); for (int i = 0; i < lines.Length; i++) dc.DrawText(Img.Text(lines[i], 26, Brushes.Black, false), new Point(14, 14 + i * 56)); }
            var rtb = new RenderTargetBitmap(760, 20 + lines.Length * 56, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); return Img.Normalize(rtb, true);
        }
        // Windows' real engine, on pictures drawn here
        static void Engine17()
        {
            var tags = Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList();
            var none = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
            if (tags.Count == 0 || none == null) { Console.WriteLine("skip OCR language (no OCR language installed)"); return; }
            var real = new OcrLang { Tag = tags[0], Name = tags[0] }; var defTag = none.RecognizerLanguage.LanguageTag; string used;
            var pic = Drawn17("Hallow Capture 2026");
            OcrLanguages.Source = () => new List<OcrLang> { real }; OcrLanguages.DefaultSource = () => new OcrLang { Tag = defTag, Name = defTag };
            Ocr.Chosen = null; Ok(Ocr.Read(pic, out used).Contains("2026") && used == defTag, "1.7 OCR: nothing picked - Windows' own language reads (" + used + ")");
            Ocr.Chosen = real.Tag; Ok(Ocr.Read(pic, out used).Contains("2026") && used == real.Tag && Ocr.Language != null, "1.7 OCR: a picked installed language reads (" + used + ")");
            Ocr.Chosen = "qaa-ZZ"; Ok(Ocr.Read(pic, out used).Contains("2026") && used == defTag && Ocr.ReadLines(pic).Count == 1 && Ocr.Available, "1.7 OCR: one Windows doesn't have falls back instead of failing");
            OcrLanguages.Source = () => new List<OcrLang> { new OcrLang { Tag = "qaa-ZZ", Name = "Made up" } };
            Ok(Ocr.Read(pic, out used).Contains("2026") && used == defTag, "1.7 OCR: also when Windows lists it but can't start it");
            Ocr.Chosen = null;
        }

        static LibItem It17(int i) { return Library.Item(@"C:\made up\2026-12\Capture " + i + ".png", 100 + i, new DateTime(2026, 12, 1).AddHours(i)); }
        static void Index17()
        {
            var f = Path.Combine(Sub("ocr17"), "ocr.bin"); made.Add(f); made.Add(f + ".tmp");
            // a 1.6 file: no language part
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms, Encoding.UTF8)) { w.Write("HCOCR1"); w.Write(2); w.Write(It17(1).Key); w.Write("old one"); w.Write(It17(2).Key); w.Write("old two"); w.Flush(); File.WriteAllBytes(f, OcrIndex.Protect(ms.ToArray())); }
            var ix = new OcrIndex(f); ix.Load();
            Ok(ix.Count == 2 && ix.Text(It17(1)) == "old one" && ix.Others("en-US", "en-US") == 0 && ix.Waiting == 0, "1.7 index: a 1.6 index loads, read in Windows' own language");
            Ok(ix.Others("sv-SE", "en-US") == 2 && ix.Count == 2 && ix.Text(It17(2)) == "old two", "1.7 index: another language - both are counted, their text stays");
            ix.Put(It17(3), "ny text", "sv-SE"); Ok(ix.Others("sv-SE", "en-US") == 2 && ix.Others("EN-us", "en-US") == 1, "1.7 index: each text knows its language");
            ix.MarkOthers("sv-SE", "en-US"); ix.Save();
            var b = new OcrIndex(f); b.Load();
            Ok(b.Count == 3 && b.Waiting == 2 && b.Todo(It17(1)) && !b.Todo(It17(3)) && b.Text(It17(1)) == "old one" && b.Others("sv-SE", "en-US") == 0, "1.7 index: what waits to be read again is kept across a restart, with the old text");
            // the 1.6 reader stops after the entries: the first part is still what it knew
            using (var r = new BinaryReader(new MemoryStream(OcrIndex.Unprotect(File.ReadAllBytes(f))), Encoding.UTF8)) { bool ok = r.ReadString() == "HCOCR1" && r.ReadInt32() == 3; for (int i = 0; i < 3; i++) { r.ReadString(); r.ReadString(); } Ok(ok && r.ReadString() == "LANG1", "1.7 index: 1.6 can still open the file"); }
            b.Unmark(); Ok(b.Waiting == 0 && b.Others("sv-SE", "en-US") == 2 && b.Count == 3, "1.7 index: \"keep the old text\" keeps it (and the offer)");
            b.MarkOthers("sv-SE", "en-US"); Ok(b.Prune(new[] { It17(3) }) == 2 && b.Waiting == 0, "1.7 index: deleted pictures aren't waited for");
            b.Delete(); Ok(!File.Exists(f) && b.Count == 0, "1.7 index: turning text search off still deletes all of it");
        }
        static void Reread17()
        {
            var f = Path.Combine(Sub("ocr17b"), "ocr.bin"); made.Add(f); made.Add(f + ".tmp");
            var items = Enumerable.Range(0, 4).Select(It17).ToList(); var ix = new OcrIndex(f);
            for (int i = 0; i < 3; i++) ix.Put(items[i], "old " + i, "en-US");
            Ok(OcrIndexer.Todo(items, ix).Count == 1, "1.7 read again: a new language alone reads only the new picture");
            ix.MarkOthers("sv-SE", "en-US"); var tiny = Img.Make(4, 4, new byte[64]); string now = null; var seen = new List<string>();
            var x = new OcrIndexer { SaveEvery = 1, Load = p => { now = Path.GetFileName(p); return tiny; } };
            x.Read = p => { seen.Add(now); if (now == "Capture 1.png") throw new TimeoutException("made up"); x.Language = "sv-SE"; return "new " + now; };
            x.Start(items, ix); Ok(x.Wait(5000) && seen.SequenceEqual(new[] { "Capture 3.png", "Capture 2.png", "Capture 1.png", "Capture 0.png" }), "1.7 read again: new pictures first, then the ones to read again (" + string.Join(", ", seen) + ")");
            Ok(ix.Text(items[2]) == "new Capture 2.png" && ix.Text(items[0]) == "new Capture 0.png" && ix.Text(items[1]) == "old 1" && ix.Waiting == 0, "1.7 read again: the text is replaced one by one; a picture that can't be read now keeps its old text");
            Ok(ix.Others("sv-SE", "en-US") == 1, "1.7 read again: that one is still offered");
            // changing your mind while it runs
            for (int i = 0; i < 4; i++) ix.Put(items[i], "old", "en-US"); ix.MarkOthers("sv-SE", "en-US"); int n = 0;
            var y = new OcrIndexer { Load = p => tiny, Read = p => { if (++n == 1) ix.Unmark(); return "new"; } };
            y.Start(items, ix); Ok(y.Wait(5000) && n == 1 && items.Count(i => ix.Text(i) == "old") == 3, "1.7 read again: \"keep the old text\" stops it for the rest");
            var z = new OcrIndexer { Load = p => tiny, Read = p => { throw new InvalidOperationException("no OCR"); } }; ix.MarkOthers("sv-SE", "en-US"); int before = ix.Count;
            z.Start(items, ix); Ok(z.Wait(5000) && z.Error != null && ix.Count == before && ix.Waiting > 0, "1.7 read again: without OCR nothing is lost, it still waits");
        }
        static void Controller17()
        {
            Langs17(En17, Sv17); var c = new Controller(false); made.Add(Path.Combine(Dir, "settings.json"));
            var f = OcrIndex.DefaultFile; made.Add(f); made.Add(f + ".tmp"); madeDirs.Add(Path.GetDirectoryName(f));
            Ok(c.OcrOthers == 0 && c.OcrWaiting == 0 && !File.Exists(f), "1.7 controller: text search off - nothing to offer, no index made");
            c.S.OcrSearch = true; c.OcrIndexStore.Put(It17(1), "made up text", "en-US"); c.OcrIndexStore.Save();
            c.SetOcrLanguage("sv-SE", "Swedish (Sweden)");
            Ok(Ocr.Chosen == "sv-SE" && c.S.OcrLanguage == "sv-SE" && c.OcrOthers == 1 && c.OcrWaiting == 0 && c.OcrIndexStore.Text(It17(1)) == "made up text" && File.Exists(f), "1.7 controller: changing the language leaves the text index alone and only offers to read again");
            c.ReadLibraryAgain(); Ok(c.OcrWaiting == 1 && c.OcrOthers == 0 && c.OcrIndexStore.Text(It17(1)) == "made up text", "1.7 controller: reading again waits for the library, the old text stays until then");
            c.KeepLibraryText(); Ok(c.OcrWaiting == 0 && c.OcrOthers == 1, "1.7 controller: or not");
            Langs17(En17); Ok(c.OcrNote.Contains("Swedish") && c.OcrOthers == 0 && c.RedactNote == c.OcrNote, "1.7 controller: the language was removed - said, and the old text is right again");
            c.SetOcrLanguage(null, "x"); Ok(Ocr.Chosen == null && c.OcrNote == null && c.S.OcrLanguageName == null, "1.7 controller: back to the same as Windows");
            c.S.OcrSearch = false; c.OcrIndexStore.Delete();
        }
        static T Find17<T>(DependencyObject d, Func<T, bool> ok) where T : DependencyObject
        {
            if (d == null) return null; var t = d as T; if (t != null && ok(t)) return t;
            foreach (var o in LogicalTreeHelper.GetChildren(d)) { var r = Find17(o as DependencyObject, ok); if (r != null) return r; }
            return null;
        }
        static void Click17(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        static void ReadingPage17()
        {
            Langs17(En17, Sv17); var c = new Controller(false); c.S.OcrSearch = true; c.OcrIndexStore.Put(It17(1), "made up", "en-US"); c.OcrIndexStore.Put(It17(2), "made up", "en-US");
            var w = new MainWindow(c); w.Refresh(); w.Page = "screenshots";
            var box = Find17<ComboBox>(w, b => b.ItemsSource is List<OcrLang>); var btn = Find17<Button>(w, b => (b.Content as string) == "Read them again");
            Ok(box != null && box.SelectedIndex == 0 && box.Items.Count == 3 && c.OcrOthers == 0, "1.7 page: the picker lists the installed languages, the same as Windows picked");
            var note = Find17<Border>(w, b => b.Child is DockPanel && ((DockPanel)b.Child).Children.Contains(btn));
            Ok(btn == null || (note != null && note.Visibility == Visibility.Collapsed), "1.7 page: nothing is offered when nothing changed");
            box.SelectedIndex = 2; var texts = new List<string>(); Texts13(w, texts); btn = Find17<Button>(w, b => (b.Content as string) == "Read them again");
            Ok(c.S.OcrLanguage == "sv-SE" && btn != null && texts.Any(t => t != null && t.StartsWith("2 pictures in your library were read in another language")) && c.OcrIndexStore.Count == 2, "1.7 page: picking another one offers to read the library again");
            Click17(btn); Ok(c.OcrWaiting == 2 && (btn.Content as string) == "Keep the old text", "1.7 page: the offer taken");
            Click17(btn); Ok(c.OcrWaiting == 0 && c.OcrIndexStore.Count == 2, "1.7 page: and taken back");
            Ok(texts.Any(t => t != null && t.Contains("Windows Settings > Time & language > Language & region > Add a language") && t.Contains("doesn't install")), "1.7 page: says where Windows adds languages");
            Langs17(En17); w.Page = "screenshots"; texts.Clear(); Texts13(w, texts);
            Ok(texts.Any(t => t != null && t.StartsWith("Swedish (Sweden) isn't installed")) && c.S.OcrLanguage == "sv-SE" && box.SelectedIndex == 2, "1.7 page: a removed language is said, the choice isn't changed");
            w.CloseForReal(); c.S.OcrSearch = false; c.SetOcrLanguage(null, null);
        }

        // ---------------- my own words (all of them made up)
        static void WordRules17()
        {
            Ok(MyWords.Clean("  Maddie \t Fernwhistle\r\n") == "Maddie Fernwhistle", "1.7 words: spaces are tidied");
            foreach (var bad in new[] { "", "a", "Jo", "-- !!", "a b", "\u6F22", "\uD83E\uDD89", new string('x', 101) }) Ok(MyWords.Problem(MyWords.Clean(bad)) != null, "1.7 words: not safe or nothing to look for (" + bad.Length + " characters)");
            foreach (var good in new[] { "Ida", "Bo Ek", "\u7530\u4E2D", "\uAE40\uBBFC", "a-b-c", "Zo\u00EB" }) Ok(MyWords.Problem(MyWords.Clean(good)) == null, "1.7 words: fine to look for (" + good.Length + " characters)");
        }
        static int Hits17(string word, params string[] lines) { return OwnWords.Find(lines.Select((l, i) => Line(20 + i * 30, l.Split(' '))).ToList(), new[] { word }, 2000, 400).Count; }
        static void WordFind17()
        {
            var h = OwnWords.Find(new List<OcrLineBox> { Line(20, "Hi", "MADDIE", "fernwhistle,", "welcome") }, new[] { "Maddie Fernwhistle" }, 800, 100);
            Ok(h.Count == 1 && h[0].Kind == Redactor.Own && h[0].Box.X <= 32 && h[0].Box.X > 26 && h[0].Box.Right >= 32 + 6 * 8 + 6 + 12 * 8 && h[0].Box.Right < 32 + 6 * 8 + 6 + 12 * 8 + 6, "1.7 find: a phrase over two OCR words, whatever the capitals - one box over exactly both (" + (h.Count > 0 ? h[0].Box.ToString() : "none") + ")");
            Ok(Hits17("Maddie Fernwhistle", "Mad die Fern whis tle") == 1 && Hits17("Fernwhistle", "by Fern whistle today") == 1, "1.7 find: OCR split it up");
            Ok(Hits17("12 Juniper Lane", "at 12JuniperLane") == 1 && Hits17("12 Juniper Lane", "at l2 Jun1per Lane") == 1, "1.7 find: OCR ran it together, or mixed up 1 and l");
            Ok(Hits17("12 Juniper Lane", "Deliver to 12 Juniper", "Lane, Mapleton") == 2 && Hits17("Fernwhistle", "Fern", "whistle") == 0, "1.7 find: a phrase over two lines - a box on each (a single word isn't joined across lines)");
            Ok(Hits17("NightOwl_77", "xX_NightOwl_77_Xx") == 1 && Hits17("NightOwl_77", "Night0wl 77") == 1, "1.7 find: a player name inside a longer one");
            Ok(Hits17("Zoe Lindstrom", "Zo\u00EB Lindstr\u00F6m") == 1 && Hits17("S\u00F8ren \u0141ukasz", "Soren Lukasz") == 1, "1.7 find: accents don't matter, either way round");
            Ok(Hits17("Ida", "Ida, Friday ida IDA's") == 3 && Hits17("Ida", "Friday candidate") == 0 && Hits17("Ida", "id a second") == 0, "1.7 find: a short one only on its own (not inside \"Friday\")");
            Ok(Hits17("Theresa", "the resale") == 0 && Hits17("Theresa", "The resa") == 1, "1.7 find: letters that only happen to follow each other over two words aren't it");
            Ok(Hits17("\u7530\u4E2D", "\u79C1 \u306F \u7530 \u4E2D \u3067 \u3059") == 1, "1.7 find: a Japanese name OCR split into characters");
            Ok(Hits17("maddie@example.com", "maddie @ example . com") == 1 && Hits17("ab", "ab ab") == 0, "1.7 find: an e-mail split up; a too short entry is never used");
            Ok(OwnWords.Find(null, new[] { "Maddie" }, 10, 10).Count == 0 && OwnWords.Find(new List<OcrLineBox> { new OcrLineBox(), Line(5, "x") }, null, 10, 10).Count == 0 && OwnWords.Find(new List<OcrLineBox> { new OcrLineBox { Words = new List<OcrWordBox> { new OcrWordBox(), new OcrWordBox { Text = "\uD83E" } } } }, new[] { "Maddie" }, 10, 10).Count == 0, "1.7 find: empty lines, missing text and broken characters are fine");
            var lines = new List<OcrLineBox> { Line(20, "Mail", "maddie@example.com"), Line(60, "To", "Maddie", "Fernwhistle") };
            var both = Redactor.Find(lines, new List<string> { "maddie@example.com", "Maddie", "Maddie Fernwhistle" }, 800, 100);
            Ok(both.Count == 2 && Redactor.Describe(both) == "1 e-mail and 1 place with your own words", "1.7 find: along with the patterns, one box per spot (" + Redactor.Describe(both) + ")");
            Ok(Redactor.Find(lines, null, 800, 100).Count == 1 && Redactor.Describe(new[] { new RedactHit { Kind = Redactor.Own }, new RedactHit { Kind = Redactor.Own } }) == "2 places with your own words", "1.7 find: no list - as before");
            if (!Ocr.Available) { Console.WriteLine("skip OCR own words (no OCR language installed)"); return; }
            List<RedactHit> real = null; try { real = Redactor.Find(Ocr.ReadLines(Drawn17("Dear Maddie Fernwhistle,", "nothing private on this line", "Deliver to 12 Juniper Lane today")), new List<string> { "maddie fernwhistle", "12 Juniper Lane" }, 760, 188); } catch (Exception e) { Console.WriteLine("OCR error: " + e.Message); }
            Ok(real != null && real.Count == 2 && real[0].Box.Y < 50 && real[0].Box.X > 50 && real[1].Box.Y > 110 && real[1].Box.X > 100 && real[1].Box.Right < 600, "1.7 find: Windows OCR + own words in a drawn picture (" + (real == null ? "null" : Redactor.Describe(real)) + ")");
        }
        static void WordStore17()
        {
            var f = Path.Combine(Sub("words17"), "words.bin"); foreach (var x in new[] { "", ".tmp", ".unreadable" }) made.Add(f + x);
            var w = new MyWords(f); w.Load(); Ok(w.Items.Count == 0 && !w.Broken && !File.Exists(f), "1.7 list: empty at first, no file");
            Ok(w.Add(" Maddie  Fernwhistle ") == null && w.Add("NightOwl_77") == null && w.Add("maddie FERNWHISTLE").Contains("already") && w.Add("ab").Contains("too short") && w.Items.Count == 2, "1.7 list: entries are added once, short ones refused");
            var raw = File.ReadAllBytes(f); var all = Encoding.UTF8.GetString(raw) + Encoding.Unicode.GetString(raw);
            Ok(all.IndexOf("Maddie", StringComparison.OrdinalIgnoreCase) < 0 && !all.Contains("NightOwl"), "1.7 list: nothing readable in the file (DPAPI)");
            bool other = false; try { ClipStore.Unprotect(raw); } catch { other = true; } Ok(other, "1.7 list: its own entropy");
            var b = new MyWords(f); b.Load(); Ok(b.Items.SequenceEqual(new[] { "Maddie Fernwhistle", "NightOwl_77" }), "1.7 list: reads back for this Windows user");
            File.WriteAllBytes(f, new byte[] { 1, 2, 3 }); b.Load(); Ok(b.Broken && b.Items.Count == 0 && File.Exists(f), "1.7 list: an unreadable file is said, not taken for an empty list");
            Ok(b.Add("Juniper") == null && !b.Broken && File.ReadAllBytes(f + ".unreadable").Length == 3, "1.7 list: a new entry starts a new list, the unreadable one is put aside");
            Ok(b.Remove("Juniper") == null && b.Items.Count == 0 && !File.Exists(f), "1.7 list: removing the last entry deletes the file");
            for (int i = 0; i < MyWords.MaxWords; i++) b.Items.Add("made up " + i); Ok(b.Add("one more").Contains("full"), "1.7 list: at most " + MyWords.MaxWords);
            File.WriteAllText(f, "x"); var bad = new MyWords(Path.Combine(f, "w.bin")); var err = bad.Add("Fernwhistle"); Ok(err != null && !err.Contains("Fernwhistle") && bad.Items.Count == 0, "1.7 list: a save that fails is said, without the word");
        }
        static void WordLeaks17()
        {
            var c = new Controller(false); foreach (var x in new[] { "", ".tmp" }) made.Add(MyWords.DefaultFile + x); madeDirs.Add(Path.GetDirectoryName(MyWords.DefaultFile)); made.Add(Path.Combine(Dir, "settings.json"));
            Ok(c.Words.Add("Zanzibarwick Marker") == null, "1.7 private: a made-up word is in the list"); c.S.OcrLanguage = null; c.S.Save();
            var said = c.StatusJson() + c.Command("status") + c.Command("menu") + c.Command("words") + c.Command("open Zanzi");
            Ok(said.IndexOf("Zanzibar", StringComparison.OrdinalIgnoreCase) < 0 && said.IndexOf("ownWords", StringComparison.OrdinalIgnoreCase) < 0, "1.7 private: not in status.json, not over the pipe");
            var files = Directory.GetFiles(Dir, "*", SearchOption.AllDirectories);
            Ok(files.Length > 0 && File.Exists(MyWords.DefaultFile) && files.All(p => { var b = File.ReadAllBytes(p); return Encoding.UTF8.GetString(b).IndexOf("Zanzibar", StringComparison.OrdinalIgnoreCase) < 0 && Encoding.Unicode.GetString(b).IndexOf("Zanzibar", StringComparison.OrdinalIgnoreCase) < 0; }), "1.7 private: not readable in any file the app wrote (" + files.Length + " files)");
            var snap = new Controller(true); Ok(snap.Words.Items.Count == 0 && snap.Words.Add("Juniper") == null && !File.Exists(snap.Words.FilePath), "1.7 private: the developer pictures never read or write the list");
            c.Words.Remove("Zanzibarwick Marker");
        }
        static void WordsPage17()
        {
            var c = new Controller(false); var w = new MainWindow(c); w.Refresh(); w.Page = "screenshots"; var texts = new List<string>();
            Ok(w.AddWord("Zanzibarwick") == "Added." && !w.AddWord("zanzibarwick").Contains("anzibar") && w.AddWord("q").Contains("too short"), "1.7 page: Add takes a word; no message repeats it");
            Texts13(w, texts); Ok(!texts.Any(t => t != null && t.Contains("Zanzibarwick")) && texts.Contains("1 entry in the list") && texts.Any(t => t != null && t.Contains("always check the picture before you share it")), "1.7 page: the list is hidden until you ask, and says OCR can miss words");
            w.WordsShown = true; texts.Clear(); Texts13(w, texts); Ok(texts.Contains("Zanzibarwick"), "1.7 page: Show them");
            w.Page = "capture"; w.Page = "screenshots"; texts.Clear(); Texts13(w, texts); Ok(!texts.Contains("Zanzibarwick"), "1.7 page: hidden again after leaving the page");
            w.WordsShown = true; Click17(Find17<Button>(w, b => (b.ToolTip as string) == "Remove it from the list")); Ok(c.Words.Items.Count == 0 && !File.Exists(MyWords.DefaultFile), "1.7 page: x removes it");
            w.CloseForReal();
        }
        static void EditorWords17()
        {
            var ed = new EditorWindow(Img.Synthetic(400, 120), null); string note = null; ed.ReadNote = () => note;
            ed.OwnWords = () => new List<string> { "Fernwhistle" }; ed.ReadLines = b => new List<OcrLineBox> { Line(20, "Maddie", "Fernwhistle") };
            note = "Swedish isn't installed.";
            Click17(Find17<Button>(ed, b => (b.Content as string) == "Hide e-mails / numbers"));
            for (int i = 0; i < 100 && !ed.Redacting; i++) { Thread.Sleep(20); ed.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background); }
            var texts = new List<string>(); Texts13(ed, texts);
            Ok(ed.Redacting && texts.Any(t => t != null && t.StartsWith("Found 1 place with your own words.") && t.Contains("can miss things - check the picture before you share it") && t.Contains("Swedish isn't installed.")), "1.7 editor: the button looks for your own words too, the preview says to check and what's wrong with reading");
            Ok(!texts.Any(t => t != null && t.Contains("Fernwhistle")), "1.7 editor: without showing the word");
            ed.Close();
            var e2 = new EditorWindow(Img.Synthetic(400, 120), null); e2.ShowRedact(new List<RedactHit>()); texts.Clear(); Texts13(e2, texts);
            Ok(!e2.Redacting && texts.Any(t => t != null && t.Contains("Nothing to hide was found") && t.Contains("check the picture")), "1.7 editor: nothing found isn't a promise"); e2.Close();
        }
    }
}
