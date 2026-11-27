"""Register legacy inventory HMs missing from held-item-derived static data.
Native IDs verified against pinned PKHeX ItemStorage2 and ItemStorage3RS.
Run after the RedFox compatibility overlays; does not modify save files.
"""
import gzip
import json
from pathlib import Path
import sys

def register(data):
    items = data["items"]
    for version, base, count in [(40, 242, 7), (3, 338, 8)]:
        groups = [g for g in items["versionItems"] if version in g["versions"]]
        if len(groups) != 1:
            raise RuntimeError(f"Unexpected item map for version {version}")
        mapping = groups[0]["comboItems"]
        for number in range(1, count + 1):
            native, key = str(base + number), f"hm{number:02}"
            if mapping.get(native, key) != key:
                raise RuntimeError(f"Conflicting native ID {native}")
            if any(v == key and k != native for k, v in mapping.items()):
                raise RuntimeError(f"Ambiguous HM mapping {key}")
            mapping[native] = key
    hm = items["items"]["hm01"]
    if hm["sprite"] != "sprites/items/hm-normal.png":
        raise RuntimeError("Unexpected HM sprite")
    items["items"].setdefault("hm08", {
        **hm, "id": "hm08",
        "name": hm["name"][:-1] + ("８" if hm["name"].endswith("１") else "8")
    })
    for n in range(1, 9):
        key = f"hm{n:02}"
        if items["items"][key]["sprite"] != hm["sprite"]:
            raise RuntimeError(f"Unexpected sprite for {key}")
    return data

if __name__ == "__main__":
    root = Path(sys.argv[1]) / "PKVault.Core/static-data/generated/api-data"
    paths = sorted(root.glob("StaticOthers_*.json.gz"))
    if len(paths) != 7:
        raise RuntimeError(f"Expected seven localized static resources, found {len(paths)}")
    for path in paths:
        data = register(json.loads(gzip.decompress(path.read_bytes())))
        raw = json.dumps(data, ensure_ascii=True, separators=(",", ":")).encode()
        path.write_bytes(gzip.compress(raw, compresslevel=9, mtime=0))
        assert json.loads(gzip.decompress(path.read_bytes())) == data
        print(f"{path.name}: registered 15 native legacy HM IDs")
