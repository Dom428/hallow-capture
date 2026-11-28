// Hallow Capture - the real Windows clipboard (only used on the desktop, never in test mode or tests).
//   WinClipboard: reads the format list and the privacy formats through Win32 first, and only if the item may be kept reads its
//   content through WPF (text, RTF, HTML, files, picture). The owner window's process tells password managers apart.
//   ClipListener: AddClipboardFormatListener on a message-only window; changes are read 150 ms later (apps write in several steps).
//   WinPaste: brings the window you were in back to the front and sends Ctrl+V.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture
{
    public class WinClipboard : IClipboard
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool OpenClipboard(IntPtr h);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern uint EnumClipboardFormats(uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClipboardFormatName(uint f, StringBuilder sb, int n);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint f);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);

        static readonly string[] MarkerNames = { "ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore", "CanIncludeInClipboardHistory" };
        static readonly Dictionary<uint, string> Std = new Dictionary<uint, string> { { 1, "CF_TEXT" }, { 2, "CF_BITMAP" }, { 7, "CF_OEMTEXT" }, { 8, "CF_DIB" }, { 13, "CF_UNICODETEXT" }, { 15, "CF_HDROP" }, { 16, "CF_LOCALE" }, { 17, "CF_DIBV5" } };
        public uint Sequence { get { return GetClipboardSequenceNumber(); } }

        public ClipSnapshot Read()
        {
            var s = new ClipSnapshot();
            bool open = false;
            for (int i = 0; i < 10 && !(open = OpenClipboard(IntPtr.Zero)); i++) Thread.Sleep(30);
            if (!open) return null;
            try
            {
                try { var ow = GetClipboardOwner(); s.Owner = Native.ProcessName(ow); if (s.Owner != null) { s.Owner = s.Owner.ToLowerInvariant(); s.OwnerPath = Native.ProcessPath(ow); } } catch { }
                uint f = 0;
                while ((f = EnumClipboardFormats(f)) != 0)
                {
                    string name; if (!Std.TryGetValue(f, out name)) { var sb = new StringBuilder(128); name = GetClipboardFormatName(f, sb, 128) > 0 ? sb.ToString() : "#" + f; }
                    s.Formats.Add(name);
                    if (MarkerNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        byte[] data = new byte[0];
                        try
                        {
                            var h = GetClipboardData(f);
                            if (h != IntPtr.Zero) { var p = GlobalLock(h); if (p != IntPtr.Zero) { var n = (int)Math.Min(64, (long)(ulong)GlobalSize(h)); data = new byte[n]; Marshal.Copy(p, data, 0, n); GlobalUnlock(h); } }
                        }
                        catch { }
                        s.Markers[name] = data;
                    }
                }
            }
            finally { CloseClipboard(); }
            // only read what we may keep
            if (ClipPrivacy.FormatReason(s) != null || ClipPrivacy.IsSecretApp(s.Owner)) return s;
            try
            {
                var d = Retry(() => Clipboard.GetDataObject()); if (d == null) return s;
                if (d.GetDataPresent(DataFormats.FileDrop)) { var files = d.GetData(DataFormats.FileDrop) as string[]; if (files != null && files.Length > 0) s.Files = files.ToList(); }
                if (s.Files == null && d.GetDataPresent(DataFormats.UnicodeText)) s.Text = d.GetData(DataFormats.UnicodeText) as string;
                if (s.Text != null && d.GetDataPresent(DataFormats.Rtf)) s.Rtf = d.GetData(DataFormats.Rtf) as string;
                if (s.Text != null && d.GetDataPresent(DataFormats.Html)) s.Html = d.GetData(DataFormats.Html) as string;
                if (s.Files == null && s.Text == null)
                {
                    BitmapSource b = null;
                    if (d.GetDataPresent("PNG")) { var ms = d.GetData("PNG") as MemoryStream; if (ms != null) try { b = Img.Decode(ms.ToArray()); } catch { } }
                    if (b == null && (s.Formats.Contains("CF_DIB") || s.Formats.Contains("CF_DIBV5") || s.Formats.Contains("CF_BITMAP"))) b = Retry(() => Clipboard.GetImage());
                    if (b != null) { b = Img.Normalize(b, !s.Formats.Contains("PNG")); s.Png = Img.Encode(b, "png", 90); s.ImageW = b.PixelWidth; s.ImageH = b.PixelHeight; }
                }
            }
            catch { }
            return s;
        }
        static T Retry<T>(Func<T> f) where T : class
        {
            for (int i = 0; i < 6; i++) { try { return f(); } catch (COMException) { Thread.Sleep(40); } catch (ExternalException) { Thread.Sleep(40); } }
            return null;
        }
        static bool Set(DataObject d)
        {
            for (int i = 0; i < 6; i++) { try { Clipboard.SetDataObject(d, true); return true; } catch (COMException) { Thread.Sleep(50); } catch (ExternalException) { Thread.Sleep(50); } }
            return false;
        }
        public bool Write(ClipItem item, byte[] png, bool plain)
        {
            var d = new DataObject();
            if (item.Kind == "image" && png != null && !plain) return SetImage(png, item.W, item.H);
            if (item.Kind == "files" && !plain) { var sc = new StringCollection(); sc.AddRange((item.Files ?? new List<string>()).ToArray()); d.SetFileDropList(sc); d.SetText(string.Join(Environment.NewLine, item.Files ?? new List<string>()), TextDataFormat.UnicodeText); return Set(d); }
            var text = item.Kind == "files" ? string.Join(Environment.NewLine, item.Files ?? new List<string>()) : item.Text ?? "";
            d.SetText(text, TextDataFormat.UnicodeText);
            if (!plain && !string.IsNullOrEmpty(item.Rtf)) d.SetData(DataFormats.Rtf, item.Rtf);
            if (!plain && !string.IsNullOrEmpty(item.Html)) d.SetData(DataFormats.Html, item.Html);
            return Set(d);
        }
        public bool SetImage(byte[] png, int w, int h)
        {
            var d = new DataObject();
            try { d.SetImage(Img.Decode(png)); } catch { }
            d.SetData("PNG", new MemoryStream(png));   // keeps transparency for apps that read PNG
            return Set(d);
        }
        public bool SetText(string text) { var d = new DataObject(); d.SetText(text ?? "", TextDataFormat.UnicodeText); return Set(d); }
        public bool SetFiles(List<string> files) { var d = new DataObject(); var sc = new StringCollection(); sc.AddRange(files.ToArray()); d.SetFileDropList(sc); return Set(d); }
    }

    public class ClipListener : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr h);
        readonly HwndSource src; readonly DispatcherTimer soon;
        public event Action Changed;
        public bool Ok;
        public ClipListener()
        {
            src = new HwndSource(new HwndSourceParameters("HallowCaptureClipboard") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
            soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            soon.Tick += (s, e) => { soon.Stop(); var c = Changed; if (c != null) try { c(); } catch { } };
            src.AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) => { if (msg == 0x031D) { soon.Stop(); soon.Start(); } return IntPtr.Zero; });
            Ok = AddClipboardFormatListener(src.Handle);
        }
        public void Dispose() { try { soon.Stop(); RemoveClipboardFormatListener(src.Handle); src.Dispose(); } catch { } }
    }

    public class WinPaste : IPaster
    {
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public int type; public KEYBDINPUT ki; public long pad; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        static INPUT Key(ushort vk, bool up) { return new INPUT { type = 1, ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? 2u : 0u } }; }
        public bool Paste(IntPtr target)
        {
            if (target == IntPtr.Zero) return false;
            Native.SetForegroundWindow(target);
            // wait (briefly) for the popup's hotkey modifiers to be let go, so the target sees a clean Ctrl+V
            for (int i = 0; i < 40 && ((GetAsyncKeyState(0x12) & 0x8000) != 0 || (GetAsyncKeyState(0x10) & 0x8000) != 0 || (GetAsyncKeyState(0x5B) & 0x8000) != 0); i++) Thread.Sleep(10);
            Thread.Sleep(60);
            var seq = new[] { Key(0x11, false), Key(0x56, false), Key(0x56, true), Key(0x11, true) };
            return SendInput((uint)seq.Length, seq, Marshal.SizeOf(typeof(INPUT))) == seq.Length;
        }
    }
}
