import importlib.util
import json
import tempfile
import unittest
from pathlib import Path
spec=importlib.util.spec_from_file_location("stage",Path(__file__).with_name("stage-recovered-pack.py"))
stage=importlib.util.module_from_spec(spec)
spec.loader.exec_module(stage)

class RecoveryStageTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root=Path(self.temp.name)
        self.src=self.root/"source"
        self.pack=self.src/"tmp"/"opsis110"/"wallpapers"/"packs"/"opsis-100"
        self.pack.mkdir(parents=True)
        self.dst=self.root/"stage"
    def theme(self, folder="example", ident="example"):
        p=self.pack/folder
        p.mkdir()
        (p/"index.html").write_text("<html>test fixture</html>",encoding="utf-8")
        (p/"opsis-wallpaper.json").write_text(json.dumps({"wallpaperId":ident,"collection":"OPSIS 100 3D Wallpapers"}),encoding="utf-8")
        (p/"poster.png").write_bytes(b"fixture, not real PNG")
        (p/"loop.webm").write_bytes(b"fixture, not real media")
        return p
    def test_exact_copy_and_no_helper(self):
        p=self.theme()
        (self.src/"helper.ps1").write_text("fixture")
        self.assertEqual(stage.stage(self.src,self.dst,expected=1,min_videos=1),(1,4,1))
        self.assertEqual((self.dst/"payload/example/loop.webm").read_bytes(),(p/"loop.webm").read_bytes())
        self.assertFalse((self.dst/"payload/helper.ps1").exists())
        self.assertEqual(len(json.loads((self.dst/"inventory.json").read_text())["files"]),4)
    def test_inno_scratch_preserved_but_not_installed(self):
        p=self.theme()
        (p/"is-AR16BPHMNQ.tmp").write_bytes(b"fixture scratch")
        self.assertEqual(stage.stage(self.src,self.dst,1,1),(1,4,1))
        self.assertTrue((p/"is-AR16BPHMNQ.tmp").exists())
        self.assertFalse((self.dst/"payload/example/is-AR16BPHMNQ.tmp").exists())
        self.assertEqual(len(json.loads((self.dst/"inventory.json").read_text())["excludedInnoScratch"]),1)
    def test_partial_refused(self):
        self.theme()
        with self.assertRaises(ValueError): stage.stage(self.src,self.dst)
        self.assertFalse(self.dst.exists())
    def test_duplicate_refused(self):
        self.theme()
        self.theme("other","EXAMPLE")
        with self.assertRaisesRegex(ValueError,"Duplicate"): stage.stage(self.src,self.dst,2,2)
    def test_core_athens_refused(self):
        self.theme(ident="ancient-athens")
        with self.assertRaisesRegex(ValueError,"Athens"): stage.stage(self.src,self.dst,1,1)
    def test_executable_refused(self):
        p=self.theme()
        (p/"helper.exe").write_bytes(b"fixture")
        with self.assertRaisesRegex(ValueError,"Unexpected"): stage.stage(self.src,self.dst,1,1)
    def test_missing_poster_refused(self):
        p=self.theme()
        (p/"poster.png").unlink()
        with self.assertRaisesRegex(ValueError,"poster"): stage.stage(self.src,self.dst,1,1)
    def test_existing_destination_refused(self):
        self.theme()
        self.dst.mkdir()
        with self.assertRaisesRegex(ValueError,"Destination"): stage.stage(self.src,self.dst,1,1)
if __name__=="__main__":
    unittest.main()
