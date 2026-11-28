// Hallow Capture 1.2.1 test: the "saved" notice shown twice in a row (real use: the second capture crashed the app - the notice's
// reused text was still the child of the first message). Builds a real Notice window (never shown) and sets three messages.
using System;
using System.Windows.Controls;

namespace HallowCapture.Tests
{
    public static partial class Run
    {
        static void New121()
        {
            var n = new Notice(); bool ok = true; string err = null;
            try { n.SetMessage("check", "Saved one"); n.SetMessage("copy", "Saved two"); n.SetMessage(null, "Saved three"); }
            catch (Exception e) { ok = false; err = e.Message; }
            var b = n.Content as Border; var sp = b == null ? null : b.Child as StackPanel;
            var t = sp == null || sp.Children.Count < 2 ? null : sp.Children[1] as TextBlock;
            Ok(ok && t != null && t.Text == "Saved three", "1.2.1: the notice can show a message again and again (the 2nd capture crashed 1.0-1.2)" + (err != null ? ": " + err : ""));
            n.Close();
        }
    }
}
