import hashlib
import io
from pathlib import Path
import tempfile
import unittest
import zipfile
from audit_weather_archives import audit


class ArchiveAuditTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.payload = [bytes([i])*100 for i in range(10)]
        self.ledger = {'items': [{'id': f'opsis-100-{61+i:03d}', 'bytes': len(b), 'sha256': hashlib.sha256(b).hexdigest(), 'ownerVisualApproval': True} for i,b in enumerate(self.payload)]}

    def archive(self, entries):
        path = self.root/'source.zip'
        with zipfile.ZipFile(path, 'w') as z:
            for name,b in entries:
                z.writestr(name,b)
        return path

    def test_exact_renamed_and_same_size_wrong(self):
        p = self.archive([('renamed.dat',self.payload[0]),('wrong.webm',b'x'*100)])
        result = audit([p],self.ledger)
        self.assertEqual(result['matched'],1)
        self.assertEqual(result['archives'][0]['candidateHashes'],2)
        self.assertIn('opsis-100-061',result['matches'])

    def test_nested_and_no_extract(self):
        inner = io.BytesIO()
        with zipfile.ZipFile(inner,'w') as z:
            z.writestr('../escape.webm',self.payload[1])
        p = self.archive([('inner.zip',inner.getvalue())])
        result = audit([p],self.ledger)
        self.assertEqual(result['matched'],1)
        self.assertFalse((self.root.parent/'escape.webm').exists())

    def test_corrupt_nested_reported(self):
        p = self.archive([('broken.zip',b'not a zip')])
        result = audit([p],self.ledger)
        self.assertTrue(result['archives'][0]['errors'])
        self.assertEqual(result['matched'],0)

    def test_duplicate_matches_do_not_inflate(self):
        p = self.archive([('one.webm',self.payload[2]),('two.webm',self.payload[2])])
        result = audit([p],self.ledger)
        self.assertEqual(result['matched'],1)
        self.assertEqual(len(result['matches']['opsis-100-063']),2)

    def test_wrong_ledger_rejected(self):
        self.ledger['items'].pop()
        with self.assertRaises(ValueError):
            audit([],self.ledger)

if __name__ == '__main__':
    unittest.main()
