#!/usr/bin/env python3
"""Local fact-index import/search. No downloads; preserves source and uncertainty."""
import argparse, csv, json, pathlib, sqlite3
from datetime import datetime, timezone

def normalize_hash(value, kind, base):
    raw = value.strip()
    if not raw: raise ValueError("empty hash")
    num = int(raw, 16 if raw.lower().startswith("0x") else base)
    bits = 64 if kind == "native64" else 32
    if not -(1 << (bits-1)) <= num < (1 << bits): raise ValueError("hash outside bit width")
    return f"{num & ((1 << bits)-1):0{bits//4}x}"

def connect(path):
    db = sqlite3.connect(path)
    db.execute("PRAGMA journal_mode=WAL")
    db.executescript("""
    CREATE TABLE IF NOT EXISTS hashes(
      kind TEXT NOT NULL, hash TEXT NOT NULL, name TEXT NOT NULL,
      category TEXT NOT NULL, source TEXT NOT NULL, version TEXT NOT NULL,
      source_confidence TEXT NOT NULL, local_verification TEXT NOT NULL,
      imported_utc TEXT NOT NULL,
      PRIMARY KEY(kind,hash,name,category,source,version));
    CREATE INDEX IF NOT EXISTS h_name ON hashes(name COLLATE NOCASE);
    CREATE INDEX IF NOT EXISTS h_hash ON hashes(hash);
    """)
    return db

def import_file(db, a):
    if not a.source or not a.source_version: raise ValueError("Source and pinned source version required")
    count=skipped=0
    with open(a.file,encoding="utf-8-sig",newline="") as fh:
        reader=csv.DictReader(fh,delimiter="\t" if a.delimiter=="tsv" else ",")
        if not reader.fieldnames or a.hash_col not in reader.fieldnames or a.name_col not in reader.fieldnames:
            raise ValueError("Missing columns. Available: "+repr(reader.fieldnames))
        now=datetime.now(timezone.utc).isoformat()
        batch=[]
        for row in reader:
            try:
                key=normalize_hash(row[a.hash_col] or "",a.kind,a.base)
                # Keep exact source-supplied name. Do not split aliases by guessing.
                name=(row[a.name_col] or "").strip()
                if len(name)>4096: raise ValueError("oversized name")
                cat=(row.get(a.category_col) or a.category).strip()
                confidence=(row.get(a.confidence_col) or "source-unspecified").strip()
                source=a.source+((" | "+row[a.source_col]) if row.get(a.source_col) else "")
                batch.append((a.kind,key,name,cat,source,a.source_version,confidence,"Unconfirmed",now))
                count+=1
                if len(batch)>=5000:
                    db.executemany("INSERT OR IGNORE INTO hashes VALUES(?,?,?,?,?,?,?,?,?)",batch);batch.clear()
            except (ValueError,TypeError): skipped+=1
        if batch: db.executemany("INSERT OR IGNORE INTO hashes VALUES(?,?,?,?,?,?,?,?,?)",batch)
        db.commit()
    print(json.dumps({"valid_input_rows":count,"skipped":skipped,"total_unique_records":db.execute("SELECT COUNT(*) FROM hashes").fetchone()[0]}))

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument("--db",default="hash-catalog.sqlite")
    sub=p.add_subparsers(dest="command",required=True)
    imp=sub.add_parser("import");imp.add_argument("file");imp.add_argument("--source",required=True);imp.add_argument("--source-version",required=True);imp.add_argument("--kind",choices=["joaat32","native64","other32"],default="joaat32");imp.add_argument("--base",type=int,choices=[10,16],default=16);imp.add_argument("--delimiter",choices=["tsv","csv"],default="tsv");imp.add_argument("--hash-col",default="hash");imp.add_argument("--name-col",default="name");imp.add_argument("--category",default="unknown");imp.add_argument("--category-col",default="category");imp.add_argument("--confidence-col",default="confidence");imp.add_argument("--source-col",default="source")
    search=sub.add_parser("search");search.add_argument("query");search.add_argument("--limit",type=int,default=100)
    with connect(p.parse_args().db) as db:
        a=p.parse_args()
        if a.command=="import": import_file(db,a)
        else:
            db.row_factory=sqlite3.Row
            q=a.query.strip();needle=q[2:].lower() if q.lower().startswith("0x") else q.lower()
            pattern="%"+q.replace("\\","\\\\").replace("%","\\%").replace("_","\\_")+"%"
            for row in db.execute("SELECT * FROM hashes WHERE hash=? OR name LIKE ? ESCAPE '\\' ORDER BY kind,hash,name LIMIT ?",(needle,pattern,max(1,min(a.limit,1000)))):
                print(json.dumps(dict(row),ensure_ascii=False))
if __name__=="__main__": main()
