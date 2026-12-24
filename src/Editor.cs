// Hallow Capture - the editor: crop, arrow, rectangle, highlight box, highlighter, text, text label (text on a filled background),
// numbered steps, blur and pixelate, undo / redo, copy / save.
// Blur and pixelate change the picture's pixels themselves (each block is replaced by its average - the detail is gone, not hidden
// under a layer), so the saved PNG can't be "un-blurred". Saving over the capture file replaces the original on disk.
using System;
using System.Collections.Generic;
using System.Globalization;

using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace HallowCapture
{
    // ---- pixel operations on Bgra32 arrays (pure, tested)
    public static class EditOps
    {
        public static byte[] Copy(byte[] px) { var c = new byte[px.Length]; Buffer.BlockCopy(px, 0, c, 0, px.Length); return c; }
        // every block x block cell inside r becomes the average colour of that cell (destructive)
        public static byte[] Pixelate(byte[] px, int w, int h, PxRect r, int block)
        {
            var o = Copy(px); var c = r.Intersect(new PxRect(0, 0, w, h)); if (c.IsEmpty || block < 2) return o;
            for (int by = c.Y; by < c.Bottom; by += block)
                for (int bx = c.X; bx < c.Right; bx += block)
                {
                    int ex = Math.Min(bx + block, c.Right), ey = Math.Min(by + block, c.Bottom); long sb = 0, sg = 0, sr = 0, sa = 0; int n = 0;
                    for (int y = by; y < ey; y++) for (int x = bx; x < ex; x++) { int i = (y * w + x) * 4; sb += px[i]; sg += px[i + 1]; sr += px[i + 2]; sa += px[i + 3]; n++; }
                    byte b = (byte)(sb / n), g = (byte)(sg / n), rr = (byte)(sr / n), a = (byte)(sa / n);
                    for (int y = by; y < ey; y++) for (int x = bx; x < ex; x++) { int i = (y * w + x) * 4; o[i] = b; o[i + 1] = g; o[i + 2] = rr; o[i + 3] = a; }
                }
            return o;
        }
        // blur = pixelate first (the detail is destroyed), then smooth the blocks with a box blur so it looks soft
        public static byte[] Blur(byte[] px, int w, int h, PxRect r, int strength)
        {
            var c = r.Intersect(new PxRect(0, 0, w, h)); var o = Pixelate(px, w, h, c, Math.Max(4, strength)); if (c.IsEmpty) return o;
            int rad = Math.Max(2, strength / 2);
            for (int pass = 0; pass < 2; pass++)
            {
                var src = Copy(o);
                for (int y = c.Y; y < c.Bottom; y++)
                    for (int x = c.X; x < c.Right; x++)
                    {
                        long sb = 0, sg = 0, sr = 0; int n = 0;
                        for (int k = -rad; k <= rad; k++) { int xx = Math.Max(c.X, Math.Min(c.Right - 1, pass == 0 ? x + k : x)), yy = Math.Max(c.Y, Math.Min(c.Bottom - 1, pass == 0 ? y : y + k)); int i = (yy * w + xx) * 4; sb += src[i]; sg += src[i + 1]; sr += src[i + 2]; n++; }
                        int j = (y * w + x) * 4; o[j] = (byte)(sb / n); o[j + 1] = (byte)(sg / n); o[j + 2] = (byte)(sr / n);
                    }
            }
            return o;
        }
        public static byte[] Crop(byte[] px, int w, int h, PxRect r)
        {
            var c = r.Intersect(new PxRect(0, 0, w, h)); var o = new byte[c.W * c.H * 4];
            for (int y = 0; y < c.H; y++) Buffer.BlockCopy(px, ((c.Y + y) * w + c.X) * 4, o, y * c.W * 4, c.W * 4);
            return o;
        }
        public static int BlockFor(int w, int h) { return Math.Max(10, Math.Min(w, h) / 50); }
        // quick redact: several rectangles at once, each with a block size that suits its height (text stays unreadable)
        public static byte[] PixelateMany(byte[] px, int w, int h, IEnumerable<PxRect> rects)
        {
            var o = px;
            foreach (var r in rects) o = Pixelate(o, w, h, r, Math.Max(6, Math.Min(BlockFor(w, h), r.H / 2)));
            return o == px ? Copy(px) : o;
        }
    }

    public class Annot
    {
        public string Kind;   // arrow | rect | box | highlight | text | label | step   (1.4: box = a see-through filled box, label = text on a filled background)
        public Color Color;
        public double X1, Y1, X2, Y2;
        public List<Point> Points;
        public string Text; public int Number; public double Size = 1;
        public Annot Moved(double dx, double dy)
        {
            return new Annot { Kind = Kind, Color = Color, X1 = X1 + dx, Y1 = Y1 + dy, X2 = X2 + dx, Y2 = Y2 + dy, Text = Text, Number = Number, Size = Size, Points = Points == null ? null : Points.Select(p => new Point(p.X + dx, p.Y + dy)).ToList() };
        }
        // line thickness that suits the picture size
        public static double Thick(double size) { return Math.Max(3, Math.Round(size * 3)); }
        public void Draw(DrawingContext dc)
        {
            double t = Thick(Size); var br = new SolidColorBrush(Color); br.Freeze();
            if (Kind == "rect") { dc.DrawRectangle(null, new Pen(br, t) { LineJoin = PenLineJoin.Round }, new Rect(new Point(X1, Y1), new Point(X2, Y2))); return; }
            if (Kind == "box")
            {
                // 1.4: a highlight box - the colour laid over the part like a marker, the picture still shows through
                var fb = new SolidColorBrush(Color.FromArgb(BoxAlpha, Color.R, Color.G, Color.B)); fb.Freeze();
                dc.DrawRoundedRectangle(fb, null, new Rect(new Point(X1, Y1), new Point(X2, Y2)), t, t); return;
            }
            if (Kind == "label" && !string.IsNullOrEmpty(Text))
            {
                // 1.4: text on a filled, rounded background in the colour (the text black or white, whichever reads)
                var ft = Img.Text(Text, 14 + t * 3, Lum(Color) > 0.6 ? Brushes.Black : Brushes.White, true);
                var r = LabelRect(ft.Width, ft.Height, t);
                dc.DrawRoundedRectangle(br, null, r, t * 1.6, t * 1.6);
                dc.DrawText(ft, new Point(r.X + LabelPad(t), r.Y + LabelPad(t) / 2)); return;
            }
            if (Kind == "arrow")
            {
                var a = new Point(X1, Y1); var b = new Point(X2, Y2); var v = b - a; if (v.Length < 1) return; v.Normalize();
                double head = t * 4.2; var n = new Vector(-v.Y, v.X);
                var bas = b - v * head;
                dc.DrawLine(new Pen(br, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Flat }, a, bas + v * 1);
                var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(b, true, true); c.LineTo(bas + n * head * 0.55, true, false); c.LineTo(bas - n * head * 0.55, true, false); }
                g.Freeze(); dc.DrawGeometry(br, new Pen(br, 1) { LineJoin = PenLineJoin.Round }, g); return;
            }
            if (Kind == "highlight" && Points != null && Points.Count > 0)
            {
                var hb = new SolidColorBrush(Color.FromArgb(0x70, Color.R, Color.G, Color.B)); hb.Freeze();
                var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(Points[0], false, false); c.PolyLineTo(Points.Skip(1).DefaultIfEmpty(Points[0]).ToList(), true, true); }
                g.Freeze(); dc.DrawGeometry(null, new Pen(hb, t * 6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g); return;
            }
            if (Kind == "text" && !string.IsNullOrEmpty(Text))
            {
                var ft = Img.Text(Text, 14 + t * 3, br, true);
                var geo = ft.BuildGeometry(new Point(X1, Y1));
                var halo = Lum(Color) > 0.5 ? Color.FromArgb(0xD0, 0x10, 0x0C, 0x16) : Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF);
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(halo), Math.Max(2, t)) { LineJoin = PenLineJoin.Round }, geo);
                dc.DrawGeometry(br, null, geo); return;
            }
            if (Kind == "step")
            {
                double r = 8 + t * 2.6; var c = new Point(X1, Y1);
                dc.DrawEllipse(br, new Pen(Brushes.White, Math.Max(1.5, t / 2)), c, r, r);
                var ft = Img.Text(Number.ToString(CultureInfo.InvariantCulture), r * 1.15, Lum(Color) > 0.6 ? Brushes.Black : Brushes.White, true);
                dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2));
            }
        }
        public static double Lum(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; }
        public const byte BoxAlpha = 0x60;
        public static double LabelPad(double t) { return 6 + t * 1.5; }
        public Rect LabelRect(double textW, double textH, double t) { var p = LabelPad(t); return new Rect(X1, Y1, textW + p * 2, textH + p); }
    }

    public class EditState { public byte[] Px; public int W, H; public List<Annot> Annots = new List<Annot>(); }

    // the picture and its marks, with undo / redo (a state shares the pixel array until blur / pixelate / crop makes a new one)
    public class EditorDoc
    {
        public EditState Cur;
        readonly Stack<EditState> undo = new Stack<EditState>(), redo = new Stack<EditState>();
        public event Action Changed;
        public EditorDoc(BitmapSource b) { var n = Img.Normalize(b, false); Cur = new EditState { Px = Img.Pixels(n), W = n.PixelWidth, H = n.PixelHeight }; }
        public double SizeFactor { get { return Math.Max(0.8, Math.Min(3, Math.Max(Cur.W, Cur.H) / 1400.0)); } }
        public int NextStep { get { return Cur.Annots.Where(a => a.Kind == "step").Select(a => a.Number).DefaultIfEmpty(0).Max() + 1; } }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        void Push(EditState next) { undo.Push(Cur); if (undo.Count > 40) Trim(); Cur = next; redo.Clear(); Fire(); }
        void Trim() { var keep = undo.Take(40).Reverse().ToList(); undo.Clear(); foreach (var s in keep) undo.Push(s); }
        void Fire() { var c = Changed; if (c != null) c(); }
        EditState With(byte[] px, int w, int h, List<Annot> annots) { return new EditState { Px = px, W = w, H = h, Annots = annots }; }
        public void Add(Annot a) { a.Size = SizeFactor; var l = new List<Annot>(Cur.Annots); l.Add(a); Push(With(Cur.Px, Cur.W, Cur.H, l)); }
        public void Pixelate(PxRect r) { if (r.Intersect(new PxRect(0, 0, Cur.W, Cur.H)).IsEmpty) return; Push(With(EditOps.Pixelate(Cur.Px, Cur.W, Cur.H, r, EditOps.BlockFor(Cur.W, Cur.H)), Cur.W, Cur.H, new List<Annot>(Cur.Annots))); }
        public void Blur(PxRect r) { if (r.Intersect(new PxRect(0, 0, Cur.W, Cur.H)).IsEmpty) return; Push(With(EditOps.Blur(Cur.Px, Cur.W, Cur.H, r, EditOps.BlockFor(Cur.W, Cur.H) + 4), Cur.W, Cur.H, new List<Annot>(Cur.Annots))); }
        public void PixelateMany(List<PxRect> rects)
        {
            var inside = rects.Where(r => !r.Intersect(new PxRect(0, 0, Cur.W, Cur.H)).IsEmpty).ToList(); if (inside.Count == 0) return;
            Push(With(EditOps.PixelateMany(Cur.Px, Cur.W, Cur.H, inside), Cur.W, Cur.H, new List<Annot>(Cur.Annots)));
        }
        public void Crop(PxRect r)
        {
            var c = r.Intersect(new PxRect(0, 0, Cur.W, Cur.H)); if (c.W < 2 || c.H < 2) return;
            Push(With(EditOps.Crop(Cur.Px, Cur.W, Cur.H, c), c.W, c.H, Cur.Annots.Select(a => a.Moved(-c.X, -c.Y)).ToList()));
        }
        public void Undo() { if (undo.Count == 0) return; redo.Push(Cur); Cur = undo.Pop(); Fire(); }
        public void Redo() { if (redo.Count == 0) return; undo.Push(Cur); Cur = redo.Pop(); Fire(); }
        public BitmapSource Base { get { return Img.Make(Cur.W, Cur.H, Cur.Px); } }
        public Drawing Marks()
        {
            var dg = new DrawingGroup();
            using (var dc = dg.Open()) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Cur.W, Cur.H)); foreach (var a in Cur.Annots) a.Draw(dc); }
            dg.ClipGeometry = new RectangleGeometry(new Rect(0, 0, Cur.W, Cur.H)); dg.Freeze(); return dg;
        }
        // the finished picture: pixels + marks, flattened
        public BitmapSource Render()
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) { dc.DrawImage(Base, new Rect(0, 0, Cur.W, Cur.H)); foreach (var a in Cur.Annots) a.Draw(dc); }
            var rtb = new RenderTargetBitmap(Cur.W, Cur.H, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
            return Img.Normalize(rtb, false);
        }
    }

    public class EditorWindow : Window
    {
        public readonly EditorDoc Doc;
        public string FilePath;   // the capture's file (Save writes over it), or null
        public Func<BitmapSource, string, string> SaveTo;   // (picture, path) -> error or null
        public Action<BitmapSource> CopyOut, PinOut;
        public Func<string> NewPath;                          // a fresh path in the save folder
        string tool = "arrow"; Color color = Color.FromRgb(0xF0, 0x3E, 0x3E);
        readonly Grid surface = new Grid(); readonly Image baseImg = new Image(); readonly Image marksImg = new Image(); readonly Canvas live = new Canvas();
        readonly Viewbox view = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        readonly Dictionary<string, ToggleButton> toolBtns = new Dictionary<string, ToggleButton>();
        readonly List<Border> swatches = new List<Border>();
        Button undoBtn, redoBtn; TextBlock status; TextBox typing; Point typingAt; bool typingLabel;
        Point start; bool down; List<Point> stroke; UIElement preview;
        public static readonly Color[] Colours = { Color.FromRgb(0xF0, 0x3E, 0x3E), Color.FromRgb(0xFF, 0xC8, 0x2E), Color.FromRgb(0x2E, 0xC4, 0x6A), Color.FromRgb(0x3B, 0x8B, 0xF0), Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0x14, 0x10, 0x1A) };
        public static readonly string[] Tools = { "crop", "arrow", "rect", "box", "highlight", "text", "label", "step", "blur", "pixelate" };
        static string ToolLabel(string t) { switch (t) { case "crop": return "Crop"; case "arrow": return "Arrow"; case "rect": return "Rectangle"; case "box": return "Highlight box"; case "highlight": return "Highlighter"; case "text": return "Text"; case "label": return "Text label"; case "step": return "Step"; case "blur": return "Blur"; default: return "Pixelate"; } }
        // the one-letter keys for the tools (1.4: M = highlight box, L = text label)
        public static readonly Dictionary<Key, string> ToolKeys = new Dictionary<Key, string> { { Key.C, "crop" }, { Key.A, "arrow" }, { Key.R, "rect" }, { Key.M, "box" }, { Key.H, "highlight" }, { Key.T, "text" }, { Key.L, "label" }, { Key.N, "step" }, { Key.B, "blur" }, { Key.P, "pixelate" } };
        static string ToolTipFor(string t)
        {
            switch (t)
            {
                case "crop": return "Crop (C): drag the part to keep"; case "arrow": return "Arrow (A)"; case "rect": return "Rectangle (R)"; case "highlight": return "Highlighter (H)";
                case "box": return "Highlight box (M): drag over what to point out - it stays readable"; case "label": return "Text label (L): click, type, Enter - text on a filled background";
                case "text": return "Text (T): click, type, Enter"; case "step": return "Numbered step (N): click to place 1, 2, 3...";
                case "blur": return "Blur (B): drag over what to hide - permanent in the saved picture"; default: return "Pixelate (P): drag over what to hide - permanent in the saved picture";
            }
        }

        public EditorWindow(BitmapSource picture, string file)
        {
            Doc = new EditorDoc(picture); FilePath = file;
            Title = "Hallow Capture - Editor"; Width = 1100; Height = 760; MinWidth = 880; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel();
            root.Children.Add(Toolbar()); DockPanel.SetDock(root.Children[0], Dock.Top);
            status = new TextBlock { Foreground = Ui.Res("Muted"), Margin = new Thickness(16, 6, 16, 8), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
            DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
            RenderOptions.SetBitmapScalingMode(baseImg, BitmapScalingMode.HighQuality);
            surface.Children.Add(baseImg); surface.Children.Add(marksImg); surface.Children.Add(live);
            surface.Background = Brushes.Transparent; surface.Cursor = Cursors.Cross; surface.ClipToBounds = true;
            view.Child = surface;
            redactBar = RedactBar(); DockPanel.SetDock(redactBar, Dock.Top); root.Children.Add(redactBar);
            UIElement stageChild = view;
            if (Doc.Cur.H > Doc.Cur.W * 2.2)
            {
                // a long (scrolling) capture: fit the width and scroll down it
                var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = view };
                sv.SizeChanged += (s, e) => view.Width = Math.Max(50, Math.Min(Doc.Cur.W, sv.ViewportWidth > 0 ? sv.ViewportWidth : sv.ActualWidth - 20));
                stageChild = sv; Tall = true;
            }
            var stage = new Border { Background = Pal.B("#1A1522"), CornerRadius = new CornerRadius(10), Margin = new Thickness(16, 4, 16, 0), Padding = new Thickness(12), Child = stageChild };   // 1.3: a quiet well, no line
            root.Children.Add(stage);
            Content = root;
            surface.MouseLeftButtonDown += Down; surface.MouseMove += Move; surface.MouseLeftButtonUp += Up;
            PreviewKeyDown += Keys;
            Doc.Changed += () => { if (redact != null) EndRedact(); else Redraw(); };
            SetTool("arrow"); Redraw();
        }

        FrameworkElement Toolbar()
        {
            var bar = new DockPanel { Margin = new Thickness(16, 10, 16, 8), LastChildFill = false };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var t in Tools)
            {
                var tb = new SwitchToggle { Content = ToolLabel(t), Tag = "icon", Style = Ui.St("Tool"), Padding = new Thickness(10, 9, 10, 9), Margin = new Thickness(0, 0, 2, 0), ToolTip = ToolTipFor(t) };
                var name = t; tb.Click += (s, e) => SetTool(name); toolBtns[t] = tb; left.Children.Add(tb);
                if (t == "crop" || t == "step") left.Children.Add(Gap());   // 1.4: crop | the marks | the two that hide things
            }
            left.Children.Add(Gap());
            foreach (var c in Colours)
            {
                var cc = c; var sw = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(c), Margin = new Thickness(2, 0, 2, 0), BorderThickness = new Thickness(2), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ToolTip = Img.Hex(c) };
                sw.MouseLeftButtonUp += (s, e) => { color = cc; MarkSwatch(); }; swatches.Add(sw); left.Children.Add(sw);
            }
            left.Children.Add(Gap());
            undoBtn = Ui.GhostIcon("Undo", "Undo (Ctrl+Z)", () => Doc.Undo()); undoBtn.Margin = new Thickness(0, 0, 2, 0); left.Children.Add(undoBtn);
            redoBtn = Ui.GhostIcon("Redo", "Redo (Ctrl+Y)", () => Doc.Redo()); left.Children.Add(redoBtn);
            DockPanel.SetDock(left, Dock.Left); bar.Children.Add(left);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            hide = Ui.Ghost("Hide e-mails / numbers", "Finds e-mail addresses, phone numbers, long numbers and your own words (Hallow Capture's Screenshots page) with Windows' OCR (on this PC) and shows them before pixelating", StartRedact);
            hide.Margin = new Thickness(0, 0, 2, 0); right.Children.Add(hide);
            var pin = Ui.GhostIcon("Pin", "Pin on top of everything", () => { if (PinOut != null) PinOut(Doc.Render()); }); pin.Margin = new Thickness(0, 0, 2, 0); right.Children.Add(pin);
            copy = Ui.Ghost("Copy", "Copy the edited picture (Ctrl+C)", DoCopy); copy.Margin = new Thickness(0, 0, 2, 0); right.Children.Add(copy);
            var saveAs = Ui.GhostIcon("Save as...", "Save a copy somewhere else", () => DoSave(true)); saveAs.Margin = new Thickness(0, 0, 8, 0); right.Children.Add(saveAs);
            var save = new Button { Content = "Save", Style = Ui.St("Accent"), ToolTip = "Save (Ctrl+S) - replaces the capture file, so hidden parts are gone from it too" }; save.Click += (s, e) => DoSave(false); right.Children.Add(save);
            DockPanel.SetDock(right, Dock.Right); bar.Children.Add(right);
            MarkSwatch();
            bar.SizeChanged += (s, e) => FitTo(e.NewSize.Width + 32);
            return bar;
        }
        // 1.3: a narrow editor - the two labelled buttons on the right show only their icons, so the bar never overlaps
        Button hide, copy;
        public void FitTo(double w)
        {
            if (hide == null) return; bool n = w < 1080;
            foreach (var b in new[] { hide, copy }) { b.Tag = n ? "icon" : null; b.Padding = n ? new Thickness(8, 7, 8, 7) : new Thickness(10, 6, 10, 6); }
            // 1.4: ten tools - a little tighter when narrow so the bar still fits at the minimum width
            foreach (var tb in toolBtns.Values) tb.Padding = w < 1000 ? new Thickness(7, 9, 7, 9) : new Thickness(10, 9, 10, 9);
        }
        static FrameworkElement Gap() { return new Border { Width = 1, Height = 18, Background = Ui.Res("Line"), Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; }
        void MarkSwatch() { for (int i = 0; i < swatches.Count; i++) swatches[i].BorderBrush = Colours[i] == color ? Accent.Brush : Ui.Res("Line"); }
        public void SetTool(string t)
        {
            CommitText(); tool = t;
            foreach (var kv in toolBtns) kv.Value.IsChecked = kv.Key == t;
            surface.Cursor = t == "text" || t == "label" ? Cursors.IBeam : Cursors.Cross;
            Hint();
        }
        void Hint()
        {
            var s = Doc.Cur.W + " × " + Doc.Cur.H + "   ·   " + ToolTipFor(tool);
            if (FilePath != null) s += "   ·   " + System.IO.Path.GetFileName(FilePath);
            status.Text = s;
        }
        void Redraw()
        {
            baseImg.Source = Doc.Base; marksImg.Source = new DrawingImage(Doc.Marks());
            surface.Width = Doc.Cur.W; surface.Height = Doc.Cur.H; baseImg.Width = marksImg.Width = Doc.Cur.W; baseImg.Height = marksImg.Height = Doc.Cur.H;
            undoBtn.IsEnabled = Doc.CanUndo; redoBtn.IsEnabled = Doc.CanRedo; Hint();
        }

        Point Pos(MouseEventArgs e) { var p = e.GetPosition(surface); return new Point(Math.Max(0, Math.Min(Doc.Cur.W, p.X)), Math.Max(0, Math.Min(Doc.Cur.H, p.Y))); }
        // ---- quick redact: OCR -> matches -> preview (pixelated, each box can be switched off) -> Apply
        public bool Tall;
        public Func<BitmapSource, List<OcrLineBox>> ReadLines = Ocr.ReadLines;
        // 1.7: your own words (never shown here, only covered), and a line when reading isn't as it should be (null = fine)
        public Func<List<string>> OwnWords = () => null; public Func<string> ReadNote = () => null; string readNote;
        const string CheckNote = "Reading text can miss things - check the picture before you share it.";
        List<RedactHit> redact; readonly List<UIElement> redactMarks = new List<UIElement>(); Border redactBar; TextBlock redactText;
        Border RedactBar()
        {
            var dp = new DockPanel();
            var apply = new Button { Content = "Apply", Style = Ui.St("Accent"), ToolTip = "Pixelate the marked parts (Enter) - permanent in the saved picture", Margin = new Thickness(8, 0, 0, 0) }; apply.Click += (s, e) => ApplyRedact();
            var cancel = Ui.Ghost("Cancel", "Leave the picture as it was (Esc)", EndRedact); cancel.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(apply, Dock.Right); DockPanel.SetDock(cancel, Dock.Right); dp.Children.Add(apply); dp.Children.Add(cancel);
            var ic = Icons.Make("user-secret", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); ic.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
            redactText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }; dp.Children.Add(redactText);
            return new Border { Child = dp, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 8, 10, 8), Margin = new Thickness(16, 0, 16, 8), Visibility = Visibility.Collapsed };   // 1.3: no accent frame
        }
        void StartRedact()
        {
            if (redact != null) return; CommitText();
            var own = OwnWords() ?? new List<string>(); readNote = ReadNote();
            status.Text = "Looking for e-mail addresses" + (own.Count > 0 ? ", numbers and your own words" : " and numbers") + " (Windows' OCR, on this PC)...";
            var pic = Doc.Render(); var read = ReadLines;
            new System.Threading.Thread(() =>
            {
                List<OcrLineBox> lines = null; string err = null;
                try { lines = read(pic); } catch (Exception e) { err = e.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (err != null) { status.Text = "Couldn't read the text: " + err; return; }
                    ShowRedact(Redactor.Find(lines, own, Doc.Cur.W, Doc.Cur.H));
                }));
            }) { IsBackground = true, Name = "redact-ocr" }.Start();
        }
        public void ShowRedact(List<RedactHit> hits)
        {
            if (hits == null || hits.Count == 0) { status.Text = (readNote == null ? "" : readNote + " ") + "Nothing to hide was found. " + CheckNote; return; }
            redact = hits; redactBar.Visibility = Visibility.Visible; RedrawRedact();
        }
        void RedrawRedact()
        {
            foreach (var m in redactMarks) live.Children.Remove(m); redactMarks.Clear();
            if (redact == null) return;
            var on = redact.Where(h => h.On).ToList();
            baseImg.Source = Img.Make(Doc.Cur.W, Doc.Cur.H, EditOps.PixelateMany(Doc.Cur.Px, Doc.Cur.W, Doc.Cur.H, on.Select(h => h.Box)));
            double t = Math.Max(1.5, Annot.Thick(Doc.SizeFactor) / 2);
            foreach (var h in redact)
            {
                var hit = h;
                var r = new Rectangle { Width = h.Box.W, Height = h.Box.H, Stroke = h.On ? Accent.Brush : Ui.Res("Muted"), StrokeThickness = t, StrokeDashArray = new DoubleCollection { 3, 2 }, Fill = new SolidColorBrush(Color.FromArgb(h.On ? (byte)0x18 : (byte)0x01, 0x80, 0x80, 0x80)), Cursor = Cursors.Hand, ToolTip = (h.On ? "Will be pixelated" : "Stays visible") + " (" + (h.Kind == Redactor.Own ? "your own words" : h.Kind) + ") - click to change" };
                r.MouseLeftButtonDown += (s, e) => { e.Handled = true; hit.On = !hit.On; RedrawRedact(); };
                Canvas.SetLeft(r, h.Box.X); Canvas.SetTop(r, h.Box.Y); live.Children.Add(r); redactMarks.Add(r);
            }
            redactText.Text = on.Count == 0 ? "Nothing marked - click a box to hide it again, or Cancel."
                : "Found " + Redactor.Describe(redact) + ". Pixelating " + (on.Count == redact.Count ? "all of them" : on.Count + " of them") + " - click a box to leave it visible. " + CheckNote + (readNote == null ? "" : " " + readNote);
        }
        void ApplyRedact()
        {
            if (redact == null) return;
            var rects = redact.Where(h => h.On).Select(h => h.Box).ToList(); var what = Redactor.Describe(redact.Where(h => h.On));
            EndRedact();
            if (rects.Count > 0) { Doc.PixelateMany(rects); status.Text = "Pixelated " + what + " - Save to make it permanent in the file (Ctrl+Z undoes). Check the rest before you share it."; }
        }
        void EndRedact()
        {
            if (redact == null) return;
            redact = null; foreach (var m in redactMarks) live.Children.Remove(m); redactMarks.Clear();
            redactBar.Visibility = Visibility.Collapsed; Redraw();
        }
        public bool Redacting { get { return redact != null; } }

        void Down(object s, MouseButtonEventArgs e)
        {
            if (redact != null) return;
            if (typing != null) { CommitText(); return; }
            start = Pos(e); down = true; surface.CaptureMouse();
            if (tool == "step") { down = false; surface.ReleaseMouseCapture(); Doc.Add(new Annot { Kind = "step", Color = color, X1 = start.X, Y1 = start.Y, Number = Doc.NextStep }); return; }
            if (tool == "text" || tool == "label") { down = false; surface.ReleaseMouseCapture(); StartText(start, ""); return; }
            if (tool == "highlight") stroke = new List<Point> { start };
        }
        void Move(object s, MouseEventArgs e) { if (!down) return; ShowPreview(start, Pos(e)); }
        void Up(object s, MouseButtonEventArgs e)
        {
            if (!down) return; down = false; surface.ReleaseMouseCapture();
            var end = Pos(e); ClearPreview();
            Commit(tool, start, end, stroke);
            stroke = null;
        }
        // applies one finished drag (also used by --snap to show each tool)
        public void Commit(string t, Point a, Point b, List<Point> pts)
        {
            var r = PxRect.FromPoints((int)Math.Round(a.X), (int)Math.Round(a.Y), (int)Math.Round(b.X), (int)Math.Round(b.Y));
            switch (t)
            {
                case "arrow": if ((b - a).Length > 6) Doc.Add(new Annot { Kind = "arrow", Color = color, X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y }); break;
                case "rect": if (r.W > 3 && r.H > 3) Doc.Add(new Annot { Kind = "rect", Color = color, X1 = r.X, Y1 = r.Y, X2 = r.Right, Y2 = r.Bottom }); break;
                case "box": if (r.W > 3 && r.H > 3) Doc.Add(new Annot { Kind = "box", Color = BoxColor, X1 = r.X, Y1 = r.Y, X2 = r.Right, Y2 = r.Bottom }); break;
                case "highlight": if (pts != null && pts.Count > 0) { if (pts.Count == 1) pts.Add(new Point(pts[0].X + 1, pts[0].Y)); Doc.Add(new Annot { Kind = "highlight", Color = color == Colours[0] ? Colours[1] : color, Points = pts }); } break;
                case "crop": if (r.W > 4 && r.H > 4) Doc.Crop(r); break;
                case "blur": if (r.W > 2 && r.H > 2) Doc.Blur(r); break;
                case "pixelate": if (r.W > 2 && r.H > 2) Doc.Pixelate(r); break;
            }
        }
        public void ShowPreview(Point a, Point b)
        {
            ClearPreview();
            var rect = new Rect(a, b); var br = new SolidColorBrush(color); double t = Annot.Thick(Doc.SizeFactor);
            if (tool == "highlight" && stroke != null) { stroke.Add(b); var pl = new Polyline { Points = new PointCollection(stroke), Stroke = new SolidColorBrush(Color.FromArgb(0x70, (color == Colours[0] ? Colours[1] : color).R, (color == Colours[0] ? Colours[1] : color).G, (color == Colours[0] ? Colours[1] : color).B)), StrokeThickness = t * 6, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }; preview = pl; }
            else if (tool == "arrow") preview = new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = br, StrokeThickness = t, StrokeEndLineCap = PenLineCap.Triangle };
            else if (tool == "rect") { var r = new Rectangle { Width = rect.Width, Height = rect.Height, Stroke = br, StrokeThickness = t }; Canvas.SetLeft(r, rect.X); Canvas.SetTop(r, rect.Y); preview = r; }
            else if (tool == "box") { var bc = BoxColor; var r = new Rectangle { Width = rect.Width, Height = rect.Height, RadiusX = t, RadiusY = t, Fill = new SolidColorBrush(Color.FromArgb(Annot.BoxAlpha, bc.R, bc.G, bc.B)) }; Canvas.SetLeft(r, rect.X); Canvas.SetTop(r, rect.Y); preview = r; }
            else if (tool == "crop")
            {
                var full = new RectangleGeometry(new Rect(0, 0, Doc.Cur.W, Doc.Cur.H));
                var c = new Canvas(); c.Children.Add(new System.Windows.Shapes.Path { Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(rect)), Fill = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)) });
                var r = new Rectangle { Width = rect.Width, Height = rect.Height, Stroke = Accent.Brush, StrokeThickness = Math.Max(1.5, t / 2), StrokeDashArray = new DoubleCollection { 4, 3 } }; Canvas.SetLeft(r, rect.X); Canvas.SetTop(r, rect.Y); c.Children.Add(r); preview = c;
            }
            else if (tool == "blur" || tool == "pixelate")
            {
                var r = new Rectangle { Width = rect.Width, Height = rect.Height, Stroke = Accent.Brush, StrokeThickness = Math.Max(1.5, t / 2), Fill = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), StrokeDashArray = new DoubleCollection { 3, 2 } };
                Canvas.SetLeft(r, rect.X); Canvas.SetTop(r, rect.Y); preview = r;
            }
            if (preview != null) live.Children.Add(preview);
        }
        void ClearPreview() { if (preview != null) live.Children.Remove(preview); preview = null; }
        // the highlight box (like the highlighter) uses yellow when red is picked (red over text is hard to read)
        Color BoxColor { get { return color == Colours[0] ? Colours[1] : color; } }
        public void SetColor(Color c) { color = c; MarkSwatch(); }

        public void StartText(Point at, string initial)
        {
            CommitText();
            typingAt = at; typingLabel = tool == "label";
            double tt = Annot.Thick(Doc.SizeFactor), pad = Annot.LabelPad(tt);
            var onLabel = Annot.Lum(color) > 0.6 ? Brushes.Black : Brushes.White;   // 1.4: a label is typed on its own colour
            typing = new TextBox { Text = initial, MinWidth = 120, FontSize = 14 + tt * 3, FontWeight = FontWeights.SemiBold, Foreground = typingLabel ? onLabel : new SolidColorBrush(color), Background = typingLabel ? new SolidColorBrush(color) : new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), BorderBrush = Accent.Brush, BorderThickness = new Thickness(1), AcceptsReturn = true, Padding = typingLabel ? new Thickness(pad - 1, pad / 2 - 1, pad - 1, pad / 2 - 1) : new Thickness(0), CaretBrush = typingLabel ? onLabel : Accent.Brush };
            Canvas.SetLeft(typing, at.X); Canvas.SetTop(typing, at.Y); live.Children.Add(typing);
            typing.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; CommitText(); }
                else if (e.Key == Key.Escape) { e.Handled = true; live.Children.Remove(typing); typing = null; }
            };
            Dispatcher.BeginInvoke(new Action(() => { if (typing != null) { typing.Focus(); typing.CaretIndex = typing.Text.Length; } }));
        }
        void CommitText()
        {
            if (typing == null) return; var tb = typing; typing = null; live.Children.Remove(tb);
            if (!string.IsNullOrWhiteSpace(tb.Text)) Doc.Add(typingLabel ? new Annot { Kind = "label", Color = color, X1 = typingAt.X, Y1 = typingAt.Y, Text = tb.Text.TrimEnd() } : new Annot { Kind = "text", Color = color, X1 = typingAt.X + 2, Y1 = typingAt.Y + 1, Text = tb.Text.TrimEnd() });
        }

        void Keys(object s, KeyEventArgs e)
        {
            if (typing != null && typing.IsKeyboardFocused) return;
            if (redact != null)
            {
                if (e.Key == Key.Escape) { EndRedact(); e.Handled = true; }
                else if (e.Key == Key.Enter) { ApplyRedact(); e.Handled = true; }
                return;
            }
            var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl && e.Key == Key.Z) { Doc.Undo(); e.Handled = true; return; }
            if (ctrl && (e.Key == Key.Y || (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) != 0))) { Doc.Redo(); e.Handled = true; return; }
            if (ctrl && e.Key == Key.C) { DoCopy(); e.Handled = true; return; }
            if (ctrl && e.Key == Key.S) { DoSave(false); e.Handled = true; return; }
            if (ctrl) return;
            string t; if (ToolKeys.TryGetValue(e.Key, out t)) { SetTool(t); e.Handled = true; }
            if (e.Key == Key.Escape) { if (Doc.CanUndo && MessageBox.Show(this, "Close the editor without saving?", "Hallow Capture", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return; Close(); }
        }
        void DoCopy() { CommitText(); if (CopyOut != null) { CopyOut(Doc.Render()); status.Text = "Copied the edited picture."; } }
        void DoSave(bool asNew)
        {
            CommitText();
            var path = asNew ? null : FilePath ?? (NewPath != null ? NewPath() : null);
            if (path == null)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = Naming.SaveFilter, FileName = System.IO.Path.GetFileName(FilePath ?? (NewPath != null ? NewPath() : "Capture.png")), InitialDirectory = FilePath != null ? System.IO.Path.GetDirectoryName(FilePath) : null };
                if (dlg.ShowDialog(this) != true) return; path = dlg.FileName;
            }
            var err = SaveTo == null ? "Saving isn't available." : SaveTo(Doc.Render(), path);
            if (err != null) { MessageBox.Show(this, err, "Hallow Capture", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!asNew || FilePath == null) FilePath = path;
            status.Text = "Saved " + System.IO.Path.GetFileName(path) + " - blurred and pixelated parts are permanent in it.";
        }
    }
}
