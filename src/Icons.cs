// Hallow Capture - Font Awesome icons (path data in Icons.g.cs). Buttons get their icon from their label,
// so a label that changes ("Pause history" -> "Resume history") changes its icon too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowCapture
{
    public static partial class Icons
    {
        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();

        // exact label -> icon
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Region", "crop-simple" }, { "Window", "window-maximize" }, { "Screen", "display" }, { "All screens", "desktop" }, { "Delayed", "stopwatch" },
            { "Text (OCR)", "font" }, { "OCR", "font" }, { "Colour", "droplet" }, { "History", "clipboard" }, { "Clipboard history", "clipboard" },
            { "Copy", "copy" }, { "Save", "floppy-disk" }, { "Save as...", "floppy-disk" }, { "Edit", "pen" }, { "Pin", "thumbtack" }, { "Delete", "trash-can" },
            { "x", "xmark" }, { "Close", "xmark" }, { "OK", "check" }, { "Done", "check" }, { "Cancel", "xmark" },
            { "Crop", "crop-simple" }, { "Arrow", "tool-arrow" }, { "Rectangle", "tool-rect" }, { "Highlighter", "tool-highlighter" }, { "Text", "font" },
            { "Step", "tool-step" }, { "Blur", "eye-slash" }, { "Pixelate", "table-cells" }, { "Undo", "rotate-left" }, { "Redo", "arrow-rotate-right" },
            { "Settings", "gear" }, { "Open folder", "folder-open" }, { "Change...", "folder-open" }, { "Paste", "clipboard" }, { "Paste as plain text", "file-lines" },
            { "Favourite", "star" }, { "Pause history", "pause" }, { "Resume history", "play" }, { "Clear all...", "broom" }, { "Reset", "rotate-left" },
            { "Check for updates", "arrows-rotate" }, { "Updating...", "spinner" }, { "Show details", "eye" }, { "Crash reports", "folder-open" },
            { "Open Windows keyboard settings", "arrow-up-right-from-square" }, { "Open Hallow Guard", "shield-halved" }, { "Quit", "power-off" },
            { "Scrolling", "arrows-up-down" }, { "Record", "video" }, { "Stop", "circle-stop" }, { "Play", "film" }, { "Show in folder", "folder-open" },
            { "Hide e-mails / numbers", "user-secret" }, { "Paste as file", "file-export" }, { "Copy file", "copy" },
            { "Library", "image" }, { "Copy for Discord", "discord" }, { "Edit in Hallow Paint", "pen-to-square" }, { "Open", "arrow-up-right-from-square" },
            { "More", "ellipsis" }, { "Open history", "clipboard" },
            { "Highlight box", "tool-box" }, { "Text label", "tool-label" }, { "Save as", "floppy-disk" }, { "Copy path", "link" },   // 1.4
            { "Trim / GIF", "scissors" }, { "Save GIF", "film" }, { "Save video", "video" }, { "System sound", "volume-high" }, { "Microphone", "microphone" },
        };
        static readonly string[][] Prefixes = { new[] { "Update", "download" } };
        public static string ForLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string n; if (Labels.TryGetValue(label.Trim(), out n)) return n;
            foreach (var p in Prefixes) if (label.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1];
            return null;
        }
        public static bool Has(string name) { return name != null && Data.ContainsKey(name); }

        public static Geometry Get(string name)
        {
            if (name == null) return null;
            Geometry g;
            if (!cache.TryGetValue(name, out g))
            {
                string d; if (!Data.TryGetValue(name, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); cache[name] = g;
            }
            return g;
        }

        // A standalone icon.
        public static FrameworkElement Make(string name, double size, Brush fill)
        {
            return new Path { Data = Get(name), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, SnapsToDevicePixels = true };
        }
        // Icon + text for places that aren't styled buttons.
        public static FrameworkElement WithText(string name, string text, double size, Brush fill)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Make(name, size, fill); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic); sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }
    }

    // Used by the button styles in Theme.xaml.
    public class IconConv : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.Get(Icons.ForLabel(v as string)); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.ForLabel(v as string) != null ? Visibility.Visible : Visibility.Collapsed; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconGap : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { var s = v as string; return s != null && s.Length > 1 ? new Thickness(0, 0, 7, 0) : new Thickness(0); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class LabelVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { var s = v as string; return s != null && s.Length == 1 && Icons.ForLabel(s) != null ? Visibility.Collapsed : Visibility.Visible; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
