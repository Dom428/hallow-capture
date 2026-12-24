// Hallow Capture 1.2 - the controller's library side: opening the library window, the lazily built (opt-in, encrypted) text index,
// "Copy for Discord" for pictures and recordings, "Edit in Hallow Paint", and moving files to the Recycle Bin (a fake bin in test mode).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture
{
    public partial class Controller
    {
        LibraryWindow library; ThumbLoader thumbs; OcrIndexer indexer; OcrIndex ocrIndex;
        int ocrDone, ocrTotal;

        // the Recycle Bin - in test mode files go to <testdir>\recycled instead (the real Recycle Bin is never touched by tests)
        public string Recycle(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                if (Paths.TestMode)
                {
                    var bin = Path.Combine(Paths.Dir, "recycled"); Directory.CreateDirectory(bin);
                    File.Move(path, Path.Combine(bin, Path.GetFileName(path))); return null;
                }
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                return null;
            }
            catch (Exception e) { return e.Message; }
        }

        public OcrIndex OcrIndexStore { get { if (ocrIndex == null) { ocrIndex = new OcrIndex(SnapMode ? Path.Combine(Path.GetTempPath(), "HallowCaptureSnapNeverWritten", "ocr.bin") : OcrIndex.DefaultFile); if (S.OcrSearch) ocrIndex.Load(); } return ocrIndex; } }
        public void SetOcrSearch(bool on)
        {
            S.OcrSearch = on; S.Save(); WriteStatus(false);
            if (!on) { if (indexer != null) { indexer.Stop(); indexer.Wait(3000); } OcrIndexStore.Delete(); ocrDone = ocrTotal = 0; }
            else { OcrIndexStore.Load(); StartIndexing(); }
            if (library != null) library.UpdateOcrLine();
        }
        string OcrStatusText()
        {
            var pics = library == null ? 0 : Library.Scan(S.SaveFolderRoot).Count(i => i.Picture);
            if (indexer != null && indexer.Error != null) return "Text search isn't available on this PC. Details: Windows' OCR: " + indexer.Error;
            var gone = OcrNote; var tail = gone == null ? "" : " " + gone;   // 1.7
            if (indexer != null && indexer.Running) return "Reading the text in your pictures on this PC: " + ocrDone + " of " + ocrTotal + " (a few at a time, paused during games). Stored encrypted." + tail;
            int others = OcrOthers;
            if (others > 0) tail += " " + others + (others == 1 ? " was" : " were") + " read in another language - Hallow Capture's Screenshots page can read " + (others == 1 ? "it" : "them") + " again.";
            return "On - " + OcrIndexStore.Count + " of " + pics + " pictures read on this PC. Stored encrypted for your Windows account; turning it off deletes it." + tail;
        }
        void StartIndexing()
        {
            if (!S.OcrSearch || library == null || SnapMode) return;
            if (indexer != null && indexer.Running) return;
            var items = Library.Scan(S.SaveFolderRoot);
            OcrIndexStore.Prune(items);
            indexer = new OcrIndexer { Pause = () => !Paths.TestMode && Games.FullscreenOn };
            var mine = indexer;
            mine.Read = b => { string used; var text = Ocr.Read(b, out used); mine.Language = used; return text; };   // 1.7: in the picked language
            ocrDone = 0; ocrTotal = OcrIndexer.Todo(items, OcrIndexStore).Count;
            indexer.Progress = (d, t) => { ocrDone = d; ocrTotal = t; if (d % 5 == 0 || d == t) ui.BeginInvoke(new Action(() => { if (library != null) library.UpdateOcrLine(); })); };
            indexer.Done = () => ui.BeginInvoke(new Action(() => { if (library != null && indexer == mine) { library.UpdateOcrLine(); if (library.Query.Trim().Length > 0) library.Fill(); if (mine.Error == null && OcrWaiting > 0 && mine.Wait(1000)) StartIndexing(); } }));   // 1.7: more to read again was asked for meanwhile
            indexer.Start(items, OcrIndexStore);
        }
        void StopLibraryWork()
        {
            if (indexer != null) { indexer.Stop(); indexer.Wait(4000); indexer = null; }
            if (thumbs != null) thumbs.Cancel();
        }

        public const string ReadOnlyNote = "That's in one of your other folders - Hallow Capture only shows those, it never changes or deletes them.";   // 1.6
        public LibraryHost MakeLibraryHost()
        {
            if (thumbs == null) thumbs = new ThumbLoader(ui);
            return new LibraryHost
            {
                Items = () => Library.ScanAll(S.SaveFolderRoot, S.LibraryFolders),   // 1.6: and the other folders, read only
                OcrText = it => S.OcrSearch ? OcrIndexStore.Text(it) : null,
                OcrOn = () => S.OcrSearch, SetOcr = SetOcrSearch, OcrStatus = OcrStatusText,
                Thumb = (it, done) => thumbs.Request(it, done), CancelThumbs = () => thumbs.Cancel(),
                Open = it => { try { Process.Start(new ProcessStartInfo(it.Path) { UseShellExecute = true }); return null; } catch (Exception e) { return "Couldn't open it: " + e.Message; } },
                Copy = it =>
                {
                    try
                    {
                        if (it.Video) { Clip.SetFiles(new List<string> { it.Path }); return "The file is on the clipboard - paste it into a chat or a folder."; }
                        var b = Img.Load(it.Path); CopyImage(b); return "Copied the picture.";
                    }
                    catch (Exception e) { return "Couldn't copy it: " + e.Message; }
                },
                Folder = it => { try { Process.Start("explorer.exe", "/select,\"" + it.Path + "\""); return null; } catch (Exception e) { return e.Message; } },
                Paint = it => it.ReadOnly ? ReadOnlyNote : HallowPaint.Launch(it.Path),
                Trim = it => { if (it.ReadOnly) return ReadOnlyNote; OpenTrim(it.Path); return null; },   // 1.4
                PaintAvailable = () => HallowPaint.Find() != null,
                Discord = (it, report) =>
                {
                    if (it.Video) DiscordVideo(it.Path, report);
                    else { BitmapSource b = null; try { b = Img.Load(it.Path); } catch (Exception e) { report("Couldn't read it: " + e.Message); return; } DiscordImage(b, it.Path, report); }
                },
                Delete = it => { if (it.ReadOnly) return ReadOnlyNote; var err = Recycle(it.Path); if (err == null) { thumbs.Forget(it); if (S.OcrSearch) OcrIndexStore.Prune(Library.Scan(S.SaveFolderRoot)); } return err == null ? null : "Couldn't delete it: " + err; },
                Closed = () => { library = null; StopLibraryWork(); },
            };
        }
        public void OpenLibrary()
        {
            if (Paths.TestMode && Environment.GetEnvironmentVariable("HALLOW_CAPTURE_TEST_SHOW") != "1") return;
            if (!Paths.TestMode && Games.FullscreenOn) { Flash("image", "The library doesn't open over a full-screen game (it would take focus).", 4); return; }
            if (library == null) { library = new LibraryWindow(MakeLibraryHost()); StartIndexing(); }
            library.Show(); if (library.WindowState == WindowState.Minimized) library.WindowState = WindowState.Normal; library.Activate();
        }

        // ---- Copy for Discord: the work runs on its own (STA - WPF draws the JPG) thread; `report` is called on the UI thread
        public void DiscordImage(BitmapSource img, string file, Action<string> report)
        {
            var stem = file != null ? Path.GetFileNameWithoutExtension(file) : Naming.FileName(DateTime.Now, "png").Replace(".png", "");
            RunDiscord(() => { string note; var path = Discord.SaveImage(img, stem, DateTime.Now, out note); return Tuple.Create(path, note); }, report);
        }
        public void DiscordVideo(string path, Action<string> report)
        {
            var limit = Discord.LimitBytes(S.DiscordLimitMb);
            RunDiscord(() => { string note; var p = Discord.MakeVideo(path, limit, DateTime.Now, msg => ui.BeginInvoke(new Action(() => report(msg))), out note); return Tuple.Create(p, note); }, report);
        }
        public readonly ManualResetEvent DiscordIdle = new ManualResetEvent(true);
        public string LastDiscordFile;
        void RunDiscord(Func<Tuple<string, string>> work, Action<string> report)
        {
            Discord.Clean(Discord.OutDir, DateTime.UtcNow);
            DiscordIdle.Reset();
            var t = new Thread(() =>
            {
                string msg; Tuple<string, string> r = null;
                try { r = work(); msg = "Ready for Discord - paste it into the chat (Ctrl+V). " + char.ToUpperInvariant(r.Item2[0]) + r.Item2.Substring(1) + "."; }
                catch (Exception e) { msg = "Couldn't make a copy for Discord: " + e.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    if (r != null) { LastDiscordFile = r.Item1; try { Clip.SetFiles(new List<string> { r.Item1 }); } catch { } }
                    report(msg); DiscordIdle.Set();
                }));
            }) { IsBackground = true, Name = "discord" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
    }
}
