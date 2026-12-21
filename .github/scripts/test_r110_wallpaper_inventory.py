import tempfile,unittest,subprocess
from pathlib import Path
from r110_wallpaper_inventory import inventory
class InventoryTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup)
        self.root=Path(self.temp.name);self.pub=self.root/'publish'
        subprocess.run(['git','init','-q',str(self.root)],check=True)
        subprocess.run(['git','-C',str(self.root),'config','core.autocrlf','false'],check=True)
        for rel,data in [('index.html',b'page\nsecond\n'),('gallery/a.preview.jpg',b'preview\n')]:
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
    def test_checkout_crlf(self):
        for p in (self.root/'src/Widgets/wallpaper/index.html',self.pub/'widgets/wallpaper/index.html'):
            p.write_bytes(b'page\r\nsecond\r\n')
        r=inventory(self.root,self.pub);self.assertTrue(r['passed']);self.assertEqual(r['checkoutCrlfCount'],1)
    def test_publish_must_match_raw_checkout(self):
        (self.root/'src/Widgets/wallpaper/index.html').write_bytes(b'page\r\nsecond\r\n')
        r=inventory(self.root,self.pub);self.assertFalse(r['passed']);self.assertIn('published bytes differ from source',str(r['errors']))
    def test_binary_never_normalized(self):
        for p in (self.root/'src/Widgets/wallpaper/gallery/a.preview.jpg',self.pub/'widgets/wallpaper/gallery/a.preview.jpg'):
            p.write_bytes(b'preview\r\n')
        self.assertFalse(inventory(self.root,self.pub)['passed'])
    def test_changed_crlf_text_rejected(self):
        for p in (self.root/'src/Widgets/wallpaper/index.html',self.pub/'widgets/wallpaper/index.html'):
            p.write_bytes(b'changed\r\nsecond\r\n')
        self.assertFalse(inventory(self.root,self.pub)['passed'])
    def add_marker(self, rel):
        src=self.root/'src/Widgets/wallpaper'/rel
        out=self.pub/'widgets/wallpaper'/rel
        for p in (src,out):p.write_bytes(b'OPSIS capability\n')
        subprocess.run(['git','-C',str(self.root),'add','src'],check=True)
        subprocess.run(['git','-C',str(self.root),'-c','user.name=Test','-c','user.email=test@example.invalid','commit','-qm','marker'],check=True)
        return src,out
    def test_exact_capability_crlf(self):
        src,out=self.add_marker('compact-addon-v1.capability')
        for p in (src,out):p.write_bytes(b'OPSIS capability\r\n')
        r=inventory(self.root,self.pub)
        self.assertTrue(r['passed']);self.assertEqual(r['checkoutCrlfCount'],1)
    def test_capability_content_change_rejected(self):
        src,out=self.add_marker('compact-addon-v1.capability')
        for p in (src,out):p.write_bytes(b'changed\r\n')
        self.assertFalse(inventory(self.root,self.pub)['passed'])
    def test_capability_publish_raw_mismatch(self):
        src,out=self.add_marker('compact-addon-v1.capability')
        src.write_bytes(b'OPSIS capability\r\n')
        self.assertFalse(inventory(self.root,self.pub)['passed'])
    def test_unrelated_capability_not_normalized(self):
        src,out=self.add_marker('other.capability')
        for p in (src,out):p.write_bytes(b'OPSIS capability\r\n')
        self.assertFalse(inventory(self.root,self.pub)['passed'])
if __name__=='__main__':unittest.main()

