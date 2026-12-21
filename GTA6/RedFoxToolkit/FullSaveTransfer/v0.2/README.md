# RedFox Save Transfer v0.2
**Prototype: PS5 → PC (VODKA-compatible local story-mode save format).** This is not a game mod, an official Rockstar utility, or a retail-console save signer.

## Run on Windows
1. Extract the entire ZIP to a normal folder, e.g. Documents/RedFoxSaveTransfer.
2. Have Python 3.10 or newer including Tkinter (the standard Windows installer at https://www.python.org/downloads/windows/). If needed, in PowerShell run `py -3 -m pip install cryptography` (or `python -m pip install cryptography` if using the python executable).
3. Double-click **START-REDFOX.cmd**.
4. Choose the PS5 Save Garage export **session containing orig and dec** or ZIP of the session. The decrypted story data must already have been obtained in Save Garage; encrypted retail PS5 backups alone are not supported.
5. Select the PC save folder (the data folder, the 7952987A/saves folder, or the exact user/config folder). A ZIP of one PC user/config is also accepted for staging only.
6. Choose a separate existing output folder (such as Documents). Close the game and its launcher before conversion.
7. Click **Convert entire collection**. The program downloads checksum-pinned public engine source; no private files are uploaded. It verifies every source story slot and generates a complete replacement profile, with a START-HERE.txt report.
8. For a live folder selection, click **Apply verified PC collection** only after reading the report and confirming the exact destination. The program refuses if the known game runtime is running or the profile changed since conversion. It moves the original PC provider into a timestamp-independent backup folder under the game's data/RedFoxSaveBackups, outside the saves tree. The new provider is installed by rename on the same filesystem. The output copy remains available. For a ZIP selection, follow the report's manual replacement instructions instead.
9. Start the game offline and **Load Game**, selecting the manual slot you want. Continue may load the original PS5 autosave.

## What changes
- Every source story save, including the autosave if present, comes from the PS5 session. No PC story slot or older version is mixed into the replacement.
- The source slot number, game-header date, title and autosave identity are retained. OS filesystem dates may differ; the game-header dates are preserved.
- PC non-story files (including the Player and settings containers) are copied unchanged. Standalone Kerosene files and other apps are out of scope and not modified.
- If the original ASAV integrity fails but the corresponding decrypted JSAV is readable, the tool reconstructs the PC container from that slot's own decrypted payload. It verifies a full byte-for-byte decode afterward. A rebuilt file is not proof of gameplay validity.
- If a slot is unreadable or missing, conversion stops rather than silently skipping it.

## Roll back
Close game and launcher. Find the automatic backup folder reported by the tool; read RESTORE.txt. Move the converted active config folder somewhere outside the saves tree, and move the backup's original-profile to the exact original config path, renaming it as instructed. Do not merge folders. Keep a separate copy of the backup until satisfied. If interrupted, the original-profile folder (if present) contains the complete previous provider; do not launch until you restore or complete the swap. Back up standalone mods separately if desired.

## Limits
Container and payload round-trip testing has been performed, and the apply/restore process tested against an isolated clone, not a running game. Native Windows GUI and gameplay compatibility still require testing on your PC. This does not implement PC → PS5: retail PS5 transfer requires a compatible encrypt/resign/restore workflow. This does not install trainers, edit clothing, or convert vehicle drivetrains.

## Dependencies
The transfer uses publicly available Save Garage conversion modules from the pinned revision https://github.com/NotHGM/save-garage/tree/ebad89a7f68daa5a670082b6d8c63e228e199aa1 and reads the public key source listed in engine_loader.py as text (never executes it). These third-party dependencies are not bundled. Their source and original licenses govern them. The helper verifies SHA-256 of each downloaded file and fails closed on mismatch. All actual game/save processing remains local.
