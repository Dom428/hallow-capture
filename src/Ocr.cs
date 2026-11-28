// Hallow Capture - text from a picture with Windows' own OCR (Windows.Media.Ocr through WinRT, in your Windows display languages).
// Runs on this PC only; nothing is sent anywhere. Null text means Windows has no OCR language installed or found nothing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using WGI = Windows.Graphics.Imaging;

namespace HallowCapture
{
    public static class Ocr
    {
        static T Wait<T>(IAsyncOperation<T> op, int ms)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (op.Status == AsyncStatus.Started)
            {
                if (DateTime.UtcNow > end) { try { op.Cancel(); } catch { } throw new TimeoutException("OCR took too long"); }
                Thread.Sleep(10);
            }
            if (op.Status != AsyncStatus.Completed) throw new InvalidOperationException("OCR: " + op.Status);
            return op.GetResults();
        }
        public static bool Available { get { try { return OcrEngine.TryCreateFromUserProfileLanguages() != null; } catch { return false; } } }
        public static string Language { get { try { var e = OcrEngine.TryCreateFromUserProfileLanguages(); return e == null ? null : e.RecognizerLanguage.DisplayName; } catch { return null; } } }

        // the text, line by line ("" = nothing found); throws when OCR can't run
        public static string Read(BitmapSource picture)
        {
            var text = new StringBuilder();
            foreach (var line in Recognize(picture).Lines) text.AppendLine(line.Text);
            return text.ToString().TrimEnd();
        }
        // every line with its words and their boxes, in the picture's own pixels (for quick redact)
        public static List<OcrLineBox> ReadLines(BitmapSource picture)
        {
            double k; var r = Recognize(picture, out k);
            var list = new List<OcrLineBox>();
            foreach (var line in r.Lines)
            {
                var l = new OcrLineBox();
                foreach (var w in line.Words)
                {
                    var b = w.BoundingRect;
                    l.Words.Add(new OcrWordBox { Text = w.Text, Box = new System.Windows.Rect(b.X / k, b.Y / k, b.Width / k, b.Height / k) });
                }
                list.Add(l);
            }
            return list;
        }
        static OcrResult Recognize(BitmapSource picture) { double k; return Recognize(picture, out k); }
        static OcrResult Recognize(BitmapSource picture, out double k)
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new InvalidOperationException("Windows has no OCR language installed (Settings > Time & language > Language: add a language with \"Optical character recognition\").");
            var b = picture;
            // small captures read better a bit larger; Windows' limit is OcrEngine.MaxImageDimension
            int max = (int)OcrEngine.MaxImageDimension;
            k = 1;
            if (Math.Max(b.PixelWidth, b.PixelHeight) < 600) k = Math.Min(3, 600.0 / Math.Max(1, Math.Max(b.PixelWidth, b.PixelHeight)));
            if (Math.Max(b.PixelWidth, b.PixelHeight) * k > max) k = max / (double)Math.Max(b.PixelWidth, b.PixelHeight);
            if (Math.Abs(k - 1) > 0.01) b = Img.Normalize(new TransformedBitmap(b, new System.Windows.Media.ScaleTransform(k, k)), false);
            var png = Img.Encode(b, "png", 90);
            using (var ras = new InMemoryRandomAccessStream())
            {
                var dw = new DataWriter(ras); dw.WriteBytes(png); Wait(dw.StoreAsync(), 5000); dw.DetachStream(); ras.Seek(0);
                var dec = Wait(WGI.BitmapDecoder.CreateAsync(ras), 5000);
                var sb = Wait(dec.GetSoftwareBitmapAsync(WGI.BitmapPixelFormat.Bgra8, WGI.BitmapAlphaMode.Premultiplied), 5000);
                return Wait(engine.RecognizeAsync(sb), 15000);
            }
        }
    }

    public class OcrWordBox { public string Text; public System.Windows.Rect Box; }
    public class OcrLineBox { public List<OcrWordBox> Words = new List<OcrWordBox>(); }
}
