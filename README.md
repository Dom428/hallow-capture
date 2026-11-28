# Hallow Capture

A better screenshot tool and a private clipboard history for Windows 11 - part of the Hallow family. One small exe
(.NET Framework 4.8, built with the C# compiler that ships with Windows), runs in the tray or in Hallow Hub's one Hallow icon.

## Screenshots

- **Region** - the desktop freezes across every monitor (each monitor gets its own overlay window placed in real pixels, so
  mixed-DPI setups line up; the process is per-monitor DPI aware v2). Drag over any part, even across monitors. A loupe shows
  the 17 x 17 pixels under the pointer 8x zoomed with their position and `#RRGGBB`; **C** copies that colour, arrow keys move the
  pointer one pixel (Shift: ten), **Enter** takes the whole screen, a click without dragging takes the window under the pointer.
- **Window** - hover highlights a window, click captures it on its own through `PrintWindow(PW_RENDERFULLCONTENT)` (so a window
  partly behind another still comes out whole), cropped to the DWM frame bounds (no drop shadow) and with Windows 11's rounded
  corners made transparent (8 px at 100%, 4 px for "round small", none when maximised or when the app asked for square corners).
  If Windows gives nothing back, it falls back to the frozen picture.
- **Screen** (the monitor under the pointer), **All screens**, and **Delayed** (3 / 5 / 10 s, then the region overlay - for menus
  and tooltips).
- **After a capture** - copied to the clipboard and saved (both on by default) as PNG (or JPG) to
  `%USERPROFILE%\Hallow Captures\yyyy-MM\Capture yyyy-MM-dd HH-mm-ss.png`. A card bottom-right (never takes focus, hides after
  8 s) has **Copy, Save, Edit, Pin, OCR, Delete** (Recycle Bin).
- **Editor** - crop, arrow, rectangle, highlighter, text, numbered step markers, blur and pixelate, six colours, undo / redo,
  copy, save, save as, pin. Keys: C A R H T N B P for the tools, Ctrl+Z / Ctrl+Y, Ctrl+C, Ctrl+S.
  Blur and pixelate change the pixels themselves (each block becomes its average; blur pixelates first and then smooths), so the
  saved PNG has no way back. **Save** writes over the capture file, so the hidden parts are gone from disk too.
- **Pin** - an always-on-top borderless picture: drag it, scroll to zoom, Esc or double-click closes, right-click to copy.
- **OCR** - from the card, or "Copy text from a region": Windows' own OCR (`Windows.Media.Ocr` through WinRT, in your Windows
  display languages), on this PC only. The text goes to the clipboard.
- **Colour picker** - click any pixel to copy `#RRGGBB` (or press C in the loupe).

### The save folder and Ransomware protection
The default is `%USERPROFILE%\Hallow Captures` on purpose: Windows' Controlled folder access (Ransomware protection) blocks apps
in Documents, Pictures, Videos, Music and Desktop. If you pick one of those and a save is blocked, Hallow Capture says so and
points at **Hallow Guard's Allow helper** (Guard > Ransomware). It never changes Windows' setting itself.

### Games
Nothing ever steals focus from a full-screen game (detected like Hub and Guard do: `SHQueryUserNotificationState` busy /
Direct3D full screen / presentation). While one is in front, the region and window keys take that monitor quietly instead
(no overlay), no card is shown (a click-through notice only), and OCR, the colour picker and the clipboard popup don't open.
In **exclusive** full screen Windows can give screenshot tools a black picture - Hallow Capture spots an all-black capture, doesn't
save it, and points to **Hallow Clips' Ctrl+Alt+P**, which takes screenshots inside games.

## Hotkeys

Registered with `RegisterHotKey`; change them in the window (click a box, press the keys, Backspace clears). Defaults never clash
with Windows, games or the other Hallow apps:

| Action | Default |
|---|---|
| Capture a region | **Ctrl+PrtSc** - or plain **PrtSc** when Windows' "Use the Print screen key to open screen capture" is off |
| Capture a window | Ctrl+Shift+PrtSc |
| Capture the screen | Ctrl+Alt+PrtSc |
| Clipboard history | Ctrl+Alt+V |
| Pick a colour, OCR region, delayed capture | none (tray menu and window) - give them a key if you like |

Windows' Print Screen setting is **read only** (`HKCU\Control Panel\Keyboard\PrintScreenKeyForSnippingEnabled`; not set counts as
on, Windows 11's default). The Hotkeys section explains how to turn it off yourself (Windows Settings > Accessibility > Keyboard)
and has a button that opens that page. Win+Shift+S, Win+V, Alt+PrtSc, any Win+ combination and bare letters are refused, and so is a
Ctrl+Alt+key that types a character on your keyboard layout (AltGr). Keys another app already holds are listed as taken.

## Clipboard history

- Listens with `AddClipboardFormatListener`; keeps text (with RTF / HTML when the source has them), pictures and file lists,
  newest first (pinned favourites on top). Copying the same thing again moves it to the top.
- **Ctrl+Alt+V** opens the popup next to the pointer (Win+V stays Windows'): type to search, arrows / PageUp / PageDown, **Enter**
  puts the item on the clipboard and sends Ctrl+V to the window you were in, **Shift+Enter** pastes as plain text, **Ctrl+P**
  pins, **Delete** removes, **Esc** closes. Pause and Clear all (asks first; pinned items stay) are in the popup and the window.

### Privacy (strict)
- **Not kept:** anything its app marks private - `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore`,
  `CanIncludeInClipboardHistory` = 0; copies whose clipboard owner (GetClipboardOwner -> process) is a password manager: Hallow Keys,
  Hallow Authenticator, NordPass, KeePass / KeePassXC, Bitwarden, 1Password, LastPass, Dashlane, Keeper, RoboForm, Enpass, Proton
  Pass, Authy and more; and nothing at all while history is paused. The privacy formats are checked before the content is read.
- **Forget items that look like passwords or codes after 1 minute** (on): 4-8 digit codes (also `123 456`), and single tokens of
  8+ characters with at least three of lower / upper / digit / symbol and high entropy (or 20+ character random keys) that aren't
  a web address, e-mail, path, number, colour or plain word.
- **Stored encrypted** with DPAPI (CurrentUser, with an app-specific entropy) in `%APPDATA%\HallowCapture\history\`: `index.bin`
  and one `img-<id>.bin` per picture. Pictures over 24 MB are shrunk; all pictures together are capped at 300 MB (oldest unpinned go
  first). Up to **200 items** for **30 days** by default (50 - 1000 items, 1 - 90 days).
- **Never synced, never sent anywhere, never in status.json** (only the count), never in crash reports or notices.
- Uninstalling always deletes the history.

## Hallow family

- Single instance (`Local\HallowCapture` mutex; a second start opens the window), `--tray` starts hidden.
- **Pipe** `HallowFamily.Capture.<user>` (this user only, never over the network) and `HallowCapture.exe --cmd "<line>"`
  (exit 0 ok, 1 error, 2 not running):

| Command | Reply |
|---|---|
| `ping` | `ok {"app":"Capture","version":"1.0","look":"dark"}` |
| `status` | `ok <status.json>` |
| `open` / `open history` | `ok` (the window / the clipboard popup) |
| `capture region\|window\|screen\|all [delay <0-30>]` | `ok {"mode":"screen","saved":true,"name":"Capture ....png"}` for screen / all, `ok {"mode":"region","started":true}` when the overlay opens on the PC |
| `pause [on\|off]` | `ok {"paused":true}` |
| `menu` / `invoke <id>` | Hallow Hub's one tray icon, same format as Mixer / Clips (`id`, `label`, `checked`, `enabled`, `"-"` separators). Ids: region, window, screen, delayed, ocr, color, history, pause, folder, settings |
| `quit` | `ok`, then exits |

- **status.json** in `%APPDATA%\HallowCapture`: `app, version, updated, running, capturesToday, historyCount, pinnedCount, historyOn,
  paused, hotkeys {action: key}, hotkeysTaken, saveFolder, format, autoCopy, autoSave, maxItems, maxDays, trayHosted, look, lastCrash`.
  Counts and settings only - no clipboard content, no file path except the save folder.
- **Hub's one Hallow icon** ("Use the Hallow icon", on): Capture asks Hub `tray-host` every 5 s and hides its own icon while Hub
  hosts; balloons go through Hub's `notify Capture\t<title>\t<text>`.
- **theme.json** (`%APPDATA%\Hallow\theme.json`): light / dark / system and the Hallow accent, followed live (checked every 3 s).
  Capture's own accent is teal `#2EC4B6`; Settings has Same as Hallow / Light / Dark.
- **Crash reports** in `%APPDATA%\HallowCapture\crashes` (newest 20, never sent, never contain clipboard text or file names).
- **Updates** from GitHub releases of `Dom428/hallow-capture`, checked once a day, always asks, checks the zip's SHA-256.

### What Hub, Setup and Remote need to add later (not done here)
- **Hallow Hub**
  - `src\Family.cs` - add `"Capture"` to `FamilyTray.Newer` (or `Apps`) so it gets a submenu in a fixed place (it already works
    through the `generic` pipe discovery: Capture answers `menu`). `Family.DataDir("Capture")` is `%APPDATA%\HallowCapture` (roaming,
    the default branch - nothing special like Clips).
  - `src\FamilyPage.cs` - `FamilyBoard.Layout`: add `"Capture"` to the "Everyday" group; `Icon`: `"camera"` (or `"crop-simple"`);
    `Blurb`: "Screenshots and a private clipboard history"; privacy filter `Allowed`:
    `{ "Capture", new[] { "running b", "capturesToday n", "historyCount n", "paused b" } }` (counts only - never clipboard content).
  - Optional card actions: `capture region` / `open history` on the pipe; "Pause clipboard history" maps to `invoke pause`.
  - `FamilyRestart` will restart it after updates with `--tray` like the others (nothing special needed).
- **Hallow Setup**
  - `src\Setup.cs` - `Apps`: `new HallowApp { Name = "Capture", Icon = "camera", Desc = "Screenshots with an editor, OCR and a private, encrypted clipboard history (never synced)" }`;
    repo `Dom428/hallow-capture`; start with Windows = `"<exe>" --tray` (Setup's Run key, Capture has no switch of its own).
  - `src\icons\capture.png` for the catalogue, and `Uninstall.cs` note: "Your clipboard history is deleted; your Hallow Captures
    folder stays."
- **Hallow Remote** - phone buttons for `capture screen` (replies with the saved file's name) and `capture region` (opens the overlay
  on the PC); `pause on|off` for the history. Remote should never ask for history content - there is no command that returns it.

## Honest limits

- The overlay's own windows are drawn by WPF at the system DPI; they're placed and sized in real pixels, so the frozen picture is
  1:1, but on a monitor with a different scale the hint and loupe text are a little larger or smaller than native.
  The editor, card and popup are sized for the main monitor's scale too (they stay sharp, but don't resize when dragged to a
  monitor with another scale).
- Window capture uses `PrintWindow`; a few apps (some games, protected video) draw nothing there - then the frozen picture of the
  window's area is used, which includes anything on top of it. WPF windows that are entirely off-screen render nothing.
- Exclusive full-screen games can't be captured by any desktop screenshot tool reliably - use Hallow Clips' Ctrl+Alt+P.
- OCR needs a Windows display language with OCR installed (most are); handwriting and stylised text read poorly.
- WebP isn't offered (no native encoder in .NET Framework / WPF without extra code).
- Clipboard history reads what apps put on the clipboard as text, RTF, HTML, files or pictures; other formats (e.g. Office's own
  shapes) are kept only as their text or picture form. Delayed-rendered data some apps provide is read once when copied.
- Paste uses SendInput (Ctrl+V) into the window you were in; elevated (admin) windows don't accept input from a normal app.
- Light / dark changes rebuild the main window at once; an editor or pin window already open keeps its look until reopened.

## Build and test

```powershell
.\build.ps1          # HallowCapture.exe
.\build.ps1 -Tests   # also tests\CaptureTests.exe
tests\CaptureTests.exe
HallowCapture.exe --snap snaps   # dark + light PNGs of every window from made-up data
```

Tests never touch the real clipboard (an in-memory clipboard stands in), never register a global hotkey
(`HALLOW_CAPTURE_TESTDIR` = test mode: data in that folder, its own pipe and mutex, no tray, no listener, a made-up screen),
never save a picture of the real screen (a made-up desktop and an off-screen test window), and delete every file they write.
Icons: `tools\gen-icons.ps1` copies Font Awesome Free path data from the sibling apps' `Icons.g.cs` (nothing downloaded) plus four
hand-drawn tool shapes; `tools\make-icon.ps1` draws `src\hallow.ico`.

Icons: Font Awesome Free 7.3.1 by Fonticons, Inc. - CC BY 4.0 (`FontAwesome-LICENSE.txt`).
