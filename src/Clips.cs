// Hallow Capture 1.4 - working with a saved recording: trim it (keep a part, as a new file), and export a part as a GIF with the frame
// rate and width you pick, with a size estimate first. Everything runs on Windows' own Media Foundation (Source Reader -> Sink Writer,
// H.264 + AAC - the sound is kept when trimming an MP4) and Hallow Capture's own GIF encoder. GIF recordings are read with WPF's GIF
// decoder, frames put together the way a viewer shows them. Nothing is uploaded anywhere - files stay next to the recording.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    // frames of a recording, in order, top-down Bgra32 (alpha 255)
    public interface IVideoSource : IDisposable
    {
        int Width { get; }
        int Height { get; }
        long DurationMs { get; }
        double Fps { get; }
        bool Next(byte[] into, out long ms);
        void Seek(long ms);   // the next frame is at or a little before ms
    }

    public class Mp4Source : IVideoSource
    {
        readonly Mp4Reader r;
        public Mp4Source(string path) { r = new Mp4Reader(path); }
        public int Width { get { return r.Width; } }
        public int Height { get { return r.Height; } }
        public long DurationMs { get { return r.DurationMs; } }
        public double Fps { get { return r.Fps; } }
        public bool Next(byte[] into, out long ms) { return r.Next(into, out ms); }
        public void Seek(long ms) { r.Seek(ms); }
        public void Dispose() { r.Dispose(); }
    }

    // a GIF (ours or any): each frame laid onto the canvas at its offset, transparent pixels keep what was there, "restore to background"
    // clears its rectangle afterwards; the time of a frame is the sum of the delays before it
    public class GifSource : IVideoSource
    {
        readonly FileStream fs; readonly GifBitmapDecoder dec; readonly int w, h; readonly List<long> starts = new List<long>(); readonly List<long> delays;
        byte[] canvas; int next; int clearL, clearT, clearW, clearH; bool clear;
        public GifSource(string path)
        {
            fs = File.OpenRead(path);
            try
            {
                dec = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                w = dec.Frames[0].PixelWidth; h = dec.Frames[0].PixelHeight;
                try { var m = dec.Metadata; if (m != null) { w = Convert.ToInt32(m.GetQuery("/logscrdesc/Width")); h = Convert.ToInt32(m.GetQuery("/logscrdesc/Height")); } } catch { }
                delays = dec.Frames.Select(f => Delay(f)).ToList();
                long t = 0; foreach (var d in delays) { starts.Add(t); t += d; } DurationMs = t;
            }
            catch { fs.Dispose(); throw; }
            Reset();
        }
        public int Width { get { return w; } }
        public int Height { get { return h; } }
        public long DurationMs { get; private set; }
        public double Fps { get { return delays.Count == 0 ? 15 : Math.Max(1, Math.Min(60, 1000.0 * delays.Count / Math.Max(1, DurationMs))); } }
        public int Frames { get { return delays.Count; } }
        public static long Delay(BitmapFrame f)
        {
            try { var d = Convert.ToInt32(((BitmapMetadata)f.Metadata).GetQuery("/grctlext/Delay")) * 10L; return d < 20 ? 100 : d; } catch { return 100; }
        }
        void Reset() { canvas = new byte[w * h * 4]; for (int i = 3; i < canvas.Length; i += 4) canvas[i] = 255; next = 0; clear = false; }
        public bool Next(byte[] into, out long ms)
        {
            ms = 0; if (next >= delays.Count) return false;
            if (clear) { for (int y = Math.Max(0, clearT); y < Math.Min(h, clearT + clearH); y++) for (int x = Math.Max(0, clearL); x < Math.Min(w, clearL + clearW); x++) { int d = (y * w + x) * 4; canvas[d] = canvas[d + 1] = canvas[d + 2] = 0; } clear = false; }
            var f = dec.Frames[next]; int left = 0, top = 0, disposal = 0;
            try { var m = (BitmapMetadata)f.Metadata; left = Convert.ToInt32(m.GetQuery("/imgdesc/Left")); top = Convert.ToInt32(m.GetQuery("/imgdesc/Top")); disposal = Convert.ToInt32(m.GetQuery("/grctlext/Disposal")); } catch { }
            var px = Img.Pixels(f); int fw = f.PixelWidth, fh = f.PixelHeight;
            for (int y = 0; y < fh; y++)
            {
                int cy = top + y; if (cy < 0 || cy >= h) continue;
                for (int x = 0; x < fw; x++)
                {
                    int cx = left + x; if (cx < 0 || cx >= w) continue;
                    int s = (y * fw + x) * 4; if (px[s + 3] < 128) continue;
                    int d = (cy * w + cx) * 4; canvas[d] = px[s]; canvas[d + 1] = px[s + 1]; canvas[d + 2] = px[s + 2]; canvas[d + 3] = 255;
                }
            }
            if (disposal == 2) { clear = true; clearL = left; clearT = top; clearW = fw; clearH = fh; }   // restore to background, after it's shown
            Buffer.BlockCopy(canvas, 0, into, 0, Math.Min(into.Length, canvas.Length));
            ms = starts[next]; next++; return true;
        }
        // frames build on each other, so a jump starts again from the first one; the frame before ms is the next one Next gives
        public void Seek(long ms)
        {
            Reset(); var target = Math.Max(0, starts.FindLastIndex(s => s <= ms));
            var tmp = new byte[w * h * 4]; long t; while (next < target && Next(tmp, out t)) { }
        }
        public void Dispose() { fs.Dispose(); }
    }

    // the sound of an MP4 as 16-bit PCM (Media Foundation decodes the AAC)
    public class AudioReader : IDisposable
    {
        public readonly int Rate, Channels; IMFSourceReader r; bool started;
        public AudioReader(string path)
        {
            MF.Check(MF.MFStartup(0x00020070, 0)); started = true;
            try
            {
                MF.Check(MF.MFCreateSourceReaderFromURL(path, null, out r));
                r.SetStreamSelection(-2, false); MF.Check(r.SetStreamSelection(MF.FirstAudio, true));
                IMFMediaType t; MF.Check(MF.MFCreateMediaType(out t));
                t.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Audio); t.SetGUID(MF.MF_MT_SUBTYPE, MF.MFAudioFormat_PCM); t.SetUINT32(MF.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
                try { MF.Check(r.SetCurrentMediaType(MF.FirstAudio, IntPtr.Zero, t)); } finally { Marshal.ReleaseComObject(t); }
                IMFMediaType cur; MF.Check(r.GetCurrentMediaType(MF.FirstAudio, out cur));
                int v; Rate = cur.GetUINT32(MF.MF_MT_AUDIO_SAMPLES_PER_SECOND, out v) >= 0 ? v : 48000; Channels = cur.GetUINT32(MF.MF_MT_AUDIO_NUM_CHANNELS, out v) >= 0 ? v : 2;
                Marshal.ReleaseComObject(cur);
            }
            catch { Dispose(); throw; }
        }
        // does the file have a sound track at all?
        public static bool Has(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase)) return false;
            try { using (new AudioReader(path)) return true; } catch { return false; }
        }
        // the next block of sound; null at the end
        public short[] Next(out int frames, out long ms)
        {
            frames = 0; ms = 0;
            for (int guard = 0; guard < 10000; guard++)
            {
                int act, flags; long ts; IMFSample s;
                MF.Check(r.ReadSample(MF.FirstAudio, 0, out act, out flags, out ts, out s));
                if ((flags & 0x2) != 0) { if (s != null) Marshal.ReleaseComObject(s); return null; }
                if (s == null) continue;
                try
                {
                    IMFMediaBuffer b; s.ConvertToContiguousBuffer(out b);
                    try
                    {
                        IntPtr p; int max, len; MF.Check(b.Lock(out p, out max, out len));
                        try { var o = new short[len / 2]; Marshal.Copy(p, o, 0, o.Length); frames = o.Length / Math.Max(1, Channels); ms = ts / 10000; return o; }
                        finally { b.Unlock(); }
                    }
                    finally { Marshal.ReleaseComObject(b); }
                }
                finally { Marshal.ReleaseComObject(s); }
            }
            return null;
        }
        public void Seek(long ms) { MF.Seek(r, ms); }
        public void Dispose()
        {
            if (r != null) { try { Marshal.ReleaseComObject(r); } catch { } r = null; }
            if (started) { started = false; try { MF.MFShutdown(); } catch { } }
        }
    }

    // a stream that only counts what is written (for the GIF size estimate)
    public class CountingStream : Stream
    {
        public long Count;
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { return Count; } }
        public override long Position { get { return Count; } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int n) { throw new NotSupportedException(); }
        public override long Seek(long o, SeekOrigin s) { throw new NotSupportedException(); }
        public override void SetLength(long v) { throw new NotSupportedException(); }
        public override void Write(byte[] b, int o, int n) { Count += n; }
        public override void WriteByte(byte b) { Count++; }
    }

    public class VideoInfo { public int W, H; public long DurationMs, Bytes; public double Fps; public bool Sound; public string Ext; }

    public static class Clips
    {
        public static readonly int[] GifFps = { 10, 15, 20, 25 };
        public static readonly int[] GifWidths = { 1280, 960, 720, 640, 480, 320 };
        public static bool IsGif(string path) { return string.Equals(Path.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase); }
        public static IVideoSource Open(string path) { return IsGif(path) ? (IVideoSource)new GifSource(path) : new Mp4Source(path); }
        public static VideoInfo Info(string path)
        {
            using (var v = Open(path))
                return new VideoInfo { W = v.Width, H = v.Height, DurationMs = v.DurationMs, Fps = v.Fps, Bytes = new FileInfo(path).Length, Ext = IsGif(path) ? "gif" : "mp4", Sound = !IsGif(path) && AudioReader.Has(path) };
        }
        // the widths offered for a GIF: the recording's own, then the usual smaller ones
        public static List<int> WidthsFor(int w) { var l = new List<int> { w }; l.AddRange(GifWidths.Where(x => x < w)); return l; }
        public static int DefaultGifWidth(int w) { return w > 640 ? 640 : w; }
        public static int HeightFor(int srcW, int srcH, int outW) { return Math.Max(1, (int)Math.Round(outW * (double)srcH / Math.Max(1, srcW))); }

        // the frames of [start, end) with times from 0, at most `fps` a second (0 = every frame). The frame showing at `start` comes
        // first even when it began a little earlier (a GIF's frames can last long).
        public static void Range(IVideoSource src, long start, long end, double fps, byte[] buf, Action<byte[], long> emit, Func<bool> cancel)
        {
            start = Math.Max(0, start); src.Seek(start);
            var held = new byte[buf.Length]; bool haveHeld = false, any = false;
            double step = fps > 0 ? 1000.0 / fps : 0; double nextDue = 0; long ms;
            Action<byte[], long> put = (px, rel) => { emit(px, rel); any = true; if (step > 0) nextDue = (Math.Floor(rel / step) + 1) * step; };
            while (src.Next(buf, out ms))
            {
                if (cancel != null && cancel()) throw new OperationCanceledException();
                if (ms >= end) break;
                if (ms < start) { Buffer.BlockCopy(buf, 0, held, 0, buf.Length); haveHeld = true; continue; }
                if (!any && haveHeld && ms > start + 1) put(held, 0);
                long rel = ms - start;
                if (step > 0 && any && rel + 2 < nextDue) continue;   // fewer frames a second
                put(buf, rel);
            }
            if (!any && haveHeld) put(held, 0);
        }

        // ---- trim an MP4 (or turn a part into a smaller MP4 for Discord): H.264 again, with the sound when it has some
        public static long Mp4(string src, string dst, long start, long end, int outW, int outH, double fps, int bitrate, bool withSound, Func<bool> cancel, Action<double> progress)
        {
            using (var v = Open(src))
            {
                end = Math.Min(end, v.DurationMs > 0 ? v.DurationMs : long.MaxValue); if (end <= start) end = start + 1000;
                AudioReader a = null;
                if (withSound && !IsGif(src)) { try { a = new AudioReader(src); } catch { a = null; } }
                try
                {
                    var buf = new byte[v.Width * v.Height * 4]; var outPx = new byte[outW * outH * 4]; bool same = outW == v.Width && outH == v.Height;
                    long len = end - start, last = 0; bool audioDone = a == null; short[] pend = null; int pendFrames = 0; long pendMs = 0;
                    if (a != null) a.Seek(start);
                    using (var wr = new Mp4Writer(dst, outW, outH, (int)Math.Max(1, Math.Round(fps)), bitrate, a != null ? a.Rate : 0, a != null ? a.Channels : 0))
                    {
                        Action<long> pump = upTo =>
                        {
                            // the sound up to this time (relative), kept in step with the pictures
                            while (!audioDone)
                            {
                                if (pend == null) { pend = a.Next(out pendFrames, out pendMs); if (pend == null) { audioDone = true; break; } }
                                if (pendMs - start > upTo) break;
                                PutAudio(wr, pend, pendFrames, (pendMs - start) * a.Rate / 1000, len > 100000000000L ? long.MaxValue : len * a.Rate / 1000); pend = null;
                            }
                        };
                        Range(v, start, end, fps, buf, (px, rel) =>
                        {
                            if (same) wr.Add(px, rel); else { Discord.Resize(px, v.Width, v.Height, outPx, outW, outH); wr.Add(outPx, rel); }
                            last = rel; pump(rel + 500);
                            if (progress != null) progress(Math.Min(1, rel / (double)Math.Max(1, len)));
                        }, cancel);
                        pump(len);
                        wr.Finish(Math.Min(len, last + (long)Math.Ceiling(1000 / Math.Max(1, fps))));
                    }
                    return new FileInfo(dst).Length;
                }
                finally { if (a != null) a.Dispose(); }
            }
        }
        // a block of sound at `atFrame` (relative to the new file's start): what's before 0 or after the end is cut, a gap is silence
        static void PutAudio(Mp4Writer wr, short[] pcm, int frames, long atFrame, long endFrame)
        {
            int ch = wr.AudioChannels; long skip = Math.Max(0, wr.AudioFrames - atFrame);
            if (atFrame > wr.AudioFrames) { long gap = Math.Min(atFrame, endFrame) - wr.AudioFrames; while (gap > 0) { int n = (int)Math.Min(gap, wr.AudioRate); wr.AddAudio(new short[n * ch], n); gap -= n; } }
            long take = Math.Min(frames - skip, endFrame - wr.AudioFrames); if (take <= 0) return;
            var part = new short[take * ch]; Array.Copy(pcm, skip * ch, part, 0, part.Length);
            wr.AddAudio(part, (int)take);
        }

        // ---- a part as a GIF: fps 0 = every frame (trimming a GIF), outW = the width (the height follows)
        public static long Gif(string src, Stream dst, long start, long end, double fps, int outW, Func<bool> cancel, Action<double> progress)
        {
            using (var v = Open(src))
            {
                end = Math.Min(end, v.DurationMs > 0 ? v.DurationMs : long.MaxValue); if (end <= start) end = start + 1000;
                int outH = HeightFor(v.Width, v.Height, outW); bool same = outW == v.Width && outH == v.Height;
                var buf = new byte[v.Width * v.Height * 4]; var outPx = new byte[outW * outH * 4]; long len = end - start;
                var gw = new GifWriter(dst, outW, outH, false);
                Range(v, start, end, fps, buf, (px, rel) =>
                {
                    if (same) gw.Add(px, rel); else { Discord.Resize(px, v.Width, v.Height, outPx, outW, outH); gw.Add(outPx, rel); }
                    if (progress != null) progress(Math.Min(1, rel / (double)Math.Max(1, len)));
                }, cancel);
                gw.Finish(len);
                return dst.CanSeek ? dst.Length : ((dst is CountingStream) ? ((CountingStream)dst).Count : 0);
            }
        }
        public static long Gif(string src, string dst, long start, long end, double fps, int outW, Func<bool> cancel, Action<double> progress)
        {
            using (var f = new FileStream(dst, FileMode.Create)) return Gif(src, f, start, end, fps, outW, cancel, progress);
        }

        // ---- how big will the GIF be? Short parts are simply made (into a counting stream); longer ones from three 1-second samples
        // (start, middle, end): the first frame's size plus the average growth per second.
        public static long EstimateGif(string src, long start, long end, double fps, int outW, Func<bool> cancel)
        {
            long len = end - start; if (len <= 0) return 0;
            if (len <= 3500) { var c = new CountingStream(); Gif(src, c, start, end, fps, outW, cancel, null); return c.Count; }
            var at = new[] { start, start + len / 2 - 500, end - 1000 };
            double grow = 0; long first = 0;
            for (int i = 0; i < at.Length; i++)
            {
                var one = new CountingStream(); Gif(src, one, at[i], at[i] + 1, fps, outW, cancel, null);
                var sec = new CountingStream(); Gif(src, sec, at[i], at[i] + 1000, fps, outW, cancel, null);
                if (i == 0) first = one.Count;
                grow += Math.Max(0, sec.Count - one.Count);
            }
            return first + (long)(grow / at.Length * len / 1000.0);
        }
        // an MP4 part at the same bitrate is about its share of the file
        public static long EstimateMp4(long bytes, long durationMs, long start, long end) { return durationMs <= 0 ? bytes : (long)(bytes * Math.Min(1.0, (end - start) / (double)durationMs)); }

        // "Recording 2026-11-28 10-20-03 (trimmed).mp4" next to it, never over an existing file
        public static string OutPath(string src, string suffix, string ext)
        {
            var dir = Path.GetDirectoryName(src); var stem = Path.GetFileNameWithoutExtension(src) + suffix;
            var p = Path.Combine(dir, stem + "." + ext);
            for (int i = 2; File.Exists(p) && i < 1000; i++) p = Path.Combine(dir, stem + " " + i + "." + ext);
            return p;
        }
        public static string Time(long ms, bool tenths)
        {
            if (ms < 0) ms = 0; long s = ms / 1000;
            return s / 60 + ":" + (s % 60).ToString("00") + (tenths ? "." + (ms % 1000) / 100 : "");
        }
    }
}
