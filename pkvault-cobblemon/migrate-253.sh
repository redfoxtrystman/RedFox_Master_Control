#!/usr/bin/env bash
set -euo pipefail
root="$(pwd)"
audit="$root/migration-audit"
mkdir -p "$audit"
repo="$root/pkvault-src"
base=df6e4b0edfb62b5a4b4f852217a6176738fbb97b
test "$(git -C "$repo" rev-parse HEAD)" = "$base"
git -C "$repo" config user.name 'Glaziola migration audit'
git -C "$repo" config user.email 'migration@example.invalid'
git -C "$repo" add -A
git -C "$repo" diff --cached --stat > "$audit/legacy-change-stat.txt"
git -C "$repo" diff --cached --binary > "$audit/legacy-fork.patch"
git -C "$repo" commit -m 'Reconstructed Alpha53n legacy modifications'
git -C "$repo" fetch --no-tags origin refs/tags/v2.5.3:refs/tags/v2.5.3
git -C "$repo" rev-parse v2.5.3 > "$audit/upstream-253-sha.txt"
git -C "$repo" log --oneline -1 > "$audit/legacy-reconstruction.txt"
git -C "$repo" diff --stat "$base" v2.5.3 > "$audit/upstream-change-stat.txt"
if git -C "$repo" merge --no-commit --no-ff v2.5.3 > "$audit/merge-log.txt" 2>&1; then
  touch "$audit/merge-clean"
else
  python3 "$root/pkvault-cobblemon/resolve-reviewed.py" "$repo"
  git -C "$repo" diff --name-only --diff-filter=U > "$audit/conflicts.txt"
  if [ ! -s "$audit/conflicts.txt" ]; then touch "$audit/merge-clean"; fi
fi
git -C "$repo" status --short > "$audit/status.txt"
if [ -f "$audit/conflicts.txt" ]; then echo "Unmerged paths:"; cat "$audit/conflicts.txt"; fi
cat "$audit/merge-log.txt"
git -C "$repo" ls-files -u > "$audit/conflict-stages.txt"
git -C "$repo" diff --cc > "$audit/conflicts.diff"
# Preserve exact custom PKHeX changes separately, do not overwrite 2.5.3's DLL.
git -C "$root/pkhex-src" add -A
git -C "$root/pkhex-src" diff --cached --binary > "$audit/legacy-pkhex.patch"
# Audit the matching PKHeX upstream release, keeping original custom patch history.
pkhex="$root/pkhex-src"
git -C "$pkhex" config user.name 'Glaziola migration audit'
git -C "$pkhex" config user.email 'migration@example.invalid'
git -C "$pkhex" commit -m 'Reconstructed legacy PKHeX changes'
git -C "$pkhex" fetch --no-tags origin refs/tags/26.10.18:refs/tags/26.10.18
test "$(git -C "$pkhex" rev-parse 26.10.18)" = bfe89c74a3f5265805e364b79bc04ad38ebbc5ea
if git -C "$pkhex" merge --no-commit --no-ff 26.10.18 > "$audit/pkhex-merge-log.txt" 2>&1; then
  touch "$audit/pkhex-merge-clean"
else
  git -C "$pkhex" diff --name-only --diff-filter=U > "$audit/pkhex-conflicts.txt"
  cat "$audit/pkhex-conflicts.txt"
fi
tar -C "$root" -czf "$audit/pkhex-merge-candidate.tar.gz" pkhex-src
# Preserve the candidate, including unmerged stages, for manual continuation.
tar -C "$root" -czf "$audit/merge-candidate.tar.gz" pkvault-src
