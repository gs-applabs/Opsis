import tempfile,unittest,subprocess
from pathlib import Path
from r110_wallpaper_inventory import inventory
class InventoryTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup)
        self.root=Path(self.temp.name);self.pub=self.root/'publish'
        subprocess.run(['git','init','-q',str(self.root)],check=True)
        for rel,data in [('index.html',b'page'),('gallery/a.preview.jpg',b'preview')]:
            for base in (self.root/'src/Widgets/wallpaper',self.pub/'widgets/wallpaper'):
                p=base/rel;p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(data)
        subprocess.run(['git','-C',str(self.root),'add','src'],check=True)
        subprocess.run(['git','-C',str(self.root),'-c','user.name=Test','-c','user.email=test@example.invalid','commit','-qm','fixture'],check=True)
    def test_exact(self):
        r=inventory(self.root,self.pub);self.assertTrue(r['passed']);self.assertEqual(r['counts'],{'standard':1,'preview':1})
    def test_modified(self):
        (self.pub/'widgets/wallpaper/index.html').write_bytes(b'changed');self.assertFalse(inventory(self.root,self.pub)['passed'])
    def test_missing(self):
        (self.pub/'widgets/wallpaper/index.html').unlink();self.assertFalse(inventory(self.root,self.pub)['passed'])
    def test_extra(self):
        (self.pub/'widgets/wallpaper/extra').write_bytes(b'extra');self.assertFalse(inventory(self.root,self.pub)['passed'])
    def test_source_drift(self):
        (self.root/'src/Widgets/wallpaper/index.html').write_bytes(b'changed');self.assertFalse(inventory(self.root,self.pub)['passed'])
if __name__=='__main__':unittest.main()
