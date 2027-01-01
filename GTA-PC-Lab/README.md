# GTA PC Lab

[Windows app ↔ Linux VM coordination thread #96](https://github.com/redfoxtrystman/RedFox_Master_Control/issues/96) · [VM handoff](VM-HANDOFF.md)


Windows desktop tools for GTA VI story-mode testing. The manager is intended to work offline on a standalone PC or in a Windows VM. Linux telemetry is optional.

## RedFox ModDesk 0.2 alpha

[Download Windows x64 ZIP](releases/v0.2/RedFox-ModDesk-v0.2-alpha.zip?raw=true) · [Checksums](releases/v0.2/RedFox-ModDesk-v0.2-alpha.zip.sha256) · [Usage and source](ModDesk/)

Extract and open RedFox-ModDesk.exe. The unsigned build passed 14 mock Windows checks and a desktop rendering test. It scans candidate installs, previews local packages and manages new files one runner at a time. Actual game loads and compatibility remain unverified. Existing third-party files are inventory only. Problem reports are local.

## Windows Monitor Alpha 0.1

[Download the original ZIP](releases/v0.1/GTA-Monitor-Windows-Alpha-0.1.zip?raw=true) · [Browse the source](GTA-Monitor/) · [Read test instructions](GTA-Monitor/README.md) · [Check the SHA-256](releases/v0.1/GTA-Monitor-Windows-Alpha-0.1.zip.sha256)

This snapshot contains the monitor source, build scripts, synthetic tests, protocol samples and a catalog importer. Windows compilation and live monitoring remain unverified. Extract the ZIP outside game and save directories. START-TEST.cmd builds locally and runs an isolated test. Service installation is separate and optional.

## Mod manager acceptance checklist

The first usable manager should find runners and their existing mods, explain where each package goes, and let the user approve or undo changes.

- [x] Scan for AmericasLauncher, LARP City and Vodka-Continued without writing to their folders. Allow custom locations.
- [ ] Show version, executable, mod loader, mod folder and existing files for each installation. Flag uncertain paths and shared folders.
- [ ] Inspect dropped archives, dependencies, conflicting files and compatibility by runner version. Let the user select one or more targets.
- [x] Preview each change, require confirmation, back up originals, verify writes and support rollback. Preserve unrelated files.
- [ ] Test installation, disabling, re-enabling and recovery on mock folders, then on approved Windows test profiles.
- [x] Deliver a launchable Windows build and publish its test results and checksum.

## Later milestones

| Version | Goal |
| --- | --- |
| 0.3 | Report a failed mod, review redacted diagnostics, request GPT analysis online or export offline, preview a proposed repair and retest |
| 0.4 | Mod page downloads, updates, dependencies and profiles |
| 0.5 | Separate PS5 and PC saves, backup and conversion workflows with external editors |
| 0.6 | Offline hash catalog with provenance and conflicting names |
| 0.7 | Integrated monitoring, session comparison and optional Linux transport |
| 0.8–1.0 | Advanced editing, performance testing and packaged releases |

[Project handoff and checkpoint rules](AGENTS.md) · [Windows–Linux protocol](GTA-Monitor/protocol/README.md)
