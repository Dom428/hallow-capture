// Hallow Capture 1.7 - which of Windows' installed OCR languages reads text. Only the ones Windows already has are listed (nothing is
// ever installed from here); the default stays what it always was - Windows' own choice from your display languages. A picked language
// that Windows no longer has falls back to that default, and one line says so.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Windows.Media.Ocr;

namespace HallowCapture
{
    public class OcrLang
    {
        public string Tag;    // "sv-SE"; null = the same as Windows
        public string Name;   // as Windows shows it
        public override string ToString() { return Name; }   // the picker's text
    }

    public static class OcrLanguages
    {
        public const string WhereToAdd = "Windows Settings > Time & language > Language & region > Add a language";
        // Windows' lists (tests and --snap put made-up ones here)
        public static Func<List<OcrLang>> Source = FromWindows;
        public static Func<OcrLang> DefaultSource = DefaultFromWindows;

        static List<OcrLang> FromWindows() { return OcrEngine.AvailableRecognizerLanguages.Select(l => new OcrLang { Tag = l.LanguageTag, Name = l.DisplayName }).ToList(); }
        static OcrLang DefaultFromWindows() { var e = OcrEngine.TryCreateFromUserProfileLanguages(); return e == null ? null : new OcrLang { Tag = e.RecognizerLanguage.LanguageTag, Name = e.RecognizerLanguage.DisplayName }; }

        public static List<OcrLang> Installed() { try { return (Source() ?? new List<OcrLang>()).OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); } catch { return new List<OcrLang>(); } }
        public static OcrLang Default() { try { return DefaultSource(); } catch { return null; } }
        public static string DefaultTag { get { var d = Default(); return d == null ? "" : d.Tag; } }

        public static bool Same(string a, string b) { return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase); }
        // a language tag as settings.json may hold it: letters, digits and dashes, else null (= the same as Windows)
        public static string CleanTag(string tag)
        {
            tag = (tag ?? "").Trim();
            return tag.Length >= 2 && tag.Length <= 40 && tag.All(c => c == '-' || (c < 128 && char.IsLetterOrDigit(c))) ? tag : null;
        }
        public static bool Has(string tag) { return tag != null && Installed().Any(l => Same(l.Tag, tag)); }
        // the language that will really read: the picked one while Windows has it, else the default ("" = Windows has none at all)
        public static string Current(string wanted) { return Has(wanted) ? wanted : DefaultTag; }
        public static string NameOf(string tag)
        {
            var l = Installed().FirstOrDefault(x => Same(x.Tag, tag)); if (l != null) return l.Name;
            var d = Default(); return d != null && Same(d.Tag, tag) ? d.Name : tag;
        }
        // the one line when the picked language is gone (null = all is well)
        public static string GoneNote(string wanted, string name)
        {
            if (wanted == null || Has(wanted)) return null;
            return (string.IsNullOrWhiteSpace(name) ? wanted : name) + " isn't installed in Windows any more - text is read in Windows' own language instead.";
        }
        // the picker: the same as Windows first, then every installed one; a picked one that's gone stays listed, so the choice shows
        public static List<OcrLang> Choices(List<OcrLang> installed, OcrLang def, string wanted, string wantedName)
        {
            var list = new List<OcrLang> { new OcrLang { Tag = null, Name = "Same as Windows" + (def == null ? "" : " (" + def.Name + ")") } };
            list.AddRange(installed);
            if (wanted != null && !installed.Any(l => Same(l.Tag, wanted))) list.Add(new OcrLang { Tag = wanted, Name = (string.IsNullOrWhiteSpace(wantedName) ? wanted : wantedName) + " (not installed)" });
            return list;
        }
        public static int IndexOf(List<OcrLang> choices, string wanted) { return Math.Max(0, wanted == null ? 0 : choices.FindIndex(l => l.Tag != null && Same(l.Tag, wanted))); }

        // Windows gives Chinese and Japanese text back with a space between all characters: taken out, or no search would find a word
        public static string Tidy(string line)
        {
            if (string.IsNullOrEmpty(line) || line.IndexOf(' ') < 0) return line;
            var sb = new StringBuilder(line.Length);
            for (int i = 0; i < line.Length; i++) if (!(line[i] == ' ' && i > 0 && i + 1 < line.Length && Unspaced(line[i - 1]) && Unspaced(line[i + 1]))) sb.Append(line[i]);
            return sb.ToString();
        }
        // scripts written without spaces between words (Han, kana, their punctuation and full-width forms) - not Korean, which has them
        static bool Unspaced(char c) { return (c >= 0x3001 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x4DBF) || (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0xF900 && c <= 0xFAFF) || (c >= 0xFF01 && c <= 0xFFEF); }
    }
}
