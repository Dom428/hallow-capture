// Hallow Capture 1.5 - trim's quick cut: a part of an MP4 without re-encoding. The H.264 pictures and the AAC sound are copied across
// as they are - Media Foundation's Source Reader hands over the compressed samples (no decoder) and the Sink Writer puts them in a new
// .mp4 (no encoder) - so it takes a moment, loses nothing and the file stays as sharp as the recording. A picture can only start on a
// key frame (the ones in between are stored as changes), so the cut is snapped outwards to the key frames around the part you picked
// (Hallow Capture's recordings have one every 2 s) and the trim window says so before you save. The original is never overwritten:
// the part goes to a new file (or wherever Save as points, never the recording itself).
//   Snap / Describe: pure (tested on made-up key frame lists). KeyFrames / Copy: Media Foundation, tested on a generated test MP4.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace HallowCapture
{
    // where the key frames are (100 ns units, in order) and how long the recording is
    public class KeyFrameInfo
    {
        public List<long> Keys = new List<long>();
        public long Duration;
        public bool Sound;
        public List<long> Frames = new List<long>();   // 1.6: every picture's time, in the order stored
        public bool Reordered;                          // 1.6: stored out of order (B-frames) - then an exact end needs re-encoding too
        public long DurationMs { get { return Duration / 10000; } }
    }

    public static class QuickCut
    {
        public const long Tick = 10000;   // 100 ns units in a millisecond
        static readonly Guid MFSampleExtension_CleanPoint = new Guid("9cdf01d8-a0f0-43ba-b077-eaa06cbd728a");
        static readonly Guid MF_PD_DURATION = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
        const int AllStreams = -2, MediaSource = -1;          // MF_SOURCE_READER_ALL_STREAMS (= ANY_STREAM for ReadSample), _MEDIASOURCE
        const int EndOfStream = 0x2;                          // MF_SOURCE_READERF_ENDOFSTREAM

        // ---- the cut, snapped outwards to key frames: it starts on the last key frame at or before `start` and ends on the first key
        // frame at or after `end` (exclusive - that frame belongs to the next part), or at the end of the recording. All in 100 ns.
        public static void Snap(IList<long> keys, long duration, long start, long end, out long from, out long to)
        {
            if (duration <= 0) duration = Math.Max(end, 1);
            start = Math.Max(0, Math.Min(start, duration)); end = Math.Max(start, Math.Min(end, duration));
            from = 0; to = duration;
            if (keys == null || keys.Count == 0) return;   // no key frame known: the whole recording (only its first frame can start it)
            from = keys[0];
            foreach (var k in keys) { if (k <= start) from = k; else break; }
            to = duration;
            foreach (var k in keys) if (k > from && k >= end) { to = k; break; }
            if (to <= from) to = duration;
        }
        public static bool Snapped(long start, long end, long from, long to) { return Math.Abs(from - start) >= Tick || Math.Abs(to - end) >= Tick; }
        // "Quick cut keeps 0:02.0 - 0:06.0 (4.0 s) - it starts and ends on key frames" (ms in, for the trim window)
        public static string Describe(long startMs, long endMs, long fromMs, long toMs)
        {
            var span = Clips.Time(fromMs, true) + "  –  " + Clips.Time(toMs, true) + "   ·   " + ((toMs - fromMs) / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
            return Snapped(startMs * Tick, endMs * Tick, fromMs * Tick, toMs * Tick)
                ? "Quick cut keeps " + span + " - snapped to the key frames around your part (a cut can only start on one)"
                : "Quick cut keeps " + span + " - exactly your part (it starts and ends on key frames)";
        }
        // the size of the quick cut: its share of the file (the samples are copied as they are)
        public static long Estimate(long bytes, long duration, long from, long to) { return duration <= 0 ? bytes : (long)(bytes * Math.Min(1.0, Math.Max(0, to - from) / (double)duration)); }
        public static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        }

        // ---- the key frames of an MP4's video (the compressed samples are only looked at, never decoded)
        public static KeyFrameInfo KeyFrames(string path, Func<bool> cancel)
        {
            var info = new KeyFrameInfo();
            MF.Check(MF.MFStartup(0x00020070, 0));
            IMFSourceReader r = null;
            try
            {
                MF.Check(MF.MFCreateSourceReaderFromURL(path, null, out r));
                int vi, ai; Streams(r, out vi, out ai); if (vi < 0) throw new InvalidDataException("The recording has no video.");
                info.Sound = ai >= 0; info.Duration = Duration(r);
                r.SetStreamSelection(AllStreams, false); MF.Check(r.SetStreamSelection(vi, true));
                for (int guard = 0; guard < 10000000; guard++)
                {
                    if (cancel != null && cancel()) throw new OperationCanceledException();
                    int act, flags; long ts; IMFSample s;
                    MF.Check(r.ReadSample(vi, 0, out act, out flags, out ts, out s));
                    if (s == null) { if ((flags & EndOfStream) != 0) break; continue; }
                    try { if (IsKey(s)) info.Keys.Add(ts); if (info.Frames.Count > 0 && ts < info.Frames[info.Frames.Count - 1]) info.Reordered = true; info.Frames.Add(ts); }
                    finally { Marshal.ReleaseComObject(s); }
                    if ((flags & EndOfStream) != 0) break;
                }
            }
            finally { if (r != null) Marshal.ReleaseComObject(r); MF.MFShutdown(); }
            info.Keys.Sort(); info.Frames.Sort();
            return info;
        }

        // ---- copy [from, to) (100 ns, from = a key frame) of src into a new MP4 at dst - the same H.264 and AAC, times from 0.
        // Returns the new file's size. Never writes to src.
        public static long Copy(string src, string dst, long from, long to, Func<bool> cancel, Action<double> progress)
        {
            if (SamePath(src, dst)) throw new InvalidOperationException("The original is never overwritten - pick another name.");
            if (!string.Equals(Path.GetExtension(dst), ".mp4", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("A quick cut is an .mp4 file.");
            MF.Check(MF.MFStartup(0x00020070, 0));
            IMFSourceReader r = null; IMFSinkWriter w = null;
            try
            {
                MF.Check(MF.MFCreateSourceReaderFromURL(src, null, out r));
                int vi, ai; Streams(r, out vi, out ai); if (vi < 0) throw new InvalidDataException("The recording has no video.");
                r.SetStreamSelection(AllStreams, false); MF.Check(r.SetStreamSelection(vi, true)); if (ai >= 0) MF.Check(r.SetStreamSelection(ai, true));
                // the new file's streams are the recording's own compressed types: the Sink Writer passes the samples straight through
                MF.Check(MF.MFCreateSinkWriterFromURL(dst, IntPtr.Zero, null, out w));
                int wv = AddSame(r, w, vi), wa = ai >= 0 ? AddSame(r, w, ai) : -1;
                MF.Check(w.BeginWriting());
                MF.SeekTicks(r, from);
                bool vDone = false, aDone = ai < 0; long span = Math.Max(1, to - from); int written = 0;
                for (int guard = 0; guard < 10000000 && !(vDone && aDone); guard++)
                {
                    if (cancel != null && cancel()) throw new OperationCanceledException();
                    int act, flags; long ts; IMFSample s;
                    MF.Check(r.ReadSample(AllStreams, 0, out act, out flags, out ts, out s));
                    bool video = act == vi, end = (flags & EndOfStream) != 0;
                    try
                    {
                        if (s != null)
                        {
                            if (video && !vDone)
                            {
                                if (ts >= to && IsKey(s)) vDone = true;                 // the next part's key frame: the cut ends before it
                                else if (ts >= from) { Put(w, wv, s, ts - from); written++; if (progress != null) progress(Math.Min(1, (ts - from) / (double)span)); }
                            }
                            else if (!video && act == ai && !aDone)
                            {
                                if (ts >= to) aDone = true; else if (ts >= from) Put(w, wa, s, ts - from);
                            }
                        }
                    }
                    finally { if (s != null) Marshal.ReleaseComObject(s); }
                    if (end) { if (video) vDone = true; else if (act == ai) aDone = true; }
                    if (video && vDone) r.SetStreamSelection(vi, false);
                    if (act == ai && aDone && ai >= 0) r.SetStreamSelection(ai, false);
                }
                if (written == 0) throw new InvalidDataException("Nothing to copy in that part.");
                MF.Check(w.DoFinalize());
            }
            finally
            {
                if (w != null) Marshal.ReleaseComObject(w);
                if (r != null) Marshal.ReleaseComObject(r);
                MF.MFShutdown();
            }
            return new FileInfo(dst).Length;
        }

        // ================================================================ 1.6: the frame-exact quick cut
        // A cut can only *start* on a key frame, so the pictures from your start up to the next key frame are decoded and encoded again
        // (Windows' own H.264 encoder, the recording's size and frame rate - usually under 2 s), and everything from that key frame on is
        // copied as it is, sound included. Ending needs no key frame (Hallow Capture's recordings have no B-frames: every picture only
        // looks back), so the end is exact too. The two parts can only be joined when the new pictures come out of the encoder with the
        // same settings (the same H.264 sequence header) as the recording - true for Hallow Capture's own recordings; for anything else
        // the cut snaps to key frames as in 1.5 and says why.
        public class ExactPlan
        {
            public long First;      // the first picture kept (the one on screen at your start)
            public long Key;        // copying starts at this key frame (= End when the whole part is re-encoded)
            public long End;        // exclusive: the first picture that's left out (or the end of the recording)
            public bool Reencode { get { return Key > First; } }
        }
        public static readonly string NoFramesWhy = "the pictures' times couldn't be read";
        public static readonly string ReorderedWhy = "this video stores its pictures out of order (B-frames), so it can't be cut between key frames without re-encoding all of it";
        // why a frame-exact cut can't be planned for this video (null = it can)
        public static string ExactWhyNot(KeyFrameInfo k)
        {
            if (k == null || k.Frames.Count == 0 || k.Keys.Count == 0) return NoFramesWhy;
            if (k.Reordered) return ReorderedWhy;
            return null;
        }
        // pure: start / end in 100 ns -> the pictures to keep. The first is the one on screen at `start` (the last at or before it, as the
        // trim window's picture shows); the end is the first picture at or after `end`.
        public static ExactPlan PlanExact(KeyFrameInfo k, long start, long end)
        {
            var p = new ExactPlan();
            long dur = k.Duration > 0 ? k.Duration : (k.Frames.Count > 0 ? k.Frames[k.Frames.Count - 1] + Tick : end);
            start = Math.Max(0, start); end = Math.Max(start + Tick, Math.Min(end, dur));
            p.First = k.Frames.Count > 0 ? k.Frames[0] : 0;
            foreach (var f in k.Frames) { if (f <= start + Tick / 2) p.First = f; else break; }
            p.End = dur;
            foreach (var f in k.Frames) if (f > p.First && f >= end - Tick / 2) { p.End = f; break; }
            p.Key = p.End;
            foreach (var key in k.Keys) if (key >= p.First) { if (key < p.End) p.Key = key; break; }
            return p;
        }
        // "Quick cut keeps 0:03.2 - 0:41.0 (37.8 s) exactly - only 0:03.2 - 0:04.0 is re-encoded (up to the next key frame)"
        public static string DescribeExact(ExactPlan p)
        {
            long a = p.First / Tick, b = p.End / Tick, k = p.Key / Tick;
            var span = Clips.Time(a, true) + "  –  " + Clips.Time(b, true) + "   ·   " + ((b - a) / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
            if (!p.Reencode) return "Quick cut keeps " + span + " exactly - it starts on a key frame, so every picture is copied as it is";
            if (p.Key >= p.End) return "Quick cut keeps " + span + " exactly - the whole part is re-encoded (there's no key frame inside it)";
            return "Quick cut keeps " + span + " exactly - only " + Clips.Time(a, true) + " – " + Clips.Time(k, true) + " is re-encoded (up to the next key frame), the rest is copied as it is";
        }

        // the cut itself; throws NotSupportedException (its message says why) when the two parts can't be joined - nothing is left behind
        public static long CopyExact(string src, string dst, ExactPlan plan, Func<bool> cancel, Action<double> progress)
        {
            if (SamePath(src, dst)) throw new InvalidOperationException("The original is never overwritten - pick another name.");
            if (!string.Equals(Path.GetExtension(dst), ".mp4", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("A quick cut is an .mp4 file.");
            string head = null; long span = Math.Max(1, plan.End - plan.First);
            // decoding and encoding a picture takes much longer than copying one: the head counts four times its share of the bar
            double headShare = plan.Reencode ? Math.Min(0.8, (Math.Min(plan.Key, plan.End) - plan.First) / (double)span * 4) : 0;
            try
            {
                if (plan.Reencode)
                {
                    head = Path.Combine(Paths.TestDir ?? Path.GetTempPath(), "hallow-cut-head-" + System.Diagnostics.Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".mp4");
                    EncodeHead(src, head, plan, cancel, progress == null ? (Action<double>)null : x => progress(x * headShare));
                    var a = HeaderOf(src); var b = HeaderOf(head);
                    if (a == null || b == null || !a.SequenceEqual(b))
                        throw new NotSupportedException("this video wasn't made by Windows' encoder with Hallow Capture's settings, so re-encoded pictures can't be joined to it");
                }
                return Join(src, head, dst, plan, cancel, progress, headShare);
            }
            catch { try { if (File.Exists(dst)) File.Delete(dst); } catch { } throw; }
            finally { try { if (head != null && File.Exists(head)) File.Delete(head); } catch { } }
        }
        // the pictures [First, min(Key, End)) decoded and encoded again into their own small MP4, times from 0
        static void EncodeHead(string src, string head, ExactPlan plan, Func<bool> cancel, Action<double> progress)
        {
            long stop = Math.Min(plan.Key, plan.End);
            using (var r = new Mp4Reader(src))
            {
                long firstMs = plan.First / Tick, stopMs = stop / Tick; int fps = (int)Math.Max(1, Math.Round(r.Fps));
                var buf = new byte[r.Width * r.Height * 4]; long ms; int n = 0;
                r.Seek(firstMs);
                using (var w = new Mp4Writer(head, r.Width, r.Height, fps))
                {
                    while (r.Next(buf, out ms))
                    {
                        if (cancel != null && cancel()) throw new OperationCanceledException();
                        if (ms < firstMs) continue;
                        if (ms >= stopMs) break;
                        w.Add(buf, ms - firstMs); n++;
                        if (progress != null) progress(Math.Min(1, (ms - firstMs) / (double)Math.Max(1, stopMs - firstMs)));
                    }
                    if (n == 0) throw new InvalidDataException("No pictures in that part.");
                    w.Finish(stopMs - firstMs);
                }
            }
        }
        public static Func<string, byte[]> HeaderOf = VideoHeader;   // tests can make the two parts look different
        static readonly Guid MF_MT_MPEG_SEQUENCE_HEADER = new Guid("3c036de7-3ad0-4c9e-9216-ee6d6ac21cb3");
        // the H.264 sequence header (SPS / PPS) of a file's video - two parts can only be joined when theirs are the same
        public static byte[] VideoHeader(string path)
        {
            MF.Check(MF.MFStartup(0x00020070, 0)); IMFSourceReader r = null;
            try
            {
                MF.Check(MF.MFCreateSourceReaderFromURL(path, null, out r));
                int vi, ai; Streams(r, out vi, out ai); if (vi < 0) return null;
                IMFMediaType t; if (r.GetNativeMediaType(vi, 0, out t) < 0 || t == null) return null;
                try
                {
                    int size; if (t.GetBlobSize(MF_MT_MPEG_SEQUENCE_HEADER, out size) < 0 || size <= 0) return null;
                    var mem = Marshal.AllocCoTaskMem(size);
                    try
                    {
                        int got; if (t.GetBlob(MF_MT_MPEG_SEQUENCE_HEADER, mem, size, out got) < 0) return null;
                        var b = new byte[Math.Min(got, size)]; Marshal.Copy(mem, b, 0, b.Length); return b;
                    }
                    finally { Marshal.FreeCoTaskMem(mem); }
                }
                finally { Marshal.ReleaseComObject(t); }
            }
            finally { if (r != null) Marshal.ReleaseComObject(r); MF.MFShutdown(); }
        }
        // a stream of compressed samples in time order, one looked at ahead
        class Feed : IDisposable
        {
            readonly IMFSourceReader r; readonly int stream; public IMFSample Next; public long Time; bool ended;
            public Feed(IMFSourceReader reader, int index) { r = reader; stream = index; }
            public bool Peek()
            {
                while (Next == null && !ended)
                {
                    int act, flags; long ts; IMFSample s;
                    MF.Check(r.ReadSample(stream, 0, out act, out flags, out ts, out s));
                    if (s != null) { Next = s; Time = ts; }
                    if ((flags & EndOfStream) != 0) ended = true;
                }
                return Next != null;
            }
            public void Drop() { if (Next != null) { Marshal.ReleaseComObject(Next); Next = null; } }
            public void Dispose() { Drop(); if (r != null) Marshal.ReleaseComObject(r); }
        }
        static IMFSourceReader Reader(string path, bool video, out int index, out int other)
        {
            IMFSourceReader r; MF.Check(MF.MFCreateSourceReaderFromURL(path, null, out r));
            int vi, ai; Streams(r, out vi, out ai); index = video ? vi : ai; other = video ? ai : vi;
            r.SetStreamSelection(AllStreams, false); if (index >= 0) MF.Check(r.SetStreamSelection(index, true));
            return r;
        }
        // the new file: the re-encoded head (if any), then the recording's own pictures from the key frame to the end, and its sound
        // from the first picture's time - merged in time order (the Sink Writer gets both streams side by side)
        static long Join(string src, string head, string dst, ExactPlan plan, Func<bool> cancel, Action<double> progress, double done0)
        {
            MF.Check(MF.MFStartup(0x00020070, 0));
            Feed hv = null, sv = null, sa = null; IMFSinkWriter w = null; IMFSourceReader typesFrom = null;
            try
            {
                int vi, ai; typesFrom = Reader(src, true, out vi, out ai); if (vi < 0) throw new InvalidDataException("The recording has no video.");
                MF.Check(MF.MFCreateSinkWriterFromURL(dst, IntPtr.Zero, null, out w));
                int wv = AddSame(typesFrom, w, vi), wa = ai >= 0 ? AddSame(typesFrom, w, ai) : -1;
                MF.Check(w.BeginWriting());
                int x, y;
                if (head != null) { var hr = Reader(head, true, out x, out y); hv = new Feed(hr, x); }
                if (plan.Key < plan.End) { var vr = Reader(src, true, out x, out y); MF.SeekTicks(vr, plan.Key); sv = new Feed(vr, x); }
                if (ai >= 0) { var ar = Reader(src, false, out x, out y); MF.SeekTicks(ar, Math.Max(0, plan.First - 20 * Tick)); sa = new Feed(ar, x); }
                long span = Math.Max(1, plan.End - plan.First), slack = 10 * Tick; int pictures = 0;
                for (int guard = 0; guard < 20000000; guard++)
                {
                    if (cancel != null && cancel()) throw new OperationCanceledException();
                    // the next picture: the head's first, then the recording's from the key frame (stopping at the end)
                    long vt = long.MaxValue; Feed vf = null;
                    if (hv != null && hv.Peek()) { vf = hv; vt = hv.Time; }
                    else if (sv != null)
                    {
                        while (sv.Peek() && sv.Time < plan.Key) sv.Drop();             // the seek can land a little early
                        if (sv.Peek() && sv.Time < plan.End) { vf = sv; vt = sv.Time - plan.First; }
                    }
                    long at = long.MaxValue;
                    if (sa != null)
                    {
                        while (sa.Peek() && sa.Time < plan.First - slack) sa.Drop();
                        if (sa.Peek() && sa.Time < plan.End) at = Math.Max(0, sa.Time - plan.First); else { sa.Dispose(); sa = null; }
                    }
                    if (vf == null && at == long.MaxValue) break;
                    if (vf != null && vt <= at)
                    {
                        Put(w, wv, vf.Next, vt); vf.Drop(); pictures++;
                        if (progress != null) progress(done0 + (1 - done0) * Math.Min(1, vt / (double)span));
                    }
                    else { Put(w, wa, sa.Next, at); sa.Drop(); }
                }
                if (pictures == 0) throw new InvalidDataException("Nothing to copy in that part.");
                MF.Check(w.DoFinalize());
            }
            finally
            {
                if (hv != null) hv.Dispose(); if (sv != null) sv.Dispose(); if (sa != null) sa.Dispose();
                if (w != null) Marshal.ReleaseComObject(w);
                if (typesFrom != null) Marshal.ReleaseComObject(typesFrom);
                MF.MFShutdown();
            }
            return new FileInfo(dst).Length;
        }

        static bool IsKey(IMFSample s) { int v; return s.GetUINT32(MFSampleExtension_CleanPoint, out v) >= 0 && v != 0; }
        static void Put(IMFSinkWriter w, int stream, IMFSample s, long time) { s.SetSampleTime(time); MF.Check(w.WriteSample(stream, s)); }
        static int AddSame(IMFSourceReader r, IMFSinkWriter w, int stream)
        {
            IMFMediaType t; MF.Check(r.GetNativeMediaType(stream, 0, out t));
            try { int i; MF.Check(w.AddStream(t, out i)); return i; }
            finally { Marshal.ReleaseComObject(t); }
        }
        // the first video and the first audio stream (-1 = none)
        static void Streams(IMFSourceReader r, out int video, out int audio)
        {
            video = audio = -1;
            for (int i = 0; i < 16; i++)
            {
                IMFMediaType t; if (r.GetNativeMediaType(i, 0, out t) < 0 || t == null) break;
                try
                {
                    Guid major; if (t.GetGUID(MF.MF_MT_MAJOR_TYPE, out major) < 0) continue;
                    if (major == MF.MFMediaType_Video && video < 0) video = i; else if (major == MF.MFMediaType_Audio && audio < 0) audio = i;
                }
                finally { Marshal.ReleaseComObject(t); }
            }
        }
        static long Duration(IMFSourceReader r)
        {
            var pv = Marshal.AllocCoTaskMem(32);
            try
            {
                for (int i = 0; i < 32; i++) Marshal.WriteByte(pv, i, 0);
                if (r.GetPresentationAttribute(MediaSource, MF_PD_DURATION, pv) >= 0 && Marshal.ReadInt16(pv) == 21) return Marshal.ReadInt64(pv, 8);   // VT_UI8
                return 0;
            }
            finally { Marshal.FreeCoTaskMem(pv); }
        }
    }
}
