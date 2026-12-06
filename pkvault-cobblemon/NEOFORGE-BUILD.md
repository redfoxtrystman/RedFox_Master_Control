# PKVault Cobblemon Bridge — NeoForge source
Target: Minecraft 1.21.1, NeoForge 21.1.268, Cobblemon 1.8.4, Java JDK 21. Gradle wrapper 8.14.3.

Extract the whole archive, preserving the bridge/src and bridge/neoforge directories. On Windows PowerShell, run:
```powershell
cd bridge\neoforge
.\gradlew.bat clean build
```
The JAR will be in bridge/neoforge/build/libs/. Gradle downloads dependencies on first build; internet access required. Install the resulting bridge mod in a disposable All the Mons test profile with its existing Cobblemon dependencies.

Run Minecraft, open a local single-player world, and execute /pkvault link. Enter the displayed port and token in PKVault's Cobblemon Pokédex. Default is read-only. Native icon capture is experimental; JVM argument -Dpkvault.nativeIcons=true enables it. Do not enable experimentalTransfers on valuable worlds: the current adapter is only for stock NBT storage and Windows durability is not validated. Server links, universal jar and external addon data adapters are unfinished. Compilation is not in-game validation.

The archive contains both loader source trees because NeoForge's Gradle build references the shared bridge/src directory. The NeoForge build excludes Fabric-specific classes. No third-party game binaries are bundled.
