# GTA PC Lab — Windows Monitor alpha 0.1
**Scope:** Windows monitoring component only. This is an offline-first source/test build, not a finished, Windows-tested installer or the full GTA mod/save editor. It does not install Save Garage or other third-party programs.

## First test (no installation)
1. Extract this ZIP into a writable folder within the Windows 11 VM or standalone Windows PC. Keep it **outside the game installation and save folders**.
2. Double-click `START-TEST.cmd`. It invokes the bundled build script using the Windows x64 .NET Framework compiler. It then runs an isolated synthetic self-test in a new `test-output/selftest-…` directory. It does not start the live telemetry engine, install a service, modify game files, or use the internet.
3. If the build returns an error, **stop** and send the console output to the developer. This source was generated on Linux; the Windows compiler and real VM telemetry have NOT been tested here.
4. On success, open PowerShell in the extracted folder and run:
   `.\bin\GTA-Monitor.exe --dashboard --data "FULL PATH TO THE SELFTEST FOLDER"`
   The self-test dashboard may report a stale/ended session: expected.
5. Optional live dry run: choose a separate data folder, for example `.\LocalTelemetry`; run `.\bin\GTA-Monitor.exe --init-config --data ".\LocalTelemetry"`, review config.json, then `.\bin\GTA-Monitor.exe --foreground --data ".\LocalTelemetry"`. Ctrl+C stops the foreground collector. Use another PowerShell window to open dashboard with that same `--data` argument. No service installed.

## Actual service installation — only after the isolated test succeeds
Run elevated Windows PowerShell and invoke the supplied script:
`PowerShell.exe -NoProfile -ExecutionPolicy Bypass -File ".\scripts\Install-Service.ps1"`
Type INSTALL at the explicit prompt. This creates a LocalSystem Windows service, sets restrictive ACLs on monitoring data, and starts it. No firewall, audit policy, antivirus, Sysmon, driver or game modification. The service stays running when the dashboard closes.

For the Linux VM only, add `-EnableVirtIO` after the script path once the host channel is configured. Otherwise default is standalone local file transport. The primary local store and logging work in **both** modes. Network or internet disconnection does not stop monitoring; the app does not automatically probe the internet.

Installation paths: Program Files/GTA-Monitor and ProgramData/GTA-Monitor. Use elevated PowerShell to run the dashboard (protected telemetry data); `OPEN-DASHBOARD.cmd` uses current privileges. The service cannot necessarily access drive letters established in a user's interactive login; check coverage for Z:\.

To uninstall, run elevated PowerShell:
`PowerShell.exe -NoProfile -ExecutionPolicy Bypass -File ".\scripts\Uninstall-Service.ps1"`
Type UNINSTALL. It unregisters the service only, leaves all evidence/configuration intact, and never touches game files.

## Operation
- `config.json` has mode, runner, runnerVersion, launcherVersion, enabledMods, installedHooks, executableHashes, notes/outcome, processNames, watchRoots, gameRoots, sessionRequest, transport and performance intervals. Edit intentionally; a new unique sessionRequest value starts a separate session. Change transport then restart the service explicitly. No remote commands.
- Status and timeline are read-only. Events may be missing where permissions, audit policy, Sysmon configuration or driver visibility are unavailable. No-detection never means safe. An alert is evidence for review, not a malware verdict.
- Monitor stores events.sqlite and rotating 16 MiB NDJSON segments. Standalone transport mirrors to transport.ndjson. Serial delivery cursor is local-write confirmation, not host durable ACK. Local evidence is not trusted against guest compromise; Linux host receiver must independently store evidence and monitor heartbeat.
- Data volume grows; old logs are not silently deleted. Review disk usage; export and archive manually. Do not leave the alpha unattended indefinitely. Collection can be rate-limited and dropped counts are reported.

## Integrity (explicit, game closed)
Run in PowerShell from extracted package:
```
.\bin\GTA-Monitor.exe --baseline --root "Z:\Game" --output "C:\Users\Public\Game-SHA256-new.txt" --game-closed
.\bin\GTA-Monitor.exe --compare "C:\Users\Public\Game-SHA256.txt" --root "Z:\Game" --output "C:\Users\Public\Comparison.csv" --game-closed
```
Use exact verified game path, not an assumption. For absolute Linux paths in sha256sum baseline add `--strip-prefix "/actual/linux/game/root"`. The scanner refuses reparse points, never overwrites baselines/reports, records unreadable files and distinguishes missing-unverified when scan errors exist. It does not continuously hash the game. Approved changes are not automatically incorporated; keep separate trusted baselines and reports manually in this alpha.

Export events using `--export "C:\some-new-file.ndjson" --format ndjson --data "C:\ProgramData\GTA-Monitor"` (also json, csv, text). Always select a new output file.

## Telemetry status
Implemented in source (Windows runtime verification pending):
- Windows Event Log subscription for Sysmon, Security/WFP, Defender, System, Task Scheduler and application errors; WMI process fallback when Sysmon unavailable.
- Process creation/termination, PID/parent and GUID where supplied or locally correlated, targeted executable hashing, certificate subject where available (not trust verification).
- Network allowed/blocked/listener events, IP/port/protocol/DNS with relevant audit/Sysmon settings. Successful encrypted traffic is not safe by default.
- Targeted filesystem metadata watchers, no contents, no password/token/cookie collection; sensitive credential-store paths redacted; watcher events cannot attribute a process.
- Selected registry fingerprint changes, service/task/persistence events, optional Sysmon DLL/driver/remote-thread/tampering and cross-process indicators; Defender alerts.
- CPU and process memory/I/O samples; process I/O is not necessarily disk-only.
- SQLite, NDJSON, queue, drop reporting, heartbeat, local-file/VirtIO transport, offline mode, explicit integrity operation, dashboard filtering.
- Separate optional local hash-catalog importer (Python 3), source registry, protocol schema and sample messages.

Not yet implemented or proven:
- Reliable VirtIO runtime delivery and host receipt ACK; driver/port verification needed in actual VM.
- Full validation of Authenticode trust, complete privilege changes, ETW direct provider, comprehensive WFP/audit coverage, UDP durations/bytes, GPU/VRAM/temperature/FPS, frame times, per-process network bytes, live connection table, comprehensive sensitive **read** auditing, complete persistence and separate approved-mod baselines, mass-write/ransomware detection, all process-tree relationship edges and automatic session idle detection. Existing policies determine logging completeness.
- Automated Save Garage/6Mods/converter operation, complete mod/save control, AI integration, live game object hash extraction, fully populated hash catalog, polished all-in-one manager. These are separate development phases. No game memory access or injection is performed.

## Dependencies
Windows 11 x64; .NET Framework 4.8 (Windows inbox compiler), Windows system winsqlite3.dll, WMI, Event Log. Sysmon optional and not installed or configured automatically. VirtIO serial driver/independent host channel optional. Python 3 required only for the optional hash catalog importer and protocol validation script (not Windows monitor).
