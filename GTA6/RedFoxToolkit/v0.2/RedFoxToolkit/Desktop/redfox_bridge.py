"""RedFox Toolkit 0.2. Local Save Garage API and vehicle capture staging.
No direct changes to live game files; no external network requests."""
import io
import json
import re
import urllib.error
import urllib.parse
import urllib.request
import zipfile
from pathlib import Path, PurePosixPath
import os
import datetime

MAX_DOWNLOAD = 256 * 1024 * 1024
MANUAL_SLOTS = tuple(f"SARC{i:04d}" for i in range(15))
HEX32 = re.compile(r"[0-9a-fA-F]{1,8}\Z")
HEX64 = re.compile(r"[0-9a-fA-F]{16}\Z")
ID = re.compile(r"[0-9a-f]{24}\Z")
SAVE_FILE = re.compile(r"sdimg_SAVEDATASARC00(?:0[0-9]|1[0-4])\Z", re.I)

class BridgeError(Exception):
    pass

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        raise BridgeError("Unexpected redirect. Only the local Save Garage server is allowed.")

class SaveGarage:
    def __init__(self, port=7283, token=""):
        port = int(port)
        if not 1 <= port <= 65535:
            raise BridgeError("Invalid local port.")
        self.root = f"http://127.0.0.1:{port}"
        if token and not re.fullmatch(r"[A-Za-z0-9_-]{32,128}", token):
            raise BridgeError("Invalid local desktop API token.")
        self.token = token
        self.opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())

    def request(self, route, body=None, raw=False):
        if not route.startswith("/api/") or route.startswith("//"):
            raise BridgeError("Invalid local API route.")
        payload = None if body is None else json.dumps(body).encode("utf-8")
        headers={"Content-Type":"application/json","Accept":"application/octet-stream" if raw else "application/json"}
        if self.token:
            headers["X-SaveGarage-Token"] = self.token
        req = urllib.request.Request(self.root + route, data=payload,
            headers=headers,
            method="POST" if body is not None else "GET")
        try:
            with self.opener.open(req, timeout=90) as resp:
                data = resp.read(MAX_DOWNLOAD + 1)
        except urllib.error.HTTPError as e:
            # Only display the structured error code; avoid echoing account paths or other user data.
            try:
                code = json.loads(e.read(8192)).get("error", f"HTTP {e.code}")
            except Exception:
                code = f"HTTP {e.code}"
            raise BridgeError(f"Save Garage refused the request: {code}") from None
        except urllib.error.URLError:
            raise BridgeError("Save Garage isn't responding on the selected local port.") from None
        if len(data) > MAX_DOWNLOAD:
            raise BridgeError("Response is unexpectedly large.")
        if raw:
            return data
        try:
            ans = json.loads(data)
        except (ValueError, UnicodeError):
            raise BridgeError("Unexpected API response. Is Save Garage running?") from None
        if not isinstance(ans, dict):
            raise BridgeError("Invalid Save Garage response.")
        return ans

    def state(self):
        return self.request("/api/state")

    @staticmethod
    def sources(state):
        """Select manual, already decrypted slots only. No autosaves or guessed source."""
        if (state.get("job") or {}).get("status") == "running":
            raise BridgeError("Wait until the current Save Garage job finishes.")
        selection = state.get("selectionId")
        if state.get("localEdit"):
            if not isinstance(selection,str) or not ID.fullmatch(selection):
                raise BridgeError("Open a supported manual save in Save Garage first.")
        elif not state.get("hasSession") or not isinstance(selection,str) or not ID.fullmatch(selection):
            raise BridgeError("Open a decrypted manual save or PS5 download in Save Garage first.")
        out = []
        for row in state.get("slots") or []:
            if not isinstance(row,dict) or row.get("decrypt") or not row.get("size"):
                continue
            f = row.get("file","")
            # Manual save name in PS5 download; localEdit may be a decrypted SARC file or wrapper.
            if state.get("localEdit") and (state.get("platform") or {}).get("slot") == "SARC0015":
                continue
            if not isinstance(f,str) or not (SAVE_FILE.fullmatch(f) or
                    (state.get("localEdit") and ((state.get("platform") or {}).get("slot") in MANUAL_SLOTS or re.fullmatch(r"SARC00(?:0[0-9]|1[0-4])",f,re.I)))):
                continue
            out.append({"file":f, "label":str(row.get("subtitle") or "Manual save"),
                        "date":str(row.get("editedAt") or row.get("savedAt") or "date unknown"),
                        "size":row.get("size"),"selection":state.get("selectionId"),
                        "draft":state.get("draftSession"),"local":bool(state.get("localEdit")),
                        "version":state.get("version"),"modified":bool(row.get("modified"))})
        if not out:
            raise BridgeError("No decrypted manual saves in the current session. Open one in Save Garage first.")
        return out

    def destinations(self):
        status = self.request("/api/vodka/status")
        if status.get("supported") is not True or status.get("running") is not False:
            raise BridgeError("Close the game. Save Garage must confirm it is not running and supports this PC port.")
        if not status.get("keys"):
            raise BridgeError("Complete the key setup in Save Garage first.")
        out = []
        for folder in status.get("folders") or []:
            for row in folder.get("saves") or []:
                if (row.get("slot") in MANUAL_SLOTS and row.get("supported") is True
                    and folder.get("path") and row.get("provider") and row.get("version") is not None):
                    out.append({"root":folder["path"],"provider":row["provider"],"slot":row["slot"],
                                "version":row["version"],"title":row.get("title"),"time":row.get("time"),
                                "folder":row.get("folder")})
        if not out:
            raise BridgeError("No readable existing PC story slot. In Save Garage choose VODKA on this PC and locate the real data folder first.")
        return out

    def replace_story(self, source, destination, confirmed_backup=False):
        # Only replace one known, readable existing story slot through the upstream API.
        # Never delete other slots, modify profiles, or touch Kerosene.
        if not confirmed_backup:
            raise BridgeError("Back up the complete PC save and Kerosene data folders first.")
        if source not in self.sources(self.state()):
            raise BridgeError("Source changed. Refresh and select again.")
        if destination not in self.destinations():
            raise BridgeError("Destination changed. Refresh and select again.")
        req = {k:destination[k] for k in ("root","provider","slot")}
        req["selectionId" if source["local"] else "file"] = source["selection"] if source["local"] else source["file"]
        result = self.request("/api/vodka/write",req)
        if (result.get("verified") is not True or any(result.get(k)!=destination[k] for k in ("root","provider","slot"))):
            raise BridgeError("The replacement could not be verified. Inspect Save Garage before retrying.")
        return result

    def export(self, source, slot, target, output_dir):
        if slot not in MANUAL_SLOTS:
            raise BridgeError("Choose a manual destination slot; autosave is deliberately excluded.")
        # Prevent exporting the wrong save if user changed tabs/selection while this wizard was open.
        actual = self.sources(self.state())
        if source not in actual:
            raise BridgeError("The Save Garage selection changed. Refresh and choose your source again.")
        target_modes = {"pcport":"folder","victory":"folder","whiplash":"folder","xbox":"blobs"}
        if target not in target_modes:
            raise BridgeError("Unsupported target.")
        req = {"target":target,"mode":target_modes[target],"slot":slot,"base":"none"}
        req["selectionId" if source["local"] else "file"] = source["selection"] if source["local"] else source["file"]
        result = self.request("/api/platform/export",req)
        export_id = result.get("id","")
        if not isinstance(export_id,str) or not ID.fullmatch(export_id):
            raise BridgeError("Save Garage did not return a valid export ID.")
        if result.get("slot") != slot or result.get("target") != target:
            raise BridgeError("Export summary did not match the selected destination.")
        data = self.request("/api/platform/download?" + urllib.parse.urlencode({"id":export_id}),raw=True)
        validate_zip(data)
        name = f"RedFox-{target}-{slot}-{datetime.datetime.now():%Y%m%d-%H%M%S}.zip"
        return new_file(Path(output_dir), name, data), result.get("summary",{})

def validate_zip(data):
    try:
        with zipfile.ZipFile(io.BytesIO(data)) as z:
            names = set()
            total = 0
            for item in z.infolist():
                name = item.filename.replace("\\","/")
                if name.startswith("/") or re.match(r"^[A-Za-z]:",name) or ".." in PurePosixPath(name).parts:
                    raise BridgeError("Unsafe archive entry.")
                key = name.casefold()
                if key in names:
                    raise BridgeError("Duplicate archive entry.")
                names.add(key)
                total += item.file_size
                if total > MAX_DOWNLOAD * 4:
                    raise BridgeError("Unpacked archive is unexpectedly large.")
            if not names or z.testzip() is not None:
                raise BridgeError("The export archive failed its integrity check.")
    except (zipfile.BadZipFile, RuntimeError, OSError):
        raise BridgeError("The download is not a valid export ZIP.") from None

def new_file(folder, name, data):
    folder = Path(folder)
    if not folder.is_dir():
        raise BridgeError("Choose an existing staging/output directory.")
    # Exclusive create: no overwrites, even when run twice.
    p = folder / name
    n = 1
    while True:
        try:
            with p.open("xb") as f:
                try:
                    f.write(data)
                    f.flush()
                    os.fsync(f.fileno())
                except Exception:
                    f.close()
                    p.unlink(missing_ok=True)
                    raise
            return p
        except FileExistsError:
            p = folder / f"{Path(name).stem}-{n}{Path(name).suffix}"
            n += 1

def read_capture(path):
    p = Path(path)
    if p.stat().st_size > 512 * 1024:
        raise BridgeError("Capture file is too large.")
    c = json.loads(p.read_text(encoding="utf-8"))
    if not isinstance(c,dict) or c.get("schema") != "redfox.vehicle.capture.v1" or c.get("complete") is not False:
        raise BridgeError("Unsupported capture schema.")
    if not isinstance(c.get("model"),str) or not HEX64.fullmatch(c["model"]) or int(c["model"],16)==0:
        raise BridgeError("Invalid model key.")
    parts = c.get("parts")
    if not isinstance(parts,list) or not 1 <= len(parts) <= 4096 or any(not isinstance(v,str) or not HEX32.fullmatch(v) or int(v,16)==0 for v in parts):
        raise BridgeError("Invalid fitted part list.")
    parts = sorted(set(int(v,16) for v in parts))
    slots = c.get("filled_slots")
    if not isinstance(slots,dict) or len(slots)>4096:
        raise BridgeError("Invalid slot list.")
    parsed = {}
    for k,v in slots.items():
        if not isinstance(k,str) or not isinstance(v,str) or not HEX32.fullmatch(k) or not HEX32.fullmatch(v) or int(k,16)==0 or int(v,16) not in parts:
            raise BridgeError("Invalid slot entry.")
        kk=int(k,16)
        if kk in parsed:
            raise BridgeError("Duplicate slot entry.")
        parsed[kk]=int(v,16)
    return int(c["model"],16),parts,parsed

def stage_vehicle(capture, existing_ini, name, output_dir):
    """Read existing ini, generate a new staged copy. It is never applied automatically."""
    model, parts, slots = read_capture(capture)
    name = name.strip()
    if not name or len(name)>60 or any(x in name for x in "|\r\n") or any(ord(x)<32 for x in name):
        raise BridgeError("Name must be 1–60 characters without pipes or control characters.")
    source = Path(existing_ini) if existing_ini else None
    if source and source.stat().st_size > 16*1024*1024:
        raise BridgeError("Existing INI is too large.")
    lines = source.read_text(encoding="utf-8-sig").splitlines() if source else []
    old_count = 10
    count_line = None
    used = {}
    for idx,line in enumerate(lines):
        if not line.strip() or line.lstrip().startswith(("#",";")):
            continue
        m = re.fullmatch(r"\s*count\s*=\s*(\d+)\s*",line,re.I)
        if m:
            if count_line is not None:
                raise BridgeError("Duplicate count setting.")
            old_count=int(m[1]);count_line=idx
            if not 10<=old_count<=200:
                raise BridgeError("Existing slot count out of range.")
            continue
        m = re.fullmatch(r"\s*slot\.(\d+)\s*=\s*(.*)",line,re.I)
        if m:
            i=int(m[1])
            if not 1<=i<=200 or i in used:
                raise BridgeError("Ambiguous or invalid existing slot.")
            used[i]=(idx,m[2])
        elif re.match(r"\s*(slot\.|count\b)",line,re.I):
            raise BridgeError("Unrecognized slot/count entry. Original left untouched.")
    count=max(old_count,max(used,default=0))
    free=next((i for i in range(1,count+1) if i not in used or not used[i][1].strip()),None)
    if free is None:
        if count>=200:
            raise BridgeError("All 200 slots are full.")
        free=count+1;count=min(200,count+10)
    sl=",".join(f"{k:X}:{v:X}" for k,v in sorted(slots.items()))
    pa=",".join(f"{v:X}" for v in parts)
    rec=f"slot.{free} = {name} [partial]|0x{model:016X}|{model:016X}|00000000|00000000|-1.00|{sl}|{pa}"
    if free in used:
        lines[used[free][0]]=rec
    else:
        lines.append(rec)
    setting=f"count = {count}"
    if count_line is None:
        lines.insert(0,setting)
    else:
        lines[count_line]=setting
    dest = Path(output_dir)
    if source and dest.resolve() == source.parent.resolve():
        raise BridgeError("Choose a staging folder different from the live Kerosene folder.")
    return new_file(dest,"vehicles_saved-staged.ini",("\n".join(lines)+"\n").encode("utf-8")),free
