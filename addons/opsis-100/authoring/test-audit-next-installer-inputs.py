import hashlib
import importlib.util
import tempfile
import unittest
import zipfile
from pathlib import Path

spec = importlib.util.spec_from_file_location("audit", Path(__file__).with_name("audit-next-installer-inputs.py"))
audit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(audit)

class RecoveryTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.content = b"approved fixture bytes"
        self.inventory = {"requiredRecovery": [
            {"name": "Exact", "file": "original.webm", "mediaSha256": hashlib.sha256(self.content).hexdigest()},
            {"name": "Unknown", "file": "unknown.webm"}],
            "archives": [{"name": "approved.zip"}]}

    def write_zip(self, entries):
        path = self.root / "approved.zip"
        with zipfile.ZipFile(path, "w") as archive:
            for name, data in entries:
                archive.writestr(name, data)
        return path

    def test_exact_member_with_renamed_file(self):
        path = self.write_zip([("media/renamed.webm", self.content), ("unknown.webm", b"unverified")])
        before = path.read_bytes()
        result = audit.audit(self.inventory, [self.root])
        self.assertEqual(result["requiredWithoutVerifiedMedia"], ["Unknown"])
        self.assertFalse(result["buildAllowed"])
        self.assertFalse(result["errors"])
        self.assertEqual(path.read_bytes(), before)
        self.assertEqual(list(self.root.iterdir()), [path])

    def test_filename_not_proof(self):
        self.write_zip([("original.webm", b"wrong bytes")])
        result = audit.audit(self.inventory, [self.root])
        self.assertEqual(result["requiredWithoutVerifiedMedia"], ["Exact", "Unknown"])

    def test_unsafe_path(self):
        self.write_zip([("../original.webm", self.content)])
        result = audit.audit(self.inventory, [self.root])
        self.assertTrue(result["errors"])
        self.assertIn("Exact", result["requiredWithoutVerifiedMedia"])

    def test_renamed_archive_explicit_opt_in(self):
        path = self.write_zip([("original.webm", self.content)])
        path.rename(self.root / "renamed.zip")
        self.assertIn("Exact", audit.audit(self.inventory, [self.root])["requiredWithoutVerifiedMedia"])
        result = audit.audit(self.inventory, [self.root], scan_all_zips=True)
        self.assertNotIn("Exact", result["requiredWithoutVerifiedMedia"])
        self.assertFalse(result["buildAllowed"])

    def test_oversized_loose_media_is_not_hashed(self):
        path = self.root / "original.webm"
        path.write_bytes(self.content)
        old = audit.MAX_MEDIA
        try:
            audit.MAX_MEDIA = 1
            result = audit.audit(self.inventory, [self.root])
            self.assertTrue(result["errors"])
            self.assertIn("Exact", result["requiredWithoutVerifiedMedia"])
        finally:
            audit.MAX_MEDIA = old

    def test_duplicate_case_member_refused(self):
        path = self.write_zip([("original.webm", self.content), ("ORIGINAL.WEBM", b"other")])
        result = audit.audit(self.inventory, [self.root])
        self.assertTrue(result["errors"])
        self.assertIn("Exact", result["requiredWithoutVerifiedMedia"])

    def test_media_hash_not_archive_identity(self):
        path = self.root / "wrong.zip"
        path.write_bytes(self.content)
        result = audit.audit(self.inventory, [self.root])
        self.assertFalse(result["matches"])
        self.assertFalse(result["errors"])

    def test_archive_quota(self):
        path = self.write_zip([("original.webm", self.content)])
        old = audit.MAX_MEDIA
        try:
            audit.MAX_MEDIA = 1
            with self.assertRaises(ValueError):
                audit.scan_zip(path, {}, set())
        finally:
            audit.MAX_MEDIA = old

if __name__ == "__main__":
    unittest.main()
