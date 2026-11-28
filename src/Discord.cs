// Hallow Capture 1.2 - "Copy for Discord": a file that fits Discord's upload limit, put on the clipboard as a file (paste it into the
// chat). Pictures become a JPG under 10 MB (quality first, then size). Recordings that already fit are copied as they are; bigger ones
// are re-encoded with Windows' own Media Foundation (Source Reader -> Sink Writer, H.264) at a bitrate that fits 10 / 25 / 50 MB,
// smaller if needed - a GIF recording becomes an MP4. The copies go to %TEMP%\Hallow Capture discord and are deleted after a day.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    public static class Discord
    {
        public static readonly int[] Limits = { 10, 25, 50 };                 // MB: free, old free / Nitro Classic, Nitro Basic
        public const int ImageLimitMb = 10;
        // a little under the limit (Discord counts in MB; container overhead and rounding)
        public static long LimitBytes(int mb) { return (long)(mb * 1000L * 1000L * 0.96); }
        public static string OutDir { get { return Paths.TestDir != null ? Path.Combine(Paths.TestDir, "discord") : Path.Combine(Path.GetTempPath(), "Hallow Capture discord"); } }

        // ---- pictures: JPG, quality 92 -> 60, then 85 % smaller steps until it fits
        public static byte[] ImageJpg(BitmapSource b, long limit, out int quality, out double scale)
        {
            scale = 1; quality = 92;
            var cur = b;
            for (int round = 0; round < 12; round++)
            {
                foreach (var q in new[] { 92, 85, 75, 60 })
                {
                    var data = Img.Encode(cur, "jpg", q);
                    if (data.Length <= limit) { quality = q; return data; }
                }
                scale *= 0.85;
                int w = Math.Max(16, (int)(b.PixelWidth * scale)), h = Math.Max(16, (int)(b.PixelHeight * scale));
                cur = Img.Normalize(new TransformedBitmap(b, new System.Windows.Media.ScaleTransform(w / (double)b.PixelWidth, h / (double)b.PixelHeight)), false);
            }
            throw new InvalidOperationException("Couldn't make the picture small enough for Discord.");
        }
        public static string SaveImage(BitmapSource b, string stem, DateTime now, out string note)
        {
            int q; double k; var data = ImageJpg(b, LimitBytes(ImageLimitMb), out q, out k);
            Directory.CreateDirectory(OutDir);
            var path = Path.Combine(OutDir, Safe(stem) + ".jpg");
            File.WriteAllBytes(path, data);
            note = "JPG, " + RecordingCard.Size(data.Length) + (k < 0.999 ? ", " + Math.Round(k * 100) + " % size" : "");
            return path;
        }

        // ---- recordings: what to do for a file of this size / length / frame size under `limit`
        public class VideoPlan { public bool Copy; public int W, H, Bitrate; public double Fps; }
        public static VideoPlan Plan(string ext, long bytes, long durationMs, int w, int h, double fps, long limit, int attempt)
        {
            if (attempt == 0 && bytes > 0 && bytes <= limit && (ext == "mp4" || ext == "gif")) return new VideoPlan { Copy = true, W = w, H = h };
            double sec = Math.Max(1, durationMs / 1000.0);
            fps = Math.Max(1, Math.Min(60, fps));
            double bits = limit * 8.0 * 0.90 * Math.Pow(0.75, attempt);          // room for the MP4 container, less on each retry
            int br = (int)Math.Max(100000, Math.Min(16000000, bits / sec));
            // keep about 0.06 bits per pixel per frame; shrink the frame (never below 360 px high, even sizes) when there isn't enough
            double bpp = br / ((double)w * h * fps), k = 1;
            if (bpp < 0.06) k = Math.Sqrt(bpp / 0.06);
            k = Math.Max(Math.Min(1, 360.0 / Math.Max(1, h)), Math.Min(1, k));
            // the encoder can't always get down to the bitrate (busy, noisy video): each retry also shrinks the frame (down to 180 px
            // high) and from the third one halves the frame rate (not below 15)
            if (attempt >= 2) k = Math.Max(Math.Min(1, 180.0 / Math.Max(1, h)), k * Math.Pow(0.8, attempt - 1));
            if (attempt >= 3) fps = Math.Max(Math.Min(fps, 15), fps / 2);
            int dw = Math.Max(16, ((int)(w * k)) & ~1), dh = Math.Max(16, ((int)(h * k)) & ~1);
            return new VideoPlan { W = dw, H = dh, Bitrate = br, Fps = fps };
        }

        // the file to paste: the recording itself when it fits, or a re-encoded MP4 in OutDir. Throws when it can't be made to fit.
        public static string MakeVideo(string src, long limit, DateTime now, Action<string> progress, out string note)
        {
            var ext = (Path.GetExtension(src) ?? "").TrimStart('.').ToLowerInvariant();
            long bytes = new FileInfo(src).Length;
            if (bytes <= limit && (ext == "mp4" || ext == "gif")) { note = "already fits (" + RecordingCard.Size(bytes) + ")"; return src; }
            Directory.CreateDirectory(OutDir);
            var dst = Path.Combine(OutDir, Safe(Path.GetFileNameWithoutExtension(src)) + " (Discord).mp4");
            for (int attempt = 0; attempt < 5; attempt++)
            {
                VideoPlan p;
                if (ext == "gif") p = EncodeGif(src, dst, bytes, limit, attempt + 1, progress);
                else p = EncodeMp4(src, dst, bytes, limit, attempt + 1, progress);
                long got = new FileInfo(dst).Length;
                if (got <= limit) { note = "re-encoded to " + RecordingCard.Size(got) + " MP4" + (p.W > 0 ? ", " + p.W + " x " + p.H : ""); return dst; }
                if (progress != null) progress("Still " + RecordingCard.Size(got) + " - trying a lower quality...");
            }
            try { File.Delete(dst); } catch { }
            throw new InvalidOperationException("Couldn't get it under " + RecordingCard.Size(limit) + " - it's too long for that limit. Trim it, or pick a bigger limit in Settings if you have Nitro.");
        }
        static VideoPlan EncodeMp4(string src, string dst, long bytes, long limit, int attempt, Action<string> progress)
        {
            using (var rd = new Mp4Reader(src))
            {
                var dur = rd.DurationMs > 0 ? rd.DurationMs : 60000;
                var p = Plan("mp4", bytes, dur, rd.Width, rd.Height, rd.Fps, limit, attempt);
                if (progress != null) progress("Making it smaller for Discord (" + p.W + " x " + p.H + ")...");
                var frame = new byte[rd.Width * rd.Height * 4]; var outPx = new byte[p.W * p.H * 4];
                bool same = p.W == rd.Width && p.H == rd.Height;
                using (var wr = new Mp4Writer(dst, p.W, p.H, (int)Math.Round(p.Fps), p.Bitrate))
                {
                    long ms, last = 0;
                    long next = 0; double step = 1000.0 / p.Fps; int n = 0;
                    while (rd.Next(frame, out ms))
                    {
                        if (ms + 2 < next) continue;   // fewer frames a second on a late retry
                        next = (long)(++n * step);
                        if (same) wr.Add(frame, ms); else { Resize(frame, rd.Width, rd.Height, outPx, p.W, p.H); wr.Add(outPx, ms); }
                        last = ms;
                    }
                    wr.Finish(last + 33);
                }
                return p;
            }
        }
        // a GIF (ours or any): frames put together the way a viewer shows them (offsets, transparency, delays), then H.264
        static VideoPlan EncodeGif(string src, string dst, long bytes, long limit, int attempt, Action<string> progress)
        {
            using (var fs = File.OpenRead(src))
            {
                var dec = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                int w = dec.Frames[0].PixelWidth, h = dec.Frames[0].PixelHeight;
                try { var m = dec.Metadata; if (m != null) { w = Convert.ToInt32(m.GetQuery("/logscrdesc/Width")); h = Convert.ToInt32(m.GetQuery("/logscrdesc/Height")); } } catch { }
                var delays = dec.Frames.Select(f => GifDelay(f)).ToList(); long dur = delays.Sum();
                var p = Plan("gif", bytes, dur, w, h, 15, limit, attempt);
                if (progress != null) progress("Turning the GIF into an MP4 for Discord (" + p.W + " x " + p.H + ")...");
                var canvas = new byte[w * h * 4]; var outPx = new byte[p.W * p.H * 4];
                for (int i = 3; i < canvas.Length; i += 4) canvas[i] = 255;
                using (var wr = new Mp4Writer(dst, p.W, p.H, (int)Math.Round(Math.Min(15, p.Fps)), p.Bitrate))
                {
                    long t = 0;
                    for (int i = 0; i < dec.Frames.Count; i++)
                    {
                        var f = dec.Frames[i]; int left = 0, top = 0, disposal = 0;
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
                        Resize(canvas, w, h, outPx, p.W, p.H); wr.Add(outPx, t);
                        t += delays[i];
                        if (disposal == 2)   // restore to background
                            for (int y = Math.Max(0, top); y < Math.Min(h, top + fh); y++) for (int x = Math.Max(0, left); x < Math.Min(w, left + fw); x++) { int d = (y * w + x) * 4; canvas[d] = canvas[d + 1] = canvas[d + 2] = 0; }
                    }
                    wr.Finish(t);
                }
                return p;
            }
        }
        static long GifDelay(BitmapFrame f)
        {
            try { var d = Convert.ToInt32(((BitmapMetadata)f.Metadata).GetQuery("/grctlext/Delay")) * 10L; return d < 20 ? 100 : d; } catch { return 100; }
        }
        // a smooth resize for frames (area average when shrinking, bilinear otherwise); alpha is set to 255
        public static void Resize(byte[] src, int sw, int sh, byte[] dst, int dw, int dh)
        {
            if (sw == dw && sh == dh) { Buffer.BlockCopy(src, 0, dst, 0, Math.Min(src.Length, dst.Length)); return; }
            double kx = sw / (double)dw, ky = sh / (double)dh;
            for (int y = 0; y < dh; y++)
            {
                int y0 = (int)(y * ky), y1 = Math.Max(y0 + 1, Math.Min(sh, (int)Math.Ceiling((y + 1) * ky)));
                for (int x = 0; x < dw; x++)
                {
                    int x0 = (int)(x * kx), x1 = Math.Max(x0 + 1, Math.Min(sw, (int)Math.Ceiling((x + 1) * kx)));
                    int b = 0, g = 0, r = 0, n = 0;
                    for (int yy = y0; yy < y1 && yy < sh; yy++) { int row = yy * sw; for (int xx = x0; xx < x1 && xx < sw; xx++) { int i = (row + xx) * 4; b += src[i]; g += src[i + 1]; r += src[i + 2]; n++; } }
                    int o = (y * dw + x) * 4; if (n == 0) n = 1;
                    dst[o] = (byte)(b / n); dst[o + 1] = (byte)(g / n); dst[o + 2] = (byte)(r / n); dst[o + 3] = 255;
                }
            }
        }
        static string Safe(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return string.IsNullOrWhiteSpace(s) ? "Capture" : s;
        }
        // copies older than a day are deleted (at start and when a new one is made) - by name, never a folder
        public static int Clean(string dir, DateTime nowUtc)
        {
            int n = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (var f in Directory.GetFiles(dir, "*.jpg").Concat(Directory.GetFiles(dir, "*.mp4")))
                    try { if (nowUtc - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(1)) { File.Delete(f); n++; } } catch { }
            }
            catch { }
            return n;
        }
    }
}
