// Hallow Capture - "--snap <folder>": every window drawn to PNGs in dark and light, from made-up data only (a synthetic desktop,
// made-up clipboard items). Nothing is saved, no hotkey, tray, clipboard or pipe is touched, the real screen is never read.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowCapture
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            Hotkeys.PrintScreenOpensSnipping = () => true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                var c = new Controller(true);
                SeedHistory(c);
                var desk = new SyntheticScreen(1280, 720);
                var pic = desk.Grab(new PxRect(60, 70, 520, 340));

                var mw = new MainWindow(c); mw.Refresh(); Snap.Save(mw, Path.Combine(dir, "main-" + look + ".png"), 780, 0); mw.CloseForReal();

                var card = new CaptureCard(pic, @"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-27 14-03-05.png", "Copied and saved to 2026-11\\Capture 2026-11-27 14-03-05.png");
                Snap.Save(card, Path.Combine(dir, "card-" + look + ".png"), 384, 0); card.Close();

                foreach (var tool in new[] { "crop", "arrow", "rect", "highlight", "text", "step", "blur", "pixelate" })
                {
                    var ed = new EditorWindow(desk.Grab(new PxRect(40, 50, 900, 560)), null);
                    Demo(ed, tool);
                    Snap.Save(ed, Path.Combine(dir, "editor-" + tool + "-" + look + ".png"), 1100, 720); ed.Close();
                }

                foreach (var mode in new[] { OverlayMode.Region, OverlayMode.Window, OverlayMode.Color })
                {
                    var ov = new CaptureOverlay(desk, mode, null);
                    ov.Freeze(new List<WinInfo> { new WinInfo { Bounds = new PxRect(77, 86, 461, 360), Title = "Notes - Hallow test window" }, new WinInfo { Bounds = new PxRect(704, 216, 435, 324), Title = "Scoreboard" } });
                    ov.Build();
                    if (mode == OverlayMode.Region) { ov.Dragging = true; ov.Sx = 110; ov.Sy = 120; ov.Cx = 470; ov.Cy = 380; }
                    else if (mode == OverlayMode.Window) { ov.Cx = 300; ov.Cy = 250; ov.Hover = ov.Wins[0]; }
                    else { ov.Cx = 200; ov.Cy = 528; }
                    ov.Refresh();
                    var w0 = ov.Windows[0];
                    Snap.Save(w0, Path.Combine(dir, "overlay-" + mode.ToString().ToLowerInvariant() + "-" + look + ".png"), w0.Mon.Bounds.W, w0.Mon.Bounds.H);
                    foreach (var w in ov.Windows) w.Close();
                }

                var pop = new ClipPopup(); c.WirePopup(pop); pop.Thumb = it => SnapThumb; pop.Now = () => new DateTime(2026, 11, 27, 15, 0, 0, DateTimeKind.Utc);
                pop.Fill();
                Snap.Save(pop, Path.Combine(dir, "popup-" + look + ".png"), pop.Width, pop.Height); pop.CloseQuietly();

                var pin = new PinWindow(pic); pin.SetZoom(0.8);
                Snap.Save(pin, Path.Combine(dir, "pin-" + look + ".png"), 0.8 * pic.PixelWidth + 3, 0.8 * pic.PixelHeight + 3); pin.Close();

                var n = new Notice(); n.SetMessage("droplet", "Copied #2EC4B6");
                Snap.Save(n, Path.Combine(dir, "notice-" + look + ".png"), 220, 0); n.Close();
                var n2 = new Notice(); n2.SetMessage("triangle-exclamation", Games.BlackNote);
                Snap.Save(n2, Path.Combine(dir, "notice-game-" + look + ".png"), 440, 0); n2.Close();
            }
            Console.WriteLine("Snapshots in " + dir);
        }
        // made-up clipboard items (memory only - the snapshot controller's store is never saved)
        static void SeedHistory(Controller c)
        {
            var t = new DateTime(2026, 11, 27, 15, 0, 0, DateTimeKind.Utc);
            Func<int, long> ago = m => t.AddMinutes(-m).Ticks;
            c.Store.Items = new List<ClipItem> {
                new ClipItem { Id = "p1", Kind = "text", Text = "Meet at the usual server, 9 pm - bring the new loadouts", Ticks = ago(600), Pinned = true },
                new ClipItem { Id = "a1", Kind = "text", Text = "https://example.com/patch-notes/season-4", Ticks = ago(0) },
                new ClipItem { Id = "a2", Kind = "image", W = 520, H = 340, Ticks = ago(3) },
                new ClipItem { Id = "a3", Kind = "files", Files = new List<string> { @"C:\Users\you\Hallow Captures\2026-11\Capture 2026-11-27 14-03-05.png", @"C:\Users\you\Desktop\notes.txt" }, Ticks = ago(25) },
                new ClipItem { Id = "a4", Kind = "text", Text = "SELECT name, score FROM players WHERE season = 4 ORDER BY score DESC;", Ticks = ago(80) },
                new ClipItem { Id = "a5", Kind = "text", Text = "Thanks for the carry last night! Same time Friday?", Ticks = ago(200) },
            };
            var desk = new SyntheticScreen(1280, 720); var thumb = desk.Grab(new PxRect(60, 70, 520, 340));
            SnapThumb = Img.Shrink(thumb, 320);   // the picture item's thumbnail comes from the synthetic desktop, not from disk
        }
        public static BitmapSource SnapThumb;

        static void Demo(EditorWindow ed, string tool)
        {
            var d = ed.Doc;
            // a little of everything already on the picture, then this tool's own mark on top
            d.Add(new Annot { Kind = "rect", Color = EditorWindow.Colours[0], X1 = 40, Y1 = 40, X2 = 380, Y2 = 300 });
            d.Add(new Annot { Kind = "step", Color = EditorWindow.Colours[0], X1 = 40, Y1 = 40, Number = 1 });
            ed.SetTool(tool);
            switch (tool)
            {
                case "crop": ed.ShowPreview(new Point(20, 20), new Point(620, 420)); break;
                case "arrow": ed.Commit("arrow", new Point(720, 440), new Point(420, 240), null); break;
                case "rect": ed.Commit("rect", new Point(500, 180), new Point(820, 420), null); break;
                case "highlight": ed.Commit("highlight", new Point(60, 110), new Point(330, 110), new List<Point> { new Point(60, 110), new Point(150, 112), new Point(240, 109), new Point(330, 111) }); break;
                case "text": d.Add(new Annot { Kind = "text", Color = EditorWindow.Colours[1], X1 = 620, Y1 = 110, Text = "Look here!" }); ed.StartText(new Point(170, 400), "Typing a note"); break;
                case "step": d.Add(new Annot { Kind = "step", Color = EditorWindow.Colours[0], X1 = 560, Y1 = 260, Number = d.NextStep }); d.Add(new Annot { Kind = "step", Color = EditorWindow.Colours[0], X1 = 760, Y1 = 330, Number = 3 }); break;
                case "blur": ed.Commit("blur", new Point(40, 40), new Point(420, 220), null); break;
                case "pixelate": ed.Commit("pixelate", new Point(40, 40), new Point(420, 220), null); break;
            }
        }
    }
}
