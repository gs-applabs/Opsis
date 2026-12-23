import json
from pathlib import Path
import tempfile
import unittest
import approved_video_additions as m


def fixture():
    return dict(id='opsis-volos-lantern-spectrum',revision='V7',sha256='01a9aa5e757a148b9f5d9865a4b5b87df98682bb50dbe39b4ec72aa997f6b775',bytes=22720794,width=1920,height=1080,fps=30,seconds=30,frames=900,codec='vp9',ownerApproved=True,category='Fantasy',name='Volos Lantern',nameEl='Volos Lantern',author='Unknown',provenance='fixture',description='fixture',descriptionEl='fixture',sourceRelease='wallpapers-addon-v1.4.6',source='https://example.com/source',approval='https://example.com/approval',canonicalApproval='https://example.com/identity')


class ApprovedAdditionsTests(unittest.TestCase):
    def setUp(self):
        d=tempfile.TemporaryDirectory();self.addCleanup(d.cleanup);self.path=Path(d.name)/'ledger.json'
    def load(self,*rows):
        self.path.write_text(json.dumps(dict(schema=1,entries=rows)))
        return m.load(self.path)
    def test_exact_legacy(self):
        row=fixture();self.assertEqual(self.load(row)[row['id']],row)
    def test_other_30_fps_rejected(self):
        for field,value in [('sha256','0'*64),('revision','V8'),('id','opsis-other'),('bytes',22720795),('width',2560),('seconds',60)]:
            with self.subTest(field=field),self.assertRaises(ValueError):
                row=fixture();row[field]=value;self.load(row)
    def test_new_60_fps_allowed(self):
        row=fixture();row.update(fps=60,frames=1800,revision='V8',sha256='a'*64)
        self.assertEqual(self.load(row)[row['id']]['fps'],60)
    def test_excluded_and_unapproved(self):
        for delta in [dict(ownerApproved=False),dict(id='opsis-100-032'),dict(name='Heywood'),dict(name='Christmas Spectrum')]:
            with self.subTest(delta=delta),self.assertRaises(ValueError):
                row=fixture();row.update(delta);self.load(row)
    def test_duplicate_rejected(self):
        with self.assertRaises(ValueError): self.load(fixture(),fixture())

if __name__=='__main__': unittest.main()
