# RedFox Toolkit v0.2

## Architecture
- Separate Kerosene tracker and capture addon IDs. The tracker persists last-known points, never permanent entity identities. Vehicle reader uses public ViceHook and validates entity/model before saving. Snapshot has null kit/preset, complete:false; conflicting slot mapping is not guessed.
- Desktop Python/Tkinter program connects only to fixed loopback. It depends on Save Garage for conversion, encryption and verified slot replacement, not a custom save-format implementation. RedFox does not upload anything or handle PSN credentials. Save Garage may use its own configured services to obtain a decrypted original PS5 save.
- Explicit selected existing readable manual destination, backup attestation, confirmation and state recheck before requesting upstream writer. No reset of profile, settings or autosave. Timeout means uncertain outcome; inspect upstream before retrying.
- Vehicle staging uses a fresh INI copy and adds a partial entry to a free slot. Original untouched.

## Public references
- [Kerosene saved vehicle implementation](https://github.com/ACDevkit/Kerosene/blob/main/src/vehsaved.cpp): its capture function accepts a vehicle; saveInto uses the player's current vehicle. Its own Kerosene data folder contains vehicles_saved.ini, with model, kit, preset, filled/empty slot data and fitted parts. RedFox cannot yet read every field.
- [Kerosene public addon header](https://github.com/ACDevkit/Kerosene/blob/main/include/kerosene_addon.h) (MIT license included).
- [ViceHook SDK](https://github.com/ACDevkit/Kerosene/tree/main/sdk/vicehook).
- [Save Garage local API](https://github.com/NotHGM/save-garage/blob/main/docs/API.md): /api/state, /api/platform/export, /api/platform/download, /api/vodka/status, /api/vodka/write. Experimental port writer backs up and verifies new slot version before success.
- [Save Garage releases](https://github.com/NotHGM/save-garage/releases): direct PS5-to-VODKA support in 1.66.0.
- [Save Garage issue 322](https://github.com/NotHGM/save-garage/issues/322): outfit preset records; not proof of sleepwear mapping.

## Next steps
1. Test both addons individually on the real Windows game build in disposable offline save; compare external capture against Kerosene occupied-vehicle capture.
2. Verify stable WAiNK target callback; retrieve modkit/preset/empty slot fields from supported API, not guessed memory offsets.
3. Map outfit preset fields with controlled before/after saves; identify scripted vs free-roam clothes changes.
4. Research true drivetrain and propulsion fields and persistence; do not misrepresent cosmetic wheels or speed/torque as AWD/EV.
5. Test direct slot migration against backed-up readable PC profile; verify unrelated slots and Kerosene data remain untouched. Bulk migration only with separate explicit approval.
6. Investigate supported console save transfers. Stock PS5 cannot load Windows ASIs.

## Validation
C++ tracker core and mocked addon integration: pass.
C++ vehicle snapshot tests and Linux addon source compile: pass.
Python bridge mock tests: pass.
Windows MSVC linkage, rendered Tkinter interface, actual Save Garage server and game: not tested.
