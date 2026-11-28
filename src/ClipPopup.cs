// Hallow Capture - the clipboard history popup (Ctrl+Alt+V by default). Type to search, arrows to move, Enter pastes into the window you
// were in, Shift+Enter pastes as plain text, Delete removes an item, Ctrl+P pins it, Esc closes. Nothing here leaves this PC.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    public class ClipPopup : Window
    {
        public Func<string, List<ClipItem>> View;
        public Func<ClipItem, BitmapSource> Thumb;
        public Action<ClipItem, bool> Paste;     // (item, plain text)
        public Action<ClipItem> Delete, TogglePin;
        public Func<bool> AskClear;              // asks first; true = cleared
        public Func<bool> Paused; public Action<bool> SetPaused;
        public Func<DateTime> Now = () => DateTime.UtcNow;
        readonly TextBox search = new TextBox();
        readonly ListBox list = new ListBox();
        readonly TextBlock empty = new TextBlock();
        Button pauseBtn; TextBlock pausedNote;
        readonly Dictionary<string, BitmapSource> thumbs = new Dictionary<string, BitmapSource>();
        bool closing;

        public ClipPopup()
        {
            Title = "Hallow Capture - Clipboard history"; Width = 460; Height = 560; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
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
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            pauseBtn = Ui.IconBtn("Pause history", "Pause history (nothing new is kept until you resume)", () => { if (SetPaused != null && Paused != null) { SetPaused(!Paused()); MarkPaused(); } });
            pauseBtn.Margin = new Thickness(4, 0, 0, 0); DockPanel.SetDock(pauseBtn, Dock.Right);
            var clear = Ui.IconBtn("Clear all...", "Clear the history (pinned items stay)", () => { if (AskClear != null && AskClear()) Fill(); }); clear.Margin = new Thickness(4, 0, 0, 0); DockPanel.SetDock(clear, Dock.Right);
            head.Children.Add(pauseBtn); head.Children.Add(clear);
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
            var foot = new TextBlock { Text = "Enter paste  ·  Shift+Enter plain text  ·  Ctrl+P pin  ·  Del delete  ·  Esc close", Foreground = Ui.Res("Muted"), FontSize = 11, Margin = new Thickness(2, 10, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
            list.Background = Brushes.Transparent; list.BorderThickness = new Thickness(0); list.Padding = new Thickness(0);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.ItemContainerStyle = ItemStyle();
            list.MouseDoubleClick += (s, e) => { var it = Selected; if (it != null && Paste != null) Paste(it, false); };
            empty.Foreground = Ui.Res("Muted"); empty.TextWrapping = TextWrapping.Wrap; empty.Margin = new Thickness(6, 20, 6, 0); empty.TextAlignment = TextAlignment.Center;
            var g = new Grid(); g.Children.Add(list); g.Children.Add(empty);
            root.Children.Add(g);
            return new Border { Background = Ui.Res("Bg"), BorderBrush = Accent.Brush, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14), Child = root, Margin = new Thickness(6) };
        }
        static Style ItemStyle()
        {
            var st = new Style(typeof(ListBoxItem));
            st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            st.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 0, 0, 6)));
            st.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            var t = new ControlTemplate(typeof(ListBoxItem));
            var b = new FrameworkElementFactory(typeof(Border)); b.Name = "bd";
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(9)); b.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            b.SetValue(Border.BackgroundProperty, Ui.Res("Panel")); b.SetValue(Border.BorderBrushProperty, Ui.Res("Line")); b.SetValue(Border.PaddingProperty, new Thickness(10, 8, 10, 8));
            b.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            t.VisualTree = b;
            var sel = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            sel.Setters.Add(new Setter(Border.BorderBrushProperty, Accent.Brush, "bd")); sel.Setters.Add(new Setter(Border.BackgroundProperty, Pal.B("#2E2639"), "bd"));
            var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hov.Setters.Add(new Setter(Border.BackgroundProperty, Pal.B("#2A2333"), "bd"));
            t.Triggers.Add(hov); t.Triggers.Add(sel);
            st.Setters.Add(new Setter(Control.TemplateProperty, t));
            return st;
        }
        ClipItem Selected { get { var li = list.SelectedItem as ListBoxItem; return li == null ? null : li.Tag as ClipItem; } }

        public void Fill()
        {
            MarkPaused();
            var keep = Selected; var items = View == null ? new List<ClipItem>() : View(search.Text);
            list.Items.Clear();
            foreach (var it in items) list.Items.Add(new ListBoxItem { Tag = it, Content = Row(it) });
            empty.Text = items.Count > 0 ? "" : string.IsNullOrWhiteSpace(search.Text) ? "Nothing here yet. Copy something and it shows up here - text, pictures and files.\n\nPassword managers' copies and anything an app marks private are never kept." : "Nothing matches “" + search.Text.Trim() + "”.";
            empty.Visibility = items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            int idx = keep == null ? -1 : items.FindIndex(i => i.Id == keep.Id);
            if (list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, idx); list.ScrollIntoView(list.SelectedItem); }
        }
        void MarkPaused()
        {
            var p = Paused != null && Paused();
            if (pauseBtn != null) { pauseBtn.Content = p ? "Resume history" : "Pause history"; pauseBtn.ToolTip = p ? "Resume history" : "Pause history (nothing new is kept until you resume)"; }
            if (pausedNote != null) pausedNote.Visibility = p ? Visibility.Visible : Visibility.Collapsed;
        }
        FrameworkElement Row(ClipItem it)
        {
            var g = new DockPanel();
            var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0) };
            side.Children.Add(new TextBlock { Text = Ago(it.Time), Foreground = Ui.Res("Muted"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            var star = Icons.Make("star", 12, it.Pinned ? Accent.Brush : Ui.Res("Line")); star.Margin = new Thickness(8, 0, 0, 0); star.Cursor = Cursors.Hand; star.VerticalAlignment = VerticalAlignment.Center;
            star.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (TogglePin != null) { TogglePin(it); Fill(); } };
            ((FrameworkElement)star).ToolTip = it.Pinned ? "Pinned - kept until you unpin it (Ctrl+P)" : "Pin (Ctrl+P)";
            side.Children.Add(star);
            DockPanel.SetDock(side, Dock.Right); g.Children.Add(side);
            var icon = Icons.Make(it.Kind == "image" ? "image" : it.Kind == "files" ? "file" : "file-lines", 13, Ui.Res("Muted")); icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new Thickness(0, 2, 9, 0);
            DockPanel.SetDock(icon, Dock.Left); g.Children.Add(icon);
            if (it.Kind == "image")
            {
                var sp = new StackPanel();
                BitmapSource th = null;
                if (!thumbs.TryGetValue(it.Id, out th) && Thumb != null) { try { th = Thumb(it); } catch { } thumbs[it.Id] = th; }
                if (th != null) sp.Children.Add(new Image { Source = th, MaxHeight = 90, MaxWidth = 300, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4) });
                sp.Children.Add(new TextBlock { Text = it.Preview, Foreground = Ui.Res("Muted"), FontSize = 11 });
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
        string Ago(DateTime utc)
        {
            var d = Now() - utc;
            if (d.TotalSeconds < 60) return "now";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + " min";
            if (d.TotalHours < 24) return (int)d.TotalHours + " h";
            if (d.TotalDays < 7) return (int)d.TotalDays + " d";
            return utc.ToLocalTime().ToString("d MMM");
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
            if (e.Key == Key.Enter) { e.Handled = true; if (it != null && Paste != null) { closing = true; Paste(it, (Keyboard.Modifiers & ModifierKeys.Shift) != 0); } return; }
            if (e.Key == Key.Delete && it != null && (search.CaretIndex >= search.Text.Length)) { e.Handled = true; if (Delete != null) { int i = list.SelectedIndex; Delete(it); Fill(); if (list.Items.Count > 0) list.SelectedIndex = Math.Min(i, list.Items.Count - 1); } return; }
            if (ctrl && e.Key == Key.P && it != null) { e.Handled = true; if (TogglePin != null) { TogglePin(it); Fill(); } return; }
        }
        public void CloseQuietly() { closing = true; try { Close(); } catch { } }
        // near the pointer, kept inside that monitor's work area (WPF units)
        public void PlaceNear(Rect work, Point cursor)
        {
            double l = cursor.X - Width / 2, t = cursor.Y - 40;
            Left = Math.Max(work.Left + 8, Math.Min(work.Right - Width - 8, l)); Top = Math.Max(work.Top + 8, Math.Min(work.Bottom - Height - 8, t));
        }
    }
}
