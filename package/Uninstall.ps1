# Hallow Capture uninstaller (run from Windows Settings > Apps, or directly).
# Your clipboard history is always deleted (it's encrypted for you, but nobody should find it lying around).
# Your captures folder (%USERPROFILE%\Hallow Captures, or the one you picked) is never touched.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Capture'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Capture?`n`nYour clipboard history is deleted. Your captures folder stays.`n`nKeep your settings (hotkeys, save folder, your own words to hide - still encrypted) in case you reinstall?", 'Uninstall Hallow Capture', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
Get-Process HallowCapture -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 600
$data = Join-Path $env:APPDATA 'HallowCapture'
Remove-Item (Join-Path $data 'history') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([IO.Path]::GetTempPath()) 'Hallow Capture paste') -Recurse -Force -ErrorAction SilentlyContinue   # "paste as file" pictures
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'HallowCapture' -ErrorAction SilentlyContinue
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Capture.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowCapture' -Recurse -ErrorAction SilentlyContinue
if ($keep -eq 'No') { Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue }
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Capture is uninstalled. Your captures folder was left as it is.', 'Hallow Capture') | Out-Null
