#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
d="$(mktemp -d)"
trap 'rm -rf "$d"' EXIT
cxx="${CXX:-g++}"
"$cxx" -std=c++17 -Wall -Wextra -Wpedantic -Werror -I include tests/test_scene.cpp -o "$d/core"
"$cxx" -std=c++17 -Wall -Wextra -Wpedantic -Werror -I include tests/test_native.cpp -o "$d/native"
"$cxx" -std=c++17 -Wall -Wextra -Wpedantic -Werror -I include -c src/addon.cpp -o "$d/addon.o"
"$d/core"
"$d/native"
echo "PASS: addon source compiled with warnings as errors (Linux host, not Windows ASI)."
