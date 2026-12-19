import importlib.util
import pathlib
import unittest

spec=importlib.util.spec_from_file_location("gate",pathlib.Path(__file__).with_name("audit-design-references.py"))
gate=importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)

class CorrectionTests(unittest.TestCase):
    def setUp(self):
        old,new=gate.KNOWN_REASON_CORRECTION
        self.original={"id":old,"kind":"nonvisual","paths":["a"]}
        self.correction={"id":new,"correctionOf":old,"kind":"nonvisual","paths":["a"],
            "reason":"bounded fix","target":"target","decisions":"decisions","validation":"test","limitations":"none"}
    def test_exact_link(self):
        self.assertEqual(gate.corrected_reason(self.original,[self.correction]),"bounded fix")
    def test_reject_unlinked(self):
        self.assertIsNone(gate.corrected_reason(self.original,[]))
    def test_reject_other_id(self):
        self.assertIsNone(gate.corrected_reason(dict(self.original,id="unknown"),[self.correction]))
    def test_reject_different_paths(self):
        self.assertIsNone(gate.corrected_reason(self.original,[dict(self.correction,paths=["b"])]))
    def test_reject_empty_or_incomplete_correction(self):
        for key in ["reason","target","decisions","validation","limitations"]:
            self.assertIsNone(gate.corrected_reason(self.original,[dict(self.correction,**{key:""})]))
    def test_reject_duplicate_and_design_exemption(self):
        self.assertIsNone(gate.corrected_reason(self.original,[self.correction,self.correction]))
        self.assertIsNone(gate.corrected_reason(dict(self.original,kind="design"),[self.correction]))
    def test_reject_overwriting_reason(self):
        self.assertIsNone(gate.corrected_reason(dict(self.original,reason="existing"),[self.correction]))

if __name__=="__main__":
    unittest.main()
