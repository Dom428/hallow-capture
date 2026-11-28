# Hallow Capture roadmap

## Done

| Version | What it added |
|---|---|
| **1.0** | Region capture on a freeze-frame overlay across all monitors (per-monitor DPI aware, loupe with pixel position and colour, C copies the colour), window capture (hover highlight, PrintWindow without the shadow, Windows 11 rounded corners transparent), screen / all screens, delayed 3 / 5 / 10 s; hotkeys that never clash with Windows (PrtSc only when Windows' Print Screen setting is off - read only); auto-copy and auto-save to `%USERPROFILE%\Hallow Captures\yyyy-MM` with a Controlled-folder-access note pointing at Hallow Guard; the card (Copy, Save, Edit, Pin, OCR, Delete); editor (crop, arrow, rectangle, highlighter, text, steps, destructive blur / pixelate, undo / redo); pin window; Windows OCR; colour picker; never steals focus from a full-screen game, black-capture note pointing at Hallow Clips' Ctrl+Alt+P. Clipboard history (Ctrl+Alt+V): text / RTF / HTML, pictures, files, search, pins, paste / paste as plain text, privacy formats and password managers skipped, pause, codes and passwords forgotten after a minute, DPAPI-encrypted store with item / age / size limits. Family: pipe (ping, status, open, capture, pause, menu / invoke, quit), status.json (counts only), Hub's one Hallow icon, theme.json light / dark + accent, crash reports, updater, `--snap` |

## Ideas

| Idea | Notes |
|---|---|
| Scrolling capture | Stitch a scrolling window; needs care with sticky headers |
| Screen recording to GIF / MP4 | Probably better left to Hallow Clips (FFmpeg is already there) |
| Per-monitor-aware editor and popup | WPF per-monitor DPI needs an app manifest / app.config switch next to the exe |
| History: exclude more apps | A user list of apps whose copies are never kept |
| Hub / Setup / Remote integration | See README "What Hub, Setup and Remote need to add later" |
