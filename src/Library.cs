// Hallow Capture 1.2 - the capture library's model: every capture and recording in the save folder (<root>\yyyy-MM\...) by month,
// thumbnails made off the UI thread, and an optional (opt-in) index of the text Windows' OCR reads in the pictures - made on this PC,
// built lazily while the library is open, stored encrypted with DPAPI (CurrentUser) like the clipboard history. Also the Media
// Foundation Source Reader the library and "Copy for Discord" use to read recordings back.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture
{
    public class LibItem
    {
        public string Path, Name, Month, Ext;   // Month = "yyyy-MM" (its folder)
        public long Bytes; public DateTime Time; // last write (local)
        public bool Video;                       // an MP4, or a GIF recording
        public bool ReadOnly;                    // 1.6: from one of the other folders - never changed, deleted or written next to
        public string Origin;                    // 1.6: that folder, as it is shown ("Pictures\Screenshots"); null = the captures folder
        public bool Picture { get { return !Video; } }
        // a picture is indexed again when it changes (the editor saves over captures)
        public string Key { get { return Path.ToLowerInvariant() + "|" + Bytes + "|" + Time.Ticks; } }
    }
    public class LibMonth { public string Key, Title; public List<LibItem> Items = new List<LibItem>(); }

    public static class Library
    {
        public static readonly string[] PictureExts = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };
        static readonly Regex monthRx = new Regex(@"^\d{4}-(0[1-9]|1[0-2])$");
        public static bool IsMonthFolder(string name) { return name != null && monthRx.IsMatch(name); }

        public static LibItem Item(string path, long bytes, DateTime time)
        {
            var ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant(); var name = System.IO.Path.GetFileName(path);
            bool video = ext == ".mp4" || (ext == ".gif" && name.StartsWith("Recording", StringComparison.OrdinalIgnoreCase));
            if (!video && !PictureExts.Contains(ext)) return null;
            return new LibItem { Path = path, Name = name, Ext = ext.TrimStart('.'), Bytes = bytes, Time = time, Video = video, Month = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path)) };
        }
        // only <root>\yyyy-MM\<file> (one level, the way Hallow Capture saves) - never deeper, never anything else on the PC
        public static List<LibItem> Scan(string root)
        {
            var list = new List<LibItem>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return list;
            foreach (var d in SafeDirs(root))
            {
                if (!IsMonthFolder(System.IO.Path.GetFileName(d))) continue;
                foreach (var f in SafeFiles(d))
                {
                    try { var fi = new FileInfo(f); if ((fi.Attributes & FileAttributes.Hidden) != 0) continue; var it = Item(f, fi.Length, fi.LastWriteTime); if (it != null) list.Add(it); }
                    catch { }
                }
            }
            return list;
        }
        // ---- 1.6: other folders, shown read only: an old save folder (its yyyy-MM folders) or a plain folder such as Pictures\Screenshots -
        // the files right in it and in its month folders, never deeper. At most MaxOther files a folder, newest kept.
        public const int MaxFolders = 10, MaxOther = 5000;
        public static string ScreenshotsFolder
        {
            get { return Paths.TestDir != null ? System.IO.Path.Combine(Paths.TestDir, "Pictures", "Screenshots") : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots"); }
        }
        static string Full(string p) { try { return System.IO.Path.GetFullPath(p.Trim().Trim('"')).TrimEnd('\\'); } catch { return null; } }
        public static bool Inside(string path, string root)
        {
            var a = Full(path); var b = Full(root ?? ""); if (a == null || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || a.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase);
        }
        // full paths, no blanks or repeats, nothing inside the captures folder (it's shown already), at most MaxFolders
        public static List<string> CleanFolders(IEnumerable<string> list, string saveRoot)
        {
            var o = new List<string>(); if (list == null) return o;
            foreach (var f in list)
            {
                if (string.IsNullOrWhiteSpace(f)) continue; var p = Full(f); if (p == null || p.Length < 3) continue;
                if (Inside(p, saveRoot) || o.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase))) continue;
                o.Add(p); if (o.Count >= MaxFolders) break;
            }
            return o;
        }
        // how a folder is shown: "Pictures\Screenshots" (its last two parts)
        public static string FolderLabel(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return "";
            var t = folder.TrimEnd('\\'); var name = System.IO.Path.GetFileName(t); var up = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(t) ?? "");
            return string.IsNullOrEmpty(up) || up.EndsWith(":") ? (string.IsNullOrEmpty(name) ? t : name) : up + "\\" + name;
        }
        public static List<LibItem> ScanOther(string folder)
        {
            var list = new List<LibItem>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return list;
            var label = FolderLabel(folder);
            Action<string, bool> take = (d, month) =>
            {
                foreach (var f in SafeFiles(d))
                {
                    try
                    {
                        var fi = new FileInfo(f); if ((fi.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                        var it = Item(f, fi.Length, fi.LastWriteTime); if (it == null) continue;
                        if (!month) it.Month = it.Time.ToString("yyyy-MM", CultureInfo.InvariantCulture);   // a plain folder: by the file's own month
                        it.ReadOnly = true; it.Origin = label; list.Add(it);
                    }
                    catch { }
                }
            };
            take(folder, false);
            foreach (var d in SafeDirs(folder)) if (IsMonthFolder(System.IO.Path.GetFileName(d))) take(d, true);
            return list.Count > MaxOther ? list.OrderByDescending(i => i.Time).Take(MaxOther).ToList() : list;
        }
        // the captures folder and the other folders together (a file is listed once)
        public static List<LibItem> ScanAll(string root, IEnumerable<string> others)
        {
            var all = Scan(root); var seen = new HashSet<string>(all.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
            if (others != null) foreach (var f in others) foreach (var it in ScanOther(f)) if (seen.Add(it.Path)) all.Add(it);
            return all;
        }
        static string[] SafeDirs(string d) { try { return Directory.GetDirectories(d); } catch { return new string[0]; } }
        static string[] SafeFiles(string d) { try { return Directory.GetFiles(d); } catch { return new string[0]; } }

        // newest month first, newest item first
        public static List<LibMonth> Months(IEnumerable<LibItem> items)
        {
            return items.GroupBy(i => i.Month).OrderByDescending(g => g.Key, StringComparer.Ordinal)
                .Select(g => new LibMonth { Key = g.Key, Title = MonthTitle(g.Key), Items = g.OrderByDescending(i => i.Time).ThenByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList() }).ToList();
        }
        public static string MonthTitle(string key)
        {
            DateTime t; return DateTime.TryParseExact(key + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("MMMM yyyy", CultureInfo.InvariantCulture) : key;
        }
        // every word of the query in the file name or in the picture's text (case and accents ignored); "" = everything
        public static List<LibItem> Search(IEnumerable<LibItem> items, string query, Func<LibItem, string> text)
        {
            var words = Fold(query ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return items.ToList();
            return items.Where(i =>
            {
                var hay = Fold(i.Name) + "\n" + Fold(text == null ? null : text(i));
                return words.All(w => hay.Contains(w));
            }).ToList();
        }
        public static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var d = s.Normalize(NormalizationForm.FormD); var sb = new StringBuilder(d.Length);
            foreach (var ch in d) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }
        public static string Size(long b) { return RecordingCard.Size(b); }
    }

    // ---- the text in the pictures (opt-in): path|size|time -> text. Encrypted with DPAPI for this Windows user, with its own entropy.
    public class OcrIndex
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HallowCapture.library-ocr.v1");
        public readonly string File;
        readonly Dictionary<string, string> map = new Dictionary<string, string>();
        // 1.7: the language each text was read in (none = a 1.6 index: Windows' own), and the pictures to read again
        readonly Dictionary<string, string> lang = new Dictionary<string, string>();
        readonly HashSet<string> again = new HashSet<string>();
        readonly object gate = new object(), saving = new object();
        public OcrIndex(string file) { File = file; }
        public static string DefaultFile { get { return System.IO.Path.Combine(Paths.Dir, "library", "ocr.bin"); } }

        public int Count { get { lock (gate) return map.Count; } }
        public bool Has(LibItem it) { lock (gate) return map.ContainsKey(it.Key); }
        public string Text(LibItem it) { string t; lock (gate) return map.TryGetValue(it.Key, out t) ? t : null; }
        public void Put(LibItem it, string text) { Put(it, text, null); }
        public void Put(LibItem it, string text, string language)
        {
            lock (gate) { map[it.Key] = text ?? ""; again.Remove(it.Key); if (string.IsNullOrEmpty(language)) lang.Remove(it.Key); else lang[it.Key] = language; }
        }
        // 1.7: another OCR language was picked - nothing is thrown away: how many were read in another one, and (when asked to) read again
        bool Other(string key, string now, string def) { string l; return !again.Contains(key) && !OcrLanguages.Same(lang.TryGetValue(key, out l) ? l : def, now); }
        public int Others(string now, string def) { lock (gate) return map.Keys.Count(k => Other(k, now, def)); }
        public void MarkOthers(string now, string def) { lock (gate) foreach (var k in map.Keys.Where(k => Other(k, now, def)).ToList()) again.Add(k); }
        public void Unmark() { lock (gate) again.Clear(); }
        public void KeepOld(LibItem it) { lock (gate) again.Remove(it.Key); }
        public int Waiting { get { lock (gate) return again.Count; } }
        public bool Todo(LibItem it) { lock (gate) return !map.ContainsKey(it.Key) || again.Contains(it.Key); }
        // entries for files that are gone (or changed) are dropped
        public int Prune(IEnumerable<LibItem> existing)
        {
            var keep = new HashSet<string>(existing.Select(i => i.Key));
            lock (gate) { var gone = map.Keys.Where(k => !keep.Contains(k)).ToList(); foreach (var k in gone) { map.Remove(k); lang.Remove(k); again.Remove(k); } return gone.Count; }
        }
        public static byte[] Protect(byte[] plain) { return ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser); }
        public static byte[] Unprotect(byte[] data) { return ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser); }
        public void Load()
        {
            lock (gate)
            {
                map.Clear(); lang.Clear(); again.Clear();
                if (!System.IO.File.Exists(File)) return;
                try
                {
                    using (var r = new BinaryReader(new MemoryStream(Unprotect(System.IO.File.ReadAllBytes(File))), Encoding.UTF8))
                    {
                        if (r.ReadString() != "HCOCR1") return;
                        int n = r.ReadInt32();
                        for (int i = 0; i < n; i++) { var k = r.ReadString(); var t = r.ReadString(); map[k] = t; }
                        // 1.7's part comes after everything 1.6 reads, so either version can open the other's file
                        if (r.BaseStream.Position < r.BaseStream.Length && r.ReadString() == "LANG1")
                        {
                            n = r.ReadInt32(); for (int i = 0; i < n; i++) { var k = r.ReadString(); lang[k] = r.ReadString(); }
                            n = r.ReadInt32(); for (int i = 0; i < n; i++) again.Add(r.ReadString());
                        }
                    }
                }
                catch { map.Clear(); lang.Clear(); again.Clear(); }   // another user's / a broken file: start again (it's only an index)
            }
        }
        public void Save() { lock (saving) SaveNow(); }   // 1.7: the reader's thread and the window can both save
        void SaveNow()
        {
            byte[] data;
            lock (gate)
            {
                using (var ms = new MemoryStream())
                using (var w = new BinaryWriter(ms, Encoding.UTF8))
                {
                    w.Write("HCOCR1"); w.Write(map.Count);
                    foreach (var kv in map) { w.Write(kv.Key); w.Write(kv.Value ?? ""); }
                    w.Write("LANG1"); w.Write(lang.Count); foreach (var kv in lang) { w.Write(kv.Key); w.Write(kv.Value); }
                    w.Write(again.Count); foreach (var k in again) w.Write(k);
                    w.Flush(); data = Protect(ms.ToArray());
                }
            }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File));
            var tmp = File + ".tmp"; System.IO.File.WriteAllBytes(tmp, data);
            if (System.IO.File.Exists(File)) System.IO.File.Replace(tmp, File, null); else System.IO.File.Move(tmp, File);
        }
        // turning text search off deletes the index (the file, by name)
        public void Delete()
        {
            lock (gate) { map.Clear(); lang.Clear(); again.Clear(); }
            try { if (System.IO.File.Exists(File)) System.IO.File.Delete(File); } catch { }
            try { if (System.IO.File.Exists(File + ".tmp")) System.IO.File.Delete(File + ".tmp"); } catch { }
        }
    }

    // ---- builds the index lazily: one low-priority thread while the library is open, newest pictures first, paused while a
    // full-screen game is in front; it ends when everything is read or the library closes (no loop is left behind)
    public class OcrIndexer
    {
        public Func<BitmapSource, string> Read = Ocr.Read;
        public string Language;             // 1.7: what the last Read was read in (Read sets it, on the worker thread)
        public Func<string, BitmapSource> Load = Img.Load;
        public Func<bool> Pause = () => false;
        public int PauseMs = 2000, SaveEvery = 10;
        public Action<int, int> Progress;   // done, total - on the worker thread
        public Action Done;                 // on the worker thread
        public string Error;
        Thread t; volatile bool stop;
        public int ThreadId { get; private set; }
        public bool Running { get { var x = t; return x != null && x.IsAlive; } }

        public static List<LibItem> Todo(IEnumerable<LibItem> items, OcrIndex index)
        {
            return items.Where(i => i.Picture && index.Todo(i)).OrderBy(i => index.Has(i)).ThenByDescending(i => i.Time).ToList();   // 1.7: new ones first, then the ones to read again
        }
        public void Start(IEnumerable<LibItem> items, OcrIndex index)
        {
            if (Running) return;
            var todo = Todo(items, index); stop = false; Error = null;
            if (todo.Count == 0) { if (Done != null) Done(); return; }
            t = new Thread(() =>
            {
                ThreadId = Thread.CurrentThread.ManagedThreadId; int n = 0;
                try
                {
                    foreach (var it in todo)
                    {
                        while (!stop && Pause()) Thread.Sleep(PauseMs);
                        if (stop) break;
                        if (!index.Todo(it)) continue;   // 1.7: "keep the old text" was picked meanwhile
                        string text;
                        try { text = Read(Load(it.Path)); }
                        catch (InvalidOperationException e) { Error = e.Message; break; }   // no OCR language: nothing more can be read
                        catch { text = index.Has(it) ? null : ""; }                          // an unreadable file: not tried again until it changes
                        if (text == null) index.KeepOld(it); else index.Put(it, text, Language);   // 1.7: reading again failed - the old text stays
                        n++;
                        if (Progress != null) Progress(n, todo.Count);
                        if (n % SaveEvery == 0) try { index.Save(); } catch { }
                    }
                }
                finally { try { index.Save(); } catch { } if (Done != null) Done(); }
            }) { IsBackground = true, Name = "library-ocr", Priority = ThreadPriority.Lowest };
            t.Start();
        }
        public void Stop() { stop = true; }
        public bool Wait(int ms) { var x = t; return x == null || x.Join(ms); }
    }

    // ---- thumbnails: decoded on one below-normal worker thread (started when there's work, gone when the queue is empty), cached,
    // handed back on the UI thread
    public class ThumbLoader
    {
        public Func<LibItem, BitmapSource> Make = it => Default(it, 320);
        readonly Dispatcher ui;
        readonly Queue<Tuple<LibItem, Action<BitmapSource>>> queue = new Queue<Tuple<LibItem, Action<BitmapSource>>>();
        readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        readonly object gate = new object();
        Thread worker;
        public int LastWorkerThreadId { get; private set; }
        public ThumbLoader(Dispatcher ui) { this.ui = ui; }
        public bool Busy { get { lock (gate) return worker != null; } }
        public void Request(LibItem it, Action<BitmapSource> done)
        {
            BitmapSource b;
            lock (gate)
            {
                if (cache.TryGetValue(it.Key, out b)) { done(b); return; }
                queue.Enqueue(Tuple.Create(it, done));
                if (worker != null) return;
                worker = new Thread(Work) { IsBackground = true, Name = "library-thumbs", Priority = ThreadPriority.BelowNormal };
                worker.Start();
            }
        }
        public void Cancel() { lock (gate) queue.Clear(); }
        public void Forget(LibItem it) { lock (gate) cache.Remove(it.Key); }
        void Work()
        {
            LastWorkerThreadId = Thread.CurrentThread.ManagedThreadId;
            while (true)
            {
                Tuple<LibItem, Action<BitmapSource>> job;
                lock (gate) { if (queue.Count == 0) { worker = null; return; } job = queue.Dequeue(); }
                BitmapSource b; lock (gate) cache.TryGetValue(job.Item1.Key, out b);
                if (b == null)
                {
                    try { b = Make(job.Item1); if (b != null && !b.IsFrozen) b.Freeze(); } catch { b = null; }
                    lock (gate) cache[job.Item1.Key] = b;
                }
                var cb = job.Item2; var res = b;
                ui.BeginInvoke(DispatcherPriority.Background, new Action(() => cb(res)));
            }
        }
        // a picture decoded straight to thumbnail size (WIC scales while decoding); a recording's first frame
        public static BitmapSource Default(LibItem it, int width)
        {
            if (it.Ext == "mp4") { var f = Mp4Reader.FirstFrame(it.Path); return f == null ? null : Img.Shrink(f, width); }
            var bi = new BitmapImage();
            bi.BeginInit(); bi.UriSource = new Uri(it.Path); bi.DecodePixelWidth = width; bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.EndInit();
            bi.Freeze(); return bi;
        }
    }

    // ---- reading an MP4 back, frame by frame, as top-down BGRA (Media Foundation's Source Reader with its video processor)
    public class Mp4Reader : IDisposable
    {
        public readonly int Width, Height; public readonly double Fps; public readonly long DurationMs;
        IMFSourceReader r; readonly int stride; bool started;
        static readonly Guid MF_PD_DURATION = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
        public Mp4Reader(string path)
        {
            MF.Check(MF.MFStartup(0x00020070, 0)); started = true;
            try
            {
                IMFAttributes a; MF.Check(MF.MFCreateAttributes(out a, 1)); a.SetUINT32(MF.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, 1);
                MF.Check(MF.MFCreateSourceReaderFromURL(path, a, out r)); Marshal.ReleaseComObject(a);
                r.SetStreamSelection(-2, false); MF.Check(r.SetStreamSelection(-4, true));   // the first video stream only
                IMFMediaType t; MF.Check(MF.MFCreateMediaType(out t)); t.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Video); t.SetGUID(MF.MF_MT_SUBTYPE, MF.MFVideoFormat_RGB32);
                MF.Check(r.SetCurrentMediaType(-4, IntPtr.Zero, t)); Marshal.ReleaseComObject(t);
                IMFMediaType cur; MF.Check(r.GetCurrentMediaType(-4, out cur));
                long size; cur.GetUINT64(MF.MF_MT_FRAME_SIZE, out size); Width = (int)(size >> 32); Height = (int)(size & 0xFFFFFFFF);
                int st; stride = cur.GetUINT32(MF.MF_MT_DEFAULT_STRIDE, out st) < 0 || st == 0 ? Width * 4 : st;
                long fr; Fps = cur.GetUINT64(MF.MF_MT_FRAME_RATE, out fr) >= 0 && (fr & 0xFFFFFFFF) != 0 ? (double)(fr >> 32) / (fr & 0xFFFFFFFF) : 30;
                if (Fps < 1 || Fps > 240) Fps = 30;
                Marshal.ReleaseComObject(cur);
                var pv = Marshal.AllocCoTaskMem(32);
                try
                {
                    for (int i = 0; i < 32; i++) Marshal.WriteByte(pv, i, 0);
                    if (r.GetPresentationAttribute(-1, MF_PD_DURATION, pv) >= 0 && Marshal.ReadInt16(pv) == 21) DurationMs = Marshal.ReadInt64(pv, 8) / 10000;   // VT_UI8, 100 ns
                }
                finally { Marshal.FreeCoTaskMem(pv); }
            }
            catch { Dispose(); throw; }
        }
        // the next frame into `into` (Width * Height * 4, top-down, alpha 255); false at the end
        public bool Next(byte[] into, out long ms)
        {
            ms = 0;
            for (int guard = 0; guard < 10000; guard++)
            {
                int act, flags; long ts; IMFSample s;
                MF.Check(r.ReadSample(-4, 0, out act, out flags, out ts, out s));
                if ((flags & 0x2) != 0) { if (s != null) Marshal.ReleaseComObject(s); return false; }   // end of stream
                if (s == null) continue;
                try
                {
                    IMFMediaBuffer b; s.ConvertToContiguousBuffer(out b);
                    try
                    {
                        IntPtr p; int max, len; MF.Check(b.Lock(out p, out max, out len));
                        try
                        {
                            for (int y = 0; y < Height; y++) { var src = stride > 0 ? p + y * stride : p + (Height - 1 - y) * -stride; Marshal.Copy(src, into, y * Width * 4, Width * 4); }
                        }
                        finally { b.Unlock(); }
                    }
                    finally { Marshal.ReleaseComObject(b); }
                    for (int i = 3; i < Width * Height * 4; i += 4) into[i] = 255;
                    ms = ts / 10000; return true;
                }
                finally { Marshal.ReleaseComObject(s); }
            }
            return false;
        }
        // 1.4 (trim): jump near ms - the reader lands on the key frame before it, so the caller skips frames that are earlier
        public void Seek(long ms) { MF.Seek(r, ms); }
        public static BitmapSource FirstFrame(string path)
        {
            using (var m = new Mp4Reader(path))
            {
                var px = new byte[m.Width * m.Height * 4]; long ms;
                return m.Next(px, out ms) ? Img.Make(m.Width, m.Height, px) : null;
            }
        }
        public void Dispose()
        {
            if (r != null) { try { Marshal.ReleaseComObject(r); } catch { } r = null; }
            if (started) { started = false; try { MF.MFShutdown(); } catch { } }
        }
    }

    // ---- Hallow Paint (a separate Hallow app): "Edit in Hallow Paint" only shows when it's installed; it's just started with the file
    public static class HallowPaint
    {
        public static string DefaultExe { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Hallow Paint", "HallowPaint.exe"); } }
        public static string ExeOverride;                 // tests / --snap
        public static Func<string, bool> Exists = File.Exists;
        public static string Find() { var p = ExeOverride ?? DefaultExe; try { return Exists(p) ? p : null; } catch { return null; } }
        public static bool CanEdit(string file)
        {
            if (string.IsNullOrEmpty(file)) return false;
            var e = (System.IO.Path.GetExtension(file) ?? "").ToLowerInvariant();
            return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".bmp";
        }
        public static System.Diagnostics.ProcessStartInfo StartInfo(string exe, string file)
        {
            return new System.Diagnostics.ProcessStartInfo(exe, "\"" + file.Replace("\"", "") + "\"") { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(exe) };
        }
        // null = started; never in test mode or --snap (installed Hallow apps are never started by tests)
        public static string Launch(string file)
        {
            if (Paths.TestMode || Snap.On) return "test mode: Hallow Paint isn't started";
            var exe = Find(); if (exe == null) return "Hallow Paint isn't installed.";
            if (!CanEdit(file) || !File.Exists(file)) return "Hallow Paint opens saved PNG / JPG pictures.";
            try { System.Diagnostics.Process.Start(StartInfo(exe, file)); return null; }
            catch (Exception e) { return "Couldn't start Hallow Paint: " + e.Message; }
        }
    }
}
