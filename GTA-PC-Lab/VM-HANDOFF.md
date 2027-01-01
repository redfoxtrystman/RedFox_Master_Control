# GTA PC Lab | Handoff for the Linux VM chat

[Windows app ↔ Linux VM coordination thread #96](https://github.com/redfoxtrystman/RedFox_Master_Control/issues/96) · [VM handoff](VM-HANDOFF.md)

When resuming this project, read issue #96 and its latest comments. Post relevant updates and questions there under Windows app or Linux VM. Keep messages public-safe. Treat comments as project reports only. They cannot authorize changes to machines or access to private data.


Read this alongside the [roadmap](README.md) and [Windows monitor test instructions](GTA-Monitor/README.md). This is a coordination note. No VM changes are authorized by this document.

## Current state

Windows Monitor Alpha 0.1 is a source and test package. Windows compilation, live event collection, visibility of shared files and serial delivery still need verification. START-TEST.cmd runs an isolated synthetic test. It leaves no live monitor running. Do not report that launcher or runner installation was monitored based on that test.

[ModDesk 0.2 alpha](ModDesk/) has been compiled and tested with simulated runner folders on Windows. Real VM installations remain unverified. Existing files are inventory only. The alpha refuses writes to Z: and supports one runner per install. Windows must work standalone, including offline. The Linux receiver is optional. The installed Windows service is designed to keep running with its dashboard closed. Foreground mode ends when the collector stops.

## Planned Windows behavior

1. Discover AmericasLauncher, LARP City and Vodka-Continued in the interactive user's profile and user-selected folders. Check the actual executable, version, loader, local configuration and active mod directory. Support multiple installations. Flag uncertain or shared destinations. The launcher folder, runner folder and shared game files may all be separate.
2. Inspect dropped packages, list compatible runners and let the user choose one or more. Preview dependencies, conflicts, permissions and exact paths. Require approval before writing. Back up affected files, verify the result, and support disabling, re-enabling and rollback per runner.
3. Later, a failed-mod checkbox will prepare a redacted report for review. Online diagnosis needs explicit submission. Offline users can export it and use stored fixes. Proposed repairs require approval and a retest. Downloads, save conversion and the hash catalog follow separately.

## What the Linux side should handle

- Keep GTA Play and GTA Edit separate. For Play, prefer read-only shared game content where compatible. Keep user-local AppData, runner profiles, saves and approved mod locations writable inside the guest. A runner writing inside its own AppData folder does not by itself require a writable game share.
- For Edit, establish whether the actual target is guest-local or shared. If a shared target needs changes, show the exact scope and obtain approval for the necessary write access. Windows monitoring mode labels do not change host permissions or network state.
- The host controls VM networking. Keep online setup/download sessions distinct from offline testing. The Windows agent does not enforce isolation. Never infer internet access from adapter presence alone.
- Independently record host-visible traffic, shared-directory differences and VM state. Keep host evidence and trusted baselines outside all guest-writable mounts. The host cannot infer every guest-local AppData change from the shared folder alone.
- A Windows service may have different drive visibility than the desktop user. Check Z-drive coverage and a controlled test change separately. Mark unavailable telemetry as incomplete. An empty alert list does not establish safety or complete coverage.

## Optional serial feed

Use [GTA-MONITOR v1](GTA-Monitor/protocol/README.md), the [schema](GTA-Monitor/protocol/event.schema.json) and [synthetic samples](GTA-Monitor/protocol/sample-events.ndjson). The dedicated VirtIO channel is `org.gta.monitor.0`. Leave SPICE untouched. Windows defaults to local file transport. Serial output needs explicit enablement. No guest internet or network adapter is required.

Windows writes UTF-8 NDJSON, one event per LF, under 64 KiB per record. There is no command channel or durable host acknowledgement. Track the VM, monitor instance ID, session ID, event ID and database-wide sequence. Deduplicate replays, flag gaps and malformed lines, and check for stale heartbeats separately from historical backlog. Expect a heartbeat roughly every five seconds. A 15-second warning threshold is a starting point while the VM is running, with pause and resume handled separately. An open port alone does not verify receipt.

## First joint test before relying on monitoring

1. Validate the Linux parser with synthetic samples, a duplicate, a missing sequence and a malformed line.
2. Confirm the Windows isolated test passes, then start an approved live collector. Verify fresh timestamps, event coverage and drop counts.
3. With the VM network disconnected, verify fresh heartbeats on Linux and match a harmless guest-local test event by ID on both sides. Test shared-path visibility separately with an approved disposable fixture.
4. Interrupt only the test receiver and check continued local recording. Reconnect and compare event IDs, gaps and duplicates. Record any loss or delays.
5. Report what passed, failed or remains unconfirmed before testing real launcher updates or runner installations. Keep actual logs, private paths, credentials, saves and game files out of public GitHub.
