// Hallow Capture - screen recordings of a region to MP4 or GIF: 30 s, 1 min (the default), 5 min or no limit (1.4), MP4 optionally
// with sound (system sound and / or the microphone - see Audio.cs; AAC by Media Foundation's own encoder).
//   MP4: Windows' own Media Foundation (Sink Writer -> H.264 in an .mp4), driven from .NET 4.8 through COM interop. If Media Foundation
//   or its H.264 encoder isn't there (Windows "N" editions without the Media Feature Pack), the recording falls back to GIF and says so.
//   GIF: our own encoder - a palette per frame (median cut over 15-bit colours), only the part that changed since the last frame is
//   written, real frame timing in the delays (hundredths of a second, no drift), loops forever.
//   Recorder: grabs the region on a background thread (GDI, with the mouse pointer drawn in), hands frames to the encoder thread; if
//   the encoder falls behind, frames are dropped (the previous one just stays longer). It stops by itself at its limit, and at once when a
//   full-screen game comes to the front (never records a game).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace HallowCapture
{
    public interface IFrameWriter : IDisposable
    {
        void Add(byte[] bgra, long ms);   // a frame (Bgra32, the writer's size) shown from ms on
        void Finish(long endMs);          // writes the end; endMs = when the recording stopped
    }

    // ================================================================ GIF
    public class GifWriter : IFrameWriter
    {
        readonly Stream s; readonly int w, h; readonly bool own;
        byte[] prev;                                   // the last frame written (source pixels)
        PendingFrame pending;                          // written once the next frame's time is known (for its delay)
        long writtenCs;                                // the time already covered by written delays, hundredths
        public int FramesWritten { get; private set; }
        class PendingFrame { public int X, Y, W, H; public byte[] Palette; public byte[] Indices; public long Ms; }

        public GifWriter(Stream output, int width, int height, bool ownsStream)
        {
            s = output; w = width; h = height; own = ownsStream;
            Put("GIF89a"); U16(w); U16(h); s.WriteByte(0); s.WriteByte(0); s.WriteByte(0);   // no global colour table
            s.WriteByte(0x21); s.WriteByte(0xFF); s.WriteByte(11); Put("NETSCAPE2.0"); s.WriteByte(3); s.WriteByte(1); U16(0); s.WriteByte(0);   // loop forever
        }
        void Put(string a) { foreach (var c in a) s.WriteByte((byte)c); }
        void U16(int v) { s.WriteByte((byte)(v & 0xFF)); s.WriteByte((byte)((v >> 8) & 0xFF)); }

        public void Add(byte[] px, long ms)
        {
            int x0 = 0, y0 = 0, x1 = w, y1 = h;
            if (prev != null)
            {
                // only the rectangle that changed
                x0 = w; y0 = h; x1 = 0; y1 = 0;
                for (int y = 0; y < h; y++)
                {
                    int row = y * w * 4, lo = -1, hi = -1;
                    for (int x = 0; x < w; x++) { int i = row + x * 4; if (px[i] != prev[i] || px[i + 1] != prev[i + 1] || px[i + 2] != prev[i + 2]) { lo = x; break; } }
                    if (lo < 0) continue;
                    for (int x = w - 1; x >= lo; x--) { int i = row + x * 4; if (px[i] != prev[i] || px[i + 1] != prev[i + 1] || px[i + 2] != prev[i + 2]) { hi = x; break; } }
                    if (lo < x0) x0 = lo; if (hi + 1 > x1) x1 = hi + 1; if (y < y0) y0 = y; y1 = y + 1;
                }
                if (x1 <= x0) return;   // nothing changed: the frame before just stays longer
            }
            Flush(ms);
            int rw = x1 - x0, rh = y1 - y0;
            byte[] pal; var idx = Quantize(px, w, x0, y0, rw, rh, out pal);
            pending = new PendingFrame { X = x0, Y = y0, W = rw, H = rh, Palette = pal, Indices = idx, Ms = ms };
            if (prev == null) prev = new byte[px.Length];
            Buffer.BlockCopy(px, 0, prev, 0, px.Length);
        }
        // writes the waiting frame, shown until untilMs
        void Flush(long untilMs)
        {
            if (pending == null) return;
            long endCs = Math.Max(writtenCs + 2, (untilMs + 5) / 10);   // at least 0.02 s (browsers slow shorter frames down)
            int delay = (int)Math.Min(65535, endCs - writtenCs); writtenCs += delay;
            var p = pending; pending = null;
            s.WriteByte(0x21); s.WriteByte(0xF9); s.WriteByte(4); s.WriteByte(0x04); U16(delay); s.WriteByte(0); s.WriteByte(0);   // disposal 1: keep
            s.WriteByte(0x2C); U16(p.X); U16(p.Y); U16(p.W); U16(p.H); s.WriteByte(0x87);                                            // local table, 256 colours
            s.Write(p.Palette, 0, 768);
            Lzw.Write(s, p.Indices, 8);
            FramesWritten++;
        }
        public void Finish(long endMs)
        {
            if (pending != null) Flush(Math.Max(endMs, pending.Ms + 100));
            s.WriteByte(0x3B); s.Flush();
        }
        public void Dispose() { if (own) s.Dispose(); }

        // median cut over 15-bit colours: palette (256 x RGB) and an index per pixel of the rectangle
        public static byte[] Quantize(byte[] px, int stride, int rx, int ry, int rw, int rh, out byte[] palette)
        {
            var count = new int[32768]; var sr = new long[32768]; var sg = new long[32768]; var sb = new long[32768];
            for (int y = ry; y < ry + rh; y++)
                for (int x = rx; x < rx + rw; x++)
                {
                    int i = (y * stride + x) * 4; int k = ((px[i + 2] >> 3) << 10) | ((px[i + 1] >> 3) << 5) | (px[i] >> 3);
                    count[k]++; sr[k] += px[i + 2]; sg[k] += px[i + 1]; sb[k] += px[i];
                }
            var bins = new List<int>(); for (int k = 0; k < 32768; k++) if (count[k] > 0) bins.Add(k);
            var boxes = new List<List<int>> { bins };
            while (boxes.Count < 256)
            {
                // split the box with the most pixels times its widest colour range
                int bi = -1; long bestScore = 0; int axis = 0;
                for (int b = 0; b < boxes.Count; b++)
                {
                    var bx = boxes[b]; if (bx.Count < 2) continue;
                    int[] lo = { 31, 31, 31 }, hi = { 0, 0, 0 }; long n = 0;
                    foreach (var k in bx) { int[] c = { k >> 10, (k >> 5) & 31, k & 31 }; for (int a = 0; a < 3; a++) { if (c[a] < lo[a]) lo[a] = c[a]; if (c[a] > hi[a]) hi[a] = c[a]; } n += count[k]; }
                    int ax = 0, range = -1; for (int a = 0; a < 3; a++) if (hi[a] - lo[a] > range) { range = hi[a] - lo[a]; ax = a; }
                    long score = (range + 1) * (long)Math.Max(1, Math.Sqrt(n) * 16);
                    if (range > 0 && score > bestScore) { bestScore = score; bi = b; axis = ax; }
                }
                if (bi < 0) break;
                var box = boxes[bi]; int shift = axis == 0 ? 10 : axis == 1 ? 5 : 0;
                box.Sort((p, q) => ((p >> shift) & 31).CompareTo((q >> shift) & 31));
                long total = box.Sum(k => (long)count[k]), acc = 0; int cut = 1;
                for (int j = 0; j < box.Count - 1; j++) { acc += count[box[j]]; if (acc * 2 >= total) { cut = j + 1; break; } cut = j + 1; }
                boxes[bi] = box.GetRange(0, cut); boxes.Add(box.GetRange(cut, box.Count - cut));
            }
            palette = new byte[768]; var map = new short[32768];
            for (int b = 0; b < boxes.Count; b++)
            {
                long n = 0, r = 0, g = 0, bl = 0; foreach (var k in boxes[b]) { n += count[k]; r += sr[k]; g += sg[k]; bl += sb[k]; map[k] = (short)b; }
                if (n > 0) { palette[b * 3] = (byte)(r / n); palette[b * 3 + 1] = (byte)(g / n); palette[b * 3 + 2] = (byte)(bl / n); }
            }
            var idx = new byte[rw * rh]; int o = 0;
            for (int y = ry; y < ry + rh; y++)
                for (int x = rx; x < rx + rw; x++) { int i = (y * stride + x) * 4; idx[o++] = (byte)map[((px[i + 2] >> 3) << 10) | ((px[i + 1] >> 3) << 5) | (px[i] >> 3)]; }
            return idx;
        }
    }

    // GIF's LZW (variable code size up to 12 bits, a clear code when the table is full), in 255-byte sub-blocks
    public static class Lzw
    {
        public static void Write(Stream s, byte[] data, int minCodeSize)
        {
            s.WriteByte((byte)minCodeSize);
            int clear = 1 << minCodeSize, eoi = clear + 1, next = eoi + 1, size = minCodeSize + 1;
            var table = new int[1 << 20]; var gen = new int[1 << 20]; int g = 1;
            var block = new byte[256]; int blen = 0; int bits = 0, nbits = 0;
            Action<int> emit = code =>
            {
                bits |= code << nbits; nbits += size;
                while (nbits >= 8) { block[++blen] = (byte)(bits & 0xFF); bits >>= 8; nbits -= 8; if (blen == 255) { block[0] = 255; s.Write(block, 0, 256); blen = 0; } }
            };
            emit(clear);
            if (data.Length == 0) { emit(eoi); }
            else
            {
                int prefix = data[0];
                for (int i = 1; i < data.Length; i++)
                {
                    int c = data[i], key = (prefix << 8) | c;
                    if (gen[key] == g) { prefix = table[key]; continue; }
                    emit(prefix);
                    if (next < 4096) { table[key] = next; gen[key] = g; if (next == (1 << size) && size < 12) size++; next++; }
                    else { emit(clear); g++; next = eoi + 1; size = minCodeSize + 1; }
                    prefix = c;
                }
                emit(prefix); emit(eoi);
            }
            if (nbits > 0) { block[++blen] = (byte)(bits & 0xFF); if (blen == 255) { block[0] = 255; s.Write(block, 0, 256); blen = 0; } }
            if (blen > 0) { block[0] = (byte)blen; s.Write(block, 0, blen + 1); }
            s.WriteByte(0);
        }
    }

    // ================================================================ MP4 through Media Foundation (Sink Writer, H.264)
    public class Mp4Writer : IFrameWriter
    {
        readonly int w, h, fps; IMFSinkWriter writer; int stream; bool started, finished;
        public int FramesWritten { get; private set; }
        // 1.4: an optional AAC sound track - 16-bit PCM in (AudioRate, AudioChannels); written from the audio thread, so every call
        // into the Sink Writer holds `gate`
        int audioStream = -1; public readonly int AudioRate, AudioChannels; public long AudioFrames { get; private set; }
        readonly object gate = new object();
        public bool HasAudio { get { return audioStream >= 0; } }
        public Mp4Writer(string path, int width, int height, int framesPerSecond) : this(path, width, height, framesPerSecond, 0) { }
        public Mp4Writer(string path, int width, int height, int framesPerSecond, int bitrate) : this(path, width, height, framesPerSecond, bitrate, 0, 0) { }
        // bitrate 0 = picked from the size (recordings); "Copy for Discord" asks for a bitrate that fits its size limit.
        // audioRate 0 = no sound; else 44100 or 48000 Hz, 1 or 2 channels (what Windows' AAC encoder takes)
        public Mp4Writer(string path, int width, int height, int framesPerSecond, int bitrate, int audioRate, int audioChannels)
        {
            AudioRate = audioRate; AudioChannels = audioChannels;
            w = width; h = height; fps = framesPerSecond;
            if ((w & 1) != 0 || (h & 1) != 0) throw new ArgumentException("MP4 needs an even width and height");
            MF.Check(MF.MFStartup(0x00020070, 0)); started = true;
            MF.Check(MF.MFCreateSinkWriterFromURL(path, IntPtr.Zero, null, out writer));   // Windows' software H.264 encoder: the same on every PC
            IMFMediaType o; MF.Check(MF.MFCreateMediaType(out o));
            try
            {
                o.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Video); o.SetGUID(MF.MF_MT_SUBTYPE, MF.MFVideoFormat_H264);
                o.SetUINT32(MF.MF_MT_AVG_BITRATE, bitrate > 0 ? bitrate : (int)Math.Min(16000000, Math.Max(1500000, (long)w * h * fps / 8)));
                o.SetUINT32(MF.MF_MT_INTERLACE_MODE, 2); o.SetUINT64(MF.MF_MT_FRAME_SIZE, Pack(w, h)); o.SetUINT64(MF.MF_MT_FRAME_RATE, Pack(fps, 1)); o.SetUINT64(MF.MF_MT_PIXEL_ASPECT_RATIO, Pack(1, 1));
                MF.Check(writer.AddStream(o, out stream));
            }
            finally { Marshal.ReleaseComObject(o); }
            IMFMediaType i; MF.Check(MF.MFCreateMediaType(out i));
            try
            {
                i.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Video); i.SetGUID(MF.MF_MT_SUBTYPE, MF.MFVideoFormat_RGB32);
                i.SetUINT32(MF.MF_MT_INTERLACE_MODE, 2); i.SetUINT64(MF.MF_MT_FRAME_SIZE, Pack(w, h)); i.SetUINT64(MF.MF_MT_FRAME_RATE, Pack(fps, 1)); i.SetUINT64(MF.MF_MT_PIXEL_ASPECT_RATIO, Pack(1, 1));
                i.SetUINT32(MF.MF_MT_DEFAULT_STRIDE, w * 4);   // top-down rows, like our frames
                // 1.4: a key frame every 2 seconds, so trimming and the trim window's pictures can jump into long recordings quickly
                IMFAttributes enc; MF.Check(MF.MFCreateAttributes(out enc, 1));
                try { enc.SetUINT32(MF.CODECAPI_AVEncMPVGOPSize, Math.Max(1, fps * 2)); MF.Check(writer.SetInputMediaType(stream, i, enc)); }
                finally { Marshal.ReleaseComObject(enc); }
            }
            finally { Marshal.ReleaseComObject(i); }
            if (audioRate > 0) AddAudioStream();
            MF.Check(writer.BeginWriting());
        }
        void AddAudioStream()
        {
            IMFMediaType o; MF.Check(MF.MFCreateMediaType(out o));
            try
            {
                o.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Audio); o.SetGUID(MF.MF_MT_SUBTYPE, MF.MFAudioFormat_AAC);
                o.SetUINT32(MF.MF_MT_AUDIO_BITS_PER_SAMPLE, 16); o.SetUINT32(MF.MF_MT_AUDIO_SAMPLES_PER_SECOND, AudioRate); o.SetUINT32(MF.MF_MT_AUDIO_NUM_CHANNELS, AudioChannels);
                o.SetUINT32(MF.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, AudioChannels > 1 ? 20000 : 12000);   // 160 / 96 kbit/s
                MF.Check(writer.AddStream(o, out audioStream));
            }
            finally { Marshal.ReleaseComObject(o); }
            IMFMediaType i; MF.Check(MF.MFCreateMediaType(out i));
            try
            {
                i.SetGUID(MF.MF_MT_MAJOR_TYPE, MF.MFMediaType_Audio); i.SetGUID(MF.MF_MT_SUBTYPE, MF.MFAudioFormat_PCM);
                i.SetUINT32(MF.MF_MT_AUDIO_BITS_PER_SAMPLE, 16); i.SetUINT32(MF.MF_MT_AUDIO_SAMPLES_PER_SECOND, AudioRate); i.SetUINT32(MF.MF_MT_AUDIO_NUM_CHANNELS, AudioChannels);
                i.SetUINT32(MF.MF_MT_AUDIO_BLOCK_ALIGNMENT, AudioChannels * 2); i.SetUINT32(MF.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, AudioRate * AudioChannels * 2);
                MF.Check(writer.SetInputMediaType(audioStream, i, null));
            }
            finally { Marshal.ReleaseComObject(i); }
        }
        // the next `frames` of sound (interleaved 16-bit), right after the ones already written
        public void AddAudio(short[] pcm, int frames)
        {
            if (audioStream < 0 || frames <= 0) return;
            lock (gate)
            {
                if (finished) return;
                int bytes = frames * AudioChannels * 2;
                IMFMediaBuffer buf; MF.Check(MF.MFCreateMemoryBuffer(bytes, out buf));
                IMFSample smp = null;
                try
                {
                    IntPtr p; int max, cur; MF.Check(buf.Lock(out p, out max, out cur));
                    try { Marshal.Copy(pcm, 0, p, frames * AudioChannels); } finally { buf.Unlock(); }
                    buf.SetCurrentLength(bytes);
                    MF.Check(MF.MFCreateSample(out smp));
                    smp.AddBuffer(buf); smp.SetSampleTime(AudioFrames * 10000000L / AudioRate); smp.SetSampleDuration(frames * 10000000L / AudioRate);
                    MF.Check(writer.WriteSample(audioStream, smp));
                    AudioFrames += frames;
                }
                finally { if (smp != null) Marshal.ReleaseComObject(smp); Marshal.ReleaseComObject(buf); }
            }
        }
        static long Pack(int hi, int lo) { return ((long)hi << 32) | (uint)lo; }
        long lastTicks = -1;
        public void Add(byte[] px, long ms) { lock (gate) AddFrame(px, ms); }
        void AddFrame(byte[] px, long ms)
        {
            long t = ms * 10000; if (t <= lastTicks) t = lastTicks + 1; lastTicks = t;
            IMFMediaBuffer buf; MF.Check(MF.MFCreateMemoryBuffer(w * h * 4, out buf));
            IMFSample smp = null;
            try
            {
                IntPtr p; int max, cur; MF.Check(buf.Lock(out p, out max, out cur));
                try { Marshal.Copy(px, 0, p, w * h * 4); } finally { buf.Unlock(); }
                buf.SetCurrentLength(w * h * 4);
                MF.Check(MF.MFCreateSample(out smp));
                smp.AddBuffer(buf); smp.SetSampleTime(t); smp.SetSampleDuration(10000000L / fps);
                MF.Check(writer.WriteSample(stream, smp));
                FramesWritten++;
            }
            finally { if (smp != null) Marshal.ReleaseComObject(smp); Marshal.ReleaseComObject(buf); }
        }
        public void Finish(long endMs)
        {
            // the sound track runs to the end too (silence where nothing was written - e.g. a quiet PC, or sound that failed)
            if (audioStream >= 0)
            {
                long want = endMs * AudioRate / 1000;
                while (AudioFrames < want) { int n = (int)Math.Min(AudioRate, want - AudioFrames); AddAudio(new short[n * AudioChannels], n); }
            }
            lock (gate)
            {
                if (finished) return; finished = true;
                if (writer != null) { MF.Check(writer.DoFinalize()); }
            }
        }
        public void Dispose()
        {
            if (writer != null) { try { Marshal.ReleaseComObject(writer); } catch { } writer = null; }
            if (started) { started = false; try { MF.MFShutdown(); } catch { } }
        }
    }

    // ---- Media Foundation interop (only the parts the Sink Writer and the tests' Source Reader need; unused slots are placeholders)
    public static class MF
    {
        public static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MF_MT_AVG_BITRATE = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        public static readonly Guid MF_MT_INTERLACE_MODE = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        public static readonly Guid MF_MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid MF_MT_FRAME_RATE = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        public static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        public static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public static readonly Guid MFMediaType_Video = new Guid("73646976-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFVideoFormat_H264 = new Guid("34363248-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFVideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00AA00389B71");
        public static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        public static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");

        [DllImport("mfplat.dll")] public static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] public static extern int MFShutdown();
        [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out IMFAttributes a, int size);
        [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IMFMediaType t);
        [DllImport("mfplat.dll")] public static extern int MFCreateSample(out IMFSample s);
        [DllImport("mfplat.dll")] public static extern int MFCreateMemoryBuffer(int max, out IMFMediaBuffer b);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] public static extern int MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IMFAttributes attrs, out IMFSinkWriter w);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] public static extern int MFCreateSourceReaderFromURL(string url, IMFAttributes attrs, out IMFSourceReader r);
        public static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        // ---- 1.4: sound (AAC in the MP4, PCM in and out) and seeking for trim
        public static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFAudioFormat_AAC = new Guid("00001610-0000-0010-8000-00AA00389B71");
        public static readonly Guid MFAudioFormat_PCM = new Guid("00000001-0000-0010-8000-00AA00389B71");
        public static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        public static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        public static readonly Guid MF_MT_AUDIO_BLOCK_ALIGNMENT = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        public static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        public static readonly Guid CODECAPI_AVEncMPVGOPSize = new Guid("95f31b26-95a4-41aa-9303-246a7fc6eef1");
        public const int FirstVideo = -4, FirstAudio = -3;   // MF_SOURCE_READER_FIRST_VIDEO_STREAM / _AUDIO_STREAM
        public static void Seek(IMFSourceReader r, long ms) { SeekTicks(r, Math.Max(0, ms) * 10000); }
        // 1.5: to the exact 100 ns time (quick cut seeks onto a key frame, which a millisecond rounded down would miss)
        public static void SeekTicks(IMFSourceReader r, long ticks)
        {
            var pv = Marshal.AllocCoTaskMem(24);
            try
            {
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0);
                Marshal.WriteInt16(pv, 0, 20); Marshal.WriteInt64(pv, 8, Math.Max(0, ticks));   // VT_I8, 100 ns units
                Check(r.SetCurrentPosition(Guid.Empty, pv));
            }
            finally { Marshal.FreeCoTaskMem(pv); }
        }

        // can this PC write MP4? (Media Foundation and an H.264 encoder) - tried once with a tiny file in the temp folder
        static bool? available;
        public static bool Mp4Available(string tempDir)
        {
            if (available.HasValue) return available.Value;
            string f = null;
            try
            {
                Directory.CreateDirectory(tempDir);
                f = Path.Combine(tempDir, "hallow-mp4-probe-" + Process.GetCurrentProcess().Id + ".mp4");
                using (var m = new Mp4Writer(f, 64, 64, 30)) { m.Add(new byte[64 * 64 * 4], 0); m.Finish(33); }
                available = File.Exists(f) && new FileInfo(f).Length > 0;
            }
            catch { available = false; }
            finally { try { if (f != null && File.Exists(f)) File.Delete(f); } catch { } }
            return available.Value;
        }
    }

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFAttributes
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare();
        [PreserveSig] int GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int v);
        [PreserveSig] int GetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out long v);
        void GetDouble();
        [PreserveSig] int GetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out Guid v);
        void GetStringLength(); void GetString(); void GetAllocatedString(); [PreserveSig] int GetBlobSize([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int size); [PreserveSig] int GetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, IntPtr buf, int bufSize, out int size); void GetAllocatedBlob(); void GetUnknown(); void SetItem(); void DeleteItem(); void DeleteAllItems();
        void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int v);
        void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long v);
        void SetDouble();
        void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid v);
        void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
    }
    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaType : IMFAttributes
    {
        new void GetItem(); new void GetItemType(); new void CompareItem(); new void Compare();
        [PreserveSig] new int GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int v);
        [PreserveSig] new int GetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out long v);
        new void GetDouble();
        [PreserveSig] new int GetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out Guid v);
        new void GetStringLength(); new void GetString(); new void GetAllocatedString(); [PreserveSig] new int GetBlobSize([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int size); [PreserveSig] new int GetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, IntPtr buf, int bufSize, out int size); new void GetAllocatedBlob(); new void GetUnknown(); new void SetItem(); new void DeleteItem(); new void DeleteAllItems();
        new void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int v);
        new void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long v);
        new void SetDouble();
        new void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid v);
        new void SetString(); new void SetBlob(); new void SetUnknown(); new void LockStore(); new void UnlockStore(); new void GetCount(); new void GetItemByIndex(); new void CopyAllItems();
        void GetMajorType(); void IsCompressedFormat(); void IsEqual(); void GetRepresentation(); void FreeRepresentation();
    }
    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSample : IMFAttributes
    {
        new void GetItem(); new void GetItemType(); new void CompareItem(); new void Compare();
        [PreserveSig] new int GetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int v);
        [PreserveSig] new int GetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out long v);
        new void GetDouble();
        [PreserveSig] new int GetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out Guid v);
        new void GetStringLength(); new void GetString(); new void GetAllocatedString(); [PreserveSig] new int GetBlobSize([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out int size); [PreserveSig] new int GetBlob([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, IntPtr buf, int bufSize, out int size); new void GetAllocatedBlob(); new void GetUnknown(); new void SetItem(); new void DeleteItem(); new void DeleteAllItems();
        new void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int v);
        new void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long v);
        new void SetDouble();
        new void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid v);
        new void SetString(); new void SetBlob(); new void SetUnknown(); new void LockStore(); new void UnlockStore(); new void GetCount(); new void GetItemByIndex(); new void CopyAllItems();
        void GetSampleFlags(); void SetSampleFlags();
        void GetSampleTime(out long t);
        void SetSampleTime(long t);
        void GetSampleDuration(out long d);
        void SetSampleDuration(long d);
        void GetBufferCount(out int n);
        void GetBufferByIndex(int i, out IMFMediaBuffer b);
        void ConvertToContiguousBuffer(out IMFMediaBuffer b);
        void AddBuffer(IMFMediaBuffer b);
        void RemoveBufferByIndex(); void RemoveAllBuffers(); void GetTotalLength(); void CopyToBuffer();
    }
    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr p, out int max, out int cur);
        void Unlock();
        void GetCurrentLength(out int n);
        void SetCurrentLength(int n);
        void GetMaxLength(out int n);
    }
    [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSinkWriter
    {
        [PreserveSig] int AddStream(IMFMediaType t, out int index);
        [PreserveSig] int SetInputMediaType(int index, IMFMediaType t, IMFAttributes encodingParams);
        [PreserveSig] int BeginWriting();
        [PreserveSig] int WriteSample(int index, IMFSample s);
        void SendStreamTick(); void PlaceMarker(); void NotifyEndOfSegment(); void Flush();
        [PreserveSig] int DoFinalize();   // IMFSinkWriter::Finalize
        void GetServiceForStream(); void GetStatistics();
    }
    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSourceReader
    {
        void GetStreamSelection();
        [PreserveSig] int SetStreamSelection(int stream, bool selected);
        [PreserveSig] int GetNativeMediaType(int stream, int typeIndex, out IMFMediaType t);   // 1.5: quick cut (the compressed types)
        [PreserveSig] int GetCurrentMediaType(int stream, out IMFMediaType t);
        [PreserveSig] int SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaType t);
        [PreserveSig] int SetCurrentPosition([In, MarshalAs(UnmanagedType.LPStruct)] Guid timeFormat, IntPtr propVariant);   // 1.4: trim
        [PreserveSig] int ReadSample(int stream, int flags, out int actual, out int streamFlags, out long timestamp, out IMFSample sample);
        void Flush(); void GetServiceForStream();
        [PreserveSig] int GetPresentationAttribute(int stream, [In, MarshalAs(UnmanagedType.LPStruct)] Guid key, IntPtr propVariant);
    }

    // ================================================================ grabbing a region fast (GDI, a DIB section kept for the whole recording)
    public class RegionGrabber : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public Native.POINT pt; }
        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        readonly PxRect r; readonly IntPtr screen, mem, dib, old, bits;
        public bool DrawCursor = true;
        public RegionGrabber(PxRect region)
        {
            r = region; screen = Native.GetDC(IntPtr.Zero); mem = Native.CreateCompatibleDC(screen);
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER)), biWidth = r.W, biHeight = -r.H, biPlanes = 1, biBitCount = 32 };
            IntPtr b; dib = CreateDIBSection(mem, ref bi, 0, out b, IntPtr.Zero, 0); bits = b;
            if (dib == IntPtr.Zero) throw new InvalidOperationException("Couldn't make a picture buffer");
            old = Native.SelectObject(mem, dib);
        }
        public void Grab(byte[] into)
        {
            Native.BitBlt(mem, 0, 0, r.W, r.H, screen, r.X, r.Y, 0x00CC0020);
            if (DrawCursor)
            {
                var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
                if (GetCursorInfo(ref ci) && (ci.flags & 1) != 0 && r.Contains(ci.pt.X, ci.pt.Y))
                {
                    ICONINFO ii; int hx = 0, hy = 0;
                    if (GetIconInfo(ci.hCursor, out ii)) { hx = ii.xHotspot; hy = ii.yHotspot; if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask); if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor); }
                    DrawIconEx(mem, ci.pt.X - r.X - hx, ci.pt.Y - r.Y - hy, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3);
                }
            }
            Marshal.Copy(bits, into, 0, r.W * r.H * 4);
            for (int i = 3; i < into.Length; i += 4) into[i] = 255;
        }
        public void Dispose() { Native.SelectObject(mem, old); Native.DeleteObject(dib); Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen); }
    }

    // ================================================================ the recording loop
    public class Recorder
    {
        public const int MaxSeconds = 60;
        readonly int w, h, fps; readonly Action<byte[]> grab; readonly Func<IFrameWriter> makeWriter; IFrameWriter writer;
        readonly BlockingCollection<Tuple<byte[], long>> queue = new BlockingCollection<Tuple<byte[], long>>(6);
        readonly ConcurrentBag<byte[]> pool = new ConcurrentBag<byte[]>();
        volatile bool stop; public volatile string StopReason;
        public Func<bool> GameInFront = () => false;
        public int MaxMs = MaxSeconds * 1000;
        public int Dropped, Grabbed;
        public long ElapsedMs { get { return sw.ElapsedMilliseconds; } }
        readonly Stopwatch sw = new Stopwatch();
        Thread capT, encT; public string Error;
        public event Action<Recorder> Finished;   // on the encoder thread

        // the writer is made on the encoder thread (an MTA thread: Media Foundation's objects then stay on it, never marshalled to the UI)
        public Recorder(int width, int height, int framesPerSecond, Action<byte[]> grabInto, Func<IFrameWriter> output)
        { w = width; h = height; fps = framesPerSecond; grab = grabInto; makeWriter = output; }

        public void Start()
        {
            sw.Start();
            encT = new Thread(Encode) { IsBackground = true, Name = "record-encode" }; encT.SetApartmentState(ApartmentState.MTA); encT.Start();
            capT = new Thread(CaptureLoop) { IsBackground = true, Name = "record-capture" }; capT.Start();
        }
        public void Stop(string reason) { if (StopReason == null) StopReason = reason; stop = true; }
        public bool Running { get { return encT != null && encT.IsAlive; } }
        public bool Wait(int ms) { return encT == null || encT.Join(ms); }

        void CaptureLoop()
        {
            double interval = 1000.0 / fps; long n = 0; long lastGameCheck = -1000;
            try
            {
                while (!stop)
                {
                    long now = sw.ElapsedMilliseconds;
                    if (now >= MaxMs) { Stop(MaxMs < 1000 ? "the time limit" : "the " + CaptureSettings.LimitText(MaxMs / 1000) + " limit"); break; }
                    if (now - lastGameCheck >= 1000) { lastGameCheck = now; if (GameInFront()) { Stop("a full-screen game came to the front"); break; } }
                    byte[] f; if (!pool.TryTake(out f)) f = new byte[w * h * 4];
                    grab(f); Grabbed++;
                    if (!queue.TryAdd(Tuple.Create(f, now))) { Dropped++; pool.Add(f); }
                    n++;
                    long due = (long)(n * interval), wait = due - sw.ElapsedMilliseconds;
                    if (wait > 0) Thread.Sleep((int)wait); else if (wait < -interval * 3) n = (long)(sw.ElapsedMilliseconds / interval);   // far behind: skip ahead
                }
            }
            catch (Exception e) { Error = "Recording stopped: " + e.Message; stop = true; }
            finally { queue.CompleteAdding(); }
        }
        void Encode()
        {
            try
            {
                try { writer = makeWriter(); } catch (Exception e) { Error = "Couldn't start the recording file: " + e.Message; stop = true; }
                // 1.4: the sound starts with the file (only an MP4 writer that has a sound track takes it)
                var mp4 = writer as Mp4Writer;
                if (Audio != null)
                {
                    if (Error == null && mp4 != null && mp4.HasAudio && Audio.Count > 0) Audio.Begin(() => sw.ElapsedMilliseconds, (pcm, n) => mp4.AddAudio(pcm, n));
                    else { Audio.Dispose(); Audio = null; }
                }
                foreach (var t in queue.GetConsumingEnumerable()) { if (Error == null) { try { writer.Add(t.Item1, t.Item2); } catch (Exception e) { Error = "Couldn't write the recording: " + e.Message; stop = true; } } pool.Add(t.Item1); }
                if (capT != null) capT.Join(2000);
                long end = sw.ElapsedMilliseconds;
                if (Audio != null) Audio.End(end);
                if (Error == null) writer.Finish(end);
            }
            catch (Exception e) { if (Error == null) Error = "Couldn't finish the recording: " + e.Message; }
            finally { sw.Stop(); if (Audio != null) Audio.Dispose(); try { if (writer != null) writer.Dispose(); } catch { } var f = Finished; if (f != null) f(this); }
        }
        public AudioCapture Audio;   // 1.4: system sound / microphone (MP4 only), already opened; null = no sound

        // the size to record: even (H.264 needs it) and at most 3840 x 2160 (bigger regions are halved)
        public static void FrameSize(PxRect r, out int w, out int h, out int scale)
        {
            scale = 1; w = r.W; h = r.H;
            while (w / scale > 3840 || h / scale > 2160) scale++;
            w = (w / scale) & ~1; h = (h / scale) & ~1;
        }
        // box-downscale a frame by an integer factor
        public static void Downscale(byte[] src, int sw, int sh, byte[] dst, int dw, int dh, int k)
        {
            for (int y = 0; y < dh; y++)
                for (int x = 0; x < dw; x++)
                {
                    int b = 0, g = 0, r = 0, n = 0;
                    for (int j = 0; j < k; j++) for (int i = 0; i < k; i++) { int sx = x * k + i, sy = y * k + j; if (sx >= sw || sy >= sh) continue; int o = (sy * sw + sx) * 4; b += src[o]; g += src[o + 1]; r += src[o + 2]; n++; }
                    int d = (y * dw + x) * 4; dst[d] = (byte)(b / n); dst[d + 1] = (byte)(g / n); dst[d + 2] = (byte)(r / n); dst[d + 3] = 255;
                }
        }
    }
}
