# RedFox Slot Repair v0.1

Experimental repair for an existing PC save collection where multiple story slots are unreadable or cannot be overwritten. This is not a cross-platform converter. It retains one known-good manual story slot, backs up the complete original PC configuration folder with SHA-256 verification, and quarantines the remaining story folders (including the autosave). No file payload is edited. Player/settings and separate mod files are preserved.

## Run
Close the game and launcher. Make an independent backup outside the containment environment before proceeding. Open PowerShell in the extracted tool folder:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Repair-RedFoxSaveSlots.ps1 -PreviewOnly
```
Paste your PC save user or config path when requested. Inspect the actual slot title/date output. The default keep slot is SARC0000; choose a different **confirmed working** manual slot with `-KeepSlot SARC0001`, etc. Preview never writes files.

When the keep slot is correct, run the same command without `-PreviewOnly`. Type the exact requested confirmation. The command's execution-policy setting is for that PowerShell process only. The script has no network activity. You can read it first in a text editor. Use `-BackupRoot "D:\MyBackups"` for an external backup location if wanted.

The full backup is under Documents/RedFoxSaveBackups by default. The quarantined story directories are in data/RedFoxSaveBackups (outside the game's saves tree). Read RESTORE.txt in the full backup for recovery. Do not merge folders during restoration. If you use virtualized/contained game storage, ensure an independent backup is accessible outside containment.

Test by loading the retained save offline, creating one manual save in a free slot, closing the game, restarting and loading it. Then test further slots. This cannot guarantee the game will recreate every slot: the player profile or game implementation could be the limiting factor. If slots still fail, preserve the backup and collect an updated PC profile ZIP, rather than deleting or blindly modifying Player.

This tool is a prototype; Windows PowerShell runtime and game testing are still required.
