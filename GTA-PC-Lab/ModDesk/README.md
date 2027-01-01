# RedFox ModDesk 0.2 alpha

Extract the ZIP to a local folder outside the game. Open RedFox-ModDesk.exe as the same normal Windows user who installed the runners. No installer, administrator rights, internet, Linux component or monitor service required. This is an unsigned Windows x64 .NET Framework build. If a security product blocks it, stop and review the source or build locally.

1. Check the runner dropdown. The automatic scan looks in folders matching launcher and runner names in Local/Roaming AppData, Local Programs and Program Files. It is limited to 4,000 directories and seven levels, skipping links and selected large folders. Use Add folder to remember a custom installation root. Scan locations lets you forget custom roots.
2. AmericasLauncher is listed for reference only. Select the actual runner and check its executable and target. The scanner uses filenames and Windows file versions. Unknown builds and renamed binaries may need manual investigation. Larp bin layouts use the parent's mods folder by default. Existing alternatives appear in the second dropdown. Choose mods folder can point at an existing custom mods folder. No writes to Z: or UNC targets in this alpha.
3. Review the mod author's requirements and source. Drag one ZIP, DLL or ASI onto the window. Supported packages have a top-level DLL or ASI, optionally inside a single mods wrapper. Only supported companion files are accepted. Manual placement, dependency and compatibility checks are still necessary. This app does not assess plugin safety. The hashes check file integrity only.
4. Close the game and runner. Check every destination in the preview. Cancel leaves the package uninstalled. Install listed files copies new files after approval. Existing files and unusual layouts are refused. Repeat per runner. A shared target can affect multiple installs.
5. Select a PC Lab package for Verify files, Disable or Enable. Disable removes matching deployed copies after confirmation and retains a local backup. Enable restores them. Changed files block the operation. Existing third-party files are inventory only. Pending review means a previous operation was interrupted or incomplete. Inspect files manually before proceeding. Empty directories may remain.
6. Report problem shows a local diagnostic summary to copy and review. Remove private names before sharing. No automatic transmission, online installation, GPT diagnosis, save editing or live monitoring in this version.

Custom roots and managed package backups are held under %LOCALAPPDATA%\RedFox-PC-Lab\ModDesk. Keep this folder to preserve rollback. To retire the app, first disable managed packages you want removed.

## Verification

Build.ps1 compiles from source using Windows Framework64 csc and runs 14 mock checks plus a hidden dashboard smoke test. Tests create synthetic test-* folders in the source directory. The reference build passed on Windows. Real runner detection, mod compatibility and game loading remain unverified.

Folder references for manual comparison: [ViceHook launcher docs](https://github.com/0x000NULL/vicehook/blob/main/docs/wiki/launchers.md) and [ViceX documentation](https://github.com/DracoZs/ViceX). These examples do not guarantee support for every mod or build.
