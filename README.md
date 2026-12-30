# Hallow Capture

A better screenshot tool and a private clipboard history for Windows 11 - part of the Hallow family. One small exe
(.NET Framework 4.8, built with the C# compiler that ships with Windows), runs in the tray or in Hallow Hub's one Hallow icon.

## What's new in 1.8

- **A new look: neutral black or clean white, with rounder corners.** The pages are icons in a slim bar on the left (hover for the
  name): Capture, Screenshots, Hotkeys and Clipboard at the top, **Library**, **...** (More) and **Settings** at the bottom. The teal
  stays for the main action and what's picked. The library, the editor, the cards, the clipboard popup, trim and the notices match.
- Same everything else: every button, key, setting, pipe command, menu id and status.json field is unchanged, and so are the editor's
  colours and what's drawn on your pictures.

## What's new in 1.7

- **OCR language** - **Reading text (OCR) > Language** on the Screenshots page picks which of the OCR languages **Windows already
  has** reads text. **Same as Windows** stays first and is what's used until you pick another. It's used everywhere text is read:
  copying text (card and region), hiding e-mails and numbers in the editor, and the library's text search. To get another
  language: Windows Settings > Time & language > Language & region > **Add a language** (Windows brings its text recognition along
  for most of them) - Hallow Capture only lists what's there and installs nothing. If Windows no longer has the one you picked,
  text is read in Windows' own language instead and one line says so (settings page, card, editor, library).
- **Changing the language keeps the library's text** - the encrypted text index stays and can still be searched. The page only
  offers **Read them again** for pictures read in another language; then they're read a few at a time while the library is open
  (new pictures first), each old text stays until the new one is there, and **Keep the old text** stops it.
- **Hide my own words** - a private list on the Screenshots page: your name, street, e-mail, player name... **Hide e-mails /
  numbers** in the editor covers them along with what it already finds, in the same preview. Capitals, accents and spaces don't
  matter, and a phrase is found when OCR splits it up, runs it together, breaks it over two lines or mixes up 1 / l / i and 0 / o.
  Entries under 3 letters or digits are refused (2 for Chinese, Japanese and Korean), and ones of 3 or 4 only count as a whole
  word ("Ida" isn't covered in "Friday"). The list is **encrypted with DPAPI** for your Windows account
  (`%APPDATA%\HallowCapture\redact\words.bin`, its own entropy, like the history), never in settings.json, status.json, the pipe or
  crash reports, and hidden on the page until you press **Show them**.
- The editor now says it every time: reading text can miss things - **check the picture before you share it**.
- Chinese and Japanese text is copied and searched without the spaces Windows' OCR puts between the characters.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.
- Same everything else: every 1.6 key, pipe command, menu id and status.json field is unchanged; 1.6 settings files and text
  indexes load as they are.

## What's new in 1.6

- **Trim: frame-exact quick cut** - a **Frame-exact** switch next to **Quick cut** (on by default). A cut can only *start* on a
  key frame, so the pictures from your start up to the next key frame are decoded and encoded again with Windows' own H.264
  encoder (usually under 2 s of video), and everything from that key frame on - pictures and sound - is still copied as it is.
  The end needs no key frame (Hallow Capture's recordings have no B-frames: every picture only looks back), so the cut starts and
  ends exactly where you put the handles. The window says it before you save ("Quick cut keeps 0:03.2 – 0:41.0 exactly - only
  0:03.2 – 0:04.0 is re-encoded"). The two parts can only be joined when the re-encoded pictures have the same H.264 settings
  (sequence header) as the recording - true for Hallow Capture's own recordings; for other videos (or ones with B-frames) it
  falls back to the 1.5 key-frame cut and says why. Switch it off for the 1.5 cut with no re-encoding at all.
- **Recording follows the sound devices** - plug in a headset, switch the default device in Windows' sound settings, or unplug
  the picked one, and the recording moves to the new default **without stopping** (Core Audio, looked at twice a second; an
  unplugged device's error is caught and the default opened instead). If there's nothing to move to, that sound becomes
  silence and the rest goes on. What happened is on the recording card and **in the file's own info** (Properties > Details >
  Comments: "Hallow Capture - Sound: 0:12 system sound moved to Headset Earphone (USB Audio).").
- **Scrolling capture scrolls back** - afterwards the page is put back where it was (the same scrolling, the other way, as far
  as it moved - rounded up, so a page captured from the top ends at the top). **Scroll back to where it was afterwards** on the
  Screenshots page (on).
- **Clipboard history: never keep copies from these apps** - your own list on the Clipboard page, on top of the password
  managers: type an app's name (as Task Manager shows it - `slack` or `slack.exe`, or paste its path), or click one of the apps
  already in your history; **x** removes it. Also in the history popup's right-click menu: **Never keep copies from ...**.
  Copies already kept stay until you delete them.
- **Library: other folders, read only** - **Also show these folders** on the Screenshots page (Add folder..., or **Add
  Pictures\Screenshots** in one click; up to 10). Their pictures and recordings show with your captures, month by month, with a
  small folder badge and an **Other folders** chip to see only them. Open, Copy, Copy for Discord and Show in folder work; Delete,
  Trim and Edit aren't offered (and are refused) - nothing in them is ever changed. An old save folder's `yyyy-MM` folders are
  read too, never deeper. Text search reads only your captures folder.
- Same everything else: every 1.5 setting, key, pipe command, menu id and status.json field is unchanged; 1.5 settings files load
  with scroll back on and empty lists.

## What's new in 1.5

- **Trim: quick cut, without re-encoding** - a **Quick cut - no re-encoding** switch in the Trim / GIF window (MP4 recordings).
  The H.264 pictures and the AAC sound between the key frames are copied straight across - Media Foundation's Source Reader
  hands over the compressed samples (nothing is decoded) and the Sink Writer puts them in a new `.mp4` (nothing is encoded) - so
  it takes a moment even for long recordings and loses nothing. A cut can only start on a key frame (Hallow Capture's
  recordings have one every 2 s), so the part is **snapped outwards** to the key frames around it, and the window **says so
  before you save** ("Quick cut keeps 0:02.0 – 0:06.0 - snapped to the key frames around your part"); the saved message says it
  again. The key frames are read (not decoded) the first time you switch it on. The new file is `... (cut).mp4` next to the
  recording; switching it off is the 1.4 trim (re-encoded, cut to the frame).
- **Save as** in the Trim / GIF window - pick where the part goes and its name (video, quick cut or GIF). **The original is never
  overwritten**: picking the recording itself is refused, and a different file you chose to replace is only replaced once the
  new one is complete (a failed or stopped save leaves it as it was).
- **Recording: pick the sound devices** - under **System sound** and **Microphone** on the Screenshots page, a picker lists your
  speakers / microphones (Windows' own list of active devices, `IMMDeviceEnumerator`); **Windows' default** stays first and is
  what's used until you pick another - so nothing changes unless you do. The choice is remembered by the device's id (its name
  only to tell you which one is missing). A picked device that isn't plugged in when you record is replaced by Windows'
  default and the recording card says so ("USB Podcast Mic isn't connected - used the default microphone"); in the picker it shows
  as "(not plugged in)". The list is read again each time you open it.
- **Scrolling capture: horizontal** - **Scrolling: Down / Right** on the Screenshots page. Right is for wide spreadsheets and
  timelines: it sends sideways scrolling (`WM_MOUSEHWHEEL`, then `WM_HSCROLL` line right, then real sideways wheel input) and
  the stitcher works in **columns** - each view is turned on its side and stitched like a tall page, so a sticky first column is
  kept once, the horizontal scroll bar along the bottom is left out of the matching, and the same 20 000 px limit applies (to the
  width). The card shows a wide capture sideways (the wheel scrolls it). The pipe takes `capture scroll right` / `capture scroll
  down` (plain `capture scroll` follows the setting).
- Same everything else: every 1.4 setting, key, pipe command, menu id and status.json field is unchanged; 1.4 settings files
  load with the default devices and scrolling down.

## What's new in 1.4.2

- Update prompts show the full version number (e.g. v1.4.1).

## What's new in 1.4.1

- Cleaner wording: Hallow's own names on everyday screens; what powers it is under Settings > About.

## What's new in 1.4

- **Editor: highlight box and text label** - the **highlight box** (M) lays a see-through colour over a part so it stands out
  and stays readable (red picked = yellow, like the highlighter); the **text label** (L) is text on a filled, rounded background
  in the colour (the text black or white, whichever reads). Next to crop, arrow, rectangle, highlighter, text, numbered steps,
  blur and pixelate; every mark is one undo step and moves with a crop.
- **Quick actions after a capture** - the card now has **Copy, Save as, Edit, Pin, Copy path**, OCR and Delete. Save as always
  asks where (an unsaved capture starts in your captures folder); **Copy path** puts the file's full path in quotes on the
  clipboard, like Windows' "Copy as path" (an unsaved capture is saved first). The recording card has Copy path too.
- **Longer recordings with a visible Stop** - pick **30 s, 1 min (the default), 5 min or no limit** on the Screenshots page; the
  small bar under the region shows the time against the limit and always has **Stop** (the record key stops it too).
- **Sound in MP4 recordings (off by default)** - **system sound** (what the PC plays: WASAPI loopback on the default speakers)
  and / or the **microphone** (the default one), through Windows' own Core Audio API from .NET with COM interop and encoded to
  AAC by Media Foundation's own encoder in the same Sink Writer as the H.264 - nothing new is installed or downloaded. Windows
  is asked for 48 kHz stereo float; when a device says no, its own format is converted and resampled here. Loopback sends
  nothing while the PC is silent, so each source is padded with silence to keep pace with the video's clock (at most ~0.1 s
  behind) and the two are mixed. A device that's missing or busy is left out and the card says so; GIF never has sound.
- **Trim / GIF** (recording card, library) - a window with the picture at the handle you drag, a two-handle range bar (arrow keys
  nudge, Shift for a second), and **Save video** (the part as a new MP4 with its sound - re-encoded with Media Foundation; a GIF
  recording stays a GIF) or **Save GIF** with **10 / 15 / 20 / 25 fps** and a **width** (the recording's own, 1280, 960, 720, 640 -
  the default - 480, 320) and a **size estimate** before you save (short parts are simply made; longer ones from three 1-second
  samples). New files go next to the recording (`... (trimmed).mp4`, never over an existing file); **replacing the original**
  is a switch, off by default, and sends it to the Recycle Bin. Cancel stops a save and removes the half-made file. MP4s now get
  a key frame every 2 s so jumping into long recordings is quick.
- **Scrolling capture: a clear Stop** - a small bar next to the part being scrolled shows how far it got ("Stitched 8,640 px")
  with a **Stop** button that keeps everything stitched so far (Esc still works). Like the recording bar it never takes focus
  and is never in the picture.
- **Copy for Discord keeps the sound** of a recording when it has to be made smaller (the sound's bitrate is taken off the
  picture's share).
- Nothing is ever uploaded: no new network feature - every file stays on this PC. status.json gains `recordLimit` (seconds,
  0 = no limit) and `recordSound` (settings only); every 1.3 field, key, setting, pipe command and menu id is unchanged, and
  1.3 settings files load with 60 s and no sound.

## What's new in 1.3

- **A cleaner, calmer look matching Hallow Hub 2.28.** The main window has semibold text tabs on top - **Capture**, **Screenshots**,
  **Hotkeys**, **Clipboard** - with the accent underline, and **Library**, a **...** More menu (clipboard history, captures folder,
  updates, crash reports, quit) and **Settings** (look, Hallow family, about) on the right. The Capture page shows every capture as
  a tile with its hotkey (Region is the one filled accent tile); a slim status bar shows today's captures, keys taken by other apps
  and the history count. Every setting is still there, one page each instead of one long scroll.
- Cards without lines (a slightly lighter surface, 10 px corners), small grey section capitals, quiet ghost buttons for secondary
  actions, slim scroll bars everywhere, and no glowing accent frames: the capture and recording cards, the clipboard history popup
  (rows without boxes, a hover fill, the picked row marked with a short accent bar, the pin star shows on hover), the library
  (quiet Pictures / Recordings pills, Open as the one filled button), the editor (ghost tools - the picked tool gets the accent
  icon), the capture overlay's hint and loupe, the recording bar and the notices.
- Narrow windows: the main window folds Library to an icon and tightens the tabs; the library and editor show only icons for their
  quiet buttons, so nothing overlaps at the minimum width.
- Fixed: the clipboard history rows' text followed the system colour (black) in dark mode.
- Same features, keyboard shortcuts, settings, pipe and status.json as 1.2.1. Light and dark both use the theme colours.

## What's new in 1.2

- **Capture library** - a window (tray menu, the main window's **Library** button, `open library` on the pipe) with every capture
  and recording in your save folder (`<root>\yyyy-MM\`), month by month: thumbnails are decoded on a below-normal worker thread
  (WIC scales them while decoding; a recording's first frame comes from Media Foundation's Source Reader) and handed to the window
  when ready, so it never waits on the disk. Pictures / Recordings filters, search by file name, and for the picked item **Open,
  Copy, Copy for Discord, Edit in Hallow Paint, Show in folder, Delete** (Recycle Bin; Del key too).
- **Text search (opt-in, off by default)** - turn it on and the library reads the words in your pictures with Windows' OCR, on
  this PC only, newest first, a few at a time on one lowest-priority thread **only while the library is open** (paused while a
  full-screen game is in front; it stops when you close the library and picks up where it left off next time). The text is
  stored **encrypted with DPAPI** for your Windows account (`%APPDATA%\HallowCapture\library\ocr.bin`, its own entropy, like the
  history) and never leaves the PC; status.json only says whether it's on. Turning it off deletes the file. Search then finds
  pictures by their words too (every word must match; case and accents ignored), from every month, with the matching words shown.
- **Copy for Discord** - on the capture card, the recording card and in the library. Pictures become a **JPG under 10 MB**
  (quality 92 -> 60 first, then smaller in 15 % steps). Recordings that already fit your limit are copied as they are; bigger ones
  are **re-encoded with Media Foundation** (Source Reader -> Sink Writer, H.264) at a bitrate worked out from the limit and the
  length, shrunk when there isn't enough bitrate for the size (never below 360 px high on the first try), and tried again smaller
  if the encoder overshoots; GIF recordings over the limit become an MP4. Your limit is **10 MB** (free), **25 MB** or **50 MB**
  (Nitro Basic) in Settings. The file goes on the clipboard as a file - paste it into the chat. Copies live in
  `%TEMP%\Hallow Capture discord` and are deleted after a day (at the next start or the next copy).
- **Edit in Hallow Paint** - on the capture card (and in the library for PNG / JPG) **only when Hallow Paint is installed**
  (`%LOCALAPPDATA%\Programs\Hallow Paint\HallowPaint.exe`); it just starts Hallow Paint with the file. An unsaved capture is saved
  first. When Hallow Paint isn't there the button simply doesn't show.

## What's new in 1.1

- **Scrolling capture** - pick a window or the part of it that scrolls; Hallow Capture scrolls it down step by step and stitches one
  long picture where the views overlap. Sticky headers / footers (and the title bar) are kept once, the moving scroll bar is
  ignored when matching. It stops at the end of the page, on **Esc**, or at 20 000 px. The card shows the whole long picture
  (scroll the preview); the editor fits it to the width and scrolls. Apps that ignore every kind of synthetic scrolling give the
  visible part with a note saying so (see Honest limits).
- **Short screen recordings to MP4 or GIF** - a region (or a window, or the screen) for up to 60 seconds, **no sound**, with a red
  frame and a small floating **Stop** bar (neither is in the video). **MP4 uses Windows' own Media Foundation** (Sink Writer, the
  H.264 encoder, driven from .NET 4.8 through COM interop) - and falls back to GIF with a note on PCs where Windows has no H.264
  encoder (Windows "N" without the Media Feature Pack). GIF is written by Hallow Capture's own encoder (a palette per frame, only
  the changed part of each frame, real timing). Never records while a full-screen game runs (refuses to start, and stops at once
  if a game comes to the front). The card after it has Play, Show in folder, Copy file and Delete.
- **Per-monitor DPI** for the editor, card, clipboard popup and overlay - sharp and correctly sized on every monitor, also when
  dragged to one with another scale (manifest `PerMonitorV2` embedded with `csc /win32manifest`, `HallowCapture.exe.config` and
  the exe's .NET 4.8 target turn on WPF's per-monitor scaling). The 1.0 limit is gone.
- **Quick redact** - "Hide e-mails / numbers" in the editor: Windows' OCR (on this PC) finds e-mail addresses, phone numbers and
  long digit runs (card, account, order numbers; not dates or times), shows them pixelated as a **preview** - click a box to leave
  it visible - and **Apply** pixelates them for good (one undo step until you save).
- **Clipboard popup polish** - each row shows the **icon of the app it was copied from** (its exe's icon - never anything from the
  app itself) and **when** ("5 min · 14:03", "Yesterday 09:12"); copies that are the same (text ignoring case and spacing, the
  same files or picture) are **one row with a count**; **Ctrl+Enter pastes a picture as a file** (for chats and upload boxes that
  only take files); **Ctrl+1 ... Ctrl+9** paste the first nine rows at once; right-click a row for the same actions.
- **WebP** - offered as a save format only when Windows has a WebP *encoder* (WIC is asked to really encode a tiny picture);
  Windows itself ships only the decoder, so on most PCs the option simply isn't there.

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
  8 s) has **Copy, Save as, Edit, Pin, Copy path, OCR, Delete** (Recycle Bin).
- **Scrolling** - drag over the part that scrolls (or click a window). Scroll steps are sent as `WM_MOUSEWHEEL` to the window under
  the region first, then `WM_VSCROLL` (line down), and only if the page still doesn't move, real wheel input (`SendInput`) with the
  pointer over the region (put back afterwards). The step size adapts so views overlap by about half. A notice says how far it got
  (never part of the picture: it's excluded from captures). 1.4: a small bar next to the region shows the height so far and
  has a **Stop** button (keeps what's stitched); Esc works too.
- **Record** - drag a region, click a window or press Enter for the screen; MP4 (30 fps, H.264, optionally with system sound and /
  or the microphone as AAC - 1.4) or GIF (15 fps) in Settings, for 30 s, 1 min, 5 min or with no limit (1.4).
  Saved as `Recording yyyy-MM-dd HH-mm-ss.mp4` / `.gif` next to your captures. Odd sizes are made even (H.264 needs it) and
  regions over 3840 x 2160 are halved. The pointer is drawn in. If the PC falls behind, frames are skipped (the card says so).
  Press the record key again or Stop to finish. The card has Play, Show in folder, Copy file, Copy path, Delete, **Trim / GIF**
  and Copy for Discord.
- **Editor** - crop, arrow, rectangle, highlight box, highlighter, text, text label, numbered step markers, blur and pixelate, six colours, undo / redo,
  copy, save, save as, pin, and **Hide e-mails / numbers** (quick redact, above; 1.7: your own words too). Keys: C A R M H T L N B P for the tools, Ctrl+Z / Ctrl+Y, Ctrl+C, Ctrl+S.
  Blur and pixelate change the pixels themselves (each block becomes its average; blur pixelates first and then smooths), so the
  saved PNG has no way back. **Save** writes over the capture file, so the hidden parts are gone from disk too.
- **Pin** - an always-on-top borderless picture: drag it, scroll to zoom, Esc or double-click closes, right-click to copy.
- **OCR** - from the card, or "Copy text from a region": Windows' own OCR (`Windows.Media.Ocr` through WinRT, in your Windows
  display language or the installed one you pick - 1.7), on this PC only. The text goes to the clipboard.
- **Colour picker** - click any pixel to copy `#RRGGBB` (or press C in the loupe).

### The save folder and Ransomware protection
The default is `%USERPROFILE%\Hallow Captures` on purpose: Windows' Controlled folder access (Ransomware protection) blocks apps
in Documents, Pictures, Videos, Music and Desktop. If you pick one of those and a save is blocked, Hallow Capture says so and
points at **Hallow Guard's Allow helper** (Guard > Ransomware). It never changes Windows' setting itself.

### Games
Nothing ever steals focus from a full-screen game (detected like Hub and Guard do: `SHQueryUserNotificationState` busy /
Direct3D full screen / presentation). While one is in front, the region and window keys take that monitor quietly instead
(no overlay), no card is shown (a click-through notice only), and OCR, the colour picker and the clipboard popup don't open.
Scrolling capture and recording don't start, a scrolling capture stops, and a recording stops at once (and is saved up to there)
when a full-screen game comes to the front.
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
| Scrolling capture, record a region (the same key stops it) | none (tray menu and window) - give them a key if you like |
| Pick a colour, OCR region, delayed capture | none (tray menu and window) - give them a key if you like |

Windows' Print Screen setting is **read only** (`HKCU\Control Panel\Keyboard\PrintScreenKeyForSnippingEnabled`; not set counts as
on, Windows 11's default). The Hotkeys section explains how to turn it off yourself (Windows Settings > Accessibility > Keyboard)
and has a button that opens that page. Win+Shift+S, Win+V, Alt+PrtSc, any Win+ combination and bare letters are refused, and so is a
Ctrl+Alt+key that types a character on your keyboard layout (AltGr). Keys another app already holds are listed as taken.

## Clipboard history

- Listens with `AddClipboardFormatListener`; keeps text (with RTF / HTML when the source has them), pictures and file lists,
  newest first (pinned favourites on top). Copying the same thing again moves it to the top.
- **Ctrl+Alt+V** opens the popup next to the pointer (Win+V stays Windows'): type to search, arrows / PageUp / PageDown, **Enter**
  puts the item on the clipboard and sends Ctrl+V to the window you were in, **Shift+Enter** pastes as plain text, **Ctrl+Enter**
  pastes a picture as a PNG file, **Ctrl+1 ... 9** paste that row at once, **Ctrl+P** pins, **Delete** removes (every copy in a
  grouped row), **Esc** closes; right-click a row for the same. Pause and Clear all (asks first; pinned items stay) are in the
  popup and the window.
- Rows show the source app's icon (read from its exe; unknown apps get a plain text / picture / file icon), when it was copied,
  and "×3" when the same thing was copied more than once (same text ignoring case and spacing, same files, same picture).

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
- **Never synced, never sent anywhere, never in status.json** (only the count), never in crash reports or notices. The source
  app's name / exe path (for the icon) and the copy count live in the same encrypted index.
- **Paste as file** writes that one picture as a plain PNG to `%TEMP%\Hallow Capture paste` (it has to be a real file for the app
  you paste into); those files are deleted after a day (at the next start) and on uninstall.
- Uninstalling always deletes the history.

## Hallow family

- Single instance (`Local\HallowCapture` mutex; a second start opens the window), `--tray` starts hidden.
- **Pipe** `HallowFamily.Capture.<user>` (this user only, never over the network) and `HallowCapture.exe --cmd "<line>"`
  (exit 0 ok, 1 error, 2 not running):

| Command | Reply |
|---|---|
| `ping` | `ok {"app":"Capture","version":"1.2","look":"dark"}` |
| `status` | `ok <status.json>` |
| `open` / `open history` / `open library` | `ok` (the window / the clipboard popup / the capture library) |
| `capture region\|window\|screen\|all\|scroll [right\|down]\|record [delay <0-30>]` (1.5: `scroll right` / `scroll down`; plain `scroll` follows the setting) | `ok {"mode":"screen","saved":true,"name":"Capture ....png"}` for screen / all, `ok {"mode":"region","started":true}` when the overlay opens on the PC |
| `record` / `record stop` / `record status` | `ok {"started":true}` (opens the region picker), `ok {"saved":true,"name":"Recording ....mp4"}` (waits for the file, name only), `ok {"recording":false}` |
| `pause [on\|off]` | `ok {"paused":true}` |
| `menu` / `invoke <id>` | Hallow Hub's one tray icon, same format as Mixer / Clips (`id`, `label`, `checked`, `enabled`, `"-"` separators). Ids: region, window, screen, delayed, scroll, record, ocr, color, library, history, pause, folder, settings |
| `quit` | `ok`, then exits |

- **status.json** in `%APPDATA%\HallowCapture`: `app, version, updated, running, capturesToday, historyCount, pinnedCount, historyOn,
  paused, hotkeys {action: key}, hotkeysTaken, saveFolder, format, autoCopy, autoSave, maxItems, maxDays, trayHosted, look, recording,
  recordFormat, ocrSearch, discordLimitMb, recordLimit, recordSound, lastCrash` (1.4: `recordLimit` in seconds, 0 = no limit).
  Counts and settings only - no clipboard content, no text read from pictures, no file path except the save folder.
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
- **1.2 for Hub**: a "Capture library" item (`invoke library`) is in the `menu` reply; a Hub card could add it next to `open history`.
- **Hallow Remote** - phone buttons for `capture screen` (replies with the saved file's name) and `capture region` (opens the overlay
  on the PC); `pause on|off` for the history; 1.1: `record stop` (replies with the recording's name) for a recording started on the PC. Remote should never ask for history content - there is no command that returns it.

## Honest limits

- **Library (1.2)**: it lists what's in `<save folder>\yyyy-MM\` (where Hallow Capture saves) and, 1.6, the other folders you add
  (read only) - not sub-folders. A month with many hundreds of captures builds all its tiles at once (thumbnails still come in
  the background). Text search only finds what Windows' OCR can read, and reads big libraries slowly on purpose (only while the
  library is open, one picture at a time); very long scrolling captures are read at OCR's maximum size, so tiny text in them can be
  missed. It was tried with made-up captures and on this PC's OCR language only.
- **OCR language (1.7)**: only English is installed on the PC it was built on, so really reading another language is **not verified
  here** - picking, falling back and reading again were tested with made-up language lists and Windows' English engine.
- **Your own words (1.7)** are only covered when OCR reads them well enough: a misread letter (other than 1 / l / i and 0 / o), small,
  stylised or faint text can hide one from the search. Always look at the picture before you share it.
- **Copy for Discord (1.2)**: the limits are Discord's current ones (10 MB free, 50 MB Nitro Basic, 25 MB for older plans) - if
  Discord changes them, pick the closest. Very long, busy recordings may not fit 10 MB even at 180 px high; then it says so instead
  of making something unwatchable. Re-encoding takes a few seconds to about a minute for 60 s of 1080p. Pictures with transparent
  corners get a white background in the JPG.
- **Edit in Hallow Paint (1.2)** only starts Hallow Paint with the file; saving back is up to Hallow Paint (it's a separate app).

- Per-monitor DPI (1.1) is built and checked (manifest in the exe, WPF's switch on, the process per-monitor aware), but it was only
  tried on this PC's own monitor setup; the card and the "Copied" notice still appear on the main monitor.
- **Scrolling capture** depends on the app: it tries scroll messages first and real wheel input last. Apps that ignore all
  synthetic scrolling (some games, remote-desktop / VM windows, some custom-drawn apps) give the visible part with a note.
  Elevated (admin) windows don't take input from a normal app. Pages that change while scrolling (animations, videos, lazy-loading
  that shifts content, "sticky" bars that appear only after scrolling starts) can stitch badly or stop early ("the views no longer
  overlapped" - everything up to there is kept). Pages made of identical repeating rows can, rarely, stitch at the wrong place.
  It scrolls the window down (or right, 1.5) and, 1.6, back again afterwards by the same scrolling - apps that load more as you
  scroll, or that scroll by a different amount on the way back, can end up a little away from where they were. Long pictures stop at 20 000 px (wide ones at 20 000 px wide).
  **Horizontal (1.5)** depends even more on the app: many apps ignore sideways wheel messages, and some only scroll sideways with
  Shift + wheel (which isn't sent) - then it falls back to real sideways wheel input, which not every app takes either. A sticky
  column on the right edge is kept once at the end, like a footer. The column stitching was tested on made-up pictures only.
- **Recording**: 30 s / 1 min / 5 min / no limit, MP4 at up to 30 fps / GIF at 15 fps; big regions on a busy PC
  skip frames. GIF has 256 colours per frame, so photos and gradients band - use MP4 for those. Exclusive full-screen games are
  never recorded (use Hallow Clips). DRM-protected video shows black, like in any screenshot.
- **Sound (1.4)** records the **default** speakers / microphone at the time the recording starts - or, 1.5, the ones you
  picked; 1.6 follows a new default device or an unplugged one mid-way (moving takes a moment - a few tenths of a second of
  sound can be lost at the switch); with more than two speaker channels only front left / right are kept. It was built and tested with a
  made-up tone through the same mixer, AAC encoder and file (tests never open a real device), so the real-device part (WASAPI
  loopback and microphone) is **not verified on real hardware here** - if a device won't open, the recording carries on
  without it and the card says which. Apps that protect their audio (some DRM players) give silence in loopback.
- **Trim / GIF (1.4)** re-encodes the part (H.264 + AAC, or our GIF encoder), so it takes a few seconds to a minute for long
  parts and the picture isn't bit-for-bit the original. Cuts land on frames (1/30 s for MP4); the trim window's picture for a
  position is the nearest frame. The GIF size is an estimate (within a rough ±40 % on busy content - short parts are exact).
  Recordings made before 1.4 have fewer key frames, so moving around in long ones is slower.
- **Quick cut (1.5)** can only cut at key frames, so it usually keeps a little more than you picked (up to 2 s each side for
  Hallow Capture's own recordings; recordings from other apps may have key frames much further apart - the window shows exactly
  what it keeps). It works on MP4s with H.264 / AAC as Media Foundation reads them; the sound's first few milliseconds can be cut
  to the nearest AAC frame. Tested on MP4s generated by the tests (with and without sound), not on other apps' files.
- **Sound device picker (1.5)**: the list and the device ids come from Windows; the tests use made-up device lists and never
  ask Windows or open a device, so picking a real device is **not verified on real hardware here**.
- **Following devices and the file's comment (1.6)**: the switch was tested with made-up sources that pretend to switch or go away
  (no device is opened), so following a real headset is **not verified on real hardware here**. The comment goes through Windows'
  property system (tested on generated MP4s); a file another app has open may not take it - the card still says it.
- **Frame-exact quick cut (1.6)** re-encodes up to the next key frame, so those pictures (usually under 2 s) are a fresh encode at
  the recording's own settings, not bit-for-bit the original. It only joins when the H.264 settings match, which was tested on
  MP4s generated by the tests; other apps' MP4s fall back to the key-frame cut (said in the window and the message).
- **Other folders (1.6)**: up to 10 folders, 5 000 files each (the newest); only their own files and `yyyy-MM` folders, never
  deeper. Tested on made-up folders.
- **Quick redact** only finds what Windows' OCR can read (small, stylised or low-contrast text may be missed) - check the preview
  and use Blur / Pixelate for anything else. It's tuned for e-mail addresses, phone numbers and 6+ digit numbers; names and
  street addresses are only found when they're in your own list (1.7).
- Window capture uses `PrintWindow`; a few apps (some games, protected video) draw nothing there - then the frozen picture of the
  window's area is used, which includes anything on top of it. WPF windows that are entirely off-screen render nothing.
- Exclusive full-screen games can't be captured by any desktop screenshot tool reliably - use Hallow Clips' Ctrl+Alt+P.
- OCR needs a Windows language with OCR installed (most have it); handwriting and stylised text read poorly.
- WebP is offered only when Windows has a WebP encoder installed (most PCs don't: Windows ships a WebP decoder only).
- Clipboard history reads what apps put on the clipboard as text, RTF, HTML, files or pictures; other formats (e.g. Office's own
  shapes) are kept only as their text or picture form. Delayed-rendered data some apps provide is read once when copied.
- Paste uses SendInput (Ctrl+V) into the window you were in; elevated (admin) windows don't accept input from a normal app.
- Light / dark changes rebuild the main window at once; an editor, pin or library window already open keeps its look until reopened.

## Build and test

```powershell
.\build.ps1          # HallowCapture.exe + HallowCapture.exe.config (also copied into package\)
.\build.ps1 -Tests   # also tests\CaptureTests.exe
tests\CaptureTests.exe
HallowCapture.exe --snap snaps   # dark + light PNGs of every window from made-up data
```

`src\app.manifest` (per-monitor DPI v2, asInvoker) is embedded with `csc /win32manifest`; `src\app.config` becomes
`HallowCapture.exe.config` (WPF's `DoNotScaleForDpiChanges=false`); the exe also carries a `TargetFramework(".NETFramework,Version=v4.8")`
attribute so WPF uses its 4.8 behaviour without the config too. Install.ps1 copies both files.

Tests never touch the real clipboard (an in-memory clipboard stands in), never register a global hotkey
(`HALLOW_CAPTURE_TESTDIR` = test mode: data in that folder, its own pipe and mutex, no tray, no listener, a made-up screen),
never save a picture of the real screen (a made-up desktop and an off-screen test window), never record or scroll anything real
(stitching runs on a made-up page with a sticky header, footer and moving scroll bar; the GIF / MP4 writers on generated frames,
read back with WPF's GIF decoder and Media Foundation's Source Reader; test-mode recordings film the made-up screen), and delete
every file they write. 1.2: the library is tested on generated pictures and videos in the test folder, "Delete" goes to a fake bin
(`<testdir>\recycled`) in test mode - never the real Recycle Bin - and Hallow Paint is never started (a made-up exe path stands in).
1.5: the quick cut runs on MP4s generated in the test folder (checked byte for byte against the recording's key frame, the
recording's checksum unchanged), the device picker on made-up device lists (Windows' list is never read in tests or `--snap`),
and the column stitcher on made-up wide pictures and a made-up page turned on its side.
 1.6: the frame-exact cut on generated MP4s (54 pictures from 3.2 s, the copied part checked against the recording, the fallback
forced by making the two parts look different), device following with made-up sources that switch or go away, the file comment on
generated MP4s, scroll back on the made-up page, the excluded apps on the in-memory clipboard, and other folders on made-up folders
in the test folder (never Pictures\Screenshots itself).
1.7: the language picker on made-up language lists (Windows' own engine only reads pictures drawn by the tests), reading again on a
made-up index, and own words that are all made up, in the test folder (every file there is searched to check none is readable).
1.4: sound is tested with a made-up tone source (`ToneSource`) through the real mixer, AAC encoder and MP4 - no audio device is
ever opened (test-mode recordings with sound use the tone too); trim, GIF export and the estimate run on generated MP4 / GIF files
in the test folder; the trim window, the Stop bars and the cards are built with made-up hosts and never shown.
Icons: `tools\gen-icons.ps1` copies Font Awesome Free path data from the sibling apps' `Icons.g.cs` (nothing downloaded) plus six
hand-drawn tool shapes; `tools\make-icon.ps1` draws `src\hallow.ico`.

Icons: Font Awesome Free 7.3.1 by Fonticons, Inc. - CC BY 4.0 (`FontAwesome-LICENSE.txt`).
