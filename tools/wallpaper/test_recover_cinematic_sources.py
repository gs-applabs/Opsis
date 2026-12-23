import json
from pathlib import Path
import subprocess
import tempfile
import unittest
import zipfile
import recover_cinematic_sources as m


class SourceRecoveryTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.repo = self.root / 'repo'
        self.repo.mkdir()
        self.git('init', '-q')
        self.git('config', 'user.email', 'test@example.invalid')
        self.git('config', 'user.name', 'Recovery fixture')
        src = self.repo / 'source'
        src.mkdir()
        (src / 'geometry.py').write_bytes(b'geometry = 1\n')
        (src / 'asset.bin').write_bytes(bytes(range(16)))
        self.git('add', '.')
        self.git('commit', '-qm', 'fixture')
        self.ref = self.git('rev-parse', 'HEAD').decode().strip()
        tree = self.git('rev-parse', 'HEAD:source').decode().strip()
        self.spec = ('sample', 'opsis', self.ref, 'source', tree, 2, 29)
        self.output = self.root / 'out.zip'

    def git(self, *args):
        return subprocess.check_output(['git', '-C', str(self.repo), *args])

    def test_exact_bytes_from_commit_not_worktree(self):
        (self.repo / 'source' / 'geometry.py').write_bytes(b'changed\n')
        m.export({'opsis': self.repo}, self.output, [self.spec])
        with zipfile.ZipFile(self.output) as z:
            self.assertEqual(z.read('sample/geometry.py'), b'geometry = 1\n')
            self.assertEqual(z.read('sample/asset.bin'), bytes(range(16)))
            self.assertEqual(len(json.loads(z.read('inventory.json'))['snapshots'][0]['files']), 2)
            self.assertIsNone(z.testzip())

    def test_bad_tree_or_count_no_output(self):
        for spec in (self.spec[:4] + ('0' * 40, 2, 29), self.spec[:5] + (3, 29)):
            with self.assertRaises(ValueError):
                m.export({'opsis': self.repo}, self.output, [spec])
            self.assertFalse(self.output.exists())

    def test_no_overwrite(self):
        self.output.write_bytes(b'keep')
        with self.assertRaises(ValueError):
            m.export({'opsis': self.repo}, self.output, [self.spec])
        self.assertEqual(self.output.read_bytes(), b'keep')

    def test_symlink_rejected(self):
        (self.repo / 'source' / 'link').symlink_to('geometry.py')
        self.git('add', '.'); self.git('commit', '-qm', 'link')
        ref = self.git('rev-parse', 'HEAD').decode().strip()
        tree = self.git('rev-parse', 'HEAD:source').decode().strip()
        with self.assertRaises(ValueError):
            m.export({'opsis': self.repo}, self.output, [('sample', 'opsis', ref, 'source', tree, 3, 40)])
        self.assertFalse(self.output.exists())


if __name__ == '__main__':
    unittest.main()
