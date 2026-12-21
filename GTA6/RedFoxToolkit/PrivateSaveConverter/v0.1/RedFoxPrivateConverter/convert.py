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
def ps5_candidates(path,X):
    candidates=[]
    with zipfile.ZipFile(path) as z:
        names={i.filename for i in safe_zip(z,2*1024**3)}
        for n in sorted(names):
            if not n.endswith("/chives.dat"):continue
            p=PurePosixPath(n);dirname=p.parent.name
            if dirname=="sdimg_sce_sdmemory":slot="SARC0015";name="memory.dat"
            elif dirname.startswith("sdimg_SAVEDATA") and SLOT_RE.fullmatch(dirname[14:]):
                slot=dirname[14:];name=slot
            else:continue
            payload=str(p.parent/name)
            if payload not in names:continue
            if z.getinfo(n).file_size>64*1024**2 or z.getinfo(payload).file_size>64*1024**2:continue
            try:
                raw=X.unwrap_slayer(z.read(n));h=X.parse_header(raw)
                X.check_story_header(h,len(raw))
                if h.version==X.PS5 and h.slot==slot:
                    candidates.append((h.time,slot,h.title,n,payload))
            except Exception:continue
    if not candidates:raise ValueError("No decrypted Save Garage story slots found")
    return sorted(candidates,reverse=True)
def unpack_pc(path,root):
    sr=root/"7952987A"/"saves";sr.mkdir(parents=True)
    with zipfile.ZipFile(path) as z:
        members=safe_zip(z,512*1024**2)
        for item in members:
            p=PurePosixPath(item.filename)
            # Accept the archived user-folder layout or a full title backup.
            parts=p.parts
            if "saves" in parts:parts=parts[parts.index("saves")+1:]
            if len(parts)!=5 or not re.fullmatch(r"v[0-9]+",parts[3]) or parts[4] not in ("manifest","blobs") and not parts[4].isdigit():
                continue
            target=sr.joinpath(*parts);target.parent.mkdir(parents=True,exist_ok=True)
            with target.open("xb") as f:f.write(z.read(item))
    if not any(sr.rglob("manifest")):raise ValueError("No PC versioned save folders found")
    return sr
def snapshot(root):
    return {p.relative_to(root).as_posix():sha(p.read_bytes()) for p in root.rglob("*") if p.is_file()}
def choose(rows,label,requested,auto):
    if requested:
        match=[r for r in rows if r[1]==requested]
        if len(match)!=1:raise ValueError("Requested "+label+" is missing or ambiguous")
        return match[0]
    if auto:return rows[0]
    print("\n"+label+":")
    for i,row in enumerate(rows,1):
        print(f"{i}. {row[1]} | {row[2]} | {datetime.datetime.fromtimestamp(row[0]).isoformat(sep=' ',timespec='seconds')}")
    ans=input("Choose a number (Enter for newest): ").strip()
    idx=int(ans or "1")-1
    if not 0<=idx<len(rows):raise ValueError("Invalid selection")
    return rows[idx]
def prompt_path(msg):
    return Path(input(msg+" (drag ZIP into window or paste full path): ").strip().strip('"').strip("'"))
def run(a):
    try:
        import cryptography
    except ImportError:raise RuntimeError("Python package cryptography is missing. Install it using py -3 -m pip install cryptography, then retry.")
    ps5=Path(a.ps5) if a.ps5 else prompt_path("PS5 Save Garage ZIP")
    pc=Path(a.pc) if a.pc else prompt_path("PC save ZIP")
    if not ps5.is_file() or not pc.is_file():raise ValueError("One or both input files do not exist")
    if not a.engine_dir or not a.key_file:
        print("Will download checksum-pinned PUBLIC Save Garage engine files and key-source text from GitHub.")
        print("No saves, account details, or files are uploaded. The script does not modify the game.")
        if not a.yes and input("Proceed with these downloads? [y/N]: ").strip().lower()!="y":return
    with tempfile.TemporaryDirectory(prefix="RedFoxSave-") as temp:
        X,P,V,keys=modules(temp,a.engine_dir,a.key_file)
        root=Path(temp)/"pc-copy";sr=unpack_pc(pc,root);before=snapshot(sr)
        candidates=ps5_candidates(ps5,X)
        source_rec=choose(candidates,"PS5 source",a.source,a.yes)
        with zipfile.ZipFile(ps5) as z:
            raw=X.unwrap_slayer(z.read(source_rec[3]));jsav=z.read(source_rec[4])
        # Strict: refuse a damaged/mismatched source; never use unverified ciphertext.
        decoded,sh=X.decode(raw,keys)
        if decoded!=jsav:raise ValueError("PS5 original container and decrypted save disagree; choose a different slot")
        rows=V.list_saves(root)
        provider_rows=[]
        for r in rows["saves"]:
            if r["slot"] not in MANUAL or not r["supported"]:continue
            try:
                old,h,v=V.read_slot(root,r["provider"],r["slot"])
                provider_rows.append((h.time,r["slot"],h.title,r))
            except X.XboxSaveError:continue
        if not provider_rows:raise ValueError("No valid existing PC manual story slots")
        target=choose(sorted(provider_rows,key=lambda r:r[0],reverse=True),"PC manual destination",a.destination,a.yes)
        row=target[3];slot=row["slot"]
        old,oh,v=V.read_slot(root,row["provider"],slot);X.decode(old,keys)
        asav=P.make_asav(jsav,keys,slot,container=raw,original=decoded)
        h=X.parse_header(asav);head=bytearray(asav[:X.HDR])
        title=sh.title.removeprefix("(Autosave) ")
        head[X.OFF_TITLE:X.OFF_SLOT]=title.encode("utf-16-le")[:254].ljust(X.OFF_SLOT-X.OFF_TITLE,b"\0")
        newest=max([r[0] for r in provider_rows]+[int(time.time()),sh.time+1])
        struct.pack_into("<Q",head,X.OFF_TIME,newest+1)
        asav=X._seal(head,asav[X.HDR:h.end-X.TAG],keys)
        back,h=X.decode(asav,keys)
        if back!=jsav or (h.slot,h.version,h.autosave)!=(slot,X.XBOX,0):
            raise ValueError("Round-trip source comparison failed")
        # Sole writes are to an isolated temporary copy of the uploaded PC archive.
        res=V.write_slot(root,row["provider"],slot,asav,Path(temp)/"backups",is_running=False)
        got,gh,version=V.read_slot(root,row["provider"],slot)
        if got!=asav or X.decode(got,keys)[0]!=jsav:raise ValueError("New slot verification failed")
        after=snapshot(sr)
        if any(after.get(k)!=digest for k,digest in before.items()):raise ValueError("An original file changed")
        added=sorted(set(after)-set(before))
        expected=(PurePosixPath(row["provider"])/P.container_folder(slot)/("v%d"%res["version"])).as_posix()+"/"
        if len(added)!=4 or any(not x.startswith(expected) for x in added):raise ValueError("Unexpected new files")
        stamp=datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
        output=Path(a.output) if a.output else pc.parent/f"RedFox-Converted-PC-Save-{stamp}.zip"
        note=f"""REDFOX PRIVATE SAVE TRANSFER
Source: {sh.slot}, {sh.title}, {datetime.datetime.fromtimestamp(sh.time).isoformat(sep=' ',timespec='seconds')}
Destination: {slot} (manual), new v{res['version']}, previous v{res['previous']}.
Title: {h.title}. Source payload verified byte-for-byte.

Close game and launcher. Back up the FULL PC save directory and Kerosene folder.
Extract ZIP to a new temporary folder. Find the matching existing PC slot.
Only copy the new v{res['version']} folder into the existing slot container:
{expected}
STOP if the current PC slot version is not v{res['previous']}, or if the new version already exists.
Do not replace profile, settings, old versions, or the PC autosave.
Start the game and manually load {h.title}. Keep backup until testing succeeds.
On failure, exit and restore the original backup. In-game compatibility is not tested.
"""
        with output.open("xb") as f:
            with zipfile.ZipFile(f,"w",compression=zipfile.ZIP_DEFLATED) as z:
                for name in added:z.write(sr/name,name)
                z.writestr("START-HERE.txt",note)
        with zipfile.ZipFile(output) as z:
            if z.testzip() is not None:raise ValueError("Output ZIP integrity failed")
        print("\nVERIFIED: original PC data unchanged; PS5 payload reproduced exactly.")
        print("Created:",output)
        print("Extract and read START-HERE.txt before copying the new version.")
def main():
    p=argparse.ArgumentParser(description=__doc__)
    for opt in ("ps5","pc","source","destination","output","engine-dir","key-file"):p.add_argument("--"+opt)
    p.add_argument("--yes",action="store_true",help="Choose newest if not specified; allow pinned public dependency downloads.")
    a=p.parse_args()
    try:run(a)
    except Exception as e:
        print("STOP:",e,file=sys.stderr);return 1
    return 0
if __name__=="__main__":raise SystemExit(main())
