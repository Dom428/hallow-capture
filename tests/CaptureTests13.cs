// Hallow Capture 1.3 tests: the calmer look. The theme has Hallow Hub's styles in light and dark, the main window has its text tabs
// and every page, and the clipboard popup's rows use the theme's text colour. Windows are built but never shown; the controller is
// the test-mode one (memory clipboard, no hotkeys).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New13()
        {
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(app);
                var keys = new[] { "Tab", "Ghost", "Pill", "Tool", "Tile", "AccentTile", "SbThumb" };
                var missing = keys.Where(k => app.TryFindResource(k) == null).ToList();
                Ok(missing.Count == 0 && app.TryFindResource(typeof(ScrollBar)) != null, "1.3 theme (" + (light ? "light" : "dark") + "): Tab, Ghost, Pill, Tool, Tile styles and slim scroll bars" + (missing.Count > 0 ? " - missing " + string.Join(", ", missing) : ""));
            }
            Look.IsLight = false; Program.LoadTheme(app);

            var c = new Controller(false);
            var w = new MainWindow(c); w.Refresh();
            var texts = new List<string>(); Texts13(w, texts);
            Ok(new[] { "CAPTURE", "SCREENSHOTS", "HOTKEYS", "CLIPBOARD" }.All(texts.Contains) && texts.Contains("Library"), "1.3 main window: text tabs and Library on top");
            bool all = true;
            foreach (var p in MainWindow.Pages) { w.Page = p; all &= w.Page == p; }
            w.Page = "nope"; all &= w.Page == "capture";
            Ok(all, "1.3 main window: every page opens (an unknown one falls back to Capture)");
            w.Page = "hotkeys"; texts.Clear(); Texts13(w, texts);
            Ok(texts.Contains("HOTKEYS") && texts.Any(t => t.StartsWith("The Print Screen key")), "1.3 main window: the Hotkeys page has the hotkeys and the Print Screen note");
            w.FitTo(640); w.FitTo(900);
            w.CloseForReal();

            var pop = new ClipPopup();
            var fg = pop.Content == null ? null : FindList(pop as DependencyObject);
            var st = fg == null ? null : fg.ItemContainerStyle;
            var setter = st == null ? null : st.Setters.OfType<Setter>().FirstOrDefault(s => s.Property == Control.ForegroundProperty);
            Ok(setter != null && setter.Value == Ui.Res("Text"), "1.3 clipboard popup: rows use the theme's text colour (they were system black in dark mode)");
            pop.CloseQuietly();
        }
        // the words on a window: text blocks and plain-string button / tab contents
        static void Texts13(DependencyObject d, List<string> into)
        {
            if (d == null) return; var t = d as TextBlock; if (t != null) into.Add(t.Text);
            var cc = d as ContentControl; if (cc != null && cc.Content is string) into.Add((string)cc.Content);
            foreach (var o in LogicalTreeHelper.GetChildren(d)) Texts13(o as DependencyObject, into);
        }
        static ListBox FindList(DependencyObject d)
        {
            if (d == null) return null; var l = d as ListBox; if (l != null) return l;
            foreach (var o in LogicalTreeHelper.GetChildren(d)) { var r = FindList(o as DependencyObject); if (r != null) return r; }
            return null;
        }
    }
}
