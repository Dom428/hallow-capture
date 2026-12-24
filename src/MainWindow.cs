// Hallow Capture - the main window. 1.3: the Hallow Hub look - semibold text tabs on top (Capture, Screenshots, Hotkeys, Clipboard),
// Library, a "..." More menu and Settings (look, about) on the right, a slim status bar at the bottom. Every setting is where it was,
// just on its own page instead of one long scroll.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowCapture
{
    public partial class MainWindow : Window
    {
        readonly Controller c;
        TextBlock statusLine, statusRight, historyCount, updateLine;
        readonly Dictionary<string, TextBox> keyBoxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, TextBlock> keyNotes = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, TextBlock> tileKeys = new Dictionary<string, TextBlock>();
        readonly Dictionary<string, FrameworkElement> pages = new Dictionary<string, FrameworkElement>();
        readonly Dictionary<string, ToggleButton> tabs = new Dictionary<string, ToggleButton>();
        ScrollViewer body; Button libraryBtn, gearBtn; TextBlock brandHallow;
        bool closingForReal;
        public static readonly string[] Pages = { "capture", "screenshots", "hotkeys", "clipboard", "settings" };
        string page = "capture";

        public MainWindow(Controller controller)
        {
            c = controller;
            Title = "Hallow Capture"; Width = 860; Height = 720; MinWidth = 640; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            Content = Build();
            Closing += (s, e) => { if (!closingForReal && !Snap.On) { e.Cancel = true; Hide(); } };
        }
        public void Rebuild() { Background = Ui.Res("Bg"); Foreground = Ui.Res("Text"); Content = Build(); Refresh(); }
        public string Page { get { return page; } set { ShowPage(value); } }

        FrameworkElement Build()
        {
            keyBoxes.Clear(); keyNotes.Clear(); tileKeys.Clear(); pages.Clear(); tabs.Clear();
            var root = new DockPanel();
            // ---- the top bar: name, text tabs, Library / More / Settings
            var top = new Border { BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 0, 0, 1) };
            var bar = new DockPanel { Margin = new Thickness(18, 0, 12, 0) };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            var logo = new Image { Source = Program.AppIcon(), Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality); brand.Children.Add(logo);
            brandHallow = new TextBlock { Text = "HALLOW ", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Accent.Brush, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(brandHallow);
            brand.Children.Add(new TextBlock { Text = "CAPTURE", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(brand, Dock.Left); bar.Children.Add(brand);
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            libraryBtn = Ui.Ghost("Library", "Browse your captures and recordings by month, search them, copy them for Discord", () => c.OpenLibrary()); libraryBtn.Margin = new Thickness(0, 0, 4, 0); right.Children.Add(libraryBtn);
            var more = Ui.GhostIcon("More", "More - clipboard history, captures folder, updates, crash reports, quit", null); more.Margin = new Thickness(0, 0, 2, 0);
            more.Click += (s, e) => { var m = MoreMenu(); m.PlacementTarget = more; m.Placement = PlacementMode.Bottom; m.IsOpen = true; };
            right.Children.Add(more);
            gearBtn = Ui.GhostIcon("Settings", "Settings - look, Hallow family, updates", () => ShowPage("settings")); right.Children.Add(gearBtn);
            DockPanel.SetDock(right, Dock.Right); bar.Children.Add(right);
            var tabRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var p in new[] { "capture", "screenshots", "hotkeys", "clipboard" })
            {
                var name = p; var t = new SwitchToggle { Content = p.ToUpperInvariant(), Style = Ui.St("Tab") };
                t.Click += (s, e) => ShowPage(name); tabs[p] = t; tabRow.Children.Add(t);
            }
            bar.Children.Add(tabRow);
            top.Child = bar; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

            // ---- the slim status bar
            var status = new Border { BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 6, 18, 7) };
            var sd = new DockPanel();
            statusRight = new TextBlock { FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(16, 0, 0, 0) }; DockPanel.SetDock(statusRight, Dock.Right); sd.Children.Add(statusRight);
            statusLine = new TextBlock { FontSize = 11.5, Foreground = Ui.Res("Muted"), TextTrimming = TextTrimming.CharacterEllipsis }; sd.Children.Add(statusLine);
            status.Child = sd; DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);

            // ---- the pages
            pages["capture"] = CapturePage();
            pages["screenshots"] = PageOf(ScreenshotsCards());
            pages["hotkeys"] = PageOf(HotkeysCards());
            pages["clipboard"] = PageOf(HistoryCards());
            pages["settings"] = PageOf(SettingsCards());
            body = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            root.Children.Add(body);
            root.SizeChanged += (s, e) => FitTo(e.NewSize.Width);
            ShowPage(page);
            return root;
        }
        // rare actions: one menu instead of a row of buttons (all of them are also on their pages)
        ContextMenu MoreMenu()
        {
            var m = new ContextMenu();
            Action<string, string, Action> add = (h, icon, a) => { var mi = new MenuItem { Header = h, Icon = Icons.Make(icon, 13, Ui.Res("Muted")) }; mi.Click += (s, e) => a(); m.Items.Add(mi); };
            add("Clipboard history", "clipboard", () => c.OpenHistory(IntPtr.Zero));
            add("Open the captures folder", "folder-open", c.OpenFolder);
            m.Items.Add(new Separator { Background = Ui.Res("Line"), Margin = new Thickness(6, 4, 6, 4) });
            add(c.HasUpdate ? "Install the update" : "Check for updates", "arrows-rotate", () => { if (c.HasUpdate) c.InstallUpdate(this); else { c.CheckForUpdate(true); Refresh(); } });
            add("Crash reports", "folder-open", OpenCrashes);
            add("Settings", "gear", () => ShowPage("settings"));
            m.Items.Add(new Separator { Background = Ui.Res("Line"), Margin = new Thickness(6, 4, 6, 4) });
            add("Quit Hallow Capture", "power-off", () => c.Quit());
            return m;
        }
        void OpenCrashes() { try { Directory.CreateDirectory(Crash.Dir); Process.Start("explorer.exe", "\"" + Crash.Dir + "\""); } catch { } }

        public void ShowPage(string name)
        {
            if (!pages.ContainsKey(name ?? "")) name = "capture";
            page = name;
            if (fillReading != null) fillReading();                                  // 1.7: languages and the library's text may have changed
            if (wordsShown) { wordsShown = false; if (fillWords != null) fillWords(); }   // 1.7: your own words are hidden again when you leave
            foreach (var kv in tabs) kv.Value.IsChecked = kv.Key == name;
            if (gearBtn != null) { gearBtn.Foreground = name == "settings" ? Ui.Res("Text") : Pal.B("#CFC8DC"); }
            if (body != null) { body.Content = pages[name]; body.ScrollToTop(); }
        }
        // narrow windows: Library loses its label, the tabs and the name tighten, so nothing clips at the minimum width
        public void FitTo(double w)
        {
            if (libraryBtn == null) return;
            bool n1 = w < 820, n2 = w < 720;
            libraryBtn.Tag = n1 ? "icon" : null; libraryBtn.Padding = n1 ? new Thickness(8, 7, 8, 7) : new Thickness(10, 6, 10, 6);
            foreach (var t in tabs.Values) t.Padding = new Thickness(n2 ? 8 : 12, 0, n2 ? 8 : 12, 0);
            brandHallow.Visibility = n2 ? Visibility.Collapsed : Visibility.Visible;
            foreach (var k in tileKeys.Values) k.Visibility = w < 780 ? Visibility.Collapsed : Visibility.Visible;   // the keys are on the Hotkeys page too
        }
        // a page: centred, at most 860 wide, 24 px margins
        static FrameworkElement PageOf(IEnumerable<FrameworkElement> parts)
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 12), MaxWidth = 860 };
            foreach (var p in parts) sp.Children.Add(p);
            return sp;
        }

        // ================================================================ Capture: the actions as tiles
        FrameworkElement CapturePage()
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 12), MaxWidth = 860 };
            sp.Children.Add(Ui.Label("TAKE A CAPTURE"));
            var grid = new UniformGrid { Columns = 3 };
            Action<string, string, string, string, bool> tile = (label, sub, tip, mode, primary) => grid.Children.Add(Tile(label, sub, tip, mode, primary));
            tile("Region", "Drag over any part of your screens", "Drag over any part of your screens", "region", true);
            tile("Window", "Click a window to capture it whole", "Click a window to capture it whole", "window", false);
            tile("Screen", "The screen the pointer is on", "The screen the pointer is on", "screen", false);
            tile("All screens", "Every monitor in one picture", "Every monitor in one picture", "all", false);
            var right = c.S.ScrollDirection == "right";   // 1.5: or sideways (Screenshots page)
            tile("Scrolling", right ? "Scrolls right by itself, one wide picture" : "Scrolls down by itself, one long picture", "Pick a window or the part that scrolls - it scrolls " + (right ? "right" : "down") + " by itself and stitches one " + (right ? "wide" : "long") + " picture (Stop on its small bar, or Esc, ends it). Which way: the Screenshots page.", "scroll", false);
            tile("Record", c.RecordSummary, "Record a region to " + c.RecordSummary + " - a Stop button shows while it records; never while a full-screen game runs", "record", false);
            tile("Delayed", "A region after " + c.S.Delay + " seconds", "Opens the region capture after " + c.S.Delay + " seconds - time to open a menu", "delayed", false);
            tile("Text (OCR)", "Drag over text to copy it", "Drag over text to copy it (Windows' own OCR)", "ocr", false);
            tile("Colour", "Click any pixel for its #RRGGBB", "Click any pixel to copy its #RRGGBB", "color", false);
            sp.Children.Add(grid);

            sp.Children.Add(new Border { Height = 12 });
            sp.Children.Add(Ui.Label("YOUR CAPTURES AND COPIES"));
            var more = new UniformGrid { Columns = 2 };
            more.Children.Add(Tile("Library", "Every capture and recording, by month - search, Copy for Discord", "Browse your captures and recordings by month, search them, copy them for Discord", "library", false));
            more.Children.Add(Tile("Clipboard history", "Your recent copies - private, on this PC only", "Your recent copies", "history", false));
            sp.Children.Add(more);
            var black = Ui.Small("In a game that uses exclusive full screen, Windows gives screenshot tools a black picture - Hallow Clips' Ctrl+Alt+P takes screenshots inside games.");
            black.Margin = new Thickness(2, 14, 2, 0); sp.Children.Add(black);
            return sp;
        }
        Button Tile(string label, string sub, string tip, string mode, bool primary)
        {
            var b = new Button { Style = Ui.St(primary ? "AccentTile" : "Tile"), ToolTip = tip, Margin = new Thickness(0, 0, 10, 10), MinHeight = 76, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var g = new DockPanel();
            var ic = Icons.Make(Icons.ForLabel(label), 18, primary ? b.Foreground : Accent.Brush); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 1, 12, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var keyId = mode == "library" ? null : mode == "history" ? "history" : Hotkeys.Actions.Contains(mode) ? mode : null;
            var head = new DockPanel();
            if (keyId != null)
            {
                var k = new TextBlock { FontSize = 11, Opacity = primary ? 0.75 : 1, Foreground = primary ? b.Foreground : Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(k, Dock.Right); head.Children.Add(k); tileKeys[keyId] = k;
            }
            head.Children.Add(new TextBlock { Text = label, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var col = new StackPanel(); col.Children.Add(head);
            col.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Opacity = primary ? 0.8 : 1, Foreground = primary ? b.Foreground : Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            g.Children.Add(col);
            b.Content = g;
            b.Click += (s, e) =>
            {
                if (mode == "library") c.OpenLibrary();
                else if (mode == "history") c.OpenHistory(IntPtr.Zero);
                else Go(mode);
            };
            return b;
        }
        void Go(string mode)
        {
            if (mode == "delayed") { c.StartCapture("region", c.S.Delay); return; }
            var err = c.StartCapture(mode, 0);
            if (err != null) statusLine.Text = err;
        }

        // ================================================================ Screenshots
        // one setting row: the name on the left, the control, and an optional muted line under it
        static FrameworkElement Row(string name, FrameworkElement control, string note)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 0, 0) }; g.Children.Add(l);
            var sp = new StackPanel(); control.HorizontalAlignment = HorizontalAlignment.Left; sp.Children.Add(control);
            if (note != null) { var n = Ui.Small(note); n.Margin = new Thickness(0, 5, 0, 0); sp.Children.Add(n); }
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            return g;
        }
        IEnumerable<FrameworkElement> ScreenshotsCards()
        {
            var s = c.S;
            var a = new StackPanel();
            a.Children.Add(Ui.Label("AFTER A CAPTURE"));
            a.Children.Add(Ui.Switch("Copy every capture to the clipboard", s.AutoCopy, v => { s.AutoCopy = v; c.SettingsChanged(); }));
            a.Children.Add(Ui.Switch("Save every capture to your captures folder", s.AutoSave, v => { s.AutoSave = v; c.SettingsChanged(); }));
            a.Children.Add(Ui.Switch("Show the card after a capture (Copy, Save as, Edit, Pin, Copy path, OCR, Delete) - never over a full-screen game", s.ShowCard, v => { s.ShowCard = v; c.SettingsChanged(); }));
            yield return Ui.Card(a);

            var f = new StackPanel();
            f.Children.Add(Ui.Label("CAPTURES FOLDER"));
            var row = new DockPanel();
            var open = Ui.Ghost("Open folder", "Open the captures folder", c.OpenFolder); open.Margin = new Thickness(4, 0, 0, 0); DockPanel.SetDock(open, Dock.Right);
            var change = Ui.Btn("Change...", "Pick another folder", null); change.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(change, Dock.Right);
            var reset = Ui.GhostIcon("Reset", "Back to " + (Snap.On ? @"C:\Users\you\Hallow Captures" : Paths.DefaultSaveRoot), null); reset.Margin = new Thickness(4, 0, 0, 0); DockPanel.SetDock(reset, Dock.Right);
            var folder = new TextBox { Text = s.SaveFolderRoot, IsReadOnly = true, Style = Ui.St("Field") };
            row.Children.Add(open); row.Children.Add(reset); row.Children.Add(change); row.Children.Add(folder);
            f.Children.Add(row);
            var note = Ui.Small(""); note.Margin = new Thickness(0, 8, 0, 0); f.Children.Add(note);
            Action noteFor = () =>
            {
                note.Text = "Each month gets its own folder (" + DateTime.Now.ToString("yyyy-MM") + "). " + (Naming.LikelyProtected(s.SaveFolderRoot)
                    ? "Heads up: Windows' Ransomware protection usually guards this folder. If saving is blocked, Hallow Guard's Allow helper can allow Hallow Capture."
                    : "Not in Documents or Pictures on purpose: Windows' Ransomware protection (Controlled folder access) blocks apps there unless you allow them.");
                note.Foreground = Naming.LikelyProtected(s.SaveFolderRoot) ? Pal.B("#FFB060") : Ui.Res("Muted");
            };
            noteFor();
            change.Click += (o, e) =>
            {
                using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Where should Hallow Capture save your captures?", SelectedPath = s.SaveFolderRoot, ShowNewFolderButton = true })
                    if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) { s.SaveRoot = d.SelectedPath; folder.Text = s.SaveFolderRoot; c.SettingsChanged(); noteFor(); }
            };
            reset.Click += (o, e) => { s.SaveRoot = null; folder.Text = s.SaveFolderRoot; c.SettingsChanged(); noteFor(); };
            yield return Ui.Card(f);

            var fo = new StackPanel();
            fo.Children.Add(Ui.Label("FORMATS"));
            // WebP only shows up when Windows has a WebP encoder (WIC) - most PCs only have the decoder
            var fmts = Img.WebPAvailable ? new[] { "png", "jpg", "webp" } : new[] { "png", "jpg" };
            var fmt = new ComboBox { Style = Ui.St("Combo"), Width = 200, ItemsSource = fmts.Select(x => x == "png" ? "PNG" : x == "jpg" ? "JPG (smaller files)" : "WebP (smallest)").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(fmts, s.Format)) };
            fmt.SelectionChanged += (o, e) => { s.Format = fmts[Math.Max(0, fmt.SelectedIndex)]; c.SettingsChanged(); };
            fo.Children.Add(Row("Format", fmt, null));
            var dl = new ComboBox { Style = Ui.St("Combo"), Width = 200, ItemsSource = new[] { "3 seconds", "5 seconds", "10 seconds" }, SelectedIndex = s.Delay == 3 ? 0 : s.Delay == 10 ? 2 : 1 };
            dl.SelectionChanged += (o, e) => { s.Delay = dl.SelectedIndex == 0 ? 3 : dl.SelectedIndex == 2 ? 10 : 5; c.SettingsChanged(); };
            fo.Children.Add(Row("Delay", dl, null));
            // 1.5: which way a scrolling capture scrolls
            var sdir = new ComboBox { Style = Ui.St("Combo"), Width = 200, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = new[] { "Down - long pages", "Right - wide sheets" }, SelectedIndex = s.ScrollDirection == "right" ? 1 : 0, ToolTip = "Right is for wide spreadsheets and timelines: it scrolls sideways and stitches one wide picture" };
            sdir.SelectionChanged += (o, e) => { s.ScrollDirection = sdir.SelectedIndex == 1 ? "right" : "down"; c.SettingsChanged(); };
            // 1.6: and back again afterwards
            var sback = new StackPanel(); sback.Children.Add(sdir);
            var sb = Ui.Switch("Scroll back to where it was afterwards", s.ScrollBack, v => { s.ScrollBack = v; c.SettingsChanged(); }); sb.Margin = new Thickness(0, 8, 0, 0); sback.Children.Add(sb);
            fo.Children.Add(Row("Scrolling", sback, "Which way a scrolling capture scrolls by itself: down for long pages, right for wide spreadsheets and timelines (a sticky first column is kept once). Afterwards it scrolls the page back the same way, so you're where you were."));
            var rf = new ComboBox { Style = Ui.St("Combo"), Width = 200, ItemsSource = new[] { "MP4 video", "GIF animation" }, SelectedIndex = s.RecordFormat == "gif" ? 1 : 0 };
            rf.SelectionChanged += (o, e) => { s.RecordFormat = rf.SelectedIndex == 1 ? "gif" : "mp4"; c.SettingsChanged(); };
            fo.Children.Add(Row("Recordings", rf, "Saved next to your captures. MP4 is made by Windows' built-in video encoder (GIF if this PC doesn't have it). Trim a recording or make a GIF of it from its card or the library."));
            // 1.4: how long, and sound (MP4 only)
            var len = new ComboBox { Style = Ui.St("Combo"), Width = 200, ItemsSource = new[] { "30 seconds", "1 minute", "5 minutes", "No limit" }, SelectedIndex = Math.Max(0, Array.IndexOf(CaptureSettings.RecordLimits, s.RecordLimit)) };
            len.SelectionChanged += (o, e) => { s.RecordLimit = CaptureSettings.RecordLimits[Math.Max(0, len.SelectedIndex)]; c.SettingsChanged(); };
            fo.Children.Add(Row("Length", len, "It stops by itself at this length - or any time with Stop on the small bar under the region (or the record key). No limit runs until you stop it."));
            var snd = new StackPanel();
            // 1.5: which speakers / microphone - Windows' default unless one is picked (remembered by the device's id)
            ComboBox spk = null, mic = null;
            snd.Children.Add(Ui.Switch("System sound - what the PC plays", s.RecordSystemSound, v => { s.RecordSystemSound = v; c.SettingsChanged(); if (spk != null) spk.IsEnabled = v; }));
            spk = DevicePicker(true); spk.IsEnabled = s.RecordSystemSound; snd.Children.Add(spk);
            snd.Children.Add(Ui.Switch("Microphone", s.RecordMic, v => { s.RecordMic = v; c.SettingsChanged(); if (mic != null) mic.IsEnabled = v; }));
            mic = DevicePicker(false); mic.IsEnabled = s.RecordMic; snd.Children.Add(mic);
            fo.Children.Add(Row("Sound", snd, "MP4 only (GIF has no sound). Through Windows itself - nothing is installed, and it's off unless you turn it on. A picked device that isn't plugged in when you record is replaced by Windows' default (the card says so)."));
            // 1.2: Copy for Discord and the library's text search
            var dlim = new ComboBox { Style = Ui.St("Combo"), Width = 200, ItemsSource = Discord.Limits.Select(n => n + " MB" + (n == 10 ? " (free)" : n == 50 ? " (Nitro Basic)" : "")).ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(Discord.Limits, s.DiscordLimitMb)) };
            dlim.SelectionChanged += (o, e) => { s.DiscordLimitMb = Discord.Limits[Math.Max(0, dlim.SelectedIndex)]; c.SettingsChanged(); };
            fo.Children.Add(Row("Discord limit", dlim, "\"Copy for Discord\" keeps recordings under this (made smaller on this PC when bigger). Pictures become a JPG under 10 MB."));
            yield return Ui.Card(fo);

            yield return ReadingCard(); yield return WordsCard();   // 1.7

            var lib = new StackPanel();
            lib.Children.Add(Ui.Label("LIBRARY"));
            lib.Children.Add(Ui.Switch("Library text search - read the words in my pictures with Windows' OCR so I can search them (on this PC only, stored encrypted; off deletes it)", s.OcrSearch, v => { c.SetOcrSearch(v); fillReading(); }));
            lib.Children.Add(OtherFolders());   // 1.6
            yield return Ui.Card(lib);
        }

        // 1.6: other folders the library shows, read only - an old save folder, Pictures\Screenshots. Added with Windows' folder picker
        // (never in --snap or test mode), removed with x; nothing in them is ever changed.
        StackPanel otherList; Action fillOther;
        public Func<string> PickFolder;   // tests: the folder "picked" (null = cancelled)
        FrameworkElement OtherFolders()
        {
            var s = c.S; var sp = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            sp.Children.Add(new TextBlock { Text = "Also show these folders (read only)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            otherList = new StackPanel(); sp.Children.Add(otherList);
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var add = Ui.Ghost("Add folder...", "Pick a folder for the library to show as well (read only)", () =>
            {
                string f = null;
                if (PickFolder != null) f = PickFolder();
                else if (!Snap.On && !Paths.TestMode)
                    using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "A folder for the library to show as well - read only: Hallow Capture never changes or deletes anything in it.", ShowNewFolderButton = false })
                        if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) f = d.SelectedPath;
                if (f != null) AddOther(f);
            });
            row.Children.Add(add);
            var shots = Snap.On ? @"C:\Users\you\Pictures\Screenshots" : Library.ScreenshotsFolder;
            var quick = Ui.Ghost("Add Pictures\\Screenshots", "Windows' own screenshots folder (Win+PrtSc, Snipping Tool)", () => AddOther(shots)); quick.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(quick);
            sp.Children.Add(row);
            var note = Ui.Small(""); note.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(note);
            fillOther = () =>
            {
                otherList.Children.Clear();
                var list = s.LibraryFolders ?? new List<string>();
                foreach (var f in list)
                {
                    var ff = f; var r = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                    var x = Ui.GhostIcon("Remove", "Stop showing " + ff + " in the library (nothing in it is touched)", () => { s.LibraryFolders.Remove(ff); c.SettingsChanged(); fillOther(); });
                    x.Content = Icons.Make("xmark", 11, Ui.Res("Muted")); DockPanel.SetDock(x, Dock.Right); r.Children.Add(x);
                    var gone = !Snap.On && !Directory.Exists(ff);
                    var t = Icons.WithText("folder-open", ff + (gone ? "  (not there right now)" : ""), 12.5, Ui.Res("Muted"));
                    var tb = (TextBlock)((StackPanel)t).Children[1]; tb.Foreground = gone ? Ui.Res("Muted") : Ui.Res("Text"); tb.TextTrimming = TextTrimming.CharacterEllipsis; t.VerticalAlignment = VerticalAlignment.Center;
                    r.Children.Add(t); otherList.Children.Add(r);
                }
                if (list.Count == 0) otherList.Children.Add(Ui.Small("None yet - only your captures folder is shown."));
                bool hasShots = list.Any(x => string.Equals(x.TrimEnd('\\'), shots.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                quick.Visibility = hasShots || (!Snap.On && !Directory.Exists(shots)) ? Visibility.Collapsed : Visibility.Visible;
                add.IsEnabled = list.Count < Library.MaxFolders;
                note.Text = "Shown in the library next to your captures, with \"Other folders\" to see only them. Open, Copy, Copy for Discord and Show in folder work there; nothing is edited, trimmed or deleted. Text search reads only your captures folder.";
            };
            fillOther();
            return sp;
        }
        public string AddOther(string folder)
        {
            var s = c.S; var before = (s.LibraryFolders ?? new List<string>()).Count;
            var next = new List<string>(s.LibraryFolders ?? new List<string>()); next.Add(folder);
            s.LibraryFolders = Library.CleanFolders(next, s.SaveFolderRoot);
            c.SettingsChanged(); if (fillOther != null) fillOther();
            if (s.LibraryFolders.Count > before) return null;
            return Library.Inside(folder, s.SaveFolderRoot) ? "That's in your captures folder - it's shown already." : "That folder is in the list already (or the list is full).";
        }

        // 1.5: the speakers / microphone picker - Windows' default first, then every active device; the list is read again when it opens
        public ComboBox DevicePicker(bool speakers)
        {
            var s = c.S;
            var box = new ComboBox { Style = Ui.St("Combo"), Width = 320, Margin = new Thickness(52, 0, 0, 8), ToolTip = (speakers ? "Which speakers' sound is recorded" : "Which microphone is recorded") + " - one that isn't plugged in when you record is replaced by Windows' default" };
            bool filling = false;
            Action fill = () =>
            {
                filling = true;
                var choices = AudioDevices.Choices(AudioDevices.List(speakers), speakers ? s.RecordSpeakerId : s.RecordMicId, speakers ? s.RecordSpeakerName : s.RecordMicName, speakers);
                box.ItemsSource = choices; box.SelectedIndex = AudioDevices.IndexOf(choices, speakers ? s.RecordSpeakerId : s.RecordMicId);
                filling = false;
            };
            fill();
            box.DropDownOpened += (o, e) => fill();   // plugged in since the page was built
            box.SelectionChanged += (o, e) =>
            {
                if (filling) return;
                var d = box.SelectedItem as AudioDevice; if (d == null) return;
                var oldId = speakers ? s.RecordSpeakerId : s.RecordMicId;
                if (d.Id != null && string.Equals(d.Id, oldId, StringComparison.OrdinalIgnoreCase)) return;   // the same one (or the "not connected" entry)
                if (speakers) { s.RecordSpeakerId = d.Id; s.RecordSpeakerName = d.Id == null ? null : d.Name; }
                else { s.RecordMicId = d.Id; s.RecordMicName = d.Id == null ? null : d.Name; }
                c.SettingsChanged();
            };
            return box;
        }

        // ================================================================ Hotkeys
        IEnumerable<FrameworkElement> HotkeysCards()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("HOTKEYS"));
            sp.Children.Add(Ui.Small("Click a box and press the keys you want (Backspace clears it). Win+Shift+S and Win+V stay Windows' own."));
            var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 150, MaxWidth = 240 }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int r = 0;
            foreach (var a in Hotkeys.Actions)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lab = new TextBlock { Text = Hotkeys.Label(a), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4), TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetRow(lab, r); grid.Children.Add(lab);
                var box = new TextBox { Style = Ui.St("Field"), IsReadOnly = true, Cursor = Cursors.Hand, Margin = new Thickness(0, 4, 4, 4), ToolTip = "Click, then press the keys" };
                var action = a; Recorder(box, action);
                Grid.SetRow(box, r); Grid.SetColumn(box, 1); grid.Children.Add(box); keyBoxes[a] = box;
                var reset = Ui.GhostIcon("Reset", "Back to the default", () => { c.S.Keys.Remove(action); c.SettingsChanged(); c.ApplyHotkeys(); Refresh(); });
                reset.Margin = new Thickness(0, 4, 8, 4); Grid.SetRow(reset, r); Grid.SetColumn(reset, 2); grid.Children.Add(reset);
                var note = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted") };
                Grid.SetRow(note, r); Grid.SetColumn(note, 3); grid.Children.Add(note); keyNotes[a] = note;
                r++;
            }
            sp.Children.Add(grid);
            var prt = c.PrtScOpensSnipping;
            var bs = new StackPanel();
            bs.Children.Add(new TextBlock { Text = prt ? "The Print Screen key opens Windows' Snipping Tool on this PC" : "The Print Screen key is free on this PC", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            bs.Children.Add(Ui.Small(prt
                ? "So Hallow Capture uses Ctrl+PrtSc for a region instead. To use PrtSc on its own: Windows Settings > Accessibility > Keyboard > turn off \"Use the Print screen key to open screen capture\", then press Reset next to \"Capture a region\" (or restart Hallow Capture). Hallow Capture never changes that setting itself."
                : "Windows' \"Use the Print screen key to open screen capture\" is off, so PrtSc captures a region with Hallow Capture."));
            var open = Ui.Ghost("Open Windows keyboard settings", "Opens Windows Settings > Accessibility > Keyboard (you change it there)", () => { try { Process.Start("ms-settings:easeofaccess-keyboard"); } catch { } });
            open.HorizontalAlignment = HorizontalAlignment.Left; open.Margin = new Thickness(-10, 6, 0, -4); bs.Children.Add(open);
            sp.Children.Add(Ui.Note(bs));
            yield return Ui.Card(sp);
        }
        void Recorder(TextBox box, string action)
        {
            box.GotKeyboardFocus += (s, e) => { c.SuspendHotkeys(); box.Text = "Press the keys..."; };
            box.LostKeyboardFocus += (s, e) => { c.ApplyHotkeys(); Refresh(); };
            KeyEventHandler take = (s, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return;
                e.Handled = true;
                if (key == Key.Escape) { Keyboard.ClearFocus(); FocusManager.SetFocusedElement(this, this); return; }
                if (key == Key.Back || key == Key.Delete) { c.S.Keys[action] = ""; c.SettingsChanged(); box.Text = "(none)"; return; }
                var hk = Hotkey.FromKey(key, Keyboard.Modifiers);
                if (hk.IsNone) return;
                var why = Hotkey.ReservedReason(hk) ?? (Hotkeys.TypesSomething(hk) ? hk + " types a character on your keyboard" : null);
                var other = Hotkeys.Actions.FirstOrDefault(x => x != action && Hotkeys.Effective(c.S, x, c.PrtScOpensSnipping) == hk.ToString());
                if (other != null) why = hk + " is already used for \"" + Hotkeys.Label(other).ToLowerInvariant() + "\"";
                if (why != null) { keyNotes[action].Text = why; keyNotes[action].Foreground = Pal.B("#FFB060"); return; }
                c.S.Keys[action] = hk.ToString(); c.SettingsChanged(); box.Text = hk.ToString(); keyNotes[action].Text = "";
            };
            box.PreviewKeyDown += (s, e) => { if ((e.Key == Key.System ? e.SystemKey : e.Key) != Key.Snapshot) take(s, e); };
            box.PreviewKeyUp += (s, e) => { if ((e.Key == Key.System ? e.SystemKey : e.Key) == Key.Snapshot) take(s, e); };   // Windows only sends PrtSc's key-up
        }

        // ================================================================ Clipboard history
        IEnumerable<FrameworkElement> HistoryCards()
        {
            var s = c.S; var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var openH = Ui.AccentBtn("Clipboard history", "Open your recent copies (" + Hotkeys.Effective(s, "history", c.PrtScOpensSnipping) + ")", () => c.OpenHistory(IntPtr.Zero));
            openH.Content = "Open history"; openH.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(openH, Dock.Right); head.Children.Add(openH);
            head.Children.Add(Ui.Label("CLIPBOARD HISTORY"));
            sp.Children.Add(head);
            sp.Children.Add(Ui.Switch("Keep a clipboard history (" + Hotkeys.Effective(s, "history", c.PrtScOpensSnipping) + " opens it)", s.HistoryOn, v => { s.HistoryOn = v; c.SettingsChanged(); }));
            sp.Children.Add(Ui.Switch("Pause history - nothing new is kept until you turn this off", s.HistoryPaused, v => c.SetPaused(v)));
            sp.Children.Add(Ui.Switch("Forget items that look like passwords or codes after 1 minute", s.ForgetSecrets, v => { s.ForgetSecrets = v; c.SettingsChanged(); }));
            yield return Ui.Card(sp);
            yield return ExcludeCard();   // 1.6

            var k = new StackPanel();
            k.Children.Add(Ui.Label("HOW MUCH TO KEEP"));
            var lim = new WrapPanel();
            var counts = new[] { 50, 100, 200, 500, 1000 };
            var mx = new ComboBox { Style = Ui.St("Combo"), Width = 120, ItemsSource = counts.Select(n => n + " items").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(counts, s.MaxItems)) };
            if (Array.IndexOf(counts, s.MaxItems) < 0) mx.SelectedIndex = 2;
            mx.SelectionChanged += (o, e) => { s.MaxItems = counts[mx.SelectedIndex]; c.SettingsChanged(); };
            lim.Children.Add(new TextBlock { Text = "Keep up to", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            lim.Children.Add(mx);
            lim.Children.Add(new TextBlock { Text = "for", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 10, 0) });
            var days = new[] { 1, 7, 30, 90 };
            var dd = new ComboBox { Style = Ui.St("Combo"), Width = 110, ItemsSource = days.Select(n => n == 1 ? "1 day" : n + " days").ToList(), SelectedIndex = Array.IndexOf(days, s.MaxDays) < 0 ? 2 : Array.IndexOf(days, s.MaxDays) };
            dd.SelectionChanged += (o, e) => { s.MaxDays = days[dd.SelectedIndex]; c.SettingsChanged(); };
            lim.Children.Add(dd);
            var clear = Ui.Ghost("Clear all...", "Clear the history (pinned items stay)", () => { if (c.AskClear(this)) Refresh(); }); clear.Margin = new Thickness(12, 0, 0, 0);
            lim.Children.Add(clear);
            k.Children.Add(lim);
            historyCount = Ui.Small(""); historyCount.Margin = new Thickness(0, 10, 0, 0); k.Children.Add(historyCount);
            var ps = new StackPanel();
            var pt = Icons.WithText("shield-halved", "Private by design", 13, Accent.Brush);
            ((TextBlock)((StackPanel)pt).Children[1]).FontWeight = FontWeights.SemiBold; ((TextBlock)((StackPanel)pt).Children[1]).Foreground = Ui.Res("Text");
            ps.Children.Add(pt);
            ps.Children.Add(Ui.Small("Encrypted for your Windows account in " + (Snap.On ? @"C:\Users\you\AppData\Roaming\HallowCapture\history" : Paths.HistoryDir) + ". Never synced, never sent anywhere, and other Hallow apps only ever see how many items there are. " +
                "Not kept: copies from password managers (Hallow Keys, Hallow Authenticator, NordPass, KeePass, Bitwarden, 1Password and more), the apps you list above, anything an app marks private, and nothing while history is paused.")); // 1.6: the list
            k.Children.Add(Ui.Note(ps));
            yield return Ui.Card(k);
        }

        // 1.6: apps whose copies are never kept - the user's own list on top of the password managers. Added by name (as Task Manager
        // shows the process) or with one click from the apps already in the history; removed with x.
        WrapPanel excludedChips, recentChips; Action fillExcluded; TextBox excludeBox; TextBlock excludeNote;
        FrameworkElement ExcludeCard()
        {
            var s = c.S; var sp = new StackPanel();
            sp.Children.Add(Ui.Label("NEVER KEEP COPIES FROM"));
            excludedChips = new WrapPanel(); sp.Children.Add(excludedChips);
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var addBtn = Ui.Btn("Add", "Never keep copies from this app", () => AddExcluded(excludeBox.Text)); addBtn.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(addBtn, Dock.Right); row.Children.Add(addBtn);
            var g = new Grid();
            excludeBox = new TextBox { Style = Ui.St("Field"), MaxLength = 80, ToolTip = "The app's name as Task Manager's Details tab shows it (slack.exe or slack) - or paste the path of its .exe" };
            var ph = new TextBlock { Text = "An app's name, e.g. slack or teams", Foreground = Ui.Res("Muted"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) };
            excludeBox.TextChanged += (o, e) => ph.Visibility = excludeBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            excludeBox.KeyDown += (o, e) => { if (e.Key == Key.Enter) { AddExcluded(excludeBox.Text); e.Handled = true; } };
            g.Children.Add(excludeBox); g.Children.Add(ph); row.Children.Add(g);
            sp.Children.Add(row);
            var rl = new TextBlock { Text = "From your history", Foreground = Ui.Res("Muted"), FontSize = 11.5, Margin = new Thickness(0, 10, 0, 4) }; sp.Children.Add(rl);
            recentChips = new WrapPanel(); sp.Children.Add(recentChips);
            excludeNote = Ui.Small(""); excludeNote.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(excludeNote);
            fillExcluded = () =>
            {
                excludedChips.Children.Clear(); recentChips.Children.Clear();
                var list = s.HistoryExclude ?? new List<string>();
                foreach (var a in list) excludedChips.Children.Add(Chip(a, true));
                if (list.Count == 0) excludedChips.Children.Add(Ui.Small("No apps of your own yet - password managers are always left out."));
                var recent = c.Store.Items.Where(i => !string.IsNullOrEmpty(i.Source)).GroupBy(i => i.Source).OrderByDescending(x => x.Count()).Select(x => x.Key)
                    .Where(a => a != "hallowcapture" && !list.Contains(a) && !ClipPrivacy.IsSecretApp(a)).Take(8).ToList();
                foreach (var a in recent) recentChips.Children.Add(Chip(a, false));
                rl.Visibility = recentChips.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (excludeNote.Tag == null) excludeNote.Text = "New copies from these apps are never kept, like the password managers' (Hallow Keys, NordPass, KeePass, Bitwarden, 1Password and more). Copies already in the history stay until you delete them.";
            };
            fillExcluded();
            return Ui.Card(sp);
        }
        // an excluded app (with x to remove it) or one from the history (click to exclude it)
        FrameworkElement Chip(string app, bool excluded)
        {
            var b = new Button { Style = Ui.St("Ghost"), Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(10, 4, 8, 5), ToolTip = excluded ? "Keep copies from " + app + " again" : "Never keep copies from " + app };
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(new TextBlock { Text = excluded ? app : "+ " + app, VerticalAlignment = VerticalAlignment.Center });
            if (excluded) { var x = Icons.Make("xmark", 10, Ui.Res("Muted")); x.Margin = new Thickness(7, 1, 0, 0); x.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(x); }
            b.Content = p;
            var bg = new Border { Background = excluded ? Ui.Res("PanelHi") : Brushes.Transparent, CornerRadius = new CornerRadius(12), Child = b, Margin = new Thickness(0, 0, 6, 6) }; b.Margin = new Thickness(0);
            b.Click += (o, e) => { if (excluded) { c.IncludeApp(app); fillExcluded(); } else AddExcluded(app); };
            return bg;
        }
        public string AddExcluded(string text)
        {
            var n = ClipPrivacy.AppName(text); string msg;
            if (n == null) msg = "That isn't an app name - type it the way Task Manager's Details tab shows it (slack.exe or slack).";
            else if (n == "hallowcapture") msg = "Hallow Capture's own copies are your captures - they stay.";
            else if (ClipPrivacy.IsSecretApp(n)) msg = n + " is a password manager - its copies are never kept already.";
            else if (c.S.HistoryExclude != null && c.S.HistoryExclude.Contains(n)) msg = n + " is in the list already.";
            else if (!c.ExcludeApp(n)) msg = "The list is full (" + ClipPrivacy.MaxExcluded + " apps).";
            else { msg = "Copies from " + n + " won't be kept from now on."; if (excludeBox != null) excludeBox.Text = ""; }
            if (excludeNote != null) { excludeNote.Tag = "msg"; excludeNote.Text = msg; }
            if (fillExcluded != null) fillExcluded();
            return msg;
        }

        // ================================================================ Settings (the gear): look and Hallow family, about
        IEnumerable<FrameworkElement> SettingsCards()
        {
            var title = Icons.WithText("gear", "Settings", 16, Accent.Brush);
            var tt = (TextBlock)((StackPanel)title).Children[1]; tt.FontSize = 18; tt.FontWeight = FontWeights.SemiBold; tt.Foreground = Ui.Res("Text");
            title.Margin = new Thickness(2, 0, 0, 16);
            yield return title;
            var s = c.S; var sp = new StackPanel();
            sp.Children.Add(Ui.Label("LOOK AND HALLOW FAMILY"));
            var looks = new[] { Look.Follow, Look.Light, Look.Dark };
            var lk = new ComboBox { Style = Ui.St("Combo"), Width = 230, ItemsSource = new[] { "Same as Hallow (theme.json)", "Light", "Dark" }, SelectedIndex = Math.Max(0, Array.IndexOf(looks, s.Look)) };
            lk.SelectionChanged += (o, e) => { s.Look = looks[lk.SelectedIndex]; c.SettingsChanged(); Dispatcher.BeginInvoke(new Action(() => c.ApplyLook(true))); };
            sp.Children.Add(Row("Light or dark", lk, null));
            sp.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", s.UseHallowAccent, v => { s.UseHallowAccent = v; c.SettingsChanged(); Dispatcher.BeginInvoke(new Action(() => c.ApplyLook(true))); }));
            sp.Children.Add(Ui.Switch("Use the Hallow icon (when Hallow Hub runs, Capture is in its tray menu instead of having its own icon)", s.UseHallowIcon, v => { s.UseHallowIcon = v; c.SettingsChanged(); }));
            yield return Ui.Card(sp);

            var ab = new StackPanel();
            ab.Children.Add(Ui.Label("ABOUT"));
            updateLine = new TextBlock { TextWrapping = TextWrapping.Wrap }; ab.Children.Add(updateLine);
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var up = Ui.Btn("Check for updates", "Looks for a newer version on the update server (asks before installing)", () => { if (c.HasUpdate) c.InstallUpdate(this); else { c.CheckForUpdate(true); Refresh(); } }); up.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(up);
            var cr = Ui.Ghost("Crash reports", "Reports stay on this PC", OpenCrashes); cr.Margin = new Thickness(0, 0, 4, 0); row.Children.Add(cr);
            var q = Ui.Ghost("Quit", "Close Hallow Capture (hotkeys and history stop)", () => c.Quit()); row.Children.Add(q);
            ab.Children.Add(row);
            // 1.4.1: the one place that names everything Hallow Capture is built on (everyday screens use Hallow's own words)
            var pw = Ui.Label("WHAT POWERS HALLOW CAPTURE"); pw.Margin = new Thickness(0, 16, 0, 6); ab.Children.Add(pw);
            ab.Children.Add(Bullets(PoweredBy(Snap.On ? null : Ocr.Language, !Snap.On && Ocr.Language == null)));
            var lic = Ui.Small("All of it runs on this PC; Hallow Capture only goes online to check for updates.");
            lic.Margin = new Thickness(0, 8, 0, 0); ab.Children.Add(lic);
            yield return Ui.Card(ab);
        }
        public static string[] PoweredBy(string ocrLanguage, bool noOcrLanguage)
        {
            return new[] {
                "Screenshots and recordings: Windows' own screen capture (GDI), with the mouse pointer drawn in.",
                "MP4 recordings, trim and Copy for Discord: Windows' Media Foundation (H.264 video, AAC sound). Sound comes from the speakers and microphone you pick (Windows' default unless you choose one) through Windows' audio (WASAPI). Trim's quick cut copies the video and sound as they are, without re-encoding.",
                "GIF recordings and GIF export: Hallow Capture's own GIF encoder. Pictures: Windows' imaging (PNG, JPG, and WebP when the PC has it).",
                "Copy text (OCR) and library text search: Windows' own text recognition (Windows.Media.Ocr)" + (ocrLanguage != null ? ", " + ocrLanguage : noOcrLanguage ? " - no OCR language is installed" : "") + ".",
                "Clipboard history and the text search index: encrypted for your Windows account with Windows' DPAPI.",
                "Updates: GitHub releases.",
                "Icons: Font Awesome Free (CC BY 4.0, licence in FontAwesome-LICENSE.txt)." };
        }
        static UIElement Bullets(IEnumerable<string> lines)
        {
            var sp = new StackPanel();
            foreach (var l in lines)
            {
                var d = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var dot = Ui.Small("•"); dot.Width = 14; d.Children.Add(dot);
                d.Children.Add(Ui.Small(l)); sp.Children.Add(d);
            }
            return sp;
        }

        public void Refresh()
        {
            if (statusLine == null) return;
            var keys = c.Keys; var taken = c.TakenKeys;
            foreach (var kv in keyBoxes)
            {
                if (kv.Value.IsKeyboardFocused) continue;
                var k = keys[kv.Key]; kv.Value.Text = string.IsNullOrEmpty(k) ? "(none)" : k;
                var note = keyNotes[kv.Key];
                var hit = !string.IsNullOrEmpty(k) && taken.Any(t => t.StartsWith(k + " ", StringComparison.OrdinalIgnoreCase));
                note.Text = hit ? "taken by another app" : c.S.Key(kv.Key) == null ? "default" : "";
                note.Foreground = hit ? Pal.B("#FFB060") : Ui.Res("Muted");
            }
            foreach (var kv in tileKeys) { string k; kv.Value.Text = keys.TryGetValue(kv.Key, out k) && !string.IsNullOrEmpty(k) ? k : ""; }
            var today = c.S.Today(DateTime.Now);
            statusLine.Text = (taken.Count > 0 ? "Taken by another app: " + string.Join(", ", taken) + "   ·   " : "") + (today == 1 ? "1 capture today" : today + " captures today") + (c.S.HistoryPaused ? "   ·   clipboard history paused" : "");
            statusLine.Foreground = taken.Count > 0 ? Pal.B("#FFB060") : Ui.Res("Muted");
            statusRight.Text = (c.S.HistoryOn ? c.Store.Items.Count + (c.Store.Items.Count == 1 ? " copy" : " copies") + " in the history" : "Clipboard history off") + "   ·   v" + Program.Version;
            if (fillExcluded != null) fillExcluded();   // 1.6: the apps from the history change as it does
            if (historyCount != null) historyCount.Text = c.Store.Items.Count + (c.Store.Items.Count == 1 ? " item" : " items") + " in the history (" + c.Store.Items.Count(i => i.Pinned) + " pinned).";
            if (updateLine != null) updateLine.Text = "Hallow Capture " + Program.Version + ".  " + (c.UpdateText ?? "Checks for updates once a day and always asks before installing.");
        }
        public void CloseForReal() { closingForReal = true; Close(); }
    }
}
