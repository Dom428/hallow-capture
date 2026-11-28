// Hallow Capture - the main window: the capture buttons on top, then the settings (screenshots, hotkeys, clipboard history, look, about).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowCapture
{
    public class MainWindow : Window
    {
        readonly Controller c;
        TextBlock statusLine, historyCount, updateLine;
        readonly Dictionary<string, TextBox> keyBoxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, TextBlock> keyNotes = new Dictionary<string, TextBlock>();
        bool closingForReal;

        public MainWindow(Controller controller)
        {
            c = controller;
            Title = "Hallow Capture"; Width = 780; Height = 860; MinWidth = 640; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            Content = Build();
            Closing += (s, e) => { if (!closingForReal && !Snap.On) { e.Cancel = true; Hide(); } };
        }
        public void Rebuild() { Background = Ui.Res("Bg"); Foreground = Ui.Res("Text"); Content = Build(); Refresh(); }

        FrameworkElement Build()
        {
            keyBoxes.Clear(); keyNotes.Clear();
            var sp = new StackPanel { Margin = new Thickness(24, 18, 24, 24) };
            // header
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(new TextBlock { Text = "HALLOW", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Accent.Brush, VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(new TextBlock { Text = " Capture", FontSize = 22, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(new TextBlock { Text = "  v" + Program.Version, FontSize = 12, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) });
            head.Children.Add(title);
            sp.Children.Add(head);

            // capture buttons
            var acts = new WrapPanel();
            Action<string, string, string> act = (label, tip, mode) => { var b = Ui.Btn(label, tip, () => Go(mode)); b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(14, 9, 14, 9); acts.Children.Add(b); };
            act("Region", "Drag over any part of your screens", "region");
            act("Window", "Click a window to capture it whole", "window");
            act("Screen", "The screen the pointer is on", "screen");
            act("All screens", "Every monitor in one picture", "all");
            act("Scrolling", "Pick a window or the part that scrolls - it scrolls down by itself and stitches one long picture (Esc stops)", "scroll");
            act("Record", "Record a region to " + (c.S.RecordFormat == "gif" ? "GIF" : "MP4") + " - up to 60 seconds, no sound, never while a full-screen game runs", "record");
            act("Delayed", "Opens the region capture after " + c.S.Delay + " seconds - time to open a menu", "delayed");
            act("Text (OCR)", "Drag over text to copy it (Windows' own OCR)", "ocr");
            act("Colour", "Click any pixel to copy its #RRGGBB", "color");
            var hb = Ui.Btn("Clipboard history", "Your recent copies", () => c.OpenHistory(IntPtr.Zero)); hb.Margin = new Thickness(0, 0, 8, 8); hb.Padding = new Thickness(14, 9, 14, 9); acts.Children.Add(hb);
            var lb = Ui.Btn("Library", "Browse your captures and recordings by month, search them, copy them for Discord", () => c.OpenLibrary()); lb.Margin = new Thickness(0, 0, 8, 8); lb.Padding = new Thickness(14, 9, 14, 9); acts.Children.Add(lb);
            var actCard = new StackPanel(); actCard.Children.Add(acts);
            statusLine = Ui.Small(""); actCard.Children.Add(statusLine);
            sp.Children.Add(Ui.Card(actCard));

            sp.Children.Add(ScreenshotsCard());
            sp.Children.Add(HotkeysCard());
            sp.Children.Add(HistoryCard());
            sp.Children.Add(LookCard());
            sp.Children.Add(AboutCard());
            return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        void Go(string mode)
        {
            if (mode == "delayed") { c.StartCapture("region", c.S.Delay); return; }
            var err = c.StartCapture(mode, 0);
            if (err != null) statusLine.Text = err;
        }

        FrameworkElement ScreenshotsCard()
        {
            var s = c.S; var sp = new StackPanel();
            sp.Children.Add(Ui.Label("SCREENSHOTS"));
            sp.Children.Add(Ui.Switch("Copy every capture to the clipboard", s.AutoCopy, v => { s.AutoCopy = v; c.SettingsChanged(); }));
            sp.Children.Add(Ui.Switch("Save every capture to your captures folder", s.AutoSave, v => { s.AutoSave = v; c.SettingsChanged(); }));
            sp.Children.Add(Ui.Switch("Show the card after a capture (Copy, Save, Edit, Pin, OCR, Delete) - never over a full-screen game", s.ShowCard, v => { s.ShowCard = v; c.SettingsChanged(); }));
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var open = Ui.Btn("Open folder", "Open the captures folder", c.OpenFolder); open.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(open, Dock.Right);
            var change = Ui.Btn("Change...", "Pick another folder", null); change.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(change, Dock.Right);
            var reset = Ui.IconBtn("Reset", "Back to " + Paths.DefaultSaveRoot, null); reset.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(reset, Dock.Right);
            var folder = new TextBox { Text = s.SaveFolderRoot, IsReadOnly = true, Style = Ui.St("Field") };
            row.Children.Add(open); row.Children.Add(change); row.Children.Add(reset); row.Children.Add(folder);
            sp.Children.Add(row);
            var note = Ui.Small(""); sp.Children.Add(note);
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
            var fr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            fr.Children.Add(new TextBlock { Text = "Format", VerticalAlignment = VerticalAlignment.Center, Width = 110 });
            // WebP only shows up when Windows has a WebP encoder (WIC) - most PCs only have the decoder
            var fmts = Img.WebPAvailable ? new[] { "png", "jpg", "webp" } : new[] { "png", "jpg" };
            var fmt = new ComboBox { Style = Ui.St("Combo"), Width = 170, ItemsSource = fmts.Select(f => f == "png" ? "PNG" : f == "jpg" ? "JPG (smaller files)" : "WebP (smallest)").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(fmts, s.Format)) };
            fmt.SelectionChanged += (o, e) => { s.Format = fmts[Math.Max(0, fmt.SelectedIndex)]; c.SettingsChanged(); };
            fr.Children.Add(fmt);
            fr.Children.Add(new TextBlock { Text = "Delay", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 10, 0) });
            var dl = new ComboBox { Style = Ui.St("Combo"), Width = 110, ItemsSource = new[] { "3 seconds", "5 seconds", "10 seconds" }, SelectedIndex = s.Delay == 3 ? 0 : s.Delay == 10 ? 2 : 1 };
            dl.SelectionChanged += (o, e) => { s.Delay = dl.SelectedIndex == 0 ? 3 : dl.SelectedIndex == 2 ? 10 : 5; c.SettingsChanged(); };
            fr.Children.Add(dl);
            sp.Children.Add(fr);
            var rr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            rr.Children.Add(new TextBlock { Text = "Recordings", VerticalAlignment = VerticalAlignment.Center, Width = 110 });
            var rf = new ComboBox { Style = Ui.St("Combo"), Width = 170, ItemsSource = new[] { "MP4 video", "GIF animation" }, SelectedIndex = s.RecordFormat == "gif" ? 1 : 0 };
            rf.SelectionChanged += (o, e) => { s.RecordFormat = rf.SelectedIndex == 1 ? "gif" : "mp4"; c.SettingsChanged(); };
            rr.Children.Add(rf);
            rr.Children.Add(new TextBlock { Text = "Up to 60 s, no sound, saved next to your captures. MP4 uses Windows' own H.264 encoder (GIF if it's missing).", Foreground = Ui.Res("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), MaxWidth = 380 });
            sp.Children.Add(rr);
            // 1.2: Copy for Discord and the library's text search
            var dr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            dr.Children.Add(new TextBlock { Text = "Discord limit", VerticalAlignment = VerticalAlignment.Center, Width = 110 });
            var dlim = new ComboBox { Style = Ui.St("Combo"), Width = 170, ItemsSource = Discord.Limits.Select(n => n + " MB" + (n == 10 ? " (free)" : n == 50 ? " (Nitro Basic)" : "")).ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(Discord.Limits, s.DiscordLimitMb)) };
            dlim.SelectionChanged += (o, e) => { s.DiscordLimitMb = Discord.Limits[Math.Max(0, dlim.SelectedIndex)]; c.SettingsChanged(); };
            dr.Children.Add(dlim);
            dr.Children.Add(new TextBlock { Text = "\"Copy for Discord\" keeps recordings under this (re-encoded with Windows' Media Foundation when bigger). Pictures become a JPG under 10 MB.", Foreground = Ui.Res("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), MaxWidth = 380 });
            sp.Children.Add(dr);
            sp.Children.Add(Ui.Switch("Library text search - read the words in my pictures with Windows' OCR so I can search them (on this PC only, stored encrypted; off deletes it)", s.OcrSearch, v => c.SetOcrSearch(v)));
            sp.Children.Add(Ui.Small("In a game that uses exclusive full screen, Windows gives screenshot tools a black picture - Hallow Clips' Ctrl+Alt+P takes screenshots inside games."));
            return Ui.Card(sp);
        }

        FrameworkElement HotkeysCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("HOTKEYS"));
            sp.Children.Add(Ui.Small("Click a box and press the keys you want (Backspace clears it). Win+Shift+S and Win+V stay Windows' own."));
            var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition());
            int r = 0;
            foreach (var a in Hotkeys.Actions)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lab = new TextBlock { Text = Hotkeys.Label(a), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(lab, r); grid.Children.Add(lab);
                var box = new TextBox { Style = Ui.St("Field"), IsReadOnly = true, Cursor = Cursors.Hand, Margin = new Thickness(0, 4, 8, 4), ToolTip = "Click, then press the keys" };
                var action = a; Recorder(box, action);
                Grid.SetRow(box, r); Grid.SetColumn(box, 1); grid.Children.Add(box); keyBoxes[a] = box;
                var reset = Ui.IconBtn("Reset", "Back to the default", () => { c.S.Keys.Remove(action); c.SettingsChanged(); c.ApplyHotkeys(); Refresh(); });
                reset.Margin = new Thickness(0, 4, 8, 4); Grid.SetRow(reset, r); Grid.SetColumn(reset, 2); grid.Children.Add(reset);
                var note = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted") };
                Grid.SetRow(note, r); Grid.SetColumn(note, 3); grid.Children.Add(note); keyNotes[a] = note;
                r++;
            }
            sp.Children.Add(grid);
            var prt = c.PrtScOpensSnipping;
            var box2 = new Border { Background = Pal.B("#1A1522"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 12, 0, 0) };
            var bs = new StackPanel();
            bs.Children.Add(new TextBlock { Text = prt ? "The Print Screen key opens Windows' Snipping Tool on this PC" : "The Print Screen key is free on this PC", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            bs.Children.Add(Ui.Small(prt
                ? "So Hallow Capture uses Ctrl+PrtSc for a region instead. To use PrtSc on its own: Windows Settings > Accessibility > Keyboard > turn off \"Use the Print screen key to open screen capture\", then press Reset next to \"Capture a region\" (or restart Hallow Capture). Hallow Capture never changes that setting itself."
                : "Windows' \"Use the Print screen key to open screen capture\" is off, so PrtSc captures a region with Hallow Capture."));
            var open = Ui.Btn("Open Windows keyboard settings", "Opens Windows Settings > Accessibility > Keyboard (you change it there)", () => { try { Process.Start("ms-settings:easeofaccess-keyboard"); } catch { } });
            open.HorizontalAlignment = HorizontalAlignment.Left; open.Margin = new Thickness(0, 8, 0, 0); bs.Children.Add(open);
            box2.Child = bs; sp.Children.Add(box2);
            return Ui.Card(sp);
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

        FrameworkElement HistoryCard()
        {
            var s = c.S; var sp = new StackPanel();
            sp.Children.Add(Ui.Label("CLIPBOARD HISTORY"));
            sp.Children.Add(Ui.Switch("Keep a clipboard history (" + Hotkeys.Effective(s, "history", c.PrtScOpensSnipping) + " opens it)", s.HistoryOn, v => { s.HistoryOn = v; c.SettingsChanged(); }));
            sp.Children.Add(Ui.Switch("Pause history - nothing new is kept until you turn this off", s.HistoryPaused, v => c.SetPaused(v)));
            sp.Children.Add(Ui.Switch("Forget items that look like passwords or codes after 1 minute", s.ForgetSecrets, v => { s.ForgetSecrets = v; c.SettingsChanged(); }));
            var lim = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            lim.Children.Add(new TextBlock { Text = "Keep up to", VerticalAlignment = VerticalAlignment.Center, Width = 110 });
            var counts = new[] { 50, 100, 200, 500, 1000 };
            var mx = new ComboBox { Style = Ui.St("Combo"), Width = 120, ItemsSource = counts.Select(n => n + " items").ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(counts, s.MaxItems)) };
            if (Array.IndexOf(counts, s.MaxItems) < 0) mx.SelectedIndex = 2;
            mx.SelectionChanged += (o, e) => { s.MaxItems = counts[mx.SelectedIndex]; c.SettingsChanged(); };
            lim.Children.Add(mx);
            lim.Children.Add(new TextBlock { Text = "for", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 10, 0) });
            var days = new[] { 1, 7, 30, 90 };
            var dd = new ComboBox { Style = Ui.St("Combo"), Width = 110, ItemsSource = days.Select(n => n == 1 ? "1 day" : n + " days").ToList(), SelectedIndex = Array.IndexOf(days, s.MaxDays) < 0 ? 2 : Array.IndexOf(days, s.MaxDays) };
            dd.SelectionChanged += (o, e) => { s.MaxDays = days[dd.SelectedIndex]; c.SettingsChanged(); };
            lim.Children.Add(dd);
            var clear = Ui.Btn("Clear all...", "Clear the history (pinned items stay)", () => { if (c.AskClear(this)) Refresh(); }); clear.Margin = new Thickness(16, 0, 0, 0);
            lim.Children.Add(clear);
            sp.Children.Add(lim);
            historyCount = Ui.Small(""); historyCount.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(historyCount);
            var priv = new Border { Background = Pal.B("#1A1522"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 10, 0, 0) };
            var ps = new StackPanel();
            ps.Children.Add(Icons.WithText("shield-halved", "Private by design", 13, Accent.Brush));
            ((TextBlock)((StackPanel)ps.Children[0]).Children[1]).FontWeight = FontWeights.SemiBold; ((TextBlock)((StackPanel)ps.Children[0]).Children[1]).Foreground = Ui.Res("Text");
            ps.Children.Add(Ui.Small("Encrypted for your Windows account (DPAPI) in " + Paths.HistoryDir + ". Never synced, never sent anywhere, and other Hallow apps only ever see how many items there are. " +
                "Not kept: copies from password managers (Hallow Keys, Hallow Authenticator, NordPass, KeePass, Bitwarden, 1Password and more), anything an app marks private, and nothing while history is paused."));
            priv.Child = ps; sp.Children.Add(priv);
            return Ui.Card(sp);
        }

        FrameworkElement LookCard()
        {
            var s = c.S; var sp = new StackPanel();
            sp.Children.Add(Ui.Label("LOOK AND HALLOW FAMILY"));
            var lr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            lr.Children.Add(new TextBlock { Text = "Light or dark", VerticalAlignment = VerticalAlignment.Center, Width = 110 });
            var looks = new[] { Look.Follow, Look.Light, Look.Dark };
            var lk = new ComboBox { Style = Ui.St("Combo"), Width = 230, ItemsSource = new[] { "Same as Hallow (theme.json)", "Light", "Dark" }, SelectedIndex = Math.Max(0, Array.IndexOf(looks, s.Look)) };
            lk.SelectionChanged += (o, e) => { s.Look = looks[lk.SelectedIndex]; c.SettingsChanged(); Dispatcher.BeginInvoke(new Action(() => c.ApplyLook(true))); };
            lr.Children.Add(lk); sp.Children.Add(lr);
            sp.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", s.UseHallowAccent, v => { s.UseHallowAccent = v; c.SettingsChanged(); Dispatcher.BeginInvoke(new Action(() => c.ApplyLook(true))); }));
            sp.Children.Add(Ui.Switch("Use the Hallow icon (when Hallow Hub runs, Capture is in its tray menu instead of having its own icon)", s.UseHallowIcon, v => { s.UseHallowIcon = v; c.SettingsChanged(); }));
            return Ui.Card(sp);
        }

        FrameworkElement AboutCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("ABOUT"));
            updateLine = Ui.Small(""); sp.Children.Add(updateLine);
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var up = Ui.Btn("Check for updates", "Looks for a newer version on GitHub (asks before installing)", () => { if (c.HasUpdate) c.InstallUpdate(this); else { c.CheckForUpdate(true); Refresh(); } }); up.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(up);
            var cr = Ui.Btn("Crash reports", "Reports stay on this PC", () => { try { Directory.CreateDirectory(Crash.Dir); Process.Start("explorer.exe", "\"" + Crash.Dir + "\""); } catch { } }); cr.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(cr);
            var q = Ui.Btn("Quit", "Close Hallow Capture (hotkeys and history stop)", () => c.Quit()); row.Children.Add(q);
            sp.Children.Add(row);
            sp.Children.Add(Ui.Small("OCR uses Windows' own text recognition" + (Snap.On ? "" : (Ocr.Language != null ? " (" + Ocr.Language + ")" : " - no OCR language is installed")) + ", on this PC only. Icons: Font Awesome Free (CC BY 4.0)."));
            return Ui.Card(sp);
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
            statusLine.Text = (taken.Count > 0 ? "Taken by another app: " + string.Join(", ", taken) + ".  " : "") + c.S.Today(DateTime.Now) + " captures today" + (c.S.HistoryPaused ? "  ·  clipboard history paused" : "");
            if (historyCount != null) historyCount.Text = c.Store.Items.Count + (c.Store.Items.Count == 1 ? " item" : " items") + " in the history (" + c.Store.Items.Count(i => i.Pinned) + " pinned).";
            if (updateLine != null) updateLine.Text = "Hallow Capture " + Program.Version + ".  " + (c.UpdateText ?? "Checks GitHub for updates once a day and always asks before installing.");
        }
        public void CloseForReal() { closingForReal = true; Close(); }
    }
}
