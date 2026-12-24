// Hallow Capture 1.7 - two cards on the Screenshots page: the language text is read in, and your own words for quick redact to hide.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowCapture
{
    public partial class MainWindow
    {
        // ================================================================ the OCR language
        Action fillReading; ComboBox langBox; TextBlock langGone, againText; Button againBtn; FrameworkElement againRow;
        FrameworkElement ReadingCard()
        {
            var s = c.S; var sp = new StackPanel();
            sp.Children.Add(Ui.Label("READING TEXT (OCR)"));
            langBox = new ComboBox { Style = Ui.St("Combo"), Width = 320, ToolTip = "The OCR languages Windows has on this PC" };
            AutomationProperties.SetName(langBox, "Language text is read in");
            bool filling = false;
            Action fillLangs = () =>
            {
                filling = true;
                var choices = OcrLanguages.Choices(OcrLanguages.Installed(), OcrLanguages.Default(), s.OcrLanguage, s.OcrLanguageName);
                langBox.ItemsSource = choices; langBox.SelectedIndex = OcrLanguages.IndexOf(choices, s.OcrLanguage);
                filling = false;
            };
            langBox.DropDownOpened += (o, e) => fillLangs();   // added in Windows since the page was built
            langBox.SelectionChanged += (o, e) =>
            {
                var l = langBox.SelectedItem as OcrLang; if (filling || l == null || OcrLanguages.Same(l.Tag, s.OcrLanguage)) return;
                c.SetOcrLanguage(l.Tag, l.Name); FillAgain();
            };
            var col = new StackPanel(); langBox.HorizontalAlignment = HorizontalAlignment.Left; col.Children.Add(langBox);
            langGone = Ui.Small(""); langGone.Foreground = Pal.B("#FFB060"); langGone.Margin = new Thickness(0, 6, 0, 0); col.Children.Add(langGone);
            var row = Row("Language", col, "For everything that reads text: copying text, hiding e-mails and numbers in the editor, and the library's text search.");
            col.HorizontalAlignment = HorizontalAlignment.Stretch; sp.Children.Add(row);

            // the library's text was read in another language: it stays, reading again is only offered
            var dp = new DockPanel();
            againBtn = Ui.Btn("Read them again", null, null); againBtn.Margin = new Thickness(14, 0, 0, 0); againBtn.VerticalAlignment = VerticalAlignment.Center;
            againBtn.Click += (o, e) => { if (c.OcrWaiting > 0) c.KeepLibraryText(); else c.ReadLibraryAgain(); FillAgain(); };
            DockPanel.SetDock(againBtn, Dock.Right); dp.Children.Add(againBtn);
            againText = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }; dp.Children.Add(againText);
            againRow = Ui.Note(dp); sp.Children.Add(againRow);

            var more = Ui.Small("Only languages Windows already has are listed. To get another one: " + OcrLanguages.WhereToAdd + ". Windows brings its text recognition along for most languages, and then it shows up here. Hallow Capture doesn't install anything.");
            more.Margin = new Thickness(0, 12, 0, 0); sp.Children.Add(more);
            var open = Ui.Ghost("Open Windows language settings", "Opens Windows Settings > Time & language > Language & region (you add it there)", () => { try { Process.Start("ms-settings:regionlanguage"); } catch { } });
            open.HorizontalAlignment = HorizontalAlignment.Left; open.Margin = new Thickness(-10, 4, 0, -4); sp.Children.Add(open);
            fillReading = () => { fillLangs(); FillAgain(); };
            fillReading();
            return Ui.Card(sp);
        }
        void FillAgain()
        {
            var gone = c.OcrNote; langGone.Text = gone ?? ""; langGone.Visibility = gone == null ? Visibility.Collapsed : Visibility.Visible;
            int waiting = c.OcrWaiting, others = waiting > 0 ? 0 : c.OcrOthers;
            againRow.Visibility = waiting + others > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (waiting + others == 0) return;
            var lang = OcrLanguages.NameOf(OcrLanguages.Current(c.S.OcrLanguage));
            Func<int, string> pics = n => n == 1 ? "1 picture" : n + " pictures";
            againBtn.Content = waiting > 0 ? "Keep the old text" : others == 1 ? "Read it again" : "Read them again";
            againBtn.ToolTip = waiting > 0 ? "Don't read the rest again" : "Reads them in " + lang + ", a few at a time while the library is open";
            againText.Text = waiting > 0
                ? pics(waiting) + " will be read again in " + lang + ", a few at a time while the library is open. The old text can be searched until then."
                : pics(others) + " in your library " + (others == 1 ? "was" : "were") + " read in another language. That text is still there and can be searched. New pictures are read in " + lang + " - you can have the old ones read again too.";
        }

        // ================================================================ my own words (encrypted, hidden on this page until you ask)
        bool wordsShown; Action fillWords; TextBox wordBox; TextBlock wordNote;
        FrameworkElement WordsCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Label("HIDE MY OWN WORDS"));
            var intro = Ui.Small("Your name, street, e-mail, player name... \"Hide e-mails / numbers\" in the editor looks for these too and covers them. Capitals, accents and spaces don't matter.");
            intro.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(intro);
            var row = new DockPanel();
            var add = Ui.Btn("Add", "Look for this in the editor too", () => AddWord(wordBox.Text)); add.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(add, Dock.Right); row.Children.Add(add);
            var g = new Grid();
            wordBox = new TextBox { Style = Ui.St("Field"), MaxLength = MyWords.MaxLength }; AutomationProperties.SetName(wordBox, "A word or phrase to hide");
            var ph = new TextBlock { Text = "A word or a phrase, at least 3 letters", Foreground = Ui.Res("Muted"), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 0, 0) };
            wordBox.TextChanged += (o, e) => ph.Visibility = wordBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            wordBox.KeyDown += (o, e) => { if (e.Key == Key.Enter) { AddWord(wordBox.Text); e.Handled = true; } };
            g.Children.Add(wordBox); g.Children.Add(ph); row.Children.Add(g); sp.Children.Add(row);

            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center }; line.Children.Add(count);
            Button show = null; show = Ui.Ghost("Show them", "They stay hidden here until you ask, in case someone sees your screen", () => { wordsShown = !wordsShown; fillWords(); }); show.Margin = new Thickness(6, 0, 0, 0); line.Children.Add(show);
            sp.Children.Add(line);
            var chips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; sp.Children.Add(chips);
            wordNote = Ui.Small(""); wordNote.Foreground = Accent.Brush; wordNote.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(wordNote);
            var honest = Ui.Small("The list is encrypted for your Windows account and stays on this PC. Reading text can miss or misread a word (small, stylised or faint text most of all) - always check the picture before you share it.");
            honest.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(honest);
            fillWords = () =>
            {
                var w = c.Words; chips.Children.Clear();
                count.Text = w.Broken ? "Your list couldn't be opened, so none of its words are hidden. Adding a word starts a new one." : w.Items.Count == 0 ? "Nothing in the list yet." : w.Items.Count == 1 ? "1 entry in the list" : w.Items.Count + " entries in the list";
                count.Foreground = w.Broken ? Pal.B("#FFB060") : Ui.Res("Muted");
                show.Visibility = w.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed; show.Content = wordsShown ? "Hide them" : "Show them";
                if (wordsShown) foreach (var x in w.Items) chips.Children.Add(WordChip(x));
                wordNote.Visibility = wordNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            fillWords();
            return Ui.Card(sp);
        }
        FrameworkElement WordChip(string word)
        {
            var b = new Button { Style = Ui.St("Ghost"), Margin = new Thickness(0), Padding = new Thickness(10, 4, 8, 5), ToolTip = "Remove it from the list" };
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(new TextBlock { Text = word, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360, TextTrimming = TextTrimming.CharacterEllipsis });
            var x = Icons.Make("xmark", 10, Ui.Res("Muted")); x.Margin = new Thickness(7, 1, 0, 0); x.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(x);
            b.Content = p; AutomationProperties.SetName(b, "Remove " + word);
            b.Click += (o, e) => { wordNote.Text = c.Words.Remove(word) ?? "Removed."; fillWords(); };
            return new Border { Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(12), Child = b, Margin = new Thickness(0, 0, 6, 6) };
        }
        public bool WordsShown { get { return wordsShown; } set { wordsShown = value; fillWords(); } }
        // the message never repeats the word
        public string AddWord(string text)
        {
            var err = c.Words.Add(text);
            if (err == null) wordBox.Text = "";
            wordNote.Text = err ?? "Added."; fillWords();
            return wordNote.Text;
        }
    }
}
