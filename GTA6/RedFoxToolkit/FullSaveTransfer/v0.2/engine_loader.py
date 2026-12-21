"""RedFox offline save staging helper. No game/save uploads; no live file writes."""
import argparse
import datetime
import hashlib
import importlib
import os
from pathlib import Path, PurePosixPath
import re
import struct
import sys
import tempfile
import time
import urllib.request
import zipfile

ENGINE_REF="ebad89a7f68daa5a670082b6d8c63e228e199aa1"
ENGINE_FILES={
    "xboxsave.py":"985e462ae9130c47e9d289c036738210275c5f052d1b58fbdc55dad96810c206",
    "platforms.py":"36221f609e81f5225315ff6a44a98f2c195b8746333bbc767609c2b696527e55",
    "vodka.py":"82921f4ac9a109a093104103afde512a4a7d82580cf41c9ce01b17687fbd505a",
    "encsave.py":"da14fc16f8c18d0ac1192e256497b01d5c6b4315813ad8c2d2703359b8a9ff65",
}
KEY_URL="https://raw.githubusercontent.com/alfizari/GTA-6-Save-decrypt/ea3b8f4b83cd50c49c253016258994c5e912d7a9/gta6_save_tool.py"
KEY_SHA="c3d68ab1112b276d2bb91ceab80ad757e29e5216860b111b9e23ed3574605be4"
MANUAL={f"SARC{i:04d}" for i in range(15)}
SLOT_RE=re.compile(r"SARC00(?:0[0-9]|1[0-5])\Z")
def sha(b): return hashlib.sha256(b).hexdigest()
def fetch(url,expected):
    # The only requests made: GET fixed public source code, no local file contents.
    req=urllib.request.Request(url,headers={"User-Agent":"RedFox local converter"})
    with urllib.request.urlopen(req,timeout=45) as f: data=f.read(512*1024+1)
    if len(data)>512*1024 or sha(data)!=expected:
        raise ValueError("Public dependency checksum mismatch. Stopping.")
    return data
def modules(temp,local_engine,local_key):
    d=Path(temp)/"engine";d.mkdir()
    for name,digest in ENGINE_FILES.items():
        b=(Path(local_engine)/name).read_bytes() if local_engine else fetch(
            f"https://raw.githubusercontent.com/NotHGM/save-garage/{ENGINE_REF}/engine/{name}",digest)
        if sha(b)!=digest: raise ValueError("Engine checksum mismatch: "+name)
        (d/name).write_bytes(b)
    sys.path.insert(0,str(d))
    X=importlib.import_module("xboxsave");P=importlib.import_module("platforms")
    V=importlib.import_module("vodka")
    raw=Path(local_key).read_bytes() if local_key else fetch(KEY_URL,KEY_SHA)
    if sha(raw)!=KEY_SHA:raise ValueError("Key-source checksum mismatch")
    # Read the public key file as text; never import/execute it.
    return X,P,V,X.parse_keys(raw)
def safe_zip(z,max_total):
    files={};total=0
    for item in z.infolist():
        if item.is_dir():continue
        name=item.filename;path=PurePosixPath(name)
        if path.is_absolute() or ".." in path.parts or "\\" in name or ":" in name or any(not t for t in name.split("/")):
            raise ValueError("Unsafe archive filename")
        if name.casefold() in files:raise ValueError("Duplicate archive filename")
        if (item.external_attr>>16)&0o170000==0o120000:raise ValueError("Symlink archive entry")
        total+=item.file_size
        if total>max_total:raise ValueError("Archive is unexpectedly large")
        files[name.casefold()]=item
    return list(files.values())
