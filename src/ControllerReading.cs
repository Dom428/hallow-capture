// Hallow Capture 1.7 - the controller's side of reading text: which OCR language is picked, reading the library's pictures again after a
// change (only when asked - the text that's there stays until then), and the private list of words quick redact hides.
using System;
using System.Collections.Generic;
using System.IO;

namespace HallowCapture
{
    public partial class Controller
    {
        // ---- the OCR language: copy text, quick redact and the library's text search all read with it
        public string OcrNote { get { return OcrLanguages.GoneNote(S.OcrLanguage, S.OcrLanguageName); } }
        public void SetOcrLanguage(string tag, string name)
        {
            S.OcrLanguage = OcrLanguages.CleanTag(tag); S.OcrLanguageName = S.OcrLanguage == null ? null : name;
            if (!SnapMode) Ocr.Chosen = S.OcrLanguage;
            S.Save();
            if (library != null) library.UpdateOcrLine();
        }
        // library pictures whose text was read in another language than the one that reads now / that will be read again
        public int OcrOthers { get { return S.OcrSearch ? OcrIndexStore.Others(OcrLanguages.Current(S.OcrLanguage), OcrLanguages.DefaultTag) : 0; } }
        public int OcrWaiting { get { return S.OcrSearch ? OcrIndexStore.Waiting : 0; } }
        public void ReadLibraryAgain()
        {
            if (!S.OcrSearch) return;
            OcrIndexStore.MarkOthers(OcrLanguages.Current(S.OcrLanguage), OcrLanguages.DefaultTag); SaveIndex();
            StartIndexing(); if (library != null) library.UpdateOcrLine();
        }
        public void KeepLibraryText()
        {
            if (!S.OcrSearch) return;
            OcrIndexStore.Unmark(); SaveIndex(); if (library != null) library.UpdateOcrLine();
        }
        void SaveIndex() { if (!SnapMode) try { OcrIndexStore.Save(); } catch { } }

        // ---- my own words
        MyWords myWords;
        public MyWords Words
        {
            get
            {
                if (myWords == null) { myWords = new MyWords(SnapMode ? Path.Combine(Path.GetTempPath(), "HallowCaptureSnapNeverWritten", "words.bin") : MyWords.DefaultFile) { MemoryOnly = SnapMode }; myWords.Load(); }
                return myWords;
            }
        }
        // what the editor adds to its preview when something about reading isn't as it should be
        public string RedactNote
        {
            get
            {
                var n = new List<string>(); if (OcrNote != null) n.Add(OcrNote);
                if (Words.Broken) n.Add("Your list of own words couldn't be opened, so they weren't looked for.");
                return n.Count == 0 ? null : string.Join(" ", n);
            }
        }
    }
}
