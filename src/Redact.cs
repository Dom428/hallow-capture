// Hallow Capture - quick redact: Windows' OCR finds the words in a picture, this finds the ones to hide - e-mail addresses, phone
// numbers and long runs of digits (account, card, order numbers) - and the editor pixelates them after a preview. Dates and times
// aren't hidden. 1.7: and your own words (MyWords.cs). Everything runs on this PC; the text is only kept in memory while the preview is open.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace HallowCapture
{
    public class RedactHit { public string Kind; public PxRect Box; public bool On = true; }

    public static class Redactor
    {
        public const string Own = "place with your own words";   // 1.7
        static readonly Regex Email = new Regex(@"[A-Za-z0-9._%+\-]+\s?@\s?[A-Za-z0-9\-]+(\s?\.\s?[A-Za-z0-9\-]+)*\s?\.\s?[A-Za-z]{2,}", RegexOptions.Compiled);
        // a number with optional + / brackets / spaces / dashes / dots inside it
        static readonly Regex Number = new Regex(@"\+?\(?\d[\d\s\-.()/]*\d", RegexOptions.Compiled);
        static readonly Regex DateLike = new Regex(@"^(\d{4}[-./]\d{1,2}[-./]\d{1,2}|\d{1,2}[-./]\d{1,2}[-./]\d{2,4}|\d{1,2}[:.]\d{2}([:.]\d{2})?)$", RegexOptions.Compiled);

        // what to hide in one line of text: (kind, start, length) - kinds "e-mail", "phone number", "number"
        public static List<Tuple<string, int, int>> Match(string line)
        {
            var hits = new List<Tuple<string, int, int>>();
            if (string.IsNullOrEmpty(line)) return hits;
            var taken = new bool[line.Length];
            foreach (System.Text.RegularExpressions.Match m in Email.Matches(line))
            {
                hits.Add(Tuple.Create("e-mail", m.Index, m.Length));
                for (int i = m.Index; i < m.Index + m.Length; i++) taken[i] = true;
            }
            foreach (System.Text.RegularExpressions.Match m in Number.Matches(line))
            {
                if (Enumerable.Range(m.Index, m.Length).Any(i => taken[i])) continue;
                var v = m.Value.Trim().TrimEnd('.', '-', '/', '(').TrimStart('(');
                int digits = v.Count(char.IsDigit);
                if (DateLike.IsMatch(v)) continue;
                bool sep = v.Any(c => c == ' ' || c == '-' || c == '.' || c == '(' || c == ')' || c == '/');
                var groups = Regex.Split(v.Trim('+'), @"[\s\-.()/]+").Where(g => g.Length > 0).ToList();
                bool cardLike = groups.Count >= 3 && groups.All(g => g.Length == 4);   // 4471 2093 8812 (cards, orders): a number, not a phone
                bool phone = (v.StartsWith("+") && digits >= 7 && digits <= 15) || v.Contains("(") || (sep && !cardLike && digits >= 7 && digits <= 12 && !v.Contains("/"));
                if (phone) hits.Add(Tuple.Create("phone number", m.Index, m.Length));
                else if (digits >= 6) hits.Add(Tuple.Create("number", m.Index, m.Length));
            }
            return hits.OrderBy(h => h.Item2).ToList();
        }

        // the boxes to pixelate (picture pixels, a little padding), from Windows' OCR lines
        public static List<RedactHit> Find(List<OcrLineBox> lines, int picW, int picH)
        {
            var list = new List<RedactHit>();
            if (lines == null) return list;
            foreach (var l in lines)
            {
                // the line's text with each word's place in it
                var sb = new StringBuilder(); var spans = new List<int[]>();
                foreach (var w in l.Words) { if (sb.Length > 0) sb.Append(' '); spans.Add(new[] { sb.Length, sb.Length + (w.Text ?? "").Length }); sb.Append(w.Text); }
                foreach (var h in Match(sb.ToString()))
                {
                    int s = h.Item2, e = h.Item2 + h.Item3; Rect box = Rect.Empty;
                    for (int i = 0; i < l.Words.Count; i++) if (spans[i][1] > s && spans[i][0] < e) box.Union(l.Words[i].Box);
                    var r = Pad(box, picW, picH);
                    if (!r.IsEmpty) list.Add(new RedactHit { Kind = h.Item1, Box = r });
                }
            }
            return list;
        }
        public static PxRect Pad(Rect box, int picW, int picH)
        {
            if (box.IsEmpty) return new PxRect(0, 0, 0, 0);
            double pad = Math.Max(2, box.Height * 0.15);
            int x0 = (int)Math.Floor(box.X - pad), y0 = (int)Math.Floor(box.Y - pad), x1 = (int)Math.Ceiling(box.Right + pad), y1 = (int)Math.Ceiling(box.Bottom + pad);
            return PxRect.FromPoints(x0, y0, x1, y1).Intersect(new PxRect(0, 0, picW, picH));
        }
        // 1.7: the patterns and your own words. A box that lies wholly inside another is dropped (your e-mail address is found both ways):
        // with one box per spot, a click on it really leaves that spot visible.
        public static List<RedactHit> Find(List<OcrLineBox> lines, IEnumerable<string> own, int picW, int picH)
        {
            var list = Find(lines, picW, picH);
            foreach (var o in OwnWords.Find(lines, own, picW, picH))
            {
                if (list.Any(h => Inside(o.Box, h.Box))) continue;
                list.RemoveAll(h => Inside(h.Box, o.Box)); list.Add(o);
            }
            return list;
        }
        static bool Inside(PxRect a, PxRect b) { return a.X >= b.X && a.Y >= b.Y && a.Right <= b.Right && a.Bottom <= b.Bottom; }
        // "2 e-mails and 1 phone number"
        public static string Describe(IEnumerable<RedactHit> hits)
        {
            var parts = hits.GroupBy(h => h.Kind).OrderBy(g => g.Key == "e-mail" ? 0 : g.Key == "phone number" ? 1 : g.Key == Own ? 3 : 2)
                .Select(g => g.Count() + " " + (g.Count() == 1 ? g.Key : g.Key == Own ? "places with your own words" : g.Key + "s")).ToList();
            if (parts.Count == 0) return "nothing";
            return parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts.Last();
        }
    }
}
