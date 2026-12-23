import json
from pathlib import Path
import tempfile
import unittest
import recover_historical_delta as m

class HistoricalDeltaTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(); self.addCleanup(self.tmp.cleanup)
        self.base = Path(self.tmp.name); self.root = self.base/'payload'; self.root.mkdir()
        ids = sorted(m.REVIEW_IDS | m.HELD_IDS) + ['fixture-%03d'%i for i in range(111)]
        rows = []
        for i, wid in enumerate(ids):
            folder = self.root/wid; folder.mkdir()
            (folder/'opsis-wallpaper.json').write_text(json.dumps({'wallpaperId':wid,'name':'Δοκιμή'}),encoding='utf-8')
            (folder/'motion.js').write_text('/* fixture */',encoding='utf-8')
            if i < 23:
                video=folder/'wallpaper.webm';video.write_bytes(wid.encode())
                rows.append(dict(id=wid,folder=wid,video=m.curated.sha(video)))
        self.stage=self.base/'stage.json';self.stage.write_text(json.dumps(dict(themes=123,applied=rows)),encoding='utf-8')
        self.output=self.base/'review'
    def run_review(self):
        return m.inventory(self.root,self.stage,self.output,lambda p:dict(decodedFrames=1800))
    def test_exact_two_and_all_metadata(self):
        r=self.run_review();self.assertEqual(r['manifests'],123);self.assertEqual(r['stagingPinsVerified'],23)
        self.assertEqual({p.name for p in self.output.iterdir() if p.is_dir()},m.REVIEW_IDS)
        self.assertEqual(len(r['videos']),2)
        for wid in m.REVIEW_IDS:self.assertTrue((self.output/wid/'motion.js').is_file())
    def test_held_pin_tamper_blocks_export(self):
        (self.root/next(iter(m.HELD_IDS))/'wallpaper.webm').write_bytes(b'tampered')
        with self.assertRaises(ValueError):self.run_review()
        self.assertFalse(self.output.exists())
    def test_missing_manifest_blocks_export(self):
        (self.root/'fixture-110'/'opsis-wallpaper.json').unlink()
        with self.assertRaises(ValueError):self.run_review()
    def test_decode_failure_blocks_export(self):
        def fail(p):raise ValueError('decode failed')
        with self.assertRaises(ValueError):m.inventory(self.root,self.stage,self.output,fail)
        self.assertFalse(self.output.exists())
    def test_existing_destination_preserved(self):
        self.output.mkdir();marker=self.output/'marker';marker.write_bytes(b'keep')
        with self.assertRaises(ValueError):self.run_review()
        self.assertEqual(marker.read_bytes(),b'keep')

if __name__=='__main__':unittest.main()
