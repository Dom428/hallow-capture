# Hallow Capture roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Region capture on a freeze-frame overlay across all monitors (per-monitor DPI aware, loupe with pixel position and colour, C copies the colour), window capture (hover highlight, PrintWindow without the shadow, Windows 11 rounded corners transparent), screen / all screens, delayed 3 / 5 / 10 s; hotkeys that never clash with Windows (PrtSc only when Windows' Print Screen setting is off - read only); auto-copy and auto-save to `%USERPROFILE%\Hallow Captures\yyyy-MM` with a Controlled-folder-access note pointing at Hallow Guard; the card (Copy, Save, Edit, Pin, OCR, Delete); editor (crop, arrow, rectangle, highlighter, text, steps, destructive blur / pixelate, undo / redo); pin window; Windows OCR; colour picker; never steals focus from a full-screen game, black-capture note pointing at Hallow Clips' Ctrl+Alt+P. Clipboard history (Ctrl+Alt+V): text / RTF / HTML, pictures, files, search, pins, paste / paste as plain text, privacy formats and password managers skipped, pause, codes and passwords forgotten after a minute, DPAPI-encrypted store with item / age / size limits. Family: pipe (ping, status, open, capture, pause, menu / invoke, quit), status.json (counts only), Hub's one Hallow icon, theme.json light / dark + accent, crash reports, updater, `--snap` |
| **1.1** | Scrolling capture (scroll messages, then real wheel input as a fallback; row-hash stitching with sticky header / footer and scroll-bar handling; Esc / end of page / 20 000 px; an honest note when an app blocks synthetic scrolling); screen recording of a region up to 60 s to MP4 (Windows' Media Foundation Sink Writer, H.264, through COM interop) or GIF (own encoder: per-frame median-cut palette, changed-rectangle frames, exact timing), red frame + floating Stop bar left out of the video, never while a full-screen game runs; per-monitor DPI v2 for every window (embedded manifest, exe.config switch, .NET 4.8 target); quick redact in the editor (Windows OCR -> e-mails, phone numbers, long digit runs -> pixelated preview -> Apply); clipboard popup with source-app icons, clock time, grouped duplicates with counts, paste a picture as a file, Ctrl+1..9 quick paste, right-click menu; WebP saving when Windows has a WebP encoder; pipe `capture scroll / record`, `record stop / status` |
| **1.2** | Capture library (months, thumbnails decoded off the UI thread, Pictures / Recordings filters, search; Open, Copy, Copy for Discord, Edit in Hallow Paint, Show in folder, Delete to the Recycle Bin); opt-in text search (Windows OCR on this PC, built lazily on one lowest-priority thread while the library is open, paused during games, DPAPI-encrypted index deleted when turned off); Copy for Discord (JPG under 10 MB; recordings copied as they are or re-encoded with Media Foundation Source Reader -> Sink Writer under 10 / 25 / 50 MB, GIF -> MP4); Edit in Hallow Paint when it's installed; pipe `open library`, menu id `library` |
| **1.3** | A cleaner, calmer look matching Hallow Hub 2.28: main window with text tabs (Capture tiles, Screenshots, Hotkeys, Clipboard), Library / More / Settings on the right, slim status bar; borderless cards, Muted section capitals, Ghost / Pill / Tool / Tile styles and slim scroll bars in Theme.xaml; calmer cards, clipboard popup, library, editor, overlay, recording bar and notices; narrow windows fold; `--snap` renders every main page and the narrow windows |

## Ideas

| Idea | Notes |
|---|---|
| Scrolling capture: horizontal | Wide spreadsheets / timelines - the stitcher would need columns instead of rows |
| Scrolling capture: scroll back up afterwards | Put the page back where it was (count the steps, send them in reverse) |
| Recording with sound | Left out on purpose in 1.1 (keep it simple); Hallow Clips already records games with sound |
| Recording: trim before saving | A small trim bar on the recording card (MP4 via the Source Reader / Sink Writer, GIF by frames) |
| Redact: names and addresses | Needs more than patterns (a list of the user's own name / address to look for?) |
| History: exclude more apps | A user list of apps whose copies are never kept |
| Library: other folders | Let the library also show an older save folder (or Pictures\Screenshots) - read only |
| Library: OCR more languages | Pick the OCR language instead of the Windows display language |
| Hub / Setup / Remote integration | See README "What Hub, Setup and Remote need to add later" (1.1 adds `scroll` / `record` menu ids and `record stop`; 1.2 adds `library`) |
