// Hallow Capture - scrolling capture. The window under the picked region is scrolled in steps and every new view is stitched under
// the last one where the rows overlap.
//   Stitcher: pure pixel work (tested on made-up frames). Rows are compared by a hash of their pixels, leaving out a band on the right
//   where scroll bars move. Rows that stay put between the first two views are a fixed header / footer (sticky bars, the title bar):
//   the header is kept once at the top and the footer once at the bottom. The shift between two views is the smallest one where every
//   informative (not single-colour) row of the overlap matches - or the one nearest the expected shift when that's known.
//   ScrollSession: the loop - step, wait for the view to settle, grab, stitch - against an IScrollTarget: the real window (scroll
//   messages first, real wheel input as a fallback) or, in tests and test mode, a made-up page. It stops at the end of the page
//   (nothing moves twice in a row), on Esc, at 20 000 px, or when the views stop overlapping, and says why.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    public enum StitchResult { First, Added, End, NoOverlap, Full }

    public class Stitcher
    {
        public readonly int W, H;                 // the view, as grabbed
        public readonly bool Horizontal;          // 1.5: the page scrolls right - the stitcher works in columns
        public int MaxHeight = 20000;             // the longest picture (its width when horizontal)
        public int Frames { get; private set; }
        public int LastShift { get; private set; }
        public int Top { get; private set; }      // fixed header rows (from the first pair) - fixed left columns when horizontal
        public int Bottom { get; private set; }   // fixed footer rows - fixed right columns when horizontal
        readonly int w, h;                        // the view as the stitcher sees it (turned on its side when horizontal)
        readonly int x0, x1;                      // the columns that are compared
        readonly List<byte[]> rows = new List<byte[]>();
        byte[][] footer = new byte[0][];
        ulong[] prevHash; bool fixedKnown;

        public Stitcher(int width, int height) : this(width, height, false) { }
        // horizontal: every view is turned on its side (columns become rows), stitched like a tall page and turned back at the end -
        // a sticky first column is the "header", and the horizontal scroll bar at the bottom lands in the band that's left out
        public Stitcher(int width, int height, bool horizontal)
        {
            W = width; H = height; Horizontal = horizontal;
            w = horizontal ? height : width; h = horizontal ? width : height;
            int right = w >= 200 ? Math.Min(40, w / 10) : 0;   // scroll bars live on the right (at the bottom when horizontal): their thumb moves every step
            x0 = 0; x1 = w - right;
        }
        public int Height { get { return rows.Count + footer.Length; } }   // the length so far (the width of a horizontal picture)
        public int Across { get { return h; } }                             // the view's size in the scrolling direction

        // a width x height Bgra32 picture turned on its side: (x, y) -> (y, x), so it is `height` wide and `width` high. Twice = the same.
        public static byte[] Transpose(byte[] px, int width, int height)
        {
            var o = new byte[px.Length];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    Buffer.BlockCopy(px, (y * width + x) * 4, o, (x * height + y) * 4, 4);
            return o;
        }

        // one hash per row (FNV-1a over the compared columns), and whether the row is a single colour
        public static ulong[] RowHashes(byte[] px, int w, int h, int x0, int x1, out bool[] uniform)
        {
            var hs = new ulong[h]; uniform = new bool[h];
            for (int y = 0; y < h; y++)
            {
                ulong v = 14695981039346656037UL; int i0 = (y * w + x0) * 4, i1 = (y * w + x1) * 4; bool same = true;
                byte b0 = px[i0], g0 = px[i0 + 1], r0 = px[i0 + 2];
                for (int i = i0; i < i1; i += 4)
                {
                    v = (v ^ px[i]) * 1099511628211UL; v = (v ^ px[i + 1]) * 1099511628211UL; v = (v ^ px[i + 2]) * 1099511628211UL;
                    if (same && (px[i] != b0 || px[i + 1] != g0 || px[i + 2] != r0)) same = false;
                }
                hs[y] = v; uniform[y] = same;
            }
            return hs;
        }

        // rows that stay put at the top / bottom between two views (capped at 40% each - more than that is blank page, not a bar)
        public static void FixedBands(ulong[] a, ulong[] b, out int top, out int bottom)
        {
            int n = a.Length; top = 0; while (top < n && a[top] == b[top]) top++;
            if (top == n) { bottom = 0; return; }
            bottom = 0; while (bottom < n - top && a[n - 1 - bottom] == b[n - 1 - bottom]) bottom++;
            int cap = (int)(n * 0.4); top = Math.Min(top, cap); bottom = Math.Min(bottom, cap);
        }

        // how far the band [top, n - bottom) moved up from a to b: -1 = no overlap found, 0 = nothing moved
        public static int FindShift(ulong[] a, ulong[] b, bool[] uniformB, int top, int bottom, int expected)
        {
            int n = a.Length, m = n - top - bottom; if (m < 8) return 0;
            bool same = true; for (int i = top; i < n - bottom; i++) if (a[i] != b[i]) { same = false; break; }
            if (same) return 0;
            int minOverlap = Math.Max(6, m / 12), best = -1, bestMatched = -1, bestDist = int.MaxValue;
            for (int s = 1; s <= m - minOverlap; s++)
            {
                int overlap = m - s, matched = 0, miss = 0, informative = 0, allowed = overlap / 50;
                for (int i = 0; i < overlap; i++)
                {
                    ulong ra = a[top + i + s], rb = b[top + i];
                    if (ra == rb) { if (!uniformB[top + i]) { matched++; informative++; } continue; }
                    informative++; if (++miss > allowed) break;
                }
                if (miss > allowed || matched < Math.Max(3, informative / 3) || matched < 3) continue;
                if (expected > 0)
                {
                    int d = Math.Abs(s - expected);
                    if (d < bestDist || (d == bestDist && matched > bestMatched)) { best = s; bestDist = d; bestMatched = matched; }
                }
                else if (matched > bestMatched) { best = s; bestMatched = matched; }
            }
            return best;
        }

        // adds the next view (Bgra32, W x H)
        public StitchResult Add(byte[] frame, int expected)
        {
            if (Horizontal) frame = Transpose(frame, W, H);   // columns -> rows
            bool[] uni; var hs = RowHashes(frame, w, h, x0, x1, out uni);
            if (Frames == 0)
            {
                for (int y = 0; y < h; y++) rows.Add(Row(frame, y));
                prevHash = hs; Frames = 1; return StitchResult.First;
            }
            if (!fixedKnown)
            {
                int t, b; FixedBands(prevHash, hs, out t, out b);
                if (t >= h) return StitchResult.End;   // nothing moved yet: keep looking for the fixed bands
                Top = t; Bottom = b; fixedKnown = true;
                rows.RemoveRange(rows.Count - Bottom, Bottom);   // the first view's footer goes to the very end instead
            }
            int s = FindShift(prevHash, hs, uni, Top, Bottom, expected);
            if (s == 0) return StitchResult.End;
            if (s < 0) return StitchResult.NoOverlap;
            int bandEnd = h - Bottom;
            for (int y = bandEnd - s; y < bandEnd; y++) rows.Add(Row(frame, y));
            footer = new byte[Bottom][]; for (int i = 0; i < Bottom; i++) footer[i] = Row(frame, bandEnd + i);
            prevHash = hs; Frames++; LastShift = s;
            return rows.Count + footer.Length >= MaxHeight ? StitchResult.Full : StitchResult.Added;
        }
        byte[] Row(byte[] px, int y) { var r = new byte[w * 4]; Buffer.BlockCopy(px, y * w * 4, r, 0, w * 4); return r; }

        // the long picture: header + every new band + the last footer. Horizontal: turned back, so it is `height` wide and H high.
        public byte[] Pixels(out int height)
        {
            var all = rows.Concat(footer).Take(MaxHeight).ToList(); height = all.Count;
            var o = new byte[w * 4 * height]; for (int y = 0; y < height; y++) Buffer.BlockCopy(all[y], 0, o, y * w * 4, w * 4);
            return Horizontal ? Transpose(o, w, height) : o;
        }
        public BitmapSource Result() { int n; var px = Pixels(out n); if (n == 0) return null; return Horizontal ? Img.Make(n, H, px) : Img.Make(W, n, px); }
    }

    // what a scrolling capture scrolls and grabs
    public interface IScrollTarget
    {
        int W { get; }
        int H { get; }
        byte[] Grab();                              // the view now, Bgra32 W x H
        bool Step(string method, int notches);      // scroll down (right when horizontal); false = this method can't be used here
        string[] Methods { get; }                   // in the order to try them
        void Done();
    }
    // 1.5: a target that scrolls sideways (wide spreadsheets, timelines) - the session stitches columns instead of rows
    public interface IHorizontalScroll { bool Horizontal { get; } }
    // 1.6: a target that can scroll back the other way (up / left), so the page ends where it was before the capture
    public interface IScrollBack { bool StepBack(string method, int notches); }

    public class ScrollSession
    {
        readonly IScrollTarget t;
        public Func<bool> StopRequested = () => false;
        public Action<int> Progress;                // the height so far
        public int SettleMs = 160, MaxSteps = 400;
        public string Note;                         // why it stopped (shown to the user)
        public volatile string StopNote;            // 1.4: what to say when StopRequested (the Stop bar sets "Stopped." - Esc keeps its own)
        public string MethodUsed;
        public Stitcher Stitch;
        public readonly bool Horizontal;            // 1.5: the target scrolls right
        public bool ScrollBack = true;              // 1.6: put the page back where it was afterwards (when the target can)
        public int BackNotches { get; private set; }   // 1.6: how far it scrolled back (wheel notches / line steps)
        readonly Dictionary<string, double> movedPx = new Dictionary<string, double>(), perNotchMax = new Dictionary<string, double>();
        public ScrollSession(IScrollTarget target) { t = target; Horizontal = target is IHorizontalScroll && ((IHorizontalScroll)target).Horizontal; }

        public BitmapSource Run()
        {
            Stitch = new Stitcher(t.W, t.H, Horizontal);
            byte[] last = t.Grab(); Stitch.Add(last, 0);
            var methods = t.Methods; int mi = 0, notches = 1, expected = 0, stillCount = 0; double perNotch = 0;
            try
            {
                for (int step = 0; step < MaxSteps; step++)
                {
                    if (StopRequested()) { Note = StopNote ?? "Stopped (Esc)."; break; }
                    if (mi >= methods.Length) { Note = "This window ignores the scrolling Hallow Capture can send (some apps block synthetic scrolling) - this is only the visible part."; break; }
                    if (!t.Step(methods[mi], notches)) { mi++; continue; }
                    var f = Settle(last);
                    var r = Stitch.Add(f, expected);
                    if (r == StitchResult.End)
                    {
                        if (Stitch.Frames == 1) { mi++; notches = 1; continue; }   // never moved with this method: try the next one
                        if (++stillCount >= 2) { Note = null; break; }            // nothing moved twice: the end of the page
                        continue;
                    }
                    stillCount = 0;
                    if (r == StitchResult.NoOverlap) { Note = "Stopped where the views no longer overlapped (the page changed or jumped) - kept everything up to there."; break; }
                    last = f; MethodUsed = methods[mi];
                    perNotch = Stitch.LastShift / (double)notches;
                    double seen; movedPx[methods[mi]] = (movedPx.TryGetValue(methods[mi], out seen) ? seen : 0) + Stitch.LastShift;
                    if (!perNotchMax.TryGetValue(methods[mi], out seen) || perNotch > seen) perNotchMax[methods[mi]] = perNotch;
                    int band = Stitch.Across - Stitch.Top - Stitch.Bottom;
                    notches = Math.Max(1, Math.Min(12, (int)(band * 0.55 / Math.Max(1, perNotch))));
                    expected = (int)Math.Round(perNotch * notches);
                    if (Progress != null) Progress(Stitch.Height);
                    if (r == StitchResult.Full) { Note = "Stopped at " + Stitch.MaxHeight + " pixels (the " + (Horizontal ? "widest" : "longest") + " picture Hallow Capture makes)."; break; }
                }
            }
            finally { try { if (ScrollBack) Back(); } catch { } t.Done(); }
            return Stitch.Result();
        }
        // 1.6: scroll the page back by as far as it moved: per method, the pixels it moved divided by the most one notch moved it, rounded up (a page captured from the top ends at the top; from the middle at most a notch above where it was - the
        // last step at the end of the page moves less than its notches), sent in steps of up to 12 notches, a moment apart
        public static int BackNotchesFor(double moved, double perNotch) { return perNotch <= 0 || moved <= 0 ? 0 : (int)Math.Ceiling(moved / perNotch - 0.05); }
        void Back()
        {
            var b = t as IScrollBack; if (b == null) return;
            foreach (var kv in movedPx)
            {
                double pn; if (!perNotchMax.TryGetValue(kv.Key, out pn)) continue;
                int left = BackNotchesFor(kv.Value, pn);
                while (left > 0) { int n = Math.Min(12, left); if (!b.StepBack(kv.Key, n)) break; left -= n; BackNotches += n; if (SettleMs > 0) Thread.Sleep(Math.Max(15, SettleMs / 4)); }
            }
        }
        // grabs until two views in a row are the same (smooth scrolling has finished), at most ~0.8 s
        byte[] Settle(byte[] before)
        {
            Thread.Sleep(SettleMs);
            var a = t.Grab();
            for (int i = 0; i < 6; i++)
            {
                Thread.Sleep(Math.Max(1, SettleMs / 3));
                var b = t.Grab();
                if (Same(a, b)) return b;
                a = b;
            }
            return a;
        }
        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i += 4) if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2]) return false;
            return true;
        }
    }

    // the real thing: a region of the screen and the window under its middle
    public class WindowScrollTarget : IScrollTarget, IHorizontalScroll, IScrollBack
    {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Native.POINT p);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, MINPUT[] inputs, int size);
        [StructLayout(LayoutKind.Sequential)] struct MINPUT { public int type; public int dx, dy, mouseData; public uint flags, time; public IntPtr extra; }
        readonly IScreenSource screen; readonly PxRect r; readonly IntPtr target; Native.POINT oldCursor; bool movedCursor; readonly bool across;
        public WindowScrollTarget(IScreenSource s, PxRect region) : this(s, region, false) { }
        // 1.5: horizontal = scroll right (WM_MOUSEHWHEEL, WM_HSCROLL, then real sideways wheel input)
        public WindowScrollTarget(IScreenSource s, PxRect region, bool horizontal)
        {
            screen = s; r = region; across = horizontal;
            target = WindowFromPoint(new Native.POINT { X = r.X + r.W / 2, Y = r.Y + r.H / 2 });
        }
        public int W { get { return r.W; } }
        public int H { get { return r.H; } }
        public PxRect Region { get { return r; } }   // 1.4: where the Stop bar goes next to
        public bool Horizontal { get { return across; } }
        public string[] Methods { get { return new[] { "wheel", "lines", "input" }; } }
        public byte[] Grab() { return Img.Pixels(screen.Grab(r)); }
        public bool Step(string method, int notches)
        {
            int x = r.X + r.W / 2, y = r.Y + r.H / 2;
            if (method == "wheel")
            {
                if (target == IntPtr.Zero) return false;
                var lp = new IntPtr(((y & 0xFFFF) << 16) | (x & 0xFFFF));
                if (across) for (int i = 0; i < notches; i++) PostMessage(target, 0x020E, new IntPtr(120 << 16), lp);              // WM_MOUSEHWHEEL, + = right
                else for (int i = 0; i < notches; i++) PostMessage(target, 0x020A, new IntPtr(unchecked((short)-120) << 16), lp);   // WM_MOUSEWHEEL
                return true;
            }
            if (method == "lines")
            {
                if (target == IntPtr.Zero) return false;
                for (int i = 0; i < notches * 3; i++) PostMessage(target, across ? 0x0114 : 0x0115, new IntPtr(1), IntPtr.Zero);   // WM_HSCROLL SB_LINERIGHT / WM_VSCROLL SB_LINEDOWN
                return true;
            }
            if (method == "input")
            {
                // real wheel input with the pointer over the region (put back afterwards) - for apps that ignore scroll messages
                if (!movedCursor) { Native.GetCursorPos(out oldCursor); movedCursor = true; }
                Native.SetCursorPos(x, y);
                var inp = new MINPUT[notches];
                for (int i = 0; i < notches; i++) inp[i] = across ? new MINPUT { type = 0, mouseData = 120, flags = 0x01000 } : new MINPUT { type = 0, mouseData = -120, flags = 0x0800 };   // MOUSEEVENTF_HWHEEL (+ = right) / MOUSEEVENTF_WHEEL
                return SendInput((uint)notches, inp, Marshal.SizeOf(typeof(MINPUT))) == notches;
            }
            return false;
        }
        // 1.6: the same, the other way (up / left) - with the same method that scrolled it
        public bool StepBack(string method, int notches)
        {
            int x = r.X + r.W / 2, y = r.Y + r.H / 2;
            if (method == "wheel" || method == "lines")
            {
                if (target == IntPtr.Zero) return false;
                var lp = new IntPtr(((y & 0xFFFF) << 16) | (x & 0xFFFF));
                if (method == "wheel") for (int i = 0; i < notches; i++) PostMessage(target, across ? 0x020E : 0x020A, new IntPtr((across ? unchecked((short)-120) : 120) << 16), lp);   // left / up
                else for (int i = 0; i < notches * 3; i++) PostMessage(target, across ? 0x0114 : 0x0115, IntPtr.Zero, IntPtr.Zero);   // SB_LINELEFT / SB_LINEUP
                return true;
            }
            if (method == "input")
            {
                if (!movedCursor) { Native.GetCursorPos(out oldCursor); movedCursor = true; }
                Native.SetCursorPos(x, y);
                var inp = new MINPUT[notches];
                for (int i = 0; i < notches; i++) inp[i] = across ? new MINPUT { type = 0, mouseData = -120, flags = 0x01000 } : new MINPUT { type = 0, mouseData = 120, flags = 0x0800 };
                return SendInput((uint)notches, inp, Marshal.SizeOf(typeof(MINPUT))) == notches;
            }
            return false;
        }
        public void Done() { if (movedCursor) Native.SetCursorPos(oldCursor.X, oldCursor.Y); }
    }

    // a made-up page for tests and test mode: a sticky header and footer, rows of "text", a scroll bar whose thumb moves
    // 1.5: Horizontal = the same page turned on its side - a wide page that scrolls right, a sticky first and last column, the scroll
    // bar along the bottom; W / H, Grab and Expected are then the turned pictures (View stays the upright page)
    public class FakeScrollPage : IScrollTarget, IHorizontalScroll, IScrollBack
    {
        public readonly byte[] Doc; public readonly int DocH, Header, Footer; readonly int w, h; int offset;
        public bool Horizontal { get; set; }
        public bool IgnoreWheel;          // like an app that blocks scroll messages (only "input" works)
        public int PxPerNotch = 53;
        public int Steps;
        public FakeScrollPage(int width, int height, int docHeight, int header, int footer)
        {
            w = width; h = height; DocH = docHeight; Header = header; Footer = footer;
            Doc = MakeDoc(width, docHeight);
        }
        public static byte[] MakeDoc(int w, int dh)
        {
            var px = new byte[w * dh * 4]; var rnd = new Random(1234);
            for (int y = 0; y < dh; y++)
            {
                bool blank = (y % 23) >= 17;   // lines of text with gaps
                byte bb = (byte)(240 - (y / 300) * 9), gg = (byte)(238 - (y / 500) * 7), rr = 244;
                for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; px[i] = bb; px[i + 1] = gg; px[i + 2] = rr; px[i + 3] = 255; }
                if (blank) continue;
                int xx = 12 + rnd.Next(10);
                while (xx < w - 60)
                {
                    int len = 6 + rnd.Next(40); byte c = (byte)rnd.Next(20, 120);
                    for (int x = xx; x < Math.Min(w - 50, xx + len); x++) if (((x * 7 + y * 3) % 5) != 0) { int i = (y * w + x) * 4; px[i] = (byte)(c + 14); px[i + 1] = c; px[i + 2] = c; }
                    xx += len + 5 + rnd.Next(12);
                }
            }
            return px;
        }
        public int W { get { return Horizontal ? h : w; } }
        public int H { get { return Horizontal ? w : h; } }
        public int Band { get { return h - Header - Footer; } }
        public int MaxOffset { get { return DocH - Band; } }
        public string[] Methods { get { return new[] { "wheel", "lines", "input" }; } }
        public bool Step(string method, int notches)
        {
            Steps++;
            if (IgnoreWheel && method != "input") return true;   // accepted but nothing happens
            offset = Math.Min(MaxOffset, offset + notches * PxPerNotch); return true;
        }
        // 1.6: scrolls back up (clamped at the top); NoBack = like a target that can't (the page stays at the end)
        public bool NoBack;
        public int Offset { get { return offset; } set { offset = Math.Max(0, Math.Min(MaxOffset, value)); } }
        public bool StepBack(string method, int notches)
        {
            if (NoBack) return false;
            if (IgnoreWheel && method != "input") return true;
            offset = Math.Max(0, offset - notches * PxPerNotch); return true;
        }
        public void Done() { }
        public byte[] Grab() { return Horizontal ? Stitcher.Transpose(View(offset), w, h) : View(offset); }
        public byte[] View(int off)
        {
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    if (y < Header) { bool title = y > 8 && y < Header - 8 && x > 10 && x < 140 && (x / 4) % 3 != 0; px[i] = title ? (byte)255 : (byte)0xBF; px[i + 1] = title ? (byte)255 : (byte)0x4F; px[i + 2] = title ? (byte)255 : (byte)0x6B; px[i + 3] = 255; continue; }
                    if (y >= h - Footer) { bool btn = x > w - 120 && x < w - 30 && y > h - Footer + 5 && y < h - 5; px[i] = btn ? (byte)0x7F : (byte)0x33; px[i + 1] = btn ? (byte)0x8F : (byte)0x2A; px[i + 2] = btn ? (byte)0x1F : (byte)0x24; px[i + 3] = 255; continue; }
                    int dy = off + y - Header; int j = (dy * w + x) * 4;
                    px[i] = Doc[j]; px[i + 1] = Doc[j + 1]; px[i + 2] = Doc[j + 2]; px[i + 3] = 255;
                }
                // the scroll bar (12 px on the right) - its thumb moves with the page
                if (y >= Header && y < h - Footer)
                {
                    int band = Band, thumb = Math.Max(20, band * band / DocH), tpos = Header + (MaxOffset == 0 ? 0 : (int)((band - thumb) * (long)off / MaxOffset));
                    for (int x = w - 12; x < w; x++) { int i = (y * w + x) * 4; bool on = y >= tpos && y < tpos + thumb; px[i] = px[i + 1] = px[i + 2] = on ? (byte)0x80 : (byte)0xE8; }
                }
            }
            return px;
        }
        // what a perfect stitch looks like: header + the whole document + footer
        public byte[] Expected(out int height)
        {
            height = Header + DocH + Footer; var px = new byte[w * height * 4];
            var top = View(0); var end = View(MaxOffset);
            Buffer.BlockCopy(top, 0, px, 0, Header * w * 4);
            Buffer.BlockCopy(Doc, 0, px, Header * w * 4, DocH * w * 4);
            Buffer.BlockCopy(end, (h - Footer) * w * 4, px, (Header + DocH) * w * 4, Footer * w * 4);
            return Horizontal ? Stitcher.Transpose(px, w, height) : px;
        }
    }
}
