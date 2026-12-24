// Hallow Capture settings: %APPDATA%\HallowCapture\settings.json (never clipboard contents - those live in the encrypted history store).
// Developer tests: HALLOW_CAPTURE_TESTDIR = the data folder, a separate pipe and mutex, no global hotkeys, no clipboard listener
// (an in-memory clipboard instead), no tray icon, no update check and a made-up screen instead of the real one.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace HallowCapture
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_CAPTURE_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowCapture"); } }
        public static string HistoryDir { get { return Path.Combine(Dir, "history"); } }
        // "paste as file" pictures from the history (deleted after a day)
        public static string PasteDir { get { return TestDir != null ? Path.Combine(TestDir, "paste") : Path.Combine(Path.GetTempPath(), "Hallow Capture paste"); } }
        // the default save root: %USERPROFILE%\Hallow Captures (not Documents / Pictures - Controlled folder access guards those)
        public static string DefaultSaveRoot { get { return TestDir != null ? Path.Combine(TestDir, "Hallow Captures") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Hallow Captures"); } }
    }

    [DataContract]
    public class CaptureSettings
    {
        public static bool Frozen;   // --snap: never saved
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }

        // ---- screenshots
        [DataMember] public bool AutoCopy = true;
        [DataMember] public bool AutoSave = true;
        [DataMember] public bool ShowCard = true;
        [DataMember] public string SaveRoot;            // null = Paths.DefaultSaveRoot; files go in <root>\yyyy-MM
        [DataMember] public string Format = "png";      // png | jpg | webp (only when Windows has a WebP encoder)
        [DataMember] public string RecordFormat = "mp4";   // mp4 | gif (mp4 falls back to gif when Windows can't write it)
        [DataMember] public int JpgQuality = 90;
        [DataMember] public int Delay = 5;              // seconds for "Delayed" (3, 5 or 10)
        // ---- 1.2: library and Discord
        [DataMember] public int DiscordLimitMb = 10;    // 10 | 25 | 50 - "Copy for Discord" keeps recordings under this
        [DataMember] public bool OcrSearch;             // opt-in: the library reads the text in your pictures (encrypted index)
        // ---- 1.4: recording length and sound (older settings files load with 60 s and no sound - what 1.1 - 1.3 did)
        [DataMember] public int RecordLimit = 60;       // seconds: 30 | 60 | 300, 0 = no limit (stop with Stop or the record key)
        [DataMember] public bool RecordSystemSound;     // MP4 only: what the PC plays (WASAPI loopback of the default speakers)
        [DataMember] public bool RecordMic;             // MP4 only: the default microphone, mixed in
        // ---- 1.5: which sound devices (null = Windows' default, what 1.4 used), remembered by the device's id - its name is kept only
        // to say which one is missing; a device that's gone falls back to the default. And which way a scrolling capture scrolls.
        [DataMember] public string RecordSpeakerId;     // the speakers whose sound is recorded (WASAPI loopback)
        [DataMember] public string RecordSpeakerName;
        [DataMember] public string RecordMicId;         // the microphone
        [DataMember] public string RecordMicName;
        [DataMember] public string ScrollDirection = "down";   // down | right (wide spreadsheets, timelines)
        // ---- 1.6: a scrolling capture scrolls the page back afterwards; apps whose copies are never kept; other folders the library shows
        [DataMember] public bool ScrollBack = true;     // put the page back where it was (older files load with it on)
        [DataMember] public List<string> HistoryExclude;   // process names (lower case, no .exe) - on top of the password managers
        [DataMember] public List<string> LibraryFolders;   // shown read only in the library (an old save folder, Pictures\Screenshots)
        // ---- 1.7: the OCR language (null = the same as Windows, what every version did); its name only to say which one is gone.
        // The words quick redact hides are NOT here: they're encrypted in redact\words.bin (MyWords.cs)
        [DataMember] public string OcrLanguage;
        [DataMember] public string OcrLanguageName;
        // ---- hotkeys: "" = none, null = the default for this PC (see Hotkeys.Defaults)
        [DataMember] public Dictionary<string, string> Keys;
        // ---- clipboard history
        [DataMember] public bool HistoryOn = true;
        [DataMember] public bool HistoryPaused;
        [DataMember] public int MaxItems = 200;
        [DataMember] public int MaxDays = 30;
        [DataMember] public bool ForgetSecrets = true;  // items that look like passwords / codes are forgotten after a minute
        // ---- family
        [DataMember] public bool UseHallowIcon = true;
        [DataMember] public bool UseHallowAccent = true;
        [DataMember] public string Look = HallowCapture.Look.Follow;
        [DataMember] public string LastUpdateCheck;
        [DataMember] public string LastCrashShown;
        [DataMember] public bool TrayHintShown;
        [DataMember] public string CountDay;            // captures today (a count only)
        [DataMember] public int CountToday;

        [OnDeserializing] void Defaults(StreamingContext c) { AutoCopy = true; AutoSave = true; ShowCard = true; Format = "png"; RecordFormat = "mp4"; JpgQuality = 90; Delay = 5; DiscordLimitMb = 10; RecordLimit = 60; ScrollDirection = "down"; ScrollBack = true; HistoryOn = true; MaxItems = 200; MaxDays = 30; ForgetSecrets = true; UseHallowIcon = true; UseHallowAccent = true; Look = HallowCapture.Look.Follow; }

        public static readonly int[] RecordLimits = { 30, 60, 300, 0 };
        public static string LimitText(int sec) { return sec <= 0 ? "no limit" : sec < 60 ? sec + " s" : sec / 60 + " min"; }
        public bool RecordSound { get { return RecordSystemSound || RecordMic; } }
        public string SaveFolderRoot { get { return string.IsNullOrWhiteSpace(SaveRoot) ? Paths.DefaultSaveRoot : SaveRoot; } }
        public string Key(string action) { string v; if (Keys != null && Keys.TryGetValue(action, out v) && v != null) return v; return null; }

        public void Fix()
        {
            if (Keys == null) Keys = new Dictionary<string, string>();
            HistoryExclude = ClipPrivacy.CleanApps(HistoryExclude);
            LibraryFolders = Library.CleanFolders(LibraryFolders, SaveFolderRoot);
            if (Format != "jpg" && !(Format == "webp" && Img.WebPAvailable)) Format = "png";
            if (RecordFormat != "gif") RecordFormat = "mp4";
            if (JpgQuality < 50 || JpgQuality > 100) JpgQuality = 90;
            if (Delay != 3 && Delay != 10) Delay = 5;
            if (!Discord.Limits.Contains(DiscordLimitMb)) DiscordLimitMb = 10;
            if (!RecordLimits.Contains(RecordLimit)) RecordLimit = 60;
            if (ScrollDirection != "right") ScrollDirection = "down";
            if (string.IsNullOrWhiteSpace(RecordSpeakerId)) { RecordSpeakerId = null; RecordSpeakerName = null; }
            if (string.IsNullOrWhiteSpace(RecordMicId)) { RecordMicId = null; RecordMicName = null; }
            OcrLanguage = OcrLanguages.CleanTag(OcrLanguage); if (OcrLanguage == null) OcrLanguageName = null;
            if (MaxItems < 10) MaxItems = 10; if (MaxItems > 2000) MaxItems = 2000;
            if (MaxDays < 1) MaxDays = 1; if (MaxDays > 365) MaxDays = 365;
            Look = HallowCapture.Look.Normalize(Look);
        }

        public static CaptureSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var f = File.OpenRead(FilePath))
                    {
                        var s = (CaptureSettings)new DataContractJsonSerializer(typeof(CaptureSettings), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).ReadObject(f);
                        if (s != null) { s.Fix(); return s; }
                    }
            }
            catch { }
            var d = new CaptureSettings(); d.Fix(); return d;
        }
        static readonly object saveLock = new object();
        public void Save()
        {
            if (Frozen) return;
            lock (saveLock)
            {
                try
                {
                    Directory.CreateDirectory(Paths.Dir);
                    var tmp = FilePath + ".tmp";
                    using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(CaptureSettings), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).WriteObject(f, this);
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                }
                catch { }
            }
        }
        // one more capture today (the count resets each day)
        public int Count(DateTime now)
        {
            var day = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (CountDay != day) { CountDay = day; CountToday = 0; }
            return ++CountToday;
        }
        public int Today(DateTime now) { return CountDay == now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ? CountToday : 0; }
    }

    // ---- file names: <root>\yyyy-MM\Capture yyyy-MM-dd HH-mm-ss.png, " (2)" etc. when two land in the same second
    public static class Naming
    {
        public static string Folder(string root, DateTime t) { return Path.Combine(root, t.ToString("yyyy-MM", CultureInfo.InvariantCulture)); }
        public static string SaveFilter { get { return "PNG picture|*.png|JPG picture|*.jpg" + (Img.WebPAvailable ? "|WebP picture|*.webp" : ""); } }
        public static string FileName(DateTime t, string ext) { return FileName("Capture", t, ext); }
        // 1.4 "Copy path": the full path in quotes, the way Windows' "Copy as path" gives it
        public static string QuotedPath(string path) { return "\"" + path + "\""; }
        public static string FileName(string stem, DateTime t, string ext)
        {
            var e = ext == "jpg" || ext == "webp" || ext == "mp4" || ext == "gif" ? ext : "png";
            return stem + " " + t.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + "." + e;
        }
        public static string Unique(string root, DateTime t, string ext, Func<string, bool> exists) { return Unique("Capture", root, t, ext, exists); }
        public static string Unique(string prefix, string root, DateTime t, string ext, Func<string, bool> exists)
        {
            var dir = Folder(root, t); var name = FileName(prefix, t, ext); var path = Path.Combine(dir, name);
            if (!exists(path)) return path;
            var stem = Path.GetFileNameWithoutExtension(name); var e = Path.GetExtension(name);
            for (int i = 2; i < 1000; i++) { var p = Path.Combine(dir, stem + " (" + i + ")" + e); if (!exists(p)) return p; }
            return Path.Combine(dir, stem + " " + Guid.NewGuid().ToString("N").Substring(0, 6) + e);
        }
        // folders Windows' Controlled folder access (Ransomware protection) guards by default: Documents, Pictures, Videos, Music,
        // Desktop, Favorites (and their OneDrive copies). A save there may be blocked - only a hint for the message, never a block of ours.
        public static bool LikelyProtected(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                var full = Path.GetFullPath(path).TrimEnd('\\') + "\\";
                var guarded = new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Favorites }
                    .Select(f => Environment.GetFolderPath(f)).Where(f => !string.IsNullOrEmpty(f)).ToList();
                var up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                foreach (var n in new[] { "Documents", "Pictures", "Videos", "Music", "Desktop" }) { guarded.Add(Path.Combine(up, n)); guarded.Add(Path.Combine(up, "OneDrive", n)); }
                return guarded.Any(g => full.StartsWith(g.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }
        // the message for a save that failed (Controlled folder access shows up as "access denied")
        public static string SaveError(string path, Exception e)
        {
            bool denied = e is UnauthorizedAccessException || (e is IOException && (e.HResult & 0xFFFF) == 5) || (e != null && e.Message.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0);
            if (denied && LikelyProtected(path))
                return "Windows blocked saving to " + Path.GetDirectoryName(path) + " - Ransomware protection (Controlled folder access) guards that folder. Hallow Guard's Allow helper (Ransomware page) can allow Hallow Capture, or pick another folder in Settings.";
            if (denied) return "Windows didn't allow saving to " + Path.GetDirectoryName(path) + ". If Ransomware protection is on, Hallow Guard's Allow helper can allow Hallow Capture; or pick another folder in Settings.";
            return "Couldn't save the capture: " + (e == null ? "unknown error" : e.Message);
        }
    }
}
