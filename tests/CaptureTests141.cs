// Hallow Capture 1.4.1 tests: Hallow's own wording on everyday screens - the update messages don't name the update host, and
// Settings > About lists what powers Hallow Capture with its credits. No network: the checksum test stops before any download.
using System;
using System.Linq;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New141()
        {
            var r = new GhRelease { Tag = "v9.9", Assets = new[] { new GhAsset { Name = "HallowCapture.zip", Url = "https://example.invalid/x.zip", Digest = null } } };
            var msg = Updater.Install(r) ?? "";
            Ok(msg.Contains("checksum") && msg.IndexOf("GitHub", StringComparison.OrdinalIgnoreCase) < 0, "1.4.1: a missing checksum is reported without naming the update host (" + msg + ")");
            var p = MainWindow.PoweredBy("English (United States)", false);
            Ok(p.Any(l => l.Contains("GitHub releases")), "1.4.1: About credits the update source (GitHub releases)");
            Ok(p.Any(l => l.Contains("Font Awesome Free") && l.Contains("FontAwesome-LICENSE.txt")), "1.4.1: About credits Font Awesome Free and its licence file");
            Ok(p.Any(l => l.Contains("Media Foundation")) && p.Any(l => l.Contains("DPAPI")) && p.Any(l => l.Contains("English (United States)")), "1.4.1: About names the video encoder, the encryption and the OCR language");
            Ok(MainWindow.PoweredBy(null, true).Any(l => l.Contains("no OCR language is installed")), "1.4.1: About says when no OCR language is installed");
            var cur = Updater.Current; var next = new Version(cur.Major, cur.Minor, Math.Max(0, cur.Build) + 1);
            Ok(Updater.IsNewer(new GhRelease { Tag = "v" + next.ToString(3), Assets = r.Assets }) && !Updater.IsNewer(new GhRelease { Tag = "v" + new Version(cur.Major, cur.Minor, Math.Max(0, cur.Build)).ToString(3), Assets = r.Assets }), "1.4.1: a patch release is newer, the same one isn't (running " + Updater.Current + ")");
        }
    }
}
