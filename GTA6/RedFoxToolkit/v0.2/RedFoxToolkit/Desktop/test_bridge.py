import tempfile, unittest, zipfile, io, json
from pathlib import Path
from redfox_bridge import SaveGarage, BridgeError, validate_zip, stage_vehicle
SRC="sdimg_SAVEDATASARC0002"
SEL="a"*24
ROOT=r"C:\test\data"
PROVIDER="user/config"
STATE={"hasSession":True,"selectionId":SEL,"slots":[{"file":SRC,"size":512,"subtitle":"Mission","savedAt":"2026-12-20"},{"file":"sdimg_sce_sdmemory","size":512},{"file":"sdimg_SAVEDATASARC0003","size":512,"decrypt":"waiting"}]}
STATUS={"supported":True,"running":False,"keys":True,"folders":[{"path":ROOT,"saves":[{"slot":"SARC0004","provider":PROVIDER,"version":5,"title":"PC mission","supported":True},{"slot":"SARC0015","provider":PROVIDER,"version":1,"supported":True}]}]}
def zipped(filename="7952987A/saves/file"):
    b=io.BytesIO()
    with zipfile.ZipFile(b,"w") as z: z.writestr(filename,"test")
    return b.getvalue()
class Mock(SaveGarage):
    def __init__(self):
        super().__init__();self.calls=[];self.s=STATE;self.d=STATUS
    def request(self,route,body=None,raw=False):
        self.calls.append((route,body))
        if route=="/api/state":return self.s
        if route=="/api/vodka/status":return self.d
        if route=="/api/platform/export":return {"id":SEL,"target":body["target"],"slot":body["slot"]}
        if route.startswith("/api/platform/download"):return zipped()
        if route=="/api/vodka/write":return {"verified":True,**body,"version":6,"backup":"backup"}
        raise AssertionError(route)
class Tests(unittest.TestCase):
    def test_sources(self):
        sg=Mock(); self.assertEqual([r["file"] for r in sg.sources(sg.state())],[SRC])
        self.assertEqual(len(sg.destinations()),1)
    def test_replace(self):
        sg=Mock();src=sg.sources(sg.state())[0];dest=sg.destinations()[0]
        with self.assertRaises(BridgeError): sg.replace_story(src,dest)
        self.assertFalse(any(r=="/api/vodka/write" for r,b in sg.calls))
        self.assertEqual(sg.replace_story(src,dest,True)["version"],6)
        self.assertEqual(sg.calls[-1],("/api/vodka/write",{"root":ROOT,"provider":PROVIDER,"slot":"SARC0004","file":SRC}))
        sg.d={**STATUS,"running":True}
        with self.assertRaises(BridgeError):sg.replace_story(src,dest,True)
    def test_export(self):
        sg=Mock();src=sg.sources(sg.state())[0]
        with tempfile.TemporaryDirectory() as t:
            p,_=sg.export(src,"SARC0003","pcport",t);q,_=sg.export(src,"SARC0003","pcport",t)
            self.assertNotEqual(p,q); self.assertEqual(p.read_bytes(),q.read_bytes())
            with self.assertRaises(BridgeError):sg.export(src,"SARC0015","pcport",t)
            sg.s={**STATE,"selectionId":"b"*24}
            with self.assertRaises(BridgeError):sg.export(src,"SARC0003","pcport",t)
    def test_zip(self):
        with self.assertRaises(BridgeError):validate_zip(zipped("../test"))
        with self.assertRaises(BridgeError):validate_zip(b"bad")
    def test_capture(self):
        with tempfile.TemporaryDirectory() as t:
            root=Path(t); out=root/"out";out.mkdir(); cap=root/"capture.json";ini=root/"vehicles_saved.ini"
            cap.write_text(json.dumps({"schema":"redfox.vehicle.capture.v1","model":"0000000000000001","parts":["AAAA","BBBB"],"filled_slots":{"10":"AAAA"},"complete":False}))
            old="count = 10\nslot.1 = Existing|model|0000000000000002|0|0|-1||\n"
            ini.write_text(old)
            p,slot=stage_vehicle(cap,ini,"Test",out)
            self.assertEqual(slot,2);self.assertEqual(ini.read_text(),old)
            self.assertIn("slot.2 = Test [partial]|0x0000000000000001|0000000000000001|00000000|00000000|-1.00|10:AAAA|AAAA,BBBB",p.read_text())
            with self.assertRaises(BridgeError):stage_vehicle(cap,ini,"Test",root)
if __name__=="__main__": unittest.main()
