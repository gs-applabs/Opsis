"""Offline regression tests for evidence inventory, never fetch or execute models."""
import importlib.util
import pathlib
import tempfile
import unittest
import zipfile
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('evidence', pathlib.Path(__file__).with_name('r96-public-model-evidence.py'))
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)

class InventoryTests(unittest.TestCase):
    def make_zip(self, entries):
        root=tempfile.TemporaryDirectory()
        self.addCleanup(root.cleanup)
        p=pathlib.Path(root.name)/'fixture.zip'
        with zipfile.ZipFile(p,'w') as z:
            for name,data in entries: z.writestr(name,data)
        return p

    def test_inventory(self):
        p=self.make_zip([('models/x.param',b'param'),('models/x.bin',b'weights')])
        files=m.inventory(p)
        self.assertEqual(len(files),2)
        self.assertEqual(files[1]['sha256'],m.hashlib.sha256(b'weights').hexdigest())

    def test_traversal(self):
        with self.assertRaises(ValueError): m.inventory(self.make_zip([('../escape',b'x')]))

    def test_case_collision(self):
        with self.assertRaises(ValueError): m.inventory(self.make_zip([('A.bin',b'x'),('a.bin',b'y')]))

    def test_expanded_budget(self):
        with patch.object(m,'MAX_EXPANDED',1):
            with self.assertRaises(ValueError): m.inventory(self.make_zip([('a.bin',b'xx')]))

    def test_pins(self):
        self.assertEqual(len(m.MODELS),4)
        self.assertEqual(len({x[5] for x in m.MODELS}),4)
        for _,repo,tag,revision,name,asset_id in m.MODELS:
            self.assertRegex(revision,r'^[a-f0-9]{40}$')
            self.assertIs(type(asset_id),int)

    def test_wrong_asset_id_rejected_before_download(self):
        kind,repo,tag,rev,name,asset_id=m.MODELS[0]
        with patch.object(m,'fetch_json',side_effect=[{'tag_name':tag,'assets':[{'name':name,'id':asset_id+1}]},{'sha':rev}]),patch.object(m,'download') as download:
            with self.assertRaisesRegex(ValueError,'unique official'): m.inspect(pathlib.Path.cwd(),m.MODELS[0])
            download.assert_not_called()

if __name__=='__main__': unittest.main()
