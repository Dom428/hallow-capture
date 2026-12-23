// Hallow Capture 1.6 tests: the frame-exact quick cut (made-up frame lists, then MP4s generated in the test folder), scrolling capture
// putting the page back (a made-up page), recording sound that follows a device switch (made-up sources only - no device is ever
// opened, Windows' device list is never asked for), the comment written into a recording's file info (a generated MP4), apps whose
// copies are never kept (made-up clipboard snapshots - never the real clipboard) and the library's other folders (temp folders only).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New16()
        {
            Plan16(); Exact16(); ExactHost16(); ExactWindow16();
            ScrollBack16(); Follow16(); Comment16(); RecordFollow16();
            Exclude16(); ExcludePage16();
            Folders16(); FoldersWindow16(); FoldersPage16();
            Settings16(); Version16();
        }
        // made-up key frame info: frames at i * 1000 / 30 ms (what Mp4Writer stores), a key frame every 2 s
        static KeyFrameInfo Made16(double sec)
        {
            var k = new KeyFrameInfo { Duration = (long)(sec * 1000) * T };
            for (int i = 0; i < sec * 30; i++) { long ms = i * 1000L / 30; k.Frames.Add(ms * T); if (i % 60 == 0) k.Keys.Add(ms * T); }
            return k;
        }
        static void Plan16()
        {
            var k = Made16(10);
            var p = QuickCut.PlanExact(k, 3200 * T, 5000 * T);
            Ok(p.First == 3200 * T && p.Key == 4000 * T && p.End == 5000 * T && p.Reencode, "1.6 exact cut: 3.2 - 5.0 s re-encodes 3.2 - 4.0 s, copies 4.0 - 5.0 s");
            p = QuickCut.PlanExact(k, 3210 * T, 4990 * T);
            Ok(p.First == 3200 * T && p.End == 5000 * T, "1.6 exact cut: the first picture is the one on screen at the start, the end is the next picture");
            p = QuickCut.PlanExact(k, 2500 * T, 3500 * T);
            Ok(p.First == 2500 * T && p.Key == p.End && p.End == 3500 * T, "1.6 exact cut: no key frame inside the part - all of it re-encoded");
            p = QuickCut.PlanExact(k, 4000 * T, 7000 * T);
            Ok(!p.Reencode && p.First == 4000 * T && p.Key == 4000 * T, "1.6 exact cut: starting on a key frame - nothing re-encoded");
            p = QuickCut.PlanExact(k, 8500 * T, 99999 * T);
            Ok(p.End == 10000 * T && p.First == 8500 * T, "1.6 exact cut: the end never goes past the recording");
            var d = QuickCut.DescribeExact(QuickCut.PlanExact(k, 3200 * T, 5000 * T));
            Ok(d.Contains("exactly") && d.Contains("0:03.2") && d.Contains("0:04.0") && d.Contains("re-encoded"), "1.6 exact cut: the window says which part is re-encoded (" + d + ")");
            Ok(QuickCut.DescribeExact(QuickCut.PlanExact(k, 4000 * T, 7000 * T)).Contains("copied as it is"), "1.6 exact cut: on a key frame it says everything is copied");
            Ok(QuickCut.ExactWhyNot(k) == null && QuickCut.ExactWhyNot(new KeyFrameInfo()) != null && QuickCut.ExactWhyNot(new KeyFrameInfo { Frames = { 0 }, Keys = { 0 }, Reordered = true }).Contains("B-frames"), "1.6 exact cut: a video with B-frames (or no frame times) says why it can't");
        }
        static void Exact16()
        {
            string src = null, err = null;
            try { src = MakeMp4("exact16.mp4", 320, 240, 6.0, true); } catch (Exception e) { err = e.Message; }
            Ok(src != null, "1.6 exact cut: a test MP4 is generated" + (err != null ? ": " + err : ""));
            if (src == null) return;
            var before = Sha(src);
            var k = QuickCut.KeyFrames(src, null);
            Ok(k.Frames.Count == 180 && !k.Reordered && k.Keys.Count == 3, "1.6 exact cut: every picture's time is read, none out of order (" + k.Frames.Count + ")");
            var plan = QuickCut.PlanExact(k, 3200 * T, 5000 * T);
            var dst = File14("exact16 (cut).mp4"); double lastP = 0; long bytes = 0; err = null;
            var sw = Stopwatch.StartNew();
            try { bytes = QuickCut.CopyExact(src, dst, plan, null, p => lastP = p); } catch (Exception e) { err = e.GetType().Name + ": " + e.Message; }
            var took = sw.ElapsedMilliseconds;
            Ok(err == null && bytes > 0, "1.6 exact cut: 3.2 - 5.0 s cut (" + took + " ms)" + (err != null ? ": " + err : ""));
            if (err != null) return;
            int frames, w, h; long first, last; double mean; VideoStats(dst, out frames, out first, out last, out mean, out w, out h);
            Ok(frames == 54 && w == 320 && h == 240, "1.6 exact cut: exactly the 54 pictures from 3.2 s up to 5.0 s (" + frames + ")");
            Ok(Math.Abs(mean - 192) < 14 && first <= 5, "1.6 exact cut: it starts on the picture at 3.2 s, not the key frame at 2 s (brightness " + Math.Round(mean) + ", want ~192)");
            Ok(Math.Abs(last - 1767) < 40, "1.6 exact cut: and ends on the last picture before 5.0 s (" + last + " ms)");
            long a1, a2; var rawSrc = RawVideoSample(src, 4000, out a1); var rawDst = RawVideoSample(dst, 800, out a2);
            Ok(rawSrc != null && rawDst != null && rawSrc.SequenceEqual(rawDst) && Math.Abs(a2 - 800) < 5, "1.6 exact cut: from the key frame at 4.0 s the pictures are copied byte for byte (" + a2 + " ms in the cut)");
            int rate, ch; long af; double rms; ReadAudio(dst, out rate, out ch, out af, out rms);
            Ok(rate == 48000 && Math.Abs(af - 86400) < 4000 && rms > 0.1, "1.6 exact cut: the sound from 3.2 s to 5.0 s is copied with it (" + af + " frames)");
            Ok(Sha(src) == before && lastP > 0.9 && !Directory.GetFiles(Dir, "hallow-cut-head-*").Any(), "1.6 exact cut: the recording is untouched, progress reported, the re-encoded part's temp file is gone");
        }

        // ---------------- the frame-exact cut through the controller's trim host, and its fallback
        static void ExactHost16()
        {
            var src = MakeMp4("xhost16.mp4", 320, 240, 6.0, true); var before = Sha(src);
            var ctl = new Controller(false); var host = ctl.MakeTrimHost(src, Clips.Info(src));
            KeyFrameInfo keys = null; bool got = false; host.KeyFrames(x => { keys = x; got = true; });
            var sw = Stopwatch.StartNew(); while (!got && sw.ElapsedMilliseconds < 20000) { Pump(); Thread.Sleep(20); }
            string est = null; host.Estimate(new TrimJob { Start = 3200, End = 5000, Quick = true, Exact = true }, x => est = x);
            Ok(est != null && est.Contains("frame-exact") && est.Contains("about"), "1.6 trim host: the frame-exact cut's size (" + est + ")");
            string file = null, msg = null; bool fin = false;
            Action<TrimJob> save = job => { fin = false; file = null; msg = null; host.Save(job, p => { }, (fl, m) => { file = fl; msg = m; fin = true; }); var s2 = Stopwatch.StartNew(); while (!fin && s2.ElapsedMilliseconds < 30000) { Pump(); Thread.Sleep(20); } if (file != null) made.Add(file); };
            save(new TrimJob { Start = 3200, End = 5000, Quick = true, Exact = true });
            int frames = 0, w, h; long first = 0, last; double mean = 0; if (file != null) VideoStats(file, out frames, out first, out last, out mean, out w, out h);
            Ok(file != null && msg.Contains("exactly your part") && msg.Contains("re-encoded") && frames == 54 && Math.Abs(mean - 192) < 14, "1.6 trim host: a frame-exact quick cut, 54 pictures from 3.2 s (" + msg + ")");
            // the two parts made to look different: it falls back to the key frames and says why - and nothing is left behind
            var keep = QuickCut.HeaderOf; QuickCut.HeaderOf = f => f.Contains("hallow-cut-head-") ? new byte[] { 1, 2, 3 } : keep(f);
            try { save(new TrimJob { Start = 3200, End = 5000, Quick = true, Exact = true, Target = Path.Combine(Dir, "xhost16 fallback") }); }
            finally { QuickCut.HeaderOf = keep; }
            if (file != null) VideoStats(file, out frames, out first, out last, out mean, out w, out h);
            Ok(file != null && msg.Contains("snapped") && msg.Contains("Frame-exact wasn't possible") && frames >= 118 && frames <= 121, "1.6 trim host: when the parts can't be joined it snaps to key frames and says why (" + frames + " frames: " + msg + ")");
            Ok(!Directory.GetFiles(Dir, "hallow-cut-head-*").Any() && Sha(src) == before, "1.6 trim host: no temp file left, the recording untouched");
            save(new TrimJob { Start = 3200, End = 5000, Quick = true, Exact = false, Target = Path.Combine(Dir, "xhost16 snapped") });
            Ok(file != null && msg.Contains("snapped") && !msg.Contains("Frame-exact"), "1.6 trim host: frame-exact off - the 1.5 quick cut (" + msg + ")");
            host.Closed();
        }
        static void ExactWindow16()
        {
            TrimJob saved = null; var keys = Made16(42);
            Func<KeyFrameInfo, TrimHost> make = k => new TrimHost
            {
                Name = "Recording.mp4", Info = new VideoInfo { W = 1280, H = 720, DurationMs = 42000, Fps = 30, Sound = true, Ext = "mp4", Bytes = 9000000 },
                Frame = (ms, done) => done(Img.Synthetic(320, 180)), Estimate = (job, done) => done(job.Exact ? "exact" : job.Quick ? "quick" : "normal"),
                Save = (job, p, done) => { saved = job; done(null, "x"); }, KeyFrames = done => done(k),
            };
            var w = new TrimWindow(make(keys)); w.SetRange(3200, 9100);
            Ok(!w.Exact, "1.6 trim window: frame-exact only applies to the quick cut");
            w.Quick = true;
            Ok(w.Exact && w.SnapText.Contains("exactly") && w.SnapText.Contains("0:03.2") && w.SnapText.Contains("0:04.0") && w.SnapText.Contains("re-encoded") && w.EstimateText == "exact", "1.6 trim window: quick cut is frame-exact by default and says what is re-encoded (" + w.SnapText + ")");
            w.SaveNow(); Ok(saved != null && saved.Quick && saved.Exact, "1.6 trim window: Save hands over the frame-exact cut");
            w.Exact = false;
            Ok(w.SnapText.Contains("snapped") && w.EstimateText == "quick", "1.6 trim window: frame-exact off - snapped to key frames, as in 1.5");
            w.SaveNow(); Ok(saved != null && saved.Quick && !saved.Exact, "1.6 trim window: and Save hands that over");
            w.Close();
            var noTimes = new KeyFrameInfo { Duration = 42000 * T }; for (long k = 0; k < 42000; k += 2000) noTimes.Keys.Add(k * T);
            var w2 = new TrimWindow(make(noTimes)); w2.SetRange(3200, 9100); w2.Quick = true;
            Ok(w2.SnapText.Contains("snapped") && w2.SnapText.Contains("frame-exact isn't possible"), "1.6 trim window: a video it can't cut exactly says so before saving (" + w2.SnapText + ")");
            w2.Close();
        }

        // ---------------- scrolling capture puts the page back (a made-up page)
        static void ScrollBack16()
        {
            var p = new FakeScrollPage(400, 300, 3000, 36, 24); p.Offset = 400;
            var ses = new ScrollSession(p) { SettleMs = 0 }; var img = ses.Run();
            Ok(img != null && ses.BackNotches > 0 && p.Offset <= 400 && p.Offset >= 400 - p.PxPerNotch, "1.6 scroll back: the page is put back where it was (" + p.Offset + " px, was 400; " + ses.BackNotches + " notches back)");
            var p0 = new FakeScrollPage(400, 300, 2000, 36, 24); var s0 = new ScrollSession(p0) { SettleMs = 0 }; s0.Run();
            Ok(p0.Offset == 0, "1.6 scroll back: from the top it ends at the top again");
            var p2 = new FakeScrollPage(400, 300, 2000, 36, 24) { IgnoreWheel = true }; var s2 = new ScrollSession(p2) { SettleMs = 0 }; s2.Run();
            Ok(s2.MethodUsed == "input" && p2.Offset == 0, "1.6 scroll back: with the method that worked (wheel input here)");
            var p3 = new FakeScrollPage(400, 300, 2000, 36, 24); var s3 = new ScrollSession(p3) { SettleMs = 0, ScrollBack = false }; s3.Run();
            Ok(p3.Offset == p3.MaxOffset && s3.BackNotches == 0, "1.6 scroll back: off - the page stays at the end (as in 1.5)");
            var p4 = new FakeScrollPage(400, 300, 2000, 36, 24) { NoBack = true }; var s4 = new ScrollSession(p4) { SettleMs = 0 }; var i4 = s4.Run();
            Ok(i4 != null && p4.Offset == p4.MaxOffset && s4.Note == null, "1.6 scroll back: a target that can't scroll back just stays (no error)");
            var p5 = new FakeScrollPage(260, 360, 1500, 32, 0) { Horizontal = true }; p5.Offset = 200; var s5 = new ScrollSession(p5) { SettleMs = 0 }; s5.Run();
            Ok(s5.Horizontal && p5.Offset <= 200 && p5.Offset >= 200 - p5.PxPerNotch, "1.6 scroll back: a wide page goes back left (" + p5.Offset + " px, was 200)");
            var p6 = new FakeScrollPage(400, 300, 4000, 36, 24); var s6 = new ScrollSession(p6) { SettleMs = 0, StopRequested = () => p6.Steps >= 4 }; s6.Run();
            Ok(p6.Offset == 0, "1.6 scroll back: also after Stop");
            Ok(ScrollSession.BackNotchesFor(1060, 53) == 20 && ScrollSession.BackNotchesFor(1080, 53) == 21 && ScrollSession.BackNotchesFor(1062, 53) == 20 && ScrollSession.BackNotchesFor(0, 53) == 0 && ScrollSession.BackNotchesFor(500, 0) == 0, "1.6 scroll back: notches = pixels moved / the most one notch moved, rounded up");
        }

        // ---------------- recording sound follows the devices (made-up sources - no device is opened)
        class FollowFake : IAudioSource, IDeviceFollower
        {
            readonly ToneSource tone; readonly Stopwatch sw = new Stopwatch();
            public string NameIs = "system sound"; public long SwitchAt = -1, FailAt = -1; public string SwitchTo, RecoverTo; bool switched, failed;
            public int Watches, Recovers; public bool Disposed;
            public FollowFake(double hz) { tone = new ToneSource(hz, 0.2); }
            public string Name { get { return NameIs; } }
            public void Open() { } public void Start() { tone.Start(); sw.Start(); }
            public float[] Read(out int frames) { if (FailAt >= 0 && !failed && sw.ElapsedMilliseconds >= FailAt) { failed = true; throw new System.Runtime.InteropServices.COMException("device invalidated", unchecked((int)0x88890004)); } return tone.Read(out frames); }
            public string Watch() { Watches++; if (SwitchAt >= 0 && !switched && sw.ElapsedMilliseconds >= SwitchAt) { switched = true; return SwitchTo; } return null; }
            public string Recover(Exception why) { Recovers++; if (RecoverTo == null) throw new InvalidOperationException("no device"); return RecoverTo; }
            public void Dispose() { Disposed = true; }
        }
        static void Follow16()
        {
            var a = new FollowFake(440) { SwitchAt = 300, SwitchTo = "Headset Earphone (Test USB)" };
            var b = new FollowFake(660) { NameIs = "microphone", FailAt = 500, RecoverTo = "Microphone Array (Test)" };
            var cap = AudioCapture.Open(new List<IAudioSource> { a, b }, 3000); cap.WatchMs = 100;
            var clock = Stopwatch.StartNew(); long frames = 0;
            cap.Begin(() => clock.ElapsedMilliseconds, (pcm, n) => frames += n);
            Thread.Sleep(1300); long end = clock.ElapsedMilliseconds; cap.End(end);
            var sw = cap.Switches.ToList();
            Ok(cap.Error == null && sw.Count == 2 && sw.Any(x => x.Contains("system sound moved to Headset Earphone (Test USB)")) && sw.Any(x => x.Contains("microphone moved to Microphone Array (Test)")), "1.6 follow: a new default device and an unplugged one - both followed, the recording goes on (" + string.Join("; ", sw) + ")");
            Ok(Math.Abs(frames - end * 48) < 48 * 120 && frames <= end * 48, "1.6 follow: the sound still runs the whole length (" + frames + " of " + end * 48 + " frames)");
            Ok(a.Watches >= 5 && b.Recovers == 1 && a.Disposed && b.Disposed, "1.6 follow: the devices are looked at a few times a second (" + a.Watches + ")");
            var g = new FollowFake(440) { FailAt = 200 };   // nothing to move to
            var t = new ToneSource(660, 0.1);
            var cap2 = AudioCapture.Open(new List<IAudioSource> { g, t }, 3000); cap2.WatchMs = 100; var clock2 = Stopwatch.StartNew(); long f2 = 0;
            cap2.Begin(() => clock2.ElapsedMilliseconds, (pcm, n) => f2 += n); Thread.Sleep(800); long e2 = clock2.ElapsedMilliseconds; cap2.End(e2);
            Ok(cap2.Error == null && cap2.Switches.Count == 1 && cap2.Switches[0].Contains("went away - silence from there") && Math.Abs(f2 - e2 * 48) < 48 * 120, "1.6 follow: a device that goes with nothing to replace it becomes silence - the other sound and the length go on (" + string.Join("; ", cap2.Switches) + ")");
            Ok(AudioCapture.SwitchNote(12400, "system sound", "Headset (USB)") == "0:12 system sound moved to Headset (USB)" && AudioCapture.SwitchNote(65000, "microphone", null) == "1:05 microphone went away - silence from there", "1.6 follow: the notes");
            Ok(AudioCapture.Summary(new List<string>()) == null && AudioCapture.Summary(new List<string> { "0:12 a", "0:40 b" }) == "Sound: 0:12 a; 0:40 b." && AudioCapture.Summary(Enumerable.Range(0, 9).Select(i => "x" + i).ToList()).Contains("(and 3 more)"), "1.6 follow: the summary (at most six, then a count)");
        }
        // ---------------- the file's own info (Comments) on a generated MP4
        static void Comment16()
        {
            var f = MakeMp4("comment16.mp4", 160, 120, 1.0, true);
            var err = FileComment.Write(f, "Hallow Capture - Sound: 0:12 system sound moved to Headset (Test USB).");
            var back = FileComment.Read(f);
            Ok(err == null && back == "Hallow Capture - Sound: 0:12 system sound moved to Headset (Test USB).", "1.6 file info: the note is written into the MP4's Comments and reads back (" + (err ?? back) + ")");
            int frames, w, h; long first, last; double mean; VideoStats(f, out frames, out first, out last, out mean, out w, out h);
            Ok(frames == 30, "1.6 file info: the video still plays (" + frames + " frames)");
            Ok(FileComment.Write(Path.Combine(Dir, "no such file.mp4"), "x") != null, "1.6 file info: a missing file is an error, not a crash");
        }
        // ---------------- a test-mode recording (the made-up screen) whose made-up sound moves to another device
        static void RecordFollow16()
        {
            var c = new Controller(false); c.S.RecordFormat = "mp4"; c.S.RecordSystemSound = true; c.S.RecordLimit = 60;
            c.TestAudio = () => new List<IAudioSource> { new FollowFake(440) { SwitchAt = 200, SwitchTo = "Headphones (Test USB)" } };
            var err = c.StartRecording(new PxRect(40, 40, 320, 240));
            Ok(err == null, "1.6 recording: starts in test mode (made-up screen and sound)" + (err != null ? ": " + err : ""));
            if (err != null) return;
            var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 1500) { Pump(); Thread.Sleep(20); }
            c.StopRecording(); sw.Restart();
            while (!c.RecordingIdle.WaitOne(0) && sw.ElapsedMilliseconds < 20000) { Pump(); Thread.Sleep(20); }
            for (int i = 0; i < 10; i++) { Pump(); Thread.Sleep(10); }
            var file = c.LastRecording; if (file != null) made.Add(file);
            var note = file == null ? null : FileComment.Read(file);
            Ok(file != null && note != null && note.StartsWith("Hallow Capture - Sound: ") && note.Contains("system sound moved to Headphones (Test USB)") && c.LastCommentError == null, "1.6 recording: the switch is kept in the file's own info (" + (note ?? c.LastCommentError ?? "no file") + ")");
            if (file != null) try { File.Delete(file); } catch { }   // the pipe test later counts the test folder's recordings
            c.TestAudio = null;
        }

        // ---------------- apps whose copies are never kept (made-up snapshots, a memory clipboard)
        static void Exclude16()
        {
            Ok(ClipPrivacy.AppName("Slack.exe") == "slack" && ClipPrivacy.AppName(@"C:\Program Files\Slack\Slack.exe") == "slack" && ClipPrivacy.AppName("  \"Teams\"  ") == "teams" && ClipPrivacy.AppName("") == null && ClipPrivacy.AppName("a<b") == null, "1.6 exclude: names are kept the way Task Manager shows them (slack.exe, a path, quotes)");
            var cl = ClipPrivacy.CleanApps(new[] { "Slack.exe", "slack", " ", null, "Teams" });
            Ok(cl.Count == 2 && cl[0] == "slack" && cl[1] == "teams", "1.6 exclude: the list has no blanks or repeats");
            Ok(ClipPrivacy.CleanApps(Enumerable.Range(0, 150).Select(i => "app" + i)).Count == ClipPrivacy.MaxExcluded, "1.6 exclude: at most " + ClipPrivacy.MaxExcluded + " apps");
            var list = new List<string> { "slack" };
            var s = Text("hi"); s.Owner = "slack"; Ok(ClipPrivacy.SkipReason(s, false, list) == "copied from an app you excluded", "1.6 exclude: a copy from an excluded app is skipped");
            s.Owner = "Slack"; Ok(ClipPrivacy.SkipReason(s, false, list) != null, "1.6 exclude: whatever the case of its name");
            s.Owner = "notepad"; Ok(ClipPrivacy.SkipReason(s, false, list) == null, "1.6 exclude: other apps are kept");
            s.Owner = "keepassxc"; Ok(ClipPrivacy.SkipReason(s, false, list) == "copied from a password manager", "1.6 exclude: the password managers are still left out");
            s.Owner = null; Ok(ClipPrivacy.SkipReason(s, false, list) == null, "1.6 exclude: an unknown source is kept");
            Ok(ClipPrivacy.SkipReason(Text("x"), false) == null, "1.6 exclude: the 1.0 call still works");
            var clip = new MemoryClipboard(); var st = new ClipStore(Path.Combine(Dir, "hist16"), () => DateTime.UtcNow); var ex = new List<string>();
            var h = new ClipHistory(clip, st, null) { Excluded = () => ex };
            var a = Text("from slack"); a.Owner = "slack"; clip.Put(a); Ok(h.OnClipboardChanged() != null, "1.6 exclude: kept before the app is excluded");
            ex.Add("slack"); var b = Text("from slack again"); b.Owner = "slack"; clip.Put(b);
            Ok(h.OnClipboardChanged() == null && h.LastSkip == "copied from an app you excluded" && st.Items.Count == 1, "1.6 exclude: not kept once it is (the copy already kept stays)");
            var c = new Controller(false);
            Ok(c.ExcludeApp("Discord.exe") && c.S.HistoryExclude.Contains("discord") && !c.ExcludeApp("discord"), "1.6 exclude: the controller adds an app once");
            ((MemoryClipboard)c.Clip).Put(new ClipSnapshot { Text = "secret plans", Formats = new List<string> { "CF_UNICODETEXT" }, Owner = "discord" });
            Ok(c.History.OnClipboardChanged() == null && c.History.LastSkip == "copied from an app you excluded", "1.6 exclude: the app's history skips it");
            c.IncludeApp("discord"); Ok(!c.S.HistoryExclude.Contains("discord"), "1.6 exclude: and removes it again");
            // the popup's right-click menu offers it
            c.Store.Items = new List<ClipItem> { new ClipItem { Id = "x1", Kind = "text", Text = "hello", Ticks = DateTime.UtcNow.Ticks, Source = "slack" }, new ClipItem { Id = "x2", Kind = "image", W = 10, H = 10, Ticks = DateTime.UtcNow.AddMinutes(-1).Ticks, Source = "hallowcapture" } };
            var pop = new ClipPopup(); c.WirePopup(pop); pop.Thumb = it => null; pop.Fill();
            var menus = FindItems16(pop).Select(li => li.ContextMenu).Where(m => m != null).ToList();
            var heads = menus.Select(m => m.Items.OfType<MenuItem>().Select(mi => mi.Header as string).ToList()).ToList();
            Ok(heads.Count == 2 && heads.Any(l => l.Contains("Never keep copies from Slack")) && !heads.Any(l => l.Any(x => x != null && x.Contains("Hallowcapture"))), "1.6 popup: right-click offers \"Never keep copies from Slack\" (not for Hallow Capture's own pictures)");
            var mi1 = menus.SelectMany(m => m.Items.OfType<MenuItem>()).First(x => (x.Header as string) == "Never keep copies from Slack");
            mi1.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Ok(c.S.HistoryExclude.Contains("slack"), "1.6 popup: and clicking it adds the app");
            pop.CloseQuietly();
        }
        static List<ListBoxItem> FindItems16(DependencyObject d)
        {
            var o = new List<ListBoxItem>(); if (d == null) return o;
            var li = d as ListBoxItem; if (li != null) o.Add(li);
            foreach (var x in LogicalTreeHelper.GetChildren(d)) o.AddRange(FindItems16(x as DependencyObject));
            return o;
        }
        static void ExcludePage16()
        {
            var c = new Controller(false); c.S.HistoryExclude = new List<string>();
            c.Store.Items = new List<ClipItem> { new ClipItem { Id = "e1", Kind = "text", Text = "a", Ticks = DateTime.UtcNow.Ticks, Source = "msedge" }, new ClipItem { Id = "e2", Kind = "text", Text = "b", Ticks = DateTime.UtcNow.Ticks, Source = "keepassxc" } };
            var w = new MainWindow(c); w.Refresh(); w.Page = "clipboard";
            var texts = new List<string>(); Texts13(w, texts);
            Ok(texts.Contains("NEVER KEEP COPIES FROM") && texts.Contains("+ msedge") && !texts.Contains("+ keepassxc"), "1.6 Clipboard page: the list, and the apps from the history to add with a click (no password managers)");
            Ok(w.AddExcluded("Slack.exe").Contains("won't be kept") && c.S.HistoryExclude.Contains("slack"), "1.6 Clipboard page: Add takes an app's name");
            Ok(w.AddExcluded("slack").Contains("already") && w.AddExcluded("bitwarden").Contains("password manager") && w.AddExcluded("??").Contains("isn't an app name") && w.AddExcluded("hallowcapture").Contains("stay"), "1.6 Clipboard page: and says why when it doesn't");
            texts.Clear(); Texts13(w, texts);
            Ok(texts.Contains("slack") && texts.Any(t => t.Contains("the apps you list above")), "1.6 Clipboard page: the app shows in the list");
            w.CloseForReal();
        }

        // ---------------- the library's other folders (temp folders, made-up pictures)
        static void Folders16()
        {
            var root = Sub("lib16", "Hallow Captures"); var mine = Sub("lib16", "Hallow Captures", "2026-12");
            Png(mine, "Capture 2026-12-20 10-00-00.png", 64, 48, new DateTime(2026, 12, 20, 10, 0, 0));
            var shots = Sub("lib16", "Pictures", "Screenshots");
            Png(shots, "Screenshot 2026-11-03 090000.png", 64, 48, new DateTime(2026, 11, 3, 9, 0, 0));
            Png(shots, "Screenshot 2026-12-01 120000.png", 64, 48, new DateTime(2026, 12, 1, 12, 0, 0));
            var hid = Png(shots, "hidden.png", 8, 8, new DateTime(2026, 12, 1)); File.SetAttributes(hid, FileAttributes.Hidden);
            var deep = Sub("lib16", "Pictures", "Screenshots", "deeper"); Png(deep, "too deep.png", 8, 8, new DateTime(2026, 12, 1));
            var old = Sub("lib16", "Old Captures"); var oldMonth = Sub("lib16", "Old Captures", "2025-06");
            Png(oldMonth, "Capture 2025-06-01 08-00-00.png", 64, 48, new DateTime(2025, 6, 1, 8, 0, 0));
            File.WriteAllText(Path.Combine(old, "notes.txt"), "x"); made.Add(Path.Combine(old, "notes.txt"));
            var other = Library.ScanOther(shots);
            Ok(other.Count == 2 && other.All(i => i.ReadOnly && i.Origin == @"Pictures\Screenshots") && other.Any(i => i.Month == "2026-11") && other.Any(i => i.Month == "2026-12"), "1.6 other folders: a plain folder - its pictures by their own month, read only, never hidden files or deeper folders (" + other.Count + ")");
            var o2 = Library.ScanOther(old);
            Ok(o2.Count == 1 && o2[0].Month == "2025-06" && o2[0].Origin == "lib16\\Old Captures", "1.6 other folders: an old save folder - its month folders (no other files)");
            var all = Library.ScanAll(root, new[] { shots, old, shots });
            Ok(all.Count == 4 && all.Count(i => !i.ReadOnly) == 1 && Library.Months(all).Count == 3, "1.6 other folders: shown with the captures folder, each file once (" + all.Count + ")");
            var cf = Library.CleanFolders(new[] { shots, shots.ToUpperInvariant(), " ", null, root, mine, old + "\\" }, root);
            Ok(cf.Count == 2 && cf[0] == shots && cf[1] == old, "1.6 other folders: no repeats, blanks or folders inside the captures folder");
            Ok(Library.CleanFolders(Enumerable.Range(0, 20).Select(i => @"C:\made up\f" + i), root).Count == Library.MaxFolders, "1.6 other folders: at most " + Library.MaxFolders);
            Ok(Library.ScanOther(Path.Combine(Dir, "not there")).Count == 0, "1.6 other folders: a folder that isn't there shows nothing");
            Ok(Library.FolderLabel(@"C:\Users\you\Pictures\Screenshots") == @"Pictures\Screenshots" && Library.FolderLabel(@"D:\Shots") == "Shots", "1.6 other folders: shown by their last two parts");
            // the controller's host: Delete / Trim / Paint refuse a read-only item, the file stays
            var c = new Controller(false); c.S.SaveRoot = root; c.S.LibraryFolders = new List<string> { shots }; var host = c.MakeLibraryHost();
            var items = host.Items(); var ro = items.First(i => i.ReadOnly);
            Ok(items.Count == 3 && host.Delete(ro) == Controller.ReadOnlyNote && File.Exists(ro.Path) && host.Trim(ro) == Controller.ReadOnlyNote && host.Paint(ro) == Controller.ReadOnlyNote, "1.6 other folders: Delete, Trim and Edit never touch them (the file is still there)");
            Ok(!Directory.Exists(Path.Combine(Dir, "recycled")) || !File.Exists(Path.Combine(Dir, "recycled", Path.GetFileName(ro.Path))), "1.6 other folders: nothing went to the (test) Recycle Bin");
        }
        static void FoldersWindow16()
        {
            var items = new List<LibItem>();
            var mineIt = Library.Item(@"C:\made up\Hallow Captures\2026-12\Capture 2026-12-20 10-00-00.png", 1000, new DateTime(2026, 12, 20, 10, 0, 0)); items.Add(mineIt);
            var ro = Library.Item(@"C:\made up\Pictures\Screenshots\Screenshot 1.png", 2000, new DateTime(2026, 12, 21, 9, 0, 0)); ro.ReadOnly = true; ro.Origin = @"Pictures\Screenshots"; ro.Month = "2026-12"; items.Add(ro);
            var rv = Library.Item(@"C:\made up\Old\2025-06\Recording 2025-06-01 08-00-00.mp4", 3000, new DateTime(2025, 6, 1)); rv.ReadOnly = true; rv.Origin = "Old"; items.Add(rv);
            int deletes = 0;
            var w = new LibraryWindow(new LibraryHost { Items = () => items, Delete = it => { deletes++; return null; }, Trim = it => null, PaintAvailable = () => true, Paint = it => null });
            w.Kind = "other";
            Ok(w.Shown.Count == 1 && w.Shown[0] == ro, "1.6 library: \"Other folders\" shows only them (in the month picked)");
            w.Select(ro); var texts = new List<string>(); Texts13(w, texts);
            Ok(texts.Any(t => t.Contains(@"in Pictures\Screenshots (read only)")) && !texts.Contains("Delete") && !texts.Contains("Edit in Hallow Paint") && texts.Contains("Open") && texts.Contains("Show in folder"), "1.6 library: a read-only picture - no Delete or Edit, it says where it is");
            w.Select(rv); texts.Clear(); Texts13(w, texts);
            Ok(!texts.Contains("Trim / GIF") && !texts.Contains("Delete"), "1.6 library: a read-only recording - no Trim (it would write next to it)");
            w.Kind = "all"; w.Select(mineIt); texts.Clear(); Texts13(w, texts);
            Ok(texts.Contains("Delete") && w.Shown.Count == 2, "1.6 library: the captures folder's own items keep Delete");
            w.Close();
            var w2 = new LibraryWindow(new LibraryHost { Items = () => new List<LibItem> { mineIt } }); texts.Clear(); Texts13(w2, texts);
            Ok(texts.Contains("Other folders") && w2.Kind == "all", "1.6 library: no other folders - the chip is there but hidden");
            w2.Close();
            Ok(deletes == 0, "1.6 library: nothing was deleted");
        }
        static void FoldersPage16()
        {
            var c = new Controller(false); c.S.SaveRoot = Sub("lib16b", "Hallow Captures");
            var w = new MainWindow(c); w.Refresh(); w.Page = "screenshots";
            var pick = Sub("lib16b", "Old"); w.PickFolder = () => pick;
            Ok(w.AddOther(pick) == null && c.S.LibraryFolders.Count == 1 && c.S.LibraryFolders[0] == pick, "1.6 Screenshots page: a folder is added");
            Ok(w.AddOther(pick) != null && w.AddOther(Path.Combine(c.S.SaveRoot, "2026-12")).Contains("captures folder") && c.S.LibraryFolders.Count == 1, "1.6 Screenshots page: not twice, not inside the captures folder");
            var texts = new List<string>(); Texts13(w, texts);
            Ok(texts.Any(t => t.Contains("Also show these folders (read only)")) && texts.Any(t => t.Contains("Scroll back to where it was afterwards")) && texts.Any(t => t.StartsWith(pick)), "1.6 Screenshots page: the folders and the scroll-back switch are there");
            w.CloseForReal();
        }
        static void Settings16()
        {
            var f = Path.Combine(Dir, "settings.json");
            File.WriteAllText(f, "{\"ScrollDirection\":\"right\",\"RecordMic\":true}");
            var s = CaptureSettings.Load();
            Ok(s.ScrollBack && s.HistoryExclude != null && s.HistoryExclude.Count == 0 && s.LibraryFolders != null && s.LibraryFolders.Count == 0 && s.ScrollDirection == "right", "1.6 settings: a 1.5 file loads with scroll back on and empty lists");
            s.ScrollBack = false; s.HistoryExclude = new List<string> { "Slack.exe" }; s.LibraryFolders = new List<string> { @"D:\Old Captures" }; s.Fix(); s.Save();
            var back = CaptureSettings.Load();
            Ok(!back.ScrollBack && back.HistoryExclude.SequenceEqual(new[] { "slack" }) && back.LibraryFolders.SequenceEqual(new[] { @"D:\Old Captures" }), "1.6 settings: they are kept");
            File.Delete(f);
            var c = new Controller(false); c.S.HistoryExclude = new List<string> { "slack" };
            var st = c.Command("status"); Ok(!st.Contains("slack"), "1.6 status: the excluded apps never show in status");
        }
        static void Version16()
        {
            Ok(Program.Version == "1.6" && typeof(Program).Assembly.GetName().Version.ToString() == "1.6.0.0", "1.6: the version is 1.6 (1.6.0.0)");
            var fv = FileVersionInfo.GetVersionInfo(typeof(Program).Assembly.Location).FileVersion;
            Ok(fv == "1.6.0.0", "1.6: the file version is 1.6.0.0 (" + fv + ")");
        }
    }
}
