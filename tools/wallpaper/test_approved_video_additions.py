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
    def test_rejected_rome_id_cannot_be_admitted(self):
        row=fixture();row.update(id='opsis-review-ancient-rome-v15',fps=60,frames=1800)
        with self.assertRaises(ValueError): self.load(row)
    def test_rejected_rome_bytes_cannot_be_relabelled(self):
        row=fixture();row.update(id='opsis-other',fps=60,frames=1800,sha256='d27048a62900c16dc0ed04dcbb3624cc1fc29b89bdb52bd55dc83746a42b93a1')
        with self.assertRaises(ValueError): self.load(row)
    def test_approved_inox_and_santo_keep_stable_ids(self):
        a=fixture();a.update(id='opsis-spectrum-inox-rails',revision='V4',fps=60,seconds=60,frames=3600,sha256='30fb363c0a9635fbcefcacd127a92ef9753851fa655ca7e04d46cdf15d12bc16',bytes=66811834,category='Tech')
        b=fixture();b.update(id='opsis-review-cyberpunk-07-santo-domingo',revision='P02',fps=60,seconds=36,frames=2160,sha256='51f620950f02a87e47deb7fecfadb7487f3fdf554cb314519b5e81019e283dd5',bytes=42675972,category='Gaming')
        self.assertEqual(self.load(a,b),{a['id']:a,b['id']:b})
    def test_duplicate_rejected(self):
        with self.assertRaises(ValueError): self.load(fixture(),fixture())

if __name__=='__main__': unittest.main()
