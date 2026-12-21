#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
d="$(mktemp -d)"
trap 'rm -rf "$d"' EXIT
cxx="${CXX:-g++}"
"$cxx" -std=c++17 -Wall -Wextra -Wpedantic -Werror -I include tests/test_tracker.cpp -o "$d/core"
"$cxx" -std=c++17 -Wall -Wextra -Wpedantic -Werror -I include tests/test_addon.cpp -o "$d/integration"
mkdir "$d/state"
"$d/core" "$d/state"
"$d/integration" "$d/state"
