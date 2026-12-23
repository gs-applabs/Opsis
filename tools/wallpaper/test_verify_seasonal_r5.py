import importlib.util
import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('seasonal', Path(__file__).with_name('verify-seasonal-r5.py'))
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)

class RecoveryTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.root = self.base / 'pack'
        self.root.mkdir()
        self.ledger = self.base / 'approved.json'
        rows = []
        for scene in m.SCENES:
            path = self.video(scene)
            path.parent.mkdir()
            path.write_bytes(scene.encode())
            rows.append(dict(scene=scene, sha256=m.sha256(path)))
        self.ledger.write_text(json.dumps(dict(videos=rows)))
    def video(self, scene):
        return self.root / (m.PREFIX + scene + '-spectrum') / 'wallpaper.webm'
    def check(self):
        return m.audit(self.root, self.ledger, lambda _: dict(decodedFrames=3600))
    def test_exact_six_export(self):
        result = self.check()
        self.assertEqual(result['passed'],6)
        out = self.base / 'recovered'
        m.copy_verified(self.root,out,result)
        self.assertEqual(len(list(out.glob('*.webm'))),6)
    def test_tampering_blocks_all_export(self):
        self.video('autumn').write_bytes(b'changed')
        result = self.check()
        self.assertEqual(result['passed'],5)
        with self.assertRaises(ValueError):
            m.copy_verified(self.root,self.base/'out',result)
        self.assertFalse((self.base/'out').exists())
    def test_missing_and_unapproved_ignored(self):
        self.video('winter').unlink()
        extra = self.root / 'opsis-christmas-spectrum'
        extra.mkdir()
        (extra/'wallpaper.webm').write_bytes(b'excluded')
        result = self.check()
        self.assertEqual(result['passed'],5)
        self.assertEqual(len(result['scenes']),6)
    def test_decode_failure(self):
        def fail(_): raise ValueError('decode failed')
        self.assertEqual(m.audit(self.root,self.ledger,fail)['passed'],0)
    def test_duplicate_ledger_rejected(self):
        ledger=json.loads(self.ledger.read_text());ledger['videos'].append(ledger['videos'][0]);self.ledger.write_text(json.dumps(ledger))
        with self.assertRaises(ValueError): self.check()
    def test_probe_wrong_format(self):
        probe=json.dumps(dict(streams=[dict(codec_name='h264',width=1920,height=1080,avg_frame_rate='60/1')],format=dict(duration='60'))).encode()
        with patch.object(m.subprocess,'check_output',return_value=probe):
            with self.assertRaises(ValueError): m.inspect_media(self.video('spring'))
    def test_frame_count_required(self):
        probe=json.dumps(dict(streams=[dict(codec_name='vp9',width=1920,height=1080,avg_frame_rate='60/1')],format=dict(duration='60'))).encode()
        with patch.object(m.subprocess,'check_output',return_value=probe), patch.object(m.subprocess,'run') as run:
            run.return_value.stdout='frame=3599\nprogress=end\n'
            with self.assertRaises(ValueError): m.inspect_media(self.video('spring'))
            run.return_value.stdout='frame=3600\nprogress=end\n'
            self.assertEqual(m.inspect_media(self.video('spring'))['decodedFrames'],3600)

if __name__=='__main__': unittest.main()
