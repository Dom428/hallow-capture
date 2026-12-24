// Hallow Capture 1.7 - "my own words": a private list (your name, street, e-mail, player name...) that quick redact also looks for.
// MyWords keeps it, encrypted with DPAPI for this Windows user like the clipboard history. It's never written to settings.json,
// status.json, the pipe or a crash report - messages about it never repeat a word.
// OwnWords finds the entries in what Windows' OCR read: capitals and accents don't matter, and neither do the spaces OCR puts in.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace HallowCapture
{
    public class MyWords
    {
        public const int MaxWords = 100, MaxLength = 100;
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HallowCapture.my-words.v1");
        public readonly string FilePath;
        public readonly List<string> Items = new List<string>();
        public bool Broken { get; private set; }   // there is a list, but it can't be read: the editor says so instead of finding nothing
        public bool MemoryOnly;                    // --snap: nothing is read or written
        public MyWords(string file) { FilePath = file; }
        public static string DefaultFile { get { return Path.Combine(Paths.Dir, "redact", "words.bin"); } }

        public static byte[] Protect(byte[] plain) { return ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser); }
        public static byte[] Unprotect(byte[] data) { return ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser); }

        public void Load()
        {
            Items.Clear(); Broken = false;
            if (MemoryOnly || !File.Exists(FilePath)) return;
            try
            {
                var plain = Unprotect(File.ReadAllBytes(FilePath));
                try
                {
                    using (var r = new BinaryReader(new MemoryStream(plain), Encoding.UTF8))
                    {
                        if (r.ReadString() != "HCWORDS1") throw new InvalidDataException();
                        int n = r.ReadInt32();
                        for (int i = 0; i < n && i < MaxWords; i++) { var w = Clean(r.ReadString()); if (Problem(w) == null) Items.Add(w); }
                    }
                }
                finally { Array.Clear(plain, 0, plain.Length); }
            }
            catch { Items.Clear(); Broken = true; }
        }
        void Save()
        {
            if (MemoryOnly) return;
            if (Items.Count == 0) { if (File.Exists(FilePath)) File.Delete(FilePath); Broken = false; return; }   // an empty list leaves no file
            byte[] plain;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8)) { w.Write("HCWORDS1"); w.Write(Items.Count); foreach (var x in Items) w.Write(x); w.Flush(); plain = ms.ToArray(); }
            var enc = Protect(plain); Array.Clear(plain, 0, plain.Length);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var tmp = FilePath + ".tmp"; File.WriteAllBytes(tmp, enc);
            // a list that couldn't be read is put aside (still encrypted), never written over
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, Broken ? FilePath + ".unreadable" : null); else File.Move(tmp, FilePath);
            Broken = false;
        }

        // null = added, else why not (the message never repeats the entry)
        public string Add(string text)
        {
            var w = Clean(text); var why = Problem(w); if (why != null) return why;
            var key = OwnWords.Key(w);
            if (Items.Any(x => OwnWords.Key(x) == key)) return "That's in your list already (capitals, accents and spaces don't matter).";
            if (Items.Count >= MaxWords) return "The list is full (" + MaxWords + " entries).";
            Items.Add(w);
            try { Save(); return null; } catch (Exception e) { Items.Remove(w); return "Couldn't save your list: " + e.GetType().Name + ". Nothing was added."; }
        }
        public string Remove(string word)
        {
            int i = Items.IndexOf(word); if (i < 0) return null;
            Items.RemoveAt(i);
            try { Save(); return null; } catch (Exception e) { Items.Insert(i, word); return "Couldn't save your list: " + e.GetType().Name + ". Nothing was removed."; }
        }

        public static string Clean(string text)
        {
            var sb = new StringBuilder();
            foreach (var c in text ?? "") { if (char.IsWhiteSpace(c) || char.IsControl(c)) { if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' '); } else sb.Append(c); }
            return sb.ToString().Trim();
        }
        // null = safe to look for. One or two letters would cover bits of ordinary words all over a picture; Chinese, Japanese and
        // Korean names are often just two characters, so there two are enough.
        public static string Problem(string word)
        {
            if (string.IsNullOrEmpty(word)) return "Type a word or a phrase first.";
            if (word.Length > MaxLength) return "That's too long - at most " + MaxLength + " characters.";
            var k = OwnWords.Key(word);
            if (k.Length == 0) return "That has no letters or digits to look for.";
            if (k.Length < (OwnWords.EastAsian(k) ? 2 : 3)) return "That's too short to look for safely - it would cover parts of ordinary words. Use at least 3 letters or digits.";
            return null;
        }
    }

    public static class OwnWords
    {
        // text as one run of plain letters and digits, and where each one came from
        class Flat
        {
            public readonly StringBuilder Text = new StringBuilder();
            public readonly List<bool> Gap = new List<bool>();                          // something (a space, a dot, a new word) was before it
            public readonly List<int> Line = new List<int>(), Word = new List<int>();
            bool gap = true;
            public void Break() { gap = true; }
            public void Add(string s, bool loose, int line, int word)
            {
                if (string.IsNullOrEmpty(s)) return;
                for (int i = 0; i < s.Length; i++)
                {
                    if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                    {
                        if (char.IsLetterOrDigit(s, i)) { Put(s[i], line, word); Put(s[i + 1], line, word); } else gap = true;
                        i++; continue;
                    }
                    if (char.IsSurrogate(s[i])) { gap = true; continue; }   // half a character: never a letter
                    foreach (var c in Plain(s[i]))
                    {
                        var cat = char.GetUnicodeCategory(c);
                        if (cat == UnicodeCategory.NonSpacingMark || cat == UnicodeCategory.SpacingCombiningMark || cat == UnicodeCategory.EnclosingMark || cat == UnicodeCategory.Format) continue;   // accents
                        if (!char.IsLetterOrDigit(c)) { gap = true; continue; }
                        Put(loose ? LooksLike(c) : c, line, word);
                    }
                }
            }
            void Put(char c, int line, int word) { Text.Append(c); Gap.Add(gap); Line.Add(line); Word.Add(word); gap = false; }
        }
        static string Plain(char c)
        {
            if (c < 128) return char.ToLowerInvariant(c).ToString();
            if (c >= 0xAC00 && c <= 0xD7A3) return c.ToString();   // a Korean syllable stays whole
            switch (char.ToLowerInvariant(c)) { case '\u00F8': return "o"; case '\u0142': return "l"; case '\u0111': case '\u00F0': return "d"; case '\u00DF': return "ss"; case '\u00E6': return "ae"; case '\u0153': return "oe"; case '\u0131': return "i"; }
            try { return c.ToString().Normalize(NormalizationForm.FormKD).ToLowerInvariant(); } catch (ArgumentException) { return " "; }
        }
        // what OCR mixes up most: 0 / o and 1 / l / i
        static char LooksLike(char c) { return c == '0' ? 'o' : c == '1' || c == 'i' ? 'l' : c; }
        static Flat FlatOf(string word, bool loose) { var f = new Flat(); f.Add(word, loose, 0, 0); return f; }

        // letters and digits only, no capitals or accents: two entries with the same key are the same
        public static string Key(string word) { return FlatOf(word, false).Text.ToString(); }
        static bool EastAsian(char c) { return (c >= 0x3041 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x4DBF) || (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xAC00 && c <= 0xD7A3); }
        public static bool EastAsian(string key) { return key.Length > 0 && key.All(EastAsian); }

        // the boxes to hide: whole OCR words, one box per line an entry was found on
        public static List<RedactHit> Find(List<OcrLineBox> lines, IEnumerable<string> words, int picW, int picH)
        {
            var hits = new List<RedactHit>();
            if (lines == null || words == null) return hits;
            Flat exact = new Flat(), loose = new Flat();
            for (int l = 0; l < lines.Count; l++)
                for (int w = 0; w < lines[l].Words.Count; w++)
                {
                    exact.Break(); loose.Break();
                    exact.Add(lines[l].Words[w].Text, false, l, w); loose.Add(lines[l].Words[w].Text, true, l, w);
                }
            string exactText = exact.Text.ToString(), looseText = loose.Text.ToString();
            foreach (var word in words)
            {
                if (MyWords.Problem(word) != null) continue;
                var key = Key(word); bool eastAsian = EastAsian(key), shortOne = !eastAsian && key.Length < 5;
                var text = shortOne ? exact : loose; var all = shortOne ? exactText : looseText;
                var me = FlatOf(word, !shortOne); var find = me.Text.ToString(); int from = 0;
                while (from < all.Length)
                {
                    int at = all.IndexOf(find, from, StringComparison.Ordinal); if (at < 0) break;
                    if (!Fits(text, at, me, eastAsian, shortOne)) { from = at + 1; continue; }
                    from = at + find.Length;
                    foreach (var g in Enumerable.Range(at, find.Length).GroupBy(i => text.Line[i]))
                    {
                        var box = Rect.Empty; foreach (var w in g.Select(i => text.Word[i]).Distinct()) box.Union(lines[g.Key].Words[w].Box);
                        var r = Redactor.Pad(box, picW, picH); if (!r.IsEmpty) hits.Add(new RedactHit { Kind = Redactor.Own, Box = r });
                    }
                }
            }
            return hits;
        }
        // is it really the entry? Short ones must stand alone ("Ida" isn't in "Friday"). Longer ones may sit inside a longer word
        // (a player name with something around it) or be split up by OCR - but not both ("Theresa" isn't in "the resale").
        static bool Fits(Flat text, int at, Flat me, bool eastAsian, bool shortOne)
        {
            int n = me.Text.Length; bool split = false;
            for (int j = 1; j < n; j++)
            {
                if (!text.Gap[at + j] || me.Gap[j]) continue;
                if (text.Line[at + j] != text.Line[at + j - 1]) return false;   // onto the next line only between the entry's own words
                split = true;
            }
            if (eastAsian) return true;   // written without spaces, and OCR splits every character
            bool alone = text.Gap[at] && (at + n == text.Gap.Count || text.Gap[at + n]);
            return shortOne ? alone && !split : alone || !split;
        }
    }
}
