// Hallow Capture - clipboard history: the model, the privacy rules and the encrypted store. All clipboard access goes through
// IClipboard (WinClipboard on the real desktop, MemoryClipboard in test mode and in the tests), so tests never touch the real one.
//   Privacy: items the source app marks private are skipped (ExcludeClipboardContentFromMonitorProcessing, Clipboard Viewer Ignore,
//   CanIncludeInClipboardHistory = 0), so are copies from password managers (by the clipboard owner's process name), and nothing is
//   kept while history is paused. Text that looks like a password or a one-time code is forgotten after a minute (on by default).
//   Store: %APPDATA%\HallowCapture\history\ - index.bin and one .bin per picture, each encrypted with DPAPI for this Windows user.
//   Never synced, never in status.json (only the count), never sent anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowCapture
{
    // what was on the clipboard at one moment
    public class ClipSnapshot
    {
        public List<string> Formats = new List<string>();   // format names ("CF_UNICODETEXT", "HTML Format", "ExcludeClipboardContentFromMonitorProcessing", ...)
        public Dictionary<string, byte[]> Markers = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);   // the privacy formats' data
        public string Text, Rtf, Html;
        public List<string> Files;
        public byte[] Png;
        public int ImageW, ImageH;
        public string Owner;   // the process that put it there (lower case, no .exe), or null
        public string OwnerPath;   // its exe (for the app's icon in the popup), or null
    }

    public interface IClipboard
    {
        ClipSnapshot Read();                               // null if the clipboard couldn't be opened
        bool Write(ClipItem item, byte[] png, bool plain); // puts an item back (plain = text only)
        bool SetImage(byte[] png, int w, int h);           // a capture
        bool SetText(string text);                         // OCR text, a colour
        bool SetFiles(List<string> files);                 // a recording, "paste as file"
        uint Sequence { get; }                             // changes with every clipboard change
    }

    // test mode and tests: an in-memory clipboard (the real one is never touched)
    public class MemoryClipboard : IClipboard
    {
        public ClipSnapshot Current; uint seq = 1;
        public int Writes;
        public uint Sequence { get { return seq; } }
        public ClipSnapshot Read() { return Current; }
        public void Put(ClipSnapshot s) { Current = s; seq++; }
        public bool Write(ClipItem item, byte[] png, bool plain)
        {
            var s = new ClipSnapshot { Owner = "hallowcapture" };
            if (item.Kind == "image" && !plain) { s.Png = png; s.ImageW = item.W; s.ImageH = item.H; s.Formats.Add("PNG"); }
            else if (item.Kind == "files" && !plain) { s.Files = new List<string>(item.Files ?? new List<string>()); s.Formats.Add("CF_HDROP"); }
            else { s.Text = item.Kind == "files" ? string.Join(Environment.NewLine, item.Files ?? new List<string>()) : item.Text; s.Formats.Add("CF_UNICODETEXT"); if (!plain) { s.Rtf = item.Rtf; s.Html = item.Html; } }
            Writes++; Put(s); return true;
        }
        public bool SetImage(byte[] png, int w, int h) { Writes++; Put(new ClipSnapshot { Png = png, ImageW = w, ImageH = h, Owner = "hallowcapture", Formats = new List<string> { "PNG" } }); return true; }
        public bool SetText(string text) { Writes++; Put(new ClipSnapshot { Text = text, Owner = "hallowcapture", Formats = new List<string> { "CF_UNICODETEXT" } }); return true; }
        public bool SetFiles(List<string> files) { Writes++; Put(new ClipSnapshot { Files = new List<string>(files), Owner = "hallowcapture", Formats = new List<string> { "CF_HDROP" } }); return true; }
    }

    [DataContract]
    public class ClipItem
    {
        [DataMember] public string Id;
        [DataMember] public string Kind;          // text | image | files
        [DataMember] public string Text, Rtf, Html;
        [DataMember] public List<string> Files;
        [DataMember] public int W, H;             // picture size
        [DataMember] public long Ticks;           // when it was copied (UTC)
        [DataMember] public bool Pinned;
        [DataMember] public bool Secret;          // looked like a password / code: forgotten after a minute
        [DataMember] public string Hash;          // to spot the same thing copied again
        [DataMember] public string Source;        // the app it was copied from (process name) - for its icon, never shown to other apps
        [DataMember] public string SourcePath;    // that app's exe
        [DataMember] public int Copies;           // how many times this exact thing was copied (0 = once, from 1.0)
        public DateTime Time { get { return new DateTime(Ticks, DateTimeKind.Utc); } }
        public int Times { get { return Math.Max(1, Copies); } }
        // items that are "the same" for the popup: text ignoring case and spacing, the same file list, the same picture
        public string GroupKey
        {
            get
            {
                if (Kind == "text") return "t:" + Regex.Replace(Text ?? "", @"\s+", " ").Trim().ToLowerInvariant();
                if (Kind == "files") return "f:" + string.Join("|", (Files ?? new List<string>()).Select(f => f.ToLowerInvariant()).OrderBy(f => f));
                return "i:" + Hash;
            }
        }
        // one line for the list
        public string Preview
        {
            get
            {
                if (Kind == "image") return "Picture " + W + " x " + H;
                if (Kind == "files") { var f = Files ?? new List<string>(); return f.Count == 1 ? Path.GetFileName(f[0]) : f.Count + " files: " + string.Join(", ", f.Take(3).Select(Path.GetFileName)); }
                var t = Regex.Replace(Text ?? "", @"\s+", " ").Trim();
                return t.Length > 160 ? t.Substring(0, 160) + "..." : t;
            }
        }
        public bool Matches(string q)
        {
            if (string.IsNullOrWhiteSpace(q)) return true;
            q = q.Trim();
            if (Kind == "text") return (Text ?? "").IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
            if (Kind == "files") return (Files ?? new List<string>()).Any(f => f.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0);
            return "picture image".IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }
    }

    public static class ClipPrivacy
    {
        // password managers and the family's own secret keepers: their copies never go in the history
        public static readonly string[] SecretApps = {
            "hallowkeys", "hallowauthenticator", "nordpass", "keepass", "keepassxc", "keepassx", "bitwarden", "1password", "lastpass", "dashlane", "keeper", "keeperpasswordmanager",
            "roboform", "enpass", "protonpass", "proton pass", "passwordsafe", "pwsafe", "kpcli", "authy", "authy desktop", "winauth", "keepassium", "nordpass-background-app" };
        public static bool IsSecretApp(string process)
        {
            if (string.IsNullOrWhiteSpace(process)) return false;
            var p = process.Trim().ToLowerInvariant(); if (p.EndsWith(".exe")) p = p.Substring(0, p.Length - 4);
            return SecretApps.Contains(p) || p.StartsWith("keepass") || p.StartsWith("1password") || p.StartsWith("bitwarden") || p.StartsWith("nordpass");
        }
        // why the source app asked us not to keep it, or null. Formats: "ExcludeClipboardContentFromMonitorProcessing" (any data),
        // "Clipboard Viewer Ignore" (any data), "CanIncludeInClipboardHistory" = DWORD 0
        public static string FormatReason(ClipSnapshot s)
        {
            if (s == null) return "nothing";
            Func<string, bool> has = n => s.Formats.Any(f => string.Equals(f, n, StringComparison.OrdinalIgnoreCase)) || s.Markers.ContainsKey(n);
            if (has("ExcludeClipboardContentFromMonitorProcessing")) return "marked private by the app";
            if (has("Clipboard Viewer Ignore")) return "marked private by the app";
            byte[] d;
            if (s.Markers.TryGetValue("CanIncludeInClipboardHistory", out d) && d != null && d.Length >= 4 && BitConverter.ToInt32(d, 0) == 0) return "the app said no to clipboard history";
            return null;
        }
        // null = keep it; otherwise why it was skipped
        public static string SkipReason(ClipSnapshot s, bool paused) { return SkipReason(s, paused, null); }
        // 1.6: `excluded` = the user's own list of apps whose copies are never kept (process names), on top of the password managers
        public static string SkipReason(ClipSnapshot s, bool paused, IList<string> excluded)
        {
            if (paused) return "history is paused";
            if (s == null) return "nothing";
            var f = FormatReason(s); if (f != null) return f;
            if (IsSecretApp(s.Owner)) return "copied from a password manager";
            if (IsExcluded(s.Owner, excluded)) return "copied from an app you excluded";
            return null;
        }
        // ---- 1.6: the user's list. Names are kept the way Windows' Task Manager shows the process: lower case, no folder, no .exe.
        public const int MaxExcluded = 100;
        public static string AppName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var p = s.Trim().Trim('"').Trim();
            try { if (p.IndexOfAny(new[] { '\\', '/' }) >= 0) p = System.IO.Path.GetFileName(p.TrimEnd('\\', '/')); } catch { }
            p = p.ToLowerInvariant(); if (p.EndsWith(".exe")) p = p.Substring(0, p.Length - 4);
            p = p.Trim(); if (p.Length == 0 || p.Length > 80 || p.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) return null;
            return p;
        }
        public static List<string> CleanApps(IEnumerable<string> list)
        {
            var o = new List<string>(); if (list == null) return o;
            foreach (var a in list) { var n = AppName(a); if (n != null && !o.Contains(n)) o.Add(n); if (o.Count >= MaxExcluded) break; }
            return o;
        }
        public static bool IsExcluded(string process, IList<string> excluded)
        {
            if (excluded == null || excluded.Count == 0) return false;
            var p = AppName(process); return p != null && excluded.Contains(p);
        }

        // ---- "looks like a password or code": one token, no spaces
        //   - 4 to 8 digits (one-time codes, PINs), also "123 456" / "123-456"
        //   - 8 to 128 characters with at least 3 of lower / upper / digit / symbol and high entropy, that isn't a web address,
        //     e-mail, file path, number or ordinary word
        public static bool LooksSecret(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var t = text.Trim();
            if (t.Length == 0 || t.Length > 128 || t.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0) return false;
            var compact = Regex.Replace(t, @"^(\d{3})[ -](\d{3})$", "$1$2");
            if (Regex.IsMatch(compact, @"^\d{4,8}$")) return true;
            if (t.Contains(" ")) return false;
            if (t.Length < 8) return false;
            if (Regex.IsMatch(t, @"^(https?|ftp|file)://", RegexOptions.IgnoreCase) || Regex.IsMatch(t, @"^www\.", RegexOptions.IgnoreCase)) return false;
            if (Regex.IsMatch(t, @"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")) return false;            // e-mail
            if (Regex.IsMatch(t, @"^([A-Za-z]:\\|\\\\|/|~/|\.\.?[\\/])")) return false;          // a path
            if (Regex.IsMatch(t, @"^[+-]?[\d.,]+$")) return false;                               // a number
            if (Regex.IsMatch(t, @"^#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?$")) return false;           // a colour
            if (Regex.IsMatch(t, @"^[A-Za-z][a-z]+$")) return false;                             // a word
            int classes = (Regex.IsMatch(t, "[a-z]") ? 1 : 0) + (Regex.IsMatch(t, "[A-Z]") ? 1 : 0) + (Regex.IsMatch(t, "[0-9]") ? 1 : 0) + (Regex.IsMatch(t, @"[^A-Za-z0-9]") ? 1 : 0);
            if (classes < 3) return t.Length >= 20 && classes >= 2 && Entropy(t) >= 4.0 && Regex.IsMatch(t, "[0-9]") && Regex.IsMatch(t, "[A-Za-z]");   // long random tokens / keys
            return Entropy(t) >= 3.0;
        }
        // Shannon entropy in bits per character
        public static double Entropy(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            return -s.GroupBy(c => c).Select(g => g.Count() / (double)s.Length).Sum(p => p * Math.Log(p, 2));
        }
    }

    public class ClipStore
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HallowCapture.history.v1");
        public readonly string Dir;
        readonly Func<DateTime> now;
        public List<ClipItem> Items = new List<ClipItem>();   // newest first
        public int MaxItems = 200, MaxDays = 30;
        public long MaxImageBytes = 24L * 1024 * 1024;     // one picture (PNG) - bigger ones are shrunk
        public long MaxImagesTotal = 300L * 1024 * 1024;   // all pictures together - the oldest unpinned go first
        public bool ForgetSecrets = true;
        public static readonly TimeSpan SecretLife = TimeSpan.FromMinutes(1);

        public ClipStore(string dir, Func<DateTime> utcNow) { Dir = dir; now = utcNow ?? (() => DateTime.UtcNow); }
        string IndexPath { get { return Path.Combine(Dir, "index.bin"); } }
        string ImagePath(string id) { return Path.Combine(Dir, "img-" + id + ".bin"); }

        public static byte[] Protect(byte[] plain) { return ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser); }
        public static byte[] Unprotect(byte[] data) { return ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser); }

        public void Load()
        {
            Items = new List<ClipItem>();
            try
            {
                if (!File.Exists(IndexPath)) return;
                var plain = Unprotect(File.ReadAllBytes(IndexPath));
                using (var ms = new MemoryStream(plain)) Items = ((List<ClipItem>)new DataContractJsonSerializer(typeof(List<ClipItem>)).ReadObject(ms)) ?? new List<ClipItem>();
                Array.Clear(plain, 0, plain.Length);
            }
            catch { Items = new List<ClipItem>(); }   // unreadable (another user, a damaged file): start empty
            Prune();
        }
        public void Save()
        {
            Directory.CreateDirectory(Dir);
            byte[] plain;
            using (var ms = new MemoryStream()) { new DataContractJsonSerializer(typeof(List<ClipItem>)).WriteObject(ms, Items); plain = ms.ToArray(); }
            var enc = Protect(plain); Array.Clear(plain, 0, plain.Length);
            var tmp = IndexPath + ".tmp"; File.WriteAllBytes(tmp, enc);
            if (File.Exists(IndexPath)) File.Replace(tmp, IndexPath, null); else File.Move(tmp, IndexPath);
            // pictures nobody lists any more
            try { foreach (var f in Directory.GetFiles(Dir, "img-*.bin")) { var id = Path.GetFileNameWithoutExtension(f).Substring(4); if (!Items.Any(i => i.Id == id)) File.Delete(f); } } catch { }
        }

        public static string HashOf(ClipSnapshot s)
        {
            using (var sha = SHA256.Create())
            {
                byte[] data = s.Png ?? Encoding.UTF8.GetBytes(s.Files != null && s.Files.Count > 0 ? "files:" + string.Join("|", s.Files) : "text:" + (s.Text ?? ""));
                return Convert.ToBase64String(sha.ComputeHash(data)).Substring(0, 22);
            }
        }

        // keeps a snapshot (already checked by ClipPrivacy); returns the item, or null when there was nothing to keep
        public ClipItem Add(ClipSnapshot s)
        {
            if (s == null) return null;
            string kind = s.Png != null ? "image" : s.Files != null && s.Files.Count > 0 ? "files" : !string.IsNullOrEmpty(s.Text) && s.Text.Trim().Length > 0 ? "text" : null;
            if (kind == null) return null;
            var hash = HashOf(s);
            var same = Items.FirstOrDefault(i => i.Hash == hash);
            if (same != null)
            {
                Items.Remove(same); same.Ticks = now().Ticks; same.Copies = same.Times + 1;
                if (s.Owner != null) { same.Source = s.Owner; same.SourcePath = s.OwnerPath; }
                Items.Insert(0, same); Prune(); return same;
            }
            var it = new ClipItem { Id = Guid.NewGuid().ToString("N"), Kind = kind, Ticks = now().Ticks, Hash = hash, Source = s.Owner, SourcePath = s.OwnerPath, Copies = 1 };
            if (kind == "text") { it.Text = s.Text; it.Rtf = s.Rtf; it.Html = s.Html; it.Secret = ClipPrivacy.LooksSecret(s.Text); }
            else if (kind == "files") it.Files = new List<string>(s.Files);
            else
            {
                var png = s.Png; it.W = s.ImageW; it.H = s.ImageH;
                if (png.LongLength > MaxImageBytes)
                {
                    try { var b = Img.Shrink(Img.Decode(png), 2560); png = Img.Encode(b, "png", 90); it.W = b.PixelWidth; it.H = b.PixelHeight; } catch { return null; }
                    if (png.LongLength > MaxImageBytes) return null;
                }
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(ImagePath(it.Id), Protect(png));
            }
            Items.Insert(0, it);
            Prune();
            return it;
        }
        public byte[] Image(ClipItem it)
        {
            try { var f = ImagePath(it.Id); return File.Exists(f) ? Unprotect(File.ReadAllBytes(f)) : null; } catch { return null; }
        }
        // the limits: secrets after a minute, then age, then count, then the pictures' total size (pinned items stay)
        public int Prune()
        {
            int before = Items.Count; var t = now();
            Items.RemoveAll(i => !i.Pinned && ForgetSecrets && i.Secret && t - i.Time >= SecretLife);
            Items.RemoveAll(i => !i.Pinned && t - i.Time > TimeSpan.FromDays(MaxDays));
            var unpinned = Items.Where(i => !i.Pinned).ToList();
            foreach (var x in unpinned.Skip(MaxItems)) Items.Remove(x);
            long total = 0;
            foreach (var i in Items.Where(i => i.Kind == "image").ToList())
            {
                long len = 0; try { var f = ImagePath(i.Id); if (File.Exists(f)) len = new FileInfo(f).Length; } catch { }
                total += len; if (total > MaxImagesTotal && !i.Pinned) Items.Remove(i);
            }
            return before - Items.Count;
        }
        // pinned first (newest first), then everything else newest first; filtered by the search
        public List<ClipItem> View(string query)
        {
            return Items.Where(i => i.Pinned).Concat(Items.Where(i => !i.Pinned)).Where(i => i.Matches(query)).ToList();
        }
        // the popup's list: like View, but items that are the same (GroupKey) are one row - the newest - with every copy counted
        public List<ClipGroup> Groups(string query)
        {
            var list = new List<ClipGroup>(); var byKey = new Dictionary<string, ClipGroup>();
            foreach (var i in View(query))
            {
                ClipGroup g;
                if (byKey.TryGetValue(i.GroupKey, out g)) { g.All.Add(i); if (i.Pinned) g.Pinned = true; continue; }
                g = new ClipGroup { Item = i, Pinned = i.Pinned }; g.All.Add(i); byKey[i.GroupKey] = g; list.Add(g);
            }
            return list;
        }
        public bool Pin(string id, bool on) { var i = Items.FirstOrDefault(x => x.Id == id); if (i == null) return false; i.Pinned = on; return true; }
        public bool Delete(string id)
        {
            var i = Items.FirstOrDefault(x => x.Id == id); if (i == null) return false;
            Items.Remove(i); try { var f = ImagePath(id); if (File.Exists(f)) File.Delete(f); } catch { }
            return true;
        }
        // everything except pinned items
        public int Clear()
        {
            var gone = Items.Where(i => !i.Pinned).ToList();
            foreach (var i in gone) Delete(i.Id);
            return gone.Count;
        }
        public DateTime? NextSecretExpiry()
        {
            var s = Items.Where(i => i.Secret && !i.Pinned).Select(i => (DateTime?)(i.Time + SecretLife)).OrderBy(x => x).FirstOrDefault();
            return ForgetSecrets ? s : null;
        }
    }

    public class ClipGroup
    {
        public ClipItem Item;                                // the newest (or the pinned one, listed first)
        public readonly List<ClipItem> All = new List<ClipItem>();
        public bool Pinned;
        public int Copies { get { return All.Sum(i => i.Times); } }
    }

    // sends Ctrl+V to a window (WinPaste on the desktop; tests use a stand-in that only records)
    public interface IPaster { bool Paste(IntPtr target); }

    // the history's logic: clipboard change -> privacy -> store; paste an item back
    public class ClipHistory
    {
        public readonly IClipboard Clip; public readonly ClipStore Store; readonly IPaster paster;
        public Func<bool> Paused = () => false;
        public Func<bool> Enabled = () => true;
        public Func<IList<string>> Excluded = () => null;   // 1.6: the user's list of apps whose copies are never kept
        public string LastSkip;   // why the last change wasn't kept (for tests and the tooltip; never the content)
        uint ownSeq;
        public event Action Changed;

        public ClipHistory(IClipboard clip, ClipStore store, IPaster paste) { Clip = clip; Store = store; paster = paste; }

        // the clipboard changed: keep it if it may be kept
        public ClipItem OnClipboardChanged()
        {
            LastSkip = null;
            if (!Enabled()) { LastSkip = "history is off"; return null; }
            if (Clip.Sequence == ownSeq && ownSeq != 0) { LastSkip = "our own paste"; return null; }
            var snap = Clip.Read(); if (snap == null) { LastSkip = "couldn't open the clipboard"; return null; }
            var why = ClipPrivacy.SkipReason(snap, Paused(), Excluded()); if (why != null) { LastSkip = why; return null; }
            var it = Store.Add(snap);
            if (it == null) { LastSkip = "nothing to keep"; return null; }
            try { Store.Save(); } catch { }
            var c = Changed; if (c != null) c();
            return it;
        }
        // puts the item on the clipboard (moved to the top) and pastes it into target (IntPtr.Zero = only copy)
        public bool Paste(ClipItem it, bool plain, IntPtr target)
        {
            if (it == null) return false;
            byte[] png = it.Kind == "image" ? Store.Image(it) : null;
            if (it.Kind == "image" && png == null) return false;
            if (!Clip.Write(it, png, plain)) return false;
            ownSeq = Clip.Sequence;
            Store.Items.Remove(it); it.Ticks = DateTime.UtcNow.Ticks; Store.Items.Insert(0, it);
            try { Store.Save(); } catch { }
            var c = Changed; if (c != null) c();
            return target == IntPtr.Zero || paster == null || paster.Paste(target);
        }
        // a picture as a file: written (decrypted) to a PNG in dir, that file put on the clipboard, then Ctrl+V. The file is deleted
        // by Controller after a day (CleanPasteFolder). Returns the file, or null.
        public string PasteAsFile(ClipItem it, IntPtr target, string dir, DateTime localNow)
        {
            if (it == null || it.Kind != "image") return null;
            var png = Store.Image(it); if (png == null) return null;
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "Picture " + localNow.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + ".png");
            for (int n = 2; File.Exists(path) && n < 100; n++) path = Path.Combine(dir, "Picture " + localNow.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + " (" + n + ").png");
            File.WriteAllBytes(path, png);
            if (!Clip.SetFiles(new List<string> { path })) return null;
            ownSeq = Clip.Sequence;
            if (target != IntPtr.Zero && paster != null) paster.Paste(target);
            return path;
        }
        // "paste as file" pictures older than a day go (only our own "Picture *.png" names, only in that folder)
        public static int CleanPasteFolder(string dir, DateTime utcNow)
        {
            int n = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (var f in Directory.GetFiles(dir, "Picture *.png", SearchOption.TopDirectoryOnly))
                    try { if (utcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(1)) { File.Delete(f); n++; } } catch { }
            }
            catch { }
            return n;
        }
        // our own copy of a capture / OCR text: noted so the history doesn't keep it twice from the change message
        public void MarkOwn() { ownSeq = Clip.Sequence; }
        public int Tidy() { var n = Store.Prune(); if (n > 0) { try { Store.Save(); } catch { } var c = Changed; if (c != null) c(); } return n; }
    }
}
