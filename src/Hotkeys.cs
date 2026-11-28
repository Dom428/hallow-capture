// Hallow Capture - global hotkeys (RegisterHotKey). Defaults never clash with Windows: the bare Print Screen key is only used when
// Windows' "Use the Print screen key to open screen capture" is OFF (HKCU\Control Panel\Keyboard PrintScreenKeyForSnippingEnabled,
// read only - Hallow Capture never changes it). Win+Shift+S and Win+V stay Windows'. In test mode no hotkey is ever registered.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace HallowCapture
{
    public struct Hotkey
    {
        public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8, NoRepeat = 0x4000;
        public uint Mods, Vk;
        public bool IsNone { get { return Vk == 0; } }
        public Hotkey(uint mods, uint vk) { Mods = mods; Vk = vk; }

        static readonly Dictionary<string, uint> Named = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase) {
            { "PrtSc", 0x2C }, { "PrintScreen", 0x2C }, { "Pause", 0x13 }, { "Space", 0x20 }, { "PageUp", 0x21 }, { "PageDown", 0x22 }, { "End", 0x23 }, { "Home", 0x24 },
            { "Left", 0x25 }, { "Up", 0x26 }, { "Right", 0x27 }, { "Down", 0x28 }, { "Insert", 0x2D }, { "Delete", 0x2E }, { "ScrollLock", 0x91 }, { "Enter", 0x0D }, { "Tab", 0x09 },
            { "Num0", 0x60 }, { "Num1", 0x61 }, { "Num2", 0x62 }, { "Num3", 0x63 }, { "Num4", 0x64 }, { "Num5", 0x65 }, { "Num6", 0x66 }, { "Num7", 0x67 }, { "Num8", 0x68 }, { "Num9", 0x69 },
        };
        // "Ctrl+Shift+PrtSc" -> hotkey; "" or unknown -> none
        public static Hotkey Parse(string text)
        {
            var h = new Hotkey();
            if (string.IsNullOrWhiteSpace(text)) return h;
            uint mods = 0; string key = null;
            foreach (var raw in text.Split('+'))
            {
                var p = raw.Trim(); if (p.Length == 0) continue;
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) mods |= Ctrl;
                else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= Alt;
                else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= Shift;
                else if (p.Equals("Win", StringComparison.OrdinalIgnoreCase)) mods |= Win;
                else if (key == null) key = p; else return new Hotkey();
            }
            var vk = VkOf(key); if (vk == 0) return new Hotkey();
            return new Hotkey(mods, vk);
        }
        public static uint VkOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            uint v; if (Named.TryGetValue(key, out v)) return v;
            if (key.Length == 1) { var c = char.ToUpperInvariant(key[0]); if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return c; return 0; }
            int f; if ((key[0] == 'F' || key[0] == 'f') && int.TryParse(key.Substring(1), out f) && f >= 1 && f <= 24) return (uint)(0x6F + f);
            return 0;
        }
        public static string KeyName(uint vk)
        {
            foreach (var kv in Named) if (kv.Value == vk && kv.Key != "PrintScreen") return kv.Key;
            if ((vk >= 'A' && vk <= 'Z') || (vk >= '0' && vk <= '9')) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            return null;
        }
        public override string ToString()
        {
            if (IsNone) return "";
            var k = KeyName(Vk); if (k == null) return "";
            var sb = new StringBuilder();
            if ((Mods & Ctrl) != 0) sb.Append("Ctrl+"); if ((Mods & Alt) != 0) sb.Append("Alt+"); if ((Mods & Shift) != 0) sb.Append("Shift+"); if ((Mods & Win) != 0) sb.Append("Win+");
            return sb.Append(k).ToString();
        }
        // from a WPF key press (the settings recorder); none for a lone modifier
        public static Hotkey FromKey(Key key, ModifierKeys mods)
        {
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.None) return new Hotkey();
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            if (KeyName(vk) == null) return new Hotkey();
            uint m = 0;
            if ((mods & ModifierKeys.Control) != 0) m |= Ctrl; if ((mods & ModifierKeys.Alt) != 0) m |= Alt; if ((mods & ModifierKeys.Shift) != 0) m |= Shift; if ((mods & ModifierKeys.Windows) != 0) m |= Win;
            return new Hotkey(m, vk);
        }
        // keys Windows keeps for itself (RegisterHotKey would fail, or worse, steal them): Win+Shift+S, Win+V, Win+PrtSc, Alt+PrtSc
        public static string ReservedReason(Hotkey h)
        {
            if (h.IsNone) return null;
            if (h.Mods == (Win | Shift) && h.Vk == 'S') return "Win+Shift+S is Windows' Snipping Tool";
            if (h.Mods == Win && h.Vk == 'V') return "Win+V is Windows' clipboard history";
            if ((h.Mods & Win) != 0) return "Windows keeps Win+ combinations for itself";
            if (h.Mods == Alt && h.Vk == 0x2C) return "Alt+PrtSc is Windows' copy of the active window";
            if (h.Mods == 0 && h.Vk != 0x2C && (h.Vk < 0x70 || h.Vk > 0x87) && h.Vk != 0x13 && h.Vk != 0x91) return "a key on its own would stop typing it - add Ctrl, Alt or Shift";
            return null;
        }
    }

    public static class Hotkeys
    {
        public static readonly string[] Actions = { "region", "window", "screen", "scroll", "record", "color", "ocr", "delayed", "history" };
        public static string Label(string action)
        {
            switch (action)
            {
                case "region": return "Capture a region"; case "window": return "Capture a window"; case "screen": return "Capture the screen";
                case "scroll": return "Scrolling capture"; case "record": return "Record a region (again: stop)";
                case "color": return "Pick a colour"; case "ocr": return "Copy text from a region (OCR)"; case "delayed": return "Delayed capture"; case "history": return "Clipboard history";
            }
            return action;
        }

        // Windows' "Use the Print screen key to open screen capture": true = on (the key opens the Snipping Tool), false = off.
        // Not set counts as on (Windows 11's default since 2023). Read only.
        public static Func<bool> PrintScreenOpensSnipping = ReadPrintScreenSetting;
        public static bool ReadPrintScreenSetting()
        {
            var e = Environment.GetEnvironmentVariable("HALLOW_CAPTURE_TEST_PRTSC");   // tests: "1" on, "0" off
            if (e == "1") return true; if (e == "0") return false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard"))
                {
                    var v = k == null ? null : k.GetValue("PrintScreenKeyForSnippingEnabled");
                    return v == null ? true : Convert.ToInt32(v) != 0;
                }
            }
            catch { return true; }
        }

        // the defaults for this PC: plain PrtSc for a region only when Windows doesn't use the key itself
        public static Dictionary<string, string> Defaults(bool printScreenOpensSnipping)
        {
            return new Dictionary<string, string> {
                { "region", printScreenOpensSnipping ? "Ctrl+PrtSc" : "PrtSc" },
                { "window", "Ctrl+Shift+PrtSc" },
                { "screen", "Ctrl+Alt+PrtSc" },
                { "color", "" }, { "ocr", "" }, { "delayed", "" }, { "scroll", "" }, { "record", "" },
                { "history", "Ctrl+Alt+V" },
            };
        }
        // the key in use for an action: the user's own choice, else this PC's default
        public static string Effective(CaptureSettings s, string action, bool printScreenOpensSnipping)
        {
            var own = s.Key(action); if (own != null) return own;
            string d; return Defaults(printScreenOpensSnipping).TryGetValue(action, out d) ? d : "";
        }
        public static Dictionary<string, string> All(CaptureSettings s, bool prtsc) { return Actions.ToDictionary(a => a, a => Effective(s, a, prtsc)); }

        [DllImport("user32.dll")] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder buf, int size, uint flags, IntPtr layout);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
        // Ctrl+Alt+<key> types a character on some keyboards (AltGr): never take it then
        public static bool TypesSomething(Hotkey h)
        {
            if ((h.Mods & (Hotkey.Ctrl | Hotkey.Alt)) != (Hotkey.Ctrl | Hotkey.Alt) || (h.Mods & Hotkey.Win) != 0) return false;
            try
            {
                var st = new byte[256]; st[0x11] = 0x80; st[0x12] = 0x80; if ((h.Mods & Hotkey.Shift) != 0) st[0x10] = 0x80;
                var sb = new StringBuilder(8);
                return ToUnicodeEx(h.Vk, 0, st, sb, sb.Capacity, 4, GetKeyboardLayout(0)) != 0;
            }
            catch { return false; }
        }
    }

    // registers the hotkeys on a message window; nothing at all in test mode
    public class HotkeyHost : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        readonly HwndSource src;
        readonly Dictionary<int, string> ids = new Dictionary<int, string>();
        public readonly List<string> Taken = new List<string>();   // "Ctrl+Alt+V (clipboard history)"
        public event Action<string> Pressed;
        public HotkeyHost()
        {
            if (Paths.TestMode) return;
            src = new HwndSource(new HwndSourceParameters("HallowCaptureHotkeys") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) });
            src.AddHook(Hook);
        }
        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            string a; if (msg == 0x0312 && ids.TryGetValue(wp.ToInt32(), out a)) { handled = true; var p = Pressed; if (p != null) p(a); }
            return IntPtr.Zero;
        }
        public void Apply(Dictionary<string, string> keys)
        {
            Clear(); Taken.Clear();
            if (src == null) return;
            int id = 1;
            foreach (var kv in keys)
            {
                var hk = Hotkey.Parse(kv.Value); if (hk.IsNone) continue;
                if (Hotkey.ReservedReason(hk) != null || Hotkeys.TypesSomething(hk)) { Taken.Add(hk + " (" + Hotkeys.Label(kv.Key).ToLowerInvariant() + ")"); continue; }
                if (RegisterHotKey(src.Handle, id, hk.Mods | Hotkey.NoRepeat, hk.Vk)) ids[id] = kv.Key;
                else Taken.Add(hk + " (" + Hotkeys.Label(kv.Key).ToLowerInvariant() + ")");
                id++;
            }
        }
        public void Clear() { if (src != null) foreach (var id in ids.Keys) UnregisterHotKey(src.Handle, id); ids.Clear(); }
        public void Dispose() { Clear(); if (src != null) src.Dispose(); }
    }
}
