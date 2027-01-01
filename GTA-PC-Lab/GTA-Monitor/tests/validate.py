import pathlib, json, uuid, subprocess, tempfile, sys
root=pathlib.Path(__file__).resolve().parents[1]
rows=[json.loads(x) for x in (root/'protocol/sample-events.ndjson').read_text().splitlines()]
required=set(json.loads((root/'protocol/event.schema.json').read_text())['required'])
assert len(set(r['event_id'] for r in rows))==len(rows)
for i,r in enumerate(rows,1):
    assert required.issubset(r)
    assert r['sequence']==i and r['protocol']=='GTA-MONITOR' and r['version']==1
    uuid.UUID(r['event_id']);uuid.UUID(r['session_id']);uuid.UUID(r['details']['monitor_instance_id'])
    assert len(json.dumps(r).encode('utf-8'))<65535 and r['timestamp_utc'].endswith('Z')
with tempfile.TemporaryDirectory() as tmp:
    d=pathlib.Path(tmp);tsv=d/'fixture.tsv'
    tsv.write_text('hash\tname\tcategory\tconfidence\n1234abcd\tfixture_name\tvehicle\tconfirmed\n1234abcd\tfixture_alias\tvehicle\tlikely\n')
    script=root/'catalog/hash_catalog.py';db=d/'catalog.sqlite'
    run=lambda *args: subprocess.check_output([sys.executable,str(script),'--db',str(db),*args],text=True)
    stats=json.loads(run('import',str(tsv),'--source','synthetic fixture','--source-version','test'))
    assert stats['total_unique_records']==2
    found=[json.loads(x) for x in run('search','0x1234abcd').splitlines()]
    assert len(found)==2 and all(x['local_verification']=='Unconfirmed' for x in found)
print('PASS: sample NDJSON schema-envelope, UUIDs, record size, sequence, optional catalog import/search and collision preservation. Windows runtime NOT tested.')
