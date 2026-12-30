// Hallow Capture - after a capture: a small card bottom-right with the picture and Copy, Save as, Edit, Pin, Copy path (1.4), OCR, Delete.
// It never takes focus (WS_EX_NOACTIVATE) and hides by itself after 8 seconds unless the pointer is on it.
// The pin window: the picture always on top, borderless - drag it, scroll to zoom, Esc (or double-click) closes it.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowCapture
{
    public class CaptureCard : Window
    {
        public BitmapSource Picture; public string File; public bool Long, Wide;   // 1.5: Wide = a scrolling capture that went right
        public Action OnCopy, OnSave, OnEdit, OnPin, OnOcr, OnDelete, OnDiscord, OnPaint, OnCopyPath;
        public readonly bool Paint;   // 1.2: Hallow Paint is installed -> "Edit in Hallow Paint"
        readonly DispatcherTimer hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        TextBlock line;

        public CaptureCard(BitmapSource pic, string file, string note) : this(pic, file, note, false) { }
        public CaptureCard(BitmapSource pic, string file, string note, bool paint)
        {
            Picture = pic; File = file; Paint = paint;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; FontFamily = new FontFamily("Segoe UI"); FontSize = 12; Title = "Hallow Capture";
            Foreground = Ui.Res("Text");
            WinFlags.NoActivate(this, false);
            Content = Build(note);
            hide.Tick += (s, e) => { if (!IsMouseOver) { hide.Stop(); Close(); } };
            MouseEnter += (s, e) => hide.Stop(); MouseLeave += (s, e) => { hide.Stop(); hide.Start(); };
        }
        FrameworkElement Build(string note)
        {
            var sp = new StackPanel { Width = CardWidth };   // 1.4: a little wider for seven actions
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var close = Ui.GhostIcon("Close", "Close", Close); close.Padding = new Thickness(6); close.Width = 26; close.Height = 26; DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            var isLong = Picture != null && Picture.PixelHeight > Picture.PixelWidth * 2.2;
            var isWide = Picture != null && Picture.PixelWidth > Picture.PixelHeight * 3.2 && Picture.PixelWidth > CardWidth * 1.6;
            var title = Icons.WithText(isLong ? "arrows-up-down" : isWide ? "arrow-right-arrow-left" : "camera", (isLong || isWide ? "Scrolling capture   " : "Captured   ") + (Picture == null ? "" : Picture.PixelWidth + " × " + Picture.PixelHeight), 13, Accent.Brush);
            ((TextBlock)((StackPanel)title).Children[1]).FontWeight = FontWeights.SemiBold; ((TextBlock)((StackPanel)title).Children[1]).Foreground = Ui.Res("Text");
            title.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(title);
            sp.Children.Add(head);
            var img = new Image { Source = Picture, Stretch = Stretch.Uniform, MaxHeight = 180, MaxWidth = CardWidth, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            UIElement shown = img; Long = Picture != null && Picture.PixelHeight > Picture.PixelWidth * 2.2;
            if (Long)
            {
                // a scrolling capture: the whole long picture, fit to the card's width - scroll the preview to see all of it
                img.MaxHeight = double.PositiveInfinity; img.Width = Math.Min(Picture.PixelWidth, CardWidth - 20); img.MaxWidth = CardWidth - 20;
                shown = new ScrollViewer { Content = img, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = 288 };
            }
            Wide = !Long && isWide;
            if (Wide)
            {
                // 1.5: a wide scrolling capture: the whole picture fit to the frame's height - scroll sideways (Shift+wheel) to see all of it
                img.MaxWidth = double.PositiveInfinity; img.MaxHeight = 166; img.Height = Math.Min(Picture.PixelHeight, 166); img.HorizontalAlignment = HorizontalAlignment.Left;
                var sv = new ScrollViewer { Content = img, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 180 };
                sv.PreviewMouseWheel += (s, e) => { sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta); e.Handled = true; };   // the wheel scrolls sideways here
                shown = sv;
            }
            var frame = new Border { Background = Pal.B("#0F1114"), CornerRadius = new CornerRadius(12), Padding = new Thickness(4), Child = shown, Height = Long ? 296 : 188, Cursor = Cursors.Hand, ToolTip = Long || Wide ? "Scroll to see the whole picture · double-click opens the editor" : "Open in the editor" };
            if (Long || Wide) frame.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) Fire(OnEdit); };
            else frame.MouseLeftButtonUp += (s, e) => Fire(OnEdit);
            Ui.Round((FrameworkElement)shown, 8); sp.Children.Add(frame);
            line = new TextBlock { Text = note, Foreground = Ui.Res("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 2, 8) };
            sp.Children.Add(line);
            var row = new UniformGrid6(7);
            row.Add(Btn("Copy", "Copy to the clipboard", () => Fire(OnCopy)));
            row.Add(Btn("Save as", "Save it under another name or somewhere else", () => Fire(OnSave)));
            row.Add(Btn("Edit", "Crop, arrows, text, blur...", () => Fire(OnEdit)));
            row.Add(Btn("Pin", "Keep it on top of everything", () => Fire(OnPin)));
            row.Add(Btn("Copy path", File != null ? "Copy the file's full path (in quotes, like Windows' Copy as path)" : "Save it to your captures folder and copy the file's full path", () => Fire(OnCopyPath)));
            row.Add(Btn("OCR", "Copy the text in it", () => Fire(OnOcr)));
            row.Add(Btn("Delete", File != null ? "Move the file to the Recycle Bin" : "Throw it away", () => Fire(OnDelete)));
            sp.Children.Add(row.Panel);
            // 1.2: Copy for Discord, and Edit in Hallow Paint when it's installed
            sp.Children.Add(ExtraRow(Btn2("Copy for Discord", "A JPG under 10 MB on the clipboard as a file - paste it into the chat", () => Fire(OnDiscord)),
                Paint ? Btn2("Edit in Hallow Paint", "Open the capture in Hallow Paint", () => Fire(OnPaint)) : null));
            return Frame(sp);
        }
        static FrameworkElement Btn(string label, string tip, Action a)
        {
            var b = ActionBtn(label, tip); b.Click += (s, e) => a();
            return b;
        }
        // 1.3: a quiet action - icon over a small label, no fill or line until the mouse is on it (the card and the recording card)
        public static Button ActionBtn(string label, string tip)
        {
            var b = new Button { Style = Ui.St("Ghost"), ToolTip = tip, Padding = new Thickness(0, 7, 0, 6), Margin = new Thickness(1, 0, 1, 0) };
            var st = new StackPanel();
            var ic = Icons.Make(Icons.ForLabel(label), 15, null); ic.HorizontalAlignment = HorizontalAlignment.Center; st.Children.Add(ic);
            ((System.Windows.Shapes.Shape)ic).SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
            st.Children.Add(new TextBlock { Text = label, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
            b.Content = st;
            return b;
        }
        // 1.3: the floating card - a soft panel with a hairline (no accent frame), 10 px corners
        public static Border Frame(UIElement child) { return new Border { Background = Ui.Res("Panel"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 10, 12, 12), Child = child, Margin = new Thickness(8) }; }
        void Fire(Action a) { if (a != null) a(); }
        // a wide button with its icon beside the label (the second row: Copy for Discord / Edit in Hallow Paint)
        public static Button Btn2(string label, string tip, Action a)
        {
            var b = new Button { Style = Ui.St("Ghost"), Background = Ui.Res("PanelHi"), ToolTip = tip, Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(1, 8, 1, 0), HorizontalContentAlignment = HorizontalAlignment.Center };
            var st = Icons.WithText(Icons.ForLabel(label), label, 13, null); ((TextBlock)((StackPanel)st).Children[1]).FontSize = 11.5;
            ((System.Windows.Shapes.Shape)((StackPanel)st).Children[0]).SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
            b.Content = st; b.Click += (s, e) => a();
            return b;
        }
        public static Grid ExtraRow(FrameworkElement a, FrameworkElement b)
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(a);
            if (b != null) { g.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(b, 1); g.Children.Add(b); }
            return g;
        }
        public void Note(string text) { if (line != null) line.Text = text; hide.Stop(); hide.Start(); }
        public void ShowAt(Rect work)
        {
            Show(); UpdateLayout();
            Left = work.Right - ActualWidth - 6; Top = work.Bottom - ActualHeight - 6;
            hide.Start();
        }
        public const double CardWidth = 364;
        // a row of equal buttons
        class UniformGrid6
        {
            public readonly Grid Panel = new Grid(); int n;
            public UniformGrid6(int columns) { for (int i = 0; i < columns; i++) Panel.ColumnDefinitions.Add(new ColumnDefinition()); }
            public void Add(FrameworkElement e) { Grid.SetColumn(e, n++); Panel.Children.Add(e); }
        }
    }

    public class PinWindow : Window
    {
        readonly BitmapSource pic; double zoom = 1; readonly Image img;
        public Action<BitmapSource> CopyOut;
        public PinWindow(BitmapSource picture)
        {
            pic = picture;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize;
            Title = "Hallow Capture - Pin"; SizeToContent = SizeToContent.WidthAndHeight; FontFamily = new FontFamily("Segoe UI");
            img = new Image { Source = pic, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var g = new Grid(); g.Children.Add(img);
            var tag = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x0F, 0x11, 0x14)), CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 2, 7, 3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            var tagText = new TextBlock { Foreground = Brushes.White, FontSize = 11 }; tag.Child = tagText; g.Children.Add(tag);
            Content = new Border { BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0x7E, 0x83, 0x8A)), BorderThickness = new Thickness(1), Child = g, Background = Brushes.Black };   // 1.3: a neutral hairline, no accent frame
            double fit = Math.Min(1, Math.Min(SystemParameters.WorkArea.Width * 0.7 / pic.PixelWidth, SystemParameters.WorkArea.Height * 0.7 / pic.PixelHeight));
            SetZoom(fit);
            MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) Close(); else try { DragMove(); } catch { } };
            MouseWheel += (s, e) => { SetZoom(zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1)); tagText.Text = Math.Round(zoom * 100) + "%"; tag.Visibility = Visibility.Visible; };
            MouseLeave += (s, e) => tag.Visibility = Visibility.Collapsed;
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && CopyOut != null) CopyOut(pic); };
            var menu = new ContextMenu();
            var mc = new MenuItem { Header = "Copy" }; mc.Click += (s, e) => { if (CopyOut != null) CopyOut(pic); }; menu.Items.Add(mc);
            var m1 = new MenuItem { Header = "Actual size (100%)" }; m1.Click += (s, e) => SetZoom(1); menu.Items.Add(m1);
            var mx = new MenuItem { Header = "Close  (Esc)" }; mx.Click += (s, e) => Close(); menu.Items.Add(mx);
            ContextMenu = menu;
            ToolTip = "Drag to move · scroll to zoom · Esc or double-click closes";
        }
        public double Zoom { get { return zoom; } }
        public void SetZoom(double z)
        {
            zoom = Math.Max(0.1, Math.Min(8, z));
            // the picture is shown at its real pixel size on a 100% screen (WPF units = pixels at 96 dpi)
            img.Width = Math.Max(24, pic.PixelWidth * zoom); img.Height = Math.Max(24, pic.PixelHeight * zoom);
        }
    }
}
