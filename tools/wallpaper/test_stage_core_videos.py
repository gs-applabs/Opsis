import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

spec=importlib.util.spec_from_file_location('core',Path(__file__).with_name('stage-core-videos.py'))
m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)

class StageTests(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup)
        self.base=Path(tmp.name);self.source=self.base/'source';self.source.mkdir()
        self.publish=self.base/'publish';self.publish.mkdir()
        self.ledger=self.base/'approved.json';rows=[]
        for scene in m.NAMES:
            p=self.source/(scene+'.webm');p.write_bytes(scene.encode());rows.append(dict(scene=scene,sha256=m.sha(p)))
        self.ledger.write_text(json.dumps(dict(videos=rows)))
    def stage(self):
        return m.stage(self.source,self.publish,self.ledger,lambda _,dest:dest.write_bytes(b'poster'))
    def root(self): return self.publish/'wallpapers'/'builtin-video'
    def fixture_addition(self):
        key='opsis-cinematic-mechanical-time'
        p=self.source/(key+'.webm');p.write_bytes(b'mechanical-fixture')
        row=dict(id=key,revision='R2',sha256=m.sha(p),bytes=p.stat().st_size,name='Mechanical Time',nameEl='Mechanical Time',category='Cinematic',author='GS App Labs',provenance='fixture',source='https://example.com/source',approval='https://example.com/approval',canonicalApproval='https://example.com/canonical',description='Approved fixture',descriptionEl='Approved fixture')
        return {key:row}
    def test_add_approved_scene_without_replacing_existing_ids(self):
        old=self.stage();extra=self.fixture_addition();r=m.stage(self.source,self.publish,self.ledger,lambda _,dest:dest.write_bytes(b'poster'),extra=extra)
        self.assertEqual(len(r['videos']),7)
        self.assertEqual({x['id']:x for x in old['videos']},{x['id']:x for x in r['videos'] if x['id'] not in extra})
        key=next(iter(extra));folder=self.root()/key
        self.assertEqual(json.loads((folder/'opsis-wallpaper.json').read_text())['Category'],'Cinematic')
        self.assertTrue((folder/'attribution.txt').is_file())
        self.assertEqual(m.stage(self.source,self.publish,self.ledger,lambda _,dest:dest.write_bytes(b'poster'),extra=extra),r)
    def test_addition_tamper_preserves_prior(self):
        self.stage();extra=self.fixture_addition();key=next(iter(extra));(self.source/(key+'.webm')).write_bytes(b'wrong')
        with self.assertRaises(ValueError): m.stage(self.source,self.publish,self.ledger,lambda _,dest:dest.write_bytes(b'poster'),extra=extra)
        self.assertEqual(len(m.verify(self.publish,self.ledger)['videos']),6)
    def test_addition_does_not_replace_tampered_prior(self):
        self.stage();extra=self.fixture_addition();(self.root()/m.id_for('winter')/'wallpaper.webm').write_bytes(b'bad')
        with self.assertRaises(ValueError): m.stage(self.source,self.publish,self.ledger,lambda _,dest:dest.write_bytes(b'poster'),extra=extra)
        self.assertEqual((self.root()/m.id_for('winter')/'wallpaper.webm').read_bytes(),b'bad')
    def test_six_exact_internal_entries(self):
        r=self.stage();self.assertEqual(len(r['videos']),6)
        self.assertEqual(len(list(self.root().glob('*/wallpaper.webm'))),6)
        self.assertEqual(len(list(self.root().glob('*/index.html'))),6)
        self.assertFalse((self.publish/'wallpapers'/'packs').exists())
    def test_reject_modified_before_output(self):
        (self.source/'winter.webm').write_bytes(b'tampered')
        with self.assertRaises(ValueError): self.stage()
        self.assertFalse(self.root().exists())
    def test_reject_missing_before_output(self):
        (self.source/'spring.webm').unlink()
        with self.assertRaises(ValueError): self.stage()
        self.assertFalse(self.root().exists())
    def test_do_not_copy_unapproved_source(self):
        (self.source/'heywood.webm').write_bytes(b'excluded');self.stage()
        self.assertEqual(len(list(self.root().glob('*/wallpaper.webm'))),6)
        self.assertFalse(any('heywood' in str(p) for p in self.root().rglob('*')))
    def test_existing_valid_payload_idempotent(self):
        r=self.stage();self.assertEqual(self.stage(),r)
    def test_installed_video_tamper_fails(self):
        self.stage();(self.root()/m.id_for('winter')/'wallpaper.webm').write_bytes(b'bad')
        with self.assertRaises(ValueError): m.verify(self.publish,self.ledger)
    def test_installed_poster_tamper_fails(self):
        self.stage();(self.root()/m.id_for('winter')/'poster.webp').write_bytes(b'bad')
        with self.assertRaises(ValueError): m.verify(self.publish,self.ledger)
    def test_existing_unknown_folder_preserved(self):
        self.root().mkdir(parents=True);(self.root()/'unowned.txt').write_text('preserve')
        with self.assertRaises((ValueError,OSError)): self.stage()
        self.assertEqual((self.root()/'unowned.txt').read_text(),'preserve')
    def test_duplicate_ledger_rejected(self):
        d=json.loads(self.ledger.read_text());d['videos'].append(d['videos'][0]);self.ledger.write_text(json.dumps(d))
        with self.assertRaises(ValueError): self.stage()
    def test_wrapper_is_offline_muted_loop(self):
        self.stage();html=(self.root()/m.id_for('spring')/'index.html').read_text()
        self.assertIn('autoplay muted loop playsinline',html)
        self.assertNotIn('https://',html)
        self.assertNotIn('<script',html)

class CallerContract(unittest.TestCase):
    def test_every_payload_check_names_the_additions_ledger(self):
        # Serial run 51386374255: the upgrade matrix verified 11 staged videos against the 9 it had asked for.
        repo=Path(__file__).resolve().parents[2]
        for name in ('tests/integration/Test-InstallerUpgradeMatrix.ps1','installer/build.ps1','.github/workflows/3750-installer-upgrade.yml'):
            calls=[l for l in (repo/name).read_text(encoding='utf-8-sig').splitlines() if 'stage-core-videos.py' in l and '--publish' in l]
            self.assertTrue(calls,name)
            for line in calls: self.assertIn('--additions-ledger',line,name)

if __name__=='__main__': unittest.main()
