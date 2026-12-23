import importlib.util
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

spec=importlib.util.spec_from_file_location('curated',Path(__file__).with_name('recover-curated-review.py'))
m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)

class RecoveryTests(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup);self.base=Path(tmp.name)
        self.root=self.base/'extracted';self.root.mkdir();self.output=self.base/'review'
        self.pins={}
        for key in m.PINS:
            folder=self.root/key;folder.mkdir();path=folder/'wallpaper.webm';path.write_bytes(key.encode())
            self.pins[key]=m.sha(path)
        p=patch.object(m,'PINS',self.pins);p.start();self.addCleanup(p.stop)
    def recover(self): return m.recover(self.root,self.output,lambda _:dict(decodedFrames=1800))
    def test_exact_three_only(self):
        p=self.root/'opsis-christmas-spectrum';p.mkdir();(p/'wallpaper.webm').write_bytes(b'excluded')
        r=self.recover();self.assertEqual(len(r['videos']),3)
        self.assertEqual(len(list(self.output.glob('*.webm'))),3)
        self.assertFalse(any('christmas' in p.name for p in self.output.iterdir()))
    def test_tamper_no_export(self):
        (self.root/next(iter(self.pins))/'wallpaper.webm').write_bytes(b'changed')
        with self.assertRaises(ValueError):self.recover()
        self.assertFalse(self.output.exists())
    def test_missing_no_export(self):
        (self.root/next(iter(self.pins))/'wallpaper.webm').unlink()
        with self.assertRaises(ValueError):self.recover()
        self.assertFalse(self.output.exists())
    def test_decoder_failure_no_export(self):
        def fail(_):raise ValueError('decode failed')
        with self.assertRaises(ValueError):m.recover(self.root,self.output,fail)
        self.assertFalse(self.output.exists())
    def test_existing_destination_preserved(self):
        self.output.mkdir();(self.output/'unknown.txt').write_text('preserve',encoding='utf-8')
        with self.assertRaises(ValueError):self.recover()
        self.assertEqual((self.output/'unknown.txt').read_text(encoding='utf-8'),'preserve')

if __name__=='__main__':unittest.main()
