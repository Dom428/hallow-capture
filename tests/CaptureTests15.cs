// Hallow Capture 1.5 tests: trim's quick cut (key frame snapping on made-up lists, then the real copy - no re-encoding - on MP4s
// generated in the test folder with Media Foundation), the sound device picker (made-up device lists only: Windows' device list is
// never asked for, no device is opened), and horizontal scrolling capture (columns stitched on made-up bitmaps).
// Nothing here records the screen, a microphone or speakers, captures a real window or touches the real clipboard.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New15()
        {
            Snap15(); QuickCopy15(); QuickHost15(); QuickWindow15();
            Devices15(); DevicePicker15(); DeviceSettings15();
            Transpose15(); Columns15(); Wide15(); WideSession15(); ScrollSettings15(); Version15();
        }
        const long T = QuickCut.Tick;
        static List<long> Keys(params long[] ms) { return ms.Select(m => m * T).ToList(); }

        // ---------------- quick cut: snapping to key frames (pure)
        static void Snap15()
        {
            var keys = Keys(0, 2000, 4000, 6000); long dur = 8000 * T, f, t;
            QuickCut.Snap(keys, dur, 2500 * T, 3500 * T, out f, out t);
            Ok(f == 2000 * T && t == 4000 * T && QuickCut.Snapped(2500 * T, 3500 * T, f, t), "1.5 quick cut: 2.5 - 3.5 s snaps out to the key frames at 2 s and 4 s");
            QuickCut.Snap(keys, dur, 2000 * T, 4000 * T, out f, out t);
            Ok(f == 2000 * T && t == 4000 * T && !QuickCut.Snapped(2000 * T, 4000 * T, f, t), "1.5 quick cut: a part that already starts and ends on key frames is kept exactly");
            QuickCut.Snap(keys, dur, 6100 * T, 8000 * T, out f, out t);
            Ok(f == 6000 * T && t == dur, "1.5 quick cut: after the last key frame it runs to the end of the recording");
            QuickCut.Snap(keys, dur, 500 * T, 9999 * T, out f, out t);
            Ok(f == 0 && t == dur, "1.5 quick cut: the end never goes past the recording");
            QuickCut.Snap(keys, dur, 1999 * T, 2001 * T, out f, out t);
            Ok(f == 0 && t == 4000 * T, "1.5 quick cut: 1 ms before a key frame starts at the one before it");
            QuickCut.Snap(new List<long>(), dur, 3000 * T, 5000 * T, out f, out t);
            Ok(f == 0 && t == dur, "1.5 quick cut: no key frames known - the whole recording");
            QuickCut.Snap(Keys(500, 2500), dur, 100 * T, 1000 * T, out f, out t);
            Ok(f == 500 * T && t == 2500 * T, "1.5 quick cut: a recording whose first key frame isn't at 0 starts there");
            var d1 = QuickCut.Describe(2500, 3500, 2000, 4000); var d2 = QuickCut.Describe(2000, 4000, 2000, 4000);
            Ok(d1.Contains("0:02.0") && d1.Contains("0:04.0") && d1.Contains("snapped") && d2.Contains("exactly"), "1.5 quick cut: the window says what it keeps and that it snapped (" + d1 + ")");
            Ok(QuickCut.Estimate(1000000, 8000 * T, 2000 * T, 4000 * T) == 250000, "1.5 quick cut: the size is the part's share of the file");
            Ok(QuickCut.SamePath(@"C:\a\B.mp4", @"c:\A\b.MP4") && QuickCut.SamePath(@"C:\a\x\..\b.mp4", @"C:\a\b.mp4") && !QuickCut.SamePath(@"C:\a\b.mp4", @"C:\a\b (cut).mp4"), "1.5 quick cut: the recording itself is recognised (case, ..)");
        }

        static string Sha(string f) { using (var s = File.OpenRead(f)) using (var h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(s)); }
        // the compressed bytes of the first video sample at or after `ms` (Media Foundation's Source Reader, nothing decoded)
        static byte[] RawVideoSample(string f, long ms, out long at)
        {
            at = -1; MF.Check(MF.MFStartup(0x00020070, 0)); IMFSourceReader r = null;
            try
            {
                MF.Check(MF.MFCreateSourceReaderFromURL(f, null, out r));
                r.SetStreamSelection(-2, false); r.SetStreamSelection(MF.FirstVideo, true);
                if (ms > 0) MF.Seek(r, ms);
                for (int g = 0; g < 100000; g++)
                {
                    int act, flags; long ts; IMFSample s; MF.Check(r.ReadSample(MF.FirstVideo, 0, out act, out flags, out ts, out s));
                    if (s == null) { if ((flags & 2) != 0) return null; continue; }
                    try
                    {
                        if (ts < ms * T) continue;
                        IMFMediaBuffer b; s.ConvertToContiguousBuffer(out b);
                        try { IntPtr p; int max, len; MF.Check(b.Lock(out p, out max, out len)); try { var o = new byte[len]; Marshal.Copy(p, o, 0, len); at = ts / T; return o; } finally { b.Unlock(); } }
                        finally { Marshal.ReleaseComObject(b); }
                    }
                    finally { Marshal.ReleaseComObject(s); }
                }
                return null;
            }
            finally { if (r != null) Marshal.ReleaseComObject(r); MF.MFShutdown(); }
        }

        // ---------------- quick cut: the real copy on a generated MP4 with sound (key frames every 2 s)
        static void QuickCopy15()
        {
            string src = null, err = null;
            try { src = MakeMp4("quick15.mp4", 320, 240, 6.0, true); } catch (Exception e) { err = e.Message; }
            Ok(src != null && File.Exists(src), "1.5 quick cut: a test MP4 is generated in the test folder (Media Foundation, offline)" + (err != null ? ": " + err : ""));
            if (src == null) return;
            var before = Sha(src);
            var k = QuickCut.KeyFrames(src, null);
            Ok(k.Keys.Count == 3 && Math.Abs(k.Keys[0]) < 40 * T && Math.Abs(k.Keys[1] - 2000 * T) < 40 * T && Math.Abs(k.Keys[2] - 4000 * T) < 40 * T, "1.5 quick cut: finds the key frames, one every 2 s (" + string.Join(", ", k.Keys.Select(x => (x / T).ToString())) + " ms)");
            Ok(k.Sound && Math.Abs(k.DurationMs - 6000) < 120, "1.5 quick cut: the length and the sound track (" + k.DurationMs + " ms)");
            long f, t; QuickCut.Snap(k.Keys, k.Duration, 2500 * T, 3500 * T, out f, out t);
            var dst = File14("quick15 (cut).mp4"); double lastP = 0;
            var sw = Stopwatch.StartNew(); long bytes = QuickCut.Copy(src, dst, f, t, null, p => lastP = p); var took = sw.ElapsedMilliseconds;
            int frames, w, h; long first, last; double mean; VideoStats(dst, out frames, out first, out last, out mean, out w, out h);
            Ok(bytes > 0 && w == 320 && h == 240 && frames >= 58 && frames <= 62, "1.5 quick cut: keeps 2.0 - 4.0 s, the snapped part (" + frames + " frames, " + took + " ms)");
            Ok(Math.Abs(mean - 120) < 14 && first <= 40, "1.5 quick cut: the new file starts with the key frame at 2.0 s (brightness " + Math.Round(mean) + ", want ~120)");
            int rate, ch; long af; double rms; ReadAudio(dst, out rate, out ch, out af, out rms);
            Ok(rate == 48000 && ch == 2 && Math.Abs(af - 96000) < 6000 && rms > 0.1, "1.5 quick cut: the sound is copied across with it (" + af + " frames)");
            long a1, a2; var rawSrc = RawVideoSample(src, f / T, out a1); var rawDst = RawVideoSample(dst, 0, out a2);
            Ok(rawSrc != null && rawDst != null && rawSrc.SequenceEqual(rawDst), "1.5 quick cut: no re-encoding - the first picture is byte for byte the recording's key frame (" + (rawDst == null ? 0 : rawDst.Length) + " bytes)");
            Ok(Sha(src) == before && lastP > 0.9, "1.5 quick cut: the recording is untouched, progress reported");
            bool refused = false; try { QuickCut.Copy(src, src, 0, 2000 * T, null, null); } catch (InvalidOperationException) { refused = true; }
            Ok(refused && Sha(src) == before, "1.5 quick cut: never over the recording itself");
            bool cancelled = false; var dc = File14("quick15 cancel.mp4");
            try { QuickCut.Copy(src, dc, 0, 6000 * T, () => true, null); } catch (OperationCanceledException) { cancelled = true; }
            Ok(cancelled, "1.5 quick cut: Cancel stops it");
            var whole = File14("quick15 whole.mp4"); QuickCut.Copy(src, whole, 0, k.Duration, null, null);
            VideoStats(whole, out frames, out first, out last, out mean, out w, out h);
            Ok(frames >= 178 && frames <= 181, "1.5 quick cut: the whole recording copies every frame (" + frames + ")");
            var silent = MakeMp4("quick15 silent.mp4", 160, 120, 3.0, false); var sd = File14("quick15 silent (cut).mp4");
            var ks = QuickCut.KeyFrames(silent, null); QuickCut.Copy(silent, sd, ks.Keys[1], ks.Duration, null, null);
            VideoStats(sd, out frames, out first, out last, out mean, out w, out h);
            Ok(!ks.Sound && !AudioReader.Has(sd) && frames >= 28 && frames <= 31, "1.5 quick cut: a recording without sound (" + frames + " frames from 2 s)");
        }

        // ---------------- quick cut through the controller's trim host (test mode: no file picker)
        static void QuickHost15()
        {
            var src = MakeMp4("qhost15.mp4", 320, 240, 5.0, true); var before = Sha(src);
            var ctl = new Controller(false); var host = ctl.MakeTrimHost(src, Clips.Info(src));
            Ok(host.PickPath == null, "1.5 trim host: no file picker in test mode");
            KeyFrameInfo keys = null; bool got = false; host.KeyFrames(x => { keys = x; got = true; });
            var sw = Stopwatch.StartNew(); while (!got && sw.ElapsedMilliseconds < 20000) { Pump(); Thread.Sleep(20); }
            Ok(keys != null && keys.Keys.Count == 3, "1.5 trim host: the key frames, found on a background thread");
            string est = null; host.Estimate(new TrimJob { Start = 2500, End = 3500, Quick = true }, x => est = x);
            Ok(est != null && est.Contains("quick cut") && est.Contains("about"), "1.5 trim host: the quick cut's size (" + est + ")");
            string file = null, msg = null; bool fin = false;
            Action<TrimJob> save = job => { fin = false; file = null; msg = null; host.Save(job, p => { }, (fl, m) => { file = fl; msg = m; fin = true; }); var s2 = Stopwatch.StartNew(); while (!fin && s2.ElapsedMilliseconds < 30000) { Pump(); Thread.Sleep(20); } if (file != null) made.Add(file); };
            save(new TrimJob { Start = 2500, End = 3500, Quick = true });
            Ok(file != null && file.EndsWith("qhost15 (cut).mp4") && File.Exists(file) && msg.Contains("Quick cut 0:02.0 – 0:04.0") && msg.Contains("snapped"), "1.5 trim host: the quick cut goes to a new file next to the recording and says it snapped (" + msg + ")");
            save(new TrimJob { Start = 0, End = 2000, Quick = true, Target = src });
            Ok(file == null && msg.Contains("never overwritten") && Sha(src) == before, "1.5 trim host: Save as over the recording itself is refused (" + msg + ")");
            var other = Path.Combine(Sub("saveas15"), "my part"); made.Add(other + ".mp4");
            save(new TrimJob { Start = 0, End = 2000, Quick = true, Target = other });
            Ok(file == other + ".mp4" && File.Exists(file) && msg.Contains("exactly your part"), "1.5 trim host: Save as puts it where it was told (.mp4 added) (" + msg + ")");
            var existing = File14("qhost15 existing.mp4"); File.WriteAllText(existing, "old");
            save(new TrimJob { Start = 0, End = 2000, Target = existing });
            Ok(file == existing && new FileInfo(existing).Length > 1000 && !Directory.GetFiles(Dir, "*(saving)*").Any(), "1.5 trim host: Save as over another file (the picker asked) replaces it only once the new one is made");
            var zero = File14("qhost15 zero.mp4"); File.WriteAllText(zero, "keep me");
            fin = false; host.Save(new TrimJob { Start = 0, End = 2000, Quick = true, Target = zero }, p => { }, (fl, m) => { file = fl; msg = m; fin = true; }); host.Cancel();
            sw.Restart(); while (!fin && sw.ElapsedMilliseconds < 30000) { Pump(); Thread.Sleep(20); }
            Ok(File.Exists(zero) && (file != null || File.ReadAllText(zero) == "keep me") && !Directory.GetFiles(Dir, "*(saving)*").Any(), "1.5 trim host: a stopped Save as leaves the file that was there (" + msg + ")");
            Ok(Sha(src) == before, "1.5 trim host: the recording itself never changed");
            host.Closed();
        }

        // ---------------- the trim window's quick cut switch and Save as (made-up host)
        static void QuickWindow15()
        {
            TrimJob saved = null; int keyAsks = 0; var keys = new KeyFrameInfo { Duration = 42000 * T, Sound = true }; for (long k = 0; k < 42000; k += 2000) keys.Keys.Add(k * T);
            Func<VideoInfo, TrimHost> make = info => new TrimHost
            {
                Name = "Recording.mp4", Info = info,
                Frame = (ms, done) => done(Img.Synthetic(320, 180)), Estimate = (job, done) => done(job.Quick ? "quick" : "normal"),
                Save = (job, p, done) => { saved = job; done(null, "x"); },
                KeyFrames = done => { keyAsks++; done(keys); },
                PickPath = job => @"C:\elsewhere\part.mp4",
            };
            var mp4 = new VideoInfo { W = 1280, H = 720, DurationMs = 42000, Fps = 30, Sound = true, Ext = "mp4", Bytes = 9000000 };
            var w = new TrimWindow(make(mp4));
            Ok(w.QuickAvailable && !w.Quick && w.SnapText == "" && keyAsks == 0, "1.5 trim window: quick cut is offered for MP4, off by default (the key frames aren't read until it's on)");
            w.SetRange(3200, 9100); w.Quick = true;
            Ok(w.Quick && keyAsks == 1 && w.SnapText.Contains("0:02.0") && w.SnapText.Contains("0:10.0") && w.SnapText.Contains("snapped") && w.EstimateText == "quick", "1.5 trim window: says what the quick cut keeps before saving (" + w.SnapText + ")");
            w.SetRange(4000, 10000);
            Ok(w.SnapText.Contains("exactly") && keyAsks == 1, "1.5 trim window: the text follows the handles (the key frames are read once)");
            w.SaveNow(); Ok(saved != null && saved.Quick && !saved.Gif && saved.Target == null, "1.5 trim window: Save video hands over the quick cut");
            w.SaveAsNow(); Ok(saved != null && saved.Quick && saved.Target == @"C:\elsewhere\part.mp4" && w.SaveAsShown, "1.5 trim window: Save as hands over the picked file");
            w.Gif = true; Ok(!w.Quick && w.SnapText == "", "1.5 trim window: GIF has no quick cut");
            w.Gif = false; Ok(w.Quick, "1.5 trim window: back to Video, the quick cut is still picked");
            w.FitTo(560); w.FitTo(900); w.Close();
            var gif = new TrimWindow(make(new VideoInfo { W = 320, H = 200, DurationMs = 5000, Fps = 15, Ext = "gif", Bytes = 100000 }));
            gif.Quick = true; Ok(!gif.QuickAvailable && !gif.Quick, "1.5 trim window: a GIF recording has no quick cut"); gif.Close();
            var noPick = new TrimWindow(new TrimHost { Name = "x.mp4", Info = mp4 });
            Ok(!noPick.SaveAsShown, "1.5 trim window: no Save as without a picker (test mode)"); noPick.Close();
        }

        // ---------------- sound devices: made-up lists (Windows' device list is never asked for here)
        static readonly List<AudioDevice> FakeSpeakers = new List<AudioDevice> { new AudioDevice("{0.0.0.1}.{spk-a}", "Speakers (Test Audio)"), new AudioDevice("{0.0.0.1}.{spk-b}", "Headphones (Test USB)") };
        static readonly List<AudioDevice> FakeMics = new List<AudioDevice> { new AudioDevice("{0.0.1.1}.{mic-a}", "Microphone (Test Array)") };
        static void Devices15()
        {
            string note;
            Ok(AudioDevices.Resolve(null, null, FakeMics, false, out note) == null && note == null, "1.5 sound devices: nothing picked = Windows' default (what 1.4 did)");
            Ok(AudioDevices.Resolve("{0.0.0.1}.{SPK-B}", "Headphones (Test USB)", FakeSpeakers, true, out note) == "{0.0.0.1}.{spk-b}" && note == null, "1.5 sound devices: the picked speakers are found by id (case ignored)");
            Ok(AudioDevices.Resolve("{gone}", "USB Podcast Mic", FakeMics, false, out note) == null && note != null && note.Contains("USB Podcast Mic") && note.Contains("default microphone"), "1.5 sound devices: a picked device that's gone falls back to the default and says so (" + note + ")");
            Ok(AudioDevices.Resolve("{gone}", null, null, true, out note) == null && note.Contains("speakers"), "1.5 sound devices: no list at all - the default");
            var ch = AudioDevices.Choices(FakeSpeakers, "{0.0.0.1}.{spk-b}", "Headphones (Test USB)", true);
            Ok(ch.Count == 3 && ch[0].Id == null && ch[0].Name.StartsWith("Default speakers") && AudioDevices.IndexOf(ch, "{0.0.0.1}.{spk-b}") == 2 && AudioDevices.IndexOf(ch, null) == 0, "1.5 sound devices: the picker - the default first, then every device");
            ch = AudioDevices.Choices(FakeMics, "{gone}", "USB Podcast Mic", false);
            Ok(ch.Count == 3 && ch[2].Name.Contains("USB Podcast Mic") && ch[2].Name.Contains("not plugged in") && AudioDevices.IndexOf(ch, "{gone}") == 2, "1.5 sound devices: a picked device that's unplugged stays in the list, marked");
            var saved = AudioDevices.Lister; AudioDevices.Lister = null;
            var made = AudioDevices.List(true);
            Ok(made.Count > 0 && made.All(d => d.Id.Contains("made-up")), "1.5 sound devices: test mode gets a made-up list (Windows is never asked)");
            AudioDevices.Lister = s => { throw new InvalidOperationException("no"); };
            Ok(AudioDevices.List(false).Count == 0, "1.5 sound devices: a list that fails is empty (the default is used)");
            AudioDevices.Lister = saved;
        }
        static void DevicePicker15()
        {
            var saved = AudioDevices.Lister; var listed = 0;
            AudioDevices.Lister = sp => { listed++; return sp ? FakeSpeakers : FakeMics; };
            try
            {
                var c = new Controller(false); c.S.RecordSystemSound = true; c.S.RecordMicId = "{gone}"; c.S.RecordMicName = "USB Podcast Mic";
                var w = new MainWindow(c); w.Refresh();
                var spk = w.DevicePicker(true); var mic = w.DevicePicker(false);
                var spItems = ((IEnumerable<AudioDevice>)spk.ItemsSource).ToList(); var micItems = ((IEnumerable<AudioDevice>)mic.ItemsSource).ToList();
                Ok(spItems.Count == 3 && spk.SelectedIndex == 0 && micItems.Count == 3 && mic.SelectedIndex == 2 && listed >= 2, "1.5 picker: speakers on the default, the unplugged microphone shown as picked");
                spk.SelectedIndex = 2;
                Ok(c.S.RecordSpeakerId == "{0.0.0.1}.{spk-b}" && c.S.RecordSpeakerName == "Headphones (Test USB)", "1.5 picker: picking speakers remembers their id (and name)");
                mic.SelectedIndex = 1;
                Ok(c.S.RecordMicId == "{0.0.1.1}.{mic-a}" && c.S.RecordMicName == "Microphone (Test Array)", "1.5 picker: picking another microphone replaces the unplugged one");
                spk.SelectedIndex = 0;
                Ok(c.S.RecordSpeakerId == null && c.S.RecordSpeakerName == null, "1.5 picker: back to the default forgets the device");
                w.Page = "screenshots"; var texts = new List<string>(); Texts13(w, texts);
                Ok(texts.Any(t => t.Contains("isn't plugged in when you record")), "1.5 picker: the Screenshots page says what happens when a device is missing");
                w.CloseForReal();
            }
            finally { AudioDevices.Lister = saved; }
        }
        static void DeviceSettings15()
        {
            var f = Path.Combine(Dir, "settings.json");
            File.WriteAllText(f, "{\"RecordMic\":true,\"RecordLimit\":300}");
            var s = CaptureSettings.Load();
            Ok(s.RecordMic && s.RecordMicId == null && s.RecordSpeakerId == null && s.ScrollDirection == "down", "1.5 settings: a 1.4 file loads with the default devices and scrolling down");
            s.RecordMicId = "{0.0.1.1}.{mic-a}"; s.RecordMicName = "Microphone (Test Array)"; s.ScrollDirection = "right"; s.Save();
            var back = CaptureSettings.Load();
            Ok(back.RecordMicId == "{0.0.1.1}.{mic-a}" && back.RecordMicName == "Microphone (Test Array)" && back.ScrollDirection == "right", "1.5 settings: the picked microphone (by id) and the scrolling direction are kept");
            File.WriteAllText(f, "{\"RecordSpeakerId\":\"  \",\"ScrollDirection\":\"sideways\"}"); back = CaptureSettings.Load();
            Ok(back.RecordSpeakerId == null && back.ScrollDirection == "down", "1.5 settings: a blank device id and an unknown direction fall back");
            File.Delete(f);
        }

        // ---------------- horizontal scrolling capture: columns (made-up bitmaps)
        static byte[] Rand(int w, int h, int seed) { var px = new byte[w * h * 4]; new Random(seed).NextBytes(px); for (int i = 3; i < px.Length; i += 4) px[i] = 255; return px; }
        static void Transpose15()
        {
            var px = Rand(7, 3, 1); var t = Stitcher.Transpose(px, 7, 3);
            bool ok = true; for (int y = 0; y < 3; y++) for (int x = 0; x < 7; x++) for (int c = 0; c < 4; c++) ok &= px[(y * 7 + x) * 4 + c] == t[(x * 3 + y) * 4 + c];
            Ok(ok, "1.5 stitch: a picture turned on its side - (x, y) becomes (y, x)");
            Ok(Stitcher.Transpose(t, 3, 7).SequenceEqual(px), "1.5 stitch: turned twice it is the same picture");
        }
        // a made-up timeline: a sticky first column (names), a wide strip of coloured blocks, a scroll bar along the bottom
        static byte[] Timeline(int docW, int h, int stickyW)
        {
            var px = new byte[docW * h * 4]; var rnd = new Random(42);
            for (int x = 0; x < docW; x++)
            {
                byte cr = (byte)rnd.Next(30, 230), cg = (byte)rnd.Next(30, 230), cb = (byte)rnd.Next(30, 230); bool gap = (x % 31) > 26;
                for (int y = 0; y < h; y++) { int i = (y * docW + x) * 4; bool lane = ((y / 18) + (x / 45)) % 3 == 0; px[i] = gap ? (byte)250 : lane ? cb : (byte)240; px[i + 1] = gap ? (byte)250 : lane ? cg : (byte)240; px[i + 2] = gap ? (byte)250 : lane ? cr : (byte)244; px[i + 3] = 255; }
            }
            return px;
        }
        static byte[] TimelineView(byte[] doc, int docW, int h, int viewW, int sticky, int off, int bar)
        {
            var v = new byte[viewW * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < viewW; x++)
                {
                    int i = (y * viewW + x) * 4;
                    if (x < sticky) { v[i] = 0x6B; v[i + 1] = 0x4F; v[i + 2] = (byte)(0xBF - (y % 20)); v[i + 3] = 255; continue; }   // the sticky column
                    if (y >= h - bar) { int span = viewW - sticky, thumb = Math.Max(20, span * span / (docW)), tp = sticky + (int)((span - thumb) * (long)off / Math.Max(1, docW - span)); bool on = x >= tp && x < tp + thumb; v[i] = v[i + 1] = v[i + 2] = on ? (byte)0x80 : (byte)0xE8; v[i + 3] = 255; continue; }
                    int j = (y * docW + off + x - sticky) * 4; v[i] = doc[j]; v[i + 1] = doc[j + 1]; v[i + 2] = doc[j + 2]; v[i + 3] = 255;
                }
            return v;
        }
        static void Columns15()
        {
            int docW = 2400, h = 240, viewW = 420, sticky = 60, bar = 12, span = viewW - sticky;
            var doc = Timeline(docW, h, sticky);
            var st = new Stitcher(viewW, h, true);
            Ok(st.Add(TimelineView(doc, docW, h, viewW, sticky, 0, bar), 0) == StitchResult.First, "1.5 stitch (columns): first view");
            int off = 0, steps = 0; var r = StitchResult.Added; int maxOff = docW - span;
            while (r == StitchResult.Added && steps++ < 100) { off = Math.Min(maxOff, off + 113); r = st.Add(TimelineView(doc, docW, h, viewW, sticky, off, bar), 0); }
            Ok(r == StitchResult.End && st.Top == sticky, "1.5 stitch (columns): the end of the page, and the sticky first column (" + st.Top + " px) kept once");
            int len; var got = st.Pixels(out len); var img = st.Result();
            Ok(len == sticky + docW && img.PixelWidth == len && img.PixelHeight == h, "1.5 stitch (columns): one wide picture - the sticky column + the whole strip (" + len + " x " + img.PixelHeight + ")");
            bool same = true;
            for (int y = 0; y < h - 40 && same; y++)   // the bottom band (the scroll bar) is left out of the comparison
                for (int x = sticky; x < len; x++) { int i = (y * len + x) * 4, j = (y * docW + x - sticky) * 4; if (got[i] != doc[j] || got[i + 1] != doc[j + 1] || got[i + 2] != doc[j + 2]) { same = false; break; } }
            Ok(same, "1.5 stitch (columns): column for column the same as the strip");
            var st2 = new Stitcher(viewW, h, true); st2.Add(TimelineView(doc, docW, h, viewW, sticky, 0, bar), 0);
            Ok(st2.Add(TimelineView(doc, docW, h, viewW, sticky, 150, bar), 150) == StitchResult.Added && st2.LastShift == 150, "1.5 stitch (columns): the shift is found (150 px to the right)");
            Ok(st2.Add(Rand(viewW, h, 9), 0) == StitchResult.NoOverlap, "1.5 stitch (columns): a view that doesn't overlap is refused");
            var st3 = new Stitcher(viewW, h, true) { MaxHeight = 900 }; st3.Add(TimelineView(doc, docW, h, viewW, sticky, 0, bar), 0); var r3 = StitchResult.Added; off = 0;
            while (r3 == StitchResult.Added) { off += 113; r3 = st3.Add(TimelineView(doc, docW, h, viewW, sticky, off, bar), 0); }
            Ok(r3 == StitchResult.Full && st3.Result().PixelWidth == 900, "1.5 stitch (columns): stops at the widest picture");
            // the rows still work as before
            var down = new FakeScrollPage(400, 300, 1200, 40, 30); var sd = new Stitcher(400, 300);
            sd.Add(down.View(0), 0); Ok(sd.Add(down.View(100), 100) == StitchResult.Added && sd.LastShift == 100 && !sd.Horizontal, "1.5 stitch: rows (scrolling down) unchanged");
        }
        static void Wide15()
        {
            var page = new FakeScrollPage(300, 400, 1500, 30, 20) { Horizontal = true };
            Ok(page.W == 400 && page.H == 300, "1.5 made-up wide page: the view is turned on its side (400 x 300)");
            var st = new Stitcher(page.W, page.H, true); st.Add(page.Grab(), 0); var r = StitchResult.Added; int n = 0;
            while (r == StitchResult.Added && n++ < 100) { page.Step("wheel", 2); r = st.Add(page.Grab(), 0); }
            int eh; var exp = page.Expected(out eh); int gh; var got = st.Pixels(out gh);
            // compare upright (turned back) so the bottom scroll bar band is the right-hand band SameIgnoringRight leaves out
            Ok(r == StitchResult.End && gh == eh && SameIgnoringRight(Stitcher.Transpose(exp, eh, 300), Stitcher.Transpose(got, gh, 300), 300, eh, 30), "1.5 stitch (columns): a sticky first and last column + the whole wide page (" + gh + " of " + eh + " px)");
            Ok(st.Top == 30 && st.Bottom >= 20, "1.5 stitch (columns): fixed left (" + st.Top + ") and right (" + st.Bottom + ") columns found");
        }
        static void WideSession15()
        {
            var p = new FakeScrollPage(260, 360, 1500, 32, 0) { Horizontal = true, IgnoreWheel = true };
            var ses = new ScrollSession(p) { SettleMs = 0 }; var img = ses.Run();
            Ok(ses.Horizontal && img != null && img.PixelWidth == 32 + 1500 && img.PixelHeight == 260 && ses.MethodUsed == "input" && ses.Note == null, "1.5 scroll session: scrolls right, falls back to wheel input, stops at the end (" + (img == null ? "none" : img.PixelWidth + " x " + img.PixelHeight) + ")");
            var p2 = new FakeScrollPage(260, 360, 4000, 32, 0) { Horizontal = true };
            var ses2 = new ScrollSession(p2) { SettleMs = 0, StopRequested = () => p2.Steps >= 3, StopNote = "Stopped." }; var img2 = ses2.Run();
            Ok(img2 != null && img2.PixelWidth > 360 && img2.PixelWidth < 4032 && img2.PixelHeight == 260 && ses2.Note == "Stopped.", "1.5 scroll session: Stop keeps the wide picture so far (" + (img2 == null ? 0 : img2.PixelWidth) + " px)");
            Ok(!new ScrollSession(new FakeScrollPage(300, 200, 900, 20, 0)).Horizontal, "1.5 scroll session: down unless the target scrolls right");
            var wide = ses.Stitch.Result(); var card = new CaptureCard(wide, @"C:\x\Capture.png", "note");
            Ok(card.Wide && !card.Long, "1.5 capture card: a wide scrolling capture scrolls sideways in the card"); card.Close();
        }
        static void ScrollSettings15()
        {
            var c = new Controller(false);
            var bad = c.Command("capture sideways");
            Ok(bad.StartsWith("error") && bad.Contains("scroll [right|down]"), "1.5 pipe: the capture command lists scroll right / down (" + bad + ")");
            c.S.ScrollDirection = "right"; var w = new MainWindow(c); w.Refresh(); var texts = new List<string>(); Texts13(w, texts);
            Ok(texts.Any(t => t.Contains("Scrolls right by itself")), "1.5 Capture page: the Scrolling tile says which way it scrolls");
            w.CloseForReal();
        }
        static void Version15()
        {
            Ok(Program.Version == "1.5" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.0.0", "1.5: the version is 1.5 (1.5.0.0)");
            var fv = FileVersionInfo.GetVersionInfo(typeof(Program).Assembly.Location).FileVersion;
            Ok(fv == "1.5.0.0", "1.5: the file version is 1.5.0.0 (" + fv + ")");
        }
    }
}
