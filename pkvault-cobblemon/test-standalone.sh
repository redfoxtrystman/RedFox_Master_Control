#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
out=$(mktemp -d)
trap 'rm -rf "$out" desktop/.test-build' EXIT
javac --release 21 -d "$out" bridge/src/main/java/dev/glaziola/pkvault/bridge/*.java bridge/src/test/java/dev/glaziola/pkvault/bridge/*.java
java -cp "$out" dev.glaziola.pkvault.bridge.SnapshotEndpointTest
java -cp "$out" dev.glaziola.pkvault.bridge.TransferJournalTest
java -cp "$out" dev.glaziola.pkvault.bridge.VaultCustodyTest
java -cp "$out" dev.glaziola.pkvault.bridge.PcReceiptTest
java -cp "$out" dev.glaziola.pkvault.bridge.TransferQueueTest
java -cp "$out" dev.glaziola.pkvault.bridge.NativeIconExchangeTest
(cd desktop && tsc --strict --target ES2022 --module commonjs --outDir .test-build frontend/src/pokedex/cobblemon/registry-snapshot.ts && node tests/group-cobblemon-dex.test.cjs && node tests/registry-snapshot.test.cjs)
