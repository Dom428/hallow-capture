// Hallow Capture 1.4 - sound for MP4 recordings (off by default; GIF never has sound): what the PC plays (WASAPI loopback on the
// default speakers) and / or the default microphone, both through Windows' own Core Audio API from .NET 4.8 with COM interop -
// nothing to install. Each source is read in shared mode (Windows converts it to 48 kHz stereo float when it can, else our own
// converter and linear resampler do), the two are mixed to 16-bit PCM and handed to the MP4 writer, which encodes AAC with Media
// Foundation's own encoder. Loopback delivers nothing while the PC is silent, so every source is padded with silence to keep pace
// with the clock (at most ~0.1 s behind); the mix is aligned with the video's clock from the first frame.
// Tests never open a device: a made-up tone source stands in (IAudioSource), and the mixer / converter are pure functions.
// 1.5: the speakers and microphone can be picked (IMMDeviceEnumerator lists the active ones); the pick is remembered by the device's
// id and a device that's gone falls back to the default. Tests and --snap never ask Windows for the list (AudioDevices.Lister).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace HallowCapture
{
    // a source of 48 kHz stereo float frames, read every few milliseconds on the audio thread
    public interface IAudioSource : IDisposable
    {
        string Name { get; }
        void Open();                    // throws when the device isn't there
        void Start();
        float[] Read(out int frames);   // what arrived since the last call (interleaved L R), or null
    }

    // 1.6: a source that follows Windows' sound devices while recording - a new default device (headphones plugged in, a switch in
    // Windows' sound settings) or a picked device that's unplugged: it moves to Windows' default and the recording goes on
    public interface IDeviceFollower
    {
        string Watch();                // asked about twice a second: null = nothing changed, else the device it moved to (opened and started)
        string Recover(Exception why); // reading failed (the device went away): open Windows' default instead; its name - throws when there's none
    }

    // ================================================================ mixing (pure: tested without any device)
    public class AudioMix
    {
        public const int Rate = 48000, Channels = 2;
        readonly List<float>[] q; readonly long[] delivered;
        public AudioMix(int sources) { q = new List<float>[sources]; delivered = new long[sources]; for (int i = 0; i < sources; i++) q[i] = new List<float>(); }
        public int Sources { get { return q.Length; } }
        public long Delivered(int src) { return delivered[src]; }
        public int Queued(int src) { return q[src].Count / 2; }
        public void Push(int src, float[] stereo, int frames)
        {
            if (stereo == null || frames <= 0) return;
            var l = q[src]; int n = Math.Min(frames * 2, stereo.Length);
            for (int i = 0; i < n; i++) l.Add(stereo[i]);
            delivered[src] += n / 2;
        }
        // silence until this source has delivered `total` frames (loopback is quiet while nothing plays)
        public void PadTo(int src, long total)
        {
            long missing = total - delivered[src]; if (missing <= 0) return;
            var l = q[src]; for (long i = 0; i < missing * 2; i++) l.Add(0f);
            delivered[src] = total;
        }
        // the frames every source has: summed, clipped, 16-bit interleaved
        public short[] Take(out int frames)
        {
            int n = int.MaxValue; foreach (var l in q) n = Math.Min(n, l.Count / 2);
            if (n == int.MaxValue || n <= 0) { frames = 0; return null; }
            frames = n; var o = new short[n * 2];
            for (int i = 0; i < n * 2; i++)
            {
                double s = 0; foreach (var l in q) s += l[i];
                if (s > 1) s = 1; else if (s < -1) s = -1;
                o[i] = (short)Math.Round(s * 32767);
            }
            foreach (var l in q) l.RemoveRange(0, n * 2);
            return o;
        }
    }

    // ================================================================ format conversion (pure)
    public class AudioFormat
    {
        public int Rate, Channels, Bits, BlockAlign; public bool Float;
        public override string ToString() { return Rate + " Hz, " + Channels + " ch, " + Bits + "-bit " + (Float ? "float" : "PCM"); }
        static readonly Guid FloatSub = new Guid("00000003-0000-0010-8000-00aa00389b71"), PcmSub = new Guid("00000001-0000-0010-8000-00aa00389b71");
        // WAVEFORMATEX / WAVEFORMATEXTENSIBLE in memory
        public static AudioFormat Read(IntPtr p)
        {
            var f = new AudioFormat();
            int tag = (ushort)Marshal.ReadInt16(p, 0); f.Channels = Marshal.ReadInt16(p, 2); f.Rate = Marshal.ReadInt32(p, 4);
            f.BlockAlign = Marshal.ReadInt16(p, 12); f.Bits = Marshal.ReadInt16(p, 14); int cb = Marshal.ReadInt16(p, 16);
            if (tag == 3) f.Float = true;
            else if (tag == 0xFFFE && cb >= 22) { var b = new byte[16]; Marshal.Copy(p + 24, b, 0, 16); var sub = new Guid(b); f.Float = sub == FloatSub; if (!f.Float && sub != PcmSub) throw new NotSupportedException("Unknown audio format"); }
            else if (tag != 1) throw new NotSupportedException("Unknown audio format " + tag);
            return f;
        }
        // 48 kHz stereo float - what we ask Windows to convert to
        public static IntPtr Make48kFloat()
        {
            var p = Marshal.AllocCoTaskMem(18);
            Marshal.WriteInt16(p, 0, 3); Marshal.WriteInt16(p, 2, 2); Marshal.WriteInt32(p, 4, AudioMix.Rate); Marshal.WriteInt32(p, 8, AudioMix.Rate * 8);
            Marshal.WriteInt16(p, 12, 8); Marshal.WriteInt16(p, 14, 32); Marshal.WriteInt16(p, 16, 0);
            return p;
        }
        // device bytes -> stereo float (mono is doubled; with more than two channels the front left / right are kept)
        public static float[] ToStereo(byte[] data, int frames, AudioFormat f)
        {
            var o = new float[frames * 2]; int bps = f.Bits / 8;
            for (int i = 0; i < frames; i++)
            {
                int at = i * f.BlockAlign;
                float l = Sample(data, at, bps, f.Float), r = f.Channels > 1 ? Sample(data, at + bps, bps, f.Float) : l;
                o[i * 2] = l; o[i * 2 + 1] = r;
            }
            return o;
        }
        static float Sample(byte[] d, int at, int bps, bool isFloat)
        {
            if (isFloat) return bps == 8 ? (float)BitConverter.ToDouble(d, at) : BitConverter.ToSingle(d, at);
            switch (bps)
            {
                case 1: return (d[at] - 128) / 128f;
                case 2: return BitConverter.ToInt16(d, at) / 32768f;
                case 3: return ((d[at] << 8 | d[at + 1] << 16 | d[at + 2] << 24) >> 8) / 8388608f;
                default: return BitConverter.ToInt32(d, at) / 2147483648f;
            }
        }
    }

    // linear resampling of stereo float, keeping its place between calls
    public class Resampler
    {
        readonly double step; double pos = -1; float prevL, prevR; bool have;
        public Resampler(int inRate, int outRate) { step = inRate / (double)outRate; }
        public float[] Process(float[] stereo, int frames, out int outFrames)
        {
            if (Math.Abs(step - 1) < 1e-9 || frames <= 0) { outFrames = Math.Max(0, frames); return stereo; }
            if (!have) { prevL = stereo[0]; prevR = stereo[1]; have = true; }
            // positions are in input frames of this buffer; -1 is the last frame of the previous buffer
            var o = new List<float>((int)(frames / step) + 4);
            while (pos < frames - 1)
            {
                int i = (int)Math.Floor(pos); double k = pos - i;
                float l0 = i < 0 ? prevL : stereo[i * 2], r0 = i < 0 ? prevR : stereo[i * 2 + 1], l1 = stereo[(i + 1) * 2], r1 = stereo[(i + 1) * 2 + 1];
                o.Add((float)(l0 + (l1 - l0) * k)); o.Add((float)(r0 + (r1 - r0) * k));
                pos += step;
            }
            pos -= frames; prevL = stereo[(frames - 1) * 2]; prevR = stereo[(frames - 1) * 2 + 1];
            outFrames = o.Count / 2; return o.ToArray();
        }
    }

    // ================================================================ 1.5: picking the sound devices
    public class AudioDevice
    {
        public string Id, Name;
        public AudioDevice() { }
        public AudioDevice(string id, string name) { Id = id; Name = name; }
        public override string ToString() { return Name ?? ""; }   // what the picker shows (its themed template shows the item itself)
    }
    public static class AudioDevices
    {
        // speakers = true: playback devices (what "system sound" records), false: microphones. Only active (plugged-in, enabled) ones.
        // Tests put their own made-up lists here; test mode and --snap get Made() - neither ever asks Windows.
        public static Func<bool, List<AudioDevice>> Lister;
        public static List<AudioDevice> List(bool speakers)
        {
            try
            {
                var f = Lister; List<AudioDevice> l;
                if (f != null) l = f(speakers); else if (Paths.TestMode || Snap.On) l = Made(speakers); else l = ListWindows(speakers);
                return l ?? new List<AudioDevice>();
            }
            catch { return new List<AudioDevice>(); }
        }
        public static List<AudioDevice> Made(bool speakers)
        {
            return speakers
                ? new List<AudioDevice> { new AudioDevice("{0.0.0.00000000}.{made-up-speakers}", "Speakers (Realtek(R) Audio)"), new AudioDevice("{0.0.0.00000000}.{made-up-headset}", "Headset Earphone (USB Audio)") }
                : new List<AudioDevice> { new AudioDevice("{0.0.1.00000000}.{made-up-mic}", "Microphone Array (Intel Smart Sound)"), new AudioDevice("{0.0.1.00000000}.{made-up-headset-mic}", "Headset Microphone (USB Audio)") };
        }
        public const string DefaultSpeakers = "Default speakers (Windows' choice)", DefaultMic = "Default microphone (Windows' choice)";
        // the device to record from: the saved one while it's there, else null = Windows' default. `note` says when the pick is missing.
        public static string Resolve(string savedId, string savedName, List<AudioDevice> available, bool speakers, out string note)
        {
            note = null;
            if (string.IsNullOrEmpty(savedId)) return null;
            if (available != null) foreach (var d in available) if (string.Equals(d.Id, savedId, StringComparison.OrdinalIgnoreCase)) return d.Id;
            note = (string.IsNullOrEmpty(savedName) ? "the picked " + (speakers ? "speakers" : "microphone") : savedName) + " isn't connected - used the default " + (speakers ? "speakers" : "microphone");
            return null;
        }
        // what the picker shows: the default first, then every device; a saved device that's gone stays in the list, marked
        public static List<AudioDevice> Choices(List<AudioDevice> available, string savedId, string savedName, bool speakers)
        {
            var l = new List<AudioDevice> { new AudioDevice(null, speakers ? DefaultSpeakers : DefaultMic) };
            bool found = false;
            if (available != null) foreach (var d in available) { l.Add(d); if (savedId != null && string.Equals(d.Id, savedId, StringComparison.OrdinalIgnoreCase)) found = true; }
            if (!string.IsNullOrEmpty(savedId) && !found) l.Add(new AudioDevice(savedId, (string.IsNullOrEmpty(savedName) ? (speakers ? "Speakers" : "Microphone") : savedName) + " (not plugged in)"));
            return l;
        }
        public static int IndexOf(List<AudioDevice> choices, string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            for (int i = 1; i < choices.Count; i++) if (string.Equals(choices[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }
        const int DEVICE_STATE_ACTIVE = 1;
        static readonly Guid PKEY_Device_FriendlyName = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
        [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr pv);
        public static List<AudioDevice> ListWindows(bool speakers)
        {
            var o = new List<AudioDevice>();
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
            try
            {
                IMMDeviceCollection col; MF.Check(en.EnumAudioEndpoints(speakers ? 0 : 1, DEVICE_STATE_ACTIVE, out col));   // eRender / eCapture
                try
                {
                    int n; MF.Check(col.GetCount(out n));
                    for (int i = 0; i < n; i++)
                    {
                        IMMDevice dev; if (col.Item(i, out dev) < 0 || dev == null) continue;
                        try { string id; if (dev.GetId(out id) < 0 || string.IsNullOrEmpty(id)) continue; o.Add(new AudioDevice(id, FriendlyName(dev) ?? (speakers ? "Speakers " : "Microphone ") + (i + 1))); }
                        finally { Marshal.ReleaseComObject(dev); }
                    }
                }
                finally { Marshal.ReleaseComObject(col); }
            }
            finally { Marshal.ReleaseComObject(en); }
            return o;
        }
        internal static string FriendlyName(IMMDevice dev)
        {
            IPropertyStore ps; if (dev.OpenPropertyStore(0, out ps) < 0 || ps == null) return null;   // STGM_READ
            var pv = Marshal.AllocCoTaskMem(24);
            try
            {
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0);
                var key = new PROPERTYKEY { fmtid = PKEY_Device_FriendlyName, pid = 14 };
                if (ps.GetValue(ref key, pv) < 0) return null;
                try { return Marshal.ReadInt16(pv) == 31 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(pv, 8)) : null; }   // VT_LPWSTR
                finally { PropVariantClear(pv); }
            }
            finally { Marshal.FreeCoTaskMem(pv); Marshal.ReleaseComObject(ps); }
        }
    }

    // ================================================================ a WASAPI device (shared mode, polled)
    public class WasapiSource : IAudioSource, IDeviceFollower
    {
        readonly bool loopback; string deviceId; IAudioClient client; IAudioCaptureClient cap; AudioFormat fmt; Resampler rs; bool started;
        string openedId, openedName; IMMDeviceEnumerator watcher;   // 1.6: which device is open, and the enumerator that watches for changes
        public string Name { get { return loopback ? "system sound" : "microphone"; } }
        public string Fallback;   // 1.5: the picked device couldn't be opened, so the default was used (said on the card)
        public WasapiSource(bool systemSound) : this(systemSound, null) { }
        // deviceId null = Windows' default device (what 1.4 always used)
        public WasapiSource(bool systemSound, string device) { loopback = systemSound; deviceId = string.IsNullOrEmpty(device) ? null : device; }
        const int CLSCTX_ALL = 23, AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000, AUTOCONVERTPCM = unchecked((int)0x80000000), SRC_DEFAULT_QUALITY = 0x08000000;
        static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

        IAudioClient Activate()
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
            try
            {
                IMMDevice dev = null;
                if (deviceId != null)
                {
                    int state;
                    if (en.GetDevice(deviceId, out dev) < 0 || dev == null || dev.GetState(out state) < 0 || state != 1)   // DEVICE_STATE_ACTIVE
                    {
                        if (dev != null) { Marshal.ReleaseComObject(dev); dev = null; }
                        Fallback = "the picked " + (loopback ? "speakers" : "microphone") + " isn't connected - used the default";
                        deviceId = null;   // 1.6: from here on it follows the default
                    }
                }
                if (dev == null) MF.Check(en.GetDefaultAudioEndpoint(loopback ? 0 : 1, 0, out dev));   // eRender / eCapture, eConsole
                { string id; openedId = dev.GetId(out id) >= 0 ? id : null; openedName = AudioDevices.FriendlyName(dev) ?? (loopback ? "the default speakers" : "the default microphone"); }   // 1.6
                try { object o; MF.Check(dev.Activate(IID_IAudioClient, CLSCTX_ALL, IntPtr.Zero, out o)); return (IAudioClient)o; }
                finally { Marshal.ReleaseComObject(dev); }
            }
            finally { Marshal.ReleaseComObject(en); }
        }
        public void Open()
        {
            int flags = loopback ? AUDCLNT_STREAMFLAGS_LOOPBACK : 0;
            // first ask Windows to hand us 48 kHz stereo float itself; if the PC says no, take its own mix format and convert here
            client = Activate(); var want = AudioFormat.Make48kFloat();
            try
            {
                if (client.Initialize(0, flags | AUTOCONVERTPCM | SRC_DEFAULT_QUALITY, 10000000, 0, want, IntPtr.Zero) >= 0)
                    fmt = new AudioFormat { Rate = AudioMix.Rate, Channels = 2, Bits = 32, BlockAlign = 8, Float = true };
            }
            finally { Marshal.FreeCoTaskMem(want); }
            if (fmt == null)
            {
                Marshal.ReleaseComObject(client); client = Activate();
                IntPtr mix; MF.Check(client.GetMixFormat(out mix));
                try { fmt = AudioFormat.Read(mix); MF.Check(client.Initialize(0, flags, 10000000, 0, mix, IntPtr.Zero)); }
                finally { Marshal.FreeCoTaskMem(mix); }
            }
            rs = new Resampler(fmt.Rate, AudioMix.Rate);
            object c; MF.Check(client.GetService(IID_IAudioCaptureClient, out c)); cap = (IAudioCaptureClient)c;
        }
        public void Start() { MF.Check(client.Start()); started = true; }
        // ---- 1.6: following the devices (on the audio thread, like everything else here)
        public string Device { get { return openedName; } }
        public string Watch()
        {
            if (watcher == null) watcher = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
            if (deviceId != null)
            {
                // a picked device: only when it's gone (unplugged, turned off) does the recording move to the default
                IMMDevice d; int state = 0; bool here = watcher.GetDevice(deviceId, out d) >= 0 && d != null && d.GetState(out state) >= 0 && state == 1;
                if (d != null) Marshal.ReleaseComObject(d);
                if (here) return null;
                deviceId = null; Reopen(); return openedName;
            }
            IMMDevice def; if (watcher.GetDefaultAudioEndpoint(loopback ? 0 : 1, 0, out def) < 0 || def == null) return null;   // none right now: keep what's open
            string now = null; try { string id; if (def.GetId(out id) >= 0) now = id; } finally { Marshal.ReleaseComObject(def); }
            if (now == null || string.Equals(now, openedId, StringComparison.OrdinalIgnoreCase)) return null;
            Reopen(); return openedName;
        }
        public string Recover(Exception why) { deviceId = null; Reopen(); return openedName; }
        void Reopen()
        {
            Close(); fmt = null; Open(); Start();
        }
        void Close()
        {
            try { if (started && client != null) client.Stop(); } catch { }
            started = false;
            if (cap != null) { try { Marshal.ReleaseComObject(cap); } catch { } cap = null; }
            if (client != null) { try { Marshal.ReleaseComObject(client); } catch { } client = null; }
        }
        byte[] buf = new byte[0];
        public float[] Read(out int frames)
        {
            frames = 0; var all = new List<float>();
            for (int guard = 0; guard < 200; guard++)
            {
                int next; if (cap.GetNextPacketSize(out next) < 0 || next == 0) break;
                IntPtr data; int n, fl; long dp, qp;
                if (cap.GetBuffer(out data, out n, out fl, out dp, out qp) < 0) break;
                try
                {
                    int bytes = n * fmt.BlockAlign; if (buf.Length < bytes) buf = new byte[bytes];
                    if ((fl & 2) != 0) Array.Clear(buf, 0, bytes); else Marshal.Copy(data, buf, 0, bytes);   // AUDCLNT_BUFFERFLAGS_SILENT
                    int o; var res = rs.Process(AudioFormat.ToStereo(buf, n, fmt), n, out o);
                    for (int i = 0; i < o * 2; i++) all.Add(res[i]);
                }
                finally { cap.ReleaseBuffer(n); }
            }
            frames = all.Count / 2; return frames == 0 ? null : all.ToArray();
        }
        public void Dispose()
        {
            Close();
            if (watcher != null) { try { Marshal.ReleaseComObject(watcher); } catch { } watcher = null; }
        }
    }

    // a made-up source for tests and test mode: a quiet tone at real-time pace (never a device)
    public class ToneSource : IAudioSource
    {
        readonly double hz, level; readonly Stopwatch sw = new Stopwatch(); long made; double phase;
        public bool FailOpen;
        public ToneSource(double frequency, double volume) { hz = frequency; level = volume; }
        public string Name { get { return "test tone"; } }
        public void Open() { if (FailOpen) throw new InvalidOperationException("no such device"); }
        public void Start() { sw.Start(); }
        public bool Disposed;
        public void Dispose() { Disposed = true; }
        public float[] Read(out int frames)
        {
            long due = sw.ElapsedMilliseconds * AudioMix.Rate / 1000; frames = (int)(due - made); if (frames <= 0) { frames = 0; return null; }
            var o = Make(frames); made += frames; return o;
        }
        public float[] Make(int frames)
        {
            var o = new float[frames * 2];
            for (int i = 0; i < frames; i++) { var v = (float)(Math.Sin(phase) * level); o[i * 2] = v; o[i * 2 + 1] = v; phase += 2 * Math.PI * hz / AudioMix.Rate; }
            return o;
        }
    }

    // ================================================================ the audio thread of one recording
    public class AudioCapture : IDisposable
    {
        public const int ChunkFrames = AudioMix.Rate / 10;       // hand the writer ~0.1 s at a time
        public const int SlackFrames = AudioMix.Rate / 10;       // a quiet source is padded up to 0.1 s behind the clock
        readonly List<IAudioSource> sources = new List<IAudioSource>();
        readonly ManualResetEvent opened = new ManualResetEvent(false), begin = new ManualResetEvent(false);
        Thread t; volatile bool stop; long endMs = -1; Func<long> clock; Action<short[], int> sink;
        public readonly List<string> Failed = new List<string>();   // "microphone: <why>"
        public string Error; public long FramesOut;
        public readonly List<string> Switches = new List<string>();   // 1.6: "0:12 system sound moved to Headset Earphone (USB Audio)"
        public int WatchMs = 500;                                      // 1.6: how often the devices are looked at
        public int Count { get { return sources.Count; } }
        public string Names { get { return string.Join(" + ", sources.ConvertAll(s => s.Name)); } }

        // opens the sources on the audio thread (COM stays on that one thread) and waits for them; null when none opened
        public static AudioCapture Open(IEnumerable<IAudioSource> wanted, int timeoutMs)
        {
            var a = new AudioCapture(); var list = new List<IAudioSource>(wanted);
            a.t = new Thread(() => a.Run(list)) { IsBackground = true, Name = "record-audio" }; a.t.SetApartmentState(ApartmentState.MTA); a.t.Start();
            if (a.opened.WaitOne(timeoutMs)) return a;
            a.stop = true; a.begin.Set();   // it ends by itself once the devices answer; this recording goes on without sound
            var none = new AudioCapture(); none.Failed.Add("sound: the audio devices didn't answer in time"); return none;
        }
        void Run(List<IAudioSource> list)
        {
            try
            {
                foreach (var s in list)
                {
                    try { s.Open(); sources.Add(s); }
                    catch (Exception e) { Failed.Add(s.Name + ": " + Short(e)); try { s.Dispose(); } catch { } }
                }
                opened.Set();
                begin.WaitOne();
                if (stop || sources.Count == 0) return;
                var mix = new AudioMix(sources.Count);
                long startFrames = clock() * AudioMix.Rate / 1000;
                foreach (var s in sources) s.Start();
                for (int i = 0; i < sources.Count; i++) mix.PadTo(i, startFrames);   // the sound starts where the video's clock is
                var lost = new bool[sources.Count]; long nextWatch = clock() + WatchMs;
                while (true)
                {
                    bool last = stop;
                    for (int i = 0; i < sources.Count; i++)
                    {
                        if (lost[i]) continue;   // 1.6: a device that went away and had no replacement - silence (padded below)
                        int n; float[] f;
                        try { f = sources[i].Read(out n); }
                        catch (Exception e) { f = null; n = 0; Follow(i, lost, e); }
                        mix.Push(i, f, n);
                    }
                    if (!last && clock() >= nextWatch) { nextWatch = clock() + WatchMs; for (int i = 0; i < sources.Count; i++) if (!lost[i]) Follow(i, lost, null); }
                    long now = (last && endMs >= 0 ? endMs : clock()) * AudioMix.Rate / 1000;
                    for (int i = 0; i < sources.Count; i++) mix.PadTo(i, last ? now : now - SlackFrames);
                    while (true)
                    {
                        int minQ = int.MaxValue; for (int i = 0; i < sources.Count; i++) minQ = Math.Min(minQ, mix.Queued(i));
                        if (minQ < (last ? 1 : ChunkFrames)) break;
                        int fr; var pcm = mix.Take(out fr); if (fr == 0) break;
                        if (last) { long over = FramesOut + fr - now; if (over > 0) fr = (int)Math.Max(0, fr - over); }   // never past the end
                        if (fr > 0) { sink(pcm, fr); FramesOut += fr; }
                    }
                    if (last) break;
                    Thread.Sleep(10);
                }
            }
            catch (Exception e) { Error = "The sound stopped: " + Short(e); opened.Set(); }
            finally { foreach (var s in sources) { try { s.Dispose(); } catch { } } }
        }
        // 1.6: asks a source to follow the devices (why = null: has the default changed? else: reading failed) and notes what happened
        void Follow(int i, bool[] lost, Exception why)
        {
            var s = sources[i]; var f = s as IDeviceFollower; long at = clock();
            if (f == null) { if (why != null) { lost[i] = true; lock (Switches) Switches.Add(SwitchNote(at, s.Name, null)); } return; }
            try { var to = why == null ? f.Watch() : f.Recover(why); if (to != null) lock (Switches) Switches.Add(SwitchNote(at, s.Name, to)); }
            catch { lost[i] = true; lock (Switches) Switches.Add(SwitchNote(at, s.Name, null)); }
        }
        // "0:12 system sound moved to Headset Earphone (USB Audio)" / "0:40 microphone went away - silence from there"
        public static string SwitchNote(long ms, string source, string to)
        {
            return Clips.Time(Math.Max(0, ms), false) + " " + source + (to != null ? " moved to " + to : " went away - silence from there");
        }
        // what the card and the file's info say: "Sound: 0:12 system sound moved to Headset (USB); 0:40 ..." (null = nothing happened)
        public static string Summary(IList<string> switches)
        {
            if (switches == null || switches.Count == 0) return null;
            var l = new List<string>(switches); var more = l.Count > 6 ? l.Count - 6 : 0; if (more > 0) l = l.GetRange(0, 6);
            return "Sound: " + string.Join("; ", l) + (more > 0 ? " (and " + more + " more)" : "") + ".";
        }
        static string Short(Exception e) { return e is COMException ? "Windows said 0x" + ((COMException)e).ErrorCode.ToString("X8") : e.Message; }
        // starts reading; clock = the recording's milliseconds, sink = (16-bit stereo 48 kHz PCM, frames) on the audio thread
        public void Begin(Func<long> recordingClock, Action<short[], int> pcmSink) { clock = recordingClock; sink = pcmSink; begin.Set(); }
        // stops at endMs: the last sound is written (silence up to the end when a source was quiet), then the thread ends
        public void End(long atMs) { endMs = atMs; stop = true; begin.Set(); if (t != null) t.Join(5000); }
        public void Dispose() { stop = true; begin.Set(); if (t != null && t.IsAlive) t.Join(3000); }
    }

    // ---- 1.6: a line in a file's own info (Properties > Details > Comments - Windows' property system, here for MP4 recordings) - what
    // happened to the sound while recording. Only ever written to the recording Hallow Capture just made; reading it is for tests.
    public static class FileComment
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bindCtx, int flags, [In, MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr pv);
        static readonly Guid IID_IPropertyStore = new Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), PKEY_Comment = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
        const int GPS_DEFAULT = 0, GPS_READWRITE = 2;
        // null = written, else why not
        public static string Write(string path, string text)
        {
            IPropertyStore ps = null; var pv = Marshal.AllocCoTaskMem(24);
            try
            {
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0);
                int hr = SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, GPS_READWRITE, IID_IPropertyStore, out ps); if (hr < 0 || ps == null) return "Windows can't write this file's info (0x" + hr.ToString("X8") + ")";
                Marshal.WriteInt16(pv, 0, 31); Marshal.WriteIntPtr(pv, 8, Marshal.StringToCoTaskMemUni(text ?? ""));   // VT_LPWSTR
                var key = new PROPERTYKEY { fmtid = PKEY_Comment, pid = 6 };
                hr = ps.SetValue(ref key, pv); if (hr < 0) return "Windows didn't take the comment (0x" + hr.ToString("X8") + ")";
                hr = ps.Commit(); return hr < 0 ? "Windows couldn't save the file's info (0x" + hr.ToString("X8") + ")" : null;
            }
            catch (Exception e) { return e.Message; }
            finally { PropVariantClear(pv); Marshal.FreeCoTaskMem(pv); if (ps != null) Marshal.ReleaseComObject(ps); }
        }
        public static string Read(string path)
        {
            IPropertyStore ps = null; var pv = Marshal.AllocCoTaskMem(24);
            try
            {
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0);
                if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, GPS_DEFAULT, IID_IPropertyStore, out ps) < 0 || ps == null) return null;
                var key = new PROPERTYKEY { fmtid = PKEY_Comment, pid = 6 };
                if (ps.GetValue(ref key, pv) < 0) return null;
                return Marshal.ReadInt16(pv) == 31 ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(pv, 8)) : null;
            }
            catch { return null; }
            finally { PropVariantClear(pv); Marshal.FreeCoTaskMem(pv); if (ps != null) Marshal.ReleaseComObject(ps); }
        }
    }

    // ---- Core Audio interop (only what the capture needs)
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);   // 1.5
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate([In, MarshalAs(UnmanagedType.LPStruct)] Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);   // 1.5: the device's name
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }
    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, IntPtr value);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, IntPtr value);   // 1.6: the file's comment
        [PreserveSig] int Commit();
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService([In, MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }
    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long devicePosition, out long qpcPosition);
        [PreserveSig] int ReleaseBuffer(int frames);
        [PreserveSig] int GetNextPacketSize(out int frames);
    }
}
