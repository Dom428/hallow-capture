// Hallow Capture - the clipboard history popup (Ctrl+Alt+V by default). Type to search, arrows to move, Enter pastes into the window you
// were in, Shift+Enter pastes as plain text, Ctrl+Enter pastes a picture as a file, Ctrl+1..9 pastes the first nine at once, Delete
// removes, Ctrl+P pins, Esc closes. Each row shows the app it was copied from (its icon - never anything from that app) and when.
// Copies that are the same (text ignoring case and spacing, the same files or picture) are one row with a count. Nothing here leaves
// this PC.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    public class ClipPopup : Window
    {
        public Func<string, List<ClipGroup>> Groups;
        public Func<ClipItem, BitmapSource> Thumb;
        public Func<ClipItem, ImageSource> SourceIcon;   // the source app's icon (null = a plain kind icon)
        public Action<ClipItem, bool> Paste;     // (item, plain text)
        public Action<ClipItem> PasteFile;       // a picture as a PNG file
        public Action<ClipItem> Delete, TogglePin;
        public Func<bool> AskClear;              // asks first; true = cleared
        public Func<bool> Paused; public Action<bool> SetPaused;
        public Action<string> ExcludeApp;        // 1.6: never keep copies from this item's app again
        public Func<DateTime> Now = () => DateTime.UtcNow;
        readonly TextBox search = new TextBox();
        readonly ListBox list = new ListBox();
        readonly TextBlock empty = new TextBlock();
        Button pauseBtn; TextBlock pausedNote; FrameworkElement lastStar;
        readonly Dictionary<string, BitmapSource> thumbs = new Dictionary<string, BitmapSource>();
        bool closing;

        public ClipPopup()
        {
            Title = "Hallow Capture - Clipboard history"; Width = 470; Height = 580; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Topmost = true; ShowInTaskbar = false; Background = Brushes.Transparent; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5; Foreground = Ui.Res("Text");
            Content = Build();
            Deactivated += (s, e) => { if (!closing && !Snap.On) { closing = true; Close(); } };
            PreviewKeyDown += Keys;
            search.TextChanged += (s, e) => Fill();
            Loaded += (s, e) => { Fill(); search.Focus(); };
        }
        FrameworkElement Build()
        {
            var root = new DockPanel();
            // 1.3: a quiet header (small capitals, ghost buttons) over the search box, like Hallow Hub's quick launcher
            var top = new DockPanel { Margin = new Thickness(4, 0, 0, 8) };
            pauseBtn = Ui.GhostIcon("Pause history", "Pause history (nothing new is kept until you resume)", () => { if (SetPaused != null && Paused != null) { SetPaused(!Paused()); MarkPaused(); } });
            pauseBtn.Margin = new Thickness(2, 0, 0, 0); DockPanel.SetDock(pauseBtn, Dock.Right);
            var clear = Ui.GhostIcon("Clear all...", "Clear the history (pinned items stay)", () => { if (AskClear != null && AskClear()) Fill(); }); clear.Margin = new Thickness(2, 0, 0, 0); DockPanel.SetDock(clear, Dock.Right);
            top.Children.Add(pauseBtn); top.Children.Add(clear);
            top.Children.Add(new TextBlock { Text = "CLIPBOARD HISTORY", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var sg = new Grid();
            search.Style = Ui.St("Search"); sg.Children.Add(search);
            var ph = new TextBlock { Text = "Search your clipboard history", Foreground = Ui.Res("Muted"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 0, 0) };
            search.TextChanged += (s, e) => ph.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            sg.Children.Add(ph);
            var mg = Icons.Make("magnifying-glass", 13, Ui.Res("Muted")); mg.HorizontalAlignment = HorizontalAlignment.Left; mg.Margin = new Thickness(12, 0, 0, 0); mg.IsHitTestVisible = false; sg.Children.Add(mg);
            head.Children.Add(sg);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            pausedNote = new TextBlock { Text = "History is paused - new copies aren't kept.", Foreground = Pal.B("#FFB060"), FontSize = 11.5, Margin = new Thickness(2, 0, 0, 8), Visibility = Visibility.Collapsed };
            DockPanel.SetDock(pausedNote, Dock.Top); root.Children.Add(pausedNote);
            var foot = new TextBlock { Foreground = Ui.Res("Muted"), FontSize = 11, Margin = new Thickness(4, 10, 4, 0), TextWrapping = TextWrapping.Wrap,
                Text = "Enter paste  ·  Shift+Enter plain text  ·  Ctrl+Enter picture as a file  ·  Ctrl+1-9 quick paste  ·  Ctrl+P pin  ·  Del delete  ·  Esc close" };
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
            list.Background = Brushes.Transparent; list.BorderThickness = new Thickness(0); list.Padding = new Thickness(0);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.ItemContainerStyle = ItemStyle();
            list.MouseDoubleClick += (s, e) => { var it = Selected; if (it != null && Paste != null) { closing = true; Paste(it, false); } };
            empty.Foreground = Ui.Res("Muted"); empty.TextWrapping = TextWrapping.Wrap; empty.Margin = new Thickness(6, 20, 6, 0); empty.TextAlignment = TextAlignment.Center;
            var g = new Grid(); g.Children.Add(list); g.Children.Add(empty);
            root.Children.Add(g);
            // 1.3: a soft panel with a hairline - no accent frame
            return new Border { Background = Ui.Res("Bg"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 10, 12, 12), Child = root, Margin = new Thickness(6) };
        }
        // 1.3: rows without lines - a hover fill, and the picked row one step lighter with a short accent bar
        static Style ItemStyle()
        {
            var st = new Style(typeof(ListBoxItem));
            st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            st.Setters.Add(new Setter(Control.ForegroundProperty, Ui.Res("Text")));   // 1.3: the row text followed the system colour (black) in dark mode
            st.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 0, 0, 2)));
            st.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            var t = new ControlTemplate(typeof(ListBoxItem));
            var g = new FrameworkElementFactory(typeof(Grid));
            var b = new FrameworkElementFactory(typeof(Border)); b.Name = "bd";
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            b.SetValue(Border.BackgroundProperty, Brushes.Transparent); b.SetValue(Border.PaddingProperty, new Thickness(10, 8, 10, 8));
            b.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var bar = new FrameworkElementFactory(typeof(Border)); bar.Name = "bar";
            bar.SetValue(FrameworkElement.WidthProperty, 3.0); bar.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left); bar.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 9, 0, 9));
            bar.SetValue(Border.CornerRadiusProperty, new CornerRadius(1.5)); bar.SetValue(Border.BackgroundProperty, Accent.Brush); bar.SetValue(UIElement.VisibilityProperty, Visibility.Hidden);
            g.AppendChild(b); g.AppendChild(bar);
            t.VisualTree = g;
            var sel = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            sel.Setters.Add(new Setter(Border.BackgroundProperty, Pal.B("#1F2329"), "bd")); sel.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "bar"));
            var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, Pal.B("#16191D"), "bd"));
            t.Triggers.Add(hov); t.Triggers.Add(sel);
            st.Setters.Add(new Setter(Control.TemplateProperty, t));
            return st;
        }
        ClipGroup SelectedGroup { get { var li = list.SelectedItem as ListBoxItem; return li == null ? null : li.Tag as ClipGroup; } }
        ClipItem Selected { get { var g = SelectedGroup; return g == null ? null : g.Item; } }
        ClipGroup At(int i) { if (i < 0 || i >= list.Items.Count) return null; return ((ListBoxItem)list.Items[i]).Tag as ClipGroup; }

        public void Fill()
        {
            MarkPaused();
            var keep = Selected; var groups = Groups == null ? new List<ClipGroup>() : Groups(search.Text);
            list.Items.Clear();
            for (int i = 0; i < groups.Count; i++)
            {
                var li = new ListBoxItem { Tag = groups[i], Content = Row(groups[i], i) }; li.ContextMenu = Menu(groups[i]); list.Items.Add(li);
                // 1.3: the pin star of an unpinned row only shows on the row under the mouse or the picked one
                if (!groups[i].Pinned && lastStar != null)
                {
                    var st = lastStar; st.Opacity = 0;
                    li.MouseEnter += (s, e) => st.Opacity = 1; li.MouseLeave += (s, e) => st.Opacity = li.IsSelected ? 1 : 0;
                    li.Selected += (s, e) => st.Opacity = 1; li.Unselected += (s, e) => st.Opacity = li.IsMouseOver ? 1 : 0;
                }
            }
            empty.Text = groups.Count > 0 ? "" : string.IsNullOrWhiteSpace(search.Text) ? "Nothing here yet. Copy something and it shows up here - text, pictures and files.\n\nPassword managers' copies and anything an app marks private are never kept." : "Nothing matches “" + search.Text.Trim() + "”.";
            empty.Visibility = groups.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            int idx = keep == null ? -1 : groups.FindIndex(g => g.All.Any(i => i.Id == keep.Id));
            if (list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, idx); list.ScrollIntoView(list.SelectedItem); }
        }
        ContextMenu Menu(ClipGroup g)
        {
            var m = new ContextMenu(); var it = g.Item;
            Action<string, string, Action> add = (h, key, a) => { var mi = new MenuItem { Header = h, InputGestureText = key }; mi.Click += (s, e) => a(); m.Items.Add(mi); };
            add("Paste", "Enter", () => { if (Paste != null) { closing = true; Paste(it, false); } });
            if (it.Kind != "image") add("Paste as plain text", "Shift+Enter", () => { if (Paste != null) { closing = true; Paste(it, true); } });
            if (it.Kind == "image") add("Paste as file", "Ctrl+Enter", () => { if (PasteFile != null) { closing = true; PasteFile(it); } });
            m.Items.Add(new Separator());
            add(g.Pinned ? "Unpin" : "Pin", "Ctrl+P", () => { if (TogglePin != null) { TogglePin(it); Fill(); } });
            add(g.All.Count > 1 ? "Delete all " + g.All.Count : "Delete", "Del", () => DeleteGroup(g));
            // 1.6: never keep this app's copies (not offered for Hallow Capture itself - its own pictures)
            if (ExcludeApp != null && !string.IsNullOrEmpty(it.Source) && it.Source != "hallowcapture")
            {
                m.Items.Add(new Separator());
                var src = it.Source; add("Never keep copies from " + AppLabel(src), "", () => { ExcludeApp(src); Fill(); });
            }
            return m;
        }
        // "msedge" -> "Msedge" (the process name, as Task Manager shows it - no guessing at product names)
        public static string AppLabel(string process) { return string.IsNullOrEmpty(process) ? "" : char.ToUpperInvariant(process[0]) + process.Substring(1); }
        void DeleteGroup(ClipGroup g) { if (Delete == null || g == null) return; int i = list.SelectedIndex; foreach (var x in g.All.ToList()) Delete(x); Fill(); if (list.Items.Count > 0) list.SelectedIndex = Math.Max(0, Math.Min(i, list.Items.Count - 1)); }
        void MarkPaused()
        {
            var p = Paused != null && Paused();
            if (pauseBtn != null) { pauseBtn.Content = p ? "Resume history" : "Pause history"; pauseBtn.ToolTip = p ? "Resume history" : "Pause history (nothing new is kept until you resume)"; }
            if (pausedNote != null) pausedNote.Visibility = p ? Visibility.Visible : Visibility.Collapsed;
        }
        FrameworkElement Row(ClipGroup grp, int index)
        {
            var it = grp.Item;
            var g = new DockPanel();
            // right: copies, when, pin
            var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0) };
            if (grp.Copies > 1)
            {
                var badge = new Border { Background = Pal.Tint(0x40, "#454C56"), CornerRadius = new CornerRadius(9), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Copied " + grp.Copies + " times" + (grp.All.Count > 1 ? " (" + grp.All.Count + " similar copies shown as one)" : ""), Child = new TextBlock { Text = "×" + grp.Copies, FontSize = 10.5, Foreground = Ui.Res("Muted") } };
                side.Children.Add(badge);
            }
            var when = new TextBlock { Text = When(it.Time), Foreground = Ui.Res("Muted"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, ToolTip = it.Time.ToLocalTime().ToString("dddd d MMMM yyyy, HH:mm") };
            side.Children.Add(when);
            var star = Icons.Make("star", 12, grp.Pinned ? Accent.Brush : Ui.Res("Muted")); lastStar = star; star.Margin = new Thickness(8, 0, 0, 0); star.Cursor = Cursors.Hand; star.VerticalAlignment = VerticalAlignment.Center;
            star.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (TogglePin != null) { TogglePin(it); Fill(); } };
            ((FrameworkElement)star).ToolTip = grp.Pinned ? "Pinned - kept until you unpin it (Ctrl+P)" : "Pin (Ctrl+P)";
            side.Children.Add(star);
            DockPanel.SetDock(side, Dock.Right); g.Children.Add(side);
            // left: the quick-paste number and the source app's icon
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 9, 0) };
            left.Children.Add(new TextBlock { Text = index < 9 ? (index + 1).ToString() : "", Width = 11, FontSize = 10.5, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, ToolTip = index < 9 ? "Ctrl+" + (index + 1) + " pastes this" : null });
            ImageSource app = null; try { if (SourceIcon != null) app = SourceIcon(it); } catch { }
            FrameworkElement icon;
            if (app != null) { icon = new Image { Source = app, Width = 16, Height = 16 }; RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality); }
            else icon = Icons.Make(it.Kind == "image" ? "image" : it.Kind == "files" ? "file" : "file-lines", 14, Ui.Res("Muted"));
            icon.VerticalAlignment = VerticalAlignment.Center; icon.ToolTip = string.IsNullOrEmpty(it.Source) ? "Copied from an unknown app" : "Copied from " + AppName(it.Source);
            left.Children.Add(icon);
            DockPanel.SetDock(left, Dock.Left); g.Children.Add(left);
            if (it.Kind == "image")
            {
                var sp = new StackPanel();
                BitmapSource th = null;
                if (!thumbs.TryGetValue(it.Id, out th) && Thumb != null) { try { th = Thumb(it); } catch { } thumbs[it.Id] = th; }
                if (th != null) { var ti = new Image { Source = th, MaxHeight = 90, MaxWidth = 290, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4) }; Ui.Round(ti, 8); sp.Children.Add(ti); }
                sp.Children.Add(new TextBlock { Text = it.Preview + "   ·   Ctrl+Enter pastes it as a file", Foreground = Ui.Res("Muted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
                g.Children.Add(sp);
            }
            else
            {
                var tb = new TextBlock { Text = it.Preview, TextWrapping = TextWrapping.Wrap, MaxHeight = 52, TextTrimming = TextTrimming.CharacterEllipsis };
                if (it.Secret) tb.ToolTip = "Looks like a password or code - forgotten a minute after it was copied";
                g.Children.Add(tb);
            }
            return g;
        }
        // "notepad" -> "Notepad", "msedge" -> "Edge"
        public static string AppName(string process)
        {
            if (string.IsNullOrEmpty(process)) return "an unknown app";
            switch (process.ToLowerInvariant()) { case "msedge": return "Edge"; case "chrome": return "Chrome"; case "firefox": return "Firefox"; case "code": return "VS Code"; case "winword": return "Word"; case "excel": return "Excel"; case "explorer": return "File Explorer"; case "hallowcapture": return "Hallow Capture"; }
            return char.ToUpperInvariant(process[0]) + process.Substring(1);
        }
        // "now", "5 min · 14:03", "Yesterday 09:12", "Mon 18:40", "3 Nov"
        public string When(DateTime utc)
        {
            var d = Now() - utc; var local = utc.ToLocalTime(); var today = Now().ToLocalTime().Date;
            if (d.TotalSeconds < 60) return "now";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + " min · " + local.ToString("HH:mm");
            if (local.Date == today) return local.ToString("HH:mm");
            if (local.Date == today.AddDays(-1)) return "Yesterday " + local.ToString("HH:mm");
            if (d.TotalDays < 7) return local.ToString("ddd HH:mm");
            return local.ToString("d MMM");
        }
        void Keys(object s, KeyEventArgs e)
        {
            var it = Selected; var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (e.Key == Key.Escape) { e.Handled = true; closing = true; Close(); return; }
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                e.Handled = true; if (list.Items.Count == 0) return;
                list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + (e.Key == Key.Down ? 1 : -1))); list.ScrollIntoView(list.SelectedItem); return;
            }
            if (e.Key == Key.PageDown || e.Key == Key.PageUp) { e.Handled = true; if (list.Items.Count == 0) return; list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + (e.Key == Key.PageDown ? 6 : -6))); list.ScrollIntoView(list.SelectedItem); return; }
            if (e.Key == Key.Enter)
            {
                e.Handled = true; if (it == null) return;
                if (ctrl && it.Kind == "image") { if (PasteFile != null) { closing = true; PasteFile(it); } return; }
                if (Paste != null) { closing = true; Paste(it, (Keyboard.Modifiers & ModifierKeys.Shift) != 0); }
                return;
            }
            // Ctrl+1..9: paste that row straight away
            int n = QuickIndex(e.Key);
            if (ctrl && n >= 0) { e.Handled = true; var g = At(n); if (g != null && Paste != null) { closing = true; Paste(g.Item, false); } return; }
            if (e.Key == Key.Delete && it != null && (search.CaretIndex >= search.Text.Length)) { e.Handled = true; DeleteGroup(SelectedGroup); return; }
            if (ctrl && e.Key == Key.P && it != null) { e.Handled = true; if (TogglePin != null) { TogglePin(it); Fill(); } return; }
        }
        public static int QuickIndex(Key k)
        {
            if (k >= Key.D1 && k <= Key.D9) return k - Key.D1;
            if (k >= Key.NumPad1 && k <= Key.NumPad9) return k - Key.NumPad1;
            return -1;
        }
        // for the tests and --snap: what Ctrl+n would paste
        public ClipItem QuickItem(int n) { var g = At(n); return g == null ? null : g.Item; }
        public int Rows { get { return list.Items.Count; } }
        public void CloseQuietly() { closing = true; try { Close(); } catch { } }
        // near the pointer, kept inside that monitor's work area - placed in real pixels, so it lands right on a monitor with another scale
        public void PlaceNearPx(int x, int y)
        {
            var m = Native.MonitorAtPoint(x, y); double k = m.Scale;
            int w = (int)Math.Round(Width * k), h = (int)Math.Round(Height * k), pad = (int)(8 * k);
            int l = Math.Max(m.Work.X + pad, Math.Min(m.Work.Right - w - pad, x - w / 2)), t = Math.Max(m.Work.Y + pad, Math.Min(m.Work.Bottom - h - pad, y - (int)(40 * k)));
            WindowStartupLocation = WindowStartupLocation.Manual; Left = -32000; Top = -32000;
            SourceInitialized += (s, e) => WinFlags.MovePx(this, l, t);
        }
    }
}
