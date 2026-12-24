// Hallow Capture 1.2 - the capture library window: months on the left, thumbnails on the right (made off the UI thread), search by
// name - and by the text in the pictures when text search is on (opt-in; Windows' OCR on this PC, stored encrypted). Open, Copy,
// Copy for Discord, Edit in Hallow Paint (when installed), Show in folder and Delete (Recycle Bin) for the picked item.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture
{
    // what the window needs from the app (the controller in real use, made-up data in --snap)
    public class LibraryHost
    {
        public Func<List<LibItem>> Items;
        public Func<LibItem, string> OcrText;                 // null result = not read (yet)
        public Func<bool> OcrOn; public Action<bool> SetOcr;
        public Func<string> OcrStatus;
        public Action<LibItem, Action<BitmapSource>> Thumb;
        public Action CancelThumbs;
        public Func<LibItem, string> Open, Copy, Folder, Paint, Trim;  // null = done, else a message (1.4: Trim / GIF for recordings)
        public Action<LibItem, Action<string>> Discord;        // async: the message comes back later
        public Func<LibItem, string> Delete;
        public Func<bool> PaintAvailable;
        public Action Closed;
    }

    public class LibraryWindow : Window
    {
        readonly LibraryHost h;
        List<LibItem> all = new List<LibItem>();
        List<LibMonth> months = new List<LibMonth>();
        readonly ListBox monthList = new ListBox();
        readonly WrapPanel tiles = new WrapPanel();
        readonly ScrollViewer tileScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        readonly TextBox search = new TextBox();
        readonly TextBlock ocrLine = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock selName = new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock selInfo = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock message = new TextBlock { FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        readonly StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal };
        CheckBox ocrSwitch;
        RadioButton otherChip;
        string kind = "all";   // all | pictures | recordings
        LibItem selected; Border selectedTile;
        readonly Dictionary<LibItem, Border> tileOf = new Dictionary<LibItem, Border>();
        readonly DispatcherTimer searchSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };

        public LibraryWindow(LibraryHost host)
        {
            h = host;
            Title = "Hallow Capture - Library"; Width = 1060; Height = 720; MinWidth = 720; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            Content = Build();
            SizeChanged += (s, e) => FitTo(e.NewSize.Width);
            searchSoon.Tick += (s, e) => { searchSoon.Stop(); Fill(); };
            KeyDown += OnKey;
            Closed += (s, e) => { searchSoon.Stop(); if (h.CancelThumbs != null) h.CancelThumbs(); if (h.Closed != null) h.Closed(); };
            Reload();
        }
        public string Query { get { return search.Text; } set { search.Text = value; Fill(); } }
        public string Kind { get { return kind; } set { kind = value; RadioButton rb; if (chipOf.TryGetValue(value, out rb)) rb.IsChecked = true; Fill(); } }
        readonly Dictionary<string, RadioButton> chipOf = new Dictionary<string, RadioButton>();
        public LibItem Selected { get { return selected; } }
        public int TileCount { get { return tiles.Children.OfType<Border>().Count(); } }
        public List<LibItem> Shown { get; private set; }

        FrameworkElement Build()
        {
            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 14) };
            // ---- header: title, search, kind chips, text search switch
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var title = Icons.WithText("image", "Library", 18, Accent.Brush);
            var tt = (TextBlock)((StackPanel)title).Children[1]; tt.FontWeight = FontWeights.SemiBold; tt.Foreground = Ui.Res("Text");
            title.VerticalAlignment = VerticalAlignment.Center; title.Margin = new Thickness(0, 0, 18, 0); DockPanel.SetDock(title, Dock.Left); head.Children.Add(title);
            var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            foreach (var k in new[] { "all", "pictures", "recordings", "other" })
            {
                var kk = k; var rb = new SwitchRadio { Content = k == "all" ? "All" : k == "pictures" ? "Pictures" : k == "recordings" ? "Recordings" : "Other folders", ToolTip = k == "other" ? "Only the other folders you added in Settings (shown read only)" : null, Style = Ui.St("Pill"), GroupName = "kind", IsChecked = k == kind, Margin = new Thickness(0, 0, 6, 0) };
                rb.Checked += (s, e) => { if (kind != kk) { kind = kk; Fill(); } }; chips.Children.Add(rb); chipOf[k] = rb;
            }
            otherChip = chipOf["other"]; otherChip.Visibility = Visibility.Collapsed;   // 1.6: only when other folders are shown
            DockPanel.SetDock(chips, Dock.Right); head.Children.Add(chips);
            var sg = new Grid();
            search.Style = Ui.St("Search"); sg.Children.Add(search);
            var ph = new TextBlock { Text = "Search by name - or by the words in your pictures when text search is on", Foreground = Ui.Res("Muted"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            search.TextChanged += (s, e) => { ph.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; searchSoon.Stop(); searchSoon.Start(); };
            sg.Children.Add(ph);
            var mg = Icons.Make("magnifying-glass", 13, Ui.Res("Muted")); mg.HorizontalAlignment = HorizontalAlignment.Left; mg.Margin = new Thickness(12, 0, 0, 0); mg.IsHitTestVisible = false; sg.Children.Add(mg);
            head.Children.Add(sg);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            // ---- the text search line (opt-in)
            var ocrRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            ocrSwitch = Ui.Switch("Text search", h.OcrOn != null && h.OcrOn(), v => { if (h.SetOcr != null) h.SetOcr(v); UpdateOcrLine(); Fill(); });
            ocrSwitch.ToolTip = "Reads the words in your pictures with Windows' OCR, on this PC only, a few at a time while the library is open. Stored encrypted for your Windows account; turning it off deletes it.";
            ocrSwitch.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(ocrSwitch, Dock.Left); ocrRow.Children.Add(ocrSwitch);
            ocrLine.Foreground = Ui.Res("Muted"); ocrRow.Children.Add(ocrLine);
            DockPanel.SetDock(ocrRow, Dock.Top); root.Children.Add(ocrRow);

            // ---- bottom: the picked item and its actions
            var bottom = new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 10, 10, 10), Margin = new Thickness(0, 12, 0, 0) };   // 1.3: no line
            var bd = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right); actions.VerticalAlignment = VerticalAlignment.Center; bd.Children.Add(actions);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            selInfo.Foreground = Ui.Res("Muted"); message.Foreground = Accent.Brush;
            info.Children.Add(selName); info.Children.Add(selInfo); info.Children.Add(message);
            bd.Children.Add(info); bottom.Child = bd;
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);

            // ---- months | tiles
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            monthList.Background = Brushes.Transparent; monthList.BorderThickness = new Thickness(0);
            ScrollViewer.SetHorizontalScrollBarVisibility(monthList, ScrollBarVisibility.Disabled);
            monthList.ItemContainerStyle = MonthItemStyle();
            monthList.SelectionChanged += (s, e) => { if (search.Text.Trim().Length == 0) Fill(); };
            var monthCard = new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(6), Child = monthList, Margin = new Thickness(0, 0, 12, 0) };
            body.Children.Add(monthCard);
            tileScroll.Content = tiles; Grid.SetColumn(tileScroll, 1); body.Children.Add(tileScroll);
            root.Children.Add(body);
            ShowSelected();
            return root;
        }
        Style MonthItemStyle()
        {
            var st = new Style(typeof(ListBoxItem));
            st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 7, 10, 7)));
            st.Setters.Add(new Setter(Control.ForegroundProperty, Ui.Res("Text")));
            st.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            st.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            var tpl = new ControlTemplate(typeof(ListBoxItem));
            var b = new FrameworkElementFactory(typeof(Border), "b");
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            b.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            b.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter)); b.AppendChild(cp);
            tpl.VisualTree = b;
            var sel = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true }; sel.Setters.Add(new Setter(Control.BackgroundProperty, Ui.Res("PanelHi"))); tpl.Triggers.Add(sel);
            var hov = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hov.Setters.Add(new Setter(Control.BackgroundProperty, Ui.Res("PanelHi"))); tpl.Triggers.Add(hov);
            st.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            return st;
        }

        public void Reload()
        {
            var keep = CurrentMonth;
            all = h.Items != null ? h.Items() : new List<LibItem>();
            months = Library.Months(all);
            if (otherChip != null) { bool any = all.Any(i => i.ReadOnly); otherChip.Visibility = any ? Visibility.Visible : Visibility.Collapsed; if (!any && kind == "other") { kind = "all"; chipOf["all"].IsChecked = true; } }
            monthList.Items.Clear();
            foreach (var m in months)
            {
                var row = new DockPanel { Tag = m };
                var n = new TextBlock { Text = m.Items.Count.ToString(), Foreground = Ui.Res("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(n, Dock.Right); row.Children.Add(n);
                var t = Icons.WithText("calendar-days", m.Title, 12.5, Ui.Res("Muted")); ((TextBlock)((StackPanel)t).Children[1]).Foreground = Ui.Res("Text"); row.Children.Add(t);
                monthList.Items.Add(new ListBoxItem { Content = row, Tag = m });
            }
            int idx = keep == null ? 0 : Math.Max(0, months.FindIndex(m => m.Key == keep.Key));
            if (monthList.Items.Count > 0) monthList.SelectedIndex = idx;
            UpdateOcrLine(); Fill();
        }
        public void UpdateOcrLine()
        {
            bool on = h.OcrOn != null && h.OcrOn();
            if (ocrSwitch != null && ocrSwitch.IsChecked != on) ocrSwitch.IsChecked = on;
            ocrLine.Text = on ? (h.OcrStatus != null ? h.OcrStatus() : "")
                : "Off - turn it on to find pictures by the words in them. Windows' OCR reads them on this PC only; the text is stored encrypted for your Windows account and never leaves it.";
        }

        LibMonth CurrentMonth { get { var it = monthList.SelectedItem as ListBoxItem; return it == null ? null : it.Tag as LibMonth; } }
        public void SelectMonth(string key) { for (int i = 0; i < months.Count; i++) if (months[i].Key == key) monthList.SelectedIndex = i; }

        public void Fill()
        {
            if (h.CancelThumbs != null) h.CancelThumbs();
            tiles.Children.Clear(); tileOf.Clear();
            var q = search.Text.Trim();
            bool ocr = h.OcrOn != null && h.OcrOn();
            IEnumerable<LibItem> pool = q.Length > 0 ? all : (CurrentMonth == null ? new List<LibItem>() : CurrentMonth.Items);
            pool = pool.Where(i => kind == "all" || (kind == "other" ? i.ReadOnly : kind == "pictures" ? i.Picture : i.Video));
            var found = Library.Search(pool, q, ocr ? h.OcrText : null);
            Shown = found;
            if (found.Count == 0)
            {
                tiles.Children.Add(new TextBlock
                {
                    Text = all.Count == 0 ? "No captures yet - your screenshots and recordings show up here, month by month."
                        : q.Length > 0 ? "Nothing matches \"" + q + "\"" + (ocr ? "." : " in the file names. Turn on text search to look inside the pictures too.") : "Nothing here.",
                    Foreground = Ui.Res("Muted"), Margin = new Thickness(6, 10, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 560
                });
            }
            if (q.Length > 0)
            {
                // results from every month, with a header per month
                foreach (var m in Library.Months(found))
                {
                    tiles.Children.Add(new TextBlock { Text = m.Title + "  ·  " + m.Items.Count, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted"), Margin = new Thickness(4, 6, 0, 6), Width = 2000 });
                    foreach (var it in m.Items) tiles.Children.Add(Tile(it, q, ocr));
                }
            }
            else foreach (var it in found) tiles.Children.Add(Tile(it, null, false));
            if (selected != null && !found.Contains(selected)) { selected = null; selectedTile = null; }
            if (selected == null && found.Count > 0) Select(found[0]); else if (selected != null) Select(selected);
            tileScroll.ScrollToTop();
        }

        Border Tile(LibItem it, string q, bool ocr)
        {
            var img = new Image { Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var g = new Grid { Height = 124, ClipToBounds = true, Background = Pal.B("#16121C") };
            var wait = Icons.Make(it.Video ? "video" : "image", 22, Ui.Res("Muted")); wait.Opacity = 0.5; wait.HorizontalAlignment = HorizontalAlignment.Center; wait.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(wait); g.Children.Add(img);
            if (it.Video)
            {
                var badge = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x16, 0x12, 0x1C)), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6) };
                var bt = Icons.WithText("video", it.Ext.ToUpperInvariant(), 10.5, Brushes.White); ((TextBlock)((StackPanel)bt).Children[1]).Foreground = Brushes.White; badge.Child = bt;
                g.Children.Add(badge);
            }
            if (it.ReadOnly)
            {
                // 1.6: from another folder (shown read only) - its name on the picture
                var ob = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x16, 0x12, 0x1C)), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6), MaxWidth = 150, ToolTip = "In " + it.Origin + " - shown read only" };
                var ot = Icons.WithText("folder-open", it.Origin, 10.5, Brushes.White); var otb = (TextBlock)((StackPanel)ot).Children[1]; otb.Foreground = Brushes.White; otb.TextTrimming = TextTrimming.CharacterEllipsis; ob.Child = ot;
                g.Children.Add(ob);
            }
            var sp = new StackPanel();
            sp.Children.Add(new Border { CornerRadius = new CornerRadius(8), Child = g, ClipToBounds = true });
            sp.Children.Add(new TextBlock { Text = it.Time.ToString("d MMM  HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "  ·  " + Library.Size(it.Bytes), FontSize = 11.5, Margin = new Thickness(2, 6, 2, 0), Foreground = Ui.Res("Text") });
            string snippet = q != null && ocr && h.OcrText != null ? Snippet(h.OcrText(it), q) : null;
            sp.Children.Add(new TextBlock { Text = snippet ?? it.Name, FontSize = 10.5, Foreground = snippet != null ? Accent.Brush : Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 1, 2, 0) });
            // 1.3: a card without a line - the picked one gets the accent outline, the one under the mouse a lighter surface
            var tile = new Border { Width = 196, Padding = new Thickness(6), Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(10), Background = Ui.Res("Panel"), BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1.5), Child = sp, Cursor = Cursors.Hand, ToolTip = it.Name, Tag = it };
            tile.MouseEnter += (s, e) => tile.Background = Ui.Res("PanelHi"); tile.MouseLeave += (s, e) => tile.Background = Ui.Res("Panel");
            tile.MouseLeftButtonDown += (s, e) => { Select(it); if (e.ClickCount == 2) Run(h.Open, it); };
            tileOf[it] = tile;
            if (h.Thumb != null) h.Thumb(it, b => { if (b != null) { img.Source = b; wait.Visibility = Visibility.Collapsed; } });
            return tile;
        }
        // the words around the first match in the picture's text
        public static string Snippet(string text, string q)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(q)) return null;
            var flat = string.Join(" ", text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            var w = Library.Fold(q).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(); if (w == null) return null;
            int i = Library.Fold(flat).IndexOf(w, StringComparison.Ordinal); if (i < 0) return null;
            int a = Math.Max(0, i - 18), b = Math.Min(flat.Length, i + w.Length + 26);
            return "“" + (a > 0 ? "…" : "") + flat.Substring(a, b - a) + (b < flat.Length ? "…" : "") + "”";
        }

        public void Select(LibItem it)
        {
            if (selectedTile != null) selectedTile.BorderBrush = Brushes.Transparent;
            selected = it; Border t;
            selectedTile = it != null && tileOf.TryGetValue(it, out t) ? t : null;
            if (selectedTile != null) selectedTile.BorderBrush = Accent.Brush;
            message.Text = "";
            ShowSelected();
        }
        void ShowSelected()
        {
            actions.Children.Clear();
            if (selected == null) { selName.Text = "Pick a capture"; selInfo.Text = "Double-click opens it."; return; }
            selName.Text = selected.Name;
            selInfo.Text = (selected.Video ? "Recording" : "Picture") + "  ·  " + Library.Size(selected.Bytes) + "  ·  " + selected.Time.ToString("ddd d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                + (selected.ReadOnly ? "  ·  in " + selected.Origin + " (read only)" : "");   // 1.6
            var it = selected;
            Add("Open", it.Video ? "Play it" : "Open it in your picture viewer", () => Run(h.Open, it));
            Add("Copy", it.Video ? "Put the file on the clipboard" : "Copy the picture", () => Run(h.Copy, it));
            Add("Copy for Discord", it.Video ? "A copy under your Discord upload limit (re-encoded if needed), on the clipboard as a file" : "A JPG under 10 MB, on the clipboard as a file", () =>
            {
                if (h.Discord == null) return; message.Text = "Making a copy for Discord...";
                h.Discord(it, msg => Dispatcher.BeginInvoke(new Action(() => { if (selected == it) message.Text = msg; })));
            });
            if (!it.ReadOnly && !it.Video && HallowPaint.CanEdit(it.Path) && h.PaintAvailable != null && h.PaintAvailable()) Add("Edit in Hallow Paint", "Open it in Hallow Paint", () => Run(h.Paint, it));
            if (!it.ReadOnly && it.Video && h.Trim != null) Add("Trim / GIF", "Keep only a part, or make a GIF of it (frame rate, width, size estimate)", () => Run(h.Trim, it));   // 1.4
            Add("Show in folder", "Show the file in File Explorer", () => Run(h.Folder, it));
            if (it.ReadOnly) return;   // 1.6: the other folders are only shown - nothing there is changed or deleted
            Add("Delete", "Move the file to the Recycle Bin", () =>
            {
                if (h.Delete == null) return;
                var err = h.Delete(it);
                if (err != null) { message.Text = err; return; }
                all.Remove(it); var m = months.FirstOrDefault(x => x.Key == it.Month); if (m != null) m.Items.Remove(it);
                selected = null; Reload(); message.Text = "Moved " + it.Name + " to the Recycle Bin.";
            });
        }
        void Add(string label, string tip, Action a)
        {
            // 1.3: Open is the one filled button; the rest are quiet (icon only in a narrow window - the label stays the tooltip)
            var b = label == "Open" ? Ui.AccentBtn(label, tip, a) : Ui.Ghost(label, tip, a); b.Margin = new Thickness(label == "Open" ? 0 : 4, 0, label == "Open" ? 4 : 0, 0);
            if (label != "Open" && narrow) { b.Tag = "icon"; b.Padding = new Thickness(9, 7, 9, 7); b.ToolTip = label + " - " + tip; }
            actions.Children.Add(b);   // Delete stays last (the Delete key presses it)
        }
        void Run(Func<LibItem, string> f, LibItem it) { if (f == null || it == null) return; var r = f(it); message.Text = r ?? ""; }

        void OnKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { if (search.Text.Length > 0) { search.Text = ""; Fill(); } else Close(); e.Handled = true; }
            else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { search.Focus(); e.Handled = true; }
            else if (e.Key == Key.Delete && selected != null && !selected.ReadOnly && !(Keyboard.FocusedElement is TextBox)) { var b = actions.Children.OfType<Button>().LastOrDefault(); if (b != null) b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); e.Handled = true; }
            else if (e.Key == Key.Enter && selected != null && !(Keyboard.FocusedElement is TextBox)) { Run(h.Open, selected); e.Handled = true; }
        }
        public void SetMessage(string m) { message.Text = m; }
        // 1.3: narrow windows - the quiet actions show only their icons, so the picked item's name keeps room
        bool narrow;
        public void FitTo(double w) { var n = w < 1000; if (n == narrow) return; narrow = n; ShowSelected(); }
    }
}
