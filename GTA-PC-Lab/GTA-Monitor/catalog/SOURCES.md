# Hash catalog source registry (researched Dec 31 2026)
These are references/import candidates, not embedded game assets or guaranteed completeness.

1. **NotHGM GTA VI Hash Database** — https://github.com/NotHGM/gta6-hash-database
   - Project reports roughly 1.73 million community hash records; `data/community/hashes_0.tsv` through `hashes_f.tsv`; also separate `data/save/`, `data/game/`, and `data/natives/` tables.
   - Repository's own work is MIT; some inputs have separate GPL or no license. Keep the upstream LICENSE and third_party/LICENSES.md and original source fields with any import. Do not assume every third-party record is MIT.
   - Download from the repository yourself, inspect the exact TSV headers; use `--hash-col` and `--name-col` to match.
2. **Save Garage** — https://github.com/NotHGM/save-garage/releases
   - Official upstream release page. Editor, including local save decoding and GarlicSaves workflow; actual version-specific integration remains to be implemented and tested. GPL-3.0 code; do not silently embed it in incompatible distribution.
3. **DurtyFree GTA VI data dumps** — https://github.com/DurtyFree/gta-vi-data-dumps
   - Model/metadata candidate; verify licensing and factual provenance before importing.
4. **Kerosene research database** — https://kerosene.gg/research/database/
   - Public reference with model categories (ped, vehicles, objects, vehicle modifications). Verify available export and terms before importing.
5. **rage.tools** — https://rage.tools/
   - Reference for natives, vehicles, weapons and objects; verify export/terms before use.
6. **GTA VI Explorer** — https://six.mics.dev/developers
   - Documented lookup API, factual lookup only; do not collect proprietary images or 3D assets.
7. **GTA 6 Save to Anything** — https://github.com/Noamb15/gta6-save-to-anything/releases
   - External converter; claims documented runner targets. Actual conversion must be validated on backup saves.

The importer is optional and requires Python 3. Its SQLite catalog is independent of the Windows monitor. All newly imported names are locally **Unconfirmed**, even when upstream labels them confirmed. It records source confidence separately and preserves multiple names per hash. The repository data was not downloaded or populated during this build. No game assets or binary editors bundled.
