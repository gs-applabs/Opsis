import unittest
import numpy as np
import refine_seasonal_water as m

class WaterLightTests(unittest.TestCase):
    def test_mask_and_color_planes_all_scenes(self):
        y=np.full(m.W*m.H,100,np.uint8);u=np.full(m.W*m.H//4,140,np.uint8);v=np.full_like(u,110)
        raw=y.tobytes()+u.tobytes()+v.tobytes()
        for scene in m.POLYGONS:
            with self.subTest(scene=scene):
                fx=m.WaterLight(scene)
                out,changed,maximum=fx.apply(raw,57)
                self.assertGreater(changed,0);self.assertLessEqual(maximum,11)
                self.assertEqual(raw[m.W*m.H:],out[m.W*m.H:])
                before=np.frombuffer(raw,np.uint8,count=m.W*m.H).reshape(m.H,m.W)
                after=np.frombuffer(out,np.uint8,count=m.W*m.H).reshape(m.H,m.W)
                self.assertTrue(np.array_equal(before[fx.outside],after[fx.outside]))
    def test_exact_period(self):
        raw=bytes([100])*(m.W*m.H)+bytes([140])*(m.W*m.H//4)+bytes([110])*(m.W*m.H//4)
        for scene in m.POLYGONS:
            with self.subTest(scene=scene):
                fx=m.WaterLight(scene)
                self.assertEqual(fx.apply(raw,0)[0],fx.apply(raw,3600)[0])
                self.assertEqual(fx.apply(raw,67)[0],fx.apply(raw,3667)[0])
    def test_saturated_warm_and_legal_range_protection(self):
        for scene in m.POLYGONS:
            with self.subTest(scene=scene):
                fx=m.WaterLight(scene)
                for y,u,v in [(100,100,200),(0,140,110),(255,140,110),(16,140,110),(235,140,110)]:
                    raw=bytes([y])*(m.W*m.H)+bytes([u])*(m.W*m.H//4)+bytes([v])*(m.W*m.H//4)
                    self.assertEqual(fx.apply(raw,12)[0],raw)

if __name__=='__main__':unittest.main()
