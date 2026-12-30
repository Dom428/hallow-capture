// Hallow Capture 1.8 tests: the icon bar on the left (Graphite). Windows are built and drawn to a picture in the test folder, never shown.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New18()
        {
            var app = Application.Current;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(app); var look = light ? "light" : "dark";
                var c = new Controller(false); var w = new MainWindow(c); w.Refresh();
                int pages = 0, icons = 0, named = 0, open = 0; double last = 0, room = 0, bottom = 0, height = 0; var file = Path.Combine(Dir, "rail18-" + look + ".png");
                Snap.Save(w, file, w.MinWidth, w.MinHeight - 40, v =>
                {
                    var rail = Find18<Rail>(v); rail.Fit(); rail.UpdateLayout(); height = rail.ActualHeight; room = height - rail.End.ActualHeight;
                    var bs = rail.Pages.Children.OfType<RailButton>().ToList(); var end = rail.End.Children.OfType<RailButton>().ToList(); var all = bs.Concat(end).ToList();
                    pages = bs.Count; icons = all.Count(b => b.Icon != null); named = all.Count(b => !string.IsNullOrEmpty(AutomationProperties.GetName(b)) && b.ToolTip != null);
                    last = bs.Last().TranslatePoint(new Point(0, bs.Last().ActualHeight), rail).Y; bottom = end.Last().TranslatePoint(new Point(0, end.Last().ActualHeight), rail).Y;
                    foreach (var p in MainWindow.Pages) { w.Page = p; if (all.Count(b => b.IsChecked == true) == 1 && (string)all.First(b => b.IsChecked == true).Content == (p == "settings" ? "Settings" : p.ToUpperInvariant())) open++; }
                });
                made.Add(file);
                Ok(pages == MainWindow.Pages.Length - 1 && icons == pages + 3 && named == icons, "1.8 icon bar (" + look + "): every page, Library, More and Settings have an icon, a name and a tooltip");
                Ok(last > 100 && last <= room && bottom <= height, "1.8 icon bar (" + look + "): all fit at the smallest window (" + Math.Round(last) + " of " + Math.Round(room) + ")");
                Ok(open == MainWindow.Pages.Length, "1.8 icon bar (" + look + "): only the open page is marked");
                w.CloseForReal();
            }
            Look.IsLight = false; Program.LoadTheme(app);
        }
        static T Find18<T>(DependencyObject d) where T : DependencyObject
        {
            if (d is T) return (T)d;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var r = Find18<T>(VisualTreeHelper.GetChild(d, i)); if (r != null) return r; }
            return null;
        }
    }
}
