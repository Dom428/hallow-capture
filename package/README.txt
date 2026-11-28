HALLOW CAPTURE - screenshots and a private clipboard history for Windows 11

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

HOTKEYS (change them in Hallow Capture > Hotkeys)
  Capture a region      Ctrl+PrtSc        (just PrtSc when Windows' "Use the Print screen key to open screen capture" is off)
  Capture a window      Ctrl+Shift+PrtSc
  Capture the screen    Ctrl+Alt+PrtSc
  Clipboard history     Ctrl+Alt+V
  Colour picker, OCR and delayed capture have no key until you give them one (they're in the tray menu and the window).
  Win+Shift+S and Win+V stay Windows' own. To use PrtSc on its own: Windows Settings > Accessibility > Keyboard >
  turn off "Use the Print screen key to open screen capture" (Hallow Capture never changes that for you).

SCREENSHOTS
- Region: the screen freezes, drag over any part (across monitors too). The loupe shows the pixels under the pointer,
  their position and colour; C copies the colour; arrows move one pixel; click (without dragging) takes the window under it.
- Window: click a window - it's captured on its own, without its shadow and with Windows 11's rounded corners.
- Screen / all screens, and a delayed capture (3, 5 or 10 seconds) for menus and tooltips.
- After a capture: copied to the clipboard and saved (both on by default) to %USERPROFILE%\Hallow Captures\<year-month>.
  A card shows bottom-right: Copy, Save, Edit, Pin, OCR (copy the text in it), Delete (Recycle Bin).
- Editor: crop, arrow, rectangle, highlighter, text, numbered steps, blur and pixelate (permanent in the saved picture),
  undo / redo. Save replaces the capture file, so hidden parts are gone from it too.
- Pin: the picture stays on top - drag it, scroll to zoom, Esc closes.
- Games: no overlay or card ever opens over a full-screen game (it would take focus). A region or window key takes that screen
  quietly instead. In exclusive full screen Windows may give a black picture - Hallow Clips' Ctrl+Alt+P works inside games.

CLIPBOARD HISTORY (Ctrl+Alt+V)
- Text (with its formatting), pictures and files, newest first. Type to search, arrows to move, Enter pastes into the window
  you were in, Shift+Enter pastes plain text, Ctrl+P pins, Delete removes. Clear all asks first (pinned items stay).
- Private: encrypted for your Windows account (DPAPI), never synced, never sent anywhere. Copies from password managers
  (Hallow Keys, Hallow Authenticator, NordPass, KeePass, Bitwarden, 1Password and more) and anything an app marks private
  are never kept. Pause it any time. Things that look like passwords or one-time codes are forgotten after a minute.
- Up to 200 items for 30 days by default (Settings).

SAVING TO DOCUMENTS OR PICTURES?
Windows' Ransomware protection (Controlled folder access) blocks apps there. If a save is blocked, Hallow Capture says so -
Hallow Guard's Allow helper (Ransomware page) can allow it, or keep the default folder.

UNINSTALL
Windows Settings > Apps > Hallow Capture > Uninstall. Your clipboard history is deleted; your captures folder stays.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.
