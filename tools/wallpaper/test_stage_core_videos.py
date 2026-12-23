import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

spec=importlib.util.spec_from_file_location('core',Path(__file__).with_name('stage-core-videos.py'))
m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)

class StageTests(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup)
        self.base=Path(tmp.name);self.source=self.base/'source';self.source.mkdir()
        self.publish=self.base/'publish';self.publish.mkdir()
        self.ledger=self.base/'approved.json';rows=[]
        for scene in m.NAMES:
            p=self.source/(scene+'.webm');p.write_bytes(scene.encode());rows.append(dict(scene=scene,sha256=m.sha(p)))
        self.ledger.write_text(json.dumps(dict(videos=rows)))
    def stage(self):
        return m.stage(self.source,self.publish,self.ledger,lambda _,dest:dest.write_bytes(b'poster'))
    def root(self): return self.publish/'wallpapers'/'builtin-video'
    def test_six_exact_internal_entries(self):
        r=self.stage();self.assertEqual(len(r['videos']),6)
        self.assertEqual(len(list(self.root().glob('*/wallpaper.webm'))),6)
        self.assertEqual(len(list(self.root().glob('*/index.html'))),6)
        self.assertFalse((self.publish/'wallpapers'/'packs').exists())
    def test_reject_modified_before_output(self):
        (self.source/'winter.webm').write_bytes(b'tampered')
        with self.assertRaises(ValueError): self.stage()
        self.assertFalse(self.root().exists())
    def test_reject_missing_before_output(self):
        (self.source/'spring.webm').unlink()
        with self.assertRaises(ValueError): self.stage()
        self.assertFalse(self.root().exists())
    def test_do_not_copy_unapproved_source(self):
        (self.source/'heywood.webm').write_bytes(b'excluded');self.stage()
        self.assertEqual(len(list(self.root().glob('*/wallpaper.webm'))),6)
        self.assertFalse(any('heywood' in str(p) for p in self.root().rglob('*')))
    def test_existing_valid_payload_idempotent(self):
        r=self.stage();self.assertEqual(self.stage(),r)
    def test_installed_video_tamper_fails(self):
        self.stage();(self.root()/m.id_for('winter')/'wallpaper.webm').write_bytes(b'bad')
        with self.assertRaises(ValueError): m.verify(self.publish,self.ledger)
    def test_installed_poster_tamper_fails(self):
        self.stage();(self.root()/m.id_for('winter')/'poster.webp').write_bytes(b'bad')
        with self.assertRaises(ValueError): m.verify(self.publish,self.ledger)
    def test_existing_unknown_folder_preserved(self):
        self.root().mkdir(parents=True);(self.root()/'unowned.txt').write_text('preserve')
        with self.assertRaises((ValueError,OSError)): self.stage()
        self.assertEqual((self.root()/'unowned.txt').read_text(),'preserve')
    def test_duplicate_ledger_rejected(self):
        d=json.loads(self.ledger.read_text());d['videos'].append(d['videos'][0]);self.ledger.write_text(json.dumps(d))
        with self.assertRaises(ValueError): self.stage()
    def test_wrapper_is_offline_muted_loop(self):
        self.stage();html=(self.root()/m.id_for('spring')/'index.html').read_text()
        self.assertIn('autoplay muted loop playsinline',html)
        self.assertNotIn('https://',html)
        self.assertNotIn('<script',html)

if __name__=='__main__': unittest.main()
