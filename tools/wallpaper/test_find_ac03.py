import io
import tempfile
import unittest
import zipfile
from pathlib import Path
from find_ac03 import audit, candidate


class RecoveryTests(unittest.TestCase):
    def test_exact_media(self):
        self.assertTrue(candidate('AC03-Rome-Tiber-V14-1080p60.webm'))
        self.assertTrue(candidate('AC03-Rome-Tiber-master.png'))
        self.assertTrue(candidate('AC03-Rome-Renaissance.png'))
    def test_reject_unrelated(self):
        for name in ['ancient-rome-320/scene.webp', 'opsis-review-ancient-rome-v15.webm', 'AC03-Rome-Tiber-V15-1080p60.webm', 'other/render.py']:
            self.assertFalse(candidate(name))
    def test_production_folder(self):
        self.assertTrue(candidate('OPSIS-AC03-V11/render.py'))
        self.assertTrue(candidate('OPSIS-AC03-V14.zip/wheel3d.py'))
    def test_nested_zip_and_duplicates(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            inner = io.BytesIO()
            with zipfile.ZipFile(inner, 'w') as z:
                z.writestr('wheel3d.py', b'fixture')
            with zipfile.ZipFile(root/'archive.zip', 'w') as z:
                z.writestr('OPSIS-AC03-V14.zip', inner.getvalue())
                z.writestr('AC03-Rome-Tiber-master.png', b'fixture')
                z.writestr('other/render.py', b'not a candidate')
            r = audit([root, root/'archive.zip'])
            self.assertEqual(len(r['matches']), 2)
            self.assertFalse(r['errors'])
            self.assertEqual(list(root.iterdir()), [root/'archive.zip'])
    def test_later_revisions_and_rejected_gif(self):
        self.assertTrue(candidate('OPSIS-AC03-V17/render.py'))
        self.assertTrue(candidate('OPSIS-AC03-V17/QA-V17-contact.jpg'))
        self.assertTrue(candidate('AC03-Rome-Tiber-V16-1080p60.webm'))
        self.assertFalse(candidate('OPSIS-AC03-V15/AC03-Rome-Tiber-master.png'))
    def test_disposition(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            for version in (16,17):
                (root/f'AC03-Rome-Tiber-V{version}-1080p60.webm').write_bytes(b'test')
            r = audit([root])
            self.assertEqual({x['revision']: x['disposition'] for x in r['matches']}, {'V16': 'historical rejected', 'V17': 'historical rejected'})
    def test_approved_revision_search(self):
        for name in ['AC03-Rome-Tiber-V21-1080p60.webm', 'OPSIS-AC03-V21/QA-water-comparison.jpg', 'OPSIS-AC03-V18/models.py', 'OPSIS-AC03-V19/patch.py', 'AC03-Rome-Tiber-V20-1080p60.webm']:
            self.assertTrue(candidate(name), name)
    def test_approved_label_is_not_byte_approval(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            with zipfile.ZipFile(root/'archive.zip', 'w') as z:
                z.writestr('OPSIS-AC03-V21/AC03-Rome-Tiber-V21-1080p60.webm', b'not the original')
            r = audit([root])
            self.assertEqual(len(r['matches']), 1)
            self.assertEqual(r['matches'][0]['revision'], 'V21')
            self.assertEqual(r['matches'][0]['disposition'], 'approved revision; exact identity unverified')
    def test_corrupt_zip(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d)/'broken.zip'
            p.write_bytes(b'broken')
            self.assertTrue(audit([p])['errors'])


if __name__ == '__main__':
    unittest.main()
