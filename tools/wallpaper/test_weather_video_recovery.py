import json
import tempfile
import unittest
from pathlib import Path
import weather_video_recovery as m
import importlib.util
spec=importlib.util.spec_from_file_location('core',Path(__file__).with_name('stage-core-videos.py'))
core=importlib.util.module_from_spec(spec);spec.loader.exec_module(core)

class RecoveryAndCoreTests(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup);self.base=Path(tmp.name)
        self.pack=self.base/'pack';self.pack.mkdir();self.source=self.base/'source';self.source.mkdir()
        self.publish=self.base/'publish';self.publish.mkdir()
        self.weather=self.base/'weather.json';rows=[]
        for key in sorted(m.EXPECTED_IDS):
            path=self.pack/(key+'.webm');path.write_bytes(key.encode())
            rows.append(dict(id=key,bytes=path.stat().st_size,sha256=m.sha(path),ownerVisualApproval=True,decodedFrames=1800))
        self.weather.write_text(json.dumps(dict(items=rows,technicalFormat=dict(codec='vp9',width=1920,height=1080,fps=60,seconds=30))),encoding='utf-8')
        self.seasonal=self.base/'seasonal.json';rows=[]
        for scene in core.NAMES:
            path=self.source/(scene+'.webm');path.write_bytes(scene.encode());rows.append(dict(scene=scene,sha256=m.sha(path)))
        self.seasonal.write_text(json.dumps(dict(videos=rows)),encoding='utf-8')
    def audit(self):return m.audit(self.pack,self.weather,lambda _:dict(decodedFrames=1800))
    def stage(self):return core.stage(self.source,self.publish,self.seasonal,lambda _,dest:dest.write_bytes(b'poster'),self.weather)
    def test_hash_not_filename_and_partial_recovery(self):
        p=self.pack/(m.FOG_ID+'.webm');p.rename(self.pack/'renamed.webm')
        for key in m.EXPECTED_IDS-{m.FOG_ID}: (self.pack/(key+'.webm')).unlink()
        (self.pack/'heywood.webm').write_bytes(b'excluded')
        r=self.audit();self.assertEqual(r['passed'],1);m.export(self.pack,self.source,r,{m.FOG_ID})
        self.assertEqual((self.source/(m.FOG_ID+'.webm')).read_bytes(),m.FOG_ID.encode())
        self.assertFalse((self.source/'heywood.webm').exists())
    def test_tamper_blocks_required_export(self):
        (self.pack/(m.FOG_ID+'.webm')).write_bytes(b'x'*13)
        r=self.audit();self.assertEqual(r['passed'],9)
        with self.assertRaises(ValueError):m.export(self.pack,self.source,r,{m.FOG_ID})
    def test_unknown_existing_destination_preserved(self):
        dst=self.source/(m.FOG_ID+'.webm');dst.write_bytes(b'unknown')
        with self.assertRaises(ValueError):m.export(self.pack,self.source,self.audit(),{m.FOG_ID})
        self.assertEqual(dst.read_bytes(),b'unknown')
    def test_wrong_approval_rejected(self):
        data=json.loads(self.weather.read_text(encoding='utf-8'));data['items'][0]['ownerVisualApproval']=False;self.weather.write_text(json.dumps(data),encoding='utf-8')
        with self.assertRaises(ValueError):self.audit()
    def test_seven_core_entries_only_fog_and_seasonal(self):
        m.export(self.pack,self.source,self.audit(),{m.FOG_ID});r=self.stage();self.assertEqual(len(r['videos']),7)
        root=self.publish/'wallpapers'/'builtin-video';f=root/m.FOG_ID
        self.assertEqual(json.loads((f/'opsis-wallpaper.json').read_text(encoding='utf-8'))['Category'],'Weather')
        self.assertEqual((f/'attribution.txt').read_text(encoding='utf-8'),m.FOG_CREDIT)
        self.assertFalse((root/'opsis-100-061').exists())
        self.assertEqual(core.verify(self.publish,self.seasonal,self.weather),r)
    def test_missing_fog_fail_closed(self):
        with self.assertRaises(ValueError): self.stage()
        self.assertFalse((self.publish/'wallpapers'/'builtin-video').exists())
    def test_credit_tamper_rejected(self):
        m.export(self.pack,self.source,self.audit(),{m.FOG_ID});self.stage()
        (self.publish/'wallpapers'/'builtin-video'/m.FOG_ID/'attribution.txt').write_text('wrong',encoding='utf-8')
        with self.assertRaises(ValueError):core.verify(self.publish,self.seasonal,self.weather)

if __name__=='__main__':unittest.main()
