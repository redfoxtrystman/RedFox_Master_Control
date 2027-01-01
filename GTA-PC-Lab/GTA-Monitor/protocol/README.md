# GTA-MONITOR v1 wire contract
- UTF-8, no BOM, one JSON event per LF-delimited line; record < 64 KiB including delimiter.
- Dedicated Windows device `\\.\Global\org.gta.monitor.0`; libvirt target name `org.gta.monitor.0`. No TCP, no SPICE dependency, no internet required.
- The Windows guest only writes. No remote shell, commands or incoming instructions are accepted.
- Sequences are persistent and global to the local database, not per session. `details.monitor_instance_id` is a stable UUID for that database. The Linux host should identify VM plus instance UUID; a new database starts a new stream.
- Persist Windows event ID with a uniqueness constraint. Deduplicate by `event_id`; warn on gaps and reordering. A previously unseen smaller sequence is a late arrival, not necessarily a reset. Detect missing heartbeats independently (e.g. 15 seconds after last receive, taking VM pause into account).
- The local SQLite transaction finishes before transmission. Windows stores the last successfully written serial sequence and retries when open/write fails. **A successful serial write is not a durable host ACK.** On a partial write, the next connection may replay an event; receiver discards malformed frames and deduplicates.
- Linux should persist received events in host-owned evidence storage; do not share write/delete permissions with Windows. Host evidence is independent, not an assurance the guest is uncompromised.
- Null means unavailable; details keys are category-specific and extensible. Heartbeat transmits coverage, queue, sequence and drop counts. Source timestamps may be non-monotonic due to asynchronous Windows telemetry; sequence determines local persistence order.
- Event samples are synthetic, not observations; reserved documentation IP 192.0.2.10.
