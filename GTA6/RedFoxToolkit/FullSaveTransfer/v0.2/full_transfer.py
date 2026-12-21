"""Full PS5 collection -> PC, with isolated verification and optional backed-up swap."""
import datetime as dt
import hashlib
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import struct
import tempfile
import zipfile
from engine_loader import modules, safe_zip, sha

STORY=re.compile(r"SARC00(?:0[0-9]|1[0-5])\Z",re.I)
STORY_FOLDER=re.compile(r"(SARC00(?:0[0-9]|1[0-5]))(?:~[0-9a-f]{16})?\Z",re.I)
ALL={f"SARC{i:04d}" for i in range(16)}
def slot_of_folder(name):
    if name=="sdimg_sce_sdmemory":return "SARC0015"
    if name.startswith("sdimg_SAVEDATA") and STORY.fullmatch(name[14:]):
        return name[14:].upper()
    return None
def plain(path):
    return not path.is_symlink() and not (hasattr(path,"is_junction") and path.is_junction())
def inventory(root):
    out={}
    for base,dirs,files in os.walk(root,followlinks=False):
        for n in dirs+files:
            p=Path(base)/n
            if not plain(p):raise ValueError("Linked or junction path refused: "+str(p))
        for n in files:
            p=Path(base)/n
            if not p.is_file():raise ValueError("Nonregular file refused")
            with p.open("rb") as f:
                digest=hashlib.sha256()
                while (b:=f.read(1024*1024)):digest.update(b)
            out[p.relative_to(root).as_posix()]=digest.hexdigest()
    return out
def ps5_source(path):
    """Map slot -> (ASAV wrapper, decrypted JSAV). Require complete evidence of slot set."""
    result={};expected=set()
    if path.is_dir():
        if (path/"dec").is_dir():
            session=path;dec=path/"dec"
        elif path.name=="dec":
            session=path.parent;dec=path
        else:raise ValueError("Choose the Save Garage dated session folder or its dec folder.")
        for f in dec.iterdir():
            slot=slot_of_folder(f.name)
            if not slot:continue
            if not f.is_dir() or not plain(f):raise ValueError("Invalid PS5 slot folder")
            payload=f/("memory.dat" if slot=="SARC0015" else slot);wrapper=f/"chives.dat"
            for p in (payload,wrapper):
                if not p.is_file() or not plain(p) or p.stat().st_size>64*1024**2:raise ValueError("Missing/unreadable PS5 file in "+slot)
            result[slot]=(wrapper.read_bytes(),payload.read_bytes())
        if (session/"orig").is_dir():
            expected={slot_of_folder(f.name) for f in (session/"orig").iterdir() if f.is_file()}-{None}
    elif path.is_file() and zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as z:
            members=safe_zip(z,2*1024**3);names={m.filename for m in members}
            for m in members:
                p=PurePosixPath(m.filename)
                if len(p.parts)>=2 and p.parent.name=="orig":
                    slot=slot_of_folder(p.name)
                    if slot:expected.add(slot)
                if p.name!="chives.dat" or len(p.parts)<3 or p.parent.parent.name!="dec":continue
                slot=slot_of_folder(p.parent.name)
                if not slot:continue
                if slot in result:raise ValueError("More than one PS5 session in ZIP")
                name="memory.dat" if slot=="SARC0015" else slot;payload=str(p.parent/name)
                if payload not in names:raise ValueError("Decrypted data missing: "+slot)
                if m.file_size>64*1024**2 or z.getinfo(payload).file_size>64*1024**2:raise ValueError("PS5 slot too large")
                result[slot]=(z.read(m),z.read(payload))
    else:raise ValueError("Select a PS5 session folder or ZIP")
    if expected:
        if set(result)!=expected:raise ValueError("Not every original PS5 story slot has decrypted data; no partial transfer.")
    elif set(result)!=ALL:
        raise ValueError("Cannot prove this is a complete collection. Select the full session folder with its orig and dec folders.")
    if not result or not set(result)&(ALL-{"SARC0015"}):raise ValueError("No manual story saves")
    return result
def pc_provider(path,temp,V):
    """Locate exactly one PC provider. ZIPs are strictly copied to a temporary root."""
    if path.is_dir():
        root=V.data_root(path.absolute())
        if root is None:raise ValueError("Choose the actual PC data, 7952987A, saves, user, or config folder.")
        choices=[p for p in V.providers(root) if path.resolve()==root.resolve() or path.resolve() in p.resolve().parents or path.resolve()==p.resolve()]
        if not choices:choices=V.providers(root) if path.resolve()==root.resolve() else []
        if len(choices)!=1:raise ValueError("Choose the exact PC user or configuration folder (one profile only).")
        provider=choices[0]
        if not plain(provider):raise ValueError("PC profile is a linked directory")
        return root,provider,True
    if not path.is_file() or not zipfile.is_zipfile(path):raise ValueError("Choose PC profile folder or ZIP")
    root=Path(temp)/"pc-input";sr=root/"7952987A"/"saves";sr.mkdir(parents=True)
    with zipfile.ZipFile(path) as z:
        for item in safe_zip(z,1024**3):
            parts=PurePosixPath(item.filename).parts
            if "saves" in parts:parts=parts[parts.index("saves")+1:]
            if len(parts)<3:raise ValueError("ZIP must contain the PC user/config folder structure; unexpected file.")
            dst=sr.joinpath(*parts);dst.parent.mkdir(parents=True,exist_ok=True)
            with dst.open("xb") as f:f.write(z.read(item))
    choices=V.providers(root)
    if len(choices)!=1:raise ValueError("PC ZIP needs exactly one profile.")
    return root,choices[0],False
def old_story_dirs(provider,P):
    story=set()
    for p in provider.iterdir():
        m=STORY_FOLDER.fullmatch(p.name)
        if m:
            slot=m[1].upper()
            if not p.is_dir() or not plain(p):raise ValueError("Invalid PC story directory: "+p.name)
            story.add(p.name)
        elif p.name.upper().startswith("SARC"):raise ValueError("Unknown PC story-folder name: "+p.name)
    return story
def verify_convert(slot,source,X,keys):
    wrapper,jsav=source;raw=X.unwrap_slayer(wrapper)
    h=X.parse_header(raw);X.check_story_header(h,len(raw))
    if h.version!=X.PS5 or h.slot!=slot:raise ValueError("PS5 slot/header mismatch: "+slot)
    X.check_jsav(jsav)
    # A modified/decrypted PS5 file can be structurally valid even when its old
    # encrypted container is stale. Repack ONLY this slot's own decrypted source.
    try:
        original,_=X.decode(raw,keys)
        if original==jsav:
            out=X.convert(raw,keys,X.XBOX,expect=jsav);method="original verified"
        else:
            out=X.encode(jsav,raw[:X.HDR],keys,X.XBOX);method="repacked decrypted data (container differed)"
    except X.XboxSaveError as e:
        if e.code not in ("xbox_bad_tag","xbox_bad_padding","xbox_size_mismatch","xbox_bad_jsav"):raise
        out=X.encode(jsav,raw[:X.HDR],keys,X.XBOX);method="repacked decrypted data (original integrity failed)"
    back,nh=X.decode(out,keys)
    if back!=jsav or nh.slot!=slot or nh.version!=X.XBOX or nh.time!=h.time or nh.title!=h.title or nh.autosave!=h.autosave:
        raise ValueError("Conversion round-trip mismatch: "+slot)
    return out,h,method
def prepare(ps5,pc,output,progress=print,local_engine=None,local_key=None):
    ps5=Path(ps5).expanduser().resolve();pc=Path(pc).expanduser().resolve();output=Path(output).expanduser().resolve()
    if not output.is_dir():raise ValueError("Choose an existing output folder")
    if pc.is_dir() and (output==pc or pc in output.parents):raise ValueError("Choose an output folder outside the selected live save folder")
    with tempfile.TemporaryDirectory(prefix="RedFoxTransfer-") as temp:
        progress("Loading checksum-verified public conversion engine…")
        X,P,V,keys=modules(temp,local_engine,local_key)
        source=ps5_source(ps5)
        root,provider,live=pc_provider(pc,temp,V)
        if live and (output==root or root in output.parents):
            raise ValueError("Choose output outside the game's data folder.")
        original=inventory(provider);story=old_story_dirs(provider,P)
        relative=PurePosixPath(V.provider_rel(root,provider))
        staging=Path(temp)/"candidate";target=staging/"7952987A"/"saves"/relative
        target.mkdir(parents=True)
        # Do not copy ANY old PC story slots. Preserve only non-story profile data.
        for f in provider.iterdir():
            if f.name in story:continue
            if f.is_dir():shutil.copytree(f,target/f.name)
            else:shutil.copy2(f,target/f.name)
        retained={k:v for k,v in original.items() if k.split("/")[0] not in story}
        results=[]
        for index,slot in enumerate(sorted(source),1):
            progress(f"Converting {slot} ({index}/{len(source)})…")
            out,h,method=verify_convert(slot,source[slot],X,keys)
            cdir=target/P.container_folder(slot)
            # Preserve monotonic version number from prior folder, but not the old PC data.
            old=provider/cdir.name
            previous=max((int(p.name[1:]) for p in old.iterdir() if re.fullmatch(r"v[0-9]+",p.name)),default=0) if old.is_dir() else 0
            version=cdir/f"v{previous+1}";version.mkdir(parents=True)
            fs=P.slot_files(out)
            fs["blobs"]=struct.pack("<I",2)
            for name,data in fs.items():(version/name).write_bytes(data)
            raw2,h2,v=V.read_slot(staging,str(relative),slot)
            if raw2!=out or X.decode(raw2,keys)[0]!=source[slot][1]:raise ValueError("PC readback failed: "+slot)
            results.append((slot,dt.datetime.fromtimestamp(h.time).isoformat(sep=" ",timespec="seconds"),h.title,method))
        checked=inventory(target)
        if any(checked.get(k)!=v for k,v in retained.items()):raise ValueError("PC non-story data changed")
        if set(V.list_saves(staging)["damaged"]) or {r["slot"] for r in V.list_saves(staging)["saves"]}!=set(source):raise ValueError("Incomplete collection readback")
        if inventory(provider)!=original:raise ValueError("Original PC save changed during conversion; start again with game closed")
        stamp=dt.datetime.now().strftime("%Y%m%d-%H%M%S")
        dest=output/f"RedFox-Full-PC-Save-{stamp}"
        dest.mkdir()
        actual=dest/relative
        actual.parent.mkdir(parents=True,exist_ok=True);shutil.copytree(target,actual)
        if inventory(actual)!=checked:raise ValueError("Output copy verification failed")
        report="REDFOX FULL PS5 → PC COLLECTION\n\nAll story slots in this output are from the selected PS5 session. No old PC story data was carried over. Non-story PC profile files are unchanged.\n\n"+"\n".join(" | ".join(r) for r in results)+"\n\nLoad a manual save rather than Continue if you do not want the most recent autosave. ASAV game timestamps remain unchanged. Repacked files were reconstructed from their own decrypted JSAV, then decoded and checked exactly; they may still have gameplay issues. Test in offline story mode.\n\nThe user/config folder inside this output is the complete replacement. Do not merge it into the old provider. If applying manually, close the game and launcher, back up the ENTIRE original PC save and Kerosene folders outside the save tree, then replace the exact config folder. Restore the original folder if it fails.\n"
        (dest/"START-HERE.txt").write_text(report,encoding="utf-8")
        result={"output":dest,"candidate":actual,"original":provider if live else None,"root":root if live else None,"baseline":original,"candidate_hashes":checked,"slots":len(results),"repacked":sum("repacked" in r[3] for r in results),"rows":results}
        progress(f"Verified {len(results)} PS5 story slots; {result['repacked']} re-encoded from decrypted data. PC original unchanged.")
        return result
def apply_live(result,progress=print,running_check=None):
    """Explicitly authorized transaction. Backup original provider outside saves; swap by rename.
    The GUI must separately confirm game closed, the exact path and the backup consequence."""
    provider=result["original"];root=result["root"];candidate=result["candidate"]
    if provider is None or root is None:raise ValueError("ZIP input cannot be installed automatically. Choose the live PC folder.")
    if running_check is None:
        import vodka
        running_check=vodka.running
    if running_check() is not False:raise ValueError("Game is running or running state cannot be determined. Close game and launcher.")
    if inventory(provider)!=result["baseline"]:raise ValueError("PC profile changed since conversion. Re-run conversion.")
    if inventory(candidate)!=result["candidate_hashes"]:raise ValueError("Converted files changed since verification.")
    backup_root=root/"RedFoxSaveBackups"
    if backup_root.exists() and (not backup_root.is_dir() or not plain(backup_root)):raise ValueError("Backup destination is not a plain folder")
    backup_root.mkdir(exist_ok=True)
    work=Path(tempfile.mkdtemp(prefix="transfer-",dir=backup_root))
    new=work/"new-profile";backup=work/"original-profile"
    shutil.copytree(candidate,new)
    if inventory(new)!=result["candidate_hashes"]:raise ValueError("Staging copy verification failed")
    if os.stat(provider.parent).st_dev!=os.stat(work).st_dev:raise ValueError("Backup and save folders are on different volumes")
    if running_check() is not False or inventory(provider)!=result["baseline"]:raise ValueError("PC profile changed or game restarted. No swap.")
    (work/"RESTORE.txt").write_text("Close game + launcher. Move the new active profile out of the saves tree; move original-profile back to this exact path:\n"+str(provider)+"\n",encoding="utf-8")
    progress("Swapping the verified full collection and keeping original profile backup…")
    os.rename(provider,backup)
    try:
        os.rename(new,provider)
        if inventory(provider)!=result["candidate_hashes"]:raise ValueError("Post-install validation failed")
    except BaseException:
        if provider.exists():os.rename(provider,work/"failed-new-profile")
        os.rename(backup,provider)
        raise
    if inventory(backup)!=result["baseline"]:raise RuntimeError("Backup mismatch; preserve both folders and stop.")
    progress("Installed and verified. Original PC profile backup: "+str(backup))
    return backup
