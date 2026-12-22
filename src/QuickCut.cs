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
using System.Runtime.InteropServices;

namespace HallowCapture
{
    // where the key frames are (100 ns units, in order) and how long the recording is
    public class KeyFrameInfo
    {
        public List<long> Keys = new List<long>();
        public long Duration;
        public bool Sound;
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
                    try { if (IsKey(s)) info.Keys.Add(ts); }
                    finally { Marshal.ReleaseComObject(s); }
                    if ((flags & EndOfStream) != 0) break;
                }
            }
            finally { if (r != null) Marshal.ReleaseComObject(r); MF.MFShutdown(); }
            info.Keys.Sort();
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
