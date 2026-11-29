// Hallow Capture 1.4 tests: the editor's highlight box and text label, recording length and sound (mixer, converter, resampler, AAC in
// the MP4 - fed from a made-up tone, never a real device), trim and GIF export (with a size estimate) on generated recordings in the
// test folder, the capture card's Save as / Copy path, the scrolling capture's Stop bar, and the settings that older files lack.
// Nothing here opens a sound device, reads the real screen or touches the real clipboard (the test-mode controller's is in memory).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New14()
        {
            Mix14(); Formats14(); Resample14(); AacFile14(); Capture14(); Recorder14();
            Trim14(); Gif14(); Estimate14(); GifTrim14(); Discord14(); Settings14();
            Editor14(); Cards14(); TrimWindow14(); TrimHost14(); Bars14(); Status14();
        }
        static string File14(string name) { var f = Path.Combine(Dir, name); made.Add(f); return f; }
        // frame k: brightness 2k (so a frame can be recognised after H.264), with a moving box
        static byte[] Lit(int w, int h, int k)
        {
            var px = new byte[w * h * 4]; byte v = (byte)((k * 2) % 256);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4; bool box = x >= (k * 3) % (w - 30) && x < (k * 3) % (w - 30) + 30 && y >= 20 && y < 50;
                    px[i] = box ? (byte)255 : v; px[i + 1] = box ? (byte)40 : v; px[i + 2] = box ? (byte)40 : v; px[i + 3] = 255;
                }
            return px;
        }
        static double Mean(byte[] px, int w, int h) { long s = 0; int n = 0; for (int y = h / 2; y < h; y += 3) for (int x = 0; x < w; x += 3) { s += px[(y * w + x) * 4 + 1]; n++; } return s / (double)n; }
        // an MP4 of `sec` seconds at 30 fps, with a 440 Hz tone when `sound`
        static string MakeMp4(string name, int w, int h, double sec, bool sound)
        {
            var f = File14(name); var tone = new ToneSource(440, 0.3);
            using (var m = new Mp4Writer(f, w, h, 30, 0, sound ? 48000 : 0, sound ? 2 : 0))
            {
                int frames = (int)(sec * 30);
                for (int i = 0; i < frames; i++)
                {
                    m.Add(Lit(w, h, i), i * 1000L / 30);
                    if (sound && i % 3 == 2) { int n = 4800; var t = tone.Make(n); var pcm = new short[n * 2]; for (int j = 0; j < pcm.Length; j++) pcm[j] = (short)(t[j] * 32767); m.AddAudio(pcm, n); }
                }
                m.Finish((long)(sec * 1000));
            }
            return f;
        }
        static void ReadAudio(string f, out int rate, out int ch, out long frames, out double rms)
        {
            rate = ch = 0; frames = 0; rms = 0; double sum = 0; long n = 0;
            using (var a = new AudioReader(f))
            {
                rate = a.Rate; ch = a.Channels; int fr; long ms; short[] p;
                while ((p = a.Next(out fr, out ms)) != null) { frames += fr; for (int i = 0; i < p.Length; i += 7) { sum += (p[i] / 32768.0) * (p[i] / 32768.0); n++; } }
            }
            rms = n == 0 ? 0 : Math.Sqrt(sum / n);
        }
        static void VideoStats(string f, out int frames, out long firstMs, out long lastMs, out double firstMean, out int w, out int h)
        {
            frames = 0; firstMs = -1; lastMs = 0; firstMean = 0;
            using (var r = new Mp4Reader(f))
            {
                w = r.Width; h = r.Height; var px = new byte[w * h * 4]; long ms;
                while (r.Next(px, out ms)) { if (frames == 0) { firstMs = ms; firstMean = Mean(px, w, h); } lastMs = ms; frames++; }
            }
        }

        // ---------------- sound: the mixer, the converter, the resampler (pure)
        static void Mix14()
        {
            var m = new AudioMix(2);
            m.Push(0, new float[] { 0.5f, 0.5f, 0.25f, -0.25f, 0.9f, 0.9f }, 3);
            int n; var none = m.Take(out n);
            Ok(n == 0 && none == null, "1.4 mixer: nothing comes out until every source has frames");
            m.PadTo(1, 3);
            var o = m.Take(out n);
            Ok(n == 3 && o[0] == 16384 && o[3] == -8192 && m.Delivered(1) == 3, "1.4 mixer: a quiet source is padded with silence (loopback while nothing plays)");
            m.Push(0, new float[] { 0.8f, 0.8f }, 1); m.Push(1, new float[] { 0.7f, -0.7f }, 1);
            o = m.Take(out n);
            Ok(n == 1 && o[0] == 32767 && Math.Abs(o[1] - 3277) <= 1, "1.4 mixer: system sound + microphone are summed and clipped");
            m.PadTo(0, 2); Ok(m.Delivered(0) == 4, "1.4 mixer: padding never goes backwards");
        }
        static void Formats14()
        {
            var pcm16mono = new byte[] { 0x00, 0x40, 0x00, 0xC0 };   // +0.5, -0.5
            var s = AudioFormat.ToStereo(pcm16mono, 2, new AudioFormat { Rate = 44100, Channels = 1, Bits = 16, BlockAlign = 2 });
            Ok(s.Length == 4 && s[0] == 0.5f && s[1] == 0.5f && s[2] == -0.5f, "1.4 converter: 16-bit mono becomes stereo");
            var f6 = new byte[6 * 4]; Buffer.BlockCopy(BitConverter.GetBytes(0.25f), 0, f6, 0, 4); Buffer.BlockCopy(BitConverter.GetBytes(-0.75f), 0, f6, 4, 4); Buffer.BlockCopy(BitConverter.GetBytes(0.9f), 0, f6, 8, 4);
            s = AudioFormat.ToStereo(f6, 1, new AudioFormat { Rate = 48000, Channels = 6, Bits = 32, BlockAlign = 24, Float = true });
            Ok(s[0] == 0.25f && s[1] == -0.75f, "1.4 converter: 5.1 float keeps front left / right");
            var p24 = new byte[] { 0x00, 0x00, 0x40, 0x00, 0x00, 0xC0 };
            s = AudioFormat.ToStereo(p24, 1, new AudioFormat { Rate = 48000, Channels = 2, Bits = 24, BlockAlign = 6 });
            Ok(Math.Abs(s[0] - 0.5f) < 1e-6 && Math.Abs(s[1] + 0.5f) < 1e-6, "1.4 converter: 24-bit PCM");
            var mem = AudioFormat.Make48kFloat();
            try { var back = AudioFormat.Read(mem); Ok(back.Rate == 48000 && back.Channels == 2 && back.Float && back.Bits == 32, "1.4 converter: the 48 kHz float format we ask Windows for reads back"); }
            finally { System.Runtime.InteropServices.Marshal.FreeCoTaskMem(mem); }
        }
        static void Resample14()
        {
            var rs = new Resampler(44100, 48000); long outN = 0; float lastV = 0; double maxJump = 0; bool firstOut = true; double ph = 0;
            for (int block = 0; block < 10; block++)
            {
                int n = 441 + (block % 3) * 7; var buf = new float[n * 2];
                for (int i = 0; i < n; i++) { var v = (float)Math.Sin(ph); buf[i * 2] = v; buf[i * 2 + 1] = v; ph += 2 * Math.PI * 300 / 44100; }
                int o; var res = rs.Process(buf, n, out o); outN += o;
                for (int i = 0; i < o; i++) { if (!firstOut) maxJump = Math.Max(maxJump, Math.Abs(res[i * 2] - lastV)); lastV = res[i * 2]; firstOut = false; }
            }
            long inN = 0; for (int block = 0; block < 10; block++) inN += 441 + (block % 3) * 7;
            double want = inN * 48000.0 / 44100;
            Ok(Math.Abs(outN - want) <= 3, "1.4 resampler: 44.1 -> 48 kHz gives the right number of frames across blocks (" + outN + " for " + Math.Round(want) + ")");
            Ok(maxJump < 0.05, "1.4 resampler: a sine stays smooth across block edges (largest step " + maxJump.ToString("0.000") + ")");
            int same; var id = new Resampler(48000, 48000).Process(new float[] { 1, 2 }, 1, out same);
            Ok(same == 1 && id[0] == 1, "1.4 resampler: 48 kHz passes straight through");
        }

        // ---------------- AAC in the MP4 (Media Foundation's own encoder), read back
        static void AacFile14()
        {
            string f = null; bool ok = true; string err = null;
            try { f = MakeMp4("sound14.mp4", 320, 240, 2.0, true); } catch (Exception e) { ok = false; err = e.Message; }
            Ok(ok && File.Exists(f) && new FileInfo(f).Length > 1000, "1.4 MP4 with sound: written (H.264 + AAC)" + (err != null ? ": " + err : ""));
            if (!ok) return;
            int rate, ch; long frames; double rms; ReadAudio(f, out rate, out ch, out frames, out rms);
            Ok(rate == 48000 && ch == 2 && Math.Abs(frames - 96000) < 6000, "1.4 MP4 with sound: 2 s of 48 kHz stereo reads back (" + frames + " frames)");
            Ok(rms > 0.1 && rms < 0.35, "1.4 MP4 with sound: the tone is there (rms " + rms.ToString("0.000") + ")");
            Ok(AudioReader.Has(f) && !AudioReader.Has(MakeMp4("quiet14.mp4", 160, 120, 0.5, false)), "1.4: a file with a sound track is told apart from one without");
            // sound that stopped early is filled with silence to the end
            var g = File14("short14.mp4");
            using (var m = new Mp4Writer(g, 160, 120, 30, 0, 48000, 2)) { for (int i = 0; i < 30; i++) m.Add(Lit(160, 120, i), i * 33); m.AddAudio(new short[4800 * 2], 4800); m.Finish(1000); }
            ReadAudio(g, out rate, out ch, out frames, out rms);
            Ok(Math.Abs(frames - 48000) < 4000, "1.4 MP4 with sound: a short sound track is filled with silence to the end (" + frames + " frames)");
        }
        // ---------------- the audio thread with made-up sources (never a device)
        static void Capture14()
        {
            var tone = new ToneSource(440, 0.2); var broken = new ToneSource(220, 0.2) { FailOpen = true };
            var a = AudioCapture.Open(new IAudioSource[] { tone, broken }, 3000);
            Ok(a.Count == 1 && a.Failed.Count == 1 && a.Failed[0].StartsWith("test tone"), "1.4 sound: a device that won't open is left out and named (" + string.Join("; ", a.Failed) + ")");
            var sw = Stopwatch.StartNew(); long got = 0; var gate = new object();
            a.Begin(() => sw.ElapsedMilliseconds, (pcm, n) => { lock (gate) got += n; });
            Thread.Sleep(450);
            a.End(600);
            Ok(a.FramesOut == 600 * 48 && got == a.FramesOut && a.Error == null, "1.4 sound: exactly up to the end of the recording (" + a.FramesOut + " frames for 600 ms)");
            Ok(tone.Disposed, "1.4 sound: the sources are closed afterwards");
            var none = AudioCapture.Open(new IAudioSource[] { new ToneSource(1, 1) { FailOpen = true } }, 3000);
            Ok(none.Count == 0 && none.Failed.Count == 1, "1.4 sound: no source at all -> recorded without sound, and says why");
            none.Dispose();
        }
        static void Recorder14()
        {
            var f = File14("rec14.mp4"); int k = 0;
            var r = new Recorder(320, 240, 30, into => { var px = Lit(320, 240, k++); Buffer.BlockCopy(px, 0, into, 0, px.Length); }, () => new Mp4Writer(f, 320, 240, 30, 0, 48000, 2)) { MaxMs = 1200 };
            r.Audio = AudioCapture.Open(new IAudioSource[] { new ToneSource(440, 0.3) }, 3000);
            r.Start(); bool done = r.Wait(15000);
            int rate, ch; long frames = 0; double rms = 0; if (File.Exists(f)) ReadAudio(f, out rate, out ch, out frames, out rms);
            Ok(done && r.Error == null && r.StopReason != null && r.StopReason.Contains("limit"), "1.4 recorder: stops at its limit (" + r.StopReason + ")" + (r.Error != null ? " " + r.Error : ""));
            Ok(Math.Abs(frames - 1200 * 48) < 4800 && rms > 0.05, "1.4 recorder: the MP4 has the sound for the whole recording (" + frames + " frames, rms " + rms.ToString("0.00") + ")");
            Ok(new Recorder(8, 8, 15, x => { }, () => null).MaxMs == 60000, "1.4 recorder: 60 s unless told otherwise (what 1.1 - 1.3 did)");
            Ok(CaptureSettings.LimitText(30) == "30 s" && CaptureSettings.LimitText(60) == "1 min" && CaptureSettings.LimitText(300) == "5 min" && CaptureSettings.LimitText(0) == "no limit", "1.4 recording lengths read 30 s / 1 min / 5 min / no limit");
        }

        // ---------------- trim and GIF export
        static void Trim14()
        {
            var src = MakeMp4("long14.mp4", 320, 240, 4.0, true);
            var dst = File14("long14 (trimmed).mp4");
            double lastP = 0; long bytes = Clips.Mp4(src, dst, 1000, 3000, 320, 240, 30, 0, true, null, p => lastP = p);
            int frames, w, h; long first, last; double mean; VideoStats(dst, out frames, out first, out last, out mean, out w, out h);
            Ok(bytes > 0 && w == 320 && h == 240 && frames >= 55 && frames <= 62, "1.4 trim: keeps 1.0 - 3.0 s (" + frames + " frames)");
            Ok(Math.Abs(mean - 60) < 12 && first <= 40, "1.4 trim: the new file starts with the frame at 1.0 s (brightness " + Math.Round(mean) + ", want ~60)");
            int rate, ch; long af; double rms; ReadAudio(dst, out rate, out ch, out af, out rms);
            Ok(Math.Abs(af - 96000) < 6000 && rms > 0.1, "1.4 trim: the sound is kept and cut the same way (" + af + " frames)");
            Ok(lastP > 0.9, "1.4 trim: reports its progress");
            bool cancelled = false; var dc = File14("cancel14.mp4");
            try { Clips.Mp4(src, dc, 0, 4000, 320, 240, 30, 0, true, () => true, null); } catch (OperationCanceledException) { cancelled = true; }
            Ok(cancelled, "1.4 trim: Cancel stops it");
            Ok(Clips.OutPath(src, " (trimmed)", "mp4") != dst || !File.Exists(dst), "1.4 trim: a new name never overwrites an existing file");
            var p2 = Clips.OutPath(src, " (trimmed)", "mp4"); Ok(p2.EndsWith("long14 (trimmed) 2.mp4"), "1.4 trim: the next free name gets a number (" + Path.GetFileName(p2) + ")");
            Ok(Clips.EstimateMp4(1000000, 4000, 1000, 3000) == 500000, "1.4 trim: the MP4 estimate is its share of the file");
            using (var m = new Mp4Reader(src))
            {
                m.Seek(3000); var px = new byte[m.Width * m.Height * 4]; long ms; long firstAfter = -1, hit = -1;
                while (m.Next(px, out ms)) { if (firstAfter < 0) firstAfter = ms; if (ms >= 3000) { hit = ms; break; } }
                Ok(firstAfter >= 1900 && firstAfter <= 3000 && hit >= 3000 && hit < 3100, "1.4 Mp4Reader.Seek: lands on the key frame before 3.0 s (" + firstAfter + " ms - one every 2 s), not at the start");
            }
        }
        static void Gif14()
        {
            var src = Path.Combine(Dir, "long14.mp4");
            var dst = File14("long14.gif");
            long bytes = Clips.Gif(src, dst, 1000, 3000, 10, 160, null, null);
            int fw = 0, fh = 0, frames = 0; long total = 0;
            using (var fs = File.OpenRead(dst))
            {
                var dec = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                frames = dec.Frames.Count; fw = dec.Frames[0].PixelWidth; fh = dec.Frames[0].PixelHeight;
                foreach (var f in dec.Frames) total += GifSource.Delay(f);
                try { fw = Convert.ToInt32(dec.Metadata.GetQuery("/logscrdesc/Width")); fh = Convert.ToInt32(dec.Metadata.GetQuery("/logscrdesc/Height")); } catch { }
            }
            Ok(bytes == new FileInfo(dst).Length && fw == 160 && fh == 120, "1.4 GIF export: the width you pick, the height follows (" + fw + " x " + fh + ")");
            Ok(frames >= 17 && frames <= 21 && Math.Abs(total - 2000) <= 120, "1.4 GIF export: 10 frames a second for the 2 s part (" + frames + " frames, " + total + " ms)");
            Ok(Clips.WidthsFor(1280).SequenceEqual(new[] { 1280, 960, 720, 640, 480, 320 }) && Clips.WidthsFor(500).SequenceEqual(new[] { 500, 480, 320 }) && Clips.DefaultGifWidth(1920) == 640 && Clips.DefaultGifWidth(400) == 400, "1.4 GIF export: width choices (the recording's own, then smaller) and 640 as the default");
            Ok(Clips.HeightFor(1280, 720, 640) == 360 && Clips.Time(83450, true) == "1:23.4", "1.4 GIF export: height and time helpers");
        }
        static void Estimate14()
        {
            // 8 s, so the estimate uses its three samples; the real GIF must be within a sensible range of it
            var src = MakeMp4("est14.mp4", 320, 240, 8.0, false);
            var sw = Stopwatch.StartNew(); long est = Clips.EstimateGif(src, 500, 7500, 15, 320, null); var took = sw.ElapsedMilliseconds;
            var real = Clips.Gif(src, File14("est14.gif"), 500, 7500, 15, 320, null, null);
            double k = est / (double)Math.Max(1, real);
            Ok(k > 0.6 && k < 1.6, "1.4 GIF estimate: close to the real size (estimate " + RecordingCard.Size(est) + ", real " + RecordingCard.Size(real) + ")");
            long shortEst = Clips.EstimateGif(src, 0, 2000, 10, 160, null), shortReal = Clips.Gif(src, new CountingStream(), 0, 2000, 10, 160, null, null);
            Ok(shortEst == shortReal, "1.4 GIF estimate: a short part is simply made, so it's exact");
            Ok(Clips.EstimateGif(src, 500, 7500, 15, 160, null) < est, "1.4 GIF estimate: a smaller width is smaller");
        }
        static void GifTrim14()
        {
            var src = File14("rec14.gif");
            using (var fs = new FileStream(src, FileMode.Create)) { var g = new GifWriter(fs, 160, 96, false); for (int i = 0; i < 45; i++) g.Add(Frame(160, 96, i % 6), i * 1000L / 15); g.Finish(3000); }
            var dst = File14("rec14 (trimmed).gif");
            Clips.Gif(src, dst, 1000, 2000, 0, 160, null, null);
            long total = 0; int n;
            using (var fs = File.OpenRead(dst)) { var dec = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad); n = dec.Frames.Count; foreach (var f in dec.Frames) total += GifSource.Delay(f); }
            Ok(Math.Abs(total - 1000) <= 80 && n >= 3, "1.4 trim a GIF recording: 1.0 - 2.0 s, every frame kept (" + n + " frames, " + total + " ms)");
            using (var gs = new GifSource(src)) Ok(gs.Width == 160 && gs.Height == 96 && Math.Abs(gs.DurationMs - 3000) <= 40, "1.4 GifSource: size and length of a GIF recording");
        }
        static void Discord14()
        {
            // a busy 8 s recording with sound (several MB) and a 1.5 MB limit: re-encoded, the sound kept
            var src = File14("disc14.mp4"); var tone = new ToneSource(440, 0.3);
            using (var m = new Mp4Writer(src, 640, 360, 30, 8000000, 48000, 2))
            {
                for (int i = 0; i < 240; i++) { m.Add(Busy(640, 360, i), i * 1000L / 30); if (i % 3 == 2) { var t = tone.Make(4800); var pcm = new short[9600]; for (int j = 0; j < pcm.Length; j++) pcm[j] = (short)(t[j] * 32767); m.AddAudio(pcm, 4800); } }
                m.Finish(8000);
            }
            string note = null, outp = null, err = null;
            try { outp = Discord.MakeVideo(src, 1500000, DateTime.Now, null, out note); } catch (Exception e) { err = e.Message; }
            if (outp != null && outp != src) made.Add(outp);
            Ok(outp != null && outp != src && AudioReader.Has(outp) && new FileInfo(outp).Length <= 1500000, "1.4 Copy for Discord: a recording with sound keeps it when made smaller (" + (note ?? err) + ", from " + RecordingCard.Size(new FileInfo(src).Length) + ")");
            var p0 = Discord.Plan("mp4", 50000000, 60000, 1920, 1080, 30, Discord.LimitBytes(10), 1); var p1 = Discord.Plan("mp4", 50000000, 60000, 1920, 1080, 30, Discord.LimitBytes(10), 1, Discord.AudioBitrate);
            Ok(p1.Bitrate == p0.Bitrate - Discord.AudioBitrate, "1.4 Copy for Discord: the sound's share is taken off the picture's bitrate");
        }
        static void Settings14()
        {
            var f = Path.Combine(Dir, "settings.json");
            File.WriteAllText(f, "{\"AutoCopy\":true,\"RecordFormat\":\"gif\",\"DiscordLimitMb\":25}");
            var s = CaptureSettings.Load(); s.Fix();
            Ok(s.RecordLimit == 60 && !s.RecordSystemSound && !s.RecordMic && s.RecordFormat == "gif" && s.DiscordLimitMb == 25, "1.4 settings: a 1.3 settings file loads with 60 s and no sound");
            File.WriteAllText(f, "{\"RecordLimit\":45}"); s = CaptureSettings.Load(); s.Fix();
            Ok(s.RecordLimit == 60, "1.4 settings: an unknown length falls back to 60 s");
            File.WriteAllText(f, "{\"RecordLimit\":0,\"RecordMic\":true}"); s = CaptureSettings.Load(); s.Fix();
            Ok(s.RecordLimit == 0 && s.RecordMic && s.RecordSound, "1.4 settings: no limit and the microphone are kept");
            File.Delete(f);
        }

        // ---------------- the editor: highlight box and text label (both undoable)
        static void Editor14()
        {
            var ed = new EditorWindow(Img.Synthetic(400, 300), null);
            Ok(EditorWindow.Tools.Contains("box") && EditorWindow.Tools.Contains("label") && EditorWindow.Tools.Length == 10, "1.4 editor: highlight box and text label join the eight tools");
            Ok(EditorWindow.ToolKeys[System.Windows.Input.Key.M] == "box" && EditorWindow.ToolKeys[System.Windows.Input.Key.L] == "label" && EditorWindow.ToolKeys[System.Windows.Input.Key.C] == "crop", "1.4 editor: M and L pick them (the old keys stay)");
            var before = ed.Doc.Render(); var px0 = Img.Pixels(before);
            ed.SetTool("box"); ed.Commit("box", new Point(50, 50), new Point(150, 120), null);
            var a = ed.Doc.Cur.Annots.LastOrDefault();
            Ok(a != null && a.Kind == "box" && a.Color == EditorWindow.Colours[1], "1.4 highlight box: red picked -> yellow box (red over text is hard to read)");
            var px1 = Img.Pixels(ed.Doc.Render()); int i = (85 * 400 + 100) * 4;
            int moved = Math.Abs(px1[i] - px0[i]) + Math.Abs(px1[i + 1] - px0[i + 1]) + Math.Abs(px1[i + 2] - px0[i + 2]);
            int toYellow = Math.Abs(px1[i] - 0x2E) + Math.Abs(px1[i + 1] - 0xC8) + Math.Abs(px1[i + 2] - 0xFF);
            Ok(moved > 20 && toYellow > 30, "1.4 highlight box: tinted, the picture still shows through (" + px0[i + 2] + "," + px0[i + 1] + "," + px0[i] + " -> " + px1[i + 2] + "," + px1[i + 1] + "," + px1[i] + ")");
            ed.Doc.Undo(); Ok(ed.Doc.Cur.Annots.Count == 0, "1.4 highlight box: undo takes it away");
            ed.SetTool("label"); ed.SetColor(EditorWindow.Colours[3]); ed.StartText(new Point(30, 200), "Step two"); ed.SetTool("arrow");
            a = ed.Doc.Cur.Annots.LastOrDefault();
            Ok(a != null && a.Kind == "label" && a.Text == "Step two" && a.Color == EditorWindow.Colours[3], "1.4 text label: typed text becomes a label in the picked colour");
            var px2 = Img.Pixels(ed.Doc.Render()); int j = (204 * 400 + 33) * 4;
            Ok(Math.Abs(px2[j] - 0xF0) < 30 && Math.Abs(px2[j + 2] - 0x3B) < 30, "1.4 text label: a filled background behind the text");
            ed.Doc.Undo(); ed.Doc.Redo(); Ok(ed.Doc.Cur.Annots.Count == 1, "1.4 text label: undo / redo");
            ed.SetTool("text"); ed.StartText(new Point(10, 10), "plain"); ed.SetTool("arrow");
            Ok(ed.Doc.Cur.Annots.Last().Kind == "text", "1.4 editor: the plain text tool still makes plain text");
            ed.Doc.Crop(new PxRect(20, 20, 300, 250)); var lb = ed.Doc.Cur.Annots.First(x => x.Kind == "label");
            Ok(lb.X1 == 10 && lb.Y1 == 180, "1.4 editor: crop moves the new marks with the picture");
            ed.FitTo(880); ed.FitTo(1200);
            ed.Close();
        }

        // ---------------- capture card: Save as, Copy path; recording card: Trim / GIF, Copy path
        static void Cards14()
        {
            var pic = Img.Synthetic(300, 200);
            var c = new CaptureCard(pic, @"C:\x\Capture.png", "note", false); var labels = ButtonLabels(c);
            Ok(new[] { "Copy", "Save as", "Edit", "Pin", "Copy path", "OCR", "Delete" }.All(labels.Contains) && labels.Contains("Copy for Discord"), "1.4 capture card: Copy, Save as, Edit, Pin, Copy path (and OCR, Delete, Copy for Discord)");
            c.Close();
            var rc = new RecordingCard(@"C:\x\Recording.mp4", pic, 12000, 100000, "note"); var rl = ButtonLabels(rc);
            Ok(new[] { "Play", "Show in folder", "Copy file", "Copy path", "Delete", "Trim / GIF", "Copy for Discord" }.All(rl.Contains), "1.4 recording card: Trim / GIF and Copy path");
            rc.Close();
            Ok(Naming.QuotedPath(@"C:\a b\Capture 1.png") == "\"C:\\a b\\Capture 1.png\"", "1.4 Copy path: the path in quotes, like Windows' Copy as path");

            // the test-mode controller: Copy path saves an unsaved capture first and puts the quoted path on the in-memory clipboard
            var ctl = new Controller(false); ctl.S.SaveRoot = Sub("cards14");
            var mem = (MemoryClipboard)ctl.Clip;
            var path = ctl.CopyPath(pic, null);
            if (path != null) made.Add(path);
            Ok(path != null && File.Exists(path) && mem.Current != null && mem.Current.Text == Naming.QuotedPath(path), "1.4 Copy path: an unsaved capture is saved to the captures folder, its path goes on the clipboard");
            var again = ctl.CopyPath(pic, path);
            Ok(again == path && Directory.GetFiles(ctl.S.SaveRoot, "*.png", SearchOption.AllDirectories).Length == 1, "1.4 Copy path: a saved capture isn't saved twice");
            foreach (var d in Directory.GetDirectories(ctl.S.SaveRoot)) madeDirs.Add(d);
        }
        // ---------------- the trim window, with a made-up host (no file, no decoding)
        static void TrimWindow14()
        {
            TrimJob saved = null; TrimJob estimated = null; int frames = 0;
            var host = new TrimHost
            {
                Name = "Recording 2026-11-28 10-20-03.mp4", Info = new VideoInfo { W = 1280, H = 720, DurationMs = 42000, Fps = 30, Sound = true, Ext = "mp4", Bytes = 9000000 },
                Frame = (ms, done) => { frames++; done(Img.Synthetic(320, 180)); },
                Estimate = (job, done) => { estimated = job; done("About 3.1 MB"); },
                Save = (job, progress, done) => { saved = job; done("C:\\x\\out.gif", "Saved out.gif"); },
            };
            var w = new TrimWindow(host);
            Ok(w.Start == 0 && w.End == 42000 && !w.Gif, "1.4 trim window: starts with the whole recording, as a video");
            w.SetRange(3200, 41000);
            Ok(w.Start == 3200 && w.End == 41000 && w.RangeText.Contains("37.8"), "1.4 trim window: the range and its length (" + w.RangeText + ")");
            w.SetRange(30000, 29000); Ok(w.End - w.Start >= TrimWindow.MinLength, "1.4 trim window: the end never goes before the start");
            w.SetRange(1000, 11000);
            w.Gif = true; w.Fps = 15; w.OutWidth = 480; w.EstimateNow();
            Ok(estimated != null && estimated.Gif && estimated.Fps == 15 && estimated.Width == 480 && estimated.Start == 1000 && estimated.End == 11000, "1.4 trim window: the GIF estimate is asked for the range, frame rate and width");
            Ok(w.EstimateText.Contains("3.1 MB"), "1.4 trim window: shows the estimate");
            Ok(w.WidthChoices.SequenceEqual(new[] { 1280, 960, 720, 640, 480, 320 }) && w.FpsChoices.SequenceEqual(new[] { 10, 15, 20, 25 }), "1.4 trim window: width and frame rate choices");
            w.SaveNow();
            Ok(saved != null && saved.Gif && saved.Start == 1000 && saved.Width == 480 && !saved.Replace, "1.4 trim window: Save GIF hands over the choices (the original is never replaced for a GIF)");
            w.Gif = false; w.Replace = true; w.SaveNow();
            Ok(saved != null && !saved.Gif && saved.Replace, "1.4 trim window: Save video can replace the original (it goes to the Recycle Bin)");
            Ok(frames > 0, "1.4 trim window: shows a frame of the recording");
            w.FitTo(560); w.FitTo(900); w.Close();
        }
        // ---------------- the controller's real trim host on a generated recording (test mode: "Recycle Bin" = <testdir>\recycled)
        static void TrimHost14()
        {
            var src = MakeMp4("host14.mp4", 320, 240, 3.0, true);
            var ctl = new Controller(false); var host = ctl.MakeTrimHost(src, Clips.Info(src));
            Ok(host.Info.Sound && host.Info.W == 320 && Math.Abs(host.Info.DurationMs - 3000) < 150, "1.4 trim host: reads the recording (size, length, sound)");
            BitmapSource frame = null; host.Frame(1500, b => frame = b);
            string est = null; host.Estimate(new TrimJob { Start = 0, End = 2000, Gif = true, Fps = 10, Width = 160 }, t => est = t);
            string vidEst = null; host.Estimate(new TrimJob { Start = 0, End = 1500, Gif = false }, t => vidEst = t);
            string file = null, msg = null; bool fin = false;
            host.Save(new TrimJob { Start = 500, End = 2500, Gif = true, Fps = 10, Width = 160 }, p => { }, (f, m) => { file = f; msg = m; fin = true; });
            var sw = Stopwatch.StartNew(); while ((!fin || frame == null || est == null) && sw.ElapsedMilliseconds < 30000) { Pump(); Thread.Sleep(20); }
            if (file != null) made.Add(file);
            Ok(frame != null && frame.PixelWidth == 320, "1.4 trim host: the picture at a position (on a background thread)");
            Ok(est != null && est.Contains("GIF 160 × 120") && vidEst != null && vidEst.StartsWith("MP4"), "1.4 trim host: GIF and MP4 estimates (" + est + " / " + vidEst + ")");
            Ok(file != null && file.EndsWith("host14.gif") && File.Exists(file) && File.Exists(src), "1.4 trim host: Save GIF writes host14.gif next to the recording, the recording stays (" + msg + ")");
            fin = false; file = null;
            host.Save(new TrimJob { Start = 0, End = 1000, Gif = false, Replace = true }, p => { }, (f, m) => { file = f; msg = m; fin = true; });
            sw.Restart(); while (!fin && sw.ElapsedMilliseconds < 30000) { Pump(); Thread.Sleep(20); }
            if (file != null) made.Add(file);
            var binned = Path.Combine(Dir, "recycled", "host14.mp4"); made.Add(binned); madeDirs.Add(Path.Combine(Dir, "recycled"));
            Ok(file != null && file.EndsWith("host14 (trimmed).mp4") && !File.Exists(src) && File.Exists(binned) && msg.Contains("Recycle Bin"), "1.4 trim host: Replace the original - the trimmed file is kept, the original goes to the (test) Recycle Bin (" + msg + ")");
            fin = false; host.Save(new TrimJob { Start = 0, End = 1000 }, p => { }, (f, m) => { msg = m; fin = true; });
            Ok(fin && msg.Contains("isn't there any more"), "1.4 trim host: after replacing, it says the recording is gone instead of failing");
            host.Closed();
        }
        // ---------------- the recording bar's length, the scrolling capture's Stop bar
        static void Bars14()
        {
            var b = new RecordBar("mp4", 300, "sound + mic"); b.SetTime(12400);
            Ok(b.TimeText == "0:12 / 5:00" && b.Badge.Contains("sound"), "1.4 recording bar: the time against a 5 min limit, and the sound shown");
            b.Close(); b = new RecordBar("gif", 0, null); b.SetTime(75000);
            Ok(b.TimeText == "1:15" && b.Badge.Contains("no sound"), "1.4 recording bar: no limit shows just the time");
            b.Close();
            bool stopped = false; var sb = new ScrollStopBar { OnStop = () => stopped = true }; sb.SetHeight(12345); sb.PressStop();
            Ok(stopped && sb.Text.Contains("12,345") || stopped && sb.Text.Contains("12 345") || stopped && sb.Text.Contains("12.345"), "1.4 scrolling capture: a Stop bar with the height so far");
            sb.Close();
            // the session stops when asked (the Stop bar sets this) and keeps what it has
            var page = new FakeScrollPage(420, 300, 3000, 36, 24); int steps = 0;
            var ses = new ScrollSession(page) { SettleMs = 0 }; ses.StopRequested = () => ++steps > 3; ses.StopNote = "Stopped.";
            var img = ses.Run();
            Ok(img != null && img.PixelHeight > 300 && img.PixelHeight < 3000 && ses.Note == "Stopped.", "1.4 scrolling capture: Stop keeps what was stitched so far (" + (img == null ? 0 : img.PixelHeight) + " px)");
        }
        static void Status14()
        {
            var c = new Controller(false); c.S.RecordLimit = 300; c.S.RecordSystemSound = true;
            var json = c.StatusJson();
            Ok(json.Contains("\"recordLimit\":300") && json.Contains("\"recordSound\":true") && json.Contains("\"recordFormat\""), "1.4 status.json: recordLimit and recordSound added, the 1.3 fields kept");
            var items = Family.Json(new Dictionary<string, object> { { "items", c.MenuItems() } });
            Ok(items.Contains("\"record\""), "1.4 menu: the record item is still there");
        }
    }
}
